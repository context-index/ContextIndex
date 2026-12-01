<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
This note moved to the documentation: [Contributing and releases](../docs-site/docs/developer-guide/contributing.md) (`/docs/developer-guide/contributing` on the documentation site).

## Official build attestations

The archive build signs each final web and CLI publish directory before packing. Service installations use those same files. Publishing the Docker image signs both directories with a BuildKit secret mount. Without the secret, builds produce no attestation and the release host reports `modified`. The coordinator should verify an extracted archive and a running image before distribution.

The wire format and host inventory are specified in [Build attestations](LICENSE-SERVICE.md#build-attestations).
