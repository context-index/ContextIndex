#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Writes SHA256SUMS.txt (sha256sum format, sorted by file name) for every regular file in a directory except SHA256SUMS.txt itself and
# its Sigstore bundle SHA256SUMS.txt.sigstore.json, then verifies it (scripts/release/check-checksums.py checks it independently).
# Usage: scripts/release/checksums.sh <directory>
set -euo pipefail
DIR=${1:?usage: checksums.sh <directory>}
cd "$DIR"
if command -v sha256sum >/dev/null 2>&1; then SUM=(sha256sum); else SUM=(shasum -a 256); fi
export LC_ALL=C
files=()
for f in *; do
  [ -f "$f" ] || continue
  case "$f" in SHA256SUMS.txt|SHA256SUMS.txt.tmp|SHA256SUMS.txt.sigstore.json) continue ;; esac
  files+=("$f")
done
(( ${#files[@]} )) || { echo "error: no release assets" >&2; exit 1; }
"${SUM[@]}" -- "${files[@]}" | sed 's/ \*/  /' > SHA256SUMS.txt.tmp
mv SHA256SUMS.txt.tmp SHA256SUMS.txt
"${SUM[@]}" -c SHA256SUMS.txt >/dev/null
cat SHA256SUMS.txt
