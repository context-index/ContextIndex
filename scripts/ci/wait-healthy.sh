#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Waits until a Compose service's container reports a healthy Docker health check (max ~3 minutes).
# Usage: scripts/ci/wait-healthy.sh <service> [compose args are taken from the current directory's default files]
set -euo pipefail
SERVICE=${1:?service}
for _ in $(seq 1 90); do
  ID=$(docker ps -q --filter "label=com.docker.compose.service=$SERVICE" | head -1)
  if [ -n "$ID" ]; then
    STATE=$(docker inspect -f '{{.State.Health.Status}}' "$ID" 2>/dev/null || echo unknown)
    [ "$STATE" = "healthy" ] && { echo "$SERVICE is healthy"; exit 0; }
  fi
  sleep 2
done
echo "$SERVICE did not become healthy" >&2
docker ps -a >&2
exit 1
