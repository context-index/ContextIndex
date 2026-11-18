#!/usr/bin/env bash
# Restores, builds and runs the automated test suites (Linux/macOS).
# Optional: export CONTEXTINDEX_TEST_POSTGRES="Host=...;Database=...;Username=...;Password=..." to include PostgreSQL tests.
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet tool restore
dotnet restore ContextIndex.sln
dotnet build ContextIndex.sln -c Release --no-restore
for project in tests/ContextIndex.UnitTests tests/ContextIndex.IntegrationTests tests/ContextIndex.Web.Tests; do
  if [ -d "$project" ]; then dotnet test "$project" -c Release --no-build; fi
done
echo "All automated checks passed."
