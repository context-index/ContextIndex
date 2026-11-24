#!/usr/bin/env bash
# Writes SHA256SUMS.txt (sha256sum format, sorted by file name) for every regular file in a directory except SHA256SUMS.txt itself and
# its Sigstore bundle SHA256SUMS.txt.sigstore.json, then verifies it (scripts/release/check-checksums.py checks it independently).
# Usage: scripts/release/checksums.sh <directory>
set -euo pipefail
DIR=${1:?usage: checksums.sh <directory>}
cd "$DIR"
if command -v sha256sum >/dev/null 2>&1; then SUM=(sha256sum); else SUM=(shasum -a 256); fi
export LC_ALL=C
: > SHA256SUMS.txt.tmp
for f in *; do
  [ -f "$f" ] || continue
  case "$f" in SHA256SUMS.txt|SHA256SUMS.txt.tmp|SHA256SUMS.txt.sigstore.json) continue ;; esac
  "${SUM[@]}" "$f" | sed 's/ \*/  /' >> SHA256SUMS.txt.tmp
done
mv SHA256SUMS.txt.tmp SHA256SUMS.txt
"${SUM[@]}" -c SHA256SUMS.txt >/dev/null
cat SHA256SUMS.txt
