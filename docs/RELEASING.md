<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
This note moved to the documentation: [Contributing and releases](../docs-site/docs/developer-guide/contributing.md) (`/docs/developer-guide/contributing` on the documentation site).

## Official build attestations

The archive build signs each final web and CLI publish directory before packing. Service installations use those same files. Publishing the Docker image signs both directories with a BuildKit secret mount. Without the secret, builds produce no attestation and the release host reports `modified`. The coordinator should verify an extracted archive and a running image before distribution.

The wire format and host inventory are specified in [Build attestations](LICENSE-SERVICE.md#build-attestations).

## First beta release checklist

1. Confirm the reviewed commit on `main` has a dated `[0.9.0-beta.1]` section. Review the output of `scripts/release/changelog-notes.sh 0.9.0-beta.1`. Keep `ContextIndexVersionPrefix` at `0.9.0`.
2. Run **Release pipeline** from `main` on that commit with action `prerelease`, version `0.9.0-beta.1` and **Dry run** selected. Check the native archives, CLI packages, container tests, SBOMs and signed checksums. The hosted test records the checksum signature in the public Sigstore transparency log.
3. For publication, confirm the protected prerelease environment has the official signing key and the production licensing service trusts its public key. Run the workflow against the same commit with **Dry run** cleared and publishing enabled. Approve the protected stage. The workflow creates tag `v0.9.0-beta.1` on the tested commit.
4. Download the release assets and follow [Verify a download](VERIFY-DOWNLOAD.md) to check the checksums, signature and provenance. Extract the archive and start its web host. Confirm the build state in administrator diagnostics is `official` for the downloaded host and the published image by digest before enabling `REQUIRE_BUILD_ATTESTATION=true` on the production licensing service.
