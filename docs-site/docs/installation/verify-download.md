---
title: "Verify a download"
description: "Check that a ContextIndex download is exactly the file the release pipeline built: the SHA-256 checksum, the keyless signature of SHA256SUMS.txt, build provenance, the Docker image signature, and the SmartScreen and Gatekeeper warnings."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Every ContextIndex release on [GitHub](https://github.com/context-index/ContextIndex/releases) comes with what you need to check that a
file is exactly the one the project's release pipeline built:

| File / check | What it proves |
|---|---|
| `SHA256SUMS.txt` | The SHA-256 checksum of every file of the release (archives, installer packages `.msi`, `.pkg`, `.deb` and `.rpm`, `.nupkg` packages, SBOMs). |
| `SHA256SUMS.txt.sigstore.json` | A keyless [Sigstore](https://www.sigstore.dev/) signature of `SHA256SUMS.txt`, made by the release pipeline of `context-index/ContextIndex`. |
| `SHA256SUMS.txt.sig` | The owner's own signature of `SHA256SUMS.txt` with the project's release signing key, added offline after the release is published. The release pipeline never has this key. |
| Build provenance (`gh attestation verify`) | Which repository, workflow and commit built each file. |
| Container image signature (`cosign verify`) | The image `ghcr.io/context-index/contextindex` was pushed and signed by the same pipeline, by digest. |

ContextIndex programs are **not signed with a paid code-signing certificate** (no Windows Authenticode signature, no Apple Developer ID
or notarization). That is a deliberate choice for a free product; the program works the same either way. The visible effect is a
warning from Windows SmartScreen or macOS Gatekeeper the first time you start a program from a downloaded archive
([below](#windows-smartscreen)). The checks on this page replace the trust a certificate would give you.

The commands use version `0.9.0` as an example; use the version you downloaded.

## 1. Download from the release page only {#download}

Download the files from `https://github.com/context-index/ContextIndex/releases`, together with `SHA256SUMS.txt` (and, for step 3,
`SHA256SUMS.txt.sigstore.json`), into one folder. Do not use copies from other sites or mirrors.

## 2. Check the checksum {#checksum}

The checksum shows that the file was not changed or damaged after the release was built. `SHA256SUMS.txt` has one line per file:
`<sha256>  <file name>`.

**Windows** (PowerShell 5.1 or 7), in the download folder:

```powershell
Get-Content .\SHA256SUMS.txt | ForEach-Object {
    $hash, $name = $_ -split '  ', 2
    if (Test-Path -LiteralPath $name) {
        $actual = (Get-FileHash -LiteralPath $name -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -eq $hash) { "OK        $name" } else { "MISMATCH  $name  - do not use this file" }
    }
}
```

Only one file:

```powershell
Get-FileHash .\contextindex-0.9.0-win-x64.zip -Algorithm SHA256   # compare with the line of that file in SHA256SUMS.txt
```

**macOS** (Terminal), in the download folder:

```bash
grep '  contextindex-0.9.0-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-0.9.0-osx-arm64.tar.gz: OK
```

**Linux**, in the download folder (checks every downloaded file and skips the ones you did not download):

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-0.9.0-linux-x64.tar.gz: OK
```

Anything other than `OK` (or `MISMATCH` in PowerShell) means: delete the file and download it again from the release page. If it still
does not match, do not use it and [report it](../developer-guide/contributing#reporting-vulnerabilities).

## 3. Check the signature of SHA256SUMS.txt (recommended) {#signature}

A checksum alone only proves that the file matches `SHA256SUMS.txt`. The signature proves that `SHA256SUMS.txt` itself was made by the
release pipeline of the repository, so together they cover every file of the release. The signature is *keyless*: it was made with a
short-lived certificate issued to the GitHub Actions workflow run, and it is recorded in Sigstore's public transparency log
([Rekor](https://search.sigstore.dev/)). There is no project key you need to download or trust.

Install [cosign](https://docs.sigstore.dev/cosign/system_config/installation/) 3.0 or newer (for example `brew install cosign`, or the
binary for your platform from the [cosign releases](https://github.com/sigstore/cosign/releases)), then, in the download folder:

```bash
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json \
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
# Verified OK
```

Windows PowerShell:

```powershell
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json `
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' `
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

What the identity means: only the workflow `.github/workflows/release.yml` of the repository `context-index/ContextIndex`, started from
`main`, from a maintenance branch `release/X.Y` or by a prerelease tag `vX.Y.Z-…`, signed by GitHub Actions (the OIDC issuer). A
signature from any other repository, fork, workflow or branch fails. Then run [step 2](#checksum): a file that matches a correctly
signed `SHA256SUMS.txt` is the file the pipeline built.

Optional, with the [GitHub CLI](https://cli.github.com/): the build provenance names the repository, the workflow and the exact commit:

```bash
gh attestation verify contextindex-0.9.0-linux-x64.tar.gz --repo context-index/ContextIndex
```

## 4. Check the owner's signature {#owner-signature}

Step 3 proves which pipeline built the release. In addition, the project owner signs `SHA256SUMS.txt` of every official release
offline with the project's own release signing key, after the release is published. The release pipeline never has this key, so this
signature still holds if the pipeline or a GitHub account were misused. Download `SHA256SUMS.txt.sig` from the release page into the
same folder. If a release has no `SHA256SUMS.txt.sig` yet, the owner has not signed it yet: check again later and rely on steps 2 and 3
meanwhile.

The public key (ECDSA P-256) is also in the repository as [`keys/release-signing.pem`](https://github.com/context-index/ContextIndex/blob/main/keys/release-signing.pem). Save it as
`release-signing.pem`:

```text
-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjfqGYChp+AyFZyQQQSelBZzZnffs
ftAYlAurTDpGVdFdrriDUV+aCvSPig/zlZK6/Yi8QhPnziqjeRIPn8/1Dw==
-----END PUBLIC KEY-----
```

Its fingerprint (SHA-256 of the key) must be `8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40`. Compare it with a second source (this page and the repository) before you trust the key.

**Linux and macOS** (OpenSSL or LibreSSL), in the download folder:

```bash
openssl pkey -pubin -in release-signing.pem -outform DER | shasum -a 256
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40  -
openssl dgst -sha256 -verify release-signing.pem -signature SHA256SUMS.txt.sig SHA256SUMS.txt
# Verified OK
```

**Windows** (PowerShell 7), in the download folder:

```powershell
$key = [Security.Cryptography.ECDsa]::Create()
$key.ImportFromPem((Get-Content .\release-signing.pem -Raw))
-join ([Security.Cryptography.SHA256]::HashData($key.ExportSubjectPublicKeyInfo()) | ForEach-Object { $_.ToString('x2') })
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40
$key.VerifyData([IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt"), [IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt.sig"), 'SHA256', 'Rfc3279DerSequence')
# True
```

In a clone of the repository, `scripts/release/verify-owner-signature.sh` (Linux, macOS) and `scripts/release/verify-owner-signature.ps1`
(Windows PowerShell 5.1 and 7) do both checks with the key of the repository, for example `scripts/release/verify-owner-signature.sh ~/Downloads/SHA256SUMS.txt`.

`Verification failure` (or `False`) means: do not use the files listed in `SHA256SUMS.txt`, and
[report it](../developer-guide/contributing#reporting-vulnerabilities). The format, for other tools: ECDSA P-256 over the SHA-256 of
`SHA256SUMS.txt`, DER encoded.

## Windows SmartScreen {#windows-smartscreen}

When you start `web\ContextIndex.Web.exe` or `cli\contextindex.exe` from the Windows archive for the first time, Windows may show:

> **Windows protected your PC**
> Microsoft Defender SmartScreen prevented an unrecognized app from starting. Running this app might put your PC at risk.
> App: ContextIndex.Web.exe · Publisher: Unknown publisher

This happens because the program has no Authenticode signature and is new to SmartScreen; it is not a malware finding. Continue only
if you downloaded the archive from the release page **and** its checksum (and ideally the signature) checked out:

- click **More info**, then **Run anyway** (once per program and version), or
- better, before extracting: right-click the `.zip` → **Properties** → check **Unblock** → **OK** (PowerShell:
  `Unblock-File .\contextindex-0.9.0-win-x64.zip`). The extracted files then carry no "downloaded from the internet" mark and
  SmartScreen does not ask for each program.

With **Smart App Control** turned on (Windows 11), unsigned programs can be blocked without a *Run anyway* button. Use the
[.NET tool](#net-tool) or the [Docker image](#docker-image) instead; switching Smart App Control off is a system-wide decision that is
not recommended just for ContextIndex.

## macOS Gatekeeper {#macos-gatekeeper}

The programs of the `osx-arm64` archive are signed ad hoc (as Apple Silicon requires) but not notarized by Apple. When a browser
downloaded the archive, macOS marks it as quarantined, and starting `web/ContextIndex.Web` or `cli/contextindex` shows a message like:

> **"contextindex" Not Opened** - Apple could not verify "contextindex" is free of malware that may harm your Mac or compromise your
> privacy. (Older versions: *"contextindex" cannot be opened because the developer cannot be verified.*)

Continue only after the checksum (and ideally the signature) checked out. Remove the quarantine mark from the extracted folder once:

```bash
xattr -dr com.apple.quarantine ~/Applications/contextindex-0.9.0-osx-arm64
```

Alternatively, after the first blocked start: **System Settings → Privacy & Security → Open Anyway** (macOS 15 and later; on older
versions right-click the program → **Open**). The archive contains many native libraries, so the `xattr` command is the practical way.
Files downloaded with `curl` or `gh release download` are not quarantined. More on macOS: [macOS](./macos#gatekeeper-and-quarantine).

## Linux {#linux}

Nothing is shown; the system does not check signatures. Verify the checksum (and the signature) anyway before you extract the archive.

## .NET tool {#net-tool}

The CLI as a .NET tool (`ContextIndex.Cli*.nupkg`, [CLI installation](../cli/index.md#net-tool)) is not checked by SmartScreen or
Gatekeeper and shows no warning: it runs through `dotnet` (no unsigned executable of its own), and the packages are not NuGet-signed.
Verify the `.nupkg` files you downloaded with [step 2](#checksum) and [step 3](#signature) (they are listed in `SHA256SUMS.txt`), then
install **only** from that folder:

```bash
dotnet tool install -g ContextIndex.Cli --version 0.9.0 --source ./contextindex-0.9.0
```

`--source <folder>` makes sure no package of the same name comes from another feed; the packages are not published on nuget.org.

## Docker image {#docker-image}

The image `ghcr.io/context-index/contextindex` is signed by digest (the release notes name the tag and the digest). Docker itself shows
no warning and does not check the signature, so verify it before you use a new version:

```bash
cosign verify ghcr.io/context-index/contextindex@sha256:<digest from the release notes> \
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify oci://ghcr.io/context-index/contextindex:0.9.0 --repo context-index/ContextIndex   # optional: build provenance
```

After `docker compose … pull`, check that the tag you run resolves to the verified digest:

```bash
docker image inspect --format '{{index .RepoDigests 0}}' ghcr.io/context-index/contextindex:0.9.0
```

## Rollout in organizations {#enterprise}

Without a code-signing certificate there is no publisher to allow, so managed devices allow ContextIndex by hash or by source:

- **Verify once, centrally.** An administrator runs steps 2 to 4 on a staging machine and puts the verified files on an internal share or
  artifact repository. Devices install only from there; most software distribution tools can require the SHA-256 from `SHA256SUMS.txt`.
- **Windows.** Allow the verified files by hash, not by publisher: a file hash indicator (Allow) in Microsoft Defender for Endpoint, or
  a hash rule in App Control for Business (WDAC) or AppLocker. Every version has new hashes, so update the rules with each release.
  Files copied from an internal share or installed from the `.msi` by Intune or Configuration Manager carry no "downloaded from the
  internet" mark, so SmartScreen does not ask. Smart App Control has no exceptions per program; managed devices usually use App Control
  for Business instead.
- **macOS.** Files that your device management copies or installs are not quarantined, so Gatekeeper does not ask. When users download
  the archive themselves, they remove the quarantine mark after the checks ([above](#macos-gatekeeper)).
- **Docker and Kubernetes.** Run the image by its verified digest (`image@sha256:…`), not by tag. An admission policy (for example the
  Sigstore policy-controller or Kyverno) can require the keyless signature with the identity of [step 3](#signature).
- **Networks without internet access.** Copy `SHA256SUMS.txt`, `SHA256SUMS.txt.sig` and the public key with the files: steps 2 and 4 work
  offline.

## What the checks do not tell you {#limits}

They prove that a file or image is unchanged and was built by the release pipeline of `context-index/ContextIndex` from a commit of
the repository. They are not a security review of the code. How releases are built and approved:
[Contributing and releases](../developer-guide/contributing#checksums-and-signatures).

## Related pages {#related-pages}

- [Installation](./index.md): the files of a release.
- [Windows](./windows), [Linux](./linux), [macOS](./macos), [Docker](./docker).
- [Updates](../administration/updates): the built-in download verifies the checksum, but not the signature.
