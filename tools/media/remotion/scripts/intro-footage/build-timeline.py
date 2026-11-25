"""Voice track and picture timeline of the v4 intro (no API calls).

Reads voice-raw/<id>.mp3 (one Jesse take per line, scripts/narration.json), trims the silence at both ends, places the lines one
after another with natural pauses, mixes them into public/voice.wav, levels it to -16 LUFS (two-pass loudnorm, true peak -1.5 dBTP)
and writes src/timeline.json: the frame where each line starts and ends and the scene cuts derived from them.

Usage: python scripts/build-timeline.py
"""
import json
import re
import subprocess
from pathlib import Path

PROJECT = Path(__file__).resolve().parents[2]  # tools/media/remotion
ID = "intro-footage"
ROOT = PROJECT / "out" / ID  # work folder (trimmed takes, intermediate mixes); not in Git
ROOT.mkdir(parents=True, exist_ok=True)
FPS = 30
LEAD = 1.0          # the lockup is alone on screen for this long before the first word
GAP = 0.6           # pause between two lines
OPEN_TO_PRODUCT = 0.9   # pause after "This is ContextIndex." before the product appears with the next line
BEFORE_CLOSE = 0.8  # pause before the closing line (the end lockup comes in during it)
TAIL = 2.2          # quiet hold on the end lockup after the last word
FADE_OUT = 0.8


def run(args: list[str]) -> str:
    return subprocess.run(args, capture_output=True, text=True, check=True).stderr


def trim(src: Path, dst: Path) -> None:
    af = ("silenceremove=start_periods=1:start_threshold=-45dB:start_silence=0.03,"
          "areverse,silenceremove=start_periods=1:start_threshold=-45dB:start_silence=0.05,areverse")
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", str(src), "-af", af, "-ar", "48000", "-ac", "1", str(dst)], check=True)


def duration(p: Path) -> float:
    out = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", str(p)],
                         capture_output=True, text=True, check=True).stdout
    return float(out.strip())


def speech_end(p: Path) -> float:
    """End of the last word: a silence (-40 dB, 0.2 s) that runs to the end of the file starts there."""
    d = duration(p)
    log = run(["ffmpeg", "-v", "info", "-i", str(p), "-af", "silencedetect=n=-40dB:d=0.2", "-f", "null", "-"])
    starts = [float(x) for x in re.findall(r"silence_start: ([0-9.]+)", log)]
    ends = [float(x) for x in re.findall(r"silence_end: ([0-9.]+)", log)]
    if len(starts) > len(ends):  # the last silence did not end before the file did
        return starts[-1]
    if starts and ends and ends[-1] >= d - 0.06:  # ffmpeg closes a silence at the end of the file
        return starts[-1]
    return d


def main() -> None:
    lines = json.loads((PROJECT / "narration" / ID / "narration.json").read_text(encoding="utf-8"))["lines"]
    work = ROOT / "voice-trim"
    work.mkdir(exist_ok=True)
    t = LEAD
    placed = []
    for i, line in enumerate(lines):
        wav = work / f"{line['id']}.wav"
        trim(PROJECT / "public" / ID / "voice-raw" / f"{line['id']}.mp3", wav)
        if i == 1:
            t += OPEN_TO_PRODUCT - GAP
        if line["id"] == "close":
            t += BEFORE_CLOSE - GAP
        start = round(t * FPS) / FPS
        end = start + speech_end(wav)
        placed.append({"id": line["id"], "text": line["text"], "file": wav, "start": start, "end": end, "length": duration(wav)})
        t = end + GAP
    total = placed[-1]["end"] + TAIL
    total_frames = round(total * FPS)

    # Mix: each take delayed to its start, then two-pass loudnorm to -16 LUFS integrated, -1.5 dBTP.
    inputs, chains = [], []
    for k, p in enumerate(placed):
        inputs += ["-i", str(p["file"])]
        ms = round(p["start"] * 1000)
        chains.append(f"[{k}:a]adelay={ms}|{ms},apad=whole_dur={total:.3f}[a{k}]")
    mix = "".join(f"[a{k}]" for k in range(len(placed))) + f"amix=inputs={len(placed)}:normalize=0:duration=longest,atrim=0:{total:.3f}[m]"
    raw = ROOT / "voice-mix-raw.wav"
    subprocess.run(["ffmpeg", "-v", "error", "-y", *inputs, "-filter_complex", ";".join(chains + [mix]), "-map", "[m]",
                    "-ar", "48000", "-ac", "1", str(raw)], check=True)
    log = run(["ffmpeg", "-v", "info", "-i", str(raw), "-af", "loudnorm=I=-16:TP=-1.5:LRA=11:print_format=json", "-f", "null", "-"])
    m = json.loads(log[log.rindex("{"):log.rindex("}") + 1])
    af = (f"loudnorm=I=-16:TP=-1.5:LRA=11:measured_I={m['input_i']}:measured_TP={m['input_tp']}:measured_LRA={m['input_lra']}:"
          f"measured_thresh={m['input_thresh']}:offset={m['target_offset']}:linear=true,"
          f"afade=t=out:st={total - FADE_OUT:.3f}:d={FADE_OUT}")
    out = PROJECT / "public" / ID / "voice.wav"
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", str(raw), "-af", af, "-ar", "48000", "-ac", "2", str(out)], check=True)
    raw.unlink()

    timeline = {
        "fps": FPS,
        "totalFrames": total_frames,
        "lines": [{"id": p["id"], "text": p["text"], "start": round(p["start"] * FPS), "end": round(p["end"] * FPS)} for p in placed],
    }
    (PROJECT / "src" / "compositions" / ID / "timeline.json").write_text(json.dumps(timeline, indent=2), encoding="utf-8")
    for p in placed:
        print(f"{p['id']:9s} {p['start']:6.2f} - {p['end']:6.2f}  ({p['end'] - p['start']:.2f} s)")
    print(f"total {total:.2f} s, {total_frames} frames; loudness in {m['input_i']} LUFS -> -16")


if __name__ == "__main__":
    main()
