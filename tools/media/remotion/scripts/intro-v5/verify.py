"""Check the v5 edit, and optionally the streams of an owner-approved final export."""
import argparse
import hashlib
import json
import subprocess
import wave
from array import array
from fractions import Fraction
from pathlib import Path

PROJECT = Path(__file__).resolve().parents[2]
ORDER = ["opening", "mcp", "indexing", "embeddings", "search", "graph", "library", "models", "chat", "end"]


def read(path: Path):
    return json.loads(path.read_text(encoding="utf-8"))


def require(condition: bool, message: str) -> None:
    if not condition:
        raise SystemExit(message)


def check_voice_joins(audio: wave.Wave_read, takes: list[dict], fps: int) -> None:
    rate = audio.getframerate()
    for previous, following in zip(takes, takes[1:]):
        end = previous["end"] / fps
        start = following["start"] / fps
        if previous["id"] == "load":
            require(start - end <= 0.9, "The GPU-to-chat pause exceeds 0.9 seconds")
        # Allow for frame rounding and the take's 75 ms tapered tail. An isolated
        # syllable in between scheduled lines must fail even when the timings look right.
        first, last = round((end + 0.13) * rate), round((start - 0.08) * rate)
        if last > first:
            audio.setpos(first)
            samples = array("h", audio.readframes(last - first))
            require(max(map(abs, samples), default=0) < 328,
                    f"Unexpected sound between {previous['id']} and {following['id']}")


def check_mcp_example() -> None:
    proof = read(PROJECT / "src/compositions/intro-v5/mcp-example.json")
    hit, document = proof["search"]["hit"], proof["document"]
    args = document["arguments"]
    require((proof["search"]["tool"], document["tool"], proof["transport"])
            == ("search_knowledge", "get_document", "stdio"), "Unexpected MCP tools or transport")
    require(args["projectId"] == hit["projectId"] and args["path"] == hit["path"], "MCP document differs from the hit")
    require(hit["startLine"] <= document["startLine"] == args["startLine"]
            <= document["endLine"] == args["endLine"] <= hit["endLine"], "MCP excerpt is outside the cited passage")
    require(len(document["content"].splitlines()) == document["endLine"] - document["startLine"] + 1,
            "MCP excerpt line count differs from the tool reply")


def verify_export(path: Path, frames: int, fps: int) -> None:
    probe = subprocess.check_output(["ffprobe", "-v", "error", "-show_streams", "-of", "json", str(path)])
    streams = json.loads(probe)["streams"]
    video, = [s for s in streams if s["codec_type"] == "video"]
    audio, = [s for s in streams if s["codec_type"] == "audio"]
    require((video["codec_name"], video["width"], video["height"]) == ("h264", 1920, 1080), "Unexpected video format")
    require(Fraction(video["avg_frame_rate"]) == fps and int(video["nb_frames"]) == frames, "Unexpected video timing")
    require((audio["codec_name"], audio["channels"], audio["sample_rate"]) == ("aac", 2, "48000"), "Unexpected audio format")
    for s in (video, audio):
        require(abs(float(s["start_time"])) < 1 / fps, "Stream starts late")
        require(abs(float(s["duration"]) - frames / fps) < 1 / fps, "Stream ends outside the final frame")
    subprocess.run(["ffmpeg", "-v", "error", "-xerror", "-sseof", "-2", "-i", str(path),
                    "-map", "0:v:0", "-map", "0:a:0", "-f", "null", "-"], check=True)
    print("Final H.264 and AAC streams match the timeline. The last two seconds decode cleanly.")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--export", type=Path, help="also check the muxed English MP4")
    args = parser.parse_args()
    script = read(PROJECT / "narration/intro-v5/narration.json")
    cut = read(PROJECT / "src/compositions/intro-v5/timeline.json")
    registry = read(PROJECT.parent / "videos/videos.registry.json")
    comp, = [c for c in registry["compositions"] if c["id"] == "intro-v5"]
    public = PROJECT / comp["publicDir"]
    fps, frames = cut["fps"], cut["totalFrames"]
    seconds = frames / fps
    lines = script["lines"]
    words = sum(len(line.get("say", line["text"]).split()) for line in lines)
    require(200 <= words <= 245 and 85 <= seconds <= 110, "Narration or running time outside the model selection edit")
    require((comp["compositionId"], comp["languages"], comp["theme"]) == ("IntroV5", ["en"], "dark"), "Registry identity")
    require((comp["width"], comp["height"], comp["fps"], fps) == (1920, 1080, 30, 30), "Composition geometry")
    require(abs(comp["durationSeconds"] - seconds) < 0.001, "Registry duration differs from timeline")
    require(ORDER == [line["scene"] for line in lines] == [s["id"] for s in cut["scenes"]]
            == [s["id"] for s in comp["scenes"]], "Scene order")
    require(cut["overlap"] == 20 and cut["scenes"][0]["from"] == 0, "Opening or overlap")
    previous_voice_end = 0
    for index, (line, placed, scene) in enumerate(zip(lines, cut["lines"], cut["scenes"], strict=True)):
        start, end = placed["start"], placed["end"]
        first, last = scene["from"], scene["from"] + scene["duration"]
        require(line["id"] == scene["line"] == placed["id"] and line["text"] == placed["text"], "Narration mismatch")
        require(previous_voice_end <= start < end and first <= start < end <= last, f"{line['id']} voice placement")
        require([start - first, end - first] == scene["voice"], f"{line['id']} voice offsets")
        boundary = cut["scenes"][index + 1]["from"] + cut["overlap"] if index + 1 < len(lines) else frames
        require(last == boundary and scene["pace"] > 0, f"{line['id']} scene boundary")
        previous_voice_end = end
    gpu = next(s for s in cut["scenes"] if s["id"] == "models")
    require(18 <= gpu["duration"] / fps <= 24, "GPU hero duration")
    for item in comp["inputs"]:
        path = public / item["path"]
        require(path.is_file(), f"Missing {path}. Run npm run fetch-inputs -- intro-v5.")
        with path.open("rb") as source:
            require(hashlib.file_digest(source, "sha256").hexdigest() == item["sha256"], f"Changed input: {path}")
    require(cut["timing"] == "measured" and not cut["silent"], "A measured voice timeline is required for export")
    mix = next(item for item in comp["inputs"] if item["path"] == comp["render"]["muxAudio"])
    require(cut["voiceSha256"] == mix["sha256"], "Studio must use the current narration mix")
    check_mcp_example()
    with wave.open(str(public / comp["render"]["muxAudio"])) as audio:
        require((audio.getnchannels(), audio.getframerate(), audio.getsampwidth()) == (2, 48000, 2), "Unexpected WAV format")
        require(abs(audio.getnframes() / audio.getframerate() - seconds) < 0.001, "WAV and picture durations differ")
        check_voice_joins(audio, cut["lines"], fps)
    print(f"{words} spoken words, {len(lines)} measured takes, {frames} frames at {fps} fps ({seconds:.3f} s). "
          f"All {len(comp['inputs'])} inputs match their registry checksums.")
    if args.export:
        verify_export(args.export, frames, fps)


if __name__ == "__main__":
    main()
