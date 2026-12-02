// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>The web host with plugins enabled, the faked native layer with two GPUs and the fake chat providers.</summary>
public sealed class PlacementPluginFactory : ChatTestFactory
{
    private const long Gb = 1L << 30;
    public static readonly GpuDevice First = ModelPlacementTests.Gpu(0, "Test GPU A", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", memory: 16 * Gb, free: 15 * Gb);
    public static readonly GpuDevice Second = ModelPlacementTests.Gpu(1, "Test GPU B", "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", memory: 12 * Gb, free: 11 * Gb);

    public FakeLlamaRuntime Native { get; } = CreateNative();
    public FakeGpuProbe Probe { get; } = new(new GpuProbeResult { LoaderFound = true, InstanceVersion = "1.4.0", Devices = [First, Second] });

    private static FakeLlamaRuntime CreateNative()
    {
        var native = new FakeLlamaRuntime();
        native.VulkanDevices.AddRange([new LlamaDevice("Vulkan0", First.Name, "gpu", 15 * Gb, 16 * Gb), new LlamaDevice("Vulkan1", Second.Name, "gpu", 11 * Gb, 12 * Gb)]);
        return native;
    }

    protected override IReadOnlyDictionary<string, string?> Settings { get; } = new Dictionary<string, string?>
    {
        ["ContextIndex:Plugins:Enabled"] = "true",
        ["ContextIndex:Plugins:PackageInstallAvailable"] = "true",
        ["ContextIndex:Plugins:MaxPackageSizeMegabytes"] = "4",
        ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:PublicKey"] = PackageWebFactory.DevelopmentPublisher.PublicKey,
        ["ContextIndex:Plugins:Signing:FirstPartyKeyFingerprints:0"] = PackageWebFactory.DevelopmentPublisher.Fingerprint,
    };

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        base.ConfigureTestServices(services);
        services.RemoveAll<ILlamaRuntime>();
        services.AddSingleton<ILlamaRuntime>(Native);
        services.RemoveAll<IGpuProbe>();
        services.AddSingleton<IGpuProbe>(Probe);
        // The first load on each GPU runs the self-test, which compares the GPU's and the CPU's token rates. With the wall clock the fake's
        // per-token delays (GPU 1 ms, CPU 40 ms) were measured, and on a loaded machine the GPU's ten short delays took longer than the CPU's
        // ("slower-than-cpu": the replica pinned to Test GPU B fell back to Test GPU A). The fake's token clock advances by exactly the delays.
        services.RemoveAll<LlamaCppChatBackend>();
        services.AddSingleton(sp => new LlamaCppChatBackend(sp.GetRequiredService<ContextIndex.Modules.Chat.Models.IChatModelStore>(),
            sp.GetRequiredService<ContextIndex.Modules.Chat.Models.ChatOptions>(), sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<LlamaCppChatBackend>>(),
            Native, Probe, Native.Clock));
    }
}

/// <summary>
/// The test-only placement plugin end to end in one running host: the manifest capability (<c>model-placement</c>, plugin API 1.1), the
/// signed package and the approval, the license checked with a publisher key generated for the run, the split and the replicas used with the
/// faked native layer, the settings fields validated against the plugin's schema, and the fallback to automatic placement while the license
/// is missing or invalid. Also the plugin API version checks (manifest revision, contract version).
/// </summary>
public sealed class PlacementPluginTests : IAsyncLifetime
{
    private const string PluginId = "test.placement";
    private const string Split = "test.placement/split";
    private const string Replicas = "test.placement/replicas";
    private const string Model = "local:tiny-test";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly PlacementPluginFactory factory = new();
    private HttpClient admin = null!;
    private AccessScope scope = null!;

    public async ValueTask InitializeAsync()
    {
        var id = await factory.EnsureAdminAsync();
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        using (var services = factory.Services.CreateScope())
            scope = await services.ServiceProvider.GetRequiredService<IAccessScopeResolver>().ResolveAsync(new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id), new Claim(ContextIndexClaims.AuthMethod, "cookie")], "test")), CancellationToken.None);
        var folder = Path.Combine(factory.DataDirectory, "chat-models", "tiny-test");
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, "tiny-test.gguf"), ChatGpuUnitTests.Gguf(("general.architecture", "llama"), ("llama.block_count", 12u),
            ("llama.attention.head_count", 8u), ("llama.attention.head_count_kv", 2u), ("llama.embedding_length", 512u), ("llama.context_length", 4096u)), Ct);
        await factory.ConfigureChatAsync(s => s with { DefaultModel = Model, ActiveModels = [] });
    }

    public async ValueTask DisposeAsync()
    {
        admin.Dispose();
        await factory.DisposeAsync();
    }

    private static string PluginFolder => Path.Combine(AppContext.BaseDirectory, "TestData", "PlacementPlugin");

    /// <summary>The test plugin compiled with the run's publisher key, packed and signed.</summary>
    private static byte[] Package(PublisherKeyPair publisher, Func<string, string>? source = null, Func<string, string>? manifest = null)
    {
        var code = File.ReadAllText(Path.Combine(PluginFolder, "TestPlacementPlugin.cs"))
            .Replace("internal const string PublisherPublicKey = \"\";", $"internal const string PublisherPublicKey = \"{publisher.PublicKey}\";", StringComparison.Ordinal);
        Assert.Contains(publisher.PublicKey, code, StringComparison.Ordinal);
        var licensing = typeof(LicenseGuard).Assembly.Location;
        return TestPackages.PackForCurrentHost(new Dictionary<string, byte[]>
        {
            ["ContextIndex.Tests.PlacementPlugin.dll"] = TestPackages.Compile("ContextIndex.Tests.PlacementPlugin", source?.Invoke(code) ?? code, licensing),
            ["ContextIndex.Plugins.Licensing.dll"] = File.ReadAllBytes(licensing),
            [PluginPackageArchive.ManifestFileName] = Encoding.UTF8.GetBytes(manifest?.Invoke(File.ReadAllText(Path.Combine(PluginFolder, "contextindex-plugin.json")))
                                                                      ?? File.ReadAllText(Path.Combine(PluginFolder, "contextindex-plugin.json"))),
        }, new PackageSigningKey(publisher.PrivateKeyPem, "ContextIndex tests"));
    }

    private Task<HttpResponseMessage> UploadAsync(byte[] package)
    {
        var content = new ByteArrayContent(package);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.contextindex.plugin-package");
        return admin.PostAsync("/api/v1/admin/plugins/packages?fileName=placement.cipkg", content, Ct);
    }

    private async Task<JsonElement> OverviewAsync() => await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct);

    private async Task InstallAndApproveAsync(byte[] package)
    {
        var upload = await UploadAsync(package);
        Assert.True(upload.StatusCode == HttpStatusCode.OK, await upload.Content.ReadAsStringAsync(Ct));
        var plugin = (await OverviewAsync()).GetProperty("plugins").EnumerateArray()
            .Single(p => p.GetProperty("expectedPluginId").GetString() == PluginId && p.GetProperty("fileOnDisk").GetBoolean());
        var approval = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path = plugin.GetProperty("path").GetString(), sha256 = plugin.GetProperty("sha256").GetString(),
            manifestSha256 = plugin.GetProperty("manifestSha256").GetString(), confirmPluginId = PluginId,
        }, Ct);
        Assert.True(approval.StatusCode == HttpStatusCode.OK, await approval.Content.ReadAsStringAsync(Ct));
    }

    private Task<HttpResponseMessage> PutLicenseAsync(byte[] file) =>
        admin.PutAsync($"/api/v1/admin/plugins/licenses/{PluginId}?fileName=placement.cilic", new ByteArrayContent(file), Ct);

    private async Task<T> AdminAsync<T>(Func<ChatAdministrationService, Task<T>> action)
    {
        using var services = factory.Services.CreateScope();
        return await action(services.ServiceProvider.GetRequiredService<ChatAdministrationService>());
    }

    private async Task UseAsync(string? strategy, IReadOnlyDictionary<string, string>? values = null)
    {
        var current = (await AdminAsync(s => s.GetOverviewAsync(scope, Ct))).Settings;
        var models = new Dictionary<string, ModelRuntimeOverride>(current.Runtime.Models, StringComparer.Ordinal)
        {
            [Model] = new() { PlacementStrategy = strategy, PlacementSettings = values },
        };
        await AdminAsync(s => s.SaveSettingsAsync(scope, new SaveChatSettingsRequest { Settings = current with { Runtime = current.Runtime with { Models = models } } }, Ct));
    }

    private async Task<ModelRuntimeStatus> ReloadAsync()
    {
        var runtime = factory.Services.GetRequiredService<ChatModelRuntime>();
        var settings = (await AdminAsync(s => s.GetOverviewAsync(scope, Ct))).Settings;
        if (runtime.IsLoaded(ChatModelRef.Parse(Model))) await runtime.ReloadAsync(ChatModelRef.Parse(Model), settings, "admin", null, Ct);
        else await runtime.LoadAsync(ChatModelRef.Parse(Model), settings, "admin", null, Ct);
        return Assert.Single((await AdminAsync(s => s.GetRuntimeStatusAsync(scope, Ct))).Models, m => m.Ref == Model);
    }

    /// <summary>
    /// The model's status once the placement plugin's status rows are in it. The host asks the plugin for them on every status read with a
    /// 250 ms limit (ModelPlacementApi.CallTimeout, counted from when the plugin code starts); the first call of a freshly loaded plugin
    /// (compiling its code) on a loaded machine can still miss it and show no rows, the next one (the live panel refreshes) has them.
    /// </summary>
    private async Task<ModelRuntimeStatus> StatusWithPluginRowsAsync(Func<ModelRuntimeStatus, bool> hasRows)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            var status = Assert.Single((await AdminAsync(s => s.GetRuntimeStatusAsync(scope, Ct))).Models, m => m.Ref == Model);
            if (hasRows(status) || DateTime.UtcNow > deadline) return status;
            await Task.Delay(100, Ct);
        }
    }

    private async Task<List<AuditEvent>> AuditAsync(string action)
    {
        using var services = factory.Services.CreateScope();
        return await services.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Where(a => a.Action == action).ToListAsync(Ct);
    }

    [Fact]
    public async Task A_licensed_placement_plugin_splits_and_replicates_a_model_and_falls_back_without_a_valid_license()
    {
        var publisher = PackageWebFactory.DevelopmentPublisher;
        await InstallAndApproveAsync(Package(publisher));

        // Active without a restart; both strategies are offered with their settings fields.
        var plugins = factory.Services.GetRequiredService<PluginRuntime>();
        Assert.Equal([Replicas, Split], plugins.PlacementStrategies.Select(s => s.Strategy.Id).Order(StringComparer.Ordinal));
        var offered = (await AdminAsync(s => s.GetOverviewAsync(scope, Ct))).PlacementStrategies;
        Assert.Equal(["devices", "main-share"], offered.Single(s => s.Id == Split).Settings.Select(f => f.Key));
        Assert.All(offered, s => Assert.Equal("Test placement strategies", s.PluginName));

        // Settings are validated against the plugin's schema.
        var invalid = await Assert.ThrowsAsync<ValidationException>(() => UseAsync(Replicas, new Dictionary<string, string> { ["replicas"] = "9" }));
        Assert.Contains($"Runtime.Models[{Model}].PlacementSettings.replicas", invalid.Errors.Keys);
        await Assert.ThrowsAsync<ValidationException>(() => UseAsync("test.placement/unknown"));

        // No license yet: the plugin refuses, the model loads with automatic placement and the card says why.
        var devices = $"{PlacementPluginFactory.First.StableId},{PlacementPluginFactory.Second.StableId}";
        await UseAsync(Split, new Dictionary<string, string> { ["main-share"] = "70", ["devices"] = devices });
        // The host asks the plugin for its license first (as the Plugins page does): it reports "missing", so the core does not call it.
        // (Without this the plugin's first check runs inside PlanAsync, which may exceed the 5 s limit on a loaded test machine: "timed-out".)
        var reported = await plugins.RunLicenseCheckAsync(PluginId, Ct);
        Assert.Equal(PluginLicenseStates.Missing, reported?.State);
        var unlicensed = await ReloadAsync();
        Assert.Equal(PlacementFallbackReasons.Unlicensed, unlicensed.PlacementFallback!.Reason);
        Assert.Equal("Test placement strategies", unlicensed.PlacementFallback.PluginName);
        Assert.Empty(unlicensed.Placement!.Split);
        Assert.Contains(await AuditAsync("chat.model-placement-fell-back"), a => a.Details!.Contains("is not licensed", StringComparison.Ordinal));

        // A valid license for this installation: the split is loaded across both GPUs (layer split, the main GPU, the ratios).
        var instance = (await OverviewAsync()).GetProperty("instanceId").GetString()!;
        LicensePayload Payload() => new()
        {
            LicenseId = "LIC-PLACE", PluginId = PluginId, Licensee = "Example AG", InstanceId = instance, IssuedAt = DateTimeOffset.UtcNow.AddDays(-1),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(30),
        };
        var licensed = await (await PutLicenseAsync(LicenseIssuer.Issue(Payload(), publisher.PrivateKeyPem))).Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(PluginLicenseStates.Valid, licensed.GetProperty("status").GetProperty("state").GetString());
        var split = await ReloadAsync();
        Assert.Null(split.PlacementFallback);
        Assert.Equal((Split, "Test layer split"), (split.PlacementStrategy, split.PlacementStrategyName));
        var options = factory.Native.Loads.Last(l => l.IsSplit);
        Assert.Equal(["Vulkan0", "Vulkan1"], options.SplitDevices!);
        Assert.Equal([0.7f, 0.3f], options.TensorSplit!.Select(r => (float)Math.Round(r, 2)));
        Assert.Equal([PlacementPluginFactory.First.StableId, PlacementPluginFactory.Second.StableId], split.Placement!.Split.Select(s => s.DeviceId));
        var splitRows = (await StatusWithPluginRowsAsync(s => s.PluginRows.Count > 0)).PluginRows;
        Assert.Equal(("Split mode", "layer"), (Assert.Single(splitRows).Label, splitRows[0].Value));

        // Two replicas, one per GPU: two instances, and an answer through the chat runs on one of them.
        await UseAsync(Replicas, new Dictionary<string, string> { ["replicas"] = "2" });
        var replicas = await ReloadAsync();
        Assert.Equal(["0", "1"], replicas.Instances.Select(i => i.Id));
        Assert.Equal([PlacementPluginFactory.First.Name, PlacementPluginFactory.Second.Name], replicas.Instances.Select(i => i.Placement!.DeviceName));
        Assert.Contains((await StatusWithPluginRowsAsync(s => s.Instances.Any(i => i.PluginRows.Count > 0))).Instances,
            i => i.PluginRows.Any(r => r.Label == "Replica"));
        using (var services = factory.Services.CreateScope())
        {
            var chat = services.ServiceProvider.GetRequiredService<ChatService>();
            var conversation = await chat.CreateAsync(scope, new CreateConversationRequest { ScopeMode = ChatScopeModes.All, ProjectSearch = false }, Ct);
            var events = new List<ChatStreamEvent>();
            await foreach (var item in chat.AskAsync(scope, conversation.Conversation.Id, new AskRequest { Question = "hello" }, Ct)) events.Add(item);
            var done = Assert.Single(events, e => e.IsTerminal);
            Assert.Equal(ChatStreamEventTypes.Done, done.Type);
            Assert.StartsWith("vulkan:Test GPU", done.Message!.Accelerator, StringComparison.Ordinal);
        }

        // A license signed by another key: invalid; the core does not call the plugin and loads the automatic placement (one instance).
        var forged = await (await PutLicenseAsync(LicenseIssuer.Issue(Payload(), PublisherKeys.Generate().PrivateKeyPem))).Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(PluginLicenseStates.Invalid, forged.GetProperty("status").GetProperty("state").GetString());
        var fallback = await ReloadAsync();
        Assert.Equal((PlacementFallbackReasons.Unlicensed, PluginLicenseStates.Invalid), (fallback.PlacementFallback!.Reason, fallback.PlacementFallback.Detail));
        Assert.Single(fallback.Instances);
        await AdminAsync(async s => { await s.UnloadAsync(scope); return true; });
    }

    [Fact]
    public async Task The_plugin_api_revision_and_the_placement_contract_version_are_checked()
    {
        var publisher = PackageWebFactory.DevelopmentPublisher;
        // The model-placement capability needs plugin API 1.1: a manifest without the revision is refused before any code runs (already when packing).
        var old = Assert.Throws<PluginPackageException>(() => Package(publisher, manifest: m => m.Replace("\"pluginApiMinorVersion\": 1,", "", StringComparison.Ordinal)));
        Assert.Contains("pluginApiMinorVersion", old.Message, StringComparison.Ordinal);
        // A host that offers plugin API 1.0 only refuses the plugin; this host (1.1) accepts it.
        var manifest = PluginManifestReader.Parse(File.ReadAllBytes(Path.Combine(PluginFolder, PluginPackageArchive.ManifestFileName)), out var error)!;
        Assert.Null(error);
        Assert.Empty(PluginManifestReader.Validate(manifest));
        var host = Core.Versioning.SemanticVersion.Parse("0.9.0");
        Assert.Null(PluginManifestReader.CheckCompatibility(manifest, host, false, PluginSdk.ApiVersion));
        Assert.Contains("needs plugin API 1.1", PluginManifestReader.CheckCompatibility(manifest, host, false, PluginSdk.ApiVersion, 0), StringComparison.Ordinal);
        // The host offers plugin API 1.7 (relation target projects, conditional data delete and live project state in UI callbacks, after 1.6 search
        // reranker, data store, declared permissions, UI contributions and token analytics, 1.5 attachments, 1.3 license format 2 and the reserved 1.4);
        // a 1.1 plugin keeps loading.
        Assert.Equal((1, 7, "1.7"), (PluginSdk.ApiVersion, PluginSdk.ApiMinorVersion, PluginSdk.ApiVersionText));

        // A strategy built for a newer placement contract fails its activation with the reason.
        await InstallAndApproveAsync(Package(publisher, source: s => s.Replace("public int ContractVersion => ModelPlacementApi.Version;", "public int ContractVersion => 99;",
            StringComparison.Ordinal)));
        var plugin = (await OverviewAsync()).GetProperty("plugins").EnumerateArray().Single(p => p.GetProperty("expectedPluginId").GetString() == PluginId);
        Assert.Contains("placement contract 99", plugin.ToString(), StringComparison.Ordinal);
        Assert.Empty(factory.Services.GetRequiredService<PluginRuntime>().PlacementStrategies);
    }
}
