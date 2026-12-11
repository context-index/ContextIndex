// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Modules.Indexing.Embedding;
using ContextIndex.Modules.Indexing.Engine;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// The whole embedding stage's throughput per model key and device set (P-26), in the device pool settings of the management database:
/// written after a stage that embedded enough texts, averaged and bounded, and read back by a new store after a restart.
/// </summary>
public sealed class EmbeddingDevicePoolSetRateTests : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string ModelKey = "onnx:multilingual-e5-small-fp16@default";
    private readonly string directory = TestPaths.NewTempDirectory("ci-pool-set-rates-");
    private readonly List<ServiceProvider> providers = [];

    public async ValueTask DisposeAsync()
    {
        foreach (var provider in providers) await provider.DisposeAsync();
        SqliteConnection.ClearAllPools();
        TestPaths.TryDeleteDirectory(directory);
    }

    /// <summary>A store over the management database in the temporary folder, as a server process has it (a new one is a restart).</summary>
    private EmbeddingDevicePoolStore Start()
    {
        var connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "management.db"), Pooling = false }.ToString();
        var services = new ServiceCollection();
        services.AddScoped(_ =>
        {
            var options = new DbContextOptionsBuilder<ContextIndexDbContext>();
            new SqliteProviderModule().ConfigureDbContext(options, connectionString);
            options.UseOpenIddict();
            options.ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, ProviderAwareModelCacheKeyFactory>();
            return new ContextIndexDbContext(options.Options);
        });
        var provider = services.BuildServiceProvider();
        providers.Add(provider);
        using (var scope = provider.CreateScope()) scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().Database.Migrate();
        return new EmbeddingDevicePoolStore(provider.GetRequiredService<IServiceScopeFactory>());
    }

    [Fact]
    public async Task A_stage_s_rate_is_stored_and_read_back_after_a_restart()
    {
        var store = Start();
        IEmbeddingDevicePoolSettings settings = store;
        // Two T4: the pool's whole stage at 250 texts/s, then one device alone at 260 and 280 texts/s.
        settings.RecordSetRate(ModelKey, new EmbeddingDeviceSetStage(["gpu:t4-1", "gpu:t4-0"], false, 3750, 15));
        await WaitUntilAsync(async () => (await store.GetAsync(Ct)).SetRates.Count == 1);
        settings.RecordSetRate(ModelKey, new EmbeddingDeviceSetStage(["gpu:t4-0"], true, 3900, 15));
        await WaitUntilAsync(async () => (await store.GetAsync(Ct)).SetRates.Count == 2);
        settings.RecordSetRate(ModelKey, new EmbeddingDeviceSetStage(["gpu:t4-0"], true, 4200, 15));
        await WaitUntilAsync(async () => (await store.GetAsync(Ct)).SetRates.Any(r => r.Stages == 2));
        // Too few texts or too short: not recorded.
        settings.RecordSetRate(ModelKey, new EmbeddingDeviceSetStage(["gpu:t4-0"], true, 999, 15));
        settings.RecordSetRate(ModelKey, new EmbeddingDeviceSetStage(["gpu:t4-0"], true, 5000, 1.5));

        // A new process: the rates come from the database, for the model key only.
        var restarted = await ((IEmbeddingDevicePoolSettings)Start()).GetAsync(Ct);
        var rates = restarted.SetRatesOf(ModelKey.ToUpperInvariant())!;
        Assert.Equal(2, rates.Count);
        var single = rates.Single(r => r.Single);
        Assert.Equal(["gpu:t4-0"], single.DeviceIds);
        // Moving average: the newest stage weighs half.
        Assert.Equal((260 + 280) / 2.0, single.TextsPerSecond, 1);
        Assert.Equal((2, 4200L), (single.Stages, single.Texts));
        var pool = rates.Single(r => !r.Single);
        Assert.Equal(["gpu:t4-0", "gpu:t4-1"], pool.DeviceIds);
        Assert.Equal(250, pool.TextsPerSecond, 1);
        Assert.Empty(restarted.SetRatesOf("onnx:other@default")!);
        // The newest first, with the last stage's figures.
        var stored = (await Start().GetAsync(Ct)).SetRates;
        Assert.Equal(["single", "gpu:t4-0+gpu:t4-1"], stored.Select(r => r.Set));
        Assert.Equal((4200L, 15.0, 280.0), (stored[0].LastTexts, stored[0].LastSeconds, stored[0].LastTextsPerSecond));
    }

    [Fact]
    public void The_rates_are_one_entry_per_set_and_bounded()
    {
        var at = DateTimeOffset.UnixEpoch;
        var data = new EmbeddingDevicePoolData();
        for (var model = 0; model < EmbeddingDevicePoolStore.MaxSetRates + 10; model++)
            data = EmbeddingDevicePoolStore.WithSetRate(data, $"m{model}", new EmbeddingDeviceSetStage([], true, 2000, 10), at);
        Assert.Equal(EmbeddingDevicePoolStore.MaxSetRates, data.SetRates.Count);
        Assert.Equal($"m{EmbeddingDevicePoolStore.MaxSetRates + 9}", data.SetRates[0].ModelKey);
        Assert.DoesNotContain(data.SetRates, r => r.ModelKey == "m0");

        // The same set again: one entry, averaged, moved to the front; the stage count stops at its cap.
        data = EmbeddingDevicePoolStore.WithSetRate(data, "m20", new EmbeddingDeviceSetStage([], true, 4000, 10), at);
        Assert.Equal(EmbeddingDevicePoolStore.MaxSetRates, data.SetRates.Count);
        Assert.Equal(("m20", 300.0, 2), (data.SetRates[0].ModelKey, data.SetRates[0].TextsPerSecond, data.SetRates[0].Stages));
        Assert.Single(data.SetRates, r => r.ModelKey == "m20");
        for (var i = 0; i < EmbeddingDevicePoolStore.MaxSetStages + 5; i++)
            data = EmbeddingDevicePoolStore.WithSetRate(data, "m20", new EmbeddingDeviceSetStage([], true, 4000, 10), at);
        Assert.Equal(EmbeddingDevicePoolStore.MaxSetStages, data.SetRates[0].Stages);

        // Entries edited by hand that are not valid are dropped when read.
        var read = EmbeddingDevicePoolStore.Read("""{"setRates":[{"modelKey":"m","set":"single","single":true,"textsPerSecond":0},{"modelKey":"m","set":"","textsPerSecond":5},{"modelKey":"m","set":"single","single":true,"textsPerSecond":7}]}""");
        Assert.Equal(7, read.SetRates.Single().TextsPerSecond);
    }

    [Fact]
    public void The_stage_s_device_set_is_the_pool_s_or_the_own_placement_and_unknown_when_the_pool_came_too_late()
    {
        Assert.Equal(("gpu:a+gpu:b", false), Value(EmbeddingIndexer.StageSet(["gpu:b", "gpu:a", "gpu:a"], "gpu:a", poolMissed: false)));
        // A joined pool counts as the pool's stage, also with the stretch on the own sessions before it.
        Assert.Equal(("gpu:a+gpu:b", false), Value(EmbeddingIndexer.StageSet(["gpu:a", "gpu:b"], "gpu:a", poolMissed: true)));
        Assert.Equal(("gpu:a", true), Value(EmbeddingIndexer.StageSet(null, "gpu:a", poolMissed: false)));
        Assert.Equal(("", true), Value(EmbeddingIndexer.StageSet(null, null, poolMissed: false)));
        Assert.Null(EmbeddingIndexer.StageSet(null, "gpu:a", poolMissed: true));
        Assert.Equal("gpu:a+gpu:b", new EmbeddingDeviceSetStage(["gpu:b", "gpu:a"], false, 1, 1).SetKey);
        Assert.Equal("single", new EmbeddingDeviceSetStage(["gpu:a"], true, 1, 1).SetKey);

        static (string, bool) Value((IReadOnlyList<string> Devices, bool Single)? set) => (string.Join("+", set!.Value.Devices), set.Value.Single);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!await condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("The condition was not met in time.");
            await Task.Delay(20, Ct);
        }
    }
}
