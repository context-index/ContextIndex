// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.UsageStatistics;

/// <summary>
/// The measured embedding throughput in the usage statistics: hourly counters per chunks-per-second class, device class, model (catalog id or
/// custom) and precision, without model, GPU or machine names; hours with too few chunks are not counted; nothing is kept for the statistics
/// while they are off (the local measurement still is).
/// </summary>
public sealed class EmbeddingThroughputUsageTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 20, 10, 20, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Hour10 = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);
    private const string SentinelModel = "sentinel-private-embedder";

    private static readonly EmbeddingGpu SentinelGpu = new()
    {
        StableId = "uuid:5e5e5e5e5e5e5e5e5e5e5e5e5e5e5e5e", Name = "Sentinel Card A", AdapterIndex = 0, Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE,
        DedicatedMemoryBytes = 16L << 30,
    };

    private static EmbeddingSpeedRecorder Recorder(TestEnvironment env, TimeProvider clock) =>
        new(env.Services.GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<EmbeddingSpeedRecorder>.Instance);

    private static Task<List<UsageBucket>> BucketsAsync(TestEnvironment env) =>
        env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().UsageBuckets.AsNoTracking().OrderBy(b => b.Sequence).ToListAsync());

    private static void RecordHour(EmbeddingSpeedRecorder recorder)
    {
        // e5 int8 on the CPU: 400 chunks in 8 s (50/s); fp16 on the sentinel GPU: 2,000 chunks in 5 s (400/s); a private model: 100 in 20 s (5/s);
        // the default model on the GPU with only 40 chunks: too few to count.
        recorder.Record(new EmbeddingSpeedSample(ModelCatalog.DefaultModelId, null, 12, 250, 50_000, 5));
        recorder.Record(new EmbeddingSpeedSample(ModelCatalog.DefaultModelId, null, 12, 150, 30_000, 3));
        recorder.Record(new EmbeddingSpeedSample(ModelCatalog.Fp16ModelId, SentinelGpu, 0, 2_000, 400_000, 5));
        recorder.Record(new EmbeddingSpeedSample(SentinelModel, null, 12, 100, 20_000, 20));
        recorder.Record(new EmbeddingSpeedSample(ModelCatalog.DefaultModelId, SentinelGpu, 0, 40, 8_000, 0.1));
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Measured_throughput_is_counted_per_hour_as_classes_without_names(TestDatabase database)
    {
        var (env, service, receiver, clock) = await UsageStatisticsServiceTests.CreateAsync(database);
        await using var _ = env;
        clock.Set(Start);
        var recorder = Recorder(env, clock);
        RecordHour(recorder);
        await recorder.FlushAsync(CancellationToken.None);

        clock.Set(Hour10.AddHours(1).AddMinutes(10));
        Assert.Equal(1, await service.SealAsync(CancellationToken.None));
        var counters = UsageHashChain.ParseCounters(Assert.Single(await BucketsAsync(env)).Counters);
        var expected = new Dictionary<string, long>
        {
            ["embedding.throughput{device=cpu,le=50,model=multilingual-e5-small,precision=int8}"] = 1,
            ["embedding.throughput{device=gpu-nvidia-discrete,le=500,model=multilingual-e5-small-fp16,precision=fp16}"] = 1,
            ["embedding.throughput{device=cpu,le=5,model=custom,precision=fp32}"] = 1,
        };
        Assert.Equal(expected.OrderBy(e => e.Key, StringComparer.Ordinal),
            counters.Where(c => c.Key.StartsWith(UsageMetrics.EmbeddingThroughput, StringComparison.Ordinal)).OrderBy(e => e.Key, StringComparer.Ordinal));
        Assert.All(counters.Keys, k => Assert.True(UsageMetrics.IsValidKey(k), k));

        // The preview and the sent report carry them; no model, GPU or machine name.
        var preview = await service.PreviewJsonAsync(CancellationToken.None);
        await service.SendAsync(manual: true, "test", null, CancellationToken.None);
        var sent = System.Text.Encoding.UTF8.GetString(receiver.Requests.Single(r => r.Path == "/v1/report").Body);
        foreach (var text in new[] { preview, sent })
        {
            using var json = JsonDocument.Parse(text);
            var reported = Assert.Single(json.RootElement.GetProperty("buckets").EnumerateArray()).GetProperty("counters");
            foreach (var (key, value) in expected) Assert.Equal(value, reported.GetProperty(key).GetInt64());
            Assert.DoesNotContain("sentinel", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("5e5e5e5e", text, StringComparison.Ordinal);
            Assert.DoesNotContain(Environment.MachineName, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(EmbeddingSpeedRecorder.Host, text, StringComparison.Ordinal);
        }

        // The stored hours hold classes only: no model or GPU name.
        var stored = await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().Settings.AsNoTracking()
            .Where(s => s.Key == EmbeddingSpeedRecorder.Key).Select(s => s.Value).SingleAsync());
        var hours = EmbeddingSpeedRecorder.Read(stored).Hours;
        Assert.Equal(4, hours.Count);
        Assert.DoesNotContain(hours, h => h.Model.Contains("sentinel", StringComparison.OrdinalIgnoreCase) || h.Device.Contains("5e5e", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Nothing_is_kept_for_the_statistics_while_they_are_off()
    {
        var (env, service, receiver, clock) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        await service.SetEnabledAsync(false, "admin", null, CancellationToken.None);
        clock.Set(Start);
        var recorder = Recorder(env, clock);
        RecordHour(recorder);
        await recorder.FlushAsync(CancellationToken.None);

        // The measurement for the expected speed is kept; no hour for the statistics.
        var data = EmbeddingSpeedRecorder.Read(await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().Settings.AsNoTracking()
            .Where(s => s.Key == EmbeddingSpeedRecorder.Key).Select(s => s.Value).SingleAsync()));
        Assert.Equal(4, data.Measurements.Count);
        Assert.Empty(data.Hours);

        // Switched on later: the hour of the measurements is never filled in.
        await service.SetEnabledAsync(true, "admin", null, CancellationToken.None);
        clock.Advance(TimeSpan.FromHours(1).Add(TimeSpan.FromMinutes(10)));
        Assert.Equal(1, await service.SealAsync(CancellationToken.None));
        Assert.DoesNotContain(UsageMetrics.EmbeddingThroughput, Assert.Single(await BucketsAsync(env)).Counters, StringComparison.Ordinal);
        Assert.Empty(receiver.Requests);
    }
}
