// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Modules.Indexing.Engine;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Parallel embedding (embedding device pools): the plugin page's device section - shown only with a device-pool scheduler, its status (active,
/// trial, trial ended), every device with its badges and measurements, the selection with its audit - and the device list under the embedding
/// stage of a run on several devices.
/// </summary>
public sealed class DevicePoolUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ci-device-pool-" + Guid.NewGuid().ToString("N"));
    private readonly MemoryAudit audit = new();
    private readonly Engine engine = new();
    private readonly Settings settings = new();
    private readonly Profiles profiles = new();
    private readonly Embeddings embeddings = new();

    public DevicePoolUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        Directory.CreateDirectory(directory);
        var connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "management.db"), Pooling = false }.ToString();
        using (var db = CreateDb(connectionString)) db.Database.Migrate();
        var services = context.Services;
        services.AddLogging();
        services.AddScoped(_ => CreateDb(connectionString));
        services.AddSingleton<IAuditLog>(audit);
        services.AddSingleton<IEmbeddingProfileStore>(profiles);
        services.AddSingleton<IEmbeddingService>(embeddings);
        services.AddSingleton<ISettingsStore>(settings);
        services.AddSingleton<IIndexingEngineSource>(engine);
        services.AddSingleton<EmbeddingDevicePoolStore>();
        services.AddScoped<EmbeddingDevicePoolService>();
        services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
    }

    public async ValueTask DisposeAsync()
    {
        await context.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(directory, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void Without_a_device_pool_scheduler_the_section_is_not_shown()
    {
        engine.Scheduler = null;
        var cut = context.Render<PluginDevicePoolSection>();
        cut.WaitForState(() => true);
        Assert.Empty(All(cut, "[data-ui-id='admin.ai-models.hardware.device-pool']"));
    }

    [Fact]
    public async Task The_section_lists_every_device_with_its_badges_and_saves_a_selection_with_its_audit()
    {
        engine.License = new PluginLicenseStatus(PluginLicenseStates.Valid, "trial", DateTimeOffset.UtcNow, ValidUntil: DateTimeOffset.UtcNow.AddDays(2.5), Trial: true);
        // The last pool run measured the discrete GPU.
        await context.Services.GetRequiredService<EmbeddingDevicePoolStore>().UpdateAsync(d => d with
        {
            Measurements = [new EmbeddingDevicePoolMeasurement { Model = "multilingual-e5-small-fp16", DeviceId = "gpu:a", TextsPerSecond = 1300, Share = 0.8, Texts = 8000, At = DateTimeOffset.UtcNow }],
        }, "test", Xunit.TestContext.Current.CancellationToken);
        var cut = context.Render<PluginDevicePoolSection>();
        cut.WaitForAssertion(() => Assert.Equal(3, All(cut, "[data-ui-id='admin.ai-models.hardware.device-pool.device']").Count));

        Assert.Contains("Sample scheduler (Acme pool) runs the embedding stage", One(cut, "[data-ui-id='admin.ai-models.hardware.device-pool.status']").TextContent, StringComparison.Ordinal);
        Assert.Contains("days left", One(cut, "[data-testid=device-pool-trial]").TextContent, StringComparison.Ordinal);
        var gpu = One(cut, "[data-ui-id='admin.ai-models.hardware.device-pool.device'][data-ui-key='gpu:a']");
        Assert.Equal(["GPU", "NVIDIA", "Vector space"], gpu.QuerySelectorAll(".ci-pool-badges .ci-badge").Select(b => b.TextContent.Trim()));
        Assert.Contains("Last run: 1,300 texts/s, 80 % of the texts", gpu.TextContent, StringComparison.Ordinal);
        var igpu = One(cut, "[data-ui-id='admin.ai-models.hardware.device-pool.device'][data-ui-key='gpu:b']");
        Assert.Contains("Integrated", igpu.TextContent, StringComparison.Ordinal);
        Assert.Contains("Same vectors", igpu.TextContent, StringComparison.Ordinal);
        Assert.Contains("integrated GPU", In(igpu, "[data-testid=device-pool-warning]").TextContent, StringComparison.Ordinal);
        var npu = One(cut, "[data-ui-id='admin.ai-models.hardware.device-pool.device'][data-ui-key='gpu:npu']");
        Assert.Contains("NPU", npu.TextContent, StringComparison.Ordinal);
        Assert.Contains("not prepared", In(npu, "[data-testid=device-pool-unusable]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Not measured yet", npu.TextContent, StringComparison.Ordinal);
        // All suitable devices: the usable ones are checked, the boxes are locked; nothing to save yet.
        Assert.True(One(cut, "input[data-ui-id='admin.ai-models.hardware.device-pool.all-devices']").HasAttribute("checked"));
        Assert.All(All(cut, "[data-testid=device-pool-device-check]"), c => Assert.True(c.HasAttribute("disabled")));
        Assert.Empty(All(cut, "[data-ui-id='admin.ai-models.hardware.device-pool.save']"));

        // Choose devices: only the integrated GPU.
        await cut.InvokeAsync(() => One(cut, "input[data-ui-id='admin.ai-models.hardware.device-pool.all-devices']").Change(false));
        await cut.InvokeAsync(() => One(cut, "input[data-ui-id='admin.ai-models.hardware.device-pool.device.check'][data-ui-key='gpu:a']").Change(false));
        await cut.InvokeAsync(() => One(cut, "[data-ui-id='admin.ai-models.hardware.device-pool.save']").Click());
        cut.WaitForAssertion(() => Assert.Contains(audit.Events, e => e.Action == "indexing.embedding-device-pool-changed"));
        var changed = audit.Events.Single(e => e.Action == "indexing.embedding-device-pool-changed");
        Assert.Equal("devices: all suitable devices → gpu:b", changed.Details);
        Assert.Equal(["gpu:b"], (await context.Services.GetRequiredService<EmbeddingDevicePoolStore>().GetAsync(Xunit.TestContext.Current.CancellationToken)).Devices);
        cut.WaitForAssertion(() => Assert.False(One(cut, "input[data-ui-id='admin.ai-models.hardware.device-pool.all-devices']").HasAttribute("checked")));
        cut.WaitForAssertion(() => Assert.Empty(All(cut, "[data-ui-id='admin.ai-models.hardware.device-pool.save']")));

        // Back to all devices.
        await cut.InvokeAsync(() => One(cut, "input[data-ui-id='admin.ai-models.hardware.device-pool.all-devices']").Change(true));
        await cut.InvokeAsync(() => One(cut, "[data-ui-id='admin.ai-models.hardware.device-pool.save']").Click());
        cut.WaitForAssertion(() => Assert.Equal(2, audit.Events.Count(e => e.Action == "indexing.embedding-device-pool-changed")));
        Assert.Equal("devices: gpu:b → all suitable devices", audit.Events.Last().Details);
    }

    [Theory]
    [InlineData("de", "Windows setzt eine integrierte GPU zurück")]
    [InlineData("ar", "يعيد Windows ضبط وحدة GPU المدمجة")]
    public void The_reset_warning_of_an_integrated_gpu_is_shown_in_the_users_language(string culture, string expected)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        var cut = context.Render<PluginDevicePoolSection>();
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-testid=device-pool-warning]")));
        var warning = One(cut, "[data-testid=device-pool-warning]").TextContent;
        Assert.Contains(expected, warning, StringComparison.Ordinal);
        Assert.DoesNotContain("Windows resets", warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_overview_keeps_the_english_warning_and_adds_its_stable_code()
    {
        var overview = await context.Services.GetRequiredService<EmbeddingDevicePoolService>()
            .GetOverviewAsync(AccessScope.LocalAdministrator("api"), null, Xunit.TestContext.Current.CancellationToken);
        var igpu = overview.Devices.Single(d => d.Id == "gpu:b");
        Assert.Equal("integrated-gpu-reset", igpu.WarningCode);
        Assert.StartsWith("Windows resets an integrated GPU", igpu.Warning, StringComparison.Ordinal);
        Assert.All(overview.Devices.Where(d => d.Id != "gpu:b"), d => Assert.Null(d.WarningCode));
    }

    [Theory]
    [InlineData("de", "das Modell ist nicht für diese NPU vorbereitet", "das Laden des Modells ist fehlgeschlagen: out of memory")]
    [InlineData("ar", "النموذج غير مُهيّأ لوحدة NPU هذه", "فشل تحميل النموذج: out of memory")]
    public async Task Why_a_device_is_unusable_or_was_left_out_is_shown_in_the_users_language(string culture, string unusable, string leftOut)
    {
        await MeasuredReasonsAsync();
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        var cut = context.Render<PluginDevicePoolSection>();
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-testid=device-pool-last-reason]")));
        Assert.Equal(unusable, One(cut, "[data-testid=device-pool-unusable]").TextContent);
        var reasons = All(cut, "[data-testid=device-pool-last-reason]").Select(e => e.TextContent).ToList();
        Assert.Contains(reasons, r => r.Contains(leftOut, StringComparison.Ordinal));
        // The scheduler plugin's own text stays as it sends it.
        Assert.Contains(reasons, r => r.Contains("slower than the other devices", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_overview_keeps_the_english_reasons_and_adds_their_stable_codes()
    {
        await MeasuredReasonsAsync();
        var overview = await OverviewAsync();
        var npu = overview.Devices.Single(d => d.Id == "gpu:npu");
        Assert.Equal(("the model is not prepared for this NPU", EmbeddingPoolReasons.NpuModelNotPrepared), (npu.UnusableReason, npu.UnusableReasonCode));
        var igpu = overview.Devices.Single(d => d.Id == "gpu:b");
        Assert.Equal(("loading the model failed: out of memory", EmbeddingPoolReasons.LoadFailed), (igpu.LastReason, igpu.LastReasonCode));
        Assert.Null(overview.Devices.Single(d => d.Id == "gpu:a").LastReasonCode);
        Assert.Null(overview.InactiveCode);
        Assert.Null(overview.DevicesUnavailableCode);
    }

    [Theory]
    [InlineData("other-scheduler", "Der Embedding-Scheduler ist 'core.default'; wähle unter Einstellungen › Indizierungsleistung einen Gerätepool-Scheduler (acme.pool/all).")]
    [InlineData("trial-ended", "Die Testphase von Acme pool ist beendet")]
    [InlineData("no-licence", "Acme pool hat keine nutzbare Lizenz (Abgelaufen)")]
    public async Task Why_device_pools_are_not_used_is_shown_in_the_users_language(string code, string expected)
    {
        if (code == EmbeddingPoolInactiveReasons.OtherScheduler) settings.Scheduler = IndexingEngineApi.DefaultSchedulerId;
        else engine.License = new PluginLicenseStatus(code == EmbeddingPoolInactiveReasons.TrialEnded ? PluginLicenseStates.TrialEnded : PluginLicenseStates.Expired, "x", DateTimeOffset.UtcNow);
        Assert.Equal(code, (await OverviewAsync()).InactiveCode);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        var cut = context.Render<PluginDevicePoolSection>();
        cut.WaitForAssertion(() => Assert.Contains(expected, One(cut, "[data-testid=device-pool-inactive]").TextContent, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("openai", true, "no-local-model", "Gerätepools brauchen ein lokales Embedding-Modell (ONNX).")]
    [InlineData("onnx", false, "model-not-supported", "Dieses Embedding-Modell kann nicht auf mehreren Geräten gleichzeitig laufen.")]
    public async Task Why_no_devices_are_listed_is_shown_in_the_users_language(string provider, bool pools, string code, string expected)
    {
        profiles.Provider = provider;
        embeddings.Pools = pools;
        var overview = await OverviewAsync();
        Assert.Equal(code, overview.DevicesUnavailableCode);
        Assert.Equal(EmbeddingPoolDevicesUnavailable.Describe(code), overview.DevicesUnavailable);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        var cut = context.Render<PluginDevicePoolSection>();
        cut.WaitForAssertion(() => Assert.Equal(expected, One(cut, "[data-testid=device-pool-unavailable]").TextContent));
    }

    private Task<EmbeddingDevicePoolOverview> OverviewAsync() => context.Services.GetRequiredService<EmbeddingDevicePoolService>()
        .GetOverviewAsync(AccessScope.LocalAdministrator("api"), null, Xunit.TestContext.Current.CancellationToken);

    /// <summary>The last run refused the integrated GPU for a host reason and the discrete one for the scheduler's.</summary>
    private Task MeasuredReasonsAsync() => context.Services.GetRequiredService<EmbeddingDevicePoolStore>().UpdateAsync(d => d with
    {
        Measurements =
        [
            new EmbeddingDevicePoolMeasurement { Model = "multilingual-e5-small-fp16", DeviceId = "gpu:b", State = "refused", Reason = "loading the model failed: out of memory", At = DateTimeOffset.UtcNow },
            new EmbeddingDevicePoolMeasurement { Model = "multilingual-e5-small-fp16", DeviceId = "gpu:a", State = "refused", Reason = "slower than the other devices", At = DateTimeOffset.UtcNow },
        ],
    }, "test", Xunit.TestContext.Current.CancellationToken);

    [Fact]
    public void After_the_trial_the_section_says_why_one_device_runs_and_keeps_the_selection()
    {
        engine.License = new PluginLicenseStatus(PluginLicenseStates.TrialEnded, "trial ended", DateTimeOffset.UtcNow, Trial: true);
        var cut = context.Render<PluginDevicePoolSection>();
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-testid=device-pool-inactive]")));
        Assert.Contains("trial of Acme pool has ended", One(cut, "[data-testid=device-pool-inactive]").TextContent, StringComparison.Ordinal);
        Assert.Contains("selection is kept", One(cut, "[data-testid=device-pool-inactive]").TextContent, StringComparison.Ordinal);
        Assert.Equal(3, All(cut, "[data-ui-id='admin.ai-models.hardware.device-pool.device']").Count);
    }

    [Fact]
    public void A_run_on_several_devices_shows_each_devices_throughput_busy_share_and_state()
    {
        var progress = new IndexProgress
        {
            RunId = Guid.NewGuid(), ProjectId = "shop", Phase = IndexPhases.Embedding, EmbeddingsDone = 4000, EmbeddingsTotal = 10_000, OverallPercent = 40,
            Stages =
            [
                new IndexStageProgress(IndexStages.Embed, IndexStageStates.Running, 4000, 10_000, 410, 15, 4, "texts")
                {
                    Devices =
                    [
                        new IndexDeviceProgress("gpu:a", "NVIDIA GeForce RTX 5080 Laptop GPU", "gpu", "active", 3200, 300, 0.78, 4) { Share = 0.8 },
                        new IndexDeviceProgress("gpu:npu", "NPU Compute Accelerator Device", "npu", "active", 600, 60, 0.95, 1) { Share = 0.15 },
                        new IndexDeviceProgress("gpu:b", "AMD Radeon 890M", "gpu", "failed", 200, null, null, 1, "device reset") { Share = 0.05 },
                        new IndexDeviceProgress("cpu", "CPU", "cpu", "refused", 0, null, null, 0, "too slow for this model"),
                    ],
                },
            ],
        };
        var cut = context.Render<IndexProgressView>(p => p.Add(v => v.Progress, progress));
        var rows = All(cut, "[data-ui-id='indexing.indexing-now.progress.stage.devices.device']");
        Assert.Equal(["gpu:a", "gpu:npu", "gpu:b", "cpu"], rows.Select(r => r.GetAttribute("data-ui-key")));
        Assert.Contains("300", In(rows[0], "[data-testid=pool-device-rate]").TextContent, StringComparison.Ordinal);
        Assert.Contains("80 % of the texts", In(rows[0], "[data-testid=pool-device-rate]").TextContent, StringComparison.Ordinal);
        Assert.Contains("4 sessions", In(rows[0], "[data-testid=pool-device-note]").TextContent, StringComparison.Ordinal);
        Assert.Contains("NPU", rows[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("Failed, its work moved to the other devices: device reset", In(rows[2], "[data-testid=pool-device-note]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Not used: too slow", In(rows[3], "[data-testid=pool-device-note]").TextContent, StringComparison.Ordinal);
        Assert.Equal("failed", rows[2].GetAttribute("data-state"));

        // A host reason of the run is shown in the user's language.
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        var german = context.Render<IndexProgressView>(p => p.Add(v => v.Progress, progress with
        {
            Stages = [progress.Stages[0] with { Devices = [new IndexDeviceProgress("cpu", "CPU", "cpu", "refused", 0, null, null, 0, "left out by the scheduler")] }],
        }));
        Assert.Equal("Nicht verwendet: vom Scheduler ausgelassen", One(german, "[data-testid=pool-device-note]").TextContent.Trim());
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");

        // A run on one device has no device list.
        var single = context.Render<IndexProgressView>(p => p.Add(v => v.Progress, progress with
        {
            Stages = [new IndexStageProgress(IndexStages.Embed, IndexStageStates.Running, 4000, 10_000, 410, 15, 4, "texts")],
        }));
        Assert.Empty(All(single, "[data-ui-id='indexing.indexing-now.progress.stage.devices']"));
    }

    private static AngleSharp.Dom.IElement In(AngleSharp.Dom.IElement element, string selector) =>
        element.QuerySelector(selector) ?? throw new Xunit.Sdk.XunitException($"No element '{selector}' in {element.OuterHtml}");

    private static ContextIndexDbContext CreateDb(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ContextIndexDbContext>();
        new SqliteProviderModule().ConfigureDbContext(options, connectionString);
        options.UseOpenIddict();
        options.ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, ProviderAwareModelCacheKeyFactory>();
        return new ContextIndexDbContext(options.Options);
    }

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    private sealed class MemoryAudit : IAuditLog
    {
        private readonly ConcurrentQueue<AuditEvent> events = new();
        public IReadOnlyList<AuditEvent> Events => events.ToList();

        public Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
        {
            events.Enqueue(auditEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class Settings : ISettingsStore
    {
        public string Scheduler { get; set; } = PoolScheduler.SchedulerId;
        public Task<SystemSettings> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(new SystemSettings { EmbeddingScheduler = Scheduler });
        public Task SaveAsync(SystemSettings settings, string? actor, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class Profiles : IEmbeddingProfileStore
    {
        private readonly List<EmbeddingProfile> profiles = [new() { Id = "local", DisplayName = "Local", Provider = "onnx", Model = "multilingual-e5-small-fp16", IsDefault = true }];
        public string Provider { set => profiles[0] = new() { Id = "local", DisplayName = "Local", Provider = value, Model = "multilingual-e5-small-fp16", IsDefault = true }; }
        public Task<IReadOnlyList<EmbeddingProfile>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<EmbeddingProfile>>(profiles);
        public Task<EmbeddingProfile?> GetAsync(string id, CancellationToken cancellationToken = default) => Task.FromResult(profiles.FirstOrDefault(p => p.Id == id));
        public Task<EmbeddingProfile?> GetDefaultAsync(CancellationToken cancellationToken = default) => Task.FromResult<EmbeddingProfile?>(profiles[0]);
        public Task SaveAsync(EmbeddingProfile profile, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DeleteAsync(string id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class Engine : IIndexingEngineSource
    {
        public IEmbeddingWorkScheduler? Scheduler { get; set; } = new PoolScheduler();
        public PluginLicenseStatus? License { get; set; } = new(PluginLicenseStates.Valid, "ok", DateTimeOffset.UtcNow);
        public IReadOnlyList<EmbeddingSchedulerRegistration> Schedulers => Scheduler is null ? [] : [new("acme.pool", "Acme pool", Scheduler, true, () => License)];
        public IReadOnlyList<ProgressObserverRegistration> Observers => [];
    }

    private sealed class PoolScheduler : IEmbeddingDevicePoolScheduler
    {
        public const string SchedulerId = "acme.pool/all";
        public string Id => SchedulerId;
        public string DisplayName => "Sample scheduler";
        public int ContractVersion => IndexingEngineApi.Version;
        public EmbeddingDevicePoolPlan? PlanDevices(EmbeddingDevicePoolRequest request) => null;
        public EmbeddingSchedulePlan Plan(EmbeddingScheduleRequest request) => EmbeddingSchedulePlan.Automatic;
        public string? Route(EmbeddingBatchRoutingRequest request) => null;
    }

    private sealed class Embeddings : IEmbeddingService
    {
        private readonly PoolProvider provider = new();
        public bool Pools { set => provider.SupportsDevicePools = value; }
        public Task<IEmbeddingProvider?> GetProviderForProjectAsync(string projectId, CancellationToken cancellationToken) => Task.FromResult<IEmbeddingProvider?>(provider);
        public Task<IEmbeddingProvider?> GetProviderAsync(string profileId, CancellationToken cancellationToken) => Task.FromResult<IEmbeddingProvider?>(provider);
        public Task<IReadOnlyCollection<string>> GetActiveModelKeysAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyCollection<string>>([provider.ModelKey]);
        public void Invalidate() { }
    }

    /// <summary>A local model that can run on a discrete GPU (the vector space's device), an integrated GPU and an NPU it is not prepared for.</summary>
    private sealed class PoolProvider : IEmbeddingProvider, IEmbeddingDevicePoolSource
    {
        public string ModelKey => "onnx:multilingual-e5-small-fp16@default";
        public bool SupportsDevicePools { get; set; } = true;
        public int Dimensions => 384;
        public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingAvailability(true, "ok"));
        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<EmbeddingPoolCandidates> ListPoolDevicesAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingPoolCandidates("multilingual-e5-small-fp16", "fp16", 0.999,
        [
            new EmbeddingPoolDevice("gpu:a", EmbeddingPoolDeviceKinds.Gpu, "NVIDIA GeForce RTX 5080 Laptop GPU") { Vendor = "NVIDIA", Reference = true, Consistent = true, MinCosine = 1, DefaultSessions = 4 },
            new EmbeddingPoolDevice("gpu:b", EmbeddingPoolDeviceKinds.Gpu, "AMD Radeon 890M Graphics")
            {
                Vendor = "AMD", Integrated = true, Consistent = true, MinCosine = 0.999998,
                Warning = EmbeddingPoolWarnings.Describe(EmbeddingPoolWarnings.IntegratedGpuReset),
            },
            new EmbeddingPoolDevice("gpu:npu", EmbeddingPoolDeviceKinds.Npu, "NPU Compute Accelerator Device") { Vendor = "AMD", Usable = false, UnusableReason = "the model is not prepared for this NPU" },
        ]));

        public Task<IEmbeddingDevicePool> OpenPoolAsync(IReadOnlyList<EmbeddingPoolDeviceUse> devices, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
