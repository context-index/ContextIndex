#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
# Self-test of the release scripts (run by CI; no network, nothing published).
set -euo pipefail
cd "$(dirname "$0")/../.."
fail() { echo "FAIL: $*" >&2; exit 1; }
must_fail() { local why=$1; shift; if "$@" >/dev/null 2>&1; then fail "accepted: $why"; fi; }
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
# Unreleased may be empty immediately after cutting a release. Every numbered release needs publishable notes.
grep -qx '## \[Unreleased\][[:space:]]*' CHANGELOG.md || fail "repository CHANGELOG.md has no Unreleased section"
while IFS= read -r version; do
  scripts/release/changelog-notes.sh "$version" CHANGELOG.md >/dev/null || fail "invalid release notes for $version"
done < <(sed -n 's/^## \[\([0-9][^]]*\)\].*/\1/p' CHANGELOG.md)
PY=python3; "$PY" -c "" 2>/dev/null || PY=python
# A cross-built tarball must be runnable even when the staging filesystem lost its Unix mode bits.
mkdir -p "$TMP/stage/web" "$TMP/stage/cli"
touch "$TMP/stage/web/ContextIndex.Web" "$TMP/stage/cli/contextindex" "$TMP/stage/.pack-test"
chmod 644 "$TMP/stage/web/ContextIndex.Web" "$TMP/stage/cli/contextindex"
"$PY" scripts/release/pack-archive.py "$TMP/stage" "$TMP/stage.tar.gz"
"$PY" scripts/release/pack-archive.py "$TMP/stage" "$TMP/stage.zip"
"$PY" - "$TMP" <<'PYTEST'
from pathlib import Path
import sys, tarfile, zipfile
root = Path(sys.argv[1])
with tarfile.open(root / "stage.tar.gz") as archive:
    for name in ["stage/web/ContextIndex.Web", "stage/cli/contextindex"]:
        assert archive.getmember(name).mode & 0o777 == 0o755
with zipfile.ZipFile(root / "stage.zip") as archive:
    assert "stage/.pack-test" in archive.namelist()
PYTEST
# The Docker start archive: the start files, everything the Compose files need and the version of the image.
scripts/release/build-docker-bundle.sh 1.2.3-beta.1 "$TMP/docker" >/dev/null
"$PY" - "$TMP/docker/contextindex-1.2.3-beta.1-docker.zip" <<'PYTEST'
import sys, zipfile
with zipfile.ZipFile(sys.argv[1]) as archive:
    root = "contextindex-1.2.3-beta.1-docker/"
    files = {name[len(root):] for name in archive.namelist() if not name.endswith("/")}
    assert files == {"start-contextindex.ps1", "start-contextindex.sh", "compose.release.yaml", "compose.release.postgres.yaml", "compose.release.gpu.yaml",
                     "docker/postgres/initdb/10-contextindex.sh", "LICENSE.md", "VERSION"}, files
    assert archive.read(root + "VERSION").strip() == b"1.2.3-beta.1"
PYTEST
mkdir "$TMP/dist"; printf 'a' > "$TMP/dist/one.zip"; printf 'b' > "$TMP/dist/two.tar.gz"
scripts/release/checksums.sh "$TMP/dist" >/dev/null
[ "$(wc -l < "$TMP/dist/SHA256SUMS.txt")" -eq 2 ] || fail "checksum count"
grep -q "ca978112ca1bbdcafac231b39a23dc4da786eff8147c4e72b9807785afee48bb  one.zip" "$TMP/dist/SHA256SUMS.txt" || fail "checksum value"

# ---- SHA256SUMS.txt of the release assets (scripts/release/check-checksums.py): every asset listed and matching, no extras, nothing missing
checksums() { "$PY" scripts/release/check-checksums.py "$@"; }
must_fail_checksums() { local why=$1; shift; if checksums "$@" >/dev/null 2>&1; then fail "checksums accepted: $why"; fi; }
BUNDLE_JSON='{"mediaType": "application/vnd.dev.sigstore.bundle.v0.3+json"}'
release_folder() { # <directory> <version>: the complete asset set of a release (archives, packages, SBOMs) with SHA256SUMS.txt
  rm -rf "$1"; mkdir -p "$1"
  local name rid tool ext names
  # Intel Macs (osx-x64) get only the client agent: its archive and tool package, no server archive or CLI tool package.
  for rid in win-x64 win-arm64 linux-x64 linux-arm64 osx-x64 osx-arm64; do
    ext=tar.gz; [ "${rid%%-*}" = win ] && ext=zip
    names=("contextindex-agent-$2-$rid.$ext" "ContextIndex.Agent.$rid.$2.nupkg")
    [ "$rid" = osx-x64 ] || names+=("contextindex-$2-$rid.$ext" "ContextIndex.Cli.$rid.$2.nupkg")
    for name in "${names[@]}"; do
      printf '%s' "$name" > "$1/$name"; printf '{"spdxVersion": "SPDX-2.3", "name": "%s"}' "$name" > "$1/$name.spdx.json"
    done
  done
  for name in "ContextIndex.Cli.$2.nupkg" "ContextIndex.Agent.$2.nupkg" "contextindex-$2-docker.zip"; do
    printf '%s' "$name" > "$1/$name"; printf '{"spdxVersion": "SPDX-2.3", "name": "%s"}' "$name" > "$1/$name.spdx.json"
  done
  for name in win-x64.msi win-arm64.msi osx-arm64.pkg linux-x64.deb linux-arm64.deb linux-x64.rpm linux-arm64.rpm; do
    printf '%s' "$name" > "$1/contextindex-$2-$name"
  done
  for name in osx-arm64.pkg osx-x64.pkg linux-x64.deb linux-arm64.deb linux-x64.rpm linux-arm64.rpm; do
    printf 'agent %s' "$name" > "$1/contextindex-agent-$2-$name"
  done
  for name in win-x64.msi win-arm64.msi; do
    printf 'agent %s' "$name" > "$1/contextindex-agent-$2-$name"
  done
  scripts/release/checksums.sh "$1" >/dev/null
}
V=1.2.3-beta.1; REL="$TMP/release"
release_folder "$REL" "$V"
# 5 server platforms x (archive, CLI tool package) + 6 agent platforms x (archive, tool package) + 2 pointer packages = 24 assets with
# the Docker start archive = 25 assets with 25 SBOMs, 7 installer packages and 8 client agent packages (with the agent MSIs for win-x64
# and win-arm64).
[ "$(wc -l < "$REL/SHA256SUMS.txt")" -eq 65 ] || fail "checksums: 25 assets, 25 SBOMs, 7 installer packages and 8 client agent packages listed"
checksums "$REL" --version "$V" >/dev/null || fail "checksums: a complete release folder is rejected"
must_fail_checksums "a missing signature bundle" "$REL" --signed
must_fail_checksums "another version" "$REL" --version 1.2.3
printf '%s' "$BUNDLE_JSON" > "$REL/SHA256SUMS.txt.sigstore.json"
checksums "$REL" --signed --version "$V" >/dev/null || fail "checksums: a signed release folder is rejected"
(cd "$REL" && sha256sum -c SHA256SUMS.txt >/dev/null 2>&1 || shasum -a 256 -c SHA256SUMS.txt >/dev/null) || fail "checksums: sha256sum -c rejects SHA256SUMS.txt"
printf '{}' > "$REL/SHA256SUMS.txt.sigstore.json"; must_fail_checksums "a bundle that is not a Sigstore bundle" "$REL" --signed
printf '%s' "$BUNDLE_JSON" > "$REL/SHA256SUMS.txt.sigstore.json"
cp "$REL/ContextIndex.Cli.$V.nupkg" "$TMP/saved"
printf 'tampered' > "$REL/ContextIndex.Cli.$V.nupkg"; must_fail_checksums "a changed asset" "$REL"
cp "$TMP/saved" "$REL/ContextIndex.Cli.$V.nupkg"; checksums "$REL" >/dev/null || fail "checksums: restored asset"
printf 'x' > "$REL/extra.zip"; must_fail_checksums "an asset without a line (extra file)" "$REL"; rm "$REL/extra.zip"
rm "$REL/contextindex-$V-osx-arm64.tar.gz"; must_fail_checksums "a line without an asset (missing file)" "$REL"
release_folder "$REL" "$V"; rm "$REL/contextindex-$V-osx-arm64.tar.gz"; scripts/release/checksums.sh "$REL" >/dev/null
checksums "$REL" >/dev/null || fail "checksums: a consistent but incomplete folder fails only the release check"
must_fail_checksums "a release without the osx-arm64 archive" "$REL" --version "$V"
release_folder "$REL" "$V"; rm "$REL/contextindex-$V-linux-arm64.rpm"; scripts/release/checksums.sh "$REL" >/dev/null
must_fail_checksums "a release without the linux-arm64 RPM package" "$REL" --version "$V"
release_folder "$REL" "$V"; rm "$REL/contextindex-agent-$V-osx-arm64.tar.gz" "$REL/contextindex-agent-$V-osx-arm64.tar.gz.spdx.json"
scripts/release/checksums.sh "$REL" >/dev/null
must_fail_checksums "a release without the osx-arm64 client agent archive" "$REL" --version "$V"
for missing in "contextindex-$V-win-arm64.zip" "contextindex-$V-win-arm64.msi" "ContextIndex.Cli.win-arm64.$V.nupkg" \
    "contextindex-agent-$V-win-arm64.zip" "contextindex-agent-$V-osx-x64.tar.gz" "contextindex-agent-$V-osx-x64.pkg" "ContextIndex.Agent.osx-x64.$V.nupkg" \
    "ContextIndex.Agent.$V.nupkg" "ContextIndex.Agent.win-arm64.$V.nupkg" "contextindex-$V-docker.zip"; do
  release_folder "$REL" "$V"; rm "$REL/$missing"; rm -f "$REL/$missing.spdx.json"; scripts/release/checksums.sh "$REL" >/dev/null
  must_fail_checksums "a release without $missing (Windows ARM64, Intel Macs, the client agent's tool packages)" "$REL" --version "$V"
done
# Intel Macs get only the client agent: a server archive, package or CLI tool package for osx-x64 is not part of a release.
for extra in "contextindex-$V-osx-x64.tar.gz" "contextindex-$V-osx-x64.pkg" "ContextIndex.Cli.osx-x64.$V.nupkg"; do
  release_folder "$REL" "$V"; printf 'x' > "$REL/$extra"; scripts/release/checksums.sh "$REL" >/dev/null
  must_fail_checksums "a server asset for Intel Macs ($extra)" "$REL" --version "$V"
done
release_folder "$REL" "$V"; rm "$REL/contextindex-agent-$V-linux-arm64.deb"; scripts/release/checksums.sh "$REL" >/dev/null
must_fail_checksums "a release without the linux-arm64 client agent Debian package" "$REL" --version "$V"
release_folder "$REL" "$V"; printf 'x' > "$REL/contextindex-agent-$V-win-x64.deb"; scripts/release/checksums.sh "$REL" >/dev/null
must_fail_checksums "a client agent package of a kind the release does not build" "$REL" --version "$V"
release_folder "$REL" "$V"; printf 'x' > "$REL/contextindex-agent-$V-linux-musl-x64.tar.gz"; scripts/release/checksums.sh "$REL" >/dev/null
must_fail_checksums "a client agent archive of a platform the release does not build" "$REL" --version "$V"
for msi in win-x64 win-arm64; do
  release_folder "$REL" "$V"; rm "$REL/contextindex-agent-$V-$msi.msi"; scripts/release/checksums.sh "$REL" >/dev/null
  must_fail_checksums "a release without the client agent's $msi MSI" "$REL" --version "$V"
done
release_folder "$REL" "$V"; printf 'x' > "$REL/ContextIndex.Other.$V.nupkg"; scripts/release/checksums.sh "$REL" >/dev/null
must_fail_checksums "an asset that is not part of the release" "$REL" --version "$V"
sums_variant() { # a well-formed release folder whose SHA256SUMS.txt has one defect
  release_folder "$REL" "$V"
  "$PY" - "$REL/SHA256SUMS.txt" "$1" <<'EOF'
import sys
path, variant = sys.argv[1], sys.argv[2]
lines = open(path, encoding="utf-8").read().splitlines()
first, rest = lines[0], lines[1:]
text = {
    "crlf": "\r\n".join(lines) + "\r\n",
    "duplicate": "\n".join(lines + [first]) + "\n",
    "unsorted": "\n".join(rest + [first]) + "\n",
    "binary-marker": "\n".join([first.replace("  ", " *", 1)] + rest) + "\n",
    "path": "\n".join([first.replace("  ", "  ../", 1)] + rest) + "\n",
    "upper-case": "\n".join([first[:64].upper() + first[64:]] + rest) + "\n",
    "no-final-newline": "\n".join(lines),
    "self": "\n".join(lines + ["0" * 64 + "  SHA256SUMS.txt"]) + "\n",
    "empty": "",
}[variant]
open(path, "w", encoding="utf-8", newline="").write(text)
EOF
}
for variant in crlf duplicate unsorted binary-marker path upper-case no-final-newline self empty; do
  sums_variant "$variant"; must_fail_checksums "SHA256SUMS.txt with defect '$variant'" "$REL"
done
rm -rf "$REL"; mkdir "$REL"; printf 'a' > "$REL/one.zip"; must_fail_checksums "a folder without SHA256SUMS.txt" "$REL"

# ---- Keyless signing identity (scripts/release/sigstore.sh): only release.yml of this repository, from main, release/X.Y or a prerelease tag
IDENTITY=$(scripts/release/sigstore.sh identity context-index/ContextIndex)
[ "$IDENTITY" = '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' ] \
  || fail "the documented signing identity changed (update docs/VERIFY-DOWNLOAD.md and docs/RELEASING.md): $IDENTITY"
W=https://github.com/context-index/ContextIndex/.github/workflows
for ok in "$W/release.yml@refs/heads/main" "$W/release.yml@refs/heads/release/0.9" "$W/release.yml@refs/heads/release/10.12" \
    "$W/release.yml@refs/tags/v0.9.0-beta.1" "$W/release.yml@refs/tags/v1.0.0-rc.2"; do
  grep -Eq "$IDENTITY" <<<"$ok" || fail "signing identity rejected: $ok"
done
for bad in "$W/ci.yml@refs/heads/main" "$W/release.yml@refs/heads/feature/x" "$W/release.yml@refs/heads/main2" \
    "$W/release.yml@refs/heads/release/0.9.1" "$W/release.yml@refs/heads/release/x" "$W/release.yml@refs/tags/v0.9.0" \
    "$W/release.yml@refs/pull/1/merge" "https://github.com/evil/ContextIndex/.github/workflows/release.yml@refs/heads/main" \
    "https://github.com/context-index/ContextIndexX/.github/workflows/release.yml@refs/heads/main" \
    "https://github.com/context-indexX/ContextIndex/.github/workflows/release.yml@refs/heads/main" \
    "https://githubXcom/context-index/ContextIndex/.github/workflows/release.yml@refs/heads/main" \
    "$W/release.yml@refs/heads/main@refs/heads/feature/x" "$W/release.yml@refs/heads/main " "x$W/release.yml@refs/heads/main"; do
  if grep -Eq "$IDENTITY" <<<"$bad"; then fail "signing identity accepted: $bad"; fi
done
scripts/release/sigstore.sh check-ref "context-index/ContextIndex/.github/workflows/release.yml@refs/heads/main" >/dev/null || fail "check-ref: main"
must_fail "check-ref: a feature branch" scripts/release/sigstore.sh check-ref "context-index/ContextIndex/.github/workflows/release.yml@refs/heads/feature/x"
must_fail "check-ref: another workflow" scripts/release/sigstore.sh check-ref "context-index/ContextIndex/.github/workflows/ci.yml@refs/heads/main"
must_fail "identity: an invalid repository" scripts/release/sigstore.sh identity "owner/repo'; rm -rf /"
must_fail "verify-image: by tag" scripts/release/sigstore.sh verify-image ghcr.io/owner/contextindex:1.2.3 owner/repo
printf '# Changelog\n\n## [1.4.0] - 2030-04-01\n\n### Fixed\n\n- fix\n\n### Highlights\n\n- late\n' > "$TMP/LATE.md"
if scripts/release/changelog-notes.sh 1.4.0 "$TMP/LATE.md" >/dev/null 2>&1; then fail "highlights after another section accepted"; fi

# ---- Release pipeline plan (scripts/release/plan.sh): branches, commits, tags, prerelease and promotion rules ----------------------------
ROOT=$(pwd)
PLAN="$ROOT/scripts/release/plan.sh"
G() { git -c user.name=self-test -c user.email=self-test@example.invalid -c commit.gpgsign=false -c tag.gpgsign=false -c init.defaultBranch=main "$@"; }
out() { sed -n "s/^$1=//p"; }
changelog() { printf '# Changelog\n\n## [Unreleased]\n\n- next\n\n'; for v in "$@"; do printf '## [%s] - 2030-01-01\n\n- notes of %s\n\n' "$v" "$v"; done; }
BETAS=(0.9.0-beta.1 0.9.0-beta.2 0.9.0-beta.9 0.9.1-beta.1 0.10.0-beta.1 0.11.0-beta.1 1.10.0-beta.1)
G init -q "$TMP/upstream"
(
  cd "$TMP/upstream"
  # The betas' sections exist from the start; the stable sections are added after the betas (main: 0.9.0, 0.10.0, 1.10.0 - not
  # 0.11.0; release/0.9: 0.9.1), as a pull request would before a promotion.
  changelog "${BETAS[@]}" > CHANGELOG.md; G add CHANGELOG.md; G commit -q -m one; G commit -q --allow-empty -m two
  G branch release/0.9
  G checkout -q -b feature/x; G commit -q --allow-empty -m feature; G checkout -q main
  changelog 0.9.0 0.10.0 1.10.0 "${BETAS[@]}" > CHANGELOG.md; G commit -q -am three
  G checkout -q release/0.9; changelog 0.9.1 "${BETAS[@]}" > CHANGELOG.md; G commit -q -am hotfix; G checkout -q main
)
G clone -q "$TMP/upstream" "$TMP/work"
cd "$TMP/work"
MAIN=$(git rev-parse origin/main); OLD=$(git rev-parse origin/main~1); FEATURE=$(git rev-parse origin/feature/x); HOTFIX=$(git rev-parse origin/release/0.9)
P=$("$PLAN" prerelease 0.9.0-beta.1 main "")
[ "$(out tag <<<"$P")" = "v0.9.0-beta.1" ] || fail "prerelease tag"
[ "$(out version <<<"$P")" = "0.9.0-beta.1" ] || fail "prerelease version"
[ "$(out commit <<<"$P")" = "$MAIN" ] || fail "prerelease defaults to the branch head"
[ "$(out tag_state <<<"$P")" = "absent" ] || fail "new tag state"
[ "$(out commit <<<"$("$PLAN" prerelease v0.9.0-beta.1 main "$OLD")")" = "$OLD" ] || fail "explicit older commit of main"
must_fail "a stable version as prerelease" "$PLAN" prerelease 0.9.0 main ""
must_fail "an invalid version" "$PLAN" prerelease 0.9-beta.1 main ""
must_fail "a feature branch" "$PLAN" prerelease 0.9.0-beta.1 feature/x ""
must_fail "a commit that is not on main" "$PLAN" prerelease 0.9.0-beta.1 main "$FEATURE"
must_fail "a hotfix commit claimed for main" "$PLAN" prerelease 0.9.1-beta.1 main "$HOTFIX"
must_fail "a version of another line on release/0.9" "$PLAN" prerelease 0.10.0-beta.1 release/0.9 ""
[ "$(out branch <<<"$("$PLAN" prerelease 0.9.1-beta.1 release/0.9 "")")" = "release/0.9" ] || fail "hotfix prerelease on release/0.9"
[ "$(out commit <<<"$("$PLAN" prerelease 0.9.1-beta.1 release/0.9 "")")" = "$HOTFIX" ] || fail "hotfix commit"
must_fail "a prerelease without its CHANGELOG section" "$PLAN" prerelease 0.12.0-beta.1 main ""
G tag -a v0.9.0-beta.1 -m beta "$OLD"
P=$("$PLAN" prerelease 0.9.0-beta.1 main "")
[ "$(out commit <<<"$P")" = "$OLD" ] && [ "$(out tag_state <<<"$P")" = "exists" ] || fail "an existing tag is reused with its commit"
[ "$(out tag_state <<<"$("$PLAN" prerelease 0.9.0-beta.1 "" "$OLD")")" = "exists" ] || fail "pushed tag (no branch) is planned"
must_fail "an existing tag with another commit" "$PLAN" prerelease 0.9.0-beta.1 main "$MAIN"
G tag -a v0.9.1-beta.1 -m hotfix-beta "$HOTFIX"
[ "$(out branch <<<"$("$PLAN" prerelease v0.9.1-beta.1 "" "$HOTFIX")")" = "release/0.9" ] || fail "pushed hotfix tag finds release/0.9"
G tag -a v0.9.0-beta.9 -m feature "$FEATURE"
must_fail "a pushed tag on a feature commit" "$PLAN" prerelease v0.9.0-beta.9 "" "$FEATURE"
git tag -d v0.9.0-beta.9 >/dev/null
# promote
P=$("$PLAN" promote v0.9.0-beta.1 main)
[ "$(out tag <<<"$P")" = "v0.9.0" ] || fail "promote: stable tag"
[ "$(out version <<<"$P")" = "0.9.0" ] || fail "promote: stable version"
[ "$(out beta_version <<<"$P")" = "0.9.0-beta.1" ] || fail "promote: beta version"
[ "$(out commit <<<"$P")" = "$OLD" ] || fail "promote: the SAME commit as the beta"
[ "$(out prerelease <<<"$P")" = "false" ] && [ "$(out tag_state <<<"$P")" = "absent" ] || fail "promote: stable and new"
[ "$(out latest <<<"$P")" = "true" ] && [ "$(out minor_latest <<<"$P")" = "true" ] && [ "$(out minor <<<"$P")" = "0.9" ] || fail "promote: latest and 0.9"
[ "$(out tag <<<"$("$PLAN" promote 0.9.0-beta.1 "")")" = "v0.9.0" ] || fail "promote without v and without branch"
must_fail "promote of a missing beta" "$PLAN" promote v0.9.0-beta.7 main
must_fail "promote of a stable tag" "$PLAN" promote v0.9.0 main
must_fail "promote of a hotfix beta from main" "$PLAN" promote v0.9.1-beta.1 main
# A stable release needs its own "## [X.Y.Z]" section at the head of the branch (the beta's section is not enough).
G tag -a v0.11.0-beta.1 -m b "$MAIN"
must_fail "promote without a [0.11.0] CHANGELOG section" "$PLAN" promote v0.11.0-beta.1 main
ERR=$("$PLAN" promote v0.11.0-beta.1 main 2>&1 >/dev/null || true)
grep -qF "'## [0.11.0] - <date>' section" <<<"$ERR" || fail "the missing stable section is named in the error: $ERR"
G tag -a v0.9.0 -m stable "$MAIN"
must_fail "promote when the stable tag is on another commit" "$PLAN" promote v0.9.0-beta.1 main
must_fail "a prerelease of a released version" "$PLAN" prerelease 0.9.0-beta.2 main ""
git tag -d v0.9.0 >/dev/null; G tag -a v0.9.0 -m stable "$OLD"
[ "$(out tag_state <<<"$("$PLAN" promote v0.9.0-beta.1 main)")" = "exists" ] || fail "promote resumes with the stable tag on the same commit"
# hotfix promotion on release/0.9 while 1.0.0 is the newest stable version: neither latest nor another line's tag moves
G tag -a v1.0.0 -m one "$MAIN"
P=$("$PLAN" promote v0.9.1-beta.1 release/0.9)
[ "$(out tag <<<"$P")" = "v0.9.1" ] && [ "$(out commit <<<"$P")" = "$HOTFIX" ] && [ "$(out branch <<<"$P")" = "release/0.9" ] || fail "hotfix promotion"
[ "$(out latest <<<"$P")" = "false" ] && [ "$(out minor_latest <<<"$P")" = "true" ] || fail "hotfix moves 0.9 but not latest"
G tag -a v0.9.2 -m newer "$HOTFIX"
[ "$(out minor_latest <<<"$("$PLAN" promote v0.9.1-beta.1 release/0.9)")" = "false" ] || fail "an older patch does not move 0.9"
G tag -a v0.10.0-beta.1 -m b "$MAIN"
[ "$(out latest <<<"$("$PLAN" promote v0.10.0-beta.1 main)")" = "false" ] || fail "0.10.0 below 1.0.0 is not latest (version order, not text order)"
G tag -a v1.9.0 -m b "$MAIN"; G tag -a v1.10.0-beta.1 -m b "$MAIN"
[ "$(out latest <<<"$("$PLAN" promote v1.10.0-beta.1 main)")" = "true" ] || fail "1.10.0 is above 1.9.0 (version order, not text order)"
cd "$ROOT"

# ---- Release body and the recorded image digest (scripts/release/release-body.sh) ------------------------------------------------------------
IMG=ghcr.io/owner/contextindex
D1=sha256:$(printf '%064d' 1); D2=sha256:$(printf '%064d' 2)
printf '### Highlights\n\n- shiny\n' > "$TMP/notes.md"
BODY=$(scripts/release/release-body.sh body "$TMP/notes.md" "$IMG" 0.9.0-beta.1 "$D1" owner/repo)
[ "$(printf '%s\n' "$BODY" | head -n 1)" = "### Highlights" ] || fail "the body starts with the highlights"
printf '### Highlights\n\n- shiny\n\n### Added\n\n- more\n' > "$TMP/sections.md"
ORDER=$(scripts/release/release-body.sh body "$TMP/sections.md" "$IMG" 0.9.0-beta.1 "$D1" owner/repo | grep -E '^### ' | tr '\n' '|')
[ "$ORDER" = "### Highlights|### Downloads|### Added|" ] || fail "the downloads table follows the highlights ($ORDER)"
grep -qF "](https://github.com/owner/repo/releases/download/v0.9.0-beta.1/contextindex-0.9.0-beta.1-win-x64.msi)" <<<"$BODY" \
  || fail "the downloads table links the assets"
grep -qx "$IMG:0.9.0-beta.1" <<<"$BODY" || fail "the body names the image tag"
if grep -q "Built from the same commit" <<<"$BODY"; then fail "a prerelease body claims a promotion"; fi
grep -qxF "All release notes: <https://docs.contextindex.ch/docs/release-notes#0-9-0-beta-1>" <<<"$BODY" \
  || fail "the body links the release notes page of the documentation at the version's anchor"
[ "$(scripts/release/release-body.sh digest "$IMG" <<<"$BODY")" = "$D1" ] || fail "digest round trip"
PROMOTED=$(scripts/release/release-body.sh body "$TMP/notes.md" "$IMG" 0.9.0 "$D1" owner/repo v0.9.0-beta.1)
grep -qF "Built from the same commit as the tested beta [v0.9.0-beta.1]" <<<"$PROMOTED" || fail "the stable body names the beta's commit"
grep -q "^version 0.9.0: the build is reproducible except for the version" <<<"$PROMOTED" || fail "the stable body names its version"
[ "$(scripts/release/release-body.sh digest "$IMG" <<<"$PROMOTED")" = "$D1" ] || fail "digest of the promoted body"
grep -qF "sha256sum -c SHA256SUMS.txt --ignore-missing" <<<"$BODY" || fail "the body shows the checksum check"
grep -qF "cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json" <<<"$BODY" || fail "the body shows the signature check"
[ "$(grep -cF -- "--certificate-identity-regexp '$(scripts/release/sigstore.sh identity owner/repo)'" <<<"$BODY")" -eq 2 ] \
  || fail "the body names the exact signing identity for the checksum file and the image"
grep -qF "cosign verify $IMG@$D1 " <<<"$BODY" || fail "the body verifies the image by digest"
grep -qF "https://github.com/owner/repo/blob/v0.9.0-beta.1/docs/VERIFY-DOWNLOAD.md" <<<"$BODY" || fail "the body links the verification guide of the tag"
awk 'BEGIN { print "### Highlights\n\n- shiny\n\n### Added"; for (i=0; i<20000; i++) print "- detail" }' > "$TMP/long-notes.md"
scripts/release/release-body.sh body "$TMP/long-notes.md" "$IMG" 0.9.0-beta.1 "$D1" owner/repo > "$TMP/long-body.md"
[ "$(wc -c < "$TMP/long-body.md")" -lt 125000 ] || fail "oversized GitHub release body"
grep -qx -- '- shiny' "$TMP/long-body.md" || fail "oversized notes lost their highlights"
grep -qF 'blob/v0.9.0-beta.1/CHANGELOG.md' "$TMP/long-body.md" || fail "oversized notes lack their full changelog link"
[ "$(scripts/release/release-body.sh digest "$IMG" < "$TMP/long-body.md")" = "$D1" ] || fail "oversized notes lost their image digest"
must_fail "an invalid digest" scripts/release/release-body.sh body "$TMP/notes.md" "$IMG" 1.0.0 sha256:abc owner/repo
must_fail "a body without digest" bash -c "echo 'no image here' | scripts/release/release-body.sh digest $IMG"
must_fail "two different digests" bash -c "printf '%s\n' '$IMG@$D1' '$IMG@$D2' | scripts/release/release-body.sh digest $IMG"
must_fail "another image's digest" bash -c "echo 'ghcr.io/other/contextindex-x@$D1' | scripts/release/release-body.sh digest $IMG"
OWNER_FP=$(sed -n 's/^PINNED=//p' scripts/release/verify-owner-signature.sh)
grep -qF "openssl dgst -sha256 -verify release-signing.pem -signature SHA256SUMS.txt.sig SHA256SUMS.txt" <<<"$BODY" || fail "the body shows the owner signature check"
grep -qF "https://raw.githubusercontent.com/owner/repo/v0.9.0-beta.1/keys/release-signing.pub" <<<"$BODY" || fail "the body links the owner key of the tag"
grep -qF "$OWNER_FP" <<<"$BODY" || fail "the body names the pinned owner key fingerprint"

# ---- Owner signature of SHA256SUMS.txt (keys/release-signing.pub, verify-owner-signature.sh/.ps1); a throwaway key, never the real one ----
[ "$(openssl pkey -pubin -in keys/release-signing.pub -outform DER | { sha256sum 2>/dev/null || shasum -a 256; } | cut -d' ' -f1)" = "$OWNER_FP" ]   || fail "keys/release-signing.pub does not match the pinned fingerprint"
OS="$TMP/owner"; mkdir -p "$OS"
openssl ecparam -name prime256v1 -genkey -noout -out "$OS/throwaway.pem" 2>/dev/null
openssl pkey -in "$OS/throwaway.pem" -pubout -out "$OS/throwaway.pub.pem"
TFP=$(openssl pkey -pubin -in "$OS/throwaway.pub.pem" -outform DER | { sha256sum 2>/dev/null || shasum -a 256; } | cut -d' ' -f1)
printf '%064d  contextindex-1.0.0-linux-x64.tar.gz\n' 7 >"$OS/SHA256SUMS.txt"
openssl dgst -sha256 -sign "$OS/throwaway.pem" -out "$OS/SHA256SUMS.txt.sig" "$OS/SHA256SUMS.txt"
VOS=scripts/release/verify-owner-signature.sh
"$VOS" "$OS/SHA256SUMS.txt" --key "$OS/throwaway.pub.pem" --fingerprint "$TFP" >/dev/null || fail "owner signature: a valid signature is rejected"
must_fail "owner signature: a key that is not the pinned one" "$VOS" "$OS/SHA256SUMS.txt" --key "$OS/throwaway.pub.pem"
must_fail "owner signature: the real key for a throwaway signature" "$VOS" "$OS/SHA256SUMS.txt"
cp "$OS/SHA256SUMS.txt" "$OS/tampered.txt"; printf '%064d  extra.zip\n' 8 >>"$OS/tampered.txt"
must_fail "owner signature: a changed SHA256SUMS.txt" "$VOS" "$OS/tampered.txt" --sig "$OS/SHA256SUMS.txt.sig" --key "$OS/throwaway.pub.pem" --fingerprint "$TFP"
printf 'not a signature' > "$OS/garbage.sig"
must_fail "owner signature: a garbage signature" "$VOS" "$OS/SHA256SUMS.txt" --sig "$OS/garbage.sig" --key "$OS/throwaway.pub.pem" --fingerprint "$TFP"
must_fail "owner signature: a missing signature" "$VOS" "$OS/SHA256SUMS.txt" --sig "$OS/none.sig" --key "$OS/throwaway.pub.pem" --fingerprint "$TFP"
if command -v pwsh >/dev/null; then # the PowerShell twin (.NET only), same cases
  VPS() { pwsh -NoProfile -File scripts/release/verify-owner-signature.ps1 "$@"; }
  VPS -Sums "$OS/SHA256SUMS.txt" -Key "$OS/throwaway.pub.pem" -Fingerprint "$TFP" >/dev/null || fail "owner signature (PowerShell): a valid signature is rejected"
  must_fail "owner signature (PowerShell): a key that is not the pinned one" VPS -Sums "$OS/SHA256SUMS.txt" -Key "$OS/throwaway.pub.pem"
  must_fail "owner signature (PowerShell): a changed SHA256SUMS.txt" VPS -Sums "$OS/tampered.txt" -Signature "$OS/SHA256SUMS.txt.sig" -Key "$OS/throwaway.pub.pem" -Fingerprint "$TFP"
  must_fail "owner signature (PowerShell): a garbage signature" VPS -Sums "$OS/SHA256SUMS.txt" -Signature "$OS/garbage.sig" -Key "$OS/throwaway.pub.pem" -Fingerprint "$TFP"
else
  echo "note: pwsh not found, PowerShell verifier not tested" >&2
fi

# ---- ONNX Runtime of the release archives (onnx-flavor.sh, check-onnx-runtime.sh): DirectML for win-*, the CUDA-capable core for linux-x64, the CPU build elsewhere, never DirectML.dll
flavor() { env -u CONTEXTINDEX_DIRECTML -u CONTEXTINDEX_ONNX_GPU_CORE ${1:+CONTEXTINDEX_DIRECTML=$1} ${3:+CONTEXTINDEX_ONNX_GPU_CORE=$3} scripts/release/onnx-flavor.sh "$2"; }
[ "$(flavor "" win-x64)" = directml ] || fail "flavor: win-x64 gets the DirectML build by default"
[ "$(flavor "" win-arm64)" = directml ] || fail "flavor: win-arm64 gets the DirectML build by default"
[ "$(flavor auto win-x64)" = directml ] || fail "flavor: auto"
[ "$(flavor true win-x64)" = directml ] || fail "flavor: true"
[ "$(flavor false win-x64)" = cpu ] || fail "flavor: false builds win-x64 with the CPU build"
[ "$(flavor "" win-x64 false)" = directml ] || fail "flavor: the GPU-core switch does not touch win-x64"
for rid in linux-arm64 osx-arm64 osx-x64; do
  [ "$(flavor "" "$rid")" = cpu ] || fail "flavor: $rid gets the CPU build"
  [ "$(flavor true "$rid")" = cpu ] || fail "flavor: true never gives $rid DirectML"
  [ "$(flavor "" "$rid" true)" = cpu ] || fail "flavor: the GPU core exists only for linux-x64 (not $rid)"
done
[ "$(flavor "" linux-x64)" = gpu-core ] || fail "flavor: linux-x64 gets the CUDA-capable core by default"
[ "$(flavor true linux-x64)" = gpu-core ] || fail "flavor: true never gives linux-x64 DirectML"
[ "$(flavor "" linux-x64 auto)" = gpu-core ] || fail "flavor: auto gives linux-x64 the CUDA-capable core"
[ "$(flavor "" linux-x64 true)" = gpu-core ] || fail "flavor: true gives linux-x64 the CUDA-capable core"
[ "$(flavor "" linux-x64 false)" = cpu ] || fail "flavor: false builds linux-x64 with the CPU package's core"
must_fail "flavor: an unknown CONTEXTINDEX_DIRECTML value" env CONTEXTINDEX_DIRECTML=yes scripts/release/onnx-flavor.sh win-x64
must_fail "flavor: an unknown CONTEXTINDEX_ONNX_GPU_CORE value" env CONTEXTINDEX_ONNX_GPU_CORE=yes scripts/release/onnx-flavor.sh linux-x64
ort_stage() { # <folder> <library name> <content>: web/ and cli/ with a stand-in native ONNX Runtime library (Linux: with its provider-bridge library)
  rm -rf "$1"; mkdir -p "$1/web" "$1/cli"; printf '%s' "$3" > "$1/web/$2"; printf '%s' "$3" > "$1/cli/$2"
  case "$2" in libonnxruntime.so) printf 'bridge' > "$1/web/libonnxruntime_providers_shared.so"; printf 'bridge' > "$1/cli/libonnxruntime_providers_shared.so" ;; esac
}
ORT="$TMP/ort"
ort_stage "$ORT" onnxruntime.dll "MZ ... delay import DirectML.dll ..."
scripts/release/check-onnx-runtime.sh "$ORT" win-x64 directml >/dev/null || fail "check-onnx-runtime: the DirectML build is rejected"
must_fail "check-onnx-runtime: the DirectML build where the CPU build is expected" scripts/release/check-onnx-runtime.sh "$ORT" win-x64 cpu
printf 'DirectML' > "$ORT/web/DirectML.dll"
must_fail "check-onnx-runtime: a shipped DirectML.dll" scripts/release/check-onnx-runtime.sh "$ORT" win-x64 directml
ort_stage "$ORT" onnxruntime.dll "MZ ... cpu only ..."
scripts/release/check-onnx-runtime.sh "$ORT" win-x64 cpu >/dev/null || fail "check-onnx-runtime: the CPU build is rejected"
must_fail "check-onnx-runtime: the CPU build where DirectML is expected" scripts/release/check-onnx-runtime.sh "$ORT" win-x64 directml
rm "$ORT/cli/onnxruntime.dll"
must_fail "check-onnx-runtime: cli/ without ONNX Runtime" scripts/release/check-onnx-runtime.sh "$ORT" win-x64 cpu
# Linux: the CUDA-capable core exports OrtSessionOptionsAppendExecutionProvider_CUDA, the CPU package's core does not.
ort_stage "$ORT" libonnxruntime.so "ELF OrtGetApiBase OrtSessionOptionsAppendExecutionProvider_CPU OrtSessionOptionsAppendExecutionProvider_CUDA OrtSessionOptionsAppendExecutionProvider_Tensorrt"
scripts/release/check-onnx-runtime.sh "$ORT" linux-x64 gpu-core >/dev/null || fail "check-onnx-runtime: the linux-x64 GPU-core build is rejected"
must_fail "check-onnx-runtime: the GPU-core build where the CPU core is expected" scripts/release/check-onnx-runtime.sh "$ORT" linux-x64 cpu
must_fail "check-onnx-runtime: the GPU-core build for linux-arm64" scripts/release/check-onnx-runtime.sh "$ORT" linux-arm64 gpu-core
rm "$ORT/cli/libonnxruntime_providers_shared.so"
must_fail "check-onnx-runtime: cli/ without the provider-bridge library" scripts/release/check-onnx-runtime.sh "$ORT" linux-x64 gpu-core
printf 'bridge2' > "$ORT/cli/libonnxruntime_providers_shared.so"
must_fail "check-onnx-runtime: web/ and cli/ with different provider-bridge libraries" scripts/release/check-onnx-runtime.sh "$ORT" linux-x64 gpu-core
printf 'bridge' > "$ORT/cli/libonnxruntime_providers_shared.so"
for shipped in libonnxruntime_providers_cuda.so libonnxruntime_providers_tensorrt.so libcudart.so.13 libcublas.so.13 libcudnn.so.9 libnvrtc.so.13; do
  printf 'x' > "$ORT/web/$shipped"
  must_fail "check-onnx-runtime: a shipped $shipped" scripts/release/check-onnx-runtime.sh "$ORT" linux-x64 gpu-core
  rm "$ORT/web/$shipped"
done
scripts/release/check-onnx-runtime.sh "$ORT" linux-x64 gpu-core >/dev/null || fail "check-onnx-runtime: the linux-x64 GPU-core build is rejected after the removals"
printf 'x' > "$ORT/web/libonnxruntime_providers_webgpu.so"
scripts/release/check-onnx-runtime.sh "$ORT" linux-x64 gpu-core >/dev/null || fail "check-onnx-runtime: the WebGPU plug-in library next to the core is rejected"
ort_stage "$ORT" libonnxruntime.so "ELF OrtGetApiBase OrtSessionOptionsAppendExecutionProvider_CPU"
scripts/release/check-onnx-runtime.sh "$ORT" linux-x64 cpu >/dev/null || fail "check-onnx-runtime: a Linux CPU core is rejected where the CPU core is expected"
scripts/release/check-onnx-runtime.sh "$ORT" linux-arm64 cpu >/dev/null || fail "check-onnx-runtime: a linux-arm64 archive is rejected"
must_fail "check-onnx-runtime: the CPU core where the GPU core is expected" scripts/release/check-onnx-runtime.sh "$ORT" linux-x64 gpu-core
must_fail "check-onnx-runtime: DirectML for Linux" scripts/release/check-onnx-runtime.sh "$ORT" linux-x64 directml
ort_stage "$ORT" libonnxruntime.dylib "Mach-O"
scripts/release/check-onnx-runtime.sh "$ORT" osx-arm64 cpu >/dev/null || fail "check-onnx-runtime: a macOS archive is rejected"
grep -q 'onnx-flavor.sh' scripts/release/build-artifact.sh || fail "build-artifact.sh does not choose the ONNX Runtime build with onnx-flavor.sh"
grep -q 'check-onnx-runtime.sh' scripts/release/build-artifact.sh || fail "build-artifact.sh does not check the ONNX Runtime of the archive"
# The build's own default follows the build machine (DirectML on Windows, Directory.Build.props): both values are passed explicitly.
grep -q -- '-p:ContextIndexDirectML=true' scripts/release/build-artifact.sh || fail "build-artifact.sh does not pass ContextIndexDirectML=true for directml"
grep -q -- '-p:ContextIndexDirectML=false' scripts/release/build-artifact.sh || fail "build-artifact.sh does not pass ContextIndexDirectML=false for cpu"
grep -q -- '-p:ContextIndexOnnxGpuCore=true' scripts/release/build-artifact.sh || fail "build-artifact.sh does not pass ContextIndexOnnxGpuCore=true for gpu-core"
grep -q -- '-p:ContextIndexOnnxGpuCore=false' scripts/release/build-artifact.sh || fail "build-artifact.sh does not pass ContextIndexOnnxGpuCore=false for the other builds"
grep -q -- 'ContextIndexOnnxGpuCore=' docker/Dockerfile || fail "docker/Dockerfile does not choose the ONNX Runtime core of linux/amd64"
if grep -Eq 'CONTEXTINDEX_DIRECTML: *"?false' .github/workflows/release.yml; then fail "release.yml builds the Windows archive without GPU embeddings"; fi

# ---- GitHub steps against a stub of gh (no network) -----------------------------------------------------------------------------------
STUB="$TMP/stub"; mkdir -p "$STUB/bin" "$STUB/state"
cat > "$STUB/bin/gh" <<'EOF'
#!/usr/bin/env bash
# gh stub: answers from $STUB_STATE, records every call in $STUB_STATE/log.
echo "gh $*" >> "$STUB_STATE/log"
case "$1 $2" in
  "api repos/o/r/git/ref/tags/"*) [ -f "$STUB_STATE/ref" ] && cat "$STUB_STATE/ref" && exit 0; exit 1 ;;
  "api repos/o/r/git/tags/"*) cat "$STUB_STATE/tagged" ;;
  "api repos/o/r/git/tags") echo tagobject ;;
  "api repos/o/r/git/refs") ;;
  "release view") [ -f "$STUB_STATE/draft" ] && cat "$STUB_STATE/draft" && exit 0; exit 1 ;;
  "release create") # keeps the uploaded files (the arguments before the first flag); STUB_UPLOAD=corrupt|drop damages one
    mkdir -p "$STUB_STATE/assets"; shift 3
    while [ $# -gt 0 ] && [ "${1#--}" = "$1" ]; do cp "$1" "$STUB_STATE/assets/"; shift; done
    case "${STUB_UPLOAD:-}" in
      corrupt) printf 'x' >> "$(ls -d "$STUB_STATE"/assets/contextindex-* | head -n 1)" ;;
      drop) rm "$(ls -d "$STUB_STATE"/assets/contextindex-* | head -n 1)" ;;
      signature) printf ' ' >> "$STUB_STATE/assets/SHA256SUMS.txt.sigstore.json" ;;
    esac ;;
  "release download") cp "$STUB_STATE"/assets/* "$5/" ;;
  "release delete"|"release edit") ;;
  *) echo "unexpected gh call: $*" >&2; exit 2 ;;
esac
EOF
chmod +x "$STUB/bin/gh"
stub() { rm -rf "$STUB/state"; mkdir -p "$STUB/state"; }
run_stub() { PATH="$STUB/bin:$PATH" STUB_STATE="$STUB/state" GITHUB_REPOSITORY=o/r PYTHON="$PY" "$@"; }
C40=$(printf 'c%.0s' $(seq 1 40)); O40=$(printf 'd%.0s' $(seq 1 40))
stub; run_stub scripts/release/create-tag.sh v1.0.0 "$C40" "ContextIndex 1.0.0" >/dev/null || fail "create-tag: new tag"
grep -q "gh api repos/o/r/git/tags -f tag=v1.0.0 -f message=ContextIndex 1.0.0 -f object=$C40 -f type=commit" "$STUB/state/log" || fail "create-tag: annotated tag object"
grep -q "gh api repos/o/r/git/refs -f ref=refs/tags/v1.0.0 -f sha=tagobject" "$STUB/state/log" || fail "create-tag: tag ref"
stub; echo "tag annotated" > "$STUB/state/ref"; echo "$C40" > "$STUB/state/tagged"
run_stub scripts/release/create-tag.sh v1.0.0 "$C40" m >/dev/null || fail "create-tag: existing tag on the same commit"
if grep -q "git/refs -f" "$STUB/state/log"; then fail "create-tag: an existing tag is created again"; fi
stub; echo "commit $O40" > "$STUB/state/ref"
must_fail "create-tag: an existing tag on another commit" run_stub scripts/release/create-tag.sh v1.0.0 "$C40" m
must_fail "create-tag: an invalid commit" run_stub scripts/release/create-tag.sh v1.0.0 main m
release_folder "$TMP/rel" 0.9.0-beta.1; printf '%s' "$BUNDLE_JSON" > "$TMP/rel/SHA256SUMS.txt.sigstore.json"
stub; run_stub scripts/release/github-release.sh v0.9.0-beta.1 "ContextIndex 0.9.0-beta.1" "$TMP/notes.md" true false "$TMP/rel" >/dev/null || fail "github-release: prerelease"
grep -q "gh release create v0.9.0-beta.1 $TMP/rel/.* --verify-tag --draft .* --prerelease" "$STUB/state/log" || fail "github-release: draft prerelease"
grep -q "gh release download v0.9.0-beta.1 --dir " "$STUB/state/log" || fail "github-release: the draft's assets are checked before publishing"
diff -qr "$TMP/rel" "$STUB/state/assets" >/dev/null || fail "github-release: every asset, SHA256SUMS.txt and its signature are attached"
grep -q "gh release edit v0.9.0-beta.1 --draft=false --latest=false" "$STUB/state/log" || fail "github-release: a prerelease is never latest"
stub; echo true > "$STUB/state/draft"
run_stub scripts/release/github-release.sh v0.9.0 "ContextIndex 0.9.0" "$TMP/notes.md" false true "$TMP/rel" >/dev/null || fail "github-release: stable over a stale draft"
grep -q "gh release delete v0.9.0 --yes" "$STUB/state/log" || fail "github-release: stale draft replaced"
if grep -q -- "--prerelease" "$STUB/state/log"; then fail "github-release: stable marked as prerelease"; fi
grep -q "gh release edit v0.9.0 --draft=false --latest$" "$STUB/state/log" || fail "github-release: newest stable is latest"
stub; run_stub scripts/release/github-release.sh v0.9.1 t "$TMP/notes.md" false false "$TMP/rel" >/dev/null
grep -q "gh release edit v0.9.1 --draft=false --latest=false" "$STUB/state/log" || fail "github-release: an older line's hotfix is not latest"
stub; echo false > "$STUB/state/draft"
must_fail "github-release: changing a published release" run_stub scripts/release/github-release.sh v0.9.0 t "$TMP/notes.md" false true "$TMP/rel"
# The draft stays unpublished when what was attached is not what was checked and signed, or when the folder is not signed.
for damage in corrupt drop signature; do
  stub; must_fail "github-release: an attached asset damaged ($damage)" run_stub env STUB_UPLOAD=$damage scripts/release/github-release.sh v0.9.0 t "$TMP/notes.md" false true "$TMP/rel"
  if grep -q "release edit" "$STUB/state/log"; then fail "github-release: a draft with damaged assets ($damage) was published"; fi
done
rm "$TMP/rel/SHA256SUMS.txt.sigstore.json"
stub; must_fail "github-release: assets without signature" run_stub scripts/release/github-release.sh v0.9.0 t "$TMP/notes.md" false true "$TMP/rel"
if grep -qs "release create" "$STUB/state/log"; then fail "github-release: an unsigned folder was uploaded"; fi
printf '%s' "$BUNDLE_JSON" > "$TMP/rel/SHA256SUMS.txt.sigstore.json"; printf 'x' > "$TMP/rel/unlisted.zip"
stub; must_fail "github-release: an asset missing from SHA256SUMS.txt" run_stub scripts/release/github-release.sh v0.9.0 t "$TMP/notes.md" false true "$TMP/rel"
rm "$TMP/rel/unlisted.zip"
# The .NET tool packages of the CLI and the client agent (check-cli-tool-packages.py): a well-formed set passes, each defect fails.
tool_packages() { # <directory> <variant> [cli|agent]: a minimal pointer package plus the six RID packages, with one defect per variant
  rm -rf "$1"; mkdir -p "$1"
  "$PY" - "$1" "$2" "${3:-cli}" <<'EOF'
import json, struct, sys, zipfile
out, variant, tool = sys.argv[1], sys.argv[2], sys.argv[3]
version = "1.2.3-beta.1"
grammars = ["tree-sitter"] + [f"tree-sitter-{g}" for g in ("typescript", "tsx", "javascript", "python", "java", "go", "rust", "php", "ruby", "c", "cpp", "scala", "bash", "haskell", "julia")]
natives = {"win-x64": ["onnxruntime.dll", "onnxruntime_providers_shared.dll", "e_sqlite3.dll"] + [g + ".dll" for g in grammars],
           "win-arm64": ["onnxruntime.dll", "onnxruntime_providers_shared.dll", "e_sqlite3.dll"] + [g + ".dll" for g in grammars],
           "linux-x64": ["libonnxruntime.so", "libonnxruntime_providers_shared.so", "libe_sqlite3.so"] + [f"lib{g}.so" for g in grammars],
           "linux-arm64": ["libonnxruntime.so", "libonnxruntime_providers_shared.so", "libe_sqlite3.so"] + [f"lib{g}.so" for g in grammars],
           "osx-arm64": ["libonnxruntime.dylib", "libe_sqlite3.dylib"] + [f"lib{g}.dylib" for g in grammars]}
package_id, command, frameworks = "ContextIndex.Cli", "contextindex", ["Microsoft.NETCore.App", "Microsoft.AspNetCore.App"]
if tool == "agent":
    # The client agent: the .NET runtime only, SQLite as its only native library.
    package_id, command, frameworks = "ContextIndex.Agent", "contextindex-agent", ["Microsoft.NETCore.App"]
    # The server's platforms plus Intel Macs (osx-x64): the server is not built there.
    natives = {rid: [lib for lib in libs if "sqlite" in lib] for rid, libs in natives.items()} | {"osx-x64": ["libe_sqlite3.dylib"]}
def package(file, package_id, package_type, files):
    spec = (f'<package xmlns="http://schemas.microsoft.com/packaging/2012/06/nuspec.xsd"><metadata><id>{package_id}</id>'
            f'<version>{version}</version><packageTypes><packageType name="{package_type}" /></packageTypes></metadata></package>')
    with zipfile.ZipFile(f"{out}/{file}", "w") as z:
        z.writestr(f"{package_id}.nuspec", spec)
        for name in ("LICENSE.md", "THIRD-PARTY-NOTICES.md", "README.md"): z.writestr(name, "x")
        for name, content in files.items(): z.writestr(name, content)
rids = "".join(f'<RuntimeIdentifierPackage RuntimeIdentifier="{r}" Id="{package_id}.{r}" />' for r in natives
              if not (variant == "pointer-without-osx-x64" and r == "osx-x64"))
package(f"{package_id}.{version}.nupkg", package_id, "DotnetTool", {"tools/any/any/DotnetToolSettings.xml":
        f'<DotNetCliTool Version="2"><Commands><Command Name="{command}" /></Commands><RuntimeIdentifierPackages>{rids}</RuntimeIdentifierPackages></DotNetCliTool>'})
runner = "executable" if variant == "runner" else "dotnet"
# A minimal PE32 header with a CLI data directory, as on the actual managed entry point.
managed = bytearray(512)
managed[:2] = b"MZ"
struct.pack_into("<I", managed, 0x3C, 0x80)
managed[0x80:0x84] = b"PE\0\0"
optional = 0x80 + 24
struct.pack_into("<H", managed, optional, 0x10B)
struct.pack_into("<I", managed, optional + 92, 16)
struct.pack_into("<II", managed, optional + 96 + 14 * 8, 0x2000, 72)
for rid, libs in natives.items():
    if variant == "missing-rid" and rid == "osx-arm64": continue
    if variant == "missing-osx-x64" and rid == "osx-x64": continue
    p = f"tools/net11.0/{rid}/"
    files = {p + "DotnetToolSettings.xml": f'<DotNetCliTool Version="1"><Commands><Command Name="{command}" EntryPoint="{command}.dll" Runner="{runner}" /></Commands></DotNetCliTool>',
             p + f"{command}.dll": managed, p + f"{command}.deps.json": "{}",
             p + f"{command}.runtimeconfig.json": json.dumps({"runtimeOptions": {"tfm": "net11.0", "frameworks": [{"name": f} for f in frameworks]}})}
    files.update({p + lib: "native" for lib in libs if not (variant == "no-onnx" and rid == "linux-x64" and "onnxruntime" in lib)
                  and not (variant == "no-sqlite" and rid == "win-arm64" and "sqlite" in lib)
                  and not (variant == "no-grammar" and rid == "osx-arm64" and "tree-sitter-python" in lib)})
    if variant == "extra-grammar" and rid == "linux-arm64": files[p + "libtree-sitter-verilog.so"] = "native"
    if variant == "apphost": files[p + command] = "apphost"
    if variant == "foreign-root" and rid == "linux-x64": files[p + "onnxruntime.dll"] = "native"
    if variant == "foreign": files[p + "runtimes/ios/native/libonnxruntime.a"] = "native"
    package(f"{package_id}.{rid}.{version}.nupkg", f"{package_id}.{rid}", "DotnetToolRidPackage", files)
EOF
}
tool_packages "$TMP/tool" ok
"$PY" scripts/release/check-cli-tool-packages.py "$TMP/tool" 1.2.3-beta.1 >/dev/null || fail "tool packages: a well-formed set is rejected"
must_fail "tool packages: another version" "$PY" scripts/release/check-cli-tool-packages.py "$TMP/tool" 1.2.3
for variant in missing-rid no-onnx no-grammar extra-grammar apphost foreign foreign-root runner; do
  tool_packages "$TMP/tool" "$variant"
  must_fail "tool packages: defect '$variant'" "$PY" scripts/release/check-cli-tool-packages.py "$TMP/tool" 1.2.3-beta.1
done
tool_packages "$TMP/tool" ok agent
"$PY" scripts/release/check-cli-tool-packages.py "$TMP/tool" 1.2.3-beta.1 --tool agent >/dev/null || fail "agent tool packages: a well-formed set is rejected"
must_fail "agent tool packages: checked as the CLI" "$PY" scripts/release/check-cli-tool-packages.py "$TMP/tool" 1.2.3-beta.1
for variant in missing-osx-x64 pointer-without-osx-x64 no-sqlite apphost foreign runner; do
  tool_packages "$TMP/tool" "$variant" agent
  must_fail "agent tool packages: defect '$variant'" "$PY" scripts/release/check-cli-tool-packages.py "$TMP/tool" 1.2.3-beta.1 --tool agent
done
echo "release scripts OK"
