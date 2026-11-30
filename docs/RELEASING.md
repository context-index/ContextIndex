This note moved to the documentation: [Contributing and releases](../docs-site/docs/developer-guide/contributing.md) (`/docs/developer-guide/contributing` on the documentation site).

## Official build attestations

Before publishing, provision the protected release secret `CONTEXTINDEX_BUILD_ATTESTATION_KEY` with the PKCS#8 PEM of the production P-256 build key. Embed its public Base64 DER SPKI in `HostBuildState.ProductionVerifier`. The owner plugin publisher uses a separate key. Configure its public SPKI in the GitHub Actions variable `CONTEXTINDEX_PLUGIN_PUBLISHER_PUBLIC_KEY` (MSBuild property `ContextIndexOfficialPluginPublisherKey`). Keep both private keys outside the repository. Give the cloud coordinator the production public build key.

The archive build signs each final web and CLI publish directory before packing. Service installations use those same files. Publishing the Docker image signs both directories with a BuildKit secret mount. Without the secret, builds produce no attestation and the release host reports `modified`. The coordinator should verify an extracted archive and a running image before distribution.

The wire format and host inventory are specified in [Build attestations](LICENSE-SERVICE.md#build-attestations).
