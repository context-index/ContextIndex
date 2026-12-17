#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
# Smoke test of the production Compose files (compose.release*.yaml) with a locally built image instead of a published one:
# non-root, read-only root file system, health check, data and model volumes surviving container recreation, CLI backup inside
# the container, the PostgreSQL overlay and the start file start-contextindex.sh with a folder of the host. Leaves nothing behind (down -v).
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
# Without the start file nothing changes: new projects stay on SQLite and no connection is saved.
docker compose "${P[@]}" "${PG[@]}" exec -T contextindex contextindex storage defaults --json | tee defaults.txt
grep -q '"sqlite"' defaults.txt || fail "the default database of new projects changed without the start file"
docker compose "${P[@]}" "${PG[@]}" up -d --no-build --force-recreate contextindex
scripts/ci/wait-healthy.sh contextindex
# Write to a file first: with pipefail, "| grep -q" can fail on SIGPIPE when grep exits before the command finishes writing.
docker compose "${P[@]}" "${PG[@]}" exec -T contextindex contextindex migrate status | tee status.txt
grep -q "up to date" status.txt || fail "PostgreSQL schema status"
docker compose "${P[@]}" "${PG[@]}" down -v
rm -f backup.txt status.txt info.txt role.txt defaults.txt

echo "== start-contextindex.sh: a new folder generates the passwords; a second run keeps them and the data"
START=$(mktemp -d)
# A folder of the host for the start file to mount (readable by the container's user, UID 1654).
HOST_SOURCES=$(mktemp -d)/handbook
mkdir -p "$HOST_SOURCES"; echo "# Handbook" > "$HOST_SOURCES/README.md"; chmod -R a+rX "$(dirname "$HOST_SOURCES")"
cp -r start-contextindex.sh compose.release.yaml compose.release.postgres.yaml compose.release.gpu.yaml docker "$START/"
(
  unset CONTEXTINDEX_DB_PASSWORD CONTEXTINDEX_DB_SUPERUSER_PASSWORD CONTEXTINDEX_DB_RUNTIME_PASSWORD
  export COMPOSE_PROJECT_NAME=cistart CONTEXTINDEX_NO_BROWSER=1
  CONTEXTINDEX_ADD_FOLDER="$HOST_SOURCES" sh "$START/start-contextindex.sh"
  cp "$START/.env" "$START/.env.first"
  cd "$START"
  PG=("${PG[@]}" -f compose.host-folders.yaml)
  docker compose "${PG[@]}" exec -T -e CONTEXTINDEX_ADMIN_PASSWORD="$PASSWORD" contextindex contextindex setup-admin admin
  # The folder is mounted read-only; a project given its HOST path stores the container path.
  docker compose "${PG[@]}" exec -T contextindex sh -c 'test -r /sources/handbook/README.md && ! touch /sources/handbook/probe 2>/dev/null' \
    || fail "the host folder is not mounted read-only at /sources/handbook"
  docker compose "${PG[@]}" exec -T contextindex contextindex projects add cihost --folder "docs=$HOST_SOURCES;kind=documentation"
  docker compose "${PG[@]}" exec -T contextindex contextindex projects show cihost --json > host.txt
  grep -q '"/sources/handbook"' host.txt || fail "the host path was not translated: $(cat host.txt)"
  # A new project lands in PostgreSQL with no step under Administration; the runtime role may connect, it owns nothing.
  docker compose "${PG[@]}" exec -T contextindex contextindex projects add cipg
  docker compose "${PG[@]}" exec -T postgres psql -U postgres -tAc "select pg_get_userbyid(datdba), has_database_privilege('contextindex_runtime', datname, 'CONNECT') from pg_database where datname like 'ci\_%'" > database.txt
  grep -qx 'contextindex|t' database.txt || fail "the new project is not in its own PostgreSQL database: $(cat database.txt)"
  # A later start keeps what an administrator changed.
  docker compose "${PG[@]}" exec -T contextindex contextindex storage set-default sqlite
  docker compose "${PG[@]}" down
  sh start-contextindex.sh
  cmp .env .env.first || fail "the second start changed .env"
  docker compose "${PG[@]}" exec -T contextindex test -r /sources/handbook/README.md || fail "the second start lost the host folder"
  [ "$(curl -fsS http://127.0.0.1:5184/health)" = "Healthy" ] || fail "health endpoint after the start file"
  docker compose "${PG[@]}" exec -T contextindex contextindex storage defaults --json | tee defaults.txt
  grep -q '"sqlite"' defaults.txt || fail "the second start changed the default database of new projects"
  if docker compose "${PG[@]}" exec -T -e CONTEXTINDEX_ADMIN_PASSWORD="$PASSWORD" contextindex contextindex setup-admin admin2; then
    fail "the administrator was lost between two starts"
  fi
  docker compose "${PG[@]}" down -v
)
rm -rf "$START" "$(dirname "$HOST_SOURCES")"
echo "production Compose files OK"
