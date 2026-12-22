#!/bin/sh
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
# Starts ContextIndex with PostgreSQL in Docker (Linux, macOS; Windows: start-contextindex.ps1): sh start-contextindex.sh
# The first run writes .env with random database passwords; later runs never change it. It asks which folder holds your projects
# (empty: skip) and mounts it READ-ONLY; later runs offer to add another one (host-folders.txt lists them, the generated
# compose.host-folders.yaml mounts them). With an NVIDIA card that works in Docker it uses the GPU image (compose.release.gpu.yaml, the
# same data volumes), else the CPU. It then runs compose.release.yaml with compose.release.postgres.yaml, waits until ContextIndex
# answers and opens it in the browser.
#   CONTEXTINDEX_VERSION     version for a new .env (default: the VERSION file of the release's docker archive)
#   CONTEXTINDEX_NO_BROWSER  any value: do not open the browser
#   CONTEXTINDEX_ADD_FOLDER  a folder to add without asking (scripts); a run without a terminal never asks
#   CONTEXTINDEX_GPU         off: never use the GPU
set -eu
cd "$(dirname "$0")"

FILES="-f compose.release.yaml -f compose.release.postgres.yaml"
compose() { docker compose $FILES "$@"; }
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

new_install=0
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
    new_install=1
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

# ------------------------------------------------------------------------------------------------------------------ your folders
# Each folder is mounted READ-ONLY under /sources/<name>; ContextIndex shows its path on this computer and translates a pasted one.
interactive=0
if [ -t 0 ] && [ -t 1 ]; then interactive=1; fi
yes_no() { # <question>: true for yes (default no)
    printf '%s [y/N] ' "$1"
    read -r answer || answer=""
    case "$answer" in [yYjJ]*) return 0 ;; *) return 1 ;; esac
}
host_folders() { [ -f host-folders.txt ] && grep -v '^[[:space:]]*#' host-folders.txt | grep -v '^[[:space:]]*$' || true; }
# The listed folders that exist (Docker would refuse to start with a moved or deleted one).
mounted_folders() { host_folders | while IFS= read -r path; do if [ -d "$path" ]; then printf '%s\n' "$path"; else echo "Not mounted: $path does not exist (remove it from host-folders.txt)." >&2; fi; done; }
# Why a folder is not mounted (empty: it may be). Asks before mounting the whole home folder.
folder_problem() { # <absolute path>
    case "$1" in
        / | /home | /Users | /root) echo "$1 is a whole drive or all home folders. Choose the folder that holds your projects." ; return ;;
        /etc | /etc/* | /usr | /usr/* | /bin | /bin/* | /sbin | /sbin/* | /boot | /boot/* | /proc | /proc/* | /sys | /sys/* | /dev | /dev/* | /var | /var/lib/docker*)
            echo "$1 is a folder of the operating system. Choose the folder that holds your projects." ; return ;;
    esac
    if host_folders | grep -qxF "$1"; then echo "$1 is shared already."; return; fi
    case "$PWD/" in "$1"/*) echo "$1 holds this folder with the database passwords (.env). Choose a folder that does not contain $PWD."; return ;; esac
    if [ "$1" = "${HOME:-}" ]; then
        echo "$1 is your whole home folder: ContextIndex could read everything in it (documents, browser profiles, keys)." >&2
        if [ "$interactive" = 0 ] || ! yes_no "Share it anyway? A folder inside it (for example src) is safer." >&2; then
            echo "$1 was not shared. Choose a folder inside it."
        fi
    fi
}
yaml_text() { printf "'%s'" "$(printf '%s' "$1" | sed "s/'/''/g; s/\\\$/\$\$/g")"; } # Compose replaces nothing in it
write_folders_compose() { # container paths /sources/<name of the folder>, unique
    i=0; used=" "
    : > compose.host-folders.env.tmp
    {
        echo "# Written by start-contextindex from host-folders.txt: your folders, mounted read-only. Edit host-folders.txt and run the start file again."
        echo "services:"
        echo "  contextindex:"
        echo "    volumes:"
        mounted_folders | while IFS= read -r path; do
            base=$(basename "$path" | tr 'A-Z' 'a-z' | sed 's/[^a-z0-9._-][^a-z0-9._-]*/-/g; s/^[-.]*//; s/[-.]*$//')
            [ -n "$base" ] || base=folder
            name=$base; n=2
            while case "$used" in *" $name "*) true ;; *) false ;; esac; do name="$base-$n"; n=$((n + 1)); done
            used="$used$name "
            printf '      - type: bind\n        source: %s\n        target: /sources/%s\n        read_only: true\n' "$(yaml_text "$path")" "$name"
            printf '      ContextIndex__HostFolders__%s__HostPath: %s\n      ContextIndex__HostFolders__%s__ContainerPath: /sources/%s\n' \
                "$i" "$(yaml_text "$path")" "$i" "$name" >> compose.host-folders.env.tmp
            # Docker Desktop on Windows (Git Bash) reports no file changes of mounted folders: watch mode checks them every minute instead.
            case "$(uname -s)" in MINGW* | MSYS* | CYGWIN*) printf '      ContextIndex__HostFolders__%s__PollForChanges: "true"\n' "$i" >> compose.host-folders.env.tmp ;; esac
            i=$((i + 1))
        done
        echo "    environment:"
        cat compose.host-folders.env.tmp
    } > compose.host-folders.yaml
    rm -f compose.host-folders.env.tmp
}

candidate=${CONTEXTINDEX_ADD_FOLDER:-}
if [ -z "$candidate" ] && [ "$interactive" = 1 ]; then
    echo
    if [ "$new_install" = 1 ] && [ -z "$(host_folders)" ]; then
        printf 'Which folder holds your projects? ContextIndex reads it and never changes it.\nPath (empty: skip, you can add it later): '
        read -r candidate || candidate=""
    else
        if [ -n "$(host_folders)" ]; then echo "Folders ContextIndex reads:"; host_folders | sed 's/^/  /'; fi
        if yes_no "Add a folder for ContextIndex to read?"; then
            printf 'Path: '
            read -r candidate || candidate=""
        fi
    fi
fi
if [ -n "$candidate" ]; then
    case "$candidate" in "~"*) candidate="${HOME:-}${candidate#\~}" ;; esac
    if [ ! -d "$candidate" ]; then
        echo "Not added: $candidate is not a folder."
    else
        full=$(cd "$candidate" && pwd -P)
        problem=$(folder_problem "$full")
        case "$full" in *"
"*) problem="the path contains a line break." ;; esac
        if [ -n "$problem" ]; then
            echo "Not added: $problem"
        else
            [ -f host-folders.txt ] || echo "# Folders of this computer that ContextIndex reads (read-only), one per line. Written by start-contextindex." > host-folders.txt
            printf '%s\n' "$full" >> host-folders.txt
            echo "Added $full (read-only). In ContextIndex, choose it with Browse when you add a project."
        fi
    fi
fi
if [ -n "$(mounted_folders 2>/dev/null)" ]; then
    write_folders_compose
    FILES="$FILES -f compose.host-folders.yaml"
else
    mounted_folders > /dev/null # says which listed folders are missing
    rm -f compose.host-folders.yaml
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

# ------------------------------------------------------------------------------------------------------------------ NVIDIA GPU
# The GPU image when an NVIDIA card works in Docker (a test container with the same hardening); on any failure the CPU. Both use the same
# data and model volumes, so switching keeps everything.
gpu=0
CPU_FILES=$FILES
if [ "${CONTEXTINDEX_GPU:-}" != off ] && command -v nvidia-smi >/dev/null 2>&1 && nvidia-smi -L >/dev/null 2>&1; then
    gpu_image="$image-gpu-nvidia"
    if docker image inspect "$gpu_image" >/dev/null 2>&1 || { echo "NVIDIA card found: downloading $gpu_image ..."; docker pull "$gpu_image" >/dev/null 2>&1; }; then
        if docker run --rm --gpus all --read-only --cap-drop ALL --security-opt no-new-privileges:true --entrypoint true "$gpu_image" >/dev/null 2>&1; then gpu=1; fi
    fi
    if [ "$gpu" = 1 ]; then
        echo "Using the NVIDIA GPU."
        FILES="$FILES -f compose.release.gpu.yaml"
    else
        echo "The NVIDIA card does not work in Docker here (NVIDIA Container Toolkit missing, or an old driver): using the CPU."
    fi
fi
COMPOSE="docker compose $FILES"

if [ "$gpu" = 0 ] && ! docker image inspect "$image" >/dev/null 2>&1; then
    echo "Downloading $image and PostgreSQL (first start only) ..."
    compose pull || die "The download failed." "Check the internet connection and the version in .env, then run this file again."
fi

echo "Starting, then waiting until ContextIndex answers (up to 5 minutes) ..."
started=1
output=$(compose up -d --wait --wait-timeout 300 2>&1) || started=0
if [ "$started" = 0 ] && [ "$gpu" = 1 ]; then
    case "$output" in
        *"port is already allocated"* | *"address already in use"* | *"orts are not available"*) ;;
        *)
            echo "Starting with the GPU failed: starting on the CPU (the same data)." >&2
            FILES=$CPU_FILES; COMPOSE="docker compose $FILES"; started=1
            output=$(compose up -d --wait --wait-timeout 300 2>&1) || started=0 ;;
    esac
fi
if [ "$started" = 0 ]; then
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
  Add a folder:         run this file again
Keep the .env file in this folder: it holds the database passwords.
contextindex backup does not include projects stored in PostgreSQL: back them up with pg_dump (see the Docker page of the documentation).
EOF

if [ -z "${CONTEXTINDEX_NO_BROWSER:-}" ]; then
    if [ "$(uname)" = Darwin ]; then
        open "$url" || true
    elif [ -n "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ] && command -v xdg-open >/dev/null 2>&1; then
        xdg-open "$url" >/dev/null 2>&1 || true
    fi
fi
