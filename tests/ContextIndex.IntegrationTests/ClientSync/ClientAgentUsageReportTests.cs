// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.PostgreSql;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.ClientSync;

/// <summary>
/// The usage reports per user and per team: a user reads only their own numbers, administrators every user's and the teams' (identity-provider
/// groups), the period never reaches further back than the usage retention, and finished sessions older than it are deleted.
/// </summary>
public sealed class ClientAgentUsageReportTests
{
    private static AccessScope User(string id, bool administrator = false) =>
        new() { IsAuthenticated = true, UserId = id, DisplayName = id, IsAdministrator = administrator };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_user_reads_their_own_usage_an_administrator_the_users_and_teams_and_old_sessions_are_deleted(bool postgres)
    {
        PostgresTestDatabase? database = null;
        if (postgres)
        {
            Assert.SkipUnless(PostgresTestDatabase.IsConfigured, PostgresTestDatabase.SkipReason);
            database = new PostgresTestDatabase();
            await database.InitializeAsync();
        }
        await using var cleanup = database;
        using var host = new ClientSyncTestHost(database?.ConnectionString);
        await host.StartAsync();
        var alice = await host.CreateUserAsync("alice", Roles.Reader);
        var bob = await host.CreateUserAsync("bob", Roles.Reader);
        var aliceDevice = await host.AddDeviceAsync(alice, "a-laptop", ["Developers"]);
        var bobDevice = await host.AddDeviceAsync(bob, "b-laptop", ["Developers", "QA"]);
        var (aliceProject, aliceFolder) = await host.AddSourceAsync(alice, aliceDevice);
        var (_, bobFolder) = await host.AddSourceAsync(bob, bobDevice);

        var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        ClientSyncSession Session(Guid folder, Guid device, string state, int added, long bytes, int daysAgo = 1) => new()
        {
            SourceId = folder, DeviceId = device, State = state, Added = added, UploadedBytes = bytes, CreatedAt = now.AddDays(-daysAgo), ExpiresAt = now,
        };
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            db.Set<ClientSyncSession>().AddRange(
                Session(aliceFolder, aliceDevice, ClientSyncSessionStates.Committed, 3, 100),
                Session(aliceFolder, aliceDevice, ClientSyncSessionStates.Aborted, 9, 5),
                Session(aliceFolder, aliceDevice, ClientSyncSessionStates.Committed, 1, 1000, daysAgo: 400),
                Session(bobFolder, bobDevice, ClientSyncSessionStates.Committed, 2, 50));
            db.Set<IndexRun>().Add(new IndexRun { ProjectId = aliceProject, QueuedAt = now.AddHours(-2), StartedAt = now.AddHours(-1), FinishedAt = now.AddHours(-1).AddSeconds(90) });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        using var reports = host.Services.CreateScope();
        var service = reports.ServiceProvider.GetRequiredService<ClientAgentUsageReportService>();

        var own = await service.ForCallerAsync(User(alice), null, TestContext.Current.CancellationToken);
        Assert.Equal((30, 1, 1, 1), (own.Days, own.Usage.Devices, own.Usage.Projects, own.Usage.Folders));
        Assert.Equal((1, 1, 3L, 105L), (own.Usage.Syncs, own.Usage.FailedSyncs, own.Usage.FilesSynced, own.Usage.UploadedBytes));
        Assert.Equal((1, 90d), (own.Usage.IndexRuns, Math.Round(own.Usage.IndexingSeconds)));

        await Assert.ThrowsAsync<AccessDeniedException>(() => service.ForAllAsync(User(alice), null, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.ForCallerAsync(new AccessScope(), null, TestContext.Current.CancellationToken));

        var all = await service.ForAllAsync(User("admin", administrator: true), 100_000, TestContext.Current.CancellationToken);
        Assert.InRange(all.Days, 1, 399); // the usage retention
        Assert.Equal(new[] { alice, bob }.Order(StringComparer.Ordinal), all.Users.Select(u => u.UserId).Order(StringComparer.Ordinal));
        Assert.Equal((2, 155L), (all.Total.Syncs, all.Total.UploadedBytes));
        var developers = Assert.Single(all.Teams, t => t.Team == "Developers");
        Assert.Equal((2, 2, 155L), (developers.Users, developers.Usage.Syncs, developers.Usage.UploadedBytes));
        Assert.Equal((1, 50L), (Assert.Single(all.Teams, t => t.Team == "QA").Users, Assert.Single(all.Teams, t => t.Team == "QA").Usage.UploadedBytes));

        var maintenance = reports.ServiceProvider.GetRequiredService<ClientSyncMaintenance>();
        Assert.Equal(1, await maintenance.PurgeSessionsAsync(now.AddDays(-all.Days), TestContext.Current.CancellationToken));
        // Even a retention of a day keeps the sessions of the diagnostics window.
        Assert.Equal(0, await maintenance.PurgeSessionsAsync(now, TestContext.Current.CancellationToken));
    }
}
