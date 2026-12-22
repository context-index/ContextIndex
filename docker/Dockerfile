# syntax=docker/dockerfile:1.7
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
# ContextIndex container image (web host + CLI). Build from the repository root:
#   docker build -f docker/Dockerfile -t contextindex .
# Multi-platform (the SDK stage runs natively on the build machine and cross-publishes for the target architecture):
#   docker buildx build -f docker/Dockerfile --platform linux/amd64,linux/arm64 .
# Release builds pass the validated version and commit (docs/VERSIONING.md); without them the image is a development build.
#
# Base images are pinned by digest (reviewed; Dependabot proposes updates: .github/dependabot.yml).

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0@sha256:6a14ece77c00a311b43289dd63ba7ae5aec70242374648fb9c32e629a1434f7d AS build
ARG TARGETARCH
ARG ContextIndexOfficialPluginPublisherKey=
ARG CONTEXTINDEX_LLAMA_VULKAN=true
# Empty = development build "<prefix>-dev+<commit>".
ARG CONTEXTINDEX_RELEASE_VERSION=
ARG CONTEXTINDEX_COMMIT=
ARG CONTEXTINDEX_BUILD_TIMESTAMP=
ARG CONTEXTINDEX_REPOSITORY=
WORKDIR /src
COPY . .
# linux-x64 / linux-arm64 framework-dependent publish: only the target's native libraries (ONNX Runtime) end up in the image.
# ONNX Runtime core (Directory.Build.props, scripts/release/onnx-flavor.sh): linux/amd64 gets the core and provider-bridge library of the
# CUDA-capable build (ContextIndexOnnxGpuCore), so that the NVIDIA acceleration pack's CUDA provider, which it downloads, can be paired with it;
# no CUDA library or provider is part of the image. linux/arm64 has no such build (the CPU package's core). The value is passed explicitly: the
# restore does not see the runtime identifier, and the build machine may have another architecture than the image.
# The Vulkan backend can use a physical adapter passed to the container.
# _WebGpuRid: the RID-agnostic libraries build Infrastructure without a runtime identifier, where it would take the WebGPU provider of the
# build machine (linux-x64 next to linux-arm64 when cross-building: NETSDK1152); the global property pins it to the image's architecture.
RUN case "$TARGETARCH" in amd64) RID=linux-x64; GPU_CORE=true ;; arm64) RID=linux-arm64; GPU_CORE=false ;; *) echo "unsupported architecture $TARGETARCH" >&2; exit 1 ;; esac \
 && set -- -m:2 -c Release -r "$RID" --self-contained false -p:UseAppHost=false -p:ContextIndexOnnxGpuCore="$GPU_CORE" -p:_WebGpuRid="$RID" \
      -p:ContextIndexLlamaVulkan="$CONTEXTINDEX_LLAMA_VULKAN" \
      -p:ContextIndexReleaseVersion="$CONTEXTINDEX_RELEASE_VERSION" -p:ContextIndexBuildTimestamp="$CONTEXTINDEX_BUILD_TIMESTAMP" \
      -p:ContextIndexRepository="$CONTEXTINDEX_REPOSITORY" -p:SourceRevisionId="$CONTEXTINDEX_COMMIT" \
 && dotnet publish src/ContextIndex.Web/ContextIndex.Web.csproj "$@" -o /out/web \
 && dotnet publish src/ContextIndex.Cli/ContextIndex.Cli.csproj "$@" -o /out/cli \
 && bash scripts/release/check-onnx-runtime.sh /out "$RID" "$([ "$GPU_CORE" = true ] && echo gpu-core || echo cpu)"

# BuildKit exposes the PEM only during this instruction.
ARG ATTESTATION_KEY_ID=
RUN --mount=type=secret,id=build_attestation_key \
    if [ -s /run/secrets/build_attestation_key ]; then \
      for folder in /out/web /out/cli; do \
        dotnet run -f net11.0 -c Release --project tools/release/ContextIndex.ReleaseTool -- attest "$folder" \
          --key /run/secrets/build_attestation_key --version "$CONTEXTINDEX_RELEASE_VERSION" \
          --commit "$CONTEXTINDEX_COMMIT" --built-at "$CONTEXTINDEX_BUILD_TIMESTAMP" || exit 1; \
      done; \
    elif [ -n "$ATTESTATION_KEY_ID" ]; then exit 1; fi

FROM mcr.microsoft.com/dotnet/aspnet:11.0@sha256:ec42ae2b180bd5ac1bb71d9aa746edacde13428a75ebc4d859917742a63edc30 AS runtime
ARG CONTEXTINDEX_RELEASE_VERSION=
ARG CONTEXTINDEX_COMMIT=
ARG CONTEXTINDEX_BUILD_TIMESTAMP=
# OCI annotations (the release workflow adds source, revision, version and created from the GitHub context as well).
LABEL org.opencontainers.image.title="ContextIndex" \
      org.opencontainers.image.description="Project knowledge, ready for your AI agents." \
      org.opencontainers.image.licenses="LicenseRef-CISAL-1.1" \
      org.opencontainers.image.vendor="ContextIndex contributors" \
      org.opencontainers.image.version="${CONTEXTINDEX_RELEASE_VERSION:-dev}" \
      org.opencontainers.image.revision="${CONTEXTINDEX_COMMIT}" \
      org.opencontainers.image.created="${CONTEXTINDEX_BUILD_TIMESTAMP}" \
      org.opencontainers.image.base.name="mcr.microsoft.com/dotnet/aspnet:11.0"
# git: Git-aware indexing (.gitignore, branches, worktrees, approved refs). curl: health check. libgomp1: OpenMP runtime needed by the
# llama.cpp libraries of the optional AI chat (loaded only when a local chat model generates).
# /data/models exists in the image so that a separate named volume mounted there inherits the non-root owner.
# apt-get upgrade: security fixes of the base image's packages (e.g. glibc) published after the pinned base digest was built.
# /usr/bin/pebble: a Go service manager that the base image ships and ContextIndex never starts (the entrypoint is dotnet). Its Go
# standard library carries fixable High findings that fail the release scan, so it is removed instead of waiting for a new base.
RUN apt-get update \
 && apt-get upgrade -y --no-install-recommends \
 && apt-get install -y --no-install-recommends git curl libgomp1 libvulkan1 mesa-vulkan-drivers \
 && rm -rf /var/lib/apt/lists/* \
 && rm -f /usr/bin/pebble \
 && mkdir -p /data/models /sources \
 && chown -R $APP_UID /data
WORKDIR /app
COPY --from=build /out/web ./
COPY --from=build /out/cli ./cli/
RUN printf '#!/bin/sh\nexec dotnet /app/cli/contextindex.dll "$@"\n' > /usr/local/bin/contextindex && chmod +x /usr/local/bin/contextindex

ENV ASPNETCORE_URLS=http://+:8080 \
    NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics \
    ContextIndex__DataDirectory=/data \
    ContextIndex__DeploymentMode=Local \
    DOTNET_RUNNING_IN_CONTAINER=true

# Git refuses repositories owned by another user ("dubious ownership"). Prefer running the container with the UID
# that owns the mounted repositories; CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true is an explicit opt-in (see docs/DEPLOYMENT.md).
VOLUME ["/data"]
EXPOSE 8080
# Non-root (the "app" user of the .NET images).
USER $APP_UID
HEALTHCHECK --interval=30s --timeout=5s --start-period=40s --retries=3 CMD curl -fsS http://localhost:8080/api/v1/health || exit 1
ENTRYPOINT ["dotnet", "ContextIndex.Web.dll"]

# Existing compose configurations can continue building the gpu target.
FROM runtime AS gpu

FROM runtime AS final
