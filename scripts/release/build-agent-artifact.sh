#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Builds the release archive of the client agent: contextindex-agent-<version>-<rid>.(zip|tar.gz) with
#   contextindex-agent(.exe)   one self-contained, trimmed, single-file executable (no .NET installation needed on the employee's computer)
#   README.md                  how to install, enroll and add folders (docs: installation/client-agent)
#   LICENSE.md, THIRD-PARTY-NOTICES.md, VERSION
# The names are the ones the dashboard links to (/account/agent, ClientAgentDownloads) and that scripts/release/check-checksums.py expects.
# Usage: scripts/release/build-agent-artifact.sh <version> <rid> <output-dir> [commit] [build-timestamp] [repository]
#   version: X.Y.Z[-pre] for releases, "dev" for a development build (dry runs)
set -euo pipefail
VERSION=${1:?version}; RID=${2:?rid}; OUT=${3:?output directory}
COMMIT=${4:-$(git rev-parse HEAD 2>/dev/null || true)}
TIMESTAMP=${5:-}
REPOSITORY=${6:-}
case "$RID" in win-x64|win-arm64|linux-x64|linux-arm64|osx-x64|osx-arm64) ;; *) echo "error: unsupported RID $RID (the agent is released for win-x64, win-arm64, linux-x64, linux-arm64, osx-x64 and osx-arm64: the server's platforms plus Intel Macs)" >&2; exit 1 ;; esac
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
mkdir -p "$OUT"; OUT=$(cd "$OUT" && pwd)
RELEASE_VERSION=$VERSION; [ "$VERSION" = "dev" ] && RELEASE_VERSION=""
NAME="contextindex-agent-${VERSION}-${RID}"
WORK=$(mktemp -d)
trap 'rm -rf "$WORK"' EXIT
STAGE=$WORK/$NAME
mkdir -p "$STAGE"
EXE=""; [ "${RID%%-*}" = "win" ] && EXE=".exe"
# The project publishes a trimmed single file for any runtime identifier (src/ContextIndex.Agent/ContextIndex.Agent.csproj).
dotnet publish "$ROOT/src/ContextIndex.Agent/ContextIndex.Agent.csproj" -m:2 -c Release -r "$RID" -p:ContextIndexReleaseVersion="$RELEASE_VERSION" \
  -p:SourceRevisionId="$COMMIT" -p:ContextIndexBuildTimestamp="$TIMESTAMP" -p:ContextIndexRepository="$REPOSITORY" -p:ContinuousIntegrationBuild=true \
  -o "$WORK/publish"
# Only the executable: the publish folder may also hold XML documentation files of referenced libraries.
cp "$WORK/publish/contextindex-agent$EXE" "$STAGE/"
chmod +x "$STAGE/contextindex-agent$EXE"
cp "$ROOT/LICENSE.md" "$ROOT/THIRD-PARTY-NOTICES.md" "$STAGE/"
cp "$ROOT/src/ContextIndex.Agent/README.md" "$STAGE/README.md"
# The version the executable reports, when it can run here (same RID as the build machine): "contextindex-agent <version> (<rid>)".
HOST_RID=$(dotnet --info | awk '/^ *RID:/ { print $2; exit }')
if [ "$HOST_RID" = "$RID" ]; then
  REPORTED=$("$STAGE/contextindex-agent$EXE" --version)
  echo "the agent reports: $REPORTED"
  case "$REPORTED" in "contextindex-agent "*" ($RID)") ;; *) echo "error: unexpected version line '$REPORTED'" >&2; exit 1 ;; esac
  REPORTED_VERSION=$(echo "$REPORTED" | awk '{ print $2 }')
  if [ -n "$RELEASE_VERSION" ] && [ "$REPORTED_VERSION" != "$RELEASE_VERSION" ]; then
    echo "error: built version $REPORTED_VERSION != $RELEASE_VERSION" >&2; exit 1
  fi
  # A command that needs no server: the trimmed executable starts and lists its commands.
  HELP=$("$STAGE/contextindex-agent$EXE" --help)
  grep -q "enroll" <<<"$HELP" || { echo "error: the agent's help lists no enroll command" >&2; exit 1; }
  echo "$REPORTED_VERSION" > "$STAGE/VERSION"
else
  echo "${RELEASE_VERSION:-dev}" > "$STAGE/VERSION"
fi
for file in "contextindex-agent$EXE" README.md LICENSE.md THIRD-PARTY-NOTICES.md VERSION; do
  [ -f "$STAGE/$file" ] || { echo "error: the archive misses $file" >&2; exit 1; }
done
# One self-contained file: no runtime folder, no native libraries next to it.
extra=$(cd "$STAGE" && ls -A | grep -vxE "contextindex-agent$EXE|README.md|LICENSE.md|THIRD-PARTY-NOTICES.md|VERSION" || true)
[ -z "$extra" ] || { echo "error: unexpected files in the agent archive: $extra" >&2; exit 1; }
ARCHIVE="$OUT/$NAME.tar.gz"
if [[ "$RID" == win-* ]]; then ARCHIVE="$OUT/$NAME.zip"; fi
PY=python3; "$PY" -c 'import tarfile, zipfile' 2>/dev/null || PY=python
"$PY" "$ROOT/scripts/release/pack-archive.py" "$STAGE" "$ARCHIVE"
echo "archive=$ARCHIVE"
