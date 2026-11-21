# Plugins

Plugins extend ContextIndex with additional **content analyzers** (languages, documentation formats), **corpus analyzers**
(whole-folder analysis like Roslyn), **diagram parsers**, **fragment analyzers** (fenced code blocks), **source connectors**
and **embedding providers**. The built-in analyzers use exactly the same contracts. Since plugin API 1.1, **model-placement** plugins
decide where local chat models run (a layer split across GPUs, replicas on several GPUs); see
[PLUGIN-SDK.md](PLUGIN-SDK.md#model-placement-plugin-api-11) and [CHAT.md](CHAT.md#several-gpus-placement-plugins).

A corpus analyzer may additionally implement `IIncrementalCorpusAnalyzer`: it then receives the change set (changed paths,
previous content of changed/removed files) and the state it returned last time, and returns analyses only for the files it
re-analyzed; without a valid state it must analyze everything. An embedding provider that parallelizes internally can raise
`IEmbeddingProvider.PreferredBatchSize` (default 16) to receive more passages per call.

## Security model

Plugins run in-process with the permissions of ContextIndex: they can read every file and secret ContextIndex can read and
reach the network and the database. Therefore nothing is loaded unless **both** of these hold:

1. **The deployment enables plugin loading**: `ContextIndex:Plugins:Enabled = true` (appsettings.json or the environment variable
   `ContextIndex__Plugins__Enabled=true`), followed by a restart. This master switch is deliberately *not* available in the UI or
   the API: it keeps the decision "may this instance run third-party code at all?" with whoever operates the server, so a hijacked
   administrator session cannot turn plugin execution on. With loading disabled, *Administration → Plugins* lists discovered
   plugins as **Blocked by configuration** and explains how to enable it.
2. **An administrator approves the exact plugin package**, either
   - in the UI (*Administration → Plugins → Approve*) or through `POST /api/v1/admin/plugins/approvals`; the approval is stored
     in ContextIndex's database (table `ci_plugin_approvals`: plugin id, name, version, path relative to the plugins directory,
     SHA-256 of the main assembly, SHA-256 and size of every dependency file, a manifest hash over the whole package, who approved
     it, when, and an optional note), or
   - in the configuration: `ContextIndex:Plugins:ApprovedSha256` lists the SHA-256 of the plugin assembly and of each shipped
     dependency (assemblies the host already provides are shared and need no approval). These approvals are shown as
     **Approved by configuration** and are read-only in the UI; change the configuration and restart to revoke them.

Approvals are bound to hashes, not to file names. A database approval covers the main assembly and every file of the package
(`.dll`, `.so`, `.dylib`, `.pdb`, every `.json` - including `*.deps.json`, `*.runtimeconfig.json` and the manifest
`contextindex-plugin.json` -, `.xml`, `.txt`, `.md`, `LICENSE`, `NOTICE`, the publisher `signature` and marker files in the plugin's
folder; folders whose name starts with a dot are never part of a package): if any of them changes, a file is added or removed, the plugin is shown as
**Changed since approval – re-approve** and is not loaded (a version that was already loaded from the verified bytes stays active until
it is revoked or ContextIndex restarts). Re-approving replaces the earlier approval of that file.

No plugin code runs before approval: discovery reads the files and parses the assembly metadata with `System.Reflection.Metadata`
(assembly name and version, the public `IContextIndexPlugin` types and the string constants their `Id`, `DisplayName` and
`Version` return). A plugin can therefore not approve itself, and the id the administrator confirms is taken from the metadata.

Loading: each file is read once, hashed and loaded from exactly those bytes (`AssemblyLoadContext.LoadFromStream`); the hash is
verified again immediately before loading, so replacing a file after the check has no effect. Dependency assemblies are loaded the
same way and only from inside the plugins directory; native libraries are hash-checked and loaded from a private copy written from the
verified bytes (`<data>/plugin-native/…`), so transitive native dependencies must be resolvable through the plugin. Each plugin is
loaded into its own collectible `AssemblyLoadContext` (only the contract assemblies `ContextIndex.Plugins.Sdk` and `ContextIndex.Core` and
framework assemblies are shared; copies of them shipped with a plugin are ignored). Immediately before loading, every package file is hashed
again and compared with the scan, so a `.deps.json` or manifest changed after the check stops the activation. A manifest, when present, must be
valid and compatible with the host ([PLUGIN-SDK.md](PLUGIN-SDK.md)). The plugin's constructor and `Register` run with a deadline
(`Plugins:RegistrationTimeoutSeconds`, 30 s) so a hanging plugin cannot block startup - its code is not aborted. Load and
registration failures are recorded (status **Failed**) and never prevent ContextIndex from starting. A plugin cannot replace a
built-in analyzer (built-in ids win) or an analyzer of another active plugin.

At runtime, exceptions and timeouts in plugin code become diagnostics; analyzer calls run on the thread pool with a timeout (60 s
per file, 20 min per corpus), so even a synchronously blocking analyzer cannot stall indexing; a plugin that keeps failing is
disabled for the rest of the indexing run (circuit breaker, per run). Regular expressions without an explicit timeout get a 2-second
default match timeout. Plugins must be read-only, deterministic and must not access the network.

Every approval, revocation, load (also at startup, actor `system`), load failure, unload, re-scan and re-index request is written
to the audit log (`plugin.*` actions).

## Plugin packages: install, update and remove without a restart

A plugin package (`.cipkg`) is a ZIP archive with the manifest `contextindex-plugin.json` at its root, the plugin assembly next to it,
its private dependencies (`.dll`, `.deps.json`, `.pdb`, native libraries such as `runtimes/linux-x64/native/libx.so`, satellite
assemblies `de/X.resources.dll`), optional resources (`.json`, `.xml`, `.txt`, `.md`, `LICENSE`, `NOTICE`) and an optional publisher
`signature`. Build one with `contextindex-plugin-dev pack <build-output> --out my.cipkg [--key …]` ([LICENSING.md](LICENSING.md#developer-tooling-contextindex-plugin-dev)).

Install it in one of three ways (all use the same validation, policy and audit):

- *Administration → Plugins → Install or update a plugin*: drop the file on the upload zone or choose it (progress is shown); the
  approval dialog opens right after a successful upload.
- `POST /api/v1/admin/plugins/packages?fileName=my.cipkg` with the file as body (`application/vnd.contextindex.plugin-package`,
  `application/zip` or `application/octet-stream`).
- `contextindex plugins install my.cipkg [--allow-unverified]` on the server (`contextindex plugins list`, `contextindex plugins uninstall <id>`).

**Validation before anything changes.** The upload is streamed to `<plugins>/.staging/` (size limit
`Plugins:MaxPackageSizeMegabytes`, default 64 MB; larger requests are refused with 413) and checked completely: the archive must be
a valid ZIP; entries are rejected for absolute paths, drive letters, `..`/`.` or empty segments, backslashes, colons (alternate data
streams), control and reserved characters, Windows device names (`CON`, `NUL`, `COM1`, … also with extensions), hidden names,
symbolic links, devices and reparse points, duplicates (case-insensitive), file types outside the allow-list, more than 1000
entries, files above 128 MB, more than 512 MB in total, compression ratios above 200:1 and data beyond the declared sizes. The manifest
must be valid and compatible with this host (plugin API version, `host.minVersion`/`maxVersion`), a `files` list in the manifest must
match exactly, and the package must contain exactly one plugin assembly - at its root - whose constant `Id` equals the manifest id.
Then the publisher signature and the package policy are checked (next section). Only a package that passes every check is moved into
`<plugins>/<plugin id>/` with directory renames (an existing version is moved aside first and put back if the move fails), so the
plugins directory never contains a half-written package. Every outcome is audited (`plugin.package.installed`, `…updated`,
`…unchanged`, `…rejected` with the reason, `…uninstalled`).

**Plug and play.** Installing never runs code: the package shows as *Not approved* until an administrator approves its exact hashes.
Approving activates analyzer plugins immediately (no restart). Uploading a **new version** of an active plugin installs the files but
keeps the running version active (status *Update installed – approve to switch*, the running version is shown): updated code never runs
under the old approval. Approving the update swaps the analyzers **atomically**: indexing runs that start afterwards use the new
version, runs in progress finish with the old one, and the old collectible load context is unloaded. If the new version fails to load,
the old version stays active and keeps its approval (`plugin.update-rolled-back`). **Remove** revokes the plugin's approvals,
deactivates it at runtime and deletes its folder; its license and protected data are kept. Plugins contributing source connectors or
embedding providers still take effect (and are removed) with the next restart, as before.

**Unloading.** A load context is released when nothing references the plugin any more. If it stays alive - typically because the
plugin started a thread, a timer or a static event subscription - the page says **Unload pending – restart required to free memory**
and lists the versions; the new version is active regardless. The overview runs a few garbage collections before reporting this.

## Signed packages and trusted publishers

Publishers sign the **content** of a package: the `signature` file (JSON) carries an ECDSA P-256/P-384 signature (IEEE P1363) over a
canonical text with the format, algorithm, key fingerprint, publisher name, plugin id and version, signing time and one
`sha256 path` line per package file (every file except the signature, ordered by path). Adding, removing or changing any file -
including the manifest - invalidates it. Built-in .NET cryptography only (Windows CNG, OpenSSL, Apple Security): no native or
third-party dependency. ECDSA over NIST curves was chosen because it is part of .NET on every supported platform; Ed25519 would need a
third-party library (a new dependency to review, license and update).

Verification states, shown with the publisher and the key fingerprint on every plugin card and in the approval dialog:

| State | Meaning | Install | Approve |
|---|---|---|---|
| **Verified publisher** | signed by a key in the trust store; the name comes from the trust store | allowed | allowed |
| **Unverified publisher** | intact signature of a key that is not trusted (publisher name is self-declared) | only if the policy allows unverified packages | allowed, with a warning |
| **Unsigned – unverified publisher** | no signature file | only if the policy allows unverified packages | allowed, with a warning |
| **Invalid signature** | files or signature modified after signing | always refused | refused |

The **trust store** (*Administration → Plugins → Trusted publishers*, `…/publishers` API) holds publisher public keys: administrators
add a key by pasting it (PEM or Base64 SubjectPublicKeyInfo) **and** the fingerprint the publisher communicated through another channel -
the server computes the fingerprint and refuses the key unless both match (`plugin.publisher-key.added`); removing a key is audited
(`plugin.publisher-key.removed`). Keys can also be trusted by configuration (`Plugins:Signing:TrustedPublisherKeys`, read-only). The
**official key slot** for ContextIndex's own plugins is empty in this repository; an official release build sets it with
`-p:ContextIndexOfficialPluginPublisherKey=<Base64 SubjectPublicKeyInfo>` (public key only; it appears as *Built in*).

The **package policy** decides whether unsigned packages and packages of untrusted publishers may be installed: off by default, switched
by administrators (confirmation, audited as `plugin.package-policy.changed`), and locked off by `Plugins:Signing:RequireTrustedSignature`.
It never replaces the approval: every package still needs one.

## Plugin licenses

Closed-source plugins can enforce licenses with `ContextIndex.Plugins.Licensing` ([LICENSING.md](LICENSING.md)). The host only stores
and hands over what the plugin needs: the license file an administrator uploads on the plugin card (`PUT/DELETE
/api/v1/admin/plugins/licenses/{pluginId}`, audited as `plugin.license.uploaded`/`removed`; the host checks that it is a license for
this plugin), the installation id (shown on the page), an encrypted per-plugin store and the newest recorded timestamps. The plugin
verifies the license and reports its status, which the card shows: state (*Valid*, *Grace period*, *Expired*, *Not yet valid*,
*No license*, *Invalid license*, *Other installation*, *Tampering suspected*, *Refresh required*), licensee, valid until, grace period,
bound installation, features and whether a trusted publisher key signed the file. A plugin without a valid license refuses new work and
keeps its data.

## Approving a plugin

1. Copy the plugin's build output to its own folder: `<data>/plugins/<my-plugin>/` (or `ContextIndex:Plugins:Directory`).
   Only `.dll` files inside the plugins directory are considered; symbolic links and junctions are not followed.
2. Open *Administration → Plugins*. Each discovered plugin shows its status, id, version, path, size, the SHA-256 of the
   assembly (copyable), the package SHA-256, every dependency file with its hash, and – once loaded – the extension points it
   contributes. **Re-scan** reads the directory again.
3. Review the plugin (source, build, hashes) and choose **Approve**. The confirmation dialog shows the hashes, warns that the
   plugin runs with ContextIndex's permissions and requires typing the plugin id. The approval applies only to the hashes shown:
   if a file changed in the meantime, the request is rejected and the plugin must be reviewed again.
4. Choose **Revoke** to withdraw a database approval.

Statuses: **Not approved**, **Changed since approval – re-approve**, **Approved** (approved, not loaded yet: *Re-scan* activates it),
**Active**, **Failed** (with the error), **Restart required**, **Blocked by configuration**.

## What takes effect immediately and what needs a restart

| Plugin contributes | Approve | Revoke |
|---|---|---|
| Content analyzers, corpus analyzers, fragment analyzers, diagram parsers only | Loaded and registered in the running analyzer catalog immediately; the next indexing run uses them. | Removed from the catalog immediately: runs that start afterwards no longer use them, runs in progress finish with the analyzers they started with. The load context is unloaded; its memory is released once those runs have finished. |
| Model-placement strategies | Offered in the per-model *Placement* field immediately; models that use a strategy plan with it at their next load. | Removed immediately: the models that used it load with the automatic placement at their next load, and their card says *Plugin X unavailable*. |
| A source connector or an embedding provider (possibly besides analyzers) | **Restart required**: these are services of the running host, registered at startup. The plugin is loaded once to discover its contributions, unloaded again, and becomes active (including its analyzers) after the next restart. | **Restart required**: the plugin stays active until the next restart, then it is no longer loaded. |

Approvals are read from the database at startup (before services are registered). With several ContextIndex servers sharing one
PostgreSQL database, the other servers pick up an approval or revocation on **Re-scan** or at their next start.

## Re-indexing after a change

Every indexed document records the versions of the analyzers that processed it, so a changed analyzer set is detected by **normal
incremental runs**: files that a new plugin analyzer applies to are re-analyzed even if they did not change, and after a revocation
they are re-analyzed without it (its entities disappear). Plugin diagram parsers and fragment analyzers are part of every document's
fingerprint, so all documents are re-analyzed once when they change. A full rebuild is not required.

Analyzers only see files a folder includes: add the plugin's file extensions (for example `.proto`) to the folder's included
extensions or to the code/documentation extensions in the settings. After approving or revoking, use **Re-index all projects** on the
plugins page (also offered right after the change; `POST /api/v1/admin/plugins/reindex`) or wait for the next scheduled run.

## HTTP API

`GET /api/v1/admin/plugins`, `POST /api/v1/admin/plugins/approvals`, `DELETE /api/v1/admin/plugins/approvals/{sha256}`,
`POST /api/v1/admin/plugins/rescan`, `POST /api/v1/admin/plugins/reindex`, `POST /api/v1/admin/plugins/packages`,
`DELETE /api/v1/admin/plugins/packages/{pluginId}`, `GET|POST /api/v1/admin/plugins/publishers`, `POST /api/v1/admin/plugins/publishers/preview`,
`DELETE /api/v1/admin/plugins/publishers/{fingerprint}`, `PUT /api/v1/admin/plugins/package-policy`,
`GET|PUT|DELETE /api/v1/admin/plugins/licenses/{pluginId}` – administrators with a browser session only (API keys
and OAuth tokens: 403), administrator permission re-checked from the database per request, `X-Requested-With: ContextIndex` header
for changes, rate limited per user (`RateLimiting:PluginAdminRequestsPerMinute`, default 30), request bodies up to 16 KB (packages:
`Plugins:MaxPackageSizeMegabytes`; license files: 64 KB). API keys - including those of MCP clients and administrators - never get
plugin, publisher or license administration rights. Details in
[API.md](API.md) and the OpenAPI document.

## Writing a plugin

1. Create a class library targeting `net11.0` (or `net10.0`, see [PLUGIN-SDK.md](PLUGIN-SDK.md#target-frameworks)) that references the plugin SDK `ContextIndex.Plugins.Sdk` (compile-time only,
   `ExcludeAssets="runtime"`), sets `<EnableDynamicLoading>true</EnableDynamicLoading>` and ships a `contextindex-plugin.json` manifest -
   see [PLUGIN-SDK.md](PLUGIN-SDK.md) for the package, the manifest specification, compatibility rules and limits. Plugins built against
   `ContextIndex.Core` before the SDK existed keep loading (the contract types are forwarded).
2. Implement `IContextIndexPlugin` and register your components. Return constants from `Id`, `DisplayName` and `Version`
   (as below): ContextIndex reads them from the metadata for the approval without running your code.

```csharp
public sealed class MyPlugin : IContextIndexPlugin
{
    public string Id => "my-plugin";
    public string DisplayName => "My plugin";
    public string Version => "1.0.0";
    public void Register(IPluginRegistration registration) => registration.AddContentAnalyzer(new MyAnalyzer());
}
```

3. Implement `IContentAnalyzer.AnalyzeAsync(AnalysisContext, SourceFile, CancellationToken)` and return a `DocumentAnalysis`:
   - `Entities` with stable keys (use `EntityKey` helpers), exact 1-based lines and `Certainty = context.FactCertainty` for parsed
     facts (*verified* for real source artifacts, *documented* in documentation folders); `ContainerKey` for children.
   - `Relations` with the target key as written; the linker resolves it later (exact, by name, ambiguous, unresolved). Use
     `Certainty.Inferred` for guesses. Do not emit the document entity or `contains` edges (added centrally).
   - Optional `Chunks` (use `ChunkBuilder`), `Sections`, `Title`, `Diagnostics`.
   - Bump the analyzer `Version` when its output changes: documents are then re-analyzed by the next run.
4. Build, copy the output folder to `<data>/plugins/<my-plugin>/` and approve it under *Administration → Plugins*. Keep only the
   files the plugin needs in its folder: every file is part of the approved package. Plugins should not keep static state that
   prevents unloading (threads, timers, static event subscriptions).

A main assembly is any `.dll` with a public type implementing `IContextIndexPlugin`; assemblies whose name contains `Plugin`, starts
with `ContextIndex.Samples.` or that are accompanied by a `<AssemblyName>.contextindex-plugin` marker file are listed as well.
Put each plugin in its own folder.

## Sample

`samples/ContextIndex.Samples.LicensedAnalyzer` is a licensed plugin (Gherkin `.feature` files) built with the licensing helpers; see
[LICENSING.md](LICENSING.md). `tests/ContextIndex.IntegrationTests/Plugins/PluginPackageTests.cs` installs, approves, updates (v1 → v2 with
load-context unloading) and removes packages in one running host, and covers signatures, the trust store, validation, licenses and access
control; `PluginToolingTests` runs the CLI and `contextindex-plugin-dev`; the end-to-end `PluginPackageUiTests` do the same in the browser.

`samples/ContextIndex.Samples.ProtoAnalyzer` analyzes Protocol Buffers (`.proto`): messages, enums, services and RPCs with `uses`
relations. Add `.proto` to the folder's included extensions to index such files. `tests/ContextIndex.IntegrationTests` (folder
`Plugins` and `PluginAndModelTests.cs`) verifies approval through the API, activation without restart, revocation, changed files,
unapproved dependencies, restart semantics of connector plugins and access control; `tests/ContextIndex.E2ETests` (`PluginTests`)
approves the sample in the browser and finds its entities after re-indexing.

### Which extension points are tested as plugins

The tests compile small plugins with Roslyn (`TestPluginCompiler`, no plugin binaries in the repository) or use the sample:

| Extension point | Loaded from a plugin and tested | Coverage |
|---|---|---|
| `IContentAnalyzer` | yes (sample, `PluginApprovalTests`, E2E `PluginTests`) | approval, activation without restart, indexing output, revocation and unloading |
| `IDiagramParser` | yes (`PluginContributionTests`) | approval without restart; fenced blocks of the parser's language in Markdown become entities and documented relationships with line evidence |
| `IEmbeddingProviderFactory` | yes (`PluginContributionTests`) | restart required; after the restart the factory is registered and creates a provider that embeds text. Indexing a whole project with a plugin provider is not covered (the built-in providers' indexing path is, see `Embeddings/`) |
| `ISourceConnector` | registration only (`PluginRestartTests`) | restart semantics and registration; scanning/reading through a plugin connector is not covered by a plugin test (the built-in file-system and Git connectors are) |
| `ICorpusAnalyzer`, `IFragmentLanguageAnalyzer` | no | exercised only by the built-in C# corpus analyzer and the SQL/Mermaid fragment analyzers, not loaded from a plugin in tests |
