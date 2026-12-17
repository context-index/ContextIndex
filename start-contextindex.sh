#!/bin/sh
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
# Starts ContextIndex with PostgreSQL in Docker (Linux, macOS; Windows: start-contextindex.ps1): sh start-contextindex.sh
# The first run writes .env with random database passwords; later runs never change it. It then runs compose.release.yaml with
# compose.release.postgres.yaml, waits until ContextIndex answers and opens it in the browser.
#   CONTEXTINDEX_VERSION     version for a new .env (default: the VERSION file of the release's docker archive)
#   CONTEXTINDEX_NO_BROWSER  any value: do not open the browser
set -eu
cd "$(dirname "$0")"

COMPOSE="docker compose -f compose.release.yaml -f compose.release.postgres.yaml"
compose() { docker compose -f compose.release.yaml -f compose.release.postgres.yaml "$@"; }
die() { # <message> [next step...]
    printf '\nERROR: %s\n' "$1" >&2
    shift
    for line in "$@"; do printf '  %s\n' "$line" >&2; done
    exit 1
}
env_value() { # <name>: its value in .env, empty when there is none
    if [ -f .env ]; then sed -n "s/^[[:space:]]*$1=//p" .env | tail -n 1 | tr -d "\r\"'"; fi
}
new_password() { od -An -N24 -tx1 /dev/urandom | tr -d ' \n'; }

command -v docker >/dev/null 2>&1 || die "Docker is not installed." \
    "Install Docker Desktop (macOS) or Docker Engine with the Compose plugin (Linux): https://docs.docker.com/get-docker/" \
    "Then run this file again."
docker compose version >/dev/null 2>&1 || die "Docker Compose (the 'docker compose' command) is missing." \
    "Install the Compose plugin: https://docs.docker.com/compose/install/" "Then run this file again."
docker info >/dev/null 2>&1 || die "Docker is not running, or this user may not use it." \
    "Start Docker Desktop (Linux: sudo systemctl start docker), wait until it is ready and run this file again." \
    "Linux, 'permission denied': add your user to the docker group, or run this file with sudo."

download_version=""
if [ -f VERSION ]; then download_version=$(tr -d ' \r\n' < VERSION); fi

if [ ! -f .env ]; then
    version=${CONTEXTINDEX_VERSION:-$download_version}
    [ -n "$version" ] || die "There is no VERSION file next to this script." \
        "Use contextindex-<version>-docker.zip of a release, or run: CONTEXTINDEX_VERSION=<version> sh start-contextindex.sh"
    project=${COMPOSE_PROJECT_NAME:-contextindex}
    # New passwords would not open existing data: stop before anything is written.
    for volume in $(docker volume ls -q); do
        case "$volume" in
            "${project}_contextindex-postgres" | "${project}_contextindex-data")
                die "ContextIndex data of an earlier start exists (volume $volume), but there is no .env here. Nothing was changed." \
                    "Copy the .env file of the folder you started it from into $PWD and run this file again." ;;
        esac
    done
    (
        umask 077
        cat > .env.new <<EOF
# Written by start-contextindex. Keep this file: it holds the database passwords of your data.
COMPOSE_PROJECT_NAME=$project
CONTEXTINDEX_IMAGE=${CONTEXTINDEX_IMAGE:-ghcr.io/context-index/contextindex}
CONTEXTINDEX_VERSION=$version
CONTEXTINDEX_DB_PASSWORD=$(new_password)
CONTEXTINDEX_DB_SUPERUSER_PASSWORD=$(new_password)
CONTEXTINDEX_DB_RUNTIME_PASSWORD=$(new_password)
# New projects get their own PostgreSQL database (set at the first start; change it under Administration -> Database connections).
CONTEXTINDEX_PROJECTS_ON_POSTGRES=true
EOF
        mv .env.new .env
    )
    echo "Created .env with new database passwords (readable by you only)."
else
    chmod 600 .env
    if [ -z "$(env_value CONTEXTINDEX_DB_PASSWORD)" ] || [ -z "$(env_value CONTEXTINDEX_DB_SUPERUSER_PASSWORD)" ]; then
        die "$PWD/.env has no database passwords, so this start file did not write it. Nothing was changed." \
            "Add CONTEXTINDEX_DB_PASSWORD and CONTEXTINDEX_DB_SUPERUSER_PASSWORD (two different random values), or use another folder." \
            "An installation with SQLite keeps running with: docker compose -f compose.release.yaml up -d"
    fi
    echo "Using the existing .env (passwords and data are kept)."
    if [ -n "$download_version" ] && [ "$download_version" != "$(env_value CONTEXTINDEX_VERSION)" ]; then
        echo "Note: .env runs version $(env_value CONTEXTINDEX_VERSION), this download is $download_version. To upgrade, back up first:"
        echo "  https://docs.contextindex.ch/docs/installation/upgrading#docker"
    fi
fi

port=${CONTEXTINDEX_PORT:-$(env_value CONTEXTINDEX_PORT)}
port=${port:-5184}
url="http://127.0.0.1:$port"
port_taken() {
    die "Port $port is already in use by another program (for example a ContextIndex installed without Docker)." \
        "Stop that program, or set CONTEXTINDEX_PORT=<another port> in $PWD/.env, then run this file again."
}
# Before ContextIndex itself runs, nothing may answer on the port (curl exit code 7: connection refused).
if command -v curl >/dev/null 2>&1 && [ -z "$(compose ps -q contextindex 2>/dev/null)" ]; then
    answered=0
    curl --noproxy '*' -s -o /dev/null --max-time 3 "$url" || answered=$?
    [ "$answered" -eq 7 ] || port_taken
fi

image="${CONTEXTINDEX_IMAGE:-$(env_value CONTEXTINDEX_IMAGE)}:${CONTEXTINDEX_VERSION:-$(env_value CONTEXTINDEX_VERSION)}"
if ! docker image inspect "$image" >/dev/null 2>&1; then
    echo "Downloading $image and PostgreSQL (first start only) ..."
    compose pull || die "The download failed." "Check the internet connection and the version in .env, then run this file again."
fi

echo "Starting, then waiting until ContextIndex answers (up to 5 minutes) ..."
if ! output=$(compose up -d --wait --wait-timeout 300 2>&1); then
    printf '%s\n' "$output" >&2
    case "$output" in
        *"port is already allocated"* | *"address already in use"* | *"orts are not available"*) port_taken ;;
        *"unknown flag"*) die "Docker Compose is too old." "Update it to version 2.17 or newer and run this file again." ;;
    esac
    die "ContextIndex did not start." "Show why (in $PWD): $COMPOSE logs" "Stop (keeps your data): $COMPOSE down"
fi

cat <<EOF

ContextIndex is running: $url

First start: the setup page asks for a one-time setup token (valid 30 minutes). Run these commands in $PWD.
  Show the token:       $COMPOSE logs contextindex
  Request a new token:  $COMPOSE exec contextindex contextindex setup-token --new
  Stop (keeps data):    $COMPOSE down
  Start again:          sh start-contextindex.sh
Keep the .env file in this folder: it holds the database passwords.
EOF

if [ -z "${CONTEXTINDEX_NO_BROWSER:-}" ]; then
    if [ "$(uname)" = Darwin ]; then
        open "$url" || true
    elif [ -n "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ] && command -v xdg-open >/dev/null 2>&1; then
        xdg-open "$url" >/dev/null 2>&1 || true
    fi
fi
