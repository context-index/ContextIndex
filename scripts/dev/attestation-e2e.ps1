[CmdletBinding()]
param(
    [string]$CloudRoot = 'D:/ContextIndex-cloud-wt/attest-interop',
    [ValidateRange(1,65535)][int]$Port = 15184
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$work = Join-Path 'D:/ContextIndex-dev-keys/official-builds' ('e2e-' + [guid]::NewGuid().ToString('N'))
$data = Join-Path $work 'data'
$null = New-Item -Type Directory -Path $work
$base = "http://127.0.0.1:$Port/api/v1/admin"
$cli = Join-Path $root 'src/ContextIndex.Cli/bin/Release/net11.0/contextindex.dll'
$cloudProcess = $null
$appProcess = $null
$relayProcess = $null

function Start-Child($command, $arguments, $cwd, $label) {
    Start-Process $command -ArgumentList $arguments -WorkingDirectory $cwd -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $work "$label.log") -RedirectStandardError (Join-Path $work "$label.err")
}
function Stop-Child($child) {
    if ($child -and !$child.HasExited) {
        if ($PSVersionTable.PSVersion.Major -ge 7) { $child.Kill($true) }
        else {
            # Windows PowerShell lacks Process.Kill(entireProcessTree). WMI-based taskkill
            # may be unavailable in a sandbox. Enumerate only descendants of our launcher.
            @'
import psutil, sys
try:
    root = psutil.Process(int(sys.argv[1]))
    for child in reversed(root.children(recursive=True)):
        try: child.kill()
        except psutil.NoSuchProcess: pass
    root.kill()
except psutil.NoSuchProcess: pass
'@ | python - $child.Id
            if ($LASTEXITCODE) { throw 'Stopping the E2E process tree requires Python psutil on Windows PowerShell 5.' }
        }
        if (!$child.WaitForExit(15000)) { throw 'E2E child did not stop.' }
    }
}
function Wait-Ready($child, [scriptblock]$probe, $label) {
    $until = [datetime]::UtcNow.AddMinutes(5)
    while ([datetime]::UtcNow -lt $until) {
        if ($child.HasExited) { throw "$label exited with $($child.ExitCode). Logs in $work" }
        if (& $probe) { return }
        Start-Sleep -Seconds 1
    }
    throw "$label timed out. Logs in $work"
}
function Start-Cloud([bool]$enforce) {
    $arguments = @('scripts/local-cloud.mjs')
    if ($enforce) { $arguments += '--require-attestation' }
    $script:cloudProcess = Start-Child node $arguments $CloudRoot "cloud-$enforce"
    Wait-Ready $cloudProcess {
        if (!(Test-Path D:/ContextIndex-dev-keys/cloud-local/localhost-cert.pem)) { return $false }
        & node -e "const https=require('https'),fs=require('fs');https.get('https://127.0.0.1:8790/api/v1/status',{ca:fs.readFileSync('D:/ContextIndex-dev-keys/cloud-local/localhost-cert.pem')},r=>{r.resume();process.exitCode=r.statusCode===200?0:1}).on('error',()=>process.exitCode=1)" 2>$null
        $LASTEXITCODE -eq 0
    } 'local Worker'
    Write-Host "PASS local Worker ready, enforcement $enforce"
}
function Start-App([bool]$tamper) {
    $arguments = @('-NoProfile','-ExecutionPolicy','Bypass','-File',('"' + (Join-Path $PSScriptRoot 'start-attested.ps1') + '"'),
        '-Cloud','local','-Port',$Port,'-DataDirectory',('"' + $data + '"'))
    if ($tamper) { $arguments += '-Tamper' }
    $script:appProcess = Start-Child powershell.exe $arguments $root "app-$tamper"
    Wait-Ready $appProcess {
        try { $null = Invoke-RestMethod "$base/diagnostics" -Headers $headers -TimeoutSec 10; $true } catch { $false }
    } 'attested web host'
    $state = (Invoke-RestMethod "$base/diagnostics" -Headers $headers).buildState
    $expected = if ($tamper) { 'modified' } else { 'development' }
    if ($state -ne $expected) { throw "Expected $expected, diagnostics returned $state" }
    Write-Host "PASS app reports $state"
    $store = Invoke-RestMethod "$base/cloud/store/refresh" -Method Post -Headers $headers
    if ($store.error) { throw "Local signed catalog refresh failed: $($store.error)" }
}
function Test-License($plugin, [bool]$refusal) {
    $terms = (Invoke-RestMethod "$base/cloud/terms" -Headers $headers).version
    $body = @{ nonCommercial = $true; termsVersion = $terms } | ConvertTo-Json
    try {
        $result = Invoke-RestMethod "$base/cloud/store/$plugin/free-license" -Method Post -Headers $headers -ContentType application/json -Body $body
    } catch {
        $detail = $_.ErrorDetails.Message
        if (!$detail -and $_.Exception.Response) {
            $reader = New-Object IO.StreamReader($_.Exception.Response.GetResponseStream())
            try { $detail = $reader.ReadToEnd() } finally { $reader.Dispose() }
        }
        if ($refusal -and $detail -match 'official-build-required') {
            Write-Host "PASS $plugin refused with official-build-required"
            return
        }
        throw "Licence request for $plugin failed: $detail"
    }
    if ($refusal -or $result.edition -ne 'Personal' -or !$result.licenseId) { throw "Unexpected licence outcome for $plugin" }
    Write-Host "PASS $plugin issued Personal licence"
}

$variables = @('CONTEXTINDEX_ADMIN_PASSWORD','ContextIndex__DataProtection__CertificatePath','ContextIndex__DataProtection__CertificatePassword','REQUIRE_BUILD_ATTESTATION','DevelopmentCloudRelayPort','Logging__EventLog__LogLevel__Default','CONTEXTINDEX_LOCAL_TEST_VERSION','CONTEXTINDEX_LOCAL_STATE')
$saved = @{}
foreach ($name in $variables) { $saved[$name] = [Environment]::GetEnvironmentVariable($name) }
try {
    foreach ($portNumber in @(8790,8791,$Port)) {
        if ([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port -contains $portNumber) {
            throw "Port $portNumber is already in use"
        }
    }
    $env:REQUIRE_BUILD_ATTESTATION = 'false'
    $env:Logging__EventLog__LogLevel__Default = 'None'
    $env:CONTEXTINDEX_ADMIN_PASSWORD = 'Aa1!' + [guid]::NewGuid().ToString('N')
    # Wrap the temporary RSA key and PFX with a per-run password held only in memory.
    $env:ContextIndex__DataProtection__CertificatePath = Join-Path $work 'data-protection.pfx'
    $env:ContextIndex__DataProtection__CertificatePassword = [guid]::NewGuid().ToString('N')
    $wrappedKey = Join-Path $work 'wrapped-key.pem'
    $publicCert = Join-Path $work 'public.pem'
    $pass = 'env:ContextIndex__DataProtection__CertificatePassword'
    try {
        & openssl req -newkey rsa:2048 -x509 -batch -subj '/CN=ContextIndex local E2E' -days 1 -passout $pass -keyout $wrappedKey -out $publicCert -quiet
        if ($LASTEXITCODE) { throw 'Could not generate isolated Data Protection certificate' }
        & openssl pkcs12 -export -inkey $wrappedKey -in $publicCert -passin $pass -passout $pass -out $env:ContextIndex__DataProtection__CertificatePath
        if ($LASTEXITCODE) { throw 'Could not export isolated Data Protection certificate' }
    } finally {
        if (Test-Path -LiteralPath $wrappedKey) { Remove-Item -LiteralPath $wrappedKey }
    }
    dotnet build (Join-Path $root 'src/ContextIndex.Cli') -c Release -f net11.0 -m:4 -v:q | Out-Host
    if ($LASTEXITCODE) { throw 'CLI build failed' }
    dotnet $cli setup-admin attest --data $data --email owner@contextindex.test | Out-Null
    if ($LASTEXITCODE) { throw 'Local admin setup failed' }
    $key = dotnet $cli api-keys create --data $data --name e2e --user attest --scope admin --expires-in-days 1 --json
    if ($LASTEXITCODE) { throw 'Local API key creation failed' }
    $headers = @{ 'X-Api-Key' = ($key | ConvertFrom-Json).secret; 'X-Requested-With' = 'ContextIndex' }
    $version = dotnet $cli --version
    if ($LASTEXITCODE) { throw 'Could not determine the app catalog version' }
    $env:CONTEXTINDEX_LOCAL_TEST_VERSION = $version.Trim().Split('+')[0]
    $env:CONTEXTINDEX_LOCAL_STATE = Join-Path $work 'worker'
    Start-Cloud $true
    $portFile = Join-Path $work 'relay.port'
    $relayProcess = Start-Child node @('scripts/dev/local-cloud-relay.mjs',('"' + $portFile + '"')) $root 'relay'
    Wait-Ready $relayProcess { Test-Path -LiteralPath $portFile } 'pinned local TLS relay'
    $env:DevelopmentCloudRelayPort = [IO.File]::ReadAllText($portFile)
    Start-App $false
    Test-License 'contextindex.dark-mode' $false
    Stop-Child $appProcess
    Start-App $true
    Test-License 'contextindex.dark-mode' $true
    Test-License 'sample-proto' $false
    Stop-Child $cloudProcess
    Start-Cloud $false
    Test-License 'contextindex.dark-mode' $false
    Test-License 'sample-proto' $false
} catch {
    Write-Host "FAIL $($_.Exception.Message) $($_.ErrorDetails.Message)"
    throw
} finally {
    Stop-Child $appProcess
    Stop-Child $relayProcess
    Stop-Child $cloudProcess
    foreach ($name in $variables) { [Environment]::SetEnvironmentVariable($name, $saved[$name]) }
    $cert = Join-Path $work 'data-protection.pfx'
    if (Test-Path -LiteralPath $cert) { Remove-Item -LiteralPath $cert }
}
