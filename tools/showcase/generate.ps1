# Regenerates docs/images/showcase from the running product (tools/showcase/README.md). Arguments are passed on, e.g. -- --only hero
$ErrorActionPreference = "Stop"
$repo = Resolve-Path (Join-Path $PSScriptRoot "../..")
dotnet run --project (Join-Path $repo "tools/showcase/ContextIndex.Showcase.csproj") -c Release -- @args
exit $LASTEXITCODE
