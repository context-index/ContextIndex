#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
command -v dotnet >/dev/null || { echo 'Install .NET SDK 9 or newer' >&2; exit 2; }
dotnet restore ContextIndex.sln
dotnet build ContextIndex.sln -c Debug --no-restore
dotnet run --project src/ContextIndex.Tests -c Debug --no-build
echo 'Build and integration tests passed. Browser, MCP, OIDC and Docker E2E remain separate checks.'
