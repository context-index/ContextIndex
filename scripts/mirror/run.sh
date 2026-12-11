#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# One mirror run for all configured targets (the step of .github/workflows/mirror.yml; scripts/mirror/README.md).
#
#   run.sh check   prints and outputs configured=true|false
#   run.sh sync    sync every target
#   run.sh nightly sync, then export the issues, pull requests, discussions, releases and settings into every target
#   run.sh weekly  sync, then verify every target against fresh clones
#
# Targets: MIRROR_GITHUB_URL + MIRROR_GITHUB_TOKEN, MIRROR_AZURE_URL + MIRROR_AZURE_TOKEN. No target set: nothing to do (exit 0).
# Source: SOURCE_URL, SOURCE_TOKEN. Export: GITHUB_REPOSITORY, EXPORT_TOKEN, SETTINGS_TOKEN (export-metadata.py).
# Exit 0 ok, 3 alert (rewrite, deletion or drift), 1 failure. Output (GITHUB_OUTPUT): state=skipped|ok|alert|error.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
mode=${1:-sync}

fail() { echo "::error::$*"; output state error; exit 1; }
output() { [ -z "${GITHUB_OUTPUT:-}" ] || echo "$1=$2" >> "$GITHUB_OUTPUT"; }

targets=()
for name in github azure; do
  upper=$(echo "$name" | tr '[:lower:]' '[:upper:]')
  url_var="MIRROR_${upper}_URL"; token_var="MIRROR_${upper}_TOKEN"
  if [ -n "${!url_var:-}" ] && [ -n "${!token_var:-}" ]; then
    targets+=("$name")
  elif [ -n "${!url_var:-}${!token_var:-}" ]; then
    fail "only one of $url_var and $token_var is set"
  fi
done

case "$mode" in
  check)
    if [ ${#targets[@]} -gt 0 ]; then output configured true; echo "configured=true"; else output configured false; echo "configured=false"; fi
    exit 0 ;;
  sync | nightly | weekly) ;;
  *) fail "unknown mode '$mode'" ;;
esac

if [ ${#targets[@]} -eq 0 ]; then
  echo "::notice::No mirror target is configured (secrets not set): nothing to do."
  output state skipped
  exit 0
fi
[ -n "${SOURCE_URL:-}" ] || fail "SOURCE_URL is not set"

work=${MIRROR_WORK:-$(mktemp -d)}
mkdir -p "$work"
export MIRROR_WORK="$work"
summary="$work/summary.txt"
: > "$summary"
state=ok
note() { echo "$1" >> "$summary"; echo "$1"; }
worse() { if [ "$1" = error ] || [ "$state" = ok ]; then state=$1; fi; }

url_of() { local v="MIRROR_$(echo "$1" | tr '[:lower:]' '[:upper:]')_URL"; echo "${!v}"; }
mirror_sh() { # target command args...
  local v="MIRROR_$(echo "$1" | tr '[:lower:]' '[:upper:]')_TOKEN"; shift
  MIRROR_TOKEN="${!v}" bash "$here/mirror.sh" "$@"
}

# The private record of an alert: ref names and commit ids go to the mirror, never into the (public) log.
record() { # target kind report-dir
  local folder="$work/alert-$1-$2"
  rm -rf "$folder"; mkdir -p "$folder"
  cp "$3/changes.txt" "$folder/changes.txt"
  mirror_sh "$1" publish "$(url_of "$1")" "$folder" "alerts/$(date -u +%Y-%m-%dT%H%M%SZ)-${GITHUB_RUN_ID:-$$}-$2" \
    || { note "$1: the alert details could not be saved on the mirror"; worse error; }
}

for target in "${targets[@]}"; do
  report="$work/report-$target"
  status=0
  mirror_sh "$target" sync "$SOURCE_URL" "$(url_of "$target")" "$report" || status=$?
  case $status in
    0) note "$target: in sync ($(cat "$report/counts.txt"))" ;;
    3) note "$target: ALERT rewrite or deletion, backup refs saved ($(cat "$report/counts.txt"))"; worse alert; record "$target" sync "$report" ;;
    *) note "$target: sync FAILED"; worse error ;;
  esac
done

if [ "$mode" = weekly ]; then
  for target in "${targets[@]}"; do
    report="$work/verify-$target"
    status=0
    mirror_sh "$target" verify "$SOURCE_URL" "$(url_of "$target")" "$report" || status=$?
    case $status in
      0) note "$target: integrity check passed" ;;
      3) note "$target: ALERT drift ($(head -1 "$report/changes.txt"))"; worse alert; record "$target" verify "$report" ;;
      *) note "$target: integrity check FAILED"; worse error ;;
    esac
  done
fi

if [ "$mode" = nightly ]; then
  python=
  for candidate in python3 python py; do
    if "$candidate" -c "import sys" > /dev/null 2>&1; then python=$candidate; break; fi
  done
  [ -n "$python" ] || fail "Python is needed for the export"
  rm -rf "$work/export"
  if "$python" "$here/export-metadata.py" "$work/export"; then
    for target in "${targets[@]}"; do
      if mirror_sh "$target" publish "$(url_of "$target")" "$work/export" export; then note "$target: metadata export published"
      else note "$target: metadata export could not be published"; worse error; fi
    done
  else
    note "metadata export FAILED"; worse error
  fi
fi

output state "$state"
output summary "$summary"
case $state in ok) exit 0 ;; alert) exit 3 ;; *) exit 1 ;; esac
