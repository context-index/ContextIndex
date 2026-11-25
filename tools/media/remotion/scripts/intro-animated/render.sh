#!/usr/bin/env bash
# Renders the picture with Remotion (H.264 CRF 18, modest concurrency), muxes the leveled voice track (AAC 192 kbit/s) and writes
# the key stills. Usage: bash scripts/render.sh [out-dir] [concurrency]
set -euo pipefail
cd "$(dirname "$0")/.."
OUT_DIR="${1:-C:/Users/husam/Videos/ContextIndex/intro-v4}"
CONC="${2:-4}"
mkdir -p out "$OUT_DIR"
npx remotion render Intro out/picture.mp4 --codec=h264 --crf=18 --muted --concurrency="$CONC" --props='{"voice":false}'
# Cut the voice to the picture's exact length (its last 0.7 s fade out), so both streams end together.
DUR=$(ffprobe -v error -show_entries format=duration -of csv=p=0 out/picture.mp4)
FADE=$(python -c "print(max(0.0, $DUR - 0.7))")
ffmpeg -v error -y -i out/picture.mp4 -i public/voice.wav -map 0:v -map 1:a -c:v copy -c:a aac -b:a 192k -ar 48000 \
  -af "afade=t=out:st=$FADE:d=0.7" -t "$DUR" -movflags +faststart "$OUT_DIR/contextindex-intro-animated.mp4"
rm out/picture.mp4
node scripts/stills.mjs "$OUT_DIR/stills-animated"
echo "written $OUT_DIR/contextindex-intro-animated.mp4"
