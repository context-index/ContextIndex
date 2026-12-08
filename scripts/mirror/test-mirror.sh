#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Self-test of the backup mirror scripts (run by CI; no network): the steps of .github/workflows/mirror.yml against a local source
# and two local bare repositories as the GitHub and Azure DevOps mirrors, including a force-push, deletions and a restore.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
TMP=$(mktemp -d); trap 'rm -rf "$TMP"' EXIT
fail() { echo "FAIL: $*" >&2; [ ! -f "$TMP/out" ] || cat "$TMP/out" >&2; exit 1; }
unset MIRROR_GITHUB_URL MIRROR_GITHUB_TOKEN MIRROR_AZURE_URL MIRROR_AZURE_TOKEN SOURCE_URL SOURCE_TOKEN MIRROR_TOKEN MIRROR_VERBOSE GITHUB_OUTPUT GITHUB_RUN_ID
export GIT_CONFIG_GLOBAL="$TMP/gitconfig" GIT_CONFIG_NOSYSTEM=1
git config --global user.name test
git config --global user.email test@example.invalid
git config --global init.defaultBranch main
git config --global protocol.file.allow always
git config --global core.autocrlf false

git init --quiet --bare "$TMP/source.git"
git init --quiet --bare "$TMP/github.git"
git init --quiet --bare "$TMP/azure.git"
# The second mirror refuses refs outside heads and tags: the backup refs must fall back to tags.
cat > "$TMP/azure.git/hooks/update" <<'EOF'
#!/bin/sh
case "$1" in refs/heads/*|refs/tags/*) exit 0 ;; *) echo "namespace not allowed" >&2; exit 1 ;; esac
EOF
chmod +x "$TMP/azure.git/hooks/update"
git clone --quiet "$TMP/source.git" "$TMP/work" 2>/dev/null
w() { git -C "$TMP/work" "$@"; }
commit() { echo "$1" >> "$TMP/work/file"; w add file; w commit --quiet -m "$1"; }
commit one
w push --quiet origin HEAD:refs/heads/main
commit two
w push --quiet origin HEAD:refs/heads/main HEAD:refs/heads/feature/secret-name
w tag -a v1 -m v1; w tag light
w push --quiet origin v1 light
commit side
w push --quiet origin HEAD:refs/heads/topic
w reset --quiet --hard HEAD~1
# A pull request ref of the source is never mirrored.
w push --quiet origin HEAD:refs/pull/1/head

run() { # mode expected-exit expected-state
  local status=0
  : > "$TMP/output"
  rm -rf "$TMP/run"
  GITHUB_OUTPUT="$TMP/output" MIRROR_WORK="$TMP/run" bash "$here/run.sh" "$1" > "$TMP/out" 2>&1 || status=$?
  [ "$status" -eq "$2" ] || fail "run $1: exit $status, expected $2"
  grep -qx "state=$3" "$TMP/output" || fail "run $1: state is not $3"
  # The log of a public repository: no ref names.
  ! grep -q -E 'secret-name|refs/heads/topic' "$TMP/out" || fail "run $1 prints ref names"
}
refs() { git -C "$1" for-each-ref --format='%(objectname) %(refname)' refs/heads/ refs/tags/ | grep -v -E ' refs/(heads/mirror-export|tags/backup/)' || true; }
equal() { [ "$(refs "$TMP/source.git")" = "$(refs "$1")" ] || fail "$1 differs from the source"; }
sha() { git -C "$1" rev-parse "$2"; }

# 1. Not configured: a clean no-op.
export SOURCE_URL="$TMP/source.git"
run sync 0 skipped
[ "$(bash "$here/run.sh" check)" = "configured=false" ] || fail "check without targets"
[ -z "$(refs "$TMP/github.git")" ] || fail "the no-op pushed"
status=0; MIRROR_GITHUB_URL="$TMP/github.git" bash "$here/run.sh" sync > "$TMP/out" 2>&1 || status=$?
[ $status -eq 1 ] || fail "a URL without its token must fail"

export MIRROR_GITHUB_URL="$TMP/github.git" MIRROR_GITHUB_TOKEN=dummy-github-token
export MIRROR_AZURE_URL="$TMP/azure.git" MIRROR_AZURE_TOKEN=dummy-azure-token
[ "$(bash "$here/run.sh" check)" = "configured=true" ] || fail "check with targets"

# 2. Seeding two empty mirrors, then a run without changes, then new commits, branches and tags.
run sync 0 ok
equal "$TMP/github.git"; equal "$TMP/azure.git"
! git -C "$TMP/github.git" rev-parse --verify --quiet refs/pull/1/head > /dev/null || fail "refs/pull was mirrored"
run weekly 0 ok
commit three
w push --quiet origin HEAD:refs/heads/main HEAD:refs/heads/new/branch
run sync 0 ok
equal "$TMP/github.git"; equal "$TMP/azure.git"
[ -z "$(git -C "$TMP/github.git" for-each-ref refs/backup/)" ] || fail "backup refs without a rewrite"

# 3. Force-push, branch deletion (also one that frees a name for a nested branch) and a moved tag: alert, with backups first.
before_main=$(sha "$TMP/source.git" main)
before_topic=$(sha "$TMP/source.git" topic)
before_tag=$(sha "$TMP/source.git" refs/tags/v1)
w reset --quiet --hard HEAD~2
commit rewritten
w push --quiet --force origin HEAD:refs/heads/main
w push --quiet origin :refs/heads/topic :refs/heads/new/branch
w push --quiet origin HEAD:refs/heads/new
w tag -f -a v1 -m moved > /dev/null
w push --quiet --force origin v1
run sync 3 alert
equal "$TMP/github.git"; equal "$TMP/azure.git"
grep -q "rewritten=2 deleted=2 deleted_with_lost_commits=2" "$TMP/out" || fail "counts of the rewrite"
backup() { git -C "$1" for-each-ref --format='%(refname)' "$2" | grep "/$3\$" | head -1; }
[ "$(sha "$TMP/github.git" "$(backup "$TMP/github.git" refs/backup/ heads/main)")" = "$before_main" ] || fail "backup of main"
[ "$(sha "$TMP/github.git" "$(backup "$TMP/github.git" refs/backup/ heads/topic)")" = "$before_topic" ] || fail "backup of the deleted branch"
[ "$(sha "$TMP/github.git" "$(backup "$TMP/github.git" refs/backup/ tags/v1)")" = "$before_tag" ] || fail "backup of the moved tag"
[ "$(sha "$TMP/azure.git" "$(backup "$TMP/azure.git" refs/tags/backup/ heads/main)")" = "$before_main" ] || fail "fallback backup tag"
# The private record on the mirror names what changed.
record=$(git -C "$TMP/github.git" ls-tree -r --name-only mirror-export | grep '^alerts/.*changes.txt$' | head -1)
git -C "$TMP/github.git" show "mirror-export:$record" | grep -q "rewritten refs/heads/main $before_main" || fail "the alert record"
# The next runs are quiet again and keep the backups.
run sync 0 ok
run weekly 0 ok
[ -n "$(backup "$TMP/azure.git" refs/tags/backup/ heads/main)" ] || fail "backup tags removed by a later run"
# Dependabot rebases and deletes its own branches: applied without backup refs and without an alert.
w push --quiet origin HEAD:refs/heads/dependabot/nuget/one HEAD:refs/heads/dependabot/nuget/two
run sync 0 ok
w push --quiet --force origin HEAD~1:refs/heads/dependabot/nuget/one
w push --quiet origin :refs/heads/dependabot/nuget/two
run sync 0 ok
equal "$TMP/github.git"; equal "$TMP/azure.git"
grep -q "rewritten=0 deleted=0 deleted_with_lost_commits=0 dependabot=2" "$TMP/out" || fail "counts of the Dependabot changes"
! git -C "$TMP/github.git" for-each-ref refs/backup/ | grep -q dependabot || fail "backup refs for Dependabot branches"
# A merged branch (its commits are on main) is deleted with a backup ref and without an alert.
w push --quiet origin HEAD:refs/heads/merged
run sync 0 ok
w push --quiet origin :refs/heads/merged
run sync 0 ok
equal "$TMP/github.git"; equal "$TMP/azure.git"
grep -q "deleted=1 deleted_with_lost_commits=0" "$TMP/out" || fail "counts of the merged branch deletion"
[ -n "$(backup "$TMP/github.git" refs/backup/ heads/merged)" ] || fail "backup of the merged branch"

# 4. A mirror that refuses the backup refs is left unchanged.
cat > "$TMP/github.git/hooks/update" <<'EOF'
#!/bin/sh
case "$1" in refs/backup/*|refs/tags/backup/*) exit 1 ;; esac
EOF
chmod +x "$TMP/github.git/hooks/update"
kept=$(sha "$TMP/github.git" main)
w reset --quiet --hard HEAD~1
commit again
w push --quiet --force origin HEAD:refs/heads/main
run sync 1 error
[ "$(sha "$TMP/github.git" main)" = "$kept" ] || fail "rewritten without a backup"
rm "$TMP/github.git/hooks/update"
run sync 3 alert
equal "$TMP/github.git"

# 5. An empty source, or one without main, changes nothing.
git init --quiet --bare "$TMP/empty.git"
kept=$(refs "$TMP/github.git")
SOURCE_URL="$TMP/empty.git" run sync 1 error
[ "$(refs "$TMP/github.git")" = "$kept" ] || fail "an empty source emptied the mirror"

# 6. Drift: the integrity check finds a mirror that differs from the source.
git -C "$TMP/github.git" update-ref refs/heads/stray main
status=0; bash "$here/mirror.sh" verify "$TMP/source.git" "$TMP/github.git" "$TMP/verify" > "$TMP/out" 2>&1 || status=$?
[ $status -eq 3 ] || fail "drift not found (exit $status)"
grep -q "refs/heads/stray" "$TMP/verify/changes.txt" || fail "drift record"
git -C "$TMP/github.git" update-ref -d refs/heads/stray

# 7. A source that uses a reserved name is refused.
w push --quiet origin HEAD:refs/heads/mirror-export
run sync 1 error
w push --quiet origin :refs/heads/mirror-export

# 8. Restore: all branches and tags into an empty repository, from either mirror; one ref back from a backup.
for name in github azure; do
  git init --quiet --bare "$TMP/restored-$name.git"
  bash "$here/mirror.sh" restore "$TMP/$name.git" "$TMP/restored-$name.git" > "$TMP/out" 2>&1 || fail "restore from $name"
  equal "$TMP/restored-$name.git"
  [ -z "$(git -C "$TMP/restored-$name.git" for-each-ref refs/backup/ refs/tags/backup/ refs/heads/mirror-export)" ] || fail "mirror-only refs restored"
done
! bash "$here/mirror.sh" restore "$TMP/github.git" "$TMP/restored-github.git" > "$TMP/out" 2>&1 || fail "restore into a non-empty repository"
git -C "$TMP/work" fetch --quiet "$TMP/github.git" "$(backup "$TMP/github.git" refs/backup/ heads/topic)"
w push --quiet origin FETCH_HEAD:refs/heads/topic
[ "$(sha "$TMP/source.git" topic)" = "$before_topic" ] || fail "the deleted branch is not back"
run sync 0 ok

# 9. The metadata export, and its publication on the export branch (history kept, alerts kept).
python=
for candidate in python3 python py; do
  if "$candidate" -c "import sys; sys.exit(0 if sys.version_info >= (3, 9) else 1)" > /dev/null 2>&1; then python=$candidate; break; fi
done
[ -n "$python" ] || fail "Python is needed"
"$python" "$here/test-export.py" "$TMP/export" > "$TMP/out" 2>&1 || fail "export test"
for pass in first second; do
  echo "$pass" > "$TMP/export/pass.txt"
  bash "$here/mirror.sh" publish "$TMP/github.git" "$TMP/export" export > "$TMP/out" 2>&1 || fail "publish ($pass)"
done
bash "$here/mirror.sh" publish "$TMP/github.git" "$TMP/export" export > "$TMP/out" 2>&1 || fail "publish unchanged"
grep -q unchanged "$TMP/out" || fail "an unchanged export is committed again"
[ "$(git -C "$TMP/github.git" show mirror-export:export/pass.txt)" = second ] || fail "export content"
git -C "$TMP/github.git" show mirror-export~1:export/pass.txt | grep -qx first || fail "export history"
git -C "$TMP/github.git" ls-tree -r --name-only mirror-export | grep -q '^alerts/' || fail "alerts lost by the export"

# 10. The alert step: a new issue first, then a comment; counts only in its text.
mkdir -p "$TMP/bin"
cat > "$TMP/bin/gh" <<EOF
#!/usr/bin/env bash
echo "gh \$1 \$2" >> "$TMP/gh.log"
case "\$1 \$2" in
  "issue list") cat "$TMP/gh.number" 2>/dev/null || true ;;
  *) while [ \$# -gt 0 ]; do [ "\$1" != --body-file ] || cat "\$2" >> "$TMP/gh.body"; shift; done ;;
esac
EOF
chmod +x "$TMP/bin/gh"
printf 'github: ALERT (rewritten=1 deleted=0)\n' > "$TMP/summary"
PATH="$TMP/bin:$PATH" GITHUB_REPOSITORY=owner/name RUN_URL=https://example.invalid/run bash "$here/alert.sh" alert "$TMP/summary"
echo 7 > "$TMP/gh.number"
PATH="$TMP/bin:$PATH" GITHUB_REPOSITORY=owner/name RUN_URL=https://example.invalid/run bash "$here/alert.sh" alert "$TMP/summary"
[ "$(tr '\n' ';' < "$TMP/gh.log")" = "gh issue list;gh issue create;gh issue list;gh issue comment;" ] || fail "alert calls: $(cat "$TMP/gh.log")"
grep -q "rewritten=1" "$TMP/gh.body" || fail "alert body"

echo "mirror test OK"
