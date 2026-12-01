#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
set -euo pipefail
version=${1:?usage: build-gpu-image.sh VERSION [IMAGE]}
image=${2:-contextindex}
root=$(git rev-parse --show-toplevel)
docker buildx build --platform linux/amd64 --load --target gpu \
  --file "$root/docker/Dockerfile" --build-arg CONTEXTINDEX_LLAMA_VULKAN=true \
  --build-arg "CONTEXTINDEX_RELEASE_VERSION=$version" \
  --build-arg "CONTEXTINDEX_COMMIT=$(git rev-parse HEAD)" \
  --tag "$image:$version-gpu-nvidia" "$root"
