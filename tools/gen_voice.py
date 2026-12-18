# Generates pre-rendered reminder voice clips for "别骂了".
# Voice: zh-CN-XiaoyiNeural (晓伊), rate +10%, pitch +30Hz — the same "大肥鱼" style
# configuration used by the open-source dafeiyu-voice-ball project.
# Usage: python gen_voice.py <reminders.txt> <output_dir>
import asyncio
import hashlib
import os
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "pydeps"))

import edge_tts  # noqa: E402
import imageio_ffmpeg  # noqa: E402

VOICE = "zh-CN-XiaoyiNeural"
RATE = "+10%"
PITCH = "+30Hz"


def read_lines(path):
    with open(path, "r", encoding="utf-8-sig") as f:
        lines = []
        for raw in f:
            t = raw.strip()
            if t and not t.startswith("#"):
                lines.append(t)
        return lines


async def synth(text, mp3_path):
    for attempt in range(3):
        try:
            c = edge_tts.Communicate(text, VOICE, rate=RATE, pitch=PITCH)
            await c.save(mp3_path)
            if os.path.getsize(mp3_path) > 1000:
                return
        except Exception as e:  # noqa: BLE001
            print(f"retry {attempt + 1} for {text}: {e}")
            await asyncio.sleep(1.5)
    raise RuntimeError(f"TTS failed: {text}")


async def main():
    reminders_path, out_dir = sys.argv[1], sys.argv[2]
    os.makedirs(out_dir, exist_ok=True)
    ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()
    lines = read_lines(reminders_path)
    print(f"found {len(lines)} reminders")
    for text in lines:
        digest = hashlib.md5(text.encode("utf-8")).hexdigest()
        wav_path = os.path.join(out_dir, digest + ".wav")
        if os.path.exists(wav_path) and os.path.getsize(wav_path) > 2000:
            print("skip", text)
            continue
        with tempfile.TemporaryDirectory() as td:
            mp3_path = os.path.join(td, "v.mp3")
            await synth(text, mp3_path)
            subprocess.run(
                [ffmpeg, "-y", "-loglevel", "error", "-i", mp3_path,
                 "-ac", "1", "-ar", "24000", "-sample_fmt", "s16", wav_path],
                check=True,
            )
        print("ok", text, os.path.getsize(wav_path))
    print("all done ->", out_dir)


if __name__ == "__main__":
    asyncio.run(main())
