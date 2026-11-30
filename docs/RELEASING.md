This note moved to the documentation: [Contributing and releases](../website/docs/developer-guide/contributing.md) (`/docs/developer-guide/contributing` on the documentation site).

## Official build attestations

Before publishing, provision the protected release secret `CONTEXTINDEX_BUILD_ATTESTATION_KEY` with the PKCS#8 PEM of the production P-256 build key. Embed its public Base64 DER SPKI in `HostBuildState.ProductionVerifier`. The owner plugin publisher uses a separate key. Configure its public SPKI in the GitHub Actions variable `CONTEXTINDEX_PLUGIN_PUBLISHER_PUBLIC_KEY` (MSBuild property `ContextIndexOfficialPluginPublisherKey`). Keep both private keys outside the repository. Give the cloud coordinator the production public build key.

The archive build signs each final web and CLI publish directory before packing. Service installations use those same files. Publishing the Docker image signs both directories with a BuildKit secret mount. Without the secret, builds produce no attestation and the release host reports `modified`. The coordinator should verify an extracted archive and a running image before distribution.

The JSON identity contains `buildId`, `version`, `commit` and `signature`. The id is SHA-256 over the canonical build time and sorted inventory. The signature is ECDSA P-256/SHA-256 in IEEE P1363 format over the UTF-8 compact JSON array `["contextindex-build/1",buildId,version,commit]` (System.Text.Json default escaping). Cloud free-licence, trial and purchase requests carry the identity as `buildAttestation`. Licence retrieval and seat activation preserve their existing request bodies and send the identity as Base64 JSON in `ContextIndex-Build-Attestation`. A locally modified installation sends no verified identity.

### Exercise the policy on Windows

From the repository root, start the development host:

```powershell
.\scripts\dev\start-attested.ps1 -Port 5184 -Cloud off
```

In Administration → Plugins, upload and approve the owner's DEV-signed Dark Mode package for this exact host version (for the current development version, `D:/ContextIndex-dev-keys/site/0.9.0-dev/contextindex.dark-mode-0.9.0-dev.cipkg`). Upload and approve `artifacts/official-builds/any.cipkg` as well. Diagnostics reports a development build with an intact DEV signature. Both plugins load. Stop the host with Ctrl+C and start it with the same port and cloud choice:

```powershell
.\scripts\dev\start-attested.ps1 -Port 5184 -Cloud off -Tamper
```

The script changes one byte in the published core assembly after signing and reuses the data directory. Diagnostics now reports a modified build. Dark Mode remains installed and inactive. The signed Protocol Buffers sample declares `any` and stays active. Start again without `-Tamper` to restore the intact build. Keys are created once under `D:/ContextIndex-dev-keys/build-attestation` and `D:/ContextIndex-dev-keys/publisher`. The script prints their public SPKIs and fingerprints.

For Aspire, run `dotnet run --project src/ContextIndex.AppHost -- --DevelopmentCloud staging`. For a direct source start, run `dotnet run --project src/ContextIndex.Web -- --DevelopmentCloud staging`. Both accept `off`, `local`, `dev` or `staging`. The configuration reference lists the public key locations.
