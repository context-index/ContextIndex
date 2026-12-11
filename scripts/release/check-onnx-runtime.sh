#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Checks the ONNX Runtime of a staged release archive: web/ and cli/ contain the native library of the expected build (directml, gpu-core or
# cpu, scripts/release/onnx-flavor.sh), and no DirectML.dll is shipped anywhere (it is not MIT-licensed; Windows' own or the redistributable
# installed at runtime is used). A build from source on Windows defaults to the DirectML build (Directory.Build.props), so a win-* archive
# built with the CPU build (CONTEXTINDEX_DIRECTML=false) and a Linux or macOS archive built on Windows are both checked here.
# Linux: the gpu-core build must export OrtSessionOptionsAppendExecutionProvider_CUDA (the CUDA provider an acceleration pack downloads can
# only be bridged by such a core; the CPU package's core crashes the server in the first CUDA session), must ship its own
# libonnxruntime_providers_shared.so, and must have no dependency on a CUDA library (it runs on a machine without an NVIDIA GPU); the cpu build
# must not export it (so the check tells which core a Linux archive has). No Linux archive ships a CUDA or TensorRT provider or a CUDA library
# (the NVIDIA pack downloads them).
# Usage: scripts/release/check-onnx-runtime.sh <staged archive folder> <rid> <directml|gpu-core|cpu>
set -euo pipefail
STAGE=${1:?staged archive folder}; RID=${2:?rid}; FLAVOR=${3:?flavor}
fail() { echo "error: $*" >&2; exit 1; }
case "$FLAVOR" in directml|gpu-core|cpu) ;; *) fail "unknown ONNX Runtime flavor '$FLAVOR'" ;; esac
case "$RID" in
  win-*) LIB=onnxruntime.dll ;;
  osx-*) LIB=libonnxruntime.dylib ;;
  *) LIB=libonnxruntime.so ;;
esac
[ "$FLAVOR" = directml ] && case "$RID" in win-*) ;; *) fail "the DirectML build exists only for win-* (got $RID)" ;; esac
[ "$FLAVOR" = gpu-core ] && [ "$RID" != linux-x64 ] && fail "the GPU-core build exists only for linux-x64 (got $RID)"
SHIPPED=$(find "$STAGE" -type f -iname 'directml*.dll' | head -n 1)
[ -z "$SHIPPED" ] || fail "the archive ships DirectML (${SHIPPED#"$STAGE"/}); Windows' own DirectML or the redistributable installed at runtime is used"
case "$RID" in
  linux-*)
    PROVIDER=$(find "$STAGE" -type f \( -name 'libonnxruntime_providers_cuda*' -o -name 'libonnxruntime_providers_tensorrt*' -o -name 'libcudart*' -o -name 'libcublas*' -o -name 'libcudnn*' -o -name 'libcurand*' -o -name 'libnvrtc*' \) | head -n 1)
    [ -z "$PROVIDER" ] || fail "the archive ships ${PROVIDER#"$STAGE"/}: no CUDA provider or CUDA library is shipped (the NVIDIA acceleration pack downloads them)"
    ;;
esac
for host in web cli; do
  [ -f "$STAGE/$host/$LIB" ] || fail "$host/$LIB is missing"
  case "$RID" in
    win-*)
      # The DirectML build of onnxruntime.dll imports DirectML.dll (delay-loaded); the CPU build does not mention it.
      if grep -aq 'DirectML.dll' "$STAGE/$host/$LIB"; then BUILT=directml; else BUILT=cpu; fi
      [ "$BUILT" = "$FLAVOR" ] || fail "$host/$LIB is the $BUILT build of ONNX Runtime, expected $FLAVOR"
      ;;
    linux-*)
      # The dynamic symbol table holds the exported names as plain strings. The GPU-core build was compiled with the CUDA and TensorRT
      # providers' bridge, the CPU package's core was not.
      if grep -aq 'OrtSessionOptionsAppendExecutionProvider_CUDA' "$STAGE/$host/$LIB"; then BUILT=gpu-core; else BUILT=cpu; fi
      [ "$BUILT" = "$FLAVOR" ] || fail "$host/$LIB is the $BUILT build of ONNX Runtime, expected $FLAVOR"
      [ -f "$STAGE/$host/libonnxruntime_providers_shared.so" ] || fail "$host/libonnxruntime_providers_shared.so is missing (the core and its provider-bridge library are one pair)"
      if [ "$FLAVOR" = gpu-core ] && command -v readelf >/dev/null 2>&1 && [ "$(head -c 4 "$STAGE/$host/$LIB" | tail -c 3)" = ELF ] && [ "$(head -c 4 "$STAGE/$host/libonnxruntime_providers_shared.so" | tail -c 3)" = ELF ]; then
        NEEDED=$(readelf -d "$STAGE/$host/$LIB" "$STAGE/$host/libonnxruntime_providers_shared.so" | grep -E 'NEEDED' | grep -Ei 'libcu|libnv|libnccl' || true)
        [ -z "$NEEDED" ] || fail "$host/$LIB depends on a CUDA library, so it would not start on a machine without one: $NEEDED"
      fi
      ;;
  esac
done
case "$RID" in
  linux-x64)
    # The pair is the same build in web/ and cli/.
    cmp -s "$STAGE/web/$LIB" "$STAGE/cli/$LIB" || fail "web/ and cli/ have different $LIB files"
    cmp -s "$STAGE/web/libonnxruntime_providers_shared.so" "$STAGE/cli/libonnxruntime_providers_shared.so" || fail "web/ and cli/ have different libonnxruntime_providers_shared.so files"
    ;;
esac
echo "onnx runtime: $FLAVOR ($LIB in web/ and cli/, no DirectML.dll shipped$([ "$FLAVOR" = gpu-core ] && echo ", exports the CUDA bridge, no CUDA library shipped"))"
