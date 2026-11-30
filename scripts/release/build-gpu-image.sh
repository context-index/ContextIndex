#!/usr/bin/env bash
set -euo pipefail
version=${1:?usage: build-gpu-image.sh VERSION [IMAGE]}
image=${2:-contextindex}
root=$(git rev-parse --show-toplevel)
docker buildx build --platform linux/amd64 --load --target gpu \
  --file "$root/docker/Dockerfile" --build-arg CONTEXTINDEX_LLAMA_VULKAN=true \
  --build-arg "CONTEXTINDEX_RELEASE_VERSION=$version" \
  --build-arg "CONTEXTINDEX_COMMIT=$(git rev-parse HEAD)" \
  --tag "$image:$version-gpu-nvidia" "$root"
