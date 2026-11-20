# Plugins

Plugins extend ContextIndex with additional **content analyzers** (languages, documentation formats), **corpus analyzers**
(whole-folder analysis like Roslyn), **diagram parsers**, **fragment analyzers** (fenced code blocks), **source connectors**
and **embedding providers**. The built-in analyzers use exactly the same contracts.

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
(`.dll`, `.so`, `.dylib`, `.pdb`, `*.deps.json`, `*.runtimeconfig.json`, the manifest `contextindex-plugin.json` and marker files in the plugin's folder): if any of them changes, a file is added or removed, the plugin is shown as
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
`POST /api/v1/admin/plugins/rescan`, `POST /api/v1/admin/plugins/reindex` – administrators with a browser session only (API keys
and OAuth tokens: 403), administrator permission re-checked from the database per request, `X-Requested-With: ContextIndex` header
for changes, rate limited per user (`RateLimiting:PluginAdminRequestsPerMinute`, default 30), request bodies up to 16 KB. Details in
[API.md](API.md) and the OpenAPI document.

## Writing a plugin

1. Create a class library targeting `net10.0` that references the plugin SDK `ContextIndex.Plugins.Sdk` (compile-time only,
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
