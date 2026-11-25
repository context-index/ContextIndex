"""Voice track and timeline of the tutorial (no API calls).

Places each trimmed take (voice-trim/<id>.wav, from scripts/voice.py) where the recorder started its step (src/events.json,
`lines`), shifted by the opening lockup (PRE frames) and a short LEAD, mixes them into public/voice.wav, levels the track to
-16 LUFS integrated (two-pass loudnorm, true peak -1.5 dBTP) and writes src/timeline.json (pre, total frames, where each line plays).

Usage: python scripts/build-audio.py
"""
import json
import subprocess
from pathlib import Path

PROJECT = Path(__file__).resolve().parents[2]  # tools/media/remotion
ID = "tutorial-load-chat-model"
ROOT = PROJECT / "out" / ID  # work folder (trimmed takes, intermediate mixes); not in Git
ROOT.mkdir(parents=True, exist_ok=True)
FPS = 30
PRE = 54        # frames of the opening lockup before the recording appears
LEAD = 0.25     # a line starts this long after its step started (the picture leads a little)
POST = 2.6      # seconds of the end lockup after the recording, the last 0.7 s fading to black


def main() -> None:
    voice = json.loads((PROJECT / "src" / "compositions" / ID / "voice.json").read_text(encoding="utf-8"))["lines"]
    events = json.loads((PROJECT / "src" / "compositions" / ID / "events.json").read_text(encoding="utf-8"))
    starts = {l["id"]: l["t"] for l in events["lines"]}
    total_frames = PRE + events["clipFrames"] + round(POST * FPS)
    total = total_frames / FPS
    placed = []
    for v in voice:
        start = PRE / FPS + starts[v["id"]] + LEAD
        placed.append({**v, "start": round(start, 3), "end": round(start + v["duration"], 3)})
    for a, b in zip(placed, placed[1:]):
        if b["start"] < a["end"] + 0.25:
            print(f"warning: {b['id']} starts {a['end'] - b['start']:.2f} s before {a['id']} ends")

    inputs, chains = [], []
    for k, p in enumerate(placed):
        inputs += ["-i", str(ROOT / p["file"])]
        ms = round(p["start"] * 1000)
        chains.append(f"[{k}:a]adelay={ms}|{ms},apad=whole_dur={total:.3f}[a{k}]")
    mix = "".join(f"[a{k}]" for k in range(len(placed))) + f"amix=inputs={len(placed)}:normalize=0:duration=longest,atrim=0:{total:.3f}[m]"
    raw = ROOT / "voice-mix-raw.wav"
    subprocess.run(["ffmpeg", "-v", "error", "-y", *inputs, "-filter_complex", ";".join(chains + [mix]), "-map", "[m]",
                    "-ar", "48000", "-ac", "1", str(raw)], check=True)
    log = subprocess.run(["ffmpeg", "-v", "info", "-i", str(raw), "-af", "loudnorm=I=-16:TP=-1.5:LRA=11:print_format=json", "-f", "null", "-"],
                         capture_output=True, text=True).stderr
    m = json.loads(log[log.rindex("{"):log.rindex("}") + 1])
    af = (f"loudnorm=I=-16:TP=-1.5:LRA=11:measured_I={m['input_i']}:measured_TP={m['input_tp']}:measured_LRA={m['input_lra']}:"
          f"measured_thresh={m['input_thresh']}:offset={m['target_offset']}:linear=true")
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", str(raw), "-af", af, "-ar", "48000", "-ac", "2", str(PROJECT / "public" / ID / "voice.wav")], check=True)
    raw.unlink()

    timeline = {"fps": FPS, "pre": PRE, "totalFrames": total_frames,
                "lines": [{"id": p["id"], "text": p["text"], "start": p["start"], "end": p["end"]} for p in placed]}
    (PROJECT / "src" / "compositions" / ID / "timeline.json").write_text(json.dumps(timeline, indent=2), encoding="utf-8")
    for p in placed:
        print(f"{p['id']:8s} {p['start']:6.2f} - {p['end']:6.2f}  {p['text']}")
    print(f"total {total:.2f} s, {total_frames} frames; loudness in {m['input_i']} LUFS -> -16")


if __name__ == "__main__":
    main()
