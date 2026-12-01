// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace ContextIndex.IntegrationTests.Monitoring;

/// <summary>A folder of a project in watch mode that is not watched raises a project notification, resolved once it is watched again.</summary>
public sealed class WatchProblemNotificationTests : IClassFixture<WatchProblemNotificationTests.Fixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly Fixture fixture;

    public WatchProblemNotificationTests(Fixture fixture) => this.fixture = fixture;

    /// <summary>The coordinator of the web host, with the watch problems set by the test.</summary>
    public sealed class WatchProblemsCoordinator(IndexingCoordinator inner) : IIndexingCoordinator
    {
        public List<WatchProblem> Problems { get; } = [];
        public Task<IndexRun> EnqueueAsync(string projectId, IndexTrigger trigger, bool fullRebuild, string? requestedBy, CancellationToken cancellationToken = default) =>
            inner.EnqueueAsync(projectId, trigger, fullRebuild, requestedBy, cancellationToken);
        public Task<bool> CancelAsync(Guid runId, CancellationToken cancellationToken = default) => inner.CancelAsync(runId, cancellationToken);
        public bool IsRunning(string projectId) => inner.IsRunning(projectId);
        public IReadOnlyCollection<Guid> RunningRuns => inner.RunningRuns;
        public IReadOnlyCollection<WatchProblem> WatchProblems => Problems;
    }

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        protected override void ConfigureTestServices(IServiceCollection services) =>
            services.Replace(ServiceDescriptor.Singleton<IIndexingCoordinator>(sp => new WatchProblemsCoordinator(sp.GetRequiredService<IndexingCoordinator>())));

        public async ValueTask InitializeAsync() => await EnsureAdminAsync();
    }

    [Fact]
    public async Task A_folder_that_is_not_watched_raises_a_project_notification_until_it_is_watched()
    {
        await fixture.CreateIndexedProjectAsync("delta", new Dictionary<string, string> { ["delta.md"] = "# Delta\n\nDelta content.\n" });
        var coordinator = Assert.IsType<WatchProblemsCoordinator>(fixture.Services.GetRequiredService<IIndexingCoordinator>());
        var evaluator = fixture.Services.GetServices<IHostedService>().OfType<AlertEvaluator>().Single();
        var key = "project:delta:" + NotificationKinds.IndexingWatchFailed;
        var message = ServiceMessages.Format(ServiceMessages.WatchLimitReached, "docs");

        coordinator.Problems.Add(new WatchProblem("delta", "docs", message, DateTimeOffset.UtcNow));
        // A problem of a project that does not exist (deleted meanwhile) is ignored.
        coordinator.Problems.Add(new WatchProblem("gone", "docs", message, DateTimeOffset.UtcNow));
        await evaluator.EvaluateOnceAsync(Ct);

        using (var scope = fixture.Services.CreateScope())
        {
            var open = Assert.Single(await scope.ServiceProvider.GetRequiredService<IMonitoringDb>().Notifications.AsNoTracking()
                .Where(n => n.Key.EndsWith(NotificationKinds.IndexingWatchFailed) && n.ResolvedAt == null).ToListAsync(Ct));
            Assert.Equal(key, open.Key);
            Assert.Equal("warning", open.Severity);
            Assert.Equal("delta", open.ProjectId);
            Assert.Equal(message, open.Message);
        }
        Assert.Equal("/projects/delta", NotificationService.LinkFor(NotificationKinds.IndexingWatchFailed, "delta"));

        coordinator.Problems.Clear();
        await evaluator.EvaluateOnceAsync(Ct);
        using var check = fixture.Services.CreateScope();
        var resolved = Assert.Single(await check.ServiceProvider.GetRequiredService<IMonitoringDb>().Notifications.AsNoTracking()
            .Where(n => n.Key == key).ToListAsync(Ct));
        Assert.NotNull(resolved.ResolvedAt);
    }
}
