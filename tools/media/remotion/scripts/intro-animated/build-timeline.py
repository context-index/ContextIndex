"""Voice track and scene timeline of the v5 intro (no API calls).

Reads voice-raw/<id>.mp3 (the Jesse takes of v4, one per line, scripts/narration.json), trims the silence at both ends, places the
lines one after another, mixes them into public/voice.wav, levels the track to -16 LUFS integrated (two-pass loudnorm, true peak
-1.5 dBTP) and writes src/timeline.json: one scene per line (v2's scene rule: the scene starts LEAD frames before its line, neighbouring
scenes overlap by OVERLAP frames), each scene's pace (how much slower its choreography runs) and the pauses inside each line.

Usage: python scripts/build-timeline.py
"""
import json
import re
import subprocess
from pathlib import Path

PROJECT = Path(__file__).resolve().parents[2]  # tools/media/remotion
ID = "intro-animated"
ROOT = PROJECT / "out" / ID  # work folder (trimmed takes, intermediate mixes); not in Git
ROOT.mkdir(parents=True, exist_ok=True)
FPS = 30
OVERLAP = 20            # frames two neighbouring scenes overlap (cross-fade with push and blur, as in v2)
SCENE_LEAD = 16         # a product scene starts this many frames before its line
END_LEAD = 26           # the end card starts this many frames before the closing line
FIRST = 1.0             # the mark assembles alone for this long before the first word
GAP = 0.6               # pause between two lines
OPEN_TO_PRODUCT = 1.3   # pause after "This is ContextIndex." (the tagline holds) before the product
BEFORE_CLOSE = 0.8      # pause before the closing line
TAIL = 2.2              # hold on the end card after the last word
FADE_OUT = 0.8
HOLD = 24               # a scene's choreography ends this many frames before its cross-fade starts
MAX_PACE = 2.2

# Scene ids per line, the kicker shown above the window, and the length of each scene's choreography in scene frames
# (the components in src/scenes are written in these frames; `pace` stretches them to the scene's real length).
SCENES = {
    "open": ("opening", 80),
    "overview": ("overview", 120),
    "indexing": ("indexing", 100),
    "search": ("search", 150),
    "graph": ("graph", 110),
    "impact": ("impact", 90),
    "chat": ("chat", 150),
    "mcp": ("mcp", 120),
    "hardware": ("hardware", 130),
    "close": ("end", 40),
}


def ffmpeg(args: list[str]) -> str:
    return subprocess.run(["ffmpeg", "-hide_banner", *args], capture_output=True, text=True, check=True).stderr


def trim(src: Path, dst: Path) -> None:
    af = ("silenceremove=start_periods=1:start_threshold=-45dB:start_silence=0.03,"
          "areverse,silenceremove=start_periods=1:start_threshold=-45dB:start_silence=0.05,areverse")
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", str(src), "-af", af, "-ar", "48000", "-ac", "1", str(dst)], check=True)


def duration(p: Path) -> float:
    out = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", str(p)],
                         capture_output=True, text=True, check=True).stdout
    return float(out.strip())


def silences(p: Path) -> list[tuple[float, float]]:
    log = ffmpeg(["-v", "info", "-i", str(p), "-af", "silencedetect=n=-40dB:d=0.12", "-f", "null", "-"])
    starts = [float(x) for x in re.findall(r"silence_start: ([0-9.]+)", log)]
    ends = [float(x) for x in re.findall(r"silence_end: ([0-9.]+)", log)]
    return list(zip(starts, ends + [duration(p)] * (len(starts) - len(ends))))


def speech_end(p: Path) -> float:
    d = duration(p)
    s = silences(p)
    if s and s[-1][1] >= d - 0.06:
        return s[-1][0]
    return d


def main() -> None:
    lines = json.loads((PROJECT / "narration" / ID / "narration.json").read_text(encoding="utf-8"))["lines"]
    work = ROOT / "voice-trim"
    work.mkdir(exist_ok=True)
    t = FIRST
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
        pauses = [(a, b) for a, b in silences(wav) if b < speech_end(wav) - 0.05]
        placed.append({"id": line["id"], "text": line["text"], "file": wav, "start": start, "end": end, "pauses": pauses})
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
    log = ffmpeg(["-v", "info", "-i", str(raw), "-af", "loudnorm=I=-16:TP=-1.5:LRA=11:print_format=json", "-f", "null", "-"])
    m = json.loads(log[log.rindex("{"):log.rindex("}") + 1])
    af = (f"loudnorm=I=-16:TP=-1.5:LRA=11:measured_I={m['input_i']}:measured_TP={m['input_tp']}:measured_LRA={m['input_lra']}:"
          f"measured_thresh={m['input_thresh']}:offset={m['target_offset']}:linear=true,"
          f"afade=t=out:st={total - FADE_OUT:.3f}:d={FADE_OUT}")
    out = PROJECT / "public" / ID / "voice.wav"
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", str(raw), "-af", af, "-ar", "48000", "-ac", "2", str(out)], check=True)
    raw.unlink()

    # Scenes: one per line. The opening starts at frame 0; product scenes SCENE_LEAD frames before their line; the end card
    # END_LEAD frames before the closing line. Each scene lasts until OVERLAP frames after the next one starts.
    froms = []
    for i, p in enumerate(placed):
        f0 = round(p["start"] * FPS)
        froms.append(0 if i == 0 else f0 - (END_LEAD if p["id"] == "close" else SCENE_LEAD))
    scenes = []
    for i, p in enumerate(placed):
        sid, anim = SCENES[p["id"]]
        last = i == len(placed) - 1
        dur = (total_frames if last else froms[i + 1] + OVERLAP) - froms[i]
        pace = min(MAX_PACE, max(1.0, (dur - (0 if last else OVERLAP) - HOLD) / anim))
        voice_at = round(p["start"] * FPS) - froms[i]
        scenes.append({
            "id": sid,
            "line": p["id"],
            "from": froms[i],
            "duration": dur,
            "pace": round(pace, 3),
            "voice": [voice_at, round(p["end"] * FPS) - froms[i]],
            # Pauses inside the line (commas), in frames from the scene start: choreography beats.
            "pauses": [[voice_at + round(a * FPS), voice_at + round(b * FPS)] for a, b in p["pauses"]],
        })
    timeline = {
        "fps": FPS,
        "overlap": OVERLAP,
        "totalFrames": total_frames,
        "scenes": scenes,
        "lines": [{"id": p["id"], "text": p["text"], "start": round(p["start"] * FPS), "end": round(p["end"] * FPS)} for p in placed],
    }
    (PROJECT / "src" / "compositions" / ID / "timeline.json").write_text(json.dumps(timeline, indent=2), encoding="utf-8")
    for p, s in zip(placed, scenes):
        print(f"{p['id']:9s} voice {p['start']:6.2f}-{p['end']:6.2f}  scene {s['from']:4d}+{s['duration']:4d}  pace {s['pace']:.2f}  pauses {s['pauses']}")
    print(f"total {total:.2f} s, {total_frames} frames; loudness in {m['input_i']} LUFS -> -16")


if __name__ == "__main__":
    main()
