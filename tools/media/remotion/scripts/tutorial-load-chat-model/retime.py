"""Shortens the wait during the first-load GPU self-test (no API calls).

On an idle machine the self-test takes about 3 s; on a busy one it can take 15 s or more, which leaves the voice silent. This
plays that part of the recording faster (only while nothing but the progress bar moves: from 1 s after the self-test phase
starts to 0.8 s before the model is ready), so the load step ends about when its line does, and marks it in the events so
the composition shows a small fast-forward badge for exactly that span. Everything after it moves earlier by the time saved.

Reads recorder/clip-raw.mp4 and src/events-raw.json (from recorder/rec.mjs); writes public/clip.mp4 and src/events.json.
Usage: python scripts/retime.py
"""
import json
import subprocess
from pathlib import Path

PROJECT = Path(__file__).resolve().parents[2]  # tools/media/remotion
ID = "tutorial-load-chat-model"
ROOT = PROJECT / "out" / ID  # work folder (trimmed takes, intermediate mixes); not in Git
ROOT.mkdir(parents=True, exist_ok=True)
GAP = 0.9  # the recorder's pause after a line


def main() -> None:
    ev = json.loads((PROJECT / "src" / "compositions" / ID / "events-raw.json").read_text(encoding="utf-8"))
    voice = {l["id"]: l["duration"] for l in json.loads((PROJECT / "src" / "compositions" / ID / "voice.json").read_text(encoding="utf-8"))["lines"]}
    fps = ev["fps"]
    src = PROJECT / "recorder" / ID / "clip-raw.mp4"
    dst = PROJECT / "public" / ID / "clip.mp4"
    phases = ev.get("phases", [])
    st = next((p["t"] for p in phases if p["phase"] == "self-test"), None)
    ready = next((p["t"] for p in phases if p["phase"] == "ready"), None)
    lines = {l["id"]: l["t"] for l in ev["lines"]}
    order = [l["id"] for l in ev["lines"]]
    nxt = order[order.index("load") + 1]
    over = lines[nxt] - (lines["load"] + voice["load"] + GAP + 0.6)  # seconds the load step ran past its line
    a = st + 1.0 if st is not None else None
    b = ready - 0.8 if ready is not None else None
    if a is None or b is None or b - a < 1.5 or over < 0.5:
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", str(src), "-c", "copy", str(dst)], check=True)
        ev["speed"] = []
        print("no speed-up needed")
    else:
        span = b - a
        keep = max(span - over, 1.2)  # the span's new length
        factor = span / keep
        # Whole frames: cut points on the frame grid.
        fa, fb = round(a * fps), round(b * fps)
        a, b = fa / fps, fb / fps
        span = b - a
        keep = round(span / factor * fps) / fps
        factor = span / keep
        vf = (f"[0:v]trim=end_frame={fa},setpts=PTS-STARTPTS[p0];"
              f"[0:v]trim=start_frame={fa}:end_frame={fb},setpts=(PTS-STARTPTS)/{factor:.6f},fps={fps}[p1];"
              f"[0:v]trim=start_frame={fb},setpts=PTS-STARTPTS[p2];[p0][p1][p2]concat=n=3:v=1:a=0,fps={fps}[v]")
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", str(src), "-filter_complex", vf, "-map", "[v]", "-c:v", "libx264",
                        "-preset", "slow", "-crf", "12", "-pix_fmt", "yuv420p", "-r", str(fps), str(dst)], check=True)

        def remap(t: float) -> float:
            if t <= a:
                return t
            if t <= b:
                return a + (t - a) / factor
            return t - span + keep

        for key in ("pointer", "clicks", "focus", "labels", "lines", "zoom", "phases"):
            for o in ev.get(key, []):
                for k in ("t", "t0", "t1"):
                    if isinstance(o.get(k), (int, float)):
                        o[k] = round(remap(o[k]), 3)
        ev["speed"] = [{"t0": round(a, 3), "t1": round(a + keep, 3), "factor": round(factor, 2)}]
        print(f"self-test wait {span:.2f} s -> {keep:.2f} s ({factor:.2f}x) at {a:.2f} s; saved {span - keep:.2f} s")
    frames = subprocess.run(["ffprobe", "-v", "error", "-count_frames", "-select_streams", "v:0", "-show_entries",
                             "stream=nb_read_frames", "-of", "csv=p=0", str(dst)], capture_output=True, text=True, check=True).stdout
    ev["clipFrames"] = int(frames.strip())
    (PROJECT / "src" / "compositions" / ID / "events.json").write_text(json.dumps(ev, indent=1), encoding="utf-8")
    print(f"clip {ev['clipFrames']} frames")


if __name__ == "__main__":
    main()
