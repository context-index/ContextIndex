[CmdletBinding()]
param(
    [ValidateRange(1,65535)][int]$Port = 5184,
    [ValidateSet('off','local','dev','staging')][string]$Cloud = 'off',
    [string]$DataDirectory,
    [switch]$Tamper,
    [switch]$PrepareOnly
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$keyRoot = 'D:/ContextIndex-dev-keys'
function Invoke-Dotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed ($LASTEXITCODE)" }
}

Push-Location $root
try {
    $commit = (git rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Cannot identify the source commit.' }
    $tool = 'tools/ContextIndex.PluginDevTool'
    Invoke-Dotnet build $tool -c Release -f net11.0 '-m:4'
    $runTool = @('run','--no-build','-f','net11.0','-c','Release','--project',$tool,'--')
    foreach ($purpose in 'build-attestation','publisher') {
        $dir = Join-Path $keyRoot $purpose
        if (!(Test-Path (Join-Path $dir 'publisher.private.pem'))) {
            Invoke-Dotnet @runTool keygen --out $dir | Out-Null
        }
        $public = Join-Path $dir 'publisher.public.txt'
        Write-Host "$purpose SPKI $([IO.File]::ReadAllText($public).Trim())"
        Invoke-Dotnet @runTool fingerprint $public
    }

    $data = if ($DataDirectory) { $DataDirectory } else { Join-Path $keyRoot "official-builds/data-$Cloud" }
    $work = Join-Path $root 'artifacts/official-builds'
    $stage = Join-Path $work ([guid]::NewGuid().ToString('N'))
    $publish = Join-Path $stage 'web'
    Invoke-Dotnet publish src/ContextIndex.Web -c Release '-m:4' -o $publish "-p:SourceRevisionId=$commit"
    $web = Join-Path $publish 'ContextIndex.Web.dll'
    $version = (Invoke-Dotnet $web --version).Trim()
    Invoke-Dotnet run --project tools/release/ContextIndex.ReleaseTool -c Release -- attest $publish --version $version --commit $commit --key "$keyRoot/build-attestation/publisher.private.pem"

    $sample = Join-Path $stage 'fixture'
    Invoke-Dotnet publish samples/ContextIndex.Samples.ProtoAnalyzer -c Release -f net11.0 '-m:4' -o $sample
    $semver = $version.Split('+')[0]
    Invoke-Dotnet @runTool pack $sample --out "$work/any.cipkg" --key "$keyRoot/publisher/publisher.private.pem" --publisher ContextIndex --host-version $semver --version $semver
    if ($Tamper) {
        # Appending one unused byte leaves the PE image loadable while changing its digest.
        $stream = [IO.File]::Open((Join-Path $publish 'ContextIndex.Core.dll'), 'Append', 'Write', 'None')
        try { $stream.WriteByte(0) } finally { $stream.Dispose() }
    }
    if ($PrepareOnly) { return }

    $devVerifier = [IO.File]::ReadAllText("$keyRoot/build-attestation/publisher.public.txt").Trim()
    $signer = [IO.File]::ReadAllText("$keyRoot/publisher/publisher.public.txt").Trim()
    $fingerprint = (Invoke-Dotnet @runTool fingerprint "$keyRoot/publisher/publisher.public.txt") -replace '\s',''
    Push-Location $publish
    try {
        Invoke-Dotnet $web --environment Development --urls "http://127.0.0.1:$Port" --DevelopmentCloud $Cloud '--ContextIndex:DataDirectory' $data '--ContextIndex:Plugins:Enabled' true '--ContextIndex:Plugins:Signing:RequireTrustedSignature' true '--ContextIndex:Plugins:PackageInstallAvailable' true '--ContextIndex:Plugins:BuildAttestation:VerifierKeys:0' $devVerifier '--ContextIndex:Plugins:Signing:FirstPartyKeyFingerprints:0' $fingerprint '--ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:PublicKey' $signer
    } finally { Pop-Location }
} finally { Pop-Location }
