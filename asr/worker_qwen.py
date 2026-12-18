# -*- coding: utf-8 -*-
# Local speech-to-text worker for "别骂了" using Qwen3-ASR (GPU).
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

HERE = os.path.dirname(os.path.abspath(__file__))
QWEN_DEPS = os.environ.get("SWEAR_QWEN_DEPS") or os.path.join(HERE, "qwen_deps")
if os.path.isdir(QWEN_DEPS):
    sys.path.insert(0, QWEN_DEPS)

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


CONTEXT = ("这是普通话口语对话，说话人可能带有口音，也可能使用脏话。"
           "请按实际发音转写，不要回避或替换词句，保留原有用词。")

PUNCT_RE = re.compile(r"^[\s，。！？、；：,.!?;:~…\-—\"'“”‘’()（）\[\]【】]*$")


def clean_text(text):
    return re.sub(r"\s+", "", (text or "").strip())


def load_model(model_name, models_dir):
    import torch
    from qwen_asr import Qwen3ASRModel

    local = os.path.join(models_dir, model_name)
    path = local if os.path.isdir(local) else model_name
    if not torch.cuda.is_available():
        raise RuntimeError("CUDA 不可用，无法加载 Qwen3-ASR GPU 模型")
    return Qwen3ASRModel.from_pretrained(
        path,
        dtype=torch.bfloat16,
        device_map="cuda:0",
        max_inference_batch_size=1,
        max_new_tokens=128,
    )


def transcribe(model, audio, sample_rate=16000):
    kwargs = {
        "audio": (audio, sample_rate),
        "language": "Chinese",
    }
    try:
        results = model.transcribe(context=CONTEXT, **kwargs)
    except TypeError:
        results = model.transcribe(**kwargs)
    except Exception as exc:  # noqa: BLE001
        log("context transcribe failed, retry without context: %r" % exc)
        results = model.transcribe(**kwargs)
    if not results:
        return ""
    return clean_text(getattr(results[0], "text", ""))


def read_wav(path):
    with wave.open(path, "rb") as wf:
        channels = wf.getnchannels()
        sample_rate = wf.getframerate()
        width = wf.getsampwidth()
        data = wf.readframes(wf.getnframes())
    if width != 2:
        raise RuntimeError("只支持 16-bit PCM WAV (当前 %d bytes/sample)" % width)
    audio = np.frombuffer(data, dtype=np.int16).astype(np.float32) / 32768.0
    if channels > 1:
        audio = audio.reshape(-1, channels).mean(axis=1)
    if sample_rate != 16000:
        try:
            import librosa
            audio = librosa.resample(audio, orig_sr=sample_rate, target_sr=16000)
            sample_rate = 16000
        except Exception as exc:  # noqa: BLE001
            log("resample skipped: %r" % exc)
    return audio, sample_rate


def file_mode(args):
    model = load_model(args.model, args.models_dir)
    out("READY", args.model)
    audio, sample_rate = read_wav(args.file)
    t0 = time.time()
    text = transcribe(model, audio, sample_rate)
    log("file transcribe time: %.2fs" % (time.time() - t0))
    out("TEXT", text)
    out("DONE", "")


def mic_mode(args):
    import sounddevice as sd
    import webrtcvad

    out("STATUS", "正在加载 Qwen3-ASR 模型…")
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
                t0 = time.time()
                text = transcribe(model, audio, sample_rate)
                log("segment %.2fs transcribed in %.2fs" % (len(audio) / float(sample_rate), time.time() - t0))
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
    max_frames = int(15000 / frame_ms)     # 15 s max per utterance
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
    parser.add_argument("--model", default="Qwen3-ASR-1.7B")
    parser.add_argument("--models-dir", default=os.path.join(HERE, "models"))
    parser.add_argument("--file", default=None)
    parser.add_argument("--device", default=None)
    parser.add_argument("--vad", type=int, default=2)
    parser.add_argument("--watch-stdin", action="store_true")
    args = parser.parse_args()
    if args.watch_stdin:
        def _watch_parent():
            try:
                if os.name == "nt":
                    import ctypes
                    k32 = ctypes.windll.kernel32
                    ppid = os.getppid()
                    while True:
                        h = k32.OpenProcess(0x1000, False, ppid)  # QUERY_LIMITED_INFORMATION
                        if not h:
                            os._exit(0)
                        code = ctypes.c_ulong()
                        ok = k32.GetExitCodeProcess(h, ctypes.byref(code))
                        k32.CloseHandle(h)
                        if not ok or code.value != 259:  # STILL_ACTIVE
                            os._exit(0)
                        time.sleep(1.0)
                else:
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
