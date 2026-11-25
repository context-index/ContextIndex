#!/usr/bin/env bash
# Which ONNX Runtime build a release archive gets (docs/RELEASING.md, "GPU embeddings in the release archives"):
#   directml  win-*: Microsoft.ML.OnnxRuntime.DirectML (GPU embeddings). DirectML.dll itself is never shipped: Windows 11 brings a recent
#             enough one, Windows 10 can install Microsoft's redistributable at runtime (Administration > Embedding models > Hardware).
#   cpu       every other RID (Linux: CPU only; macOS arm64: the CPU package already contains the CoreML execution provider).
# CONTEXTINDEX_DIRECTML: auto (default) = directml for win-*; true = the same (kept for older callers); false = cpu everywhere (a Windows
# archive without GPU embeddings). The same split as a build from source (Directory.Build.props: DirectML by default on Windows and for
# win-*); build-artifact.sh passes the result explicitly (-p:ContextIndexDirectML=true|false), whatever machine builds the archive.
# Usage: scripts/release/onnx-flavor.sh <rid>
set -euo pipefail
RID=${1:?rid}
MODE=${CONTEXTINDEX_DIRECTML:-auto}
case "$MODE" in auto|true|false) ;; *) echo "error: CONTEXTINDEX_DIRECTML must be auto, true or false (got '$MODE')" >&2; exit 1 ;; esac
case "$RID" in
  win-*) if [ "$MODE" = false ]; then echo cpu; else echo directml; fi ;;
  *) echo cpu ;;
esac
