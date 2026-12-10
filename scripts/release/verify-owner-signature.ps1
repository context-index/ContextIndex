# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
<#
.SYNOPSIS
  Verifies the owner's signature of a release's SHA256SUMS.txt (SHA256SUMS.txt.sig); twin of verify-owner-signature.sh.
.DESCRIPTION
  After a release is published, the owner signs its SHA256SUMS.txt offline with the release signing key (ECDSA P-256 over SHA-256,
  DER encoded signature). The release pipeline never has that key. The public key is keys/release-signing.pem; its SPKI SHA-256 is
  pinned below, so a changed key file is refused. Runs in Windows PowerShell 5.1 and PowerShell 7 with .NET only (no openssl).
  Then check the files themselves (docs: installation/verify-download).
.EXAMPLE
  .\verify-owner-signature.ps1 .\SHA256SUMS.txt
.EXAMPLE
  .\verify-owner-signature.ps1 -Sums .\SHA256SUMS.txt -Key .\release-signing.pem
#>
[CmdletBinding()]
param(
    [string]$Sums = 'SHA256SUMS.txt',
    [string]$Signature,
    [string]$Key = (Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'keys/release-signing.pem'),
    [ValidatePattern('^[0-9a-f]{64}$')][string]$Fingerprint = '8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40'
)
$ErrorActionPreference = 'Stop'
function Stop-Verify([string]$Message) { [Console]::Error.WriteLine("error: $Message"); exit 1 }
if (!$Signature) { $Signature = "$Sums.sig" }
foreach ($f in $Sums, $Signature, $Key) { if (!(Test-Path -LiteralPath $f -PathType Leaf)) { Stop-Verify "missing file: $f" } }
$Sums = (Resolve-Path -LiteralPath $Sums).Path; $Signature = (Resolve-Path -LiteralPath $Signature).Path; $Key = (Resolve-Path -LiteralPath $Key).Path

# The public key: PEM "PUBLIC KEY" (SubjectPublicKeyInfo) of a P-256 key = fixed 26-byte prefix + uncompressed point 04 || X || Y.
$pem = [IO.File]::ReadAllText($Key)
$match = [regex]::Match($pem, '-----BEGIN PUBLIC KEY-----([A-Za-z0-9+/=\s]+)-----END PUBLIC KEY-----')
if (!$match.Success) { Stop-Verify "not a PEM public key: $Key" }
$spki = [Convert]::FromBase64String(($match.Groups[1].Value -replace '\s', ''))
$sha = [System.Security.Cryptography.SHA256]::Create()
try {
    $actual = -join ($sha.ComputeHash($spki) | ForEach-Object { $_.ToString('x2') })
    $data = [IO.File]::ReadAllBytes($Sums)
} finally { $sha.Dispose() }
if ($actual -ne $Fingerprint) { Stop-Verify "the public key $Key has the fingerprint $actual, expected $Fingerprint" }
$prefix = '3059301306072a8648ce3d020106082a8648ce3d030107034200'
$head = -join ($spki[0..25] | ForEach-Object { $_.ToString('x2') })
if ($spki.Length -ne 91 -or $head -ne $prefix -or $spki[26] -ne 4) { Stop-Verify "not an ECDSA P-256 public key: $Key" }

# The signature: DER SEQUENCE { INTEGER r, INTEGER s } -> r || s, 32 bytes each (.NET Framework verifies only that form).
function ConvertFrom-DerSignature([byte[]]$Der) {
    if ($Der.Length -lt 8 -or $Der[0] -ne 0x30 -or $Der[1] -ne $Der.Length - 2) { return $null }
    $raw = New-Object byte[] 64
    $offset = 2
    foreach ($part in 0, 1) {
        if ($Der[$offset] -ne 0x02) { return $null }
        $length = $Der[$offset + 1]
        $start = $offset + 2
        if ($length -lt 1 -or $start + $length -gt $Der.Length) { return $null }
        $value = $Der[$start..($start + $length - 1)]
        while ($value.Length -gt 32 -and $value[0] -eq 0) { $value = $value[1..($value.Length - 1)] }
        if ($value.Length -gt 32) { return $null }
        [Array]::Copy([byte[]]$value, 0, $raw, $part * 32 + 32 - $value.Length, $value.Length)
        $offset = $start + $length
    }
    if ($offset -ne $Der.Length) { return $null }
    return ,$raw
}
$raw = ConvertFrom-DerSignature ([IO.File]::ReadAllBytes($Signature))
if ($null -eq $raw) { Stop-Verify "BAD SIGNATURE: $Signature is not a DER ECDSA signature" }

$parameters = New-Object System.Security.Cryptography.ECParameters
$parameters.Curve = [System.Security.Cryptography.ECCurve]::CreateFromValue('1.2.840.10045.3.1.7')
$point = New-Object System.Security.Cryptography.ECPoint
$point.X = [byte[]]$spki[27..58]
$point.Y = [byte[]]$spki[59..90]
$parameters.Q = $point
$ecdsa = [System.Security.Cryptography.ECDsa]::Create($parameters)
try { $ok = $ecdsa.VerifyData($data, $raw, [System.Security.Cryptography.HashAlgorithmName]::SHA256) } finally { $ecdsa.Dispose() }
if (!$ok) { Stop-Verify "BAD SIGNATURE: $Signature is not the owner's signature of $Sums - do not use the files it lists" }
"owner signature OK: $Sums (release signing key, SPKI SHA-256 $actual)"
