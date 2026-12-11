#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Restores, builds and runs the automated test suites (Linux/macOS).
# Optional: export CONTEXTINDEX_TEST_POSTGRES="Host=...;Database=...;Username=...;Password=..." to include PostgreSQL tests.
# Optional: export CONTEXTINDEX_TEST_MODEL_DIR=/path/with/model.onnx+tokenizer.json (offline model download test).
# Optional: export CONTEXTINDEX_SKIP_E2E=1 to skip the Playwright browser tests.
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet tool restore
dotnet restore ContextIndex.sln
dotnet build ContextIndex.sln -c Release --no-restore
for project in tests/ContextIndex.UnitTests tests/ContextIndex.IntegrationTests tests/ContextIndex.Web.Tests; do
  if [ -d "$project" ]; then dotnet test --project "$project" -c Release --no-build; fi
done

# End-to-end browser tests (Playwright, headless Chromium).
e2e=tests/ContextIndex.E2ETests
if [ "${CONTEXTINDEX_SKIP_E2E:-}" = "1" ]; then
  echo "Skipping end-to-end browser tests (CONTEXTINDEX_SKIP_E2E=1)."
elif [ -d "$e2e" ]; then
  if [ -n "${PLAYWRIGHT_BROWSERS_PATH:-}" ]; then browsers="$PLAYWRIGHT_BROWSERS_PATH"
  elif [ "$(uname)" = "Darwin" ]; then browsers="$HOME/Library/Caches/ms-playwright"
  else browsers="$HOME/.cache/ms-playwright"; fi
  if ! ls -d "$browsers"/chromium* >/dev/null 2>&1; then
    echo "Playwright browsers are not installed ($browsers). Install them once with:" >&2
    echo "  pwsh $e2e/bin/Release/net11.0/playwright.ps1 install --with-deps chromium" >&2
    echo "or set CONTEXTINDEX_SKIP_E2E=1 to skip the browser tests." >&2
    exit 1
  fi
  dotnet test --project "$e2e" -c Release --no-build \
    || { echo "E2E tests failed: screenshots and traces in $e2e/bin/Release/net11.0/playwright-artifacts" >&2; exit 1; }
fi
echo "All automated checks passed."
