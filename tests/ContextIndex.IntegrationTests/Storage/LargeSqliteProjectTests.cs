// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Monitoring.Notifications;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>
/// Large SQLite projects: the database panel recommends PostgreSQL + pgvector and administrators get one notification per
/// project and tier when a project grows past the thresholds (no duplicates, resolved when it no longer qualifies).
/// </summary>
public sealed class LargeSqliteProjectTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("sqlite", true, 999, 0L, 0)]
    [InlineData("sqlite", true, 1000, 0L, 1)]
    [InlineData("sqlite", true, 3999, 0L, 1)]
    [InlineData("sqlite", true, 4000, 0L, 2)]
    [InlineData("sqlite", true, 10, 1_048_576L * 2048, 1)] // size alone
    [InlineData("sqlite", false, 10, 1_048_576L * 8192, 0)] // the shared database's size is not the project's
    [InlineData("postgresql", true, 1_000_000, 1_048_576L * 8192, 0)]
    public void Tiers_follow_the_chunk_and_size_thresholds_of_sqlite_projects(string provider, bool dedicated, long chunks, long size, int expected)
    {
        var options = new ProjectStorageOptions { LargeSqliteProjectChunks = 1000, LargeSqliteProjectSizeMb = 1024 };
        Assert.Equal(expected, LargeSqliteProject.Tier(options, provider, dedicated, chunks, size));
        Assert.Equal(0, LargeSqliteProject.Tier(new ProjectStorageOptions { LargeSqliteProjectChunks = 0, LargeSqliteProjectSizeMb = 0 }, provider, dedicated, chunks, size));
    }

    [Fact]
    public async Task Administrators_are_notified_once_per_tier_and_the_panel_shows_the_hint()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await env.CreateProjectAsync("bigdocs", ("docs", env.CopyExamples("legacy-docs"), SourceKind.Documentation));
        await env.IndexAsync("bigdocs");
        var chunks = (await env.Services.GetRequiredService<IKnowledgeIndexReader>().GetStatisticsAsync(["bigdocs"], Ct))[0].Chunks;
        Assert.True(chunks > 4);
        var storage = env.Services.GetRequiredService<ContextIndexOptions>().Storage;
        var monitor = env.Services.GetRequiredService<LargeSqliteProjectMonitor>();

        // Below the thresholds: nothing.
        storage.LargeSqliteProjectChunks = (int)chunks + 1;
        await monitor.EvaluateAsync("bigdocs", Ct);
        Assert.Empty(await OpenAsync(env, TestEnvironment.Admin));

        // Tier 1, evaluated after several runs: one notification, never repeated.
        storage.LargeSqliteProjectChunks = (int)Math.Max(1, chunks / 2);
        await monitor.EvaluateAsync("bigdocs", Ct);
        await monitor.EvaluateAsync("bigdocs", Ct);
        var first = Assert.Single(await OpenAsync(env, TestEnvironment.Admin));
        Assert.Equal("bigdocs", first.ProjectId);
        Assert.Equal(1, first.Occurrences);
        Assert.Equal("info", first.Severity);
        Assert.Contains("pgvector", first.Message);

        // Project readers do not see it (server configuration, administrators only).
        var reader = new AccessScope { IsAuthenticated = true, DisplayName = "reader", UserId = "reader", ReadableProjects = new HashSet<string> { "bigdocs" } };
        Assert.Empty(await OpenAsync(env, reader));

        // The database panel shows the hint.
        var status = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageStatusService>().GetAsync(TestEnvironment.Admin, "bigdocs", false, Ct));
        Assert.Equal((1, chunks), (status.LargeSqliteTier, status.Chunks));

        // Acknowledged and resolved notifications of the tier are not raised again within the cooldown.
        await env.WithScopeAsync(sp => sp.GetRequiredService<NotificationService>().AcknowledgeAsync(TestEnvironment.Admin, first.Id, Ct));
        storage.LargeSqliteProjectChunks = (int)chunks + 1;
        await monitor.EvaluateAsync("bigdocs", Ct);
        Assert.Empty(await OpenAsync(env, TestEnvironment.Admin));
        storage.LargeSqliteProjectChunks = (int)Math.Max(1, chunks / 2);
        await monitor.EvaluateAsync("bigdocs", Ct);
        Assert.Empty(await OpenAsync(env, TestEnvironment.Admin));

        // A higher tier is a new notification (a warning) that supersedes the lower one.
        storage.LargeSqliteProjectChunks = (int)Math.Max(1, chunks / LargeSqliteProject.SecondTierFactor);
        await monitor.EvaluateAsync("bigdocs", Ct);
        var second = Assert.Single(await OpenAsync(env, TestEnvironment.Admin));
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal("warning", second.Severity);
    }

    private static async Task<IReadOnlyList<NotificationItem>> OpenAsync(TestEnvironment env, AccessScope scope) =>
        (await env.WithScopeAsync(sp => sp.GetRequiredService<NotificationService>().ListAsync(scope, false, null, 100, Ct))).Items
            .Where(n => n.Kind == LargeSqliteProject.NotificationKind).ToList();
}
