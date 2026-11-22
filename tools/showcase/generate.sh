#!/usr/bin/env bash
# Regenerates docs/images/showcase from the running product (tools/showcase/README.md). Arguments are passed on, e.g. --only hero
set -euo pipefail
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
exec dotnet run --project "$repo/tools/showcase/ContextIndex.Showcase.csproj" -c Release -- "$@"
