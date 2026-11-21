#!/usr/bin/env bash
# Prepares the assets of a promoted beta for the stable release, without changing a single byte of them:
#   1. verifies the beta's SHA256SUMS (every listed file present and intact, no unlisted file),
#   2. renames the archives contextindex-<beta>-<rid>.(zip|tar.gz) and their SBOMs <archive>.spdx.json to the stable version, the
#      names the in-app update download looks for (docs/UPDATES.md); the plugin SDK package keeps its name (its version is inside it),
#   3. writes a new SHA256SUMS with the new names (the hashes are the same, so the build-provenance attestations still verify).
# Usage: scripts/release/promote-assets.sh <beta-version> <stable-version> <directory>
set -euo pipefail
BETA=${1:?beta version}; STABLE=${2:?stable version}; DIR=${3:?directory}
HERE=$(cd "$(dirname "$0")" && pwd)
die() { echo "error: $*" >&2; exit 1; }
[ -f "$DIR/SHA256SUMS" ] || die "$DIR has no SHA256SUMS"
cd "$DIR"
if command -v sha256sum >/dev/null 2>&1; then SUM=(sha256sum); else SUM=(shasum -a 256); fi
"${SUM[@]}" -c SHA256SUMS >/dev/null || die "the beta assets do not match their SHA256SUMS"
for f in *; do
  [ -f "$f" ] || continue
  [ "$f" = "SHA256SUMS" ] && continue
  awk -v f="$f" '$2 == f { found = 1 } END { exit !found }' SHA256SUMS || die "$f is not listed in SHA256SUMS"
done
BEFORE=$(awk '{ print $1 }' SHA256SUMS | sort)
for f in contextindex-"$BETA"-*; do
  [ -f "$f" ] || continue
  mv -- "$f" "contextindex-$STABLE-${f#contextindex-"$BETA"-}"
done
"$HERE/checksums.sh" . >/dev/null
AFTER=$(awk '{ print $1 }' SHA256SUMS | sort)
[ "$BEFORE" = "$AFTER" ] || die "the content changed while renaming"
cat SHA256SUMS
