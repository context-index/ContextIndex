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

# The stand-ins: FAKE_FAIL names the call that fails, FAKE_VOLUMES the existing volumes; every call is recorded. nvidia-smi reports a card.
mkdir "$TMP/bin"
cat > "$TMP/bin/docker" <<'EOF'
#!/bin/sh
echo "$*" >> "$FAKE_LOG"
case "$*" in
  "compose version") [ "${FAKE_FAIL:-}" != compose ] ;;
  info) [ "${FAKE_FAIL:-}" != daemon ] ;;
  "volume ls -q") echo "${FAKE_VOLUMES:-}" ;;
  "image inspect "*) exit 1 ;;
  "run --rm --gpus all "*) [ "${FAKE_FAIL:-}" != gpu ] ;;
  *"compose.release.gpu.yaml"*" up "*) if [ "${FAKE_FAIL:-}" = gpu-up ]; then echo "could not select device driver" >&2; exit 1; fi ;;
  *" up "*) if [ "${FAKE_FAIL:-}" = port ]; then echo "Bind for 127.0.0.1:1 failed: port is already allocated" >&2; exit 1; fi ;;
esac
EOF
printf '#!/bin/sh\necho "GPU 0: NVIDIA Stand-in"\n' > "$TMP/bin/nvidia-smi"
chmod +x "$TMP/bin/docker" "$TMP/bin/nvidia-smi"
if command -v cygpath >/dev/null 2>&1; then # Windows PowerShell does not run a shell script
  for tool in docker nvidia-smi; do
    printf '@"%s" "%s" %%*\r\n' "$(cygpath -w "$(command -v sh)")" "$(cygpath -w "$TMP/bin/$tool")" > "$TMP/bin/$tool.cmd"
  done
fi
export PATH="$TMP/bin:$PATH" FAKE_LOG="$TMP/log" CONTEXTINDEX_NO_BROWSER=1
export CONTEXTINDEX_PORT=1 # nothing listens there, whatever runs on this machine
export CONTEXTINDEX_GPU=off # the GPU cases below switch it on
unset CONTEXTINDEX_VERSION CONTEXTINDEX_IMAGE CONTEXTINDEX_DB_PASSWORD CONTEXTINDEX_DB_SUPERUSER_PASSWORD CONTEXTINDEX_DB_RUNTIME_PASSWORD COMPOSE_PROJECT_NAME FAKE_FAIL FAKE_VOLUMES
unset CONTEXTINDEX_ADD_FOLDER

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
native() { if [ "$SHELL_NAME" != sh ] && command -v cygpath >/dev/null 2>&1; then cygpath -w "$1"; else printf '%s' "$1"; fi; }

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
  # Your folders: mounted read-only through the generated override, kept by later starts; a name with ' and $ is quoted for YAML and Compose.
  new_folder "$SHELL_NAME-folders"
  NAME='It'"'"'s $HOME'
  PROJECTS="$TMP/$SHELL_NAME-projects/$NAME"; mkdir -p "$PROJECTS"
  CONTEXTINDEX_ADD_FOLDER=$(native "$PROJECTS") start "$SHELL_NAME" || fail "$SHELL_NAME: start with a folder"
  says "Added "
  grep -qF "$(native "$PROJECTS")" "$DIR/host-folders.txt" || fail "$SHELL_NAME: host-folders.txt"
  YAML="$DIR/compose.host-folders.yaml"
  grep -qF "target: /sources/it-s-home" "$YAML" || fail "$SHELL_NAME: container path"
  grep -qF "read_only: true" "$YAML" || fail "$SHELL_NAME: read-only mount"
  grep -qF 'It'"''"'s $$HOME'"'" "$YAML" || fail "$SHELL_NAME: quoting of ' and \$ in $(cat "$YAML")"
  grep -qF "ContextIndex__HostFolders__0__ContainerPath: /sources/it-s-home" "$YAML" || fail "$SHELL_NAME: host folder mapping"
  grep -qF "compose -f compose.release.yaml -f compose.release.postgres.yaml -f compose.host-folders.yaml up -d --wait" "$FAKE_LOG" || fail "$SHELL_NAME: the override is used"
  if grep -qE "(^| )(volume rm|down -v|rm -v)" "$FAKE_LOG"; then fail "$SHELL_NAME: data volumes removed"; fi
  cp "$DIR/.env" "$TMP/env.folders"; : > "$FAKE_LOG"
  start "$SHELL_NAME" || fail "$SHELL_NAME: second start with a folder"
  cmp -s "$DIR/.env" "$TMP/env.folders" || fail "$SHELL_NAME: adding a folder changed .env"
  grep -qF -- "-f compose.host-folders.yaml up -d --wait" "$FAKE_LOG" || fail "$SHELL_NAME: the folders are kept"
  # A second folder with the same name gets its own container path.
  mkdir -p "$TMP/$SHELL_NAME-other/$NAME"
  CONTEXTINDEX_ADD_FOLDER=$(native "$TMP/$SHELL_NAME-other/$NAME") start "$SHELL_NAME" || fail "$SHELL_NAME: second folder"
  grep -qF "target: /sources/it-s-home-2" "$YAML" || fail "$SHELL_NAME: unique container paths"
  # Refused: the folder with the passwords (or one above it), a whole drive, a missing folder.
  for refused in "$DIR|holds this folder" "$(dirname "$DIR")|holds this folder" "/|whole drive" "$TMP/missing|is not a folder"; do
    path=${refused%%|*}
    if [ "$path" = / ] && [ "$SHELL_NAME" != sh ] && command -v cygpath >/dev/null 2>&1; then path=$(cygpath -w / | cut -c1-3); fi
    CONTEXTINDEX_ADD_FOLDER=$(native "$path") start "$SHELL_NAME" || fail "$SHELL_NAME: a refused folder stops the start"
    says "Not added"; says "${refused#*|}"
  done
  [ "$(grep -vc '^#' "$DIR/host-folders.txt")" = 2 ] || fail "$SHELL_NAME: a refused folder was added"
  # A listed folder that was deleted is left out instead of stopping Docker.
  rm -rf "$TMP/$SHELL_NAME-other"
  start "$SHELL_NAME" || fail "$SHELL_NAME: a deleted folder stops the start"
  says "does not exist"
  if grep -qF "it-s-home-2" "$YAML"; then fail "$SHELL_NAME: a deleted folder is still mounted"; fi

  # NVIDIA: the GPU overlay when the test container runs, else (or when the start fails) the CPU; never other volumes.
  new_folder "$SHELL_NAME-gpu"
  CONTEXTINDEX_GPU= start "$SHELL_NAME" || fail "$SHELL_NAME: start with the GPU"
  says "Using the NVIDIA GPU"
  grep -qF "run --rm --gpus all --read-only --cap-drop ALL" "$FAKE_LOG" || fail "$SHELL_NAME: the GPU test container"
  grep -qF -- "-f compose.release.gpu.yaml up -d --wait" "$FAKE_LOG" || fail "$SHELL_NAME: the GPU overlay"
  new_folder "$SHELL_NAME-gpu-off"
  CONTEXTINDEX_GPU= FAKE_FAIL=gpu start "$SHELL_NAME" || fail "$SHELL_NAME: start without working GPU"
  says "using the CPU"
  if grep -qF "compose.release.gpu.yaml" "$FAKE_LOG"; then fail "$SHELL_NAME: GPU overlay without a working GPU"; fi
  new_folder "$SHELL_NAME-gpu-fails"
  CONTEXTINDEX_GPU= FAKE_FAIL=gpu-up start "$SHELL_NAME" || fail "$SHELL_NAME: the CPU after a failed GPU start"
  says "starting on the CPU"
  tail -n 1 "$FAKE_LOG" | grep -qF "compose -f compose.release.yaml -f compose.release.postgres.yaml up -d --wait" || fail "$SHELL_NAME: CPU retry"
  echo "start-contextindex ($SHELL_NAME) OK"
done
