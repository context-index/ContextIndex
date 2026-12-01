// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.UsageStatistics;

/// <summary>
/// The placement signals of the usage statistics end to end: real loads in the shared model runtime (fake backend with two GPUs) store their
/// classes with the load event; the hourly buckets count them (outcome, choice, size class, no single GPU fit, fits the GPUs combined), the
/// preview and the sent report carry them without GPU or model names, nothing is collected while the statistics are off, and the snapshot
/// counts the installed chat models per placement setting.
/// </summary>
public sealed class ModelPlacementUsageTests
{
    private const long Gb = 1L << 30;
    private static readonly DateTimeOffset Start = new(2026, 11, 20, 10, 20, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Hour10 = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly ChatModelRef Alpha = new(FakeResidentBackend.ProviderName, "alpha");
    private static readonly ChatModelRef Beta = new(FakeResidentBackend.ProviderName, "beta");

    // GPU names and ids that must never reach a report.
    private const string GpuNameA = "Sentinel Card A";
    private const string GpuNameB = "Sentinel Card B";
    private static readonly GpuDevice GpuA = new()
    {
        Index = 0, Name = GpuNameA, Kind = GpuDeviceKind.Discrete, MemoryBytes = 12 * Gb, FreeMemoryBytes = 12 * Gb, Uuid = "5e5e5e5e5e5e5e5e5e5e5e5e5e5e5e5a",
    };
    private static readonly GpuDevice GpuB = GpuA with { Index = 1, Name = GpuNameB, Uuid = "5e5e5e5e5e5e5e5e5e5e5e5e5e5e5e5b" };

    /// <summary>About 16 GB for the whole model: neither 12 GB card holds it alone, both together do.</summary>
    private static readonly ModelShape Shape = new(36, 14 * Gb, 2 * Gb);

    private const string Size = "16-23gb";

    /// <summary>Alpha (automatic) ends up partly on GPU A (20 of 37 layers); beta is pinned to GPU B and fits there.</summary>
    private static async Task<ModelEventLog> LoadBothAsync(ManualTimeProvider clock)
    {
        var log = new ModelEventLog();
        var backend = new FakeResidentBackend
        {
            Shape = Shape, LoadDelay = TimeSpan.FromMilliseconds(1),
            AutomaticPlacement = new ModelPlacement
            {
                Backend = GpuBackends.Vulkan, DeviceName = GpuNameA, DeviceKind = GpuDeviceKind.Discrete, DeviceId = GpuA.StableId, LayersOffloaded = 20, TotalLayers = 37,
                VramBytes = 10 * Gb, ContextLength = 4096, Threads = 8,
            },
        };
        backend.Gpus.AddRange([GpuA, GpuB]);
        var runtime = new ChatModelRuntime([backend], NullLogger<ChatModelRuntime>.Instance, clock, events: log);
        var settings = new ChatSettings
        {
            Enabled = true, DefaultModel = Alpha.ToString(), ActiveModels = [Beta.ToString()],
            Runtime = new ChatRuntimeSettings
            {
                Models = new Dictionary<string, ModelRuntimeOverride>(StringComparer.Ordinal) { [Beta.ToString()] = new() { Device = ModelDevicePins.Gpu(GpuB), DeviceName = GpuNameB } },
            },
        };
        await runtime.LoadAsync(Alpha, settings, "admin", null, CancellationToken.None);
        await runtime.LoadAsync(Beta, settings, "admin", null, CancellationToken.None);
        return log;
    }

    private static Task FlushAsync(TestEnvironment env, ModelEventLog log) =>
        new ModelEventFlushService(log, env.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<ModelEventFlushService>.Instance).FlushAsync(CancellationToken.None);

    private static Task<List<UsageBucket>> BucketsAsync(TestEnvironment env) =>
        env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().UsageBuckets.AsNoTracking().OrderBy(b => b.Sequence).ToListAsync());

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_load_offloaded_to_the_cpu_counts_its_classes_and_that_both_gpus_together_would_have_held_it(TestDatabase database)
    {
        var (env, service, receiver, clock) = await UsageStatisticsServiceTests.CreateAsync(database);
        await using var _ = env;
        clock.Set(Start);
        await FlushAsync(env, await LoadBothAsync(clock));

        // The classes are stored with the load events (the administrator's event log keeps them too).
        var stored = await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().ChatModelEvents.AsNoTracking()
            .Where(e => e.Kind == ModelRuntimeEventKinds.Loaded).OrderBy(e => e.Id).ToListAsync());
        Assert.Equal(2, stored.Count);
        Assert.Equal((ModelLoadOutcomes.GpuPartial, ModelPlacementChoices.Automatic, GpuFitClasses.Free, 2),
            (stored[0].LoadOutcome, stored[0].LoadChoice, stored[0].LoadGpuFit, stored[0].LoadUsableGpus));
        Assert.Equal(Shape.AllBytes, stored[0].LoadNeededBytes);
        Assert.Equal((ModelLoadOutcomes.GpuFull, ModelPlacementChoices.PinnedGpu, (string?)null), (stored[1].LoadOutcome, stored[1].LoadChoice, stored[1].LoadGpuFit));
        Assert.Equal(ModelLoadOutcomes.GpuPartial, stored[0].ToEvent().Signal?.Outcome);

        clock.Set(Hour10.AddHours(1).AddMinutes(10));
        Assert.Equal(1, await service.SealAsync(CancellationToken.None));
        var counters = UsageHashChain.ParseCounters(Assert.Single(await BucketsAsync(env)).Counters);
        var expected = new Dictionary<string, long>
        {
            // Unchanged: one load per device class.
            ["ai.model_loads{device=vulkan-other,model=other}"] = 2,
            [$"ai.model_load_placements{{choice=automatic,outcome=gpu-partial,size={Size}}}"] = 1,
            [$"ai.model_load_placements{{choice=pinned-gpu,outcome=gpu-full,size={Size}}}"] = 1,
            [$"ai.model_load_no_single_gpu_fit{{fit=free,gpus=2,outcome=gpu-partial,size={Size}}}"] = 1,
            [$"ai.model_load_fits_combined_gpus{{gpus=2,memory=free,outcome=gpu-partial,size={Size}}}"] = 1,
        };
        Assert.Equal(expected.OrderBy(e => e.Key, StringComparer.Ordinal),
            counters.Where(c => c.Key.StartsWith("ai.", StringComparison.Ordinal)).OrderBy(e => e.Key, StringComparer.Ordinal));
        Assert.All(counters.Keys, k => Assert.True(UsageMetrics.IsValidKey(k), k));

        // The preview shows exactly what is sent: the counters, no GPU names or ids.
        var preview = await service.PreviewJsonAsync(CancellationToken.None);
        await service.SendAsync(manual: true, "test", null, CancellationToken.None);
        var sent = System.Text.Encoding.UTF8.GetString(receiver.Requests.Single(r => r.Path == "/v1/report").Body);
        foreach (var text in new[] { preview, sent })
        {
            using var json = JsonDocument.Parse(text);
            var reported = Assert.Single(json.RootElement.GetProperty("buckets").EnumerateArray()).GetProperty("counters");
            foreach (var (key, value) in expected) Assert.Equal(value, reported.GetProperty(key).GetInt64());
            Assert.Equal(JsonValueKind.Object, json.RootElement.GetProperty("state").GetProperty("chatModelPlacements").ValueKind);
            Assert.DoesNotContain("sentinel", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("5e5e5e5e", text, StringComparison.Ordinal);
            Assert.DoesNotContain("uuid:", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Nothing_is_collected_or_sent_for_loads_while_the_statistics_are_off()
    {
        var (env, service, receiver, clock) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        await service.SetEnabledAsync(false, "admin", null, CancellationToken.None);
        clock.Set(Start);
        await FlushAsync(env, await LoadBothAsync(clock));
        clock.Set(Hour10.AddHours(3));
        Assert.Equal(0, await service.SealAsync(CancellationToken.None));
        await Assert.ThrowsAsync<UsageStatisticsUnavailableException>(() => service.SendAsync(manual: true, "admin", null, CancellationToken.None));
        Assert.Empty(await BucketsAsync(env));
        Assert.Empty(receiver.Requests);

        // Switched on again later: the hour of the loads is never filled in.
        await service.SetEnabledAsync(true, "admin", null, CancellationToken.None);
        clock.Advance(TimeSpan.FromHours(1).Add(TimeSpan.FromMinutes(10)));
        Assert.Equal(1, await service.SealAsync(CancellationToken.None));
        var bucket = Assert.Single(await BucketsAsync(env));
        Assert.DoesNotContain("ai.model_load", bucket.Counters, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_snapshot_counts_the_installed_chat_models_per_placement_setting_without_names()
    {
        var (env, service, _, _) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        const string pinnedCpu = "sentinel-private-finetune", pinnedGpu = "sentinel-gpu-model", plugin = "sentinel-split-model", automatic = "sentinel-auto-model";
        foreach (var name in new[] { pinnedCpu, pinnedGpu, plugin, automatic })
        {
            var directory = Path.Combine(env.DataDirectory, "chat-models", name);
            Directory.CreateDirectory(directory);
            await File.WriteAllBytesAsync(Path.Combine(directory, name + ".gguf"), new byte[16]);
        }
        await env.WithScopeAsync(async sp =>
        {
            var store = sp.GetRequiredService<IChatSettingsStore>();
            var current = await store.GetAsync();
            await store.SaveAsync(current with
            {
                Runtime = current.Runtime with
                {
                    Models = new Dictionary<string, ModelRuntimeOverride>(StringComparer.Ordinal)
                    {
                        ["local:" + pinnedCpu] = new() { Device = ModelDevicePins.Cpu },
                        ["local:" + pinnedGpu] = new() { Device = ModelDevicePins.Gpu(GpuA), DeviceName = GpuNameA },
                        ["local:" + plugin] = new() { PlacementStrategy = "sentinelcorp.split" },
                        // Overrides of models that are not installed are not counted.
                        ["local:not-installed"] = new() { Device = ModelDevicePins.Cpu },
                    },
                },
            }, "admin", null);
            return 0;
        });

        var preview = await service.PreviewJsonAsync(CancellationToken.None);
        using var json = JsonDocument.Parse(preview);
        var placements = json.RootElement.GetProperty("state").GetProperty("chatModelPlacements");
        Assert.Equal(new Dictionary<string, int> { ["automatic"] = 1, ["pinned-cpu"] = 1, ["pinned-gpu"] = 1, ["plugin"] = 1 },
            placements.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32()));
        Assert.Equal(["custom"], json.RootElement.GetProperty("state").GetProperty("installedChatModels").EnumerateArray().Select(e => e.GetString()));
        Assert.DoesNotContain("sentinel", preview, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("5e5e5e5e", preview, StringComparison.Ordinal);
    }
}
