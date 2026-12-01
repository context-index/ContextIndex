// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.UsageStatistics;

/// <summary>
/// How indexing loads an installation, as hourly classes: minutes with index runs side by side (the most runs of the minute, over all
/// instances), minutes with database writes by the rows per second while writing (summed over instances), and the seconds local embedding
/// models embedded for indexing per device class (the GPU vs CPU share). From telemetry that is stored anyway; only hours while the
/// statistics are on; classes and counts only.
/// </summary>
public sealed class IndexingLoadUsageTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 20, 10, 20, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Hour10 = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);

    private static MetricSample Minute(string metric, DateTimeOffset at, string instance, int count, double sum, double max) => new()
    {
        Metric = metric, ResolutionMinutes = Resolution.Minute, BucketStart = at, Instance = instance, Count = count, Sum = sum, Min = 0, Max = max,
    };

    private static Task<List<UsageBucket>> BucketsAsync(TestEnvironment env) =>
        env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().UsageBuckets.AsNoTracking().OrderBy(b => b.Sequence).ToListAsync());

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Concurrency_write_speed_and_device_time_are_counted_per_hour_as_classes(TestDatabase database)
    {
        var (env, service, _, clock) = await UsageStatisticsServiceTests.CreateAsync(database);
        await using var _ = env;
        clock.Set(Start);
        const string runs = ResourceMetrics.IndexingActiveRuns;
        const string rows = ResourceMetrics.IndexingDbWriteRowsPerSecond;
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            db.MetricSamples.AddRange(
                Minute(runs, Hour10.AddMinutes(1), "host-a", 60, 0, 0),         // nothing running: no count
                Minute(runs, Hour10.AddMinutes(2), "host-a", 60, 60, 1),        // one run
                Minute(runs, Hour10.AddMinutes(3), "host-a", 60, 90, 2),        // two side by side
                Minute(runs, Hour10.AddMinutes(4), "host-a", 60, 60, 1),
                Minute(runs, Hour10.AddMinutes(4), "host-b", 60, 150, 3),       // another instance: the most runs of the minute counts
                Minute(runs, Hour10.AddMinutes(5), "host-a", 60, 300, 7),       // 4+
                Minute(rows, Hour10.AddMinutes(2), "host-a", 10, 50, 9),        // 5 rows/s while writing
                Minute(rows, Hour10.AddMinutes(3), "host-a", 20, 8_000, 700),   // 400 rows/s ...
                Minute(rows, Hour10.AddMinutes(3), "host-b", 30, 21_000, 900),  // ... + 700 rows/s on the other instance: 1,100
                Minute(rows, Hour10.AddMinutes(4), "host-a", 5, 250_000, 60_000), // 50,000 rows/s
                Minute(runs, Hour10.AddHours(-1), "host-a", 60, 60, 1),          // before the statistics were on: never counted
                Minute(ResourceMetrics.HostCpuPercent, Hour10.AddMinutes(2), "host-a", 60, 600, 30));
            await db.SaveChangesAsync();
            return 0;
        });
        // Embedding time per device class from the speed recorder's hours (kept while the statistics are on).
        var recorder = new EmbeddingSpeedRecorder(env.Services.GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<EmbeddingSpeedRecorder>.Instance);
        var gpu = new EmbeddingGpu { StableId = "uuid:5e5e", Name = "Sentinel Card", AdapterIndex = 0, Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE, DedicatedMemoryBytes = 16L << 30 };
        recorder.Record(new EmbeddingSpeedSample(ModelCatalog.DefaultModelId, null, 12, 250, 50_000, 5));
        recorder.Record(new EmbeddingSpeedSample(ModelCatalog.DefaultModelId, null, 12, 150, 30_000, 3.4));
        recorder.Record(new EmbeddingSpeedSample(ModelCatalog.Fp16ModelId, gpu, 0, 2_000, 400_000, 5));
        recorder.Record(new EmbeddingSpeedSample("sentinel-private", gpu, 0, 40, 8_000, 0.2));
        await recorder.FlushAsync(CancellationToken.None);

        clock.Set(Hour10.AddHours(1).AddMinutes(10));
        Assert.Equal(1, await service.SealAsync(CancellationToken.None));
        var counters = UsageHashChain.ParseCounters(Assert.Single(await BucketsAsync(env)).Counters);
        var expected = new Dictionary<string, long>
        {
            ["embedding.indexing_seconds{device=cpu}"] = 8,
            ["embedding.indexing_seconds{device=gpu-nvidia-discrete}"] = 5,
            ["index.concurrency_minutes{runs=1}"] = 1,
            ["index.concurrency_minutes{runs=2}"] = 1,
            ["index.concurrency_minutes{runs=3}"] = 1,
            ["index.concurrency_minutes{runs=4+}"] = 1,
            ["index.db_write_minutes{le=10}"] = 1,
            ["index.db_write_minutes{le=10000}"] = 1,
            ["index.db_write_minutes{le=inf}"] = 1,
        };
        string[] prefixes = [UsageMetrics.EmbeddingIndexingSeconds, UsageMetrics.IndexConcurrencyMinutes, UsageMetrics.IndexDbWriteMinutes];
        Assert.Equal(expected.OrderBy(e => e.Key, StringComparer.Ordinal),
            counters.Where(c => prefixes.Any(p => c.Key.StartsWith(p + "{", StringComparison.Ordinal))).OrderBy(e => e.Key, StringComparer.Ordinal));
        Assert.All(counters.Keys, k => Assert.True(UsageMetrics.IsValidKey(k), k));
        Assert.All(prefixes, p => Assert.Contains(p, UsageMetrics.All));

        // The preview shows them; no machine or instance name.
        var preview = await service.PreviewJsonAsync(CancellationToken.None);
        Assert.Contains("index.concurrency_minutes{runs=4+}", preview, StringComparison.Ordinal);
        Assert.DoesNotContain("host-a", preview, StringComparison.Ordinal);
        Assert.DoesNotContain("sentinel", preview, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(0.4, null)]
    [InlineData(1, "1")]
    [InlineData(2, "2")]
    [InlineData(3, "3")]
    [InlineData(4, "4+")]
    [InlineData(12, "4+")]
    public void Concurrent_runs_have_classes(double runs, string? expected) => Assert.Equal(expected, UsageClasses.ConcurrentRuns(runs));
}
