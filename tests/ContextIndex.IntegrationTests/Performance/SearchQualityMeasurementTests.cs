// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Globalization;
using ContextIndex.Core.Auditing;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.Modules;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Analytics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Performance;

/// <summary>
/// Measures the search-quality report over a realistic year (2,000 searches a day, 730,000 in all: four channels, three modes,
/// lognormal latencies, zero-result, low-confidence and degraded searches) for the preset ranges, read from the usage events
/// and from the daily rollups. Measurement only (it seeds for minutes): skipped unless <c>CONTEXTINDEX_MEASURE_SEARCH_QUALITY=1</c>;
/// the timings are sent as diagnostic messages and appended to <c>search-quality.txt</c> in <c>CONTEXTINDEX_TEST_EVAL_REPORT_DIR</c>.
/// </summary>
[Collection(PerformanceCollection.Name)]
public sealed class SearchQualityMeasurementTests
{
    private const int Days = 365;
    private const int PerDay = 2000;

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Measure_the_search_quality_report_over_a_year(TestDatabase database)
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("CONTEXTINDEX_MEASURE_SEARCH_QUALITY") == "1", "Set CONTEXTINDEX_MEASURE_SEARCH_QUALITY=1.");
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var now = DateTimeOffset.UtcNow;
        var lines = new List<string>();
        var seeding = Stopwatch.StartNew();
        await SeedAsync(env, now);
        lines.Add(string.Create(CultureInfo.InvariantCulture, $"{database}: seeded {Days * PerDay:N0} searches in {seeding.Elapsed.TotalSeconds:0.0} s"));

        var ranges = new[] { ("24h", 1), ("7d", 7), ("30d", 30), ("90d", 90), ("1y", 365) };
        await MeasureAsync("events", useRollups: false);
        var backfill = Stopwatch.StartNew();
        var passes = 0;
        var rollups = env.Services.GetRequiredService<MetricRollupService>();
        while (!(await rollups.RunOnceAsync(TestContext.Current.CancellationToken, now)).Search!.Complete) passes++;
        var rows = await env.WithScopeAsync(sp => sp.GetRequiredService<IMonitoringDb>().SearchQualityRollups.CountAsync(TestContext.Current.CancellationToken));
        lines.Add(string.Create(CultureInfo.InvariantCulture, $"{database}: backfill {backfill.Elapsed.TotalSeconds:0.0} s in {passes + 1} passes, {rows:N0} rollup rows"));
        await MeasureAsync("rollups", useRollups: true);

        async Task MeasureAsync(string source, bool useRollups)
        {
            foreach (var (name, days) in ranges)
            {
                var timings = new List<double>();
                SearchQualityReport? report = null;
                for (var run = 0; run < 6; run++)
                {
                    var stopwatch = Stopwatch.StartNew();
                    report = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchQualityService>()
                        .GetAsync(TestEnvironment.Admin, now.AddDays(-days), now, useRollups, TestContext.Current.CancellationToken));
                    timings.Add(stopwatch.Elapsed.TotalMilliseconds);
                }
                var warm = timings.Skip(1).Order().ToList();
                lines.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{database} {source} {name}: median {warm[warm.Count / 2]:0} ms (first {timings[0]:0} ms), {report!.Searches:N0} searches, {report.RollupDays} rollup days"));
            }
        }
        foreach (var line in lines) TestContext.Current.SendDiagnosticMessage(line);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EVAL_REPORT_DIR") is { Length: > 0 } reports)
        {
            Directory.CreateDirectory(reports);
            await File.AppendAllLinesAsync(Path.Combine(reports, "search-quality.txt"), lines, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Bulk insert of a year of searches (deterministic: seed 11).</summary>
    internal static async Task SeedAsync(TestEnvironment env, DateTimeOffset now)
    {
        var random = new Random(11);
        string[] channels = ["mcp", "mcp", "mcp", "mcp", "mcp", "api", "api", "api", "ui", "ui", "ui", "cli"];
        string[] modes = ["hybrid", "hybrid", "hybrid", "hybrid", "hybrid", "hybrid", "hybrid", "keyword", "keyword", "semantic"];
        var start = now.AddDays(-Days);
        var batch = new List<UsageEvent>(50_000);
        for (var day = 0; day < Days; day++)
        {
            for (var i = 0; i < PerDay; i++)
            {
                // Lognormal latency: median 35 ms, a tail into seconds.
                var normal = Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
                var mode = modes[random.Next(modes.Length)];
                var success = random.Next(100) != 0;
                var zero = success && random.Next(100) < 8;
                batch.Add(new UsageEvent
                {
                    Timestamp = start.AddDays(day).AddSeconds(random.Next(86_400)),
                    Channel = channels[random.Next(channels.Length)], Operation = "search", Mode = mode,
                    ProjectId = random.Next(4) == 0 ? null : "project-" + random.Next(6), UserId = "user-" + random.Next(40),
                    DurationMs = (int)Math.Min(60_000, Math.Round(Math.Exp(Math.Log(35) + 0.9 * normal))),
                    Success = success, ResultCount = success && !zero ? 1 + random.Next(10) : 0,
                    LowConfidence = success && !zero && mode == "hybrid" && random.Next(10) == 0, Degraded = mode != "keyword" && random.Next(50) == 0,
                });
            }
            if (batch.Count >= 40_000 || day == Days - 1)
            {
                await env.WithScopeAsync(async sp =>
                {
                    var db = sp.GetRequiredService<ContextIndexDbContext>();
                    db.ChangeTracker.AutoDetectChangesEnabled = false;
                    db.UsageEvents.AddRange(batch);
                    return await db.SaveChangesAsync();
                });
                batch.Clear();
            }
        }
    }
}
