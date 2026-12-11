// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Globalization;
using System.Net;
using ContextIndex.Modules.Monitoring;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Monitoring;

/// <summary>
/// Search latency through the HTTP API with request analytics switched off and on (same host, interleaved batches).
/// Collection costs a dictionary update and a counting response stream per request, so the difference must stay small.
/// </summary>
// A timing comparison: run it alone (not in parallel with other test classes), like the search performance tests.
[Trait("Category", "Performance")]
[Collection(ContextIndex.IntegrationTests.Modules.PerformanceCollection.Name)]
public sealed class MonitoringOverheadTests(MonitoringOverheadTests.Fixture fixture) : IClassFixture<MonitoringOverheadTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string Key { get; private set; } = "";

        public async ValueTask InitializeAsync()
        {
            var admin = await EnsureAdminAsync();
            var files = Enumerable.Range(0, 40).ToDictionary(i => $"doc{i}.md",
                i => $"# Document {i}\n\nOrders, customers and invoices number {i}. The shipping service reads dbo.Orders.\n\n## Details {i}\n\nMore text about payments.\n");
            await CreateIndexedProjectAsync("overhead", files);
            Key = await CreateKeyAsync(admin);
        }
    }

    [Fact]
    public async Task Request_analytics_add_little_latency_to_searches()
    {
        var client = fixture.CreateKeyClient(fixture.Key);
        var store = fixture.Services.GetRequiredService<IMonitoringSettingsStore>();
        async Task SetCollectionAsync(bool enabled)
        {
            var settings = await store.GetAsync(TestContext.Current.CancellationToken);
            settings.CollectionEnabled = enabled;
            await store.SaveAsync(settings, "test", null, TestContext.Current.CancellationToken);
        }
        async Task<double> SearchAsync(int i)
        {
            var started = Stopwatch.GetTimestamp();
            var response = await client.GetAsync($"/api/v1/search?q=orders+customers+{i % 10}&project=overhead&mode=keyword", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
            return Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }

        for (var i = 0; i < 60; i++) await SearchAsync(i); // warm-up (JIT, caches)
        var off = new List<double>();
        var on = new List<double>();
        for (var batch = 0; batch < 10; batch++)
        {
            await SetCollectionAsync(false);
            for (var i = 0; i < 30; i++) off.Add(await SearchAsync(i));
            await SetCollectionAsync(true);
            for (var i = 0; i < 30; i++) on.Add(await SearchAsync(i));
        }
        double Median(List<double> values) => values.Order().ElementAt(values.Count / 2);
        double P95(List<double> values) => values.Order().ElementAt((int)(values.Count * 0.95));
        var report = string.Create(CultureInfo.InvariantCulture,
            $"search latency over HTTP (n={off.Count} each): collection off median {Median(off):0.00} ms p95 {P95(off):0.00} ms; " +
            $"collection on median {Median(on):0.00} ms p95 {P95(on):0.00} ms; median overhead {Median(on) - Median(off):0.00} ms");
        TestContext.Current.TestOutputHelper?.WriteLine(report);
        // Optional: write the measurement to a file (e.g. to quote it in a change description).
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_OVERHEAD_REPORT") is { Length: > 0 } reportFile) await File.WriteAllTextAsync(reportFile, report, TestContext.Current.CancellationToken);
        // Generous bound for noisy CI machines: well below the cost of the search itself.
        Assert.True(Median(on) <= Median(off) * 1.25 + 2, report);
    }
}
