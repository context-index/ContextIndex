#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Runs one test project; when a few tests fail, runs only those once more (shared CI runners make some timing tests flaky).
# A test that fails twice fails the step. More than MAX failures are not retried: that is a real break, not flakiness.
# Every retried test is named in a warning, so flaky tests stay visible.
#   test-retry-failed.sh <test project folder> [more dotnet test arguments]
set -uo pipefail
project=$1; shift
max=${TEST_RETRY_MAX:-10}
log=$(mktemp)
dotnet test --project "$project" -c Release --no-build "$@" 2>&1 | tee "$log"
status=${PIPESTATUS[0]}
[ "$status" -eq 0 ] && exit 0
# xUnit prints "failed <Namespace.Class.Method>(<arguments>) (<time>)" for each failed test.
# The output is coloured: the escape sequences go first.
esc=$(printf '\033')
# A read loop, not mapfile: macOS ships bash 3.2.
failed=()
while IFS= read -r method; do failed+=("$method"); done < <(sed -E "s/${esc}\[[0-9;]*[A-Za-z]//g" "$log" | grep -oE '^[[:space:]]*failed [A-Za-z0-9_.`]+' | awk '{print $2}' | sort -u)
if [ ${#failed[@]} -eq 0 ] || [ ${#failed[@]} -gt "$max" ]; then
  echo "::error::${#failed[@]} failed tests: not retried (none found or more than $max)."
  exit "$status"
fi
args=()
for method in "${failed[@]}"; do
  echo "::warning title=Retried test::$method failed once and runs again"
  args+=(--filter-method "$method")
done
dotnet test --project "$project" -c Release --no-build "$@" "${args[@]}"
