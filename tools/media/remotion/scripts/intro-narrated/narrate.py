"""Voice-over for the intro: Kokoro text-to-speech (offline), the scene timeline and the subtitles.

Usage:
  python scripts/narrate.py --models <folder with kokoro-v1.0.onnx and voices-v1.0.bin>   # speak + timeline + subtitles
  python scripts/narrate.py --timeline-only                                            # timeline + subtitles from the WAVs

Input: scripts/narration.json (the lines per scene, the voice, the pauses). Output:
  public/voice/<scene>.wav       the narration of one scene (24 kHz mono, 16 bit), sentences joined with a short pause
  public/voice/manifest.json     where each sentence starts and ends inside its scene file
  src/timeline.json              scene start/length/pace in frames and the subtitle cues; src/Intro.tsx reads it
  subtitles/contextindex-intro-v2.en.srt / .vtt

Timing rule per scene (frames at 30 fps): the voice starts `lead` frames after the scene starts; the scene lasts until `tail`
frames after the voice ends (the last `overlap` frames are the cross-fade into the next scene), and at least `minFrames`.
`pace` stretches the scene's own animation (written for the 20 s cut) so that it finishes about a second before the scene
fades out: max 2.0, min 1.0.

Kokoro needs: pip install kokoro-onnx soundfile (kokoro-onnx pulls onnxruntime, phonemizer and espeakng-loader).
"""
import argparse
import json
import math
import re
import shutil
import subprocess
import tempfile
from pathlib import Path

import numpy as np
import soundfile as sf

PROJECT = Path(__file__).resolve().parents[2]  # tools/media/remotion
ID = "intro-narrated"
ROOT = PROJECT / "out" / ID  # work folder (trimmed takes, intermediate mixes); not in Git
ROOT.mkdir(parents=True, exist_ok=True)
VOICE_DIR = PROJECT / "public" / ID / "voice"
RATE = 24000
HOLD = 30  # frames the finished animation is held before the fade-out starts
MAX_PACE = 2.0
LOUDNESS = -16.0  # LUFS of the narration (a usual level for speech in online video)


def trim(x: np.ndarray, threshold: float = 0.004, keep: float = 0.03) -> np.ndarray:
    """Cuts the silence Kokoro leaves around a sentence, keeping `keep` seconds of it."""
    idx = np.where(np.abs(x) > threshold)[0]
    if idx.size == 0:
        return x
    pad = int(keep * RATE)
    return x[max(0, idx[0] - pad): min(len(x), idx[-1] + pad)]


def integrated_loudness(x: np.ndarray) -> float:
    """EBU R128 integrated loudness (LUFS) of a mono signal, measured by ffmpeg's ebur128 filter."""
    ffmpeg = shutil.which("ffmpeg")
    cmd = [ffmpeg] if ffmpeg else ["npx", "remotion", "ffmpeg"]
    with tempfile.TemporaryDirectory() as tmp:
        wav = Path(tmp) / "all.wav"
        sf.write(wav, x, RATE, subtype="FLOAT")
        r = subprocess.run(cmd + ["-hide_banner", "-nostats", "-i", str(wav), "-af", "ebur128", "-f", "null", "-"],
                           capture_output=True, text=True, shell=not ffmpeg)
    found = re.findall(r"I:\s+(-?[\d.]+) LUFS", r.stderr)
    if not found:
        raise RuntimeError("ffmpeg ebur128 gave no loudness:\n" + r.stderr[-2000:])
    return float(found[-1])


def limit(x: np.ndarray, ceiling_db: float = -1.5, window: float = 0.005) -> np.ndarray:
    """Soft peak limiter: the gain follows the peaks over `window` seconds (min-filtered, then smoothed), no hard clipping."""
    ceiling = 10 ** (ceiling_db / 20)
    w = max(1, int(window * RATE))
    peak = np.abs(x)
    need = np.minimum(1.0, ceiling / np.maximum(peak, 1e-9))
    padded = np.pad(need, w, mode="edge")
    view = np.lib.stride_tricks.sliding_window_view(padded, 2 * w + 1)
    held = view.min(axis=1)  # the lowest gain needed anywhere within ±w
    smooth = np.convolve(np.pad(held, w, mode="edge"), np.ones(2 * w + 1) / (2 * w + 1), mode="valid")
    return (x * np.minimum(smooth, need)).astype(np.float32)


def speak(cfg: dict, models: Path) -> None:
    from kokoro_onnx import Kokoro

    kokoro = Kokoro(str(models / "kokoro-v1.0.onnx"), str(models / "voices-v1.0.bin"))
    pause = np.zeros(int(cfg["sentencePause"] * RATE), dtype=np.float32)
    scenes = {}
    for scene in cfg["scenes"]:
        parts = []
        for line in scene["lines"]:
            samples, rate = kokoro.create(line.get("say", line["text"]), voice=cfg["voice"], speed=cfg["speed"], lang=cfg["lang"])
            assert rate == RATE, rate
            parts.append(trim(samples.astype(np.float32)))
        scenes[scene["id"]] = parts

    # One gain for the whole narration, measured as EBU R128 integrated loudness of all sentences together (ffmpeg), so the
    # voice sits at LOUDNESS LUFS; a soft peak limiter keeps the peaks below -1.5 dBFS.
    allspeech = np.concatenate([np.concatenate([p, pause]) for parts in scenes.values() for p in parts])
    gain = 10 ** ((LOUDNESS - integrated_loudness(allspeech)) / 20)

    VOICE_DIR.mkdir(parents=True, exist_ok=True)
    manifest = {"voice": cfg["voice"], "speed": cfg["speed"], "rate": RATE, "loudness": LOUDNESS, "gain": round(gain, 4), "scenes": {}}
    for scene in cfg["scenes"]:
        out, lines, t = [], [], 0.0
        for i, p in enumerate(scenes[scene["id"]]):
            if i:
                out.append(pause)
                t += len(pause) / RATE
            out.append(limit(p * gain))
            lines.append({"start": round(t, 3), "end": round(t + len(p) / RATE, 3)})
            t += len(p) / RATE
        audio = np.concatenate(out)
        # 15 ms fade at both ends: no click where the clip starts or stops.
        f = int(0.015 * RATE)
        audio[:f] *= np.linspace(0, 1, f)
        audio[-f:] *= np.linspace(1, 0, f)
        sf.write(VOICE_DIR / f"{scene['id']}.wav", audio, RATE, subtype="PCM_16")
        manifest["scenes"][scene["id"]] = {"seconds": round(len(audio) / RATE, 3), "lines": lines}
    (VOICE_DIR / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")


def stamp(seconds: float, sep: str) -> str:
    ms = int(round(seconds * 1000))
    h, ms = divmod(ms, 3_600_000)
    m, ms = divmod(ms, 60_000)
    s, ms = divmod(ms, 1000)
    return f"{h:02}:{m:02}:{s:02}{sep}{ms:03}"


def wrap(text: str, width: int = 44) -> list[str]:
    """At most two balanced lines for a subtitle cue."""
    if len(text) <= width:
        return [text]
    words = text.split(" ")
    best = None
    for i in range(1, len(words)):
        a, b = " ".join(words[:i]), " ".join(words[i:])
        score = max(len(a), len(b))
        if best is None or score < best[0]:
            best = (score, [a, b])
    return best[1]


def timeline(cfg: dict) -> None:
    fps, overlap = cfg["fps"], cfg["overlap"]
    manifest = json.loads((VOICE_DIR / "manifest.json").read_text(encoding="utf-8"))
    scenes, cues, start = [], [], 0
    for scene in cfg["scenes"]:
        voice = manifest["scenes"][scene["id"]]
        vframes = math.ceil(voice["seconds"] * fps)
        duration = max(scene["minFrames"], scene["lead"] + vframes + scene["tail"])
        pace = min(MAX_PACE, max(1.0, (duration - overlap - HOLD) / scene["anim"]))
        vstart = start + scene["lead"]
        beats = [scene["lead"] + round(l["start"] * fps) for l in voice["lines"]]
        scenes.append({
            "id": scene["id"],
            "from": start,
            "duration": duration,
            "pace": round(pace, 3),
            "voice": {"src": f"voice/{scene['id']}.wav", "from": vstart, "frames": vframes},
            "beats": beats,
        })
        for line, t in zip(scene["lines"], voice["lines"]):
            cues.append({"start": vstart / fps + t["start"], "end": vstart / fps + t["end"], "text": line["text"]})
        start += duration - overlap
    total = start + overlap
    # Cues stay up a little after the voice and never touch the next one.
    for i, c in enumerate(cues):
        nxt = cues[i + 1]["start"] - 0.1 if i + 1 < len(cues) else total / fps
        c["end"] = round(min(c["end"] + 0.5, nxt), 3)
        c["start"] = round(c["start"] - 0.05, 3)
        c["lines"] = wrap(c["text"])

    out = {"fps": fps, "overlap": overlap, "totalFrames": total, "scenes": scenes, "cues": cues}
    (PROJECT / "src" / "compositions" / ID / "timeline.json").write_text(json.dumps(out, indent=2) + "\n", encoding="utf-8")

    subs = PROJECT / "narration" / ID / "subtitles"
    subs.mkdir(exist_ok=True)
    srt = "".join(f"{i}\n{stamp(c['start'], ',')} --> {stamp(c['end'], ',')}\n" + "\n".join(c["lines"]) + "\n\n" for i, c in enumerate(cues, 1))
    vtt = "WEBVTT\n\n" + "".join(f"{i}\n{stamp(c['start'], '.')} --> {stamp(c['end'], '.')}\n" + "\n".join(c["lines"]) + "\n\n" for i, c in enumerate(cues, 1))
    (subs / "contextindex-intro-v2.en.srt").write_text(srt, encoding="utf-8")
    (subs / "contextindex-intro-v2.en.vtt").write_text(vtt, encoding="utf-8")

    print(f"total {total} frames = {total / fps:.2f} s")
    for s in scenes:
        print(f"  {s['id']:9} from {s['from']:4}  {s['duration']:4} frames ({s['duration'] / fps:5.2f} s)  pace {s['pace']:.2f}  voice {s['voice']['frames'] / fps:5.2f} s  beats {s['beats']}")


def main() -> None:
    p = argparse.ArgumentParser()
    p.add_argument("--models", type=Path, help="folder with kokoro-v1.0.onnx and voices-v1.0.bin")
    p.add_argument("--timeline-only", action="store_true")
    a = p.parse_args()
    cfg = json.loads((PROJECT / "narration" / ID / "narration.json").read_text(encoding="utf-8"))
    if not a.timeline_only:
        if not a.models:
            p.error("--models is required unless --timeline-only")
        speak(cfg, a.models)
    timeline(cfg)


if __name__ == "__main__":
    main()
