// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ContextIndex.IntegrationTests.Monitoring;

/// <summary>
/// The alert evaluation runs every minute and on demand (Evaluate now): evaluations that overlap must not raise the same alert twice. Two
/// evaluations at once each found no open notification for a failed run and both inserted one (MonitoringApiTests' alerts test saw two
/// once its shared host was older than the evaluator's first minute).
/// </summary>
public sealed class AlertEvaluationConcurrencyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Overlapping_evaluations_raise_an_alert_once()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        // The host's own minute timer is stopped first: on a slow runner the test outlasted the host's first minute, and that evaluation
        // counted as a ninth occurrence. Only the eight evaluations below run.
        var evaluator = factory.Services.GetServices<IHostedService>().OfType<AlertEvaluator>().Single();
        await evaluator.StopAsync(Ct);
        await factory.CreateIndexedProjectAsync("gamma", new Dictionary<string, string> { ["gamma.md"] = "# Gamma\n\nGamma content.\n" });
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IMonitoringDb>();
            db.IndexRuns.Add(new IndexRun
            {
                ProjectId = "gamma", Status = IndexRunStatus.Failed, QueuedAt = DateTimeOffset.UtcNow, StartedAt = DateTimeOffset.UtcNow,
                FinishedAt = DateTimeOffset.UtcNow.AddSeconds(1), Error = "boom",
            });
            await db.SaveChangesAsync(Ct);
        }

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => evaluator.EvaluateOnceAsync(Ct), Ct)));

        using var check = factory.Services.CreateScope();
        var key = "project:gamma:" + NotificationKinds.IndexingFailed;
        var open = await check.ServiceProvider.GetRequiredService<IMonitoringDb>().Notifications.AsNoTracking()
            .Where(n => n.Key == key && n.ResolvedAt == null).ToListAsync(Ct);
        var notification = Assert.Single(open);
        Assert.Equal(8, notification.Occurrences);
    }
}
