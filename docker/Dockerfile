# syntax=docker/dockerfile:1.7
# ContextIndex container image (web host + CLI). Build from the repository root:
#   docker build -f docker/Dockerfile -t contextindex .
# Multi-platform (the SDK stage runs natively on the build machine and cross-publishes for the target architecture):
#   docker buildx build -f docker/Dockerfile --platform linux/amd64,linux/arm64 .
# Release builds pass the validated version and commit (docs/VERSIONING.md); without them the image is a development build.
#
# Base images are pinned by digest (reviewed; Dependabot proposes updates: .github/dependabot.yml).

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0@sha256:bef136a371963aaa46ec97882845ef6f54dec15728bb4b128b1c2a400ffbc9b4 AS build
ARG TARGETARCH
# Empty = development build "<prefix>-dev+<commit>".
ARG CONTEXTINDEX_RELEASE_VERSION=
ARG CONTEXTINDEX_COMMIT=
ARG CONTEXTINDEX_BUILD_TIMESTAMP=
ARG CONTEXTINDEX_REPOSITORY=
WORKDIR /src
COPY . .
# linux-x64 / linux-arm64 framework-dependent publish: only the target's native libraries (ONNX Runtime) end up in the image.
# CPU-only chat runtime: the image has no Vulkan loader (libvulkan1) and no GPU driver, so llama.cpp's Vulkan backend (55 MB) could never
# load there; it is left out (docs/CHAT.md, "GPU acceleration").
RUN case "$TARGETARCH" in amd64) RID=linux-x64 ;; arm64) RID=linux-arm64 ;; *) echo "unsupported architecture $TARGETARCH" >&2; exit 1 ;; esac \
 && set -- -c Release -r "$RID" --self-contained false -p:UseAppHost=false -p:ContextIndexLlamaVulkan=false \
      -p:ContextIndexReleaseVersion="$CONTEXTINDEX_RELEASE_VERSION" -p:ContextIndexBuildTimestamp="$CONTEXTINDEX_BUILD_TIMESTAMP" \
      -p:ContextIndexRepository="$CONTEXTINDEX_REPOSITORY" -p:SourceRevisionId="$CONTEXTINDEX_COMMIT" \
 && dotnet publish src/ContextIndex.Web/ContextIndex.Web.csproj "$@" -o /out/web \
 && dotnet publish src/ContextIndex.Cli/ContextIndex.Cli.csproj "$@" -o /out/cli

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:12b1135f5f8b3c0a214f2a680ff2033dff4f684f445d6c697d9524ceeb303586 AS runtime
ARG CONTEXTINDEX_RELEASE_VERSION=
ARG CONTEXTINDEX_COMMIT=
ARG CONTEXTINDEX_BUILD_TIMESTAMP=
# OCI annotations (the release workflow adds source, revision, version and created from the GitHub context as well).
LABEL org.opencontainers.image.title="ContextIndex" \
      org.opencontainers.image.description="Project knowledge, ready for your AI agents." \
      org.opencontainers.image.licenses="LicenseRef-ContextIndex-SAL-1.0" \
      org.opencontainers.image.vendor="ContextIndex contributors" \
      org.opencontainers.image.version="${CONTEXTINDEX_RELEASE_VERSION:-dev}" \
      org.opencontainers.image.revision="${CONTEXTINDEX_COMMIT}" \
      org.opencontainers.image.created="${CONTEXTINDEX_BUILD_TIMESTAMP}" \
      org.opencontainers.image.base.name="mcr.microsoft.com/dotnet/aspnet:10.0"
# git: Git-aware indexing (.gitignore, branches, worktrees, approved refs). curl: health check. libgomp1: OpenMP runtime needed by the
# llama.cpp libraries of the optional AI chat (loaded only when a local chat model generates).
# /data/models exists in the image so that a separate named volume mounted there inherits the non-root owner.
RUN apt-get update \
 && apt-get install -y --no-install-recommends git curl libgomp1 \
 && rm -rf /var/lib/apt/lists/* \
 && mkdir -p /data/models /sources \
 && chown -R $APP_UID /data
WORKDIR /app
COPY --from=build /out/web ./
COPY --from=build /out/cli ./cli/
RUN printf '#!/bin/sh\nexec dotnet /app/cli/contextindex.dll "$@"\n' > /usr/local/bin/contextindex && chmod +x /usr/local/bin/contextindex

ENV ASPNETCORE_URLS=http://+:8080 \
    ContextIndex__DataDirectory=/data \
    ContextIndex__DeploymentMode=Local \
    DOTNET_RUNNING_IN_CONTAINER=true

# Git refuses repositories owned by another user ("dubious ownership"). Prefer running the container with the UID
# that owns the mounted repositories; CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true is an explicit opt-in (see docs/DEPLOYMENT.md).
VOLUME ["/data"]
EXPOSE 8080
# Non-root (the "app" user of the .NET images).
USER $APP_UID
HEALTHCHECK --interval=30s --timeout=5s --start-period=40s --retries=3 CMD curl -fsS http://localhost:8080/health || exit 1
ENTRYPOINT ["dotnet", "ContextIndex.Web.dll"]
