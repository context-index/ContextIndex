#!/usr/bin/env bash
# Writes SHA256SUMS (sha256sum format, sorted by file name) for every regular file in a directory except SHA256SUMS itself,
# then verifies it.
# Usage: scripts/release/checksums.sh <directory>
set -euo pipefail
DIR=${1:?usage: checksums.sh <directory>}
cd "$DIR"
if command -v sha256sum >/dev/null 2>&1; then SUM=(sha256sum); else SUM=(shasum -a 256); fi
export LC_ALL=C
: > SHA256SUMS.tmp
for f in *; do
  [ -f "$f" ] || continue
  case "$f" in SHA256SUMS|SHA256SUMS.tmp) continue ;; esac
  "${SUM[@]}" "$f" | sed 's/ \*/  /' >> SHA256SUMS.tmp
done
mv SHA256SUMS.tmp SHA256SUMS
"${SUM[@]}" -c SHA256SUMS >/dev/null
cat SHA256SUMS
