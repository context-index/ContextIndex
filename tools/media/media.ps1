# The media tool (tools/media/README.md): pwsh tools/media/media.ps1 status | affected | regenerate … (arguments are passed on).
$ErrorActionPreference = 'Stop'
$repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
& dotnet run --project (Join-Path $repo 'tools\media\ContextIndex.Media\ContextIndex.Media.csproj') -c Release -- @args
exit $LASTEXITCODE
