#!/usr/bin/env bash
# The media tool (tools/media/README.md): bash tools/media/media.sh status | affected | regenerate … (arguments are passed on).
set -euo pipefail
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
exec dotnet run --project "$repo/tools/media/ContextIndex.Media/ContextIndex.Media.csproj" -c Release -- "$@"
