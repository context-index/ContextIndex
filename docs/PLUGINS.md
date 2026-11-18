# Plugins

Plugins extend ContextIndex with additional **content analyzers** (languages, documentation formats), **corpus analyzers**
(whole-folder analysis like Roslyn), **diagram parsers**, **fragment analyzers** (fenced code blocks), **source connectors**
and **embedding providers**. The built-in analyzers use exactly the same contracts.

## Security model

Plugins run in-process with the permissions of ContextIndex. Therefore nothing is loaded unless an administrator explicitly:

1. enables plugin loading: `ContextIndex:Plugins:Enabled = true`, and
2. approves the exact assembly: add its SHA-256 (shown under **Administration → Plugins**) to `ContextIndex:Plugins:ApprovedSha256`, and
3. approves every dependency the plugin ships: each additional assembly or native library in the plugin folder that is loaded
   at runtime needs its own SHA-256 in `ApprovedSha256` (assemblies the host already provides are shared and need no approval).
   Unapproved dependencies are not loaded; the plugin's status lists them.

The plugin file is read once, hashed and loaded from exactly those bytes (`AssemblyLoadContext.LoadFromStream`), so replacing
the file after the check has no effect; dependency assemblies are loaded the same way (native libraries are hash-checked
immediately before loading). Each plugin is loaded into its own `AssemblyLoadContext` (only `ContextIndex.Core` is shared). Exceptions and timeouts in plugin
code become diagnostics; analyzer calls run on the thread pool with a timeout (60 s per file, 20 min per corpus), so even a
synchronously blocking analyzer cannot stall indexing; a plugin that keeps failing is disabled for the rest of the indexing run
(circuit breaker, per run). Regular expressions without an explicit timeout get a 2-second default match timeout. Plugins must
be read-only, deterministic and must not access the network.

## Writing a plugin

1. Create a class library targeting `net10.0` that references `ContextIndex.Core` (compile-time only) and sets
   `<EnableDynamicLoading>true</EnableDynamicLoading>`.
2. Implement `IContextIndexPlugin` and register your components:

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
4. Build, copy the output folder to `<data>/plugins/<my-plugin>/`, approve the hash of the plugin assembly and of each shipped
   dependency, and restart.

The plugin assembly name must contain `Plugin`, start with `ContextIndex.Samples.`, or be accompanied by a
`<AssemblyName>.contextindex-plugin` marker file.

## Sample

`samples/ContextIndex.Samples.ProtoAnalyzer` analyzes Protocol Buffers (`.proto`): messages, enums, services and RPCs with `uses`
relations. Add `.proto` to the folder's included extensions to index such files. `tests/ContextIndex.IntegrationTests` verifies
that it is loaded only when enabled and approved.
