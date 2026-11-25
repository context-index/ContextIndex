"""ElevenLabs voice-over of the tutorial "How to load a chat model": Jesse, one take per line (copied from the v4 intro tooling).

Usage:
  python scripts/eleven.py usage            # characters used / limit (no generation)
  python scripts/eleven.py speak            # one take per line into voice-raw/<id>.mp3 (skips takes that exist)
  python scripts/eleven.py speak --redo <id>  # one retry of a broken take

The API key is read from the user environment variable ELEVENLABS_API_KEY (via PowerShell when the shell has no copy).
It is never printed or written anywhere.
"""
import json
import os
import subprocess
import sys
from pathlib import Path

import requests

PROJECT = Path(__file__).resolve().parents[2]  # tools/media/remotion
ID = "tutorial-load-chat-model"
ROOT = PROJECT / "out" / ID  # work folder (trimmed takes, intermediate mixes); not in Git
ROOT.mkdir(parents=True, exist_ok=True)
RAW = PROJECT / "public" / ID / "voice-raw"
API = "https://api.elevenlabs.io/v1"
VOICE_ID = "4N8zjn9tVNuDEBFWVHAq"  # Jesse, the main voice of ContextIndex
MODEL = "eleven_multilingual_v2"
FORMAT = "mp3_44100_128"
SETTINGS = {"stability": 0.5, "similarity_boost": 0.75, "style": 0.0, "use_speaker_boost": True, "speed": 1.0}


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


def speak(k: str, redo: str | None) -> None:
    lines = json.loads((PROJECT / "narration" / ID / "narration.json").read_text(encoding="utf-8"))["lines"]
    RAW.mkdir(parents=True, exist_ok=True)
    for i, line in enumerate(lines):
        out = RAW / f"{line['id']}.mp3"
        if redo and line["id"] != redo:
            continue
        if out.exists() and not redo:
            continue
        body = {"text": line["text"], "model_id": MODEL, "voice_settings": SETTINGS}
        # The neighbouring sentences give the take its intonation in the flow of the script (not spoken).
        if i > 0:
            body["previous_text"] = lines[i - 1]["text"]
        if i + 1 < len(lines):
            body["next_text"] = lines[i + 1]["text"]
        r = requests.post(f"{API}/text-to-speech/{VOICE_ID}", params={"output_format": FORMAT},
                          headers={"xi-api-key": k, "Content-Type": "application/json", "Accept": "audio/mpeg"},
                          json=body, timeout=120)
        if r.status_code != 200:
            sys.exit(f"{line['id']}: HTTP {r.status_code} {r.text[:300]}")
        out.write_bytes(r.content)
        print(f"{line['id']}: {len(line['text'])} chars, {len(r.content) // 1024} KB")


def main() -> None:
    k = key()
    cmd = sys.argv[1]
    if cmd == "usage":
        print(usage(k))
    elif cmd == "speak":
        redo = sys.argv[sys.argv.index("--redo") + 1] if "--redo" in sys.argv else None
        before = usage(k)["used"]
        speak(k, redo)
        after = usage(k)["used"]
        print(f"characters billed: {after - before} (used {after})")


if __name__ == "__main__":
    main()
