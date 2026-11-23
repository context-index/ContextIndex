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
printf '# Changelog\n\n## [1.4.0] - 2030-04-01\n\n### Fixed\n\n- fix\n\n### Highlights\n\n- late\n' > "$TMP/LATE.md"
if scripts/release/changelog-notes.sh 1.4.0 "$TMP/LATE.md" >/dev/null 2>&1; then fail "highlights after another section accepted"; fi

# ---- Release pipeline plan (scripts/release/plan.sh): branches, commits, tags, prerelease and promotion rules ----------------------------
ROOT=$(pwd)
PLAN="$ROOT/scripts/release/plan.sh"
G() { git -c user.name=self-test -c user.email=self-test@example.invalid -c commit.gpgsign=false -c tag.gpgsign=false -c init.defaultBranch=main "$@"; }
out() { sed -n "s/^$1=//p"; }
must_fail() { local why=$1; shift; if "$@" >/dev/null 2>&1; then fail "accepted: $why"; fi; }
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
grep -qx "$IMG:0.9.0-beta.1" <<<"$BODY" || fail "the body names the image tag"
if grep -q "Built from the same commit" <<<"$BODY"; then fail "a prerelease body claims a promotion"; fi
[ "$(scripts/release/release-body.sh digest "$IMG" <<<"$BODY")" = "$D1" ] || fail "digest round trip"
PROMOTED=$(scripts/release/release-body.sh body "$TMP/notes.md" "$IMG" 0.9.0 "$D1" owner/repo v0.9.0-beta.1)
grep -qF "Built from the same commit as the tested beta [v0.9.0-beta.1]" <<<"$PROMOTED" || fail "the stable body names the beta's commit"
grep -q "^version 0.9.0: the build is reproducible except for the version" <<<"$PROMOTED" || fail "the stable body names its version"
[ "$(scripts/release/release-body.sh digest "$IMG" <<<"$PROMOTED")" = "$D1" ] || fail "digest of the promoted body"
must_fail "an invalid digest" scripts/release/release-body.sh body "$TMP/notes.md" "$IMG" 1.0.0 sha256:abc owner/repo
must_fail "a body without digest" bash -c "echo 'no image here' | scripts/release/release-body.sh digest $IMG"
must_fail "two different digests" bash -c "printf '%s\n' '$IMG@$D1' '$IMG@$D2' | scripts/release/release-body.sh digest $IMG"
must_fail "another image's digest" bash -c "echo 'ghcr.io/other/contextindex-x@$D1' | scripts/release/release-body.sh digest $IMG"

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
  "release delete"|"release create"|"release edit") ;;
  *) echo "unexpected gh call: $*" >&2; exit 2 ;;
esac
EOF
chmod +x "$STUB/bin/gh"
stub() { rm -rf "$STUB/state"; mkdir -p "$STUB/state"; }
run_stub() { PATH="$STUB/bin:$PATH" STUB_STATE="$STUB/state" GITHUB_REPOSITORY=o/r "$@"; }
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
mkdir -p "$TMP/rel"; printf 'a' > "$TMP/rel/a.zip"
stub; run_stub scripts/release/github-release.sh v0.9.0-beta.1 "ContextIndex 0.9.0-beta.1" "$TMP/notes.md" true false "$TMP/rel" >/dev/null || fail "github-release: prerelease"
grep -q "gh release create v0.9.0-beta.1 $TMP/rel/a.zip --verify-tag --draft .* --prerelease" "$STUB/state/log" || fail "github-release: draft prerelease"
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
# The CLI's .NET tool packages (check-cli-tool-packages.py): a well-formed set passes, each defect fails.
PY=python3; "$PY" -c "" 2>/dev/null || PY=python
tool_packages() { # <directory> <variant>: a minimal pointer package plus the four RID packages, with one defect per variant
  rm -rf "$1"; mkdir -p "$1"
  "$PY" - "$1" "$2" <<'EOF'
import json, sys, zipfile
out, variant = sys.argv[1], sys.argv[2]
version = "1.2.3-beta.1"
grammars = ["tree-sitter"] + [f"tree-sitter-{g}" for g in ("typescript", "tsx", "javascript", "python", "java", "go", "rust", "php", "ruby", "c", "cpp", "scala", "bash", "haskell", "julia")]
natives = {"win-x64": ["onnxruntime.dll", "onnxruntime_providers_shared.dll", "e_sqlite3.dll"] + [g + ".dll" for g in grammars],
           "linux-x64": ["libonnxruntime.so", "libonnxruntime_providers_shared.so", "libe_sqlite3.so"] + [f"lib{g}.so" for g in grammars],
           "linux-arm64": ["libonnxruntime.so", "libonnxruntime_providers_shared.so", "libe_sqlite3.so"] + [f"lib{g}.so" for g in grammars],
           "osx-arm64": ["libonnxruntime.dylib", "libe_sqlite3.dylib"] + [f"lib{g}.dylib" for g in grammars]}
def package(file, package_id, package_type, files):
    spec = (f'<package xmlns="http://schemas.microsoft.com/packaging/2012/06/nuspec.xsd"><metadata><id>{package_id}</id>'
            f'<version>{version}</version><packageTypes><packageType name="{package_type}" /></packageTypes></metadata></package>')
    with zipfile.ZipFile(f"{out}/{file}", "w") as z:
        z.writestr(f"{package_id}.nuspec", spec)
        for name in ("LICENSE.md", "THIRD-PARTY-NOTICES.md", "README.md"): z.writestr(name, "x")
        for name, content in files.items(): z.writestr(name, content)
rids = "".join(f'<RuntimeIdentifierPackage RuntimeIdentifier="{r}" Id="ContextIndex.Cli.{r}" />' for r in natives)
package(f"ContextIndex.Cli.{version}.nupkg", "ContextIndex.Cli", "DotnetTool", {"tools/any/any/DotnetToolSettings.xml":
        f'<DotNetCliTool Version="2"><Commands><Command Name="contextindex" /></Commands><RuntimeIdentifierPackages>{rids}</RuntimeIdentifierPackages></DotNetCliTool>'})
runner = "executable" if variant == "runner" else "dotnet"
for rid, libs in natives.items():
    if variant == "missing-rid" and rid == "osx-arm64": continue
    p = f"tools/net11.0/{rid}/"
    files = {p + "DotnetToolSettings.xml": f'<DotNetCliTool Version="1"><Commands><Command Name="contextindex" EntryPoint="contextindex.dll" Runner="{runner}" /></Commands></DotNetCliTool>',
             p + "contextindex.dll": "managed", p + "contextindex.deps.json": "{}",
             p + "contextindex.runtimeconfig.json": json.dumps({"runtimeOptions": {"tfm": "net11.0", "frameworks": [{"name": "Microsoft.NETCore.App"}, {"name": "Microsoft.AspNetCore.App"}]}})}
    files.update({p + lib: "native" for lib in libs if not (variant == "no-onnx" and rid == "linux-x64" and "onnxruntime" in lib)
                  and not (variant == "no-grammar" and rid == "osx-arm64" and "tree-sitter-python" in lib)})
    if variant == "extra-grammar" and rid == "linux-arm64": files[p + "libtree-sitter-verilog.so"] = "native"
    if variant == "apphost": files[p + "contextindex"] = "apphost"
    if variant == "foreign": files[p + "runtimes/ios/native/libonnxruntime.a"] = "native"
    package(f"ContextIndex.Cli.{rid}.{version}.nupkg", f"ContextIndex.Cli.{rid}", "DotnetToolRidPackage", files)
EOF
}
tool_packages "$TMP/tool" ok
"$PY" scripts/release/check-cli-tool-packages.py "$TMP/tool" 1.2.3-beta.1 >/dev/null || fail "tool packages: a well-formed set is rejected"
must_fail "tool packages: another version" "$PY" scripts/release/check-cli-tool-packages.py "$TMP/tool" 1.2.3
for variant in missing-rid no-onnx no-grammar extra-grammar apphost foreign runner; do
  tool_packages "$TMP/tool" "$variant"
  must_fail "tool packages: defect '$variant'" "$PY" scripts/release/check-cli-tool-packages.py "$TMP/tool" 1.2.3-beta.1
done
echo "release scripts OK"
