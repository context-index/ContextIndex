<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
This note moved to the documentation: [Contributing and releases](../docs-site/docs/developer-guide/contributing.md) (`/docs/developer-guide/contributing` on the documentation site).

## Official build attestations

The archive build signs each final web and CLI publish directory before packing. Service installations use those same files. Publishing the Docker image signs both directories with a BuildKit secret mount. Without the secret, builds produce no attestation and the release host reports `modified`. The coordinator should verify an extracted archive and a running image before distribution.

The envelope is a signed ECDSA P-256 document (`BuildAttestation`) over the build id, version, Git commit, the hashes of the shipped assemblies and the inventory hash of every checked file, which the host recomputes before it forwards the envelope.

## First beta release checklist

1. Confirm the reviewed commit on `main` has a dated `[0.9.0-beta.1]` section. Review the output of `scripts/release/changelog-notes.sh 0.9.0-beta.1`. Keep `ContextIndexVersionPrefix` at `0.9.0`.
2. Run **Release pipeline** from `main` on that commit with action `prerelease`, version `0.9.0-beta.1` and **Dry run** selected. Check the native archives, installer packages (MSI, pkg, deb, RPM), CLI packages, container tests, SBOMs and signed checksums. The hosted test records the checksum signature in the public Sigstore transparency log.
3. For publication, confirm the protected prerelease environment has the official signing key and the production licensing service trusts its public key. Run the workflow against the same commit with **Dry run** cleared and publishing enabled. Approve the protected stage. The workflow creates tag `v0.9.0-beta.1` on the tested commit.
4. Download the release assets and follow [Verify a download](VERIFY-DOWNLOAD.md) to check the checksums, signature and provenance. Extract the archive and start its web host. Confirm the build state in administrator diagnostics is `official` for the downloaded host and the published image by digest before enabling `REQUIRE_BUILD_ATTESTATION=true` on the production licensing service.
5. After the release is published, the owner signs its `SHA256SUMS.txt` offline with the release signing key (ECDSA P-256; public key `keys/release-signing.pem`) and attaches `SHA256SUMS.txt.sig` to the release. The workflow never needs or receives this private key. Check the uploaded signature with `scripts/release/verify-owner-signature.sh SHA256SUMS.txt` (or the `.ps1` twin) before announcing the release.

## Verified compatibility of first-party plugins

First-party plugins are released with every ContextIndex version under that same version, but a host update does not force a plugin update: a plugin runs while the plugin API it needs is present. Before a version is published, verify the previous first-party plugin versions (at least N-1 and N-2) against the new host and record the result in the signed catalog:

1. Put the `.cipkg` packages of the previous versions into one folder and the first-party public key into a file.
2. Run `scripts/release/verify-plugin-compatibility.sh <packages-dir> <public-key-file> <results.json> [<catalog index.json> <publisher>]` on the release commit. It runs `FirstPartyPluginSmokeTests` (install, approve with every declared permission, load) and writes the verification file (format `contextindex-plugin-verification`).
3. With a catalog index and `CONTEXTINDEX_CATALOG_SIGNING_KEY` set, the script adds the new host version to `versions[].verifiedHosts` of every passed version (`ContextIndex.ReleaseTool verified-hosts`) and writes `index.json.sig` again (`ContextIndex.ReleaseTool sign-catalog`). For the cloud catalog, hand the verification file to the cloud's catalog publisher, which merges the same field and signs with the cloud key.

The previous packages live outside this repository, so the public release workflow does not run this step; the owner runs it before the catalog is published. A version that fails keeps its verified hosts and shows as untested. To block a version, set its `status` to `revoked` or `withdrawn`, or raise the plugin's `minimumVersion`; ContextIndex trusts these fields only from a catalog whose signature verifies.
