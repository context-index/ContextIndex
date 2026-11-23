# ContextIndex.Plugins.Sdk

The public contracts for ContextIndex plugins: content analyzers, corpus analyzers, diagram parsers,
fragment analyzers, source connectors, embedding providers and model-placement strategies (plugin API 1.1: where local chat models run -
a layer split across GPUs or replicas), the analysis model they return, and the plugin manifest.

- No dependencies besides .NET. The package targets `net10.0` and `net11.0`: plugins may target either; the host runs on .NET 11.
- `PluginSdk.ApiVersion` is the plugin API version a host supports (currently `1`); the assembly's binding identity follows it,
  so a plugin built against any SDK package with plugin API 1 (0.9.x, 1.x) loads in every host that supports plugin API 1.
  `PluginSdk.ApiMinorVersion` (currently `1`) is the additive revision; a manifest declares the revision it needs
  (`pluginApiMinorVersion`, `1` for `model-placement`).
- The manifest's `host.minVersion` names a release line: `"0.9.0"` accepts the `0.9.0-beta.N` and `0.9.0-rc.N` prereleases and
  development builds of 0.9.0 (see docs/PLUGIN-SDK.md, "Host version range").
- Plugins run **in-process with the permissions of ContextIndex** after an administrator approved the exact package files
  (SHA-256). An approval is not a statement about the publisher. Plugins must be read-only and must not access the network.

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <EnableDynamicLoading>true</EnableDynamicLoading>
  </PropertyGroup>
  <ItemGroup>
    <!-- The host provides the contracts at runtime: do not ship the SDK assembly with the plugin. -->
    <PackageReference Include="ContextIndex.Plugins.Sdk" Version="0.9.0-beta.1" ExcludeAssets="runtime" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

```csharp
using ContextIndex.Core.Plugins;

public sealed class MyPlugin : IContextIndexPlugin
{
    public string Id => "acme.my-plugin";
    public string DisplayName => "My plugin";
    public string Version => "1.0.0";
    public void Register(IPluginRegistration registration) => registration.AddContentAnalyzer(new MyAnalyzer());
}
```

Ship a `contextindex-plugin.json` manifest next to the plugin assembly (id, version, plugin API version, minimum host version,
publisher, SPDX license, capabilities). The full guide, the manifest specification and the security model are in the repository:
`docs/PLUGIN-SDK.md` and `docs/PLUGINS.md`. Licensed under the ContextIndex Source Available License (CISAL) 1.0 (`LICENSE.md`):
developing a plugin requires a written authorization (CISAL Section 7).

Host services (`IPluginRegistration.Host`: installation id, encrypted per-plugin storage, the uploaded license file, status reporting)
support licensed plugins; the companion package `ContextIndex.Plugins.Licensing` builds license enforcement and package signing on them.
