"""Voice track and scene timeline of the intro tour (no API calls).

Reads public/intro-tour/voice-raw/<id>.mp3 (one ElevenLabs take per line of narration/intro-tour/narration.json), trims the silence
at both ends, shortens long pauses inside a take to MAX_PAUSE, places the lines one after another, mixes them into public/intro-tour/voice.wav, levels the track to -16 LUFS
integrated (two-pass loudnorm, true peak -1.5 dBTP) and writes src/compositions/intro-tour/timeline.json: one scene per line (v2's
rule: a product scene starts SCENE_LEAD frames before its line, neighbouring scenes overlap by OVERLAP frames), each scene's pace (how
much slower its choreography runs than written) and the pauses inside each line (choreography beats).

Without takes (`--silent`), the same timeline is built from an estimate of each line's length (WORDS_PER_SECOND) and no voice track is
written: the picture can be timed and reviewed before any character is spent.

Usage: python scripts/intro-tour/build-timeline.py [--silent]
       python scripts/intro-tour/build-timeline.py --intro intro-v5 [--silent]
"""
import argparse
import hashlib
import json
import re
import subprocess
from pathlib import Path

PROJECT = Path(__file__).resolve().parents[2]  # tools/media/remotion
ID = "intro-tour"
FPS = 30
OVERLAP = 20            # frames two neighbouring scenes overlap (cross-fade with push and blur, as in v2)
SCENE_LEAD = 16         # a product scene starts this many frames before its line
END_LEAD = 26           # the end card starts this many frames before the closing line
FIRST = 0.8             # the mark assembles alone for this long before the first word
GAP = 0.5               # pause between two lines
OPEN_TO_PRODUCT = 0.9   # pause after the opening line (the tagline holds) before the first product scene
BEFORE_CLOSE = 0.7      # pause before the closing line
TAIL = 2.3              # hold on the end card after the last word
MAX_PAUSE = 0.4         # a pause inside a take (between sentences) is shortened to this length (owner: about 1.5 minutes)
FADE_OUT = 0.8
HOLD = 24               # a scene's choreography ends this many frames before its cross-fade starts
MAX_PACE = 2.6
WORDS_PER_SECOND = 2.6  # estimate for --silent

# Length of each scene's choreography in scene frames (the components in scenes/ are written in these frames; `pace` stretches them
# to the scene's real length).
ANIM = {
    "opening": 80, "sources": 130, "search": 130, "graph": 130, "impact": 100, "chat": 130, "models": 110, "agents": 150, "end": 40,
}


def ffmpeg(args: list[str]) -> str:
    return subprocess.run(["ffmpeg", "-hide_banner", *args], capture_output=True, text=True, check=True).stderr


def trim(src: Path, dst: Path) -> None:
    af = ("silenceremove=start_periods=1:start_threshold=-45dB:start_silence=0.03,"
          "areverse,silenceremove=start_periods=1:start_threshold=-45dB:start_silence=0.05,areverse")
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", str(src), "-af", af, "-ar", "48000", "-ac", "1", str(dst)], check=True)
    # Pauses inside the take longer than MAX_PAUSE: the middle of each is cut out, so MAX_PAUSE of quiet stays around the breath.
    cuts = [(a + MAX_PAUSE / 2, b - MAX_PAUSE / 2) for a, b in silences(dst) if b - a > MAX_PAUSE and b < duration(dst) - 0.05]
    if cuts:
        keep = "+".join(f"between(t,{a:.3f},{b:.3f})" for a, b in cuts)
        tmp = dst.with_suffix(".tmp.wav")
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", str(dst), "-af", f"aselect='not({keep})',asetpts=N/SR/TB", str(tmp)], check=True)
        tmp.replace(dst)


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
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--intro", choices=(ID, "intro-v5"), default=ID)
    parser.add_argument("--silent", action="store_true")
    args = parser.parse_args()
    silent = args.silent
    v5 = args.intro == "intro-v5"
    choreography = {"opening": 80, "mcp": 190, "indexing": 220, "embeddings": 260, "search": 220, "graph": 220,
                    "library": 180, "models": 300, "chat": 220, "end": 40} if v5 else ANIM
    gap, opening_gap, closing_gap = (0.38, 0.7, 0.68) if v5 else (GAP, OPEN_TO_PRODUCT, BEFORE_CLOSE)
    public = PROJECT / "public" / args.intro
    root = PROJECT / "out" / args.intro
    root.mkdir(parents=True, exist_ok=True)
    lines = json.loads((PROJECT / "narration" / args.intro / "narration.json").read_text(encoding="utf-8"))["lines"]
    work = root / "voice-trim"
    work.mkdir(exist_ok=True)
    t = 0.55 if v5 else FIRST
    placed = []
    for i, line in enumerate(lines):
        if i == 1:
            t += opening_gap - gap
        if line["scene"] == "end":
            t += closing_gap - gap
        start = round(t * FPS) / FPS
        if silent:
            spoken = line.get("say", line["text"]) if v5 else line["text"]
            length, pauses, wav = len(spoken.split()) / (2.7 if v5 else WORDS_PER_SECOND), [], None
        else:
            wav = work / f"{line['id']}.wav"
            trim(public / "voice-raw" / f"{line['id']}.mp3", wav)
            length = speech_end(wav)
            pauses = [(a, b) for a, b in silences(wav) if b < length - 0.05]
        placed.append({"id": line["id"], "scene": line["scene"], "text": line["text"], "file": wav, "start": start,
                       "end": start + length, "pauses": pauses})
        t = start + length + gap + line.get("holdAfterFrames", 0) / FPS
    total = placed[-1]["end"] + (1.8 if v5 else TAIL)
    total_frames = round(total * FPS)
    if v5:
        total = total_frames / FPS  # the WAV and encoded picture end on the same frame

    loudness = "n/a (silent)"
    if not silent:
        # Mix: each take delayed to its start, then two-pass loudnorm to -16 LUFS integrated, -1.5 dBTP, and a fade at the end.
        inputs, chains = [], []
        for k, p in enumerate(placed):
            inputs += ["-i", str(p["file"])]
            ms = round(p["start"] * 1000)
            end_trim = ""
            if v5:
                # Keep the final consonant and taper the room tone. A TTS take can contain a separate
                # sound after its measured speech window, even when the scheduled voice line has ended.
                cutoff = p["end"] - p["start"] + 0.075
                end_trim = f"atrim=end={cutoff:.6f},afade=t=out:st={cutoff - 0.025:.6f}:d=0.025,"
            chains.append(f"[{k}:a]{end_trim}adelay={ms}|{ms},apad=whole_dur={total:.3f}[a{k}]")
        mix = "".join(f"[a{k}]" for k in range(len(placed))) + f"amix=inputs={len(placed)}:normalize=0:duration=longest,atrim=0:{total:.3f}[m]"
        raw = root / "voice-mix-raw.wav"
        subprocess.run(["ffmpeg", "-v", "error", "-y", *inputs, "-filter_complex", ";".join(chains + [mix]), "-map", "[m]",
                        "-ar", "48000", "-ac", "1", str(raw)], check=True)
        log = ffmpeg(["-v", "info", "-i", str(raw), "-af", "loudnorm=I=-16:TP=-1.5:LRA=11:print_format=json", "-f", "null", "-"])
        m = json.loads(log[log.rindex("{"):log.rindex("}") + 1])
        af = (f"loudnorm=I=-16:TP=-1.5:LRA=11:measured_I={m['input_i']}:measured_TP={m['input_tp']}:measured_LRA={m['input_lra']}:"
              f"measured_thresh={m['input_thresh']}:offset={m['target_offset']}:linear=true,"
              f"afade=t=out:st={total - FADE_OUT:.3f}:d={FADE_OUT}")
        out = public / "voice.wav"
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", str(raw), "-af", af, "-ar", "48000", "-ac", "2", str(out)], check=True)
        raw.unlink()
        loudness = f"{m['input_i']} LUFS -> -16"

    # Scenes: one per line. The opening starts at frame 0; product scenes SCENE_LEAD frames before their line; the end card END_LEAD
    # frames before the closing line. Each scene lasts until OVERLAP frames after the next one starts.
    froms = []
    for i, p in enumerate(placed):
        f0 = round(p["start"] * FPS)
        froms.append(0 if i == 0 else f0 - (END_LEAD if p["scene"] == "end" else SCENE_LEAD))
    scenes = []
    for i, p in enumerate(placed):
        last = i == len(placed) - 1
        dur = (total_frames if last else froms[i + 1] + OVERLAP) - froms[i]
        pace = min(MAX_PACE, max(1.0, (dur - (0 if last else OVERLAP) - HOLD) / choreography[p["scene"]]))
        voice_at = round(p["start"] * FPS) - froms[i]
        scenes.append({
            "id": p["scene"],
            "line": p["id"],
            "from": froms[i],
            "duration": dur,
            "pace": round(pace, 3),
            "voice": [voice_at, round(p["end"] * FPS) - froms[i]],
            "pauses": [[voice_at + round(a * FPS), voice_at + round(b * FPS)] for a, b in p["pauses"]],
        })
    timeline = {
        "fps": FPS,
        "overlap": OVERLAP,
        "totalFrames": total_frames,
        "silent": silent,
        "scenes": scenes,
        "lines": [{"id": p["id"], "text": p["text"], "start": round(p["start"] * FPS), "end": round(p["end"] * FPS)} for p in placed],
    }
    if v5:
        timeline["timing"] = "provisional" if silent else "measured"
        timeline["voiceSha256"] = None
        if not silent:
            with (public / "voice.wav").open("rb") as voice:
                timeline["voiceSha256"] = hashlib.file_digest(voice, "sha256").hexdigest()
    (PROJECT / "src" / "compositions" / args.intro / "timeline.json").write_text(json.dumps(timeline, indent=2) + "\n", encoding="utf-8")
    for p, s in zip(placed, scenes):
        print(f"{p['id']:10s} voice {p['start']:6.2f}-{p['end']:6.2f}  scene {s['from']:4d}+{s['duration']:4d}  pace {s['pace']:.2f}")
    print(f"total {total:.2f} s, {total_frames} frames; loudness {loudness}")


if __name__ == "__main__":
    main()
