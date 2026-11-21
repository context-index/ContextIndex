#!/usr/bin/env bash
# Self-test of the release scripts (run by CI; no network, nothing published).
set -euo pipefail
cd "$(dirname "$0")/../.."
fail() { echo "FAIL: $*" >&2; exit 1; }
for tag in v1.2.3 v0.1.0 v1.2.3-rc.1 v2.0.0-beta.2.x; do scripts/release/validate-tag.sh "$tag" >/dev/null || fail "valid tag $tag rejected"; done
for tag in 1.2.3 v1.2 v1.2.3.4 v01.2.3 v1.2.3-01 v1.2.3+build v1.2.3- "v1.2.3 " vX; do
  if scripts/release/validate-tag.sh "$tag" >/dev/null 2>&1; then fail "invalid tag '$tag' accepted"; fi
done
[ "$(scripts/release/validate-tag.sh v1.2.3-rc.1 | grep prerelease=)" = "prerelease=true" ] || fail "prerelease flag"
[ "$(scripts/release/validate-tag.sh v1.2.3 | grep prerelease=)" = "prerelease=false" ] || fail "stable flag"
# The first release (docs/VERSIONING.md, "Version plan"): a prerelease of 0.9.0.
[ "$(scripts/release/validate-tag.sh v0.9.0-beta.1 | grep version=)" = "version=0.9.0-beta.1" ] || fail "version of v0.9.0-beta.1"
[ "$(scripts/release/validate-tag.sh v0.9.0-beta.1 | grep prerelease=)" = "prerelease=true" ] || fail "v0.9.0-beta.1 is a prerelease"
[ "$(scripts/release/validate-tag.sh v0.9.0 | grep prerelease=)" = "prerelease=false" ] || fail "v0.9.0 is stable"
TMP=$(mktemp -d); trap 'rm -rf "$TMP"' EXIT
printf '# Changelog\n\n## [Unreleased]\n\n- next\n\n## [1.2.0] - 2030-01-02\n\n### Added\n\n- feature\n\n## [1.1.0] - 2029-12-01\n\n- old\n' > "$TMP/CHANGELOG.md"
printf '# Changelog\n\n## [0.9.0-beta.2] - 2030-02-01\n\n- second beta\n\n## [0.9.0-beta.1] - 2030-01-01\n\n- first beta\n' > "$TMP/BETA.md"
BETA=$(scripts/release/changelog-notes.sh 0.9.0-beta.1 "$TMP/BETA.md")
grep -q "first beta" <<<"$BETA" || fail "notes of 0.9.0-beta.1"
if grep -q "second beta" <<<"$BETA"; then fail "notes of another prerelease"; fi
NOTES=$(scripts/release/changelog-notes.sh 1.2.0 "$TMP/CHANGELOG.md")
grep -q feature <<<"$NOTES" || fail "notes of 1.2.0"
if grep -q old <<<"$NOTES"; then fail "notes leak into the next section"; fi
if scripts/release/changelog-notes.sh 9.9.9 "$TMP/CHANGELOG.md" >/dev/null 2>&1; then fail "missing section accepted"; fi
# User-facing highlights (docs/RELEASING.md, "Release notes and highlights"): part of the GitHub release body, before the technical sections.
printf '# Changelog\n\n## [1.3.0] - 2030-03-01\n\n### Highlights\n\n- Plain words for users\n\n### Fixed\n\n- technical fix\n\n## [1.2.0] - 2030-01-02\n\n### Highlights\n\n- older highlight\n' > "$TMP/HIGHLIGHTS.md"
HL=$(scripts/release/changelog-notes.sh 1.3.0 "$TMP/HIGHLIGHTS.md")
[ "$(printf '%s\n' "$HL" | grep -m1 '^### ')" = "### Highlights" ] || fail "highlights are not the first section of the notes"
grep -q "Plain words for users" <<<"$HL" || fail "highlights missing from the notes"
grep -q "technical fix" <<<"$HL" || fail "technical sections missing next to the highlights"
if grep -q "older highlight" <<<"$HL"; then fail "highlights of another version leak into the notes"; fi
HLONLY=$(printf '# Changelog\n\n## [2.0.0] - 2031-01-01\n\n### Highlights\n\n- only highlights\n' > "$TMP/ONLY.md"; scripts/release/changelog-notes.sh 2.0.0 "$TMP/ONLY.md")
grep -q "only highlights" <<<"$HLONLY" || fail "a section with only highlights is rejected"
scripts/release/changelog-notes.sh Unreleased CHANGELOG.md >/dev/null || fail "repository CHANGELOG.md has no Unreleased section"
# A version's highlights come first (directly below the version heading), so they lead the GitHub release body.
FIRST=$(scripts/release/changelog-notes.sh Unreleased CHANGELOG.md | grep -m1 '^### ' || true)
if grep -q '^### Highlights' <<<"$(scripts/release/changelog-notes.sh Unreleased CHANGELOG.md)" && [ "$FIRST" != "### Highlights" ]; then
  fail "the Unreleased highlights of CHANGELOG.md are not its first section"
fi
mkdir "$TMP/dist"; printf 'a' > "$TMP/dist/one.zip"; printf 'b' > "$TMP/dist/two.tar.gz"
scripts/release/checksums.sh "$TMP/dist" >/dev/null
[ "$(wc -l < "$TMP/dist/SHA256SUMS")" -eq 2 ] || fail "checksum count"
grep -q "ca978112ca1bbdcafac231b39a23dc4da786eff8147c4e72b9807785afee48bb  one.zip" "$TMP/dist/SHA256SUMS" || fail "checksum value"
echo "release scripts OK"
