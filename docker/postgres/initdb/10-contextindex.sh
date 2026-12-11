#!/bin/sh
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# ContextIndex: the application's own PostgreSQL role, for compose.postgres.yaml and compose.release.postgres.yaml.
#
# The postgres image runs this file ONCE, as the superuser (POSTGRES_USER), when it initializes an EMPTY data volume
# (/docker-entrypoint-initdb.d). It never runs again, so changing the variables later changes nothing; an existing volume is
# switched with the SQL in docs/UPGRADING.md ("PostgreSQL in Docker: dedicated application role").
#
#   CONTEXTINDEX_DB_PASSWORD (or CONTEXTINDEX_DB_PASSWORD_FILE)  password of the application role - required, no default
#   CONTEXTINDEX_DB_USER                                         application role (default: contextindex)
#   CONTEXTINDEX_DB_NAME                                         management database (default: contextindex)
#   CONTEXTINDEX_DB_RUNTIME_USER / CONTEXTINDEX_DB_RUNTIME_PASSWORD (or _FILE)
#                                                                optional runtime role without CREATEDB (see below)
#
# What it creates (docs/DATABASE.md, "Preparing a PostgreSQL server"):
#   - the application role: LOGIN and CREATEDB (every project gets its own database), no superuser, no CREATEROLE,
#     no replication, no BYPASSRLS. ContextIndex connects with it; the superuser password stays unused by the application;
#   - the management database, owned by the application role;
#   - pgvector in template1 (every project database created later inherits it; pgvector is not a trusted extension, so the
#     application role could not create it itself) and in the management database.
#   - with CONTEXTINDEX_DB_RUNTIME_PASSWORD: a runtime role (LOGIN only). Enter it as the runtime user of the saved PostgreSQL
#     connection (Administration -> Database connections); project databases then grant it read/write access only.
#
# Passwords reach psql through the environment (\getenv), never through the command line.

contextindex_secret() (
    # $1: variable name. The value of $1, or the content of the file named by ${1}_FILE (Docker secrets).
    eval "value=\${$1:-}"
    eval "file=\${${1}_FILE:-}"
    if [ -n "$file" ]; then
        [ -z "$value" ] || { echo "contextindex init: set either $1 or ${1}_FILE, not both" >&2; exit 1; }
        [ -r "$file" ] || { echo "contextindex init: cannot read ${1}_FILE ($file)" >&2; exit 1; }
        value=$(cat "$file")
    fi
    printf '%s' "$value"
)

contextindex_identifier() {
    # PostgreSQL identifiers without quoting surprises: lower-case letters, digits and _, starting with a letter or _, at most 63.
    case "$2" in
        ''|[0-9]*|*[!a-z0-9_]*) echo "contextindex init: $1 '$2' must consist of a-z, 0-9 and _ and not start with a digit" >&2; return 1 ;;
    esac
    [ "${#2}" -le 63 ] || { echo "contextindex init: $1 is longer than 63 characters" >&2; return 1; }
}

contextindex_init() (
    set -eu
    app_user=${CONTEXTINDEX_DB_USER:-contextindex}
    app_database=${CONTEXTINDEX_DB_NAME:-contextindex}
    runtime_user=${CONTEXTINDEX_DB_RUNTIME_USER:-contextindex_runtime}
    superuser=${POSTGRES_USER:-postgres}
    contextindex_identifier CONTEXTINDEX_DB_USER "$app_user"
    contextindex_identifier CONTEXTINDEX_DB_NAME "$app_database"
    contextindex_identifier CONTEXTINDEX_DB_RUNTIME_USER "$runtime_user"
    if [ "$app_user" = "$superuser" ]; then
        echo "contextindex init: CONTEXTINDEX_DB_USER must differ from POSTGRES_USER (the application must not connect as the superuser)" >&2
        exit 1
    fi
    CONTEXTINDEX_INIT_PASSWORD=$(contextindex_secret CONTEXTINDEX_DB_PASSWORD)
    [ -n "$CONTEXTINDEX_INIT_PASSWORD" ] || { echo "contextindex init: CONTEXTINDEX_DB_PASSWORD is not set" >&2; exit 1; }
    # The entrypoint has read POSTGRES_PASSWORD (or POSTGRES_PASSWORD_FILE) into POSTGRES_PASSWORD.
    if [ "$CONTEXTINDEX_INIT_PASSWORD" = "${POSTGRES_PASSWORD:-}" ]; then
        echo "contextindex init: CONTEXTINDEX_DB_PASSWORD must differ from the superuser password" >&2
        exit 1
    fi
    CONTEXTINDEX_INIT_RUNTIME_PASSWORD=$(contextindex_secret CONTEXTINDEX_DB_RUNTIME_PASSWORD)
    export CONTEXTINDEX_INIT_PASSWORD CONTEXTINDEX_INIT_RUNTIME_PASSWORD

    psql -v ON_ERROR_STOP=1 --no-psqlrc --no-password --username "$superuser" --dbname postgres \
        -v app_user="$app_user" -v app_database="$app_database" <<'SQL'
-- contextindex-init:begin
\getenv app_password CONTEXTINDEX_INIT_PASSWORD
CREATE ROLE :"app_user" LOGIN CREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'app_password';
\connect template1
CREATE EXTENSION IF NOT EXISTS vector;
\connect postgres
CREATE DATABASE :"app_database" OWNER :"app_user";
\connect :"app_database"
CREATE EXTENSION IF NOT EXISTS vector;
-- contextindex-init:end
SQL

    if [ -n "$CONTEXTINDEX_INIT_RUNTIME_PASSWORD" ]; then
        psql -v ON_ERROR_STOP=1 --no-psqlrc --no-password --username "$superuser" --dbname postgres -v runtime_user="$runtime_user" <<'SQL'
-- contextindex-init-runtime:begin
\getenv runtime_password CONTEXTINDEX_INIT_RUNTIME_PASSWORD
CREATE ROLE :"runtime_user" LOGIN NOCREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'runtime_password';
-- contextindex-init-runtime:end
SQL
        echo "contextindex init: created the runtime role $runtime_user (enter it as the runtime user of the saved PostgreSQL connection)"
    fi
    echo "contextindex init: created the application role $app_user (CREATEDB, no superuser) and the database $app_database with pgvector"
)

contextindex_init
