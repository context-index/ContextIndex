#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
# Test of the start files (start-contextindex.sh, and start-contextindex.ps1 with every PowerShell found) against a stand-in for
# docker: no Docker, no network. A real start runs in scripts/ci/release-compose-smoke.sh.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
TMP=$(mktemp -d); trap 'rm -rf "$TMP"' EXIT
fail() { echo "FAIL: $*" >&2; [ -f "$TMP/out" ] && cat "$TMP/out" >&2; exit 1; }

# The stand-in: FAKE_FAIL names the call that fails, FAKE_VOLUMES the existing volumes; every call is recorded.
mkdir "$TMP/bin"
cat > "$TMP/bin/docker" <<'EOF'
#!/bin/sh
echo "$*" >> "$FAKE_LOG"
case "$*" in
  "compose version") [ "${FAKE_FAIL:-}" != compose ] ;;
  info) [ "${FAKE_FAIL:-}" != daemon ] ;;
  "volume ls -q") echo "${FAKE_VOLUMES:-}" ;;
  "image inspect "*) exit 1 ;;
  *" up "*) if [ "${FAKE_FAIL:-}" = port ]; then echo "Bind for 127.0.0.1:1 failed: port is already allocated" >&2; exit 1; fi ;;
esac
EOF
chmod +x "$TMP/bin/docker"
if command -v cygpath >/dev/null 2>&1; then # Windows PowerShell does not run a shell script
  printf '@"%s" "%s" %%*\r\n' "$(cygpath -w "$(command -v sh)")" "$(cygpath -w "$TMP/bin/docker")" > "$TMP/bin/docker.cmd"
fi
export PATH="$TMP/bin:$PATH" FAKE_LOG="$TMP/log" CONTEXTINDEX_NO_BROWSER=1
export CONTEXTINDEX_PORT=1 # nothing listens there, whatever runs on this machine
unset CONTEXTINDEX_VERSION CONTEXTINDEX_IMAGE CONTEXTINDEX_DB_PASSWORD CONTEXTINDEX_DB_SUPERUSER_PASSWORD CONTEXTINDEX_DB_RUNTIME_PASSWORD COMPOSE_PROJECT_NAME FAKE_FAIL FAKE_VOLUMES

new_folder() { # a folder like the extracted docker archive, at $DIR
  DIR="$TMP/$1"; mkdir -p "$DIR"
  cp "$ROOT/start-contextindex.sh" "$ROOT/start-contextindex.ps1" "$DIR/"
  echo "1.2.3-beta.1" > "$DIR/VERSION"
  : > "$FAKE_LOG"
}
value() { sed -n "s/^$1=//p" "$DIR/.env" | tr -d '\r'; }
start() { # <shell>: runs its start file, output in $TMP/out
  if [ "$1" = sh ]; then
    sh "$DIR/start-contextindex.sh" > "$TMP/out" 2>&1
  else
    local file="$DIR/start-contextindex.ps1"
    if command -v cygpath >/dev/null 2>&1; then file=$(cygpath -w "$file"); fi
    "$1" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "$file" > "$TMP/out" 2>&1
  fi
}
says() { grep -qF "$1" "$TMP/out" || fail "$SHELL_NAME: expected '$1'"; }

SHELLS=(sh)
for candidate in pwsh powershell; do command -v "$candidate" >/dev/null 2>&1 && SHELLS+=("$candidate"); done
for SHELL_NAME in "${SHELLS[@]}"; do
  new_folder "$SHELL_NAME-first"
  start "$SHELL_NAME" || fail "$SHELL_NAME: first start"
  [ "$(value CONTEXTINDEX_VERSION)" = "1.2.3-beta.1" ] || fail "$SHELL_NAME: the version of the download"
  [ "$(value CONTEXTINDEX_IMAGE)" = "ghcr.io/context-index/contextindex" ] || fail "$SHELL_NAME: image"
  [ "$(value COMPOSE_PROJECT_NAME)" = "contextindex" ] || fail "$SHELL_NAME: project name"
  APP=$(value CONTEXTINDEX_DB_PASSWORD); SUPER=$(value CONTEXTINDEX_DB_SUPERUSER_PASSWORD)
  RUNTIME=$(value CONTEXTINDEX_DB_RUNTIME_PASSWORD)
  for password in "$APP" "$SUPER" "$RUNTIME"; do [[ "$password" =~ ^[0-9a-f]{48}$ ]] || fail "$SHELL_NAME: a random password"; done
  [[ "$APP" != "$SUPER" && "$APP" != "$RUNTIME" && "$SUPER" != "$RUNTIME" ]] || fail "$SHELL_NAME: three different passwords"
  [ "$(value CONTEXTINDEX_PROJECTS_ON_POSTGRES)" = "true" ] || fail "$SHELL_NAME: new projects on PostgreSQL"
  if grep -qF -e "$APP" -e "$SUPER" -e "$RUNTIME" "$TMP/out" "$FAKE_LOG"; then fail "$SHELL_NAME: a password was printed or passed on a command line"; fi
  case "$(uname -s)" in MINGW*|MSYS*|CYGWIN*) ;; *) [ "$(ls -l "$DIR/.env" | cut -c1-10)" = "-rw-------" ] || fail "$SHELL_NAME: .env is not private" ;; esac
  grep -qF "compose -f compose.release.yaml -f compose.release.postgres.yaml up -d --wait" "$FAKE_LOG" || fail "$SHELL_NAME: the release Compose files"
  says "ContextIndex is running: http://127.0.0.1:1"
  says "setup token"

  cp "$DIR/.env" "$TMP/env.first"
  echo "1.2.4" > "$DIR/VERSION"
  start "$SHELL_NAME" || fail "$SHELL_NAME: second start"
  cmp -s "$DIR/.env" "$TMP/env.first" || fail "$SHELL_NAME: the second start changed .env"
  says "this download is 1.2.4"

  new_folder "$SHELL_NAME-lost-env"
  if FAKE_VOLUMES=contextindex_contextindex-postgres start "$SHELL_NAME"; then fail "$SHELL_NAME: new passwords for existing data"; fi
  says "there is no .env here"
  [ ! -e "$DIR/.env" ] || fail "$SHELL_NAME: .env written although data exists"

  new_folder "$SHELL_NAME-foreign-env"
  printf 'CONTEXTINDEX_VERSION=1.0.0\n' > "$DIR/.env"
  if start "$SHELL_NAME"; then fail "$SHELL_NAME: .env without passwords"; fi
  says "has no database passwords"
  [ "$(cat "$DIR/.env")" = "CONTEXTINDEX_VERSION=1.0.0" ] || fail "$SHELL_NAME: a foreign .env was changed"

  for case in "daemon:Docker is not running" "compose:is missing" "port:Port 1 is already in use"; do
    new_folder "$SHELL_NAME-${case%%:*}"
    if FAKE_FAIL=${case%%:*} start "$SHELL_NAME"; then fail "$SHELL_NAME: started although ${case%%:*} fails"; fi
    says "${case#*:}"
  done
  echo "start-contextindex ($SHELL_NAME) OK"
done
