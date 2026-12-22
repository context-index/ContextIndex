#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
# Builds contextindex-<version>-docker.zip: the start files (start-contextindex.ps1 / .sh: ContextIndex with PostgreSQL in Docker), the
# production Compose files (with the NVIDIA GPU overlay), the PostgreSQL init script and VERSION (the image tag the start files use).
# Usage: scripts/release/build-docker-bundle.sh <version> <output-dir>
set -euo pipefail
VERSION=${1:?version}; OUT=${2:?output directory}
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
mkdir -p "$OUT"; OUT=$(cd "$OUT" && pwd)
NAME="contextindex-${VERSION}-docker"
WORK=$(mktemp -d); trap 'rm -rf "$WORK"' EXIT
STAGE=$WORK/$NAME
mkdir -p "$STAGE/docker/postgres"
cp "$ROOT"/start-contextindex.ps1 "$ROOT"/start-contextindex.sh "$ROOT"/compose.release.yaml "$ROOT"/compose.release.postgres.yaml \
   "$ROOT"/compose.release.gpu.yaml "$ROOT"/LICENSE.md "$STAGE/"
cp -r "$ROOT/docker/postgres/initdb" "$STAGE/docker/postgres/"
echo "$VERSION" > "$STAGE/VERSION"
PY=python3; "$PY" -c 'import zipfile' 2>/dev/null || PY=python
"$PY" "$ROOT/scripts/release/pack-archive.py" "$STAGE" "$OUT/$NAME.zip"
echo "archive=$OUT/$NAME.zip"
