#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Smoke test of the production Compose files (compose.release*.yaml) with a locally built image instead of a published one:
# non-root, read-only root file system, health check, data and model volumes surviving container recreation, CLI backup inside
# the container, and the PostgreSQL overlay. Leaves nothing behind (down -v).
# Usage: scripts/ci/release-compose-smoke.sh <image:tag> <admin-password>
set -euo pipefail
IMAGE=${1:?image:tag}; PASSWORD=${2:?admin password}
export CONTEXTINDEX_IMAGE=${IMAGE%:*} CONTEXTINDEX_VERSION=${IMAGE##*:}
export CONTEXTINDEX_DB_PASSWORD=${CONTEXTINDEX_DB_PASSWORD:-$(openssl rand -hex 16)}
export CONTEXTINDEX_DB_SUPERUSER_PASSWORD=${CONTEXTINDEX_DB_SUPERUSER_PASSWORD:-$(openssl rand -hex 16)}
P=(-p cirelease)
SQLITE=(-f compose.release.yaml)
PG=(-f compose.release.yaml -f compose.release.postgres.yaml)
fail() { echo "FAIL: $*" >&2; exit 1; }

echo "== SQLite: start"
docker compose "${P[@]}" "${SQLITE[@]}" up -d --no-build
scripts/ci/wait-healthy.sh contextindex
docker compose "${P[@]}" "${SQLITE[@]}" exec -T contextindex sh -c '
  test "$(id -u)" != 0 || { echo "runs as root"; exit 1; }
  if touch /app/write-probe 2>/dev/null; then echo "root file system is writable"; exit 1; fi
  touch /data/write-probe /data/models/write-probe /tmp/write-probe && rm /data/write-probe /data/models/write-probe /tmp/write-probe
' || fail "container hardening"
docker compose "${P[@]}" "${SQLITE[@]}" exec -T -e CONTEXTINDEX_ADMIN_PASSWORD="$PASSWORD" contextindex contextindex setup-admin admin
[ "$(curl -fsS http://127.0.0.1:5184/health)" = "Healthy" ] || fail "health endpoint"

echo "== SQLite: backup inside the container (read-only root file system)"
docker compose "${P[@]}" "${SQLITE[@]}" exec -T contextindex contextindex backup | tee backup.txt
grep -q "Backup created and verified" backup.txt || fail "backup"
BACKUP_DIR=$(sed -n 's/^Backup created and verified: //p' backup.txt)
docker compose "${P[@]}" "${SQLITE[@]}" exec -T contextindex contextindex backup verify "$BACKUP_DIR" || fail "backup verify"

echo "== SQLite: recreate the container, data must survive"
docker compose "${P[@]}" "${SQLITE[@]}" up -d --no-build --force-recreate
scripts/ci/wait-healthy.sh contextindex
if docker compose "${P[@]}" "${SQLITE[@]}" exec -T -e CONTEXTINDEX_ADMIN_PASSWORD="$PASSWORD" contextindex contextindex setup-admin admin2; then
  fail "the administrator was lost when the container was recreated"
fi
docker compose "${P[@]}" "${SQLITE[@]}" exec -T contextindex contextindex migrate status | tee status.txt
grep -q "up to date" status.txt || fail "schema status"
docker compose "${P[@]}" "${SQLITE[@]}" down -v

echo "== PostgreSQL overlay"
docker compose "${P[@]}" "${PG[@]}" up -d --no-build
scripts/ci/wait-healthy.sh contextindex
docker compose "${P[@]}" "${PG[@]}" exec -T -e CONTEXTINDEX_ADMIN_PASSWORD="$PASSWORD" contextindex contextindex setup-admin admin
docker compose "${P[@]}" "${PG[@]}" exec -T contextindex contextindex info | tee info.txt
grep -qi postgres info.txt || fail "not on PostgreSQL"
# The app's role was created by docker/postgres/initdb: CREATEDB, no superuser, owner of the management database.
docker compose "${P[@]}" "${PG[@]}" exec -T postgres psql -U postgres -d contextindex -tAc "select rolsuper, rolcreatedb, pg_get_userbyid(datdba) from pg_roles, pg_database where rolname = 'contextindex' and datname = 'contextindex'" > role.txt
grep -qx 'f|t|contextindex' role.txt || fail "the application role is a superuser, lacks CREATEDB or does not own the management database: $(cat role.txt)"
docker compose "${P[@]}" "${PG[@]}" up -d --no-build --force-recreate contextindex
scripts/ci/wait-healthy.sh contextindex
# Write to a file first: with pipefail, "| grep -q" can fail on SIGPIPE when grep exits before the command finishes writing.
docker compose "${P[@]}" "${PG[@]}" exec -T contextindex contextindex migrate status | tee status.txt
grep -q "up to date" status.txt || fail "PostgreSQL schema status"
docker compose "${P[@]}" "${PG[@]}" down -v
rm -f backup.txt status.txt info.txt role.txt
echo "production Compose files OK"
