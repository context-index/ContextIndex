#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Runs one test project; when a few tests fail, runs only those once more (shared CI runners make some timing tests flaky).
# A test that fails twice fails the step. More than MAX failures are not retried: that is a real break, not flakiness.
# Every retried test is named in a warning, so flaky tests stay visible.
# A test process that crashes (a signal, e.g. 139 = SIGSEGV in native code) is never retried: the step fails with the crash named and the
# crashed thread's stack from the .NET crash report (CRASH_DIR, default $RUNNER_TEMP/crash-reports, also kept as an artifact by CI).
#   test-retry-failed.sh <test project folder> [more dotnet test arguments]
set -uo pipefail
project=$1; shift
max=${TEST_RETRY_MAX:-10}
log=$(mktemp)
crashes=${CRASH_DIR:-${RUNNER_TEMP:-${TMPDIR:-/tmp}}/crash-reports}
mkdir -p "$crashes"
# A crashing .NET process writes a mini dump and a crash report (every thread's managed and native frames with their modules).
export DOTNET_DbgEnableMiniDump=1 DOTNET_DbgMiniDumpType=1 DOTNET_EnableCrashReport=1 DOTNET_DbgMiniDumpName="$crashes/$(basename "$project").%p.dmp"
dotnet test --project "$project" -c Release --no-build "$@" 2>&1 | tee "$log"
status=${PIPESTATUS[0]}
[ "$status" -eq 0 ] && exit 0
# A crash: exit codes above 128 are 128 + the signal (Linux, macOS); a crash report may also exist without one.
reports=$(find "$crashes" -name "$(basename "$project").*.crashreport.json" 2>/dev/null)
if { [ "$status" -gt 128 ] && [ "$status" -lt 160 ]; } || [ -n "$reports" ]; then
  signal=""
  if [ "$status" -gt 128 ] && [ "$status" -lt 160 ]; then signal=" (signal $((status - 128)): SIG$(kill -l $((status - 128)) 2>/dev/null))"; fi
  echo "::error title=Test process crashed::The test process of $(basename "$project") crashed with exit code $status$signal; tests are not retried."
  if [ -n "$reports" ] && command -v python3 >/dev/null 2>&1; then
    # shellcheck disable=SC2086
    python3 "$(dirname "$0")/crash-report-summary.py" $reports
  fi
  exit "$status"
fi
# xUnit prints "failed <Namespace.Class.Method>(<arguments>) (<time>)" for each failed test.
# The output is coloured: the escape sequences go first.
esc=$(printf '\033')
# A read loop, not mapfile: macOS ships bash 3.2.
failed=()
while IFS= read -r method; do failed+=("$method"); done < <(sed -E "s/${esc}\[[0-9;]*[A-Za-z]//g" "$log" | grep -oE '^[[:space:]]*failed [A-Za-z0-9_.`]+' | awk '{print $2}' | sort -u)
if [ ${#failed[@]} -eq 0 ] || [ ${#failed[@]} -gt "$max" ]; then
  echo "::error::${#failed[@]} failed tests: not retried (none found or more than $max); exit code $status."
  exit "$status"
fi
args=()
for method in "${failed[@]}"; do
  echo "::warning title=Retried test::$method failed once and runs again"
  args+=(--filter-method "$method")
done
dotnet test --project "$project" -c Release --no-build "$@" "${args[@]}"
