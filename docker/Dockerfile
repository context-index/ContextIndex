# syntax=docker/dockerfile:1.7
# ContextIndex container image (web host + CLI). Build from the repository root:
#   docker build -f docker/Dockerfile -t contextindex .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore src/ContextIndex.Web/ContextIndex.Web.csproj \
 && dotnet restore src/ContextIndex.Cli/ContextIndex.Cli.csproj \
 && dotnet publish src/ContextIndex.Web/ContextIndex.Web.csproj -c Release --no-restore -o /out/web /p:UseAppHost=false \
 && dotnet publish src/ContextIndex.Cli/ContextIndex.Cli.csproj -c Release --no-restore -o /out/cli /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
# git: Git-aware indexing (.gitignore, branches, worktrees, approved refs). curl: health check.
RUN apt-get update \
 && apt-get install -y --no-install-recommends git curl \
 && rm -rf /var/lib/apt/lists/* \
 && mkdir -p /data /sources \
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
USER $APP_UID
HEALTHCHECK --interval=30s --timeout=5s --start-period=40s --retries=3 CMD curl -fsS http://localhost:8080/health || exit 1
ENTRYPOINT ["dotnet", "ContextIndex.Web.dll"]
