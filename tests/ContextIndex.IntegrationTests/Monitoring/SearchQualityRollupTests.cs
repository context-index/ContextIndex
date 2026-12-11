// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Analytics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Monitoring;

/// <summary>
/// The daily search-quality rollups on SQLite and PostgreSQL: the report read from them is identical to the report computed from
/// the usage events alone (preset and custom ranges, partial edge days, today), also after a late write into a rolled-up day and
/// after the usage retention removed old events; the rollups follow the retention and are backfilled for existing history.
/// </summary>
public sealed class SearchQualityRollupTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly string[] Channels = ["mcp", "mcp", "api", "ui", "cli", SearchQualityService.EvaluationChannel];
    private static readonly string?[] Modes = ["hybrid", "hybrid", "keyword", "semantic", null];

    /// <summary>
    /// The clock of every pass and report (both take it as a parameter): a fixed afternoon (UTC), far from the grace period after midnight
    /// in which the last day is not closed yet. With the real clock, which days are rolled up depended on the time of the test run: right
    /// after UTC midnight one day fewer.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 6, 17, 15, 42, 7, TimeSpan.Zero);

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task The_report_from_the_rollups_is_identical_to_the_report_from_the_events(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var now = Now;
        var today = SearchQualityRollups.StartOf(SearchQualityRollups.DayOf(now));
        await AddAsync(env, Seed(now, days: 130, perDay: 60, seed: 3));

        // Before the first pass nothing is rolled up: every figure comes from the events.
        Assert.Equal(0, (await ReportAsync(env, now.AddDays(-30), now, useRollups: true)).RollupDays);
        var rollups = env.Services.GetRequiredService<MetricRollupService>();
        var passes = 0;
        while (!(await rollups.RunOnceAsync(Ct, now)).Search!.Complete) Assert.True(++passes < 10, "the backfill does not finish");
        var rows = await env.WithScopeAsync(sp => sp.GetRequiredService<IMonitoringDb>().SearchQualityRollups.AsNoTracking().ToListAsync(Ct));
        Assert.NotEmpty(rows);
        Assert.DoesNotContain(rows, r => r.Channel == SearchQualityService.EvaluationChannel);
        // Fewer rows than searches, and nothing but counts and durations per day.
        Assert.True(rows.Count < 130 * 60, $"{rows.Count} rows");

        var ranges = new (DateTimeOffset From, DateTimeOffset To)[]
        {
            (now.AddHours(-24), now), (now.AddDays(-7), now), (now.AddDays(-30), now), (now.AddDays(-90), now), (now.AddDays(-365), now),
            (today.AddDays(-40), today.AddDays(-10)), // whole days only
            (now.AddDays(-50.3), now.AddDays(-3.7)), // partial days at both ends, ending before today
            (today.AddDays(-2).AddMilliseconds(1), today), // one whole day after a partial one
        };
        await AssertSameAsync(env, ranges, expectRollups: true);

        // A late write into a rolled-up day (yesterday): the next pass sees the difference and rebuilds the day.
        await AddAsync(env, [Search(today.AddDays(-1).AddHours(13), "api", "keyword", 333), Search(today.AddDays(-1).AddHours(14), "mcp", null, 12_345)]);
        var verify = (await rollups.RunOnceAsync(Ct, now)).Search!;
        Assert.True(verify.DaysBuilt >= 1);
        await AssertSameAsync(env, ranges, expectRollups: true);

        // The usage retention removes the events before a cutoff in the middle of a day: reports stay identical at once (that day is
        // read from its remaining events), and the retention run removes the rollups of the emptied days.
        var cutoff = now.AddDays(-60.5);
        await env.WithScopeAsync(sp => sp.GetRequiredService<IMonitoringDb>().UsageEvents.Where(u => u.Timestamp < cutoff).ExecuteDeleteAsync(Ct));
        await AssertSameAsync(env, ranges, expectRollups: true);
        var cleaned = await env.WithScopeAsync(sp => sp.GetRequiredService<MonitoringMaintenance>().RunAsync(Ct, now));
        Assert.True(cleaned.SearchRollups > 0);
        var oldest = SearchQualityRollups.DayOf(cutoff);
        Assert.DoesNotContain(await env.WithScopeAsync(sp => sp.GetRequiredService<IMonitoringDb>().SearchQualityRollups.AsNoTracking().Select(r => r.Day).ToListAsync(Ct)),
            d => d < oldest);
        await AssertSameAsync(env, ranges, expectRollups: true);

        // Idempotent: another pass changes nothing.
        var again = (await rollups.RunOnceAsync(Ct, now)).Search!;
        Assert.Equal((0, true), (again.DaysBuilt, again.Complete));
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task New_days_are_added_as_they_close_and_no_search_means_no_rollup(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var now = Now;
        var rollups = env.Services.GetRequiredService<MetricRollupService>();
        // No searches at all: nothing to roll up, the pass completes.
        Assert.True((await rollups.RunOnceAsync(Ct, now)).Search!.Complete);
        Assert.Equal(0, await env.WithScopeAsync(sp => sp.GetRequiredService<IMonitoringDb>().SearchQualityRollups.CountAsync(Ct)));

        await AddAsync(env, Seed(now.AddDays(2), days: 4, perDay: 40, seed: 5).Where(e => e.Timestamp < now).ToList());
        await rollups.RunOnceAsync(Ct, now);
        // Two days later (the clock of the pass): the two days in between are closed and added.
        var later = now.AddDays(2);
        await AddAsync(env, Seed(later, days: 2, perDay: 40, seed: 6));
        var result = (await rollups.RunOnceAsync(Ct, later)).Search!;
        Assert.True(result.Complete);
        Assert.InRange(result.DaysBuilt, 2, 3);
        var report = await ReportAsync(env, later.AddDays(-7), later, useRollups: true);
        // Searches from two days before the first pass: those days and the two added, without the oldest (read from its events).
        Assert.True(report.RollupDays >= 3, $"{report.RollupDays} rollup days");
        var raw = await ReportAsync(env, later.AddDays(-7), later, useRollups: false);
        Assert.Equal(Json(raw), Json(report));
    }

    private static async Task AssertSameAsync(TestEnvironment env, IEnumerable<(DateTimeOffset From, DateTimeOffset To)> ranges, bool expectRollups)
    {
        foreach (var (from, to) in ranges)
        {
            var raw = await ReportAsync(env, from, to, useRollups: false);
            var rolled = await ReportAsync(env, from, to, useRollups: true);
            Assert.Equal(0, raw.RollupDays);
            if (expectRollups && to - from >= TimeSpan.FromDays(2)) Assert.True(rolled.RollupDays > 0, $"{from:o} – {to:o}: no rollup days");
            Assert.True(raw.Searches > 0, $"{from:o} – {to:o}: no searches");
            Assert.Equal(Json(raw), Json(rolled));
        }
    }

    /// <summary>The report as JSON without the source of its figures.</summary>
    private static string Json(SearchQualityReport report) => JsonSerializer.Serialize(report with { RollupDays = 0 });

    private static Task<SearchQualityReport> ReportAsync(TestEnvironment env, DateTimeOffset from, DateTimeOffset to, bool useRollups) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<SearchQualityService>().GetAsync(TestEnvironment.Admin, from, to, useRollups, Ct));

    private static Task AddAsync(TestEnvironment env, IReadOnlyCollection<UsageEvent> events) => env.WithScopeAsync(async sp =>
    {
        var db = sp.GetRequiredService<IMonitoringDb>();
        db.UsageEvents.AddRange(events);
        return await db.SaveChangesAsync(Ct);
    });

    private static UsageEvent Search(DateTimeOffset at, string channel, string? mode, int durationMs) => new()
    {
        Timestamp = at, Channel = channel, Operation = "search", Mode = mode, DurationMs = durationMs, ResultCount = 3,
    };

    /// <summary>
    /// Searches of the <paramref name="days"/> days before <paramref name="now"/>: every channel (also reference query evaluations)
    /// and mode (also none), failures, zero-result, low-confidence and degraded searches, durations from 0 ms to over 10 s (each
    /// rounding band of the daily percentile), query texts on zero-result searches, events exactly at UTC midnight, other operations.
    /// </summary>
    private static List<UsageEvent> Seed(DateTimeOffset now, int days, int perDay, int seed)
    {
        var random = new Random(seed);
        var events = new List<UsageEvent>();
        var start = SearchQualityRollups.StartOf(SearchQualityRollups.DayOf(now)).AddDays(-days);
        for (var day = 0; day <= days; day++)
        {
            var midnight = start.AddDays(day);
            for (var i = 0; i < perDay; i++)
            {
                var at = i == 0 ? midnight : midnight.AddMilliseconds(random.NextInt64((long)TimeSpan.FromDays(1).TotalMilliseconds));
                if (at >= now) continue;
                var success = random.Next(25) != 0;
                var zero = success && random.Next(8) == 0;
                var mode = Modes[random.Next(Modes.Length)];
                events.Add(new UsageEvent
                {
                    Timestamp = at, Channel = Channels[random.Next(Channels.Length)], Operation = "search", Mode = mode,
                    ProjectId = random.Next(3) == 0 ? null : "p" + random.Next(3), UserId = "u" + random.Next(5),
                    DurationMs = random.Next(20) switch { 0 => random.Next(10_000, 40_000), 1 => random.Next(1000, 9999), < 6 => random.Next(100, 999), _ => random.Next(0, 99) },
                    Success = success, ResultCount = success && !zero ? random.Next(1, 10) : 0,
                    LowConfidence = mode == "hybrid" && random.Next(6) == 0, Degraded = random.Next(15) == 0,
                    Detail = zero && random.Next(2) == 0 ? new[] { "Orders ", "orders", " refund policy", "ÄRGER", "x" }[random.Next(5)] : null,
                });
                if (random.Next(10) == 0) events.Add(new UsageEvent { Timestamp = at, Channel = "mcp", Operation = "tool:get_entity", DurationMs = 5 });
            }
        }
        return events;
    }
}
