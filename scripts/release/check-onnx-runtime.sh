#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Checks the ONNX Runtime of a staged release archive: web/ and cli/ contain the native library of the expected build (directml or cpu,
# scripts/release/onnx-flavor.sh), and no DirectML.dll is shipped anywhere (it is not MIT-licensed; Windows' own or the redistributable
# installed at runtime is used). A build from source on Windows defaults to the DirectML build (Directory.Build.props), so a win-* archive
# built with the CPU build (CONTEXTINDEX_DIRECTML=false) and a Linux or macOS archive built on Windows are both checked here.
# Usage: scripts/release/check-onnx-runtime.sh <staged archive folder> <rid> <directml|cpu>
set -euo pipefail
STAGE=${1:?staged archive folder}; RID=${2:?rid}; FLAVOR=${3:?flavor}
fail() { echo "error: $*" >&2; exit 1; }
case "$FLAVOR" in directml|cpu) ;; *) fail "unknown ONNX Runtime flavor '$FLAVOR'" ;; esac
case "$RID" in
  win-*) LIB=onnxruntime.dll ;;
  osx-*) LIB=libonnxruntime.dylib ;;
  *) LIB=libonnxruntime.so ;;
esac
[ "$FLAVOR" = directml ] && case "$RID" in win-*) ;; *) fail "the DirectML build exists only for win-* (got $RID)" ;; esac
SHIPPED=$(find "$STAGE" -type f -iname 'directml*.dll' | head -n 1)
[ -z "$SHIPPED" ] || fail "the archive ships DirectML (${SHIPPED#"$STAGE"/}); Windows' own DirectML or the redistributable installed at runtime is used"
for host in web cli; do
  [ -f "$STAGE/$host/$LIB" ] || fail "$host/$LIB is missing"
  case "$RID" in
    win-*)
      # The DirectML build of onnxruntime.dll imports DirectML.dll (delay-loaded); the CPU build does not mention it.
      if grep -aq 'DirectML.dll' "$STAGE/$host/$LIB"; then BUILT=directml; else BUILT=cpu; fi
      [ "$BUILT" = "$FLAVOR" ] || fail "$host/$LIB is the $BUILT build of ONNX Runtime, expected $FLAVOR"
      ;;
  esac
done
echo "onnx runtime: $FLAVOR ($LIB in web/ and cli/, no DirectML.dll shipped)"
