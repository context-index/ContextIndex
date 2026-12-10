#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Builds one self-contained release archive: contextindex-<version>-<rid>.(zip|tar.gz) with
#   web/   the web host (UI, API, remote MCP)      - run: web/ContextIndex.Web(.exe)
#   cli/   the command-line tool and stdio MCP      - run: cli/contextindex(.exe)
#   contrib/    service manager samples: systemd/contextindex.service (linux-*), launchd/local.contextindex.plist (osx-*);
#               Windows uses "cli/contextindex service install" (docs/DEPLOYMENT.md, "Running as a service")
#   LICENSE.md, THIRD-PARTY-NOTICES.md, README.md, CHANGELOG.md, VERSION
# Self-contained: no .NET installation needed on the target. Not single-file (plugins and the ONNX native libraries load from disk).
# Usage: scripts/release/build-artifact.sh <version> <rid> <output-dir> [commit] [build-timestamp] [repository]
#   version: X.Y.Z[-pre] for releases, "dev" for a development build (dry runs)
# ONNX Runtime (scripts/release/onnx-flavor.sh): the win-* archives use the DirectML build (GPU embeddings, -p:ContextIndexDirectML=true;
#   DirectML.dll is never shipped), linux-x64 the core and provider-bridge library of the CUDA-capable build (-p:ContextIndexOnnxGpuCore=true; no
#   CUDA provider or CUDA library is shipped, the NVIDIA acceleration pack downloads its provider), every other archive the CPU build. Both
#   values are always passed: the build's own defaults follow the build machine (DirectML on Windows), not the archive's runtime identifier.
#   CONTEXTINDEX_DIRECTML=false (environment) builds win-* with the CPU build too, CONTEXTINDEX_ONNX_GPU_CORE=false linux-x64 with the CPU
#   package's core; docs/RELEASING.md, "GPU embeddings in the release archives", explains the trade-offs.
set -euo pipefail
# Keep the key out of publish, smoke checks, archive tools and their child processes.
build_attestation_pem=${CONTEXTINDEX_BUILD_ATTESTATION_KEY:-}
unset CONTEXTINDEX_BUILD_ATTESTATION_KEY
VERSION=${1:?version}; RID=${2:?rid}; OUT=${3:?output directory}
COMMIT=${4:-$(git rev-parse HEAD 2>/dev/null || true)}
TIMESTAMP=${5:-}
REPOSITORY=${6:-}
# The server's platforms (Directory.Build.props, ContextIndexToolRuntimeIdentifiers). Not osx-x64: ONNX Runtime has no Intel Mac build after
# 1.23.2, so Intel Macs get only the client agent (build-agent-artifact.sh).
case "$RID" in
  win-x64|win-arm64|linux-x64|linux-arm64|osx-arm64) ;;
  osx-x64) echo "error: the server is not built for osx-x64 (ONNX Runtime has no Intel Mac build after 1.23.2); Intel Macs get only the client agent (build-agent-artifact.sh)" >&2; exit 1 ;;
  *) echo "error: unsupported RID $RID" >&2; exit 1 ;;
esac
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
mkdir -p "$OUT"; OUT=$(cd "$OUT" && pwd)
RELEASE_VERSION=$VERSION; [ "$VERSION" = "dev" ] && RELEASE_VERSION=""
NAME="contextindex-${VERSION}-${RID}"
STAGE=$(mktemp -d)/$NAME
mkdir -p "$STAGE"
PROPS=(-m:2 -c Release -r "$RID" --self-contained true -p:ContextIndexReleaseVersion="$RELEASE_VERSION" -p:SourceRevisionId="$COMMIT"
       -p:ContextIndexBuildTimestamp="$TIMESTAMP" -p:ContextIndexRepository="$REPOSITORY" -p:ContinuousIntegrationBuild=true)
FLAVOR=$("$ROOT/scripts/release/onnx-flavor.sh" "$RID")
if [ "$FLAVOR" = directml ]; then PROPS+=(-p:ContextIndexDirectML=true); else PROPS+=(-p:ContextIndexDirectML=false); fi
if [ "$FLAVOR" = gpu-core ]; then PROPS+=(-p:ContextIndexOnnxGpuCore=true); else PROPS+=(-p:ContextIndexOnnxGpuCore=false); fi
echo "building $RID with the $FLAVOR build of ONNX Runtime"
dotnet publish "$ROOT/src/ContextIndex.Web/ContextIndex.Web.csproj" "${PROPS[@]}" -o "$STAGE/web"
dotnet publish "$ROOT/src/ContextIndex.Cli/ContextIndex.Cli.csproj" "${PROPS[@]}" -o "$STAGE/cli"
mkdir -p "$STAGE/benchmark"
# Every module of the tool (benchmark.py imports client, corpus, hardware, host, storage; the matrix modules load lazily), but no tests.
for module in "$ROOT"/tools/benchmarks/realhw/*.py; do
  case "$(basename "$module")" in test_*) ;; *) cp "$module" "$STAGE/benchmark/" ;; esac
done
cp "$ROOT"/tools/benchmarks/realhw/{README.md,kaggle.ipynb} "$ROOT/compose.release.yaml" "$STAGE/benchmark/"
if [[ -n "$build_attestation_pem" ]]; then
  dotnet build "$ROOT/tools/release/ContextIndex.ReleaseTool" -m:2 -c Release -f net11.0
  for folder in "$STAGE/web" "$STAGE/cli"; do
    CONTEXTINDEX_BUILD_ATTESTATION_KEY="$build_attestation_pem" dotnet "$ROOT/tools/release/ContextIndex.ReleaseTool/bin/Release/net11.0/ContextIndex.ReleaseTool.dll" attest "$folder" \
      --key-env CONTEXTINDEX_BUILD_ATTESTATION_KEY --version "$VERSION" --commit "$COMMIT" --built-at "$TIMESTAMP"
  done
fi
cp "$ROOT/LICENSE.md" "$ROOT/THIRD-PARTY-NOTICES.md" "$ROOT/README.md" "$ROOT/CHANGELOG.md" "$STAGE/"
case "$RID" in
  linux-*) mkdir -p "$STAGE/contrib/systemd" && cp "$ROOT/contrib/systemd/contextindex.service" "$STAGE/contrib/systemd/" ;;
  osx-*) mkdir -p "$STAGE/contrib/launchd" && cp "$ROOT/contrib/launchd/local.contextindex.plist" "$STAGE/contrib/launchd/" ;;
esac
# The version the binaries report, when they can run here (same RID as the build machine).
HOST_RID=$(dotnet --info | awk '/^ *RID:/ { print $2; exit }')
if [ "$HOST_RID" = "$RID" ]; then
  CLI="$STAGE/cli/contextindex"; [ -f "$CLI.exe" ] && CLI="$CLI.exe"
  REPORTED=$("$CLI" --version)
  echo "binaries report version $REPORTED"
  if [ -n "$RELEASE_VERSION" ] && [ "$REPORTED" != "$RELEASE_VERSION" ]; then echo "error: built version $REPORTED != $RELEASE_VERSION" >&2; exit 1; fi
  echo "$REPORTED" > "$STAGE/VERSION"
else
  echo "${RELEASE_VERSION:-dev}" > "$STAGE/VERSION"
fi
# Layout check: the programs, the documents and this platform's service sample are part of every archive.
EXE=""; [ "${RID%%-*}" = "win" ] && EXE=".exe"
REQUIRED=("web/ContextIndex.Web$EXE" "web/appsettings.json" "cli/contextindex$EXE" LICENSE.md THIRD-PARTY-NOTICES.md README.md CHANGELOG.md VERSION)
case "$RID" in linux-*) REQUIRED+=(contrib/systemd/contextindex.service) ;; osx-*) REQUIRED+=(contrib/launchd/local.contextindex.plist) ;; esac
for file in "${REQUIRED[@]}"; do
  [ -f "$STAGE/$file" ] || { echo "error: the archive misses $file" >&2; exit 1; }
done
"$ROOT/scripts/release/check-onnx-runtime.sh" "$STAGE" "$RID" "$FLAVOR"
ARCHIVE="$OUT/$NAME.tar.gz"
if [[ "$RID" == win-* ]]; then ARCHIVE="$OUT/$NAME.zip"; fi
PY=python3; "$PY" -c 'import tarfile, zipfile' 2>/dev/null || PY=python
"$PY" "$ROOT/scripts/release/pack-archive.py" "$STAGE" "$ARCHIVE"
rm -rf "$(dirname "$STAGE")"
echo "archive=$ARCHIVE"
