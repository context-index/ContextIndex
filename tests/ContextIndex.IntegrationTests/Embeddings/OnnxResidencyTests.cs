// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The real ONNX provider's residency (needs CONTEXTINDEX_TEST_MODEL_DIR with multilingual-e5-small; fake clock, no sleeps): the last use
/// and the load time follow the calls; an idle-only unload never unloads a model a call runs on (the call is held inside the provider,
/// between acquiring and releasing its sessions) nor one used since the cutoff, an administrator's unload lets the call finish, and the next
/// call loads the model again; a GPU plan whose GPU the chat models need loads on the CPU with the reason and stays there until it is unloaded.
/// </summary>
public sealed class OnnxResidencyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly ManualTimeProvider clock = new(new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero));

    /// <summary>Holds a passage call inside the provider (its throughput report) until <see cref="Release"/>; admits a GPU plan through <see cref="Admitting"/>.</summary>
    private sealed class HoldingPlanner : IEmbeddingDevicePlanner
    {
        private readonly ManualResetEventSlim release = new(true);
        public ManualResetEventSlim Entered { get; } = new(false);
        public EmbeddingDevicePlan Plan { get; set; } = new() { Choice = EmbeddingDeviceChoices.Cpu, Reason = EmbeddingHardwareReasons.ChosenCpu };
        public Func<EmbeddingDevicePlan, EmbeddingDevicePlan>? Admitting { get; set; }
        public int Admitted { get; private set; }
        public long Version => 1;

        public void Hold() => release.Reset();
        public void Release() => release.Set();

        public ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken) => ValueTask.FromResult(Plan);

        public void Measured(EmbeddingProfile profile, EmbeddingSpeedSample sample)
        {
            Entered.Set();
            release.Wait(TimeSpan.FromMinutes(1));
        }

        public EmbeddingDevicePlan Admit(EmbeddingProfile profile, EmbeddingDevicePlan plan)
        {
            Admitted++;
            return Admitting?.Invoke(plan) ?? plan;
        }
    }

    private OnnxEmbeddingProvider Provider(IEmbeddingDevicePlanner planner, out string dir)
    {
        dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR") ?? "";
        Assert.SkipWhen(dir.Length == 0 || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        var profile = ModelCatalog.CreateDefaultProfile();
        profile.Model = Path.GetFileName(dir);
        return new OnnxEmbeddingProvider(profile, Path.GetDirectoryName(dir)!, 2, new EmbeddingOptions(), planner: planner, time: clock);
    }

    private EmbeddingUnloadRequest Idle(DateTimeOffset? notUsedSince = null) =>
        new(new EmbeddingUnloadInfo { Kind = EmbeddingUnloadKinds.Idle, At = clock.GetUtcNow(), IdleMinutes = 15 }, NotUsedSince: notUsedSince);

    [Fact]
    public async Task An_idle_unload_never_unloads_a_model_a_call_runs_on_and_the_next_call_loads_it_again()
    {
        var planner = new HoldingPlanner();
        using var provider = Provider(planner, out _);
        Assert.Equal(EmbeddingResidency.None.Loaded, provider.Residency.Loaded);
        Assert.Null(provider.TryUnload(Idle()));

        await provider.EmbedAsync(["Bestellungen werden nachts archiviert."], EmbeddingPurpose.Query, Ct);
        var loaded = provider.Residency;
        Assert.True(loaded is { Loaded: true, InUse: false });
        Assert.Equal(clock.GetUtcNow(), loaded.LastUsedAt);
        Assert.Equal(clock.GetUtcNow(), loaded.LoadedAt);

        // A passage call is held inside the provider (between taking and releasing its sessions).
        planner.Hold();
        clock.Advance(TimeSpan.FromMinutes(20));
        var passages = OnnxEmbeddingEquivalenceTests.Passages();
        var call = Task.Run(() => provider.EmbedAsync(passages, EmbeddingPurpose.Passage, Ct), Ct);
        Assert.True(planner.Entered.Wait(TimeSpan.FromMinutes(1)), "The call did not reach the provider.");
        Assert.True(provider.Residency.InUse);
        Assert.Null(provider.TryUnload(Idle()));
        Assert.True(provider.Residency.Loaded);

        // An administrator's unload does not wait: the call finishes on its sessions, which are disposed after it.
        var manual = provider.TryUnload(new EmbeddingUnloadRequest(new EmbeddingUnloadInfo { Kind = EmbeddingUnloadKinds.Manual, At = clock.GetUtcNow(), Actor = "admin" }, OnlyIdle: false));
        Assert.NotNull(manual);
        Assert.StartsWith("CPU (", manual.Was, StringComparison.Ordinal);
        Assert.False(provider.Residency.Loaded);
        planner.Release();
        var vectors = await call;
        Assert.Equal(passages.Count, vectors.Count);
        Assert.Equal(EmbeddingUnloadKinds.Manual, provider.Residency.LastUnload!.Kind);

        // The next call loads it again; a use after the cutoff keeps it.
        await provider.EmbedAsync(["again"], EmbeddingPurpose.Query, Ct);
        Assert.True(provider.Residency.Loaded);
        Assert.Null(provider.TryUnload(Idle(notUsedSince: clock.GetUtcNow() - TimeSpan.FromMinutes(15))));
        clock.Advance(TimeSpan.FromMinutes(15));
        var idle = provider.TryUnload(Idle(notUsedSince: clock.GetUtcNow() - TimeSpan.FromMinutes(15)));
        Assert.Equal(EmbeddingUnloadKinds.Idle, idle!.Kind);
        Assert.False(provider.Residency.Loaded);
        Assert.Equal("not loaded", provider.ExecutionStatus);
        Assert.False(provider.Unload());
    }

    [Fact]
    public async Task A_gpu_plan_loads_on_the_cpu_while_the_chat_models_need_that_gpu_and_stays_there_until_it_is_unloaded()
    {
        var gpu = new EmbeddingGpu
        {
            StableId = "uuid:b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2", Name = "NVIDIA GeForce RTX 5080 Laptop GPU", AdapterIndex = 0, Kind = GpuDeviceKind.Discrete,
            DedicatedMemoryBytes = 16L << 30,
        };
        var planner = new HoldingPlanner
        {
            Plan = new EmbeddingDevicePlan { Choice = EmbeddingDeviceChoices.Gpu(gpu), Gpu = gpu, GpuMemoryBytes = 2L << 30 },
            Admitting = plan => EmbeddingGpuArbitration.Admit(plan, 15L << 30, ["local:qwen3-14b"]),
        };
        using var provider = Provider(planner, out _);
        await provider.EmbedAsync(["first"], EmbeddingPurpose.Query, Ct);
        var execution = provider.Execution;
        Assert.False(execution.OnGpu);
        Assert.Equal(EmbeddingHardwareReasons.GpuChatMemory, execution.Reason);
        Assert.Contains("local:qwen3-14b", execution.Detail, StringComparison.Ordinal);
        Assert.Contains("GPU unavailable", execution.Status, StringComparison.Ordinal);
        Assert.Null(provider.Residency.GpuStableId);

        // The decision holds for the loaded sessions: no reload at the next calls.
        var loadedAt = provider.Residency.LoadedAt;
        clock.Advance(TimeSpan.FromMinutes(1));
        await provider.EmbedAsync(["second"], EmbeddingPurpose.Query, Ct);
        Assert.Equal((1, loadedAt), (planner.Admitted, provider.Residency.LoadedAt));
        Assert.Null(provider.TryUnload(new EmbeddingUnloadRequest(new EmbeddingUnloadInfo { Kind = EmbeddingUnloadKinds.GpuForChat, At = clock.GetUtcNow() }, OnGpu: gpu.StableId)));

        // After an unload the next load asks again.
        Assert.True(provider.Unload());
        await provider.EmbedAsync(["third"], EmbeddingPurpose.Query, Ct);
        Assert.Equal(2, planner.Admitted);
    }
}
