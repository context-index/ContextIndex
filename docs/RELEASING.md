This note moved to the documentation: [Contributing and releases](../docs-site/docs/developer-guide/contributing.md) (`/docs/developer-guide/contributing` on the documentation site).

## Official build attestations

The archive build signs each final web and CLI publish directory before packing. Service installations use those same files. Publishing the Docker image signs both directories with a BuildKit secret mount. Without the secret, builds produce no attestation and the release host reports `modified`. The coordinator should verify an extracted archive and a running image before distribution.

The wire format and host inventory are specified in [Build attestations](LICENSE-SERVICE.md#build-attestations).
