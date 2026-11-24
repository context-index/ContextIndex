# Plugin SDK and manifest

`ContextIndex.Plugins.Sdk` is the package plugins compile against. It contains **only** the public plugin contracts - no host code, no
dependencies besides .NET (target frameworks `net10.0` and `net11.0`, [below](#target-frameworks)):

| Namespace | Contents |
|---|---|
| `ContextIndex.Core.Plugins` | `IContextIndexPlugin`, `IPluginRegistration` (with `Host`: `IPluginHost`, `IPluginProtectedStore`, `PluginLicenseStatus`/`PluginLicenseStates`), `PluginWorkRefusedException`, `IContentAnalyzer`, `ICorpusAnalyzer`/`IIncrementalCorpusAnalyzer`, `IDiagramParser`, `IFragmentLanguageAnalyzer`, `ISourceConnector`, `IEmbeddingProviderFactory`/`IEmbeddingProvider` and their argument types; the model placement contracts (`IModelPlacementStrategy`, `IInstanceRouter`, `IPlacementStatusProvider`, `PlacementRequest`, `PlacementPlan`, `PlacementTarget`, `PlacementSettingField`, `PlacementPlanValidator`, `ModelPlacementApi`); `PluginSdk` (versions); `PluginManifest`, `PluginManifestReader`, `PluginCapabilities` |
| `ContextIndex.Core.Knowledge` | the analysis model (`DocumentAnalysis`, `ExtractedEntity`, `ExtractedRelation`, ...), `EntityKey`, `EntityKinds`, `RelationKinds`, `Certainty` |
| `ContextIndex.Core.Text` | `ChunkBuilder`, `LineIndex`, `TextUtilities` |
| `ContextIndex.Core.Projects` | `SourceFolder`, `SourceKind`, `GitMode`, `KnowledgeScope` (what source connectors receive) |
| `ContextIndex.Core.Versioning` | `SemanticVersion` (SemVer 2.0.0 precedence) |

The namespaces are the ones these types always had. They used to live in the `ContextIndex.Core` assembly, which now **forwards** them
(`[TypeForwardedTo]`): plugin binaries built against `ContextIndex.Core` load unchanged (test:
`PluginSdkTests.A_plugin_built_against_the_former_core_contract_assembly_still_loads_and_runs`). New plugins reference the SDK only; other
`ContextIndex.Core` types are host internals without a compatibility promise.

The package is built by CI and attached to every GitHub release (`ContextIndex.Plugins.Sdk.<version>.nupkg`, [CISAL 1.0](../LICENSE.md)); it is not published to
a public feed. Developing a plugin with it requires a written authorization (CISAL Section 7). Use it from a local folder or a private feed (`dotnet nuget add source <folder>`).

## Versions and compatibility

- **Plugin API version** (`PluginSdk.ApiVersion`, currently `1`): the compatibility contract. It changes only with an incompatible contract
  change; additions keep it. The host loads plugins whose manifest declares the same API version. The binding identity
  (`AssemblyVersion`) of `ContextIndex.Plugins.Sdk` and `ContextIndex.Core` is `<api>.0.0.0`, so a plugin built against any SDK package
  with plugin API 1 (`0.9.0-beta.1`, `0.9.x`, `1.x`) binds to every host with plugin API 1.
- **Plugin API revision** (`PluginSdk.ApiMinorVersion`, currently `1`; `PluginSdk.ApiVersionText` = `1.1`): additive revisions within the
  API version. `1.0` is the original contract; **`1.1` adds the `model-placement` capability**. A manifest declares the revision it needs
  (`pluginApiMinorVersion`, default `0`); a host that offers an older revision refuses the plugin ("needs plugin API 1.1"), and a manifest
  that declares `model-placement` must say `pluginApiMinorVersion: 1` or higher. Plugins built for `1.0` load unchanged on `1.1` hosts.
- **SDK version** (`PluginSdk.Version`, the package version): the ContextIndex release it was built with; informational.
- **Host version range** (manifest `host.minVersion`, inclusive; optional `host.maxVersion`, exclusive): the ContextIndex versions the
  plugin supports, see the rule below.
- The host shares the contract assemblies with every plugin (a copy shipped in the plugin folder is ignored) - always reference the SDK with
  `ExcludeAssets="runtime"` / `Private=false`.

### Host version range: prerelease and development hosts

The bounds name **release lines**. Under plain SemVer precedence `0.9.0-beta.1` and `0.9.0-dev` sort *before* `0.9.0`, so a plugin
declaring `"minVersion": "0.9.0"` would be refused by the beta and by every development build of the very line it was written for.
The host therefore compares as follows (`PluginManifestReader.CheckCompatibility`):

1. A **stable host** (`0.9.0`, `1.2.3`) compares with SemVer precedence.
2. A **prerelease host** (`0.9.0-beta.1`, `1.0.0-rc.2`) and a **development host** (`0.9.0-dev+<sha>`) count as their
   `MAJOR.MINOR.PATCH` against a bound without prerelease identifiers: `"minVersion": "0.9.0"` accepts `0.9.0-beta.1`, `0.9.0-rc.1` and
   `0.9.0-dev+<sha>`; `"maxVersion": "1.0.0"` (exclusive) refuses `1.0.0-beta.1`, `1.0.0-rc.1` and `1.0.0-dev+<sha>` - the whole 1.0.0 line.
3. A bound that is itself a prerelease (`"minVersion": "0.9.0-beta.2"`) is compared with full SemVer precedence against prerelease hosts
   (`0.9.0-beta.1` is refused, `0.9.0-beta.2` and `0.9.0-rc.1` load). Development hosts always count as their `MAJOR.MINOR.PATCH`
   (they build the head of their line).

| Host | `"minVersion": "0.9.0"` | `"minVersion": "0.9.0-beta.2"` | `"minVersion": "1.0.0"` | `"maxVersion": "1.0.0"` |
|---|---|---|---|---|
| `0.9.0-beta.1` (first release) | loads | refused | refused | loads |
| `0.9.0-dev+<sha>` (development build) | loads | loads | refused | loads |
| `0.9.0` | loads | loads | refused | loads |
| `1.0.0-rc.1` | loads | loads | loads | refused |

Declare the oldest **release line** whose features the plugin uses: `"minVersion": "0.9.0"` for plugins written against the 0.9 beta.
Use a prerelease minimum only when the plugin needs something added within a prerelease series. The plugin's own `version` and the
plugin API version are independent of this range.

## Project setup

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <Nullable>enable</Nullable>
    <EnableDynamicLoading>true</EnableDynamicLoading>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="ContextIndex.Plugins.Sdk" Version="0.9.0-beta.1" ExcludeAssets="runtime" PrivateAssets="all" />
    <None Update="contextindex-plugin.json" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
```

`Version="0.9.0-beta.1"` is a minimum: NuGet uses the lowest available package at or above it (the one downloaded from the release).
Do not use a floating `1.*` yet - it matches only stable 1.x packages and does not resolve while the SDK exists only as 0.9.0
prereleases.

### Target frameworks

The host runs on **.NET 11** (`net11.0`). The SDK package, `ContextIndex.Plugins.Licensing` and the `contextindex-plugin-dev` tool
are built for **`net10.0` and `net11.0`**:

- A plugin may target `net11.0` or `net10.0`. A `net10.0` plugin compiles against the `net10.0` reference of the SDK and loads
  unchanged in the .NET 11 host: the host supplies its own copy of the contract assembly (same identity
  `ContextIndex.Plugins.Sdk, Version=1.0.0.0`), and .NET 11 runs assemblies built for .NET 10. Tests:
  `PluginLoaderTests.A_plugin_built_for_the_previous_dotnet_major_loads_in_the_host` (the sample below builds for both frameworks)
  and `PluginToolingTests` (the `net10.0` build of the tool signs a package that the current build verifies).
- Do not target a framework newer than the host's (a `net12.0` assembly cannot load in the .NET 11 runtime), and do not ship the
  SDK assembly with the plugin (`ExcludeAssets="runtime"`).
- Why both: plugin publishers can keep a .NET 10 (LTS) toolchain while ContextIndex moves to .NET 11, and the switch does not force
  a plugin release. .NET 10 and .NET 11 are both supported until November 2028
  ([.NET support policy](https://dotnet.microsoft.com/platform/support/policy/dotnet-core)). Removing `net10.0` from the packages
  later is a breaking change for plugin publishers and is listed in the changelog.

The repository's example is `samples/ContextIndex.Samples.ProtoAnalyzer` (a content analyzer for `.proto` files) with its manifest. Deploy the
build output folder as `<data>/plugins/<plugin>/` and approve it under *Administration → Plugins* ([PLUGINS.md](PLUGINS.md)).

## Manifest specification (`contextindex-plugin.json`, schema version 1)

Placed next to the plugin assembly in the plugin's own folder (plugins directly in the plugins root have no manifest). JSON, comments and
trailing commas allowed, at most 64 KB; **unknown properties are rejected**.

```json
{
  "schemaVersion": 1,
  "id": "acme.proto-analyzer",
  "name": "Proto analyzer",
  "version": "2.1.0",
  "description": "Messages, enums and services of .proto files.",
  "publisher": { "name": "Acme Ltd", "url": "https://acme.example" },
  "license": "MIT",
  "url": "https://acme.example/plugins/proto",
  "pluginApiVersion": 1,
  "sdkVersion": "0.9.0-beta.1",
  "host": { "minVersion": "0.9.0", "maxVersion": "2.0.0" },
  "capabilities": ["content-analyzer"],
  "dependencies": [{ "id": "acme.base", "minVersion": "1.0.0" }],
  "files": [{ "path": "Acme.Proto.dll", "sha256": "<64 hex>" }],
  "activation": { "requiresRestart": false },
  "extensions": { }
}
```

| Property | Required | Rules |
|---|---|---|
| `schemaVersion` | yes | `1` |
| `id` | yes | 1-100 chars, lower-case letters/digits separated by `.` or `-`; must equal the plugin's `Id` (constant getter) |
| `name`, `version` | yes | name ≤ 200 chars; version SemVer |
| `description` | no | ≤ 2000 chars |
| `publisher.name` | yes | ≤ 200 chars; `publisher.url` https |
| `license` | yes | SPDX license expression (`MIT`, `Apache-2.0 OR MIT`, `GPL-2.0-only WITH Classpath-exception-2.0`) |
| `url` | no | https |
| `pluginApiVersion` | yes | must equal the host's plugin API version |
| `pluginApiMinorVersion` | conditional | the API revision the plugin needs (default `0`); at most the host's revision; `1` or higher for `model-placement` |
| `sdkVersion` | no | SemVer |
| `host.minVersion` | yes | SemVer, inclusive; `host.maxVersion` optional, exclusive, greater than the minimum |
| `capabilities` | yes | any of `content-analyzer`, `corpus-analyzer`, `diagram-parser`, `fragment-analyzer`, `source-connector`, `embedding-provider`, `model-placement` (API 1.1); registering anything not declared fails activation |
| `activation.requiresRestart` | conditional | must be `true` when declaring `source-connector` or `embedding-provider` (they become services at startup) |
| `dependencies` | no | other plugin ids with an optional SemVer minimum (informational) |
| `files` | no | publisher-declared SHA-256 of every package file (except the manifest); when present it must match the folder exactly |
| `extensions` | no | free-form object reserved for future metadata (for example catalog or distribution information); ignored by the host; must never contain secrets (licenses are separate files, see [LICENSING.md](LICENSING.md)) |

Enforcement (host): an invalid or incompatible manifest stops the activation before any plugin code runs and the plugin shows as
**Failed** with the reason; a manifest id that differs from the plugin id, an entry point without the manifest id, or an undeclared
capability fails it after registration (the plugin is unloaded). Packages without a manifest still load (legacy); the manifest is part of the
approved files, so editing it requires a new approval.

## Host services for plugins (`IPluginRegistration.Host`)

`registration.Host` (an `IPluginHost`, null on hosts that do not offer it) gives a plugin, scoped to its own id:

- `GetInstanceIdAsync()` - the stable id of the ContextIndex installation (licenses are bound to it);
- `ProtectedStore` - small key/value storage (keys `[a-z0-9._-]{1,64}`, values up to 16 KB, 100 keys) encrypted with the host's Data
  Protection key ring and kept in two places (plugin data directory and management database); reads return each location's value so
  that deleted or modified copies are detectable;
- `ReadLicenseFileAsync()` - the license file an administrator uploaded for the plugin;
- `GetLatestRecordedTimeAsync()` - the newest audit/indexing timestamp (clock-rollback evidence);
- `Time` - the host clock; `ReportLicenseStatus(...)` and `SetLicenseCheck(...)` - the license status shown on the administration page.

The services work once the host has started: keep the reference from `Register` and use it from analyzer code. Adding `Host` (a default
interface member) is additive - plugin API 1 is unchanged. A plugin that deliberately refuses work (for example without a valid license)
throws `PluginWorkRefusedException`: the indexer records a warning (no circuit breaker) and keeps what was indexed before.

`ContextIndex.Plugins.Licensing` (separate package, ship it with the plugin) builds on these services: see [LICENSING.md](LICENSING.md).

## Model placement (plugin API 1.1)

Capability **`model-placement`**: a plugin decides where local chat models run - a **layer split** of one model across several GPUs, or
**replicas** of a model on several GPUs - while ContextIndex keeps the runtime (queues, slots, memory budget, loading, eject, energy saving,
notifications, audit). The core ships the built-in strategy (`core.automatic`: the model's pinned GPU or the CPU, else the automatic choice,
one instance) and always falls back to it. Background and when a split or replicas pay off: [CHAT.md](CHAT.md#several-gpus-placement-plugins).

### Contracts

All in `ContextIndex.Core.Plugins` (`ModelPlacement.cs`), small and immutable (records with `init`):

| Type | Purpose |
|---|---|
| `ModelPlacementApi` | `Version` (the placement contract, currently `1`), limits (`MaxInstances` 8, `MaxSplitDevices` 8, `MaxSettingFields` 16, `MaxStatusRows` 24), `PlanTimeout` (5 s), `CallTimeout` (250 ms), id rules |
| `IModelPlacementStrategy` | `Id` (`acme.gpu/layer-split`: lower-case, `.`/`-`/`/`), `DisplayName`, `ContractVersion` (return `ModelPlacementApi.Version` of your SDK), `SettingsSchema`, `PlanAsync(PlacementRequest, PlacementContext, CancellationToken)` |
| `IInstanceRouter` (optional, on the strategy) | `Route(InstanceRoutingRequest)`: the instance id that answers the next question (null: the host's choice, the least loaded instance by weight) |
| `IPlacementStatusProvider` (optional) | `DescribeStatus(PlacementStatusRequest)`: rows (label, value; with an instance id they belong to that instance's line) for the model card |
| `PlacementRequest` | `ApiVersion`, `Model` (`PlacementModel`: reference, size, layers, key/value cache per slot, parallel slots, context), `Devices` (`PlacementDevice`: stable id, name, kind, vendor, total, **free after the models already loaded there**, reserved, usable, note), `GpuEnabled`, `PinnedDeviceId` (the model's pin: an id, `cpu` or null), `Settings` (the values of your fields), `Current` (the other models' instances: target, RAM, VRAM per device) |
| `PlacementContext` | `License` (the latest `PluginLicenseStatus` your plugin reported to the host), `Host` (your `IPluginHost`), `Time` |
| `PlacementPlan` | `Instances` (`PlacementInstance`: `PlacementTarget` and a routing `Weight`) and a `Note`; `PlacementPlan.Single(target)`, `PlacementPlan.Replicas(targets)` |
| `PlacementTarget` | `Kind` = `automatic`, `cpu`, `device` (`DeviceId`) or `split` (`MainDeviceId` and `Shares`: `DeviceShare(DeviceId, Ratio)`, relative ratios) |
| `PlacementSettingField` | a typed field the host renders and validates: `text`, `number` (`Min`, `Max`), `boolean`, `choice` (`Choices`), `device`, `devices`; `Label`, `Description`, `DefaultValue`, `Required` |
| `PlacementPlanValidator` | `Validate(plan, request)`, `ValidateSchema(fields)`, `ValidateSettings(fields, values, deviceIds)` - the host's own rules, for your tests |

Register in `Register`: `registration.AddModelPlacementStrategy(strategy)` (a default interface member: hosts before API 1.1 throw
`NotSupportedException`, and they refuse the manifest anyway). Manifest:

```json
{ "pluginApiVersion": 1, "pluginApiMinorVersion": 1, "capabilities": ["model-placement"], "activation": { "requiresRestart": false } }
```

### Lifecycle

1. **Registration** (activation, no restart): the host checks `ContractVersion` (1 to the host's `ModelPlacementApi.Version`; a newer one
   fails the activation with "implements placement contract N"), the id and the settings schema. The strategy appears in every local
   model's *Placement* field with its fields; ids must be unique among the active plugins.
2. **Selection** per model (*Local AI models → Model runtime → per model → Placement*): stored as `placementStrategy` and
   `placementSettings` with the model's runtime settings, validated against your schema, audited (`chat.model-placement-strategy-changed`).
3. **Planning**, before every load of the model (first question, *Load*, *Reload*, a reload after changed settings): the host builds the
   `PlacementRequest`, calls `PlanAsync` on the thread pool with the time limit, and validates the plan (known and usable devices, 2-8
   distinct devices with positive ratios and the main device among them for a split, 1-8 instances, no GPU targets while GPU acceleration is
   off). Your plan's devices are the request's `Id`s (stable ids: `uuid:`, `pci:`, `name:` - never a loader index).
4. **Loading**: instance after instance through the backend (`IResidentModelBackend.LoadInstanceAsync`). The llama.cpp backend loads a split
   with `SplitMode = Layer`, `MainGpu`, `TensorSplits` and only the split's devices visible to the load (Vulkan: layer split only, no row
   split; no self-test for splits); a device target like a pin; replicas as separate loads of the same weights. If an instance cannot be
   loaded, the loaded ones are released and the automatic placement is loaded instead.
5. **Answering**: a question takes one of the model's slots (`parallel chats` per instance × instances), then your `Route` (with
   `CallTimeout`) or the least loaded instance answers; `GenerationRequest.InstanceId` names it.
6. **Status**: the live panel shows the strategy, the note, your rows (`DescribeStatus`, with `CallTimeout`) and every instance (device,
   chats, share, speed). Eject, *Reload*, energy saving and automatic loading act on all instances; notifications carry the instance id.

### Licensing and fallback

Use `ContextIndex.Plugins.Licensing` as in the licensed sample ([LICENSING.md](LICENSING.md)): create a `LicenseGuard` in `Register` and call
`EnsureLicensedAsync` at the start of `PlanAsync` (it throws `PluginWorkRefusedException` without a usable license). The host passes the
latest status your plugin reported (`PlacementContext.License`) and does not call a plugin that registered a license check and reports an
unusable license. In every one of these cases the model is loaded with the **automatic placement**, the reason is logged, audited
(`chat.model-placement-fell-back`), recorded in the model's events and shown on the model card - *Plugin X unavailable / is not licensed /
failed / did not answer in time / returned an invalid placement / its placement could not be loaded: using automatic placement*:

| Case | Reason code |
|---|---|
| plugin missing, disabled, revoked, not approved | `unavailable` |
| license not usable (reported), or `PluginWorkRefusedException` | `unlicensed` |
| `PlanAsync` throws | `failed` |
| `PlanAsync` takes longer than 5 s (it is abandoned, not awaited) | `timed-out` |
| the plan does not pass `PlacementPlanValidator` | `invalid` |
| an instance of the plan cannot be loaded | `load-failed` |

A faulty plugin never stops the runtime: every call is time-bound and exception-guarded (a router or status provider that throws or hangs is
ignored). Like all plugin code it runs in-process ([limits](#integrity-trust-and-limits)).

### Example

```csharp
public sealed class SplitStrategy(LicenseGuard guard) : IModelPlacementStrategy
{
    public string Id => "acme.gpu/layer-split";
    public string DisplayName => "Layer split";
    public int ContractVersion => ModelPlacementApi.Version;
    public IReadOnlyList<PlacementSettingField> SettingsSchema { get; } =
        [new() { Key = "main-share", Label = "Main GPU share (%)", Type = PlacementSettingTypes.Number, Min = 10, Max = 90, DefaultValue = "60" }];

    public async Task<PlacementPlan> PlanAsync(PlacementRequest request, PlacementContext context, CancellationToken cancellationToken)
    {
        await guard.EnsureLicensedAsync(cancellationToken: cancellationToken);
        var gpus = request.Devices.Where(d => d.Usable).OrderByDescending(d => d.FreeMemoryBytes).Take(2).ToList();
        // Only worthwhile when the model does not fit the largest GPU (Vulkan: no peer-to-peer, data goes through host memory).
        if (gpus.Count < 2 || request.Model.FullOffloadBytes <= gpus[0].FreeMemoryBytes) return PlacementPlan.Single(PlacementTarget.Automatic());
        var main = double.Parse(request.Settings.GetValueOrDefault("main-share", "60"), CultureInfo.InvariantCulture);
        return PlacementPlan.Single(PlacementTarget.LayerSplit(gpus[0].Id, new DeviceShare(gpus[0].Id, main), new DeviceShare(gpus[1].Id, 100 - main)));
    }
}
```

Replicas: `PlacementPlan.Replicas(gpus.Select(g => PlacementTarget.Device(g.Id)))`, optionally with `IInstanceRouter`. The repository's
test-only plugin `tests/ContextIndex.IntegrationTests/TestData/PlacementPlugin` (a fake split and a two-replica strategy with a router and
status rows, licensed with a key generated per test run) is exercised end to end by `PlacementPluginTests`; it is not shipped.

## Packaging and signing

Distribute plugins as `.cipkg` packages ([PLUGINS.md](PLUGINS.md#plugin-packages-install-update-and-remove-without-a-restart)):
`contextindex-plugin-dev pack bin/Release/net11.0 --out my-plugin.cipkg --key publisher.private.pem --publisher "Acme Ltd"`. Keep only the
files the plugin needs in the build output (allowed: `.dll`, `.so`, `.dylib`, `.pdb`, `.json`, `.xml`, `.txt`, `.md`, `LICENSE`, `NOTICE`);
the plugin assembly must be at the package root and its `Id` getter must return a constant equal to the manifest id. Give administrators
your public key and its fingerprint through a second channel so that they can add you as a trusted publisher.

## Integrity, trust and limits

- **Approval covers files, not people.** An administrator approves the exact bytes of every package file: assemblies, native libraries,
  symbols, `*.deps.json` (it decides which assembly is resolved), `*.runtimeconfig.json`, the manifest and marker files. Any change makes the
  plugin *changed since approval* and it is not loaded; updated code never runs under an old approval. The files are hashed again right
  before activation. An approval is **not** a statement about the publisher's trustworthiness; the manifest's `publisher` is self-declared.
  A publisher **signature** verified against the administrator's trust store tells who built the package; it is shown next to the
  approval, but the approval is still required.
- **Same process, same permissions.** Plugins run in-process with every permission of ContextIndex (files, secrets, network, database).
  The plugin contract asks plugins to be read-only and offline, but nothing technical enforces it. Only install plugins you would run as
  part of ContextIndex itself.
- **Bounded activation, not sandboxing.** Construction and `Register` run on a separate thread with a deadline
  (`Plugins:RegistrationTimeoutSeconds`, default 30). A plugin that misses it is not activated and startup continues, but its thread is
  **not stopped** - .NET cannot abort in-process code safely, and cancellation tokens only help code that observes them. Remove such a plugin
  and restart. Analyzer calls have timeouts and fault isolation (exceptions become diagnostics) with the same caveat.
- **Unloading** uses collectible load contexts; a plugin that keeps threads, timers or static event subscriptions alive prevents its memory
  from being released until restart.
- **Process isolation** (running plugins out of process) is not implemented: it would need a serialization boundary for every contract and
  is out of scope for plugin API 1.
- **Native dependencies** are loaded from a private copy of the verified bytes (`<data>/plugin-native`); a native library may load further
  native libraries by name from the system, which ContextIndex cannot verify.
- The `AssemblyDependencyResolver` reads the (verified) `.deps.json` when the load context is created; every assembly it resolves is still
  hash-checked against the approval before loading.
