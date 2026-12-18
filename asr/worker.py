# -*- coding: utf-8 -*-
# Local speech-to-text worker for "别骂了" using faster-whisper.
# Protocol (stdout, UTF-8, one item per line):
#   READY\t<model>
#   STATUS\t<message>
#   TEXT\t<recognized text>
#   ERROR\t<message>
import argparse
import collections
import os
import queue
import re
import sys
import threading
import time
import wave

import numpy as np


def out(kind, value):
    try:
        sys.stdout.write(kind + "\t" + str(value).replace("\n", " ").replace("\r", " ") + "\n")
        sys.stdout.flush()
    except Exception:
        pass


def log(message):
    try:
        sys.stderr.write(str(message) + "\n")
        sys.stderr.flush()
    except Exception:
        pass


PROMPT = ("以下是普通话口语对话，可能包含脏话，例如：卧槽、我靠、傻逼、他妈的、真他妈、"
          "牛逼、草泥马、去死、操、妈的、滚蛋。")

PUNCT_RE = re.compile(r"^[\s，。！？、；：,.!?;:~…\-—\"'“”‘’()（）\[\]【】]*$")


def clean_text(text):
    return re.sub(r"\s+", "", (text or "").strip())


def load_model(model_name, models_dir):
    from faster_whisper import WhisperModel

    threads = max(1, min(8, (os.cpu_count() or 4)))
    return WhisperModel(
        model_name,
        device="cpu",
        compute_type="int8",
        download_root=models_dir,
        cpu_threads=threads,
        local_files_only=False,
    )


def transcribe(model, audio, beam_size=3):
    segments, _info = model.transcribe(
        audio,
        language="zh",
        task="transcribe",
        beam_size=beam_size,
        best_of=beam_size,
        condition_on_previous_text=False,
        initial_prompt=PROMPT,
        without_timestamps=True,
        vad_filter=False,
    )
    return clean_text("".join(seg.text for seg in segments))


def file_mode(args):
    model = load_model(args.model, args.models_dir)
    out("READY", args.model)
    with wave.open(args.file, "rb") as wf:
        data = wf.readframes(wf.getnframes())
    audio = np.frombuffer(data, dtype=np.int16).astype(np.float32) / 32768.0
    text = transcribe(model, audio, beam_size=5)
    out("TEXT", text)
    out("DONE", "")


def mic_mode(args):
    import sounddevice as sd
    import webrtcvad

    model = load_model(args.model, args.models_dir)
    out("READY", args.model)

    sample_rate = 16000
    frame_ms = 30
    frame_samples = sample_rate * frame_ms // 1000  # 480
    frame_bytes = frame_samples * 2
    vad = webrtcvad.Vad(args.vad)

    audio_q = queue.Queue()
    segment_q = queue.Queue()
    stop_event = threading.Event()

    def callback(indata, frames, t, status):
        if status:
            log("stream status: %s" % status)
        audio_q.put(indata.copy().tobytes())

    def transcriber():
        while not stop_event.is_set():
            try:
                pcm = segment_q.get(timeout=0.2)
            except queue.Empty:
                continue
            if pcm is None:
                break
            try:
                audio = np.frombuffer(pcm, dtype=np.int16).astype(np.float32) / 32768.0
                text = transcribe(model, audio)
                if text and not PUNCT_RE.match(text):
                    out("TEXT", text)
            except Exception as exc:  # noqa: BLE001
                log("transcribe error: %r" % exc)
                out("ERROR", "识别失败：%s" % exc)

    device = args.device
    stream = None
    try:
        stream = sd.InputStream(
            samplerate=sample_rate,
            channels=1,
            dtype="int16",
            blocksize=frame_samples,
            callback=callback,
            device=device,
        )
        stream.start()
    except Exception as exc:  # noqa: BLE001
        log("open input failed: %r" % exc)
        try:
            log("available devices: %s" % sd.query_devices())
        except Exception:
            pass
        out("ERROR", "打开麦克风失败：%s" % exc)
        return

    worker = threading.Thread(target=transcriber, daemon=True)
    worker.start()
    out("STATUS", "正在监听麦克风")

    buf = bytearray()
    in_speech = False
    voiced_frames = 0
    silence_frames = 0
    segment = []
    preroll = collections.deque(maxlen=10)  # 300 ms pre-roll
    max_frames = int(12000 / frame_ms)     # 12 s max per utterance
    end_silence_frames = int(600 / frame_ms)  # 600 ms silence ends utterance

    try:
        while True:
            chunk = audio_q.get()
            buf.extend(chunk)
            while len(buf) >= frame_bytes:
                frame = bytes(buf[:frame_bytes])
                del buf[:frame_bytes]
                try:
                    speech = vad.is_speech(frame, sample_rate)
                except Exception:
                    speech = False
                if not in_speech:
                    preroll.append(frame)
                    if speech:
                        segment = list(preroll)
                        in_speech = True
                        voiced_frames = 1
                        silence_frames = 0
                        preroll.clear()
                else:
                    segment.append(frame)
                    if speech:
                        voiced_frames += 1
                        silence_frames = 0
                    else:
                        silence_frames += 1
                    if silence_frames >= end_silence_frames or len(segment) >= max_frames:
                        if voiced_frames >= 6:  # at least 180 ms of speech
                            segment_q.put(b"".join(segment))
                        in_speech = False
                        voiced_frames = 0
                        silence_frames = 0
                        segment = []
                        preroll.clear()
    except KeyboardInterrupt:
        pass
    finally:
        stop_event.set()
        segment_q.put(None)
        try:
            if stream is not None:
                stream.stop()
                stream.close()
        except Exception:
            pass
        worker.join(timeout=2)


def main():
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
        sys.stderr.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass
    parser = argparse.ArgumentParser()
    parser.add_argument("--model", default="small")
    parser.add_argument("--models-dir", default=os.path.join(os.path.dirname(os.path.abspath(__file__)), "models"))
    parser.add_argument("--file", default=None)
    parser.add_argument("--device", default=None)
    parser.add_argument("--vad", type=int, default=2)
    parser.add_argument("--watch-stdin", action="store_true")
    args = parser.parse_args()
    if args.watch_stdin:
        def _watch_parent():
            try:
                sys.stdin.buffer.read(1)
            except Exception:
                pass
            os._exit(0)
        threading.Thread(target=_watch_parent, daemon=True).start()
    try:
        if args.file:
            file_mode(args)
        else:
            mic_mode(args)
    except Exception as exc:  # noqa: BLE001
        log("fatal: %r" % exc)
        out("ERROR", "语音识别引擎启动失败：%s" % exc)
        sys.exit(1)


if __name__ == "__main__":
    main()
