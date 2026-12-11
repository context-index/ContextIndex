#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Which ONNX Runtime build a release archive gets (docs/RELEASING.md, "GPU embeddings in the release archives"):
#   directml  win-*: Microsoft.ML.OnnxRuntime.DirectML (GPU embeddings). DirectML.dll itself is never shipped: Windows 11 brings a recent
#             enough one, Windows 10 can install Microsoft's redistributable at runtime (Administration > Embedding models > Hardware).
#   gpu-core  linux-x64: the core and the provider-bridge library (libonnxruntime.so, libonnxruntime_providers_shared.so) of
#             Microsoft.ML.OnnxRuntime.Gpu.Linux, the same version as the CPU package. The NVIDIA acceleration pack downloads the CUDA provider
#             and pairs it with this core (the CPU package's core cannot bridge it: the server dies with SIGSEGV in the first CUDA session). The
#             CUDA provider and every CUDA library stay out of the archive; the pair has no CUDA dependency and runs on the CPU.
#   cpu       every other RID (Linux arm64: CPU only, the GPU-core package has no arm64 build; macOS arm64: the CPU package already contains the
#             CoreML execution provider).
# CONTEXTINDEX_DIRECTML: auto (default) = directml for win-*; true = the same (kept for older callers); false = cpu everywhere (a Windows
# archive without GPU embeddings). CONTEXTINDEX_ONNX_GPU_CORE: auto (default) = gpu-core for linux-x64; true = the same; false = the CPU
# package's core for linux-x64 too (an archive for a machine that never gets the NVIDIA pack; the pack's CUDA offer then stays unavailable).
# The same split as a build from source (Directory.Build.props: DirectML by default on Windows and for win-*, the GPU core by default on
# Linux x64 and for linux-x64); build-artifact.sh passes the result explicitly (-p:ContextIndexDirectML and -p:ContextIndexOnnxGpuCore),
# whatever machine builds the archive.
# Usage: scripts/release/onnx-flavor.sh <rid>
set -euo pipefail
RID=${1:?rid}
MODE=${CONTEXTINDEX_DIRECTML:-auto}
CORE=${CONTEXTINDEX_ONNX_GPU_CORE:-auto}
case "$MODE" in auto|true|false) ;; *) echo "error: CONTEXTINDEX_DIRECTML must be auto, true or false (got '$MODE')" >&2; exit 1 ;; esac
case "$CORE" in auto|true|false) ;; *) echo "error: CONTEXTINDEX_ONNX_GPU_CORE must be auto, true or false (got '$CORE')" >&2; exit 1 ;; esac
case "$RID" in
  win-*) if [ "$MODE" = false ]; then echo cpu; else echo directml; fi ;;
  linux-x64) if [ "$CORE" = false ]; then echo cpu; else echo gpu-core; fi ;;
  *) echo cpu ;;
esac
