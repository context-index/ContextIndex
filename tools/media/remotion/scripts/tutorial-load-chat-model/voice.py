"""Trims the Jesse takes (voice-raw/<id>.mp3) and writes their spoken lengths to src/voice.json (no API calls).

The recorder (recorder/rec.mjs) paces each step to its line's length, so run this after the takes exist and before recording.
Usage: python scripts/voice.py
"""
import json
import re
import subprocess
from pathlib import Path

PROJECT = Path(__file__).resolve().parents[2]  # tools/media/remotion
ID = "tutorial-load-chat-model"
ROOT = PROJECT / "out" / ID  # work folder (trimmed takes, intermediate mixes); not in Git
ROOT.mkdir(parents=True, exist_ok=True)


def duration(p: Path) -> float:
    out = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", str(p)],
                         capture_output=True, text=True, check=True).stdout
    return float(out.strip())


def trim(src: Path, dst: Path) -> None:
    af = ("silenceremove=start_periods=1:start_threshold=-45dB:start_silence=0.03,"
          "areverse,silenceremove=start_periods=1:start_threshold=-45dB:start_silence=0.05,areverse")
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", str(src), "-af", af, "-ar", "48000", "-ac", "1", str(dst)], check=True)


def speech_end(p: Path) -> float:
    d = duration(p)
    log = subprocess.run(["ffmpeg", "-v", "info", "-i", str(p), "-af", "silencedetect=n=-40dB:d=0.2", "-f", "null", "-"],
                         capture_output=True, text=True).stderr
    starts = [float(x) for x in re.findall(r"silence_start: ([0-9.]+)", log)]
    ends = [float(x) for x in re.findall(r"silence_end: ([0-9.]+)", log)]
    if len(starts) > len(ends) or (starts and ends and ends[-1] >= d - 0.06):
        return starts[-1]
    return d


def main() -> None:
    lines = json.loads((PROJECT / "narration" / ID / "narration.json").read_text(encoding="utf-8"))["lines"]
    work = ROOT / "voice-trim"
    work.mkdir(exist_ok=True)
    out = []
    for line in lines:
        wav = work / f"{line['id']}.wav"
        trim(PROJECT / "public" / ID / "voice-raw" / f"{line['id']}.mp3", wav)
        out.append({"id": line["id"], "text": line["text"], "duration": round(speech_end(wav), 3), "file": f"voice-trim/{line['id']}.wav"})
        print(f"{line['id']:8s} {out[-1]['duration']:5.2f} s  {line['text']}")
    (PROJECT / "src" / "compositions" / ID / "voice.json").write_text(json.dumps({"lines": out}, indent=2), encoding="utf-8")
    print(f"total speech {sum(l['duration'] for l in out):.2f} s")


if __name__ == "__main__":
    main()
