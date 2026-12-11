// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// A local model as the idle unload and the GPU neighbor see it, without ONNX Runtime: <see cref="Use"/> holds a call (in use until the
/// returned scope is disposed), the clock is the test's; <see cref="TryUnload"/> decides under one lock like the real provider.
/// </summary>
public sealed class FakeResidentModel(EmbeddingProfile profile, TimeProvider time) : IEmbeddingProvider, IResidentEmbeddingModel
{
    private readonly Lock sync = new();
    private readonly TimeProvider clock = time;
    private bool loaded;
    private int users;
    private DateTimeOffset? lastUsedAt, loadedAt;
    private EmbeddingUnloadInfo? lastUnload;

    /// <summary>The GPU the model is loaded on (null: the CPU).</summary>
    public EmbeddingGpu? Gpu { get; set; }
    public int Loads { get; private set; }
    public string Model => profile.Model;
    public string ModelKey => profile.ModelKey;
    public int Dimensions => 4;

    public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingAvailability(true, "ok"));

    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
    {
        using (Use()) return Task.FromResult<IReadOnlyList<float[]>>(inputs.Select(_ => new float[] { 1, 0, 0, 0 }).ToArray());
    }

    /// <summary>Starts a call (loading the model when needed); it runs until the scope is disposed.</summary>
    public IDisposable Use()
    {
        lock (sync)
        {
            if (!loaded)
            {
                loaded = true;
                loadedAt = clock.GetUtcNow();
                Loads++;
            }
            users++;
            lastUsedAt = clock.GetUtcNow();
        }
        return new Call(this);
    }

    private sealed class Call(FakeResidentModel owner) : IDisposable
    {
        private int done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref done, 1) != 0) return;
            lock (owner.sync)
            {
                owner.users--;
                owner.lastUsedAt = owner.clock.GetUtcNow();
            }
        }
    }

    private EmbeddingExecution Execution => !loaded ? new EmbeddingExecution()
        : Gpu is { } gpu ? new EmbeddingExecution { Loaded = true, OnGpu = true, AdapterIndex = gpu.AdapterIndex, DeviceName = gpu.Name, Status = $"DirectML (GPU {gpu.AdapterIndex}: {gpu.Name})" }
        : new EmbeddingExecution { Loaded = true, Threads = 4, Status = "CPU (4 threads)" };

    private EmbeddingDevicePlan Plan => new()
    {
        Choice = Gpu is null ? EmbeddingDeviceChoices.Cpu : EmbeddingDeviceChoices.Gpu(Gpu), Gpu = Gpu, GpuMemoryBytes = Gpu is null ? 0 : 1L << 30,
    };

    public EmbeddingResidency Residency
    {
        get
        {
            lock (sync) return new EmbeddingResidency(loaded, users > 0, lastUsedAt, loaded ? loadedAt : null, loaded ? Plan : null, Execution, lastUnload);
        }
    }

    public EmbeddingUnloadInfo? TryUnload(EmbeddingUnloadRequest request)
    {
        lock (sync)
        {
            if (!loaded || (request.OnlyIdle && users > 0)) return null;
            if (request.NotUsedSince is { } since && lastUsedAt > since) return null;
            if (request.OnGpu is { } id && Gpu?.StableId != id) return null;
            var info = request.Reason with { Was = Execution.Status };
            loaded = false;
            lastUnload = info;
            return info;
        }
    }
}

/// <summary>Creates <see cref="FakeResidentModel"/>s for the "onnx" profiles (the built-in provider's id) and keeps them by profile.</summary>
public sealed class FakeResidentModelFactory(TimeProvider clock) : IEmbeddingProviderFactory
{
    public Dictionary<string, FakeResidentModel> Models { get; } = new(StringComparer.Ordinal);
    public string ProviderId => "onnx";
    public string DisplayName => "Fake local model";

    public IEmbeddingProvider Create(EmbeddingProfile profile, EmbeddingProviderContext context) => Models[profile.Id] = new FakeResidentModel(profile, clock);
}

/// <summary>
/// The idle unload of local embedding models (fake clock, no sleeps): a model is unloaded after the idle time without use and audited as the
/// system with the reason; a model a call runs on, or one used since, stays; the idle time comes from the Hardware tab (audited, validated,
/// 0 never) or else <c>ContextIndex:Embeddings:IdleUnloadMinutes</c>; the next use loads the model again. The GPU neighbor releases only idle
/// models on the GPU a chat model needs (audited), and the arbitration rules decide deterministically.
/// </summary>
public sealed class EmbeddingIdleUnloadTests(EmbeddingIdleUnloadTests.Fixture fixture) : IClassFixture<EmbeddingIdleUnloadTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public async ValueTask InitializeAsync()
        {
            await EnsureAdminAsync();
            using var scope = Services.CreateScope();
            var profiles = scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>();
            foreach (var id in new[] { "iu-a", "iu-b", "iu-c", "iu-gpu", "iu-busy" })
                await profiles.SaveAsync(ModelCatalog.CreateProfile(ModelCatalog.Find(ModelCatalog.DefaultModelId)!, id, "Idle " + id));
        }

        public Task<HttpClient> AdminAsync() => LoginAsync("admin", AdminPassword);
    }

    private static readonly DateTimeOffset Start = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly EmbeddingGpu Rtx = new()
    {
        StableId = "uuid:b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2", Name = "NVIDIA GeForce RTX 5080 Laptop GPU", AdapterIndex = 0, Kind = GpuDeviceKind.Discrete,
        DedicatedMemoryBytes = 16L << 30,
    };

    private readonly ManualTimeProvider clock = new(Start);

    private (EmbeddingService Service, FakeResidentModelFactory Factory) Embeddings()
    {
        var factory = new FakeResidentModelFactory(clock);
        return (new EmbeddingService(fixture.Services.GetRequiredService<IServiceScopeFactory>(), [factory], fixture.Services.GetRequiredService<IDataPaths>()), factory);
    }

    private EmbeddingIdleUnloader Unloader(EmbeddingService embeddings, ContextIndexOptions? options = null) =>
        new(embeddings, fixture.Services.GetRequiredService<EmbeddingHardwareStore>(), options ?? fixture.Services.GetRequiredService<ContextIndexOptions>(),
            fixture.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<EmbeddingIdleUnloader>.Instance, clock);

    private async Task<List<AuditEvent>> AuditAsync(string action, string target)
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == action && a.Target == target).OrderBy(a => a.Id).ToListAsync(Ct);
    }

    private async Task SetIdleAsync(int? minutes)
    {
        using var scope = fixture.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<EmbeddingHardwareService>().SetIdleUnloadAsync(WebTestFactory.Admin, minutes, Ct);
    }

    [Fact]
    public async Task An_idle_model_is_unloaded_after_the_idle_time_audited_as_the_system_and_loaded_again_at_its_next_use()
    {
        await SetIdleAsync(null);
        var (embeddings, factory) = Embeddings();
        var unloader = Unloader(embeddings);
        Assert.Equal(EmbeddingIdlePolicy.DefaultMinutes, await unloader.MinutesAsync(Ct));
        var provider = (await embeddings.GetProviderAsync("iu-a", Ct))!;
        await provider.EmbedAsync(["order cancelled"], EmbeddingPurpose.Query, Ct);
        var model = factory.Models["iu-a"];
        Assert.True(model.Residency.Loaded);

        clock.Advance(TimeSpan.FromMinutes(14));
        Assert.Empty(await unloader.UnloadIdleAsync(Ct));
        Assert.True(model.Residency.Loaded);

        clock.Advance(TimeSpan.FromMinutes(1));
        var (profileId, unload) = Assert.Single(await unloader.UnloadIdleAsync(Ct));
        Assert.Equal("iu-a", profileId);
        Assert.Equal((EmbeddingUnloadKinds.Idle, 15, "system", "CPU (4 threads)"), (unload.Kind, unload.IdleMinutes, unload.Actor, unload.Was));
        Assert.False(model.Residency.Loaded);
        Assert.Equal(EmbeddingUnloadKinds.Idle, model.Residency.LastUnload!.Kind);
        var entry = Assert.Single(await AuditAsync("embedding-profile.model-unloaded", "iu-a"));
        Assert.Equal(("system", AuditChannels.System), (entry.Actor, entry.Channel));
        Assert.Equal($"{ModelCatalog.DefaultModelId}: loaded, CPU (4 threads) → not loaded; reason: idle (15 min without use)", entry.Details);

        // Nothing is unloaded twice; the next use loads the model again.
        clock.Advance(TimeSpan.FromHours(1));
        Assert.Empty(await unloader.UnloadIdleAsync(Ct));
        await provider.EmbedAsync(["order cancelled"], EmbeddingPurpose.Query, Ct);
        Assert.True(model.Residency.Loaded);
        Assert.Equal(2, model.Loads);
    }

    [Fact]
    public async Task A_model_a_call_runs_on_is_never_unloaded_and_the_idle_time_counts_from_the_end_of_the_last_call()
    {
        await SetIdleAsync(null);
        var (embeddings, factory) = Embeddings();
        var unloader = Unloader(embeddings);
        await embeddings.GetProviderAsync("iu-busy", Ct);
        var model = factory.Models["iu-busy"];
        var call = model.Use();
        clock.Advance(TimeSpan.FromHours(3));
        Assert.Empty(await unloader.UnloadIdleAsync(Ct));
        Assert.True(model.Residency is { Loaded: true, InUse: true });

        // The call ends now: the idle time starts again.
        call.Dispose();
        Assert.Empty(await unloader.UnloadIdleAsync(Ct));
        clock.Advance(TimeSpan.FromMinutes(14) + TimeSpan.FromSeconds(59));
        Assert.Empty(await unloader.UnloadIdleAsync(Ct));
        Assert.Equal(Start + TimeSpan.FromHours(3) + TimeSpan.FromMinutes(15), model.Residency.UnloadsAt(15));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Single(await unloader.UnloadIdleAsync(Ct));

        // A call that starts after the check decided (the race): the model's own lock refuses an unload of a model used since the cutoff.
        model.Use().Dispose();
        var cutoff = clock.GetUtcNow() - TimeSpan.FromMinutes(1);
        Assert.Null(model.TryUnload(new EmbeddingUnloadRequest(new EmbeddingUnloadInfo { Kind = EmbeddingUnloadKinds.Idle, At = clock.GetUtcNow() }, NotUsedSince: cutoff)));
        Assert.True(model.Residency.Loaded);
    }

    [Fact]
    public async Task The_idle_time_of_the_hardware_tab_applies_is_audited_and_validated_and_zero_never_unloads()
    {
        var admin = await fixture.AdminAsync();
        var set = await admin.PutAsJsonAsync("/api/v1/admin/embedding-hardware/idle-unload", new { minutes = 0 }, Ct);
        Assert.Equal(HttpStatusCode.OK, set.StatusCode);
        var (embeddings, factory) = Embeddings();
        var unloader = Unloader(embeddings);
        await (await embeddings.GetProviderAsync("iu-b", Ct))!.EmbedAsync(["x"], EmbeddingPurpose.Query, Ct);
        clock.Advance(TimeSpan.FromDays(30));
        Assert.Empty(await unloader.UnloadIdleAsync(Ct));

        await admin.PutAsJsonAsync("/api/v1/admin/embedding-hardware/idle-unload", new { minutes = 5 }, Ct);
        Assert.Equal(5, await unloader.MinutesAsync(Ct));
        Assert.Single(await unloader.UnloadIdleAsync(Ct));
        Assert.False(factory.Models["iu-b"].Residency.Loaded);

        // Out of range is refused; null goes back to the configured default.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/v1/admin/embedding-hardware/idle-unload", new { minutes = -1 }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/v1/admin/embedding-hardware/idle-unload", new { minutes = 10081 }, Ct)).StatusCode);
        var reset = await (await admin.PutAsJsonAsync("/api/v1/admin/embedding-hardware/idle-unload", new { minutes = (int?)null }, Ct))
            .Content.ReadFromJsonAsync<EmbeddingIdleUnloadResult>(Ct);
        Assert.Equal((null, 15, true), (reset!.Own, reset.Minutes, reset.Changed));
        var overview = System.Text.Json.JsonDocument.Parse(await admin.GetStringAsync("/api/v1/admin/embedding-hardware", Ct)).RootElement;
        // The own value is null (left out of the JSON): the configured default applies.
        Assert.Equal((15, false, 15, true), (overview.GetProperty("idleUnloadMinutes").GetInt32(), overview.TryGetProperty("idleUnloadOwn", out var own) && own.ValueKind != System.Text.Json.JsonValueKind.Null,
            overview.GetProperty("idleUnloadConfigured").GetInt32(), overview.GetProperty("shareGpuWithChat").GetBoolean()));

        using var scope = fixture.Services.CreateScope();
        var changes = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == "embedding-hardware.idle-unload-changed").OrderBy(a => a.Id).Select(a => a.Details).ToListAsync(Ct);
        Assert.Contains("default (15 min) → never", changes);
        Assert.Contains("never → 5 min", changes);
        Assert.Contains("5 min → default (15 min)", changes);
        await fixture.CreateUserAsync("iu-reader", ContextIndex.Core.Security.Roles.Reader);
        var readerClient = await fixture.LoginAsync("iu-reader", WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await readerClient.PutAsJsonAsync("/api/v1/admin/embedding-hardware/idle-unload", new { minutes = 1 }, Ct)).StatusCode);
    }

    [Fact]
    public async Task The_configured_idle_time_applies_without_an_own_value_and_is_clamped()
    {
        await SetIdleAsync(null);
        var (embeddings, _) = Embeddings();
        var options = new ContextIndexOptions { Embeddings = new EmbeddingOptions { IdleUnloadMinutes = -3 } };
        Assert.Equal(0, await Unloader(embeddings, options).MinutesAsync(Ct));
        options.Embeddings.IdleUnloadMinutes = 99_999;
        Assert.Equal(EmbeddingIdlePolicy.MaxMinutes, await Unloader(embeddings, options).MinutesAsync(Ct));
        Assert.Null(EmbeddingHardwareStore.Read("""{"idleUnloadMinutes":-7}""").IdleUnloadMinutes);
        Assert.Equal(30, EmbeddingHardwareStore.Read("""{"idleUnloadMinutes":30}""").IdleUnloadMinutes);
    }

    [Fact]
    public async Task The_gpu_neighbor_releases_only_idle_models_on_the_gpu_a_chat_model_needs_and_audits_it()
    {
        var (embeddings, factory) = Embeddings();
        var services = new ServiceCollection().AddSingleton(embeddings).BuildServiceProvider();
        var options = new ContextIndexOptions();
        var neighbor = new EmbeddingGpuNeighbor(services, options, fixture.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<EmbeddingGpuNeighbor>.Instance, clock);
        await embeddings.GetProviderAsync("iu-gpu", Ct);
        await embeddings.GetProviderAsync("iu-c", Ct);
        var onGpu = factory.Models["iu-gpu"];
        onGpu.Gpu = Rtx;
        onGpu.Use().Dispose();
        factory.Models["iu-c"].Use().Dispose();
        var resident = Assert.Single(neighbor.Resident());
        Assert.Equal(("iu-gpu", Rtx.StableId, 1L << 30, true), (resident.Id, resident.DeviceId, resident.Bytes, resident.Idle));

        // In use: listed as not idle and never released.
        var call = onGpu.Use();
        Assert.False(Assert.Single(neighbor.Resident()).Idle);
        Assert.Empty(await neighbor.ReleaseIdleAsync(Rtx.StableId, "local:qwen3-4b", Ct));
        call.Dispose();

        // Another GPU: nothing; switched off: nothing.
        Assert.Empty(await neighbor.ReleaseIdleAsync("uuid:other", "local:qwen3-4b", Ct));
        var off = new EmbeddingGpuNeighbor(services, new ContextIndexOptions { Embeddings = new EmbeddingOptions { ShareGpuWithChat = false } },
            fixture.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<EmbeddingGpuNeighbor>.Instance, clock);
        Assert.Empty(off.Resident());
        Assert.Empty(await off.ReleaseIdleAsync(Rtx.StableId, "local:qwen3-4b", Ct));

        var released = Assert.Single(await neighbor.ReleaseIdleAsync(Rtx.StableId, "local:qwen3-4b", Ct));
        Assert.Equal(("iu-gpu", 1L << 30), (released.Id, released.Bytes));
        Assert.False(onGpu.Residency.Loaded);
        Assert.True(factory.Models["iu-c"].Residency.Loaded);
        Assert.Equal((EmbeddingUnloadKinds.GpuForChat, "local:qwen3-4b", Rtx.Name), (onGpu.Residency.LastUnload!.Kind, onGpu.Residency.LastUnload.ForModel, onGpu.Residency.LastUnload.DeviceName));
        var entry = Assert.Single(await AuditAsync("embedding-profile.model-unloaded", "iu-gpu"));
        Assert.Equal("system", entry.Actor);
        Assert.Contains("→ not loaded; reason: GPU memory for the chat model local:qwen3-4b on NVIDIA GeForce RTX 5080 Laptop GPU", entry.Details, StringComparison.Ordinal);
        Assert.Empty(neighbor.Resident());
    }

    // ------------------------------------------------------------------ arbitration (pure)

    private static EmbeddingDevicePlan GpuPlan(EmbeddingGpu gpu, long bytes) =>
        new() { Choice = EmbeddingDeviceChoices.Gpu(gpu), Gpu = gpu, GpuMemoryBytes = bytes, GpuRecommended = true };

    [Fact]
    public void An_embedding_model_loads_on_the_cpu_only_when_the_chat_models_on_its_gpu_leave_it_too_little_room()
    {
        var plan = GpuPlan(Rtx, EmbeddingHardwareResolver.GpuMemoryNeeded(600L << 20));
        // No chat model there, or room next to it: the plan stays.
        Assert.Same(plan, EmbeddingGpuArbitration.Admit(plan, 0, []));
        Assert.Same(plan, EmbeddingGpuArbitration.Admit(plan, 10L << 30, ["local:qwen3-4b"]));
        // 14 GB of 16 GB reserved (1.6 GB kept free): about 1.4 GB needed does not fit.
        var cpu = EmbeddingGpuArbitration.Admit(plan, 14L << 30, ["local:qwen3-14b"]);
        Assert.Null(cpu.Gpu);
        Assert.Equal(EmbeddingHardwareReasons.GpuChatMemory, cpu.Reason);
        Assert.Contains("local:qwen3-14b", cpu.Detail, StringComparison.Ordinal);
        Assert.Equal("cpu", cpu.PlacementKey);
        // Unknown sizes never move a model; a CPU plan stays a CPU plan.
        var unknown = plan with { GpuMemoryBytes = 0 };
        Assert.Same(unknown, EmbeddingGpuArbitration.Admit(unknown, 16L << 30, ["x"]));
        var onCpu = new EmbeddingDevicePlan { Choice = EmbeddingDeviceChoices.Cpu, Reason = EmbeddingHardwareReasons.ChosenCpu };
        Assert.Same(onCpu, EmbeddingGpuArbitration.Admit(onCpu, 16L << 30, ["x"]));
        // An integrated GPU counts the shared system memory it can use.
        var integrated = new EmbeddingGpu
        {
            StableId = "uuid:a1", Name = "AMD Radeon(TM) 890M Graphics", AdapterIndex = 1, Kind = GpuDeviceKind.Integrated,
            DedicatedMemoryBytes = 512L << 20, SharedMemoryBytes = 16L << 30,
        };
        var small = GpuPlan(integrated, 1L << 30);
        Assert.Same(small, EmbeddingGpuArbitration.Admit(small, 8L << 30, ["local:a"]));
        Assert.Null(EmbeddingGpuArbitration.Admit(small, 15L << 30, ["local:a"]).Gpu);
        Assert.True(EmbeddingHardwareReasons.IsFallback(EmbeddingHardwareReasons.GpuChatMemory));
        Assert.Contains(EmbeddingHardwareReasons.GpuChatMemory, EmbeddingHardwareReasons.All);
    }

    private static GpuDevice Device(string id, string name, GpuDeviceKind kind = GpuDeviceKind.Discrete, long memory = 16L << 30) =>
        new() { Index = 0, Name = name, Kind = kind, MemoryBytes = memory, FreeMemoryBytes = memory, Uuid = id, VendorId = 0x10DE, ApiVersion = "1.4.0" };

    [Fact]
    public void A_chat_model_releases_idle_neighbors_only_when_it_does_not_fit_into_the_free_memory_of_their_gpu()
    {
        var rtx = Device("b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2", "RTX");
        var measured = Start;
        var budget = new DeviceBudget(rtx, 0, 10L << 30, true, MeasuredAt: measured);
        var idle = new GpuNeighborModel("p", "e5", rtx.StableId, 2L << 30, true, measured - TimeSpan.FromMinutes(5));
        // Fits into 10 GB free (minus the reserve and the compute buffers): nothing is released.
        Assert.False(GpuNeighborArbitration.ShouldRelease(6L << 30, budget, 0, [idle]));
        // Does not fit: the idle neighbor on that GPU is released.
        Assert.True(GpuNeighborArbitration.ShouldRelease(12L << 30, budget, 0, [idle]));
        // Its own old instances there count as free.
        Assert.False(GpuNeighborArbitration.ShouldRelease(12L << 30, budget, 4L << 30, [idle]));
        // In use, or on another GPU: never.
        Assert.False(GpuNeighborArbitration.ShouldRelease(12L << 30, budget, 0, [idle with { Idle = false }]));
        Assert.False(GpuNeighborArbitration.ShouldRelease(12L << 30, budget, 0, [idle with { DeviceId = "uuid:other" }]));
        // A neighbor loaded after the free memory was measured is not in it yet: it is subtracted.
        var late = idle with { LoadedAt = measured + TimeSpan.FromSeconds(1), Bytes = 4L << 30 };
        Assert.True(GpuNeighborArbitration.ShouldRelease(6L << 30, budget, 0, [late]));
        Assert.True(GpuNeighborArbitration.ShouldRelease(1, budget with { FreeBytes = 0 }, 0, [idle]));
        Assert.False(GpuNeighborArbitration.ShouldRelease(0, budget, 0, [idle]));
    }

    [Fact]
    public void The_automatic_device_is_the_one_the_chat_runtime_would_choose()
    {
        var igpu = Device("a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1", "AMD Radeon(TM) 890M Graphics", GpuDeviceKind.Integrated, 32L << 30);
        var small = Device("c3c3c3c3c3c3c3c3c3c3c3c3c3c3c3c3", "RTX 4060", memory: 8L << 30);
        var big = Device("b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2", "RTX 5080");
        var budgets = new List<DeviceBudget>
        {
            new(igpu, 0, 30L << 30, true), new(small, 0, 7L << 30, true), new(big, 0, 12L << 30, true),
        };
        Assert.Equal(big.StableId, GpuNeighborArbitration.AutomaticDevice(budgets, null)!.StableId);
        Assert.Equal(small.StableId, GpuNeighborArbitration.AutomaticDevice(budgets, "RTX 4060")!.StableId);
        Assert.Equal(small.StableId, GpuNeighborArbitration.AutomaticDevice([budgets[0], budgets[1], budgets[2] with { Usable = false }], null)!.StableId);
        // Integrated plus nothing else, and CPU only (no budgets).
        Assert.Equal(igpu.StableId, GpuNeighborArbitration.AutomaticDevice([budgets[0]], null)!.StableId);
        Assert.Null(GpuNeighborArbitration.AutomaticDevice([], null));
    }
}
