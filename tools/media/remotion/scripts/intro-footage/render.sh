#!/usr/bin/env bash
# Renders the picture with Remotion (H.264 CRF 18), muxes the leveled voice track (AAC 192 kbit/s) and writes the stills.
set -euo pipefail
cd "$(dirname "$0")/.."
OUT_DIR="${1:-C:/Users/husam/Videos/ContextIndex/intro-v4}"
mkdir -p out "$OUT_DIR"
npx remotion render Intro out/picture.mp4 --codec=h264 --crf=18 --muted
ffmpeg -v error -y -i out/picture.mp4 -i public/voice.wav -map 0:v -map 1:a -c:v copy -c:a aac -b:a 192k -shortest \
  -movflags +faststart "$OUT_DIR/contextindex-intro.mp4"
rm out/picture.mp4
echo "written $OUT_DIR/contextindex-intro.mp4"
