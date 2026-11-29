"""ElevenLabs voice-over of the intro tour: one take per line of narration/intro-tour/narration.json (voice and settings there).

Usage:
  python scripts/intro-tour/eleven.py usage              # plan, characters used / limit, and whether the voice is usable (no generation)
  python scripts/intro-tour/eleven.py speak              # one take per line into public/intro-tour/voice-raw/<id>.mp3 (skips takes that exist)
  python scripts/intro-tour/eleven.py speak --redo <id>  # one retry of a broken take
  python scripts/intro-tour/eleven.py speak --intro intro-v5  # separate script, takes and track

The monthly character budget is small (free plan): generate only when the script is final, and reuse the takes on the media-assets
branch (intro-tour/voice-raw/) whenever the text has not changed. The API key is read from the environment variable
ELEVENLABS_API_KEY (via PowerShell from the user environment when the shell has no copy); it is never printed or written anywhere.
"""
import argparse
import json
import os
import subprocess
import sys
from pathlib import Path

import requests

PROJECT = Path(__file__).resolve().parents[2]  # tools/media/remotion
ID = "intro-tour"
API = "https://api.elevenlabs.io/v1"
FORMAT = "mp3_44100_128"


def narration(intro: str = ID) -> dict:
    return json.loads((PROJECT / "narration" / intro / "narration.json").read_text(encoding="utf-8"))


def key() -> str:
    k = os.environ.get("ELEVENLABS_API_KEY")
    if not k:
        k = subprocess.run(
            ["powershell", "-NoProfile", "-Command", "[Environment]::GetEnvironmentVariable('ELEVENLABS_API_KEY','User')"],
            capture_output=True, text=True).stdout.strip()
    if not k:
        sys.exit("ELEVENLABS_API_KEY is not set")
    return k


def usage(k: str) -> dict:
    r = requests.get(f"{API}/user/subscription", headers={"xi-api-key": k}, timeout=30)
    r.raise_for_status()
    j = r.json()
    return {"tier": j.get("tier"), "used": j.get("character_count"), "limit": j.get("character_limit")}


def voice_ok(k: str, voice_id: str) -> str:
    r = requests.get(f"{API}/voices/{voice_id}", headers={"xi-api-key": k}, timeout=30)
    if r.status_code != 200:
        return f"HTTP {r.status_code}"
    j = r.json()
    return f"{j.get('name')} ({j.get('category')})"


def speak(k: str, redo: str | None, intro: str = ID) -> None:
    n = narration(intro)
    voice, lines = n["voice"], n["lines"]
    raw = PROJECT / "public" / intro / "voice-raw"
    raw.mkdir(parents=True, exist_ok=True)
    spoken = [line.get("say", line["text"]) for line in lines]
    for i, line in enumerate(lines):
        out = raw / f"{line['id']}.mp3"
        if redo and line["id"] != redo:
            continue
        if out.exists() and not redo:
            continue
        body = {"text": spoken[i], "model_id": voice["model"], "voice_settings": voice["settings"]}
        # The neighbouring lines give the take its intonation in the flow of the script (not spoken, not billed).
        if i > 0:
            body["previous_text"] = spoken[i - 1]
        if i + 1 < len(lines):
            body["next_text"] = spoken[i + 1]
        r = requests.post(f"{API}/text-to-speech/{voice['id']}", params={"output_format": FORMAT},
                          headers={"xi-api-key": k, "Content-Type": "application/json", "Accept": "audio/mpeg"},
                          json=body, timeout=120)
        if r.status_code != 200:
            sys.exit(f"{line['id']}: HTTP {r.status_code} {r.text[:300]}")
        temp = out.with_suffix(".part")
        temp.write_bytes(r.content)
        temp.replace(out)
        print(f"{line['id']}: {len(spoken[i])} chars, {len(r.content) // 1024} KB")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("usage", "speak"), nargs="?", default="usage")
    parser.add_argument("--intro", choices=(ID, "intro-v5"), default=ID)
    parser.add_argument("--redo", metavar="LINE")
    args = parser.parse_args()
    k = key()
    if args.command == "usage":
        n = narration(args.intro)
        chars = sum(len(line.get("say", line["text"])) for line in n["lines"])
        print({**usage(k), "voice": voice_ok(k, n["voice"]["id"]), "script_chars": chars})
    elif args.command == "speak":
        before = usage(k)["used"]
        speak(k, args.redo, args.intro)
        after = usage(k)["used"]
        print(f"characters billed: {after - before} (used {after})")


if __name__ == "__main__":
    main()
