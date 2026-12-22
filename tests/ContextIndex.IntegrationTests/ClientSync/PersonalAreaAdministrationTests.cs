// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.IntegrationTests.PostgreSql;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.ClientSync.ClientSyncTestHost;
using Routes = ContextIndex.Core.ClientAgents.ClientAgentProtocol.Routes;

namespace ContextIndex.IntegrationTests.ClientSync;

/// <summary>
/// The administration of the personal areas and the client agent notifications (tickets P2-06, P2-08), end to end on the real server, on SQLite
/// and PostgreSQL: suspend, resume, delete and the quota override (audited, counted, enforced on the wire); offboarding tied to the user
/// lifecycle (disable stops sync at once, enable resumes, delete schedules the deletion after the retention and the daily maintenance deletes
/// the area when the clock passes it); the group snapshot of a browser sign-in deciding a device's access; the owner and administrator
/// notifications (device not seen, quota near and over, revoked device calling, sync failed) and the diagnostics.
/// </summary>
public sealed class PersonalAreaAdministrationTests
{
    private static readonly byte[] Content = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("public sealed class Alpha { public int Value { get; set; } }\n", 40)));

    private sealed record Setup(ClientSyncTestHost Host, PostgresTestDatabase? Database, ManualTimeProvider Clock, CapturingPublisher Notifications) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await Host.DisposeAsync();
            if (Database is not null) await Database.DisposeAsync();
        }

        public async Task<T> WithAsync<T>(Func<IServiceProvider, Task<T>> action)
        {
            using var scope = Host.Services.CreateScope();
            return await action(scope.ServiceProvider);
        }

        public Task<T> AreasAsync<T>(Func<PersonalAreaAdministration, Task<T>> action) => WithAsync(sp => action(sp.GetRequiredService<PersonalAreaAdministration>()));

        public Task<ClientStorageUsage?> StorageAsync(string owner) =>
            Host.WithDbAsync(db => db.ClientStorage.AsNoTracking().FirstOrDefaultAsync(s => s.OwnerUserId == owner));

        public Task<List<PersonalProject>> ProjectsAsync(string owner) =>
            Host.WithDbAsync(db => db.PersonalProjects.AsNoTracking().Where(p => p.OwnerUserId == owner).ToListAsync());

        public Task<List<AuditEvent>> AuditAsync(string action) =>
            WithAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action).ToListAsync());

        public long Meter(string name) =>
            Host.Services.GetRequiredService<FeatureUsageCounters>().Snapshot().GetValueOrDefault(FeatureUsageKeys.Key(FeatureUsageKeys.Feature, name));

        public List<NotificationEvent> Notified(string type) => Notifications.Events.Where(e => e.Type == type).ToList();
    }

    private static async Task<Setup> CreateAsync(bool postgres, ClientAgentPolicy? policy = null)
    {
        PostgresTestDatabase? database = null;
        if (postgres)
        {
            Assert.SkipUnless(PostgresTestDatabase.IsConfigured, PostgresTestDatabase.SkipReason);
            database = new PostgresTestDatabase();
            await database.InitializeAsync();
        }
        var clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var publisher = new CapturingPublisher();
        var host = new ClientSyncTestHost(database?.ConnectionString) { Clock = clock, Publisher = publisher };
        await host.StartAsync(policy);
        host.Services.GetRequiredService<FeatureUsageCounters>().Enabled = true;
        return new Setup(host, database, clock, publisher);
    }

    /// <summary>A full sync of <paramref name="files"/> on top of <paramref name="generation"/>.</summary>
    private static async Task<HttpResponseMessage> SyncAsync(HttpClient client, Guid sourceId, long generation, params (string Path, byte[] Content)[] files)
    {
        var opened = await client.PostAsync(Url(Routes.Sessions, ("sourceId", sourceId)),
            Json(new OpenClientSyncSessionRequest(generation, ClientSyncMode.Full), Types.OpenClientSyncSessionRequest));
        if (!opened.IsSuccessStatusCode) return opened;
        var session = await ReadAsync(opened, Types.ClientSyncSessionInfo);
        var manifest = await client.PutAsync(Url(Routes.SessionManifest, ("sessionId", session.SessionId)),
            Ndjson(files.Select(f => EntryOf(f.Path, f.Content)).OrderBy(e => e.Path, StringComparer.Ordinal), Types.ClientManifestEntry));
        if (!manifest.IsSuccessStatusCode) return manifest;
        var missing = (await ReadAsync(manifest, Types.ClientManifestResult)).Missing.ToHashSet(StringComparer.Ordinal);
        var upload = files.Select(f => f.Content).Where(c => missing.Remove(HashOf(c))).ToArray();
        if (upload.Length > 0) Assert.Empty((await ReadAsync(await client.PostAsync(Url(Routes.Packs), Pack(upload)), Types.ClientPackResult)).Invalid);
        using var commit = new StringContent("{}", Encoding.UTF8, "application/json");
        return await client.PostAsync(Url(Routes.SessionCommit, ("sessionId", session.SessionId)), commit);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, string what)
    {
        for (var i = 0; i < 200; i++)
        {
            if (await condition()) return;
            await Task.Delay(100);
        }
        Assert.Fail("Timed out waiting for " + what);
    }

    private static readonly AccessScope Admin = WebTestFactory.Admin;

    // ---- Suspend, resume, delete, quota ---------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_administrator_suspends_resumes_and_deletes_an_area_and_overrides_its_quota(bool postgres)
    {
        await using var setup = await CreateAsync(postgres);
        var host = setup.Host;
        var alice = await host.CreateUserAsync("alice", Roles.Reader);
        var device = await host.AddDeviceAsync(alice);
        var (projectId, source) = await host.AddSourceAsync(alice, device);
        var client = host.Device(device);
        Assert.True((await SyncAsync(client, source, 0, ("src/a.cs", Content))).IsSuccessStatusCode);

        var suspended = await setup.AreasAsync(a => a.SuspendAsync(Admin, alice, CancellationToken.None));
        Assert.Equal((true, 1, 1), (suspended.Changed, suspended.Projects, suspended.Folders));
        var row = await setup.StorageAsync(alice);
        Assert.Equal(PersonalAreaSuspensions.Administrator, row!.SuspensionReason);
        Assert.Equal((403, ClientAgentErrorCodes.SourceNotActive), await StatusAsync(await SyncAsync(client, source, 1, ("src/b.cs", "b"u8.ToArray()))));
        // No new folder while suspended either.
        var refused = await client.PostAsync(Url(Routes.Sources), Json(new CreateClientSourceRequest(Guid.NewGuid(), "other"), Types.CreateClientSourceRequest));
        Assert.Equal(403, (int)refused.StatusCode);
        // Suspending twice changes nothing and audits nothing more.
        Assert.False((await setup.AreasAsync(a => a.SuspendAsync(Admin, alice, CancellationToken.None))).Changed);
        var audit = Assert.Single(await setup.AuditAsync(PersonalAreaAuditActions.Suspended));
        Assert.Equal($"user {alice}", audit.Target);
        Assert.DoesNotContain("src/a.cs", audit.Details ?? "", StringComparison.Ordinal);

        Assert.True((await setup.AreasAsync(a => a.ResumeAsync(Admin, alice, CancellationToken.None))).Changed);
        Assert.Null((await setup.StorageAsync(alice))!.SuspendedAt);
        var again = await SyncAsync(client, source, 1, ("src/a.cs", Content), ("src/b.cs", "b"u8.ToArray()));
        Assert.True(again.IsSuccessStatusCode, await again.Content.ReadAsStringAsync());
        Assert.Single(await setup.AuditAsync(PersonalAreaAuditActions.Resumed));

        // Quota override: below the minimum is refused; set and reset are audited.
        await Assert.ThrowsAsync<ValidationException>(() => setup.AreasAsync(a => a.SetQuotaAsync(Admin, alice, 1024, CancellationToken.None)));
        await setup.AreasAsync(a => a.SetQuotaAsync(Admin, alice, 20 * ClientAgentPolicy.MiB, CancellationToken.None));
        Assert.Equal(20 * ClientAgentPolicy.MiB, (await setup.StorageAsync(alice))!.QuotaOverrideBytes);
        await setup.AreasAsync(a => a.SetQuotaAsync(Admin, alice, null, CancellationToken.None));
        Assert.Null((await setup.StorageAsync(alice))!.QuotaOverrideBytes);
        Assert.Equal(2, (await setup.AuditAsync(PersonalAreaAuditActions.QuotaChanged)).Count);

        // Other users may not administer areas.
        var reader = new AccessScope { IsAuthenticated = true, UserId = alice, DisplayName = "alice" };
        await Assert.ThrowsAnyAsync<Exception>(() => setup.AreasAsync(a => a.SuspendAsync(reader, alice, CancellationToken.None)));

        var deleted = await setup.AreasAsync(a => a.DeleteAsync(Admin, alice, CancellationToken.None));
        Assert.Equal(1, deleted.Projects);
        await WaitUntilAsync(async () => (await setup.ProjectsAsync(alice)).Count == 0, "the personal project's deletion");
        Assert.Single(await setup.AuditAsync(PersonalAreaAuditActions.Deleted));
        // The device stays: the owner can sync again into a new personal project.
        Assert.NotEqual(projectId, (await host.AddSourceAsync(alice, device)).ProjectId);
        Assert.Equal(1, setup.Meter(ClientAgentUsage.AreaSuspended));
        Assert.Equal(1, setup.Meter(ClientAgentUsage.AreaDeleted));
    }

    private static async Task<(int Status, string? Code)> StatusAsync(HttpResponseMessage response)
    {
        var (status, code, _) = await ProblemAsync(response);
        return (status, code);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_group_quota_applies_and_lowering_it_blocks_uploads_without_deleting_anything(bool postgres)
    {
        var policy = new ClientAgentPolicy
        {
            Enabled = true, QuotaBytesPerUser = 2 * ClientAgentPolicy.MiB, MaxFileBytes = ClientAgentPolicy.MiB,
            GroupQuotaBytes = new Dictionary<string, long> { ["developers"] = 8 * ClientAgentPolicy.MiB },
        };
        await using var setup = await CreateAsync(postgres, policy);
        var host = setup.Host;
        var alice = await host.CreateUserAsync("alice", Roles.Reader);
        var device = await host.AddDeviceAsync(alice);
        var (_, source) = await host.AddSourceAsync(alice, device);
        var client = host.Device(device);
        await setup.AreasAsync(async a => { await a.RecordGroupsAsync(alice, ["developers"], CancellationToken.None); return 0; });

        // Beyond the default, within the group's quota.
        var files = Enumerable.Range(0, 3).Select(i => ($"data/part{i}.bin", RandomNumberGenerator.GetBytes(900 * 1024))).ToArray();
        var synced = await SyncAsync(client, source, 0, files);
        Assert.True(synced.IsSuccessStatusCode, await synced.Content.ReadAsStringAsync());
        var stored = (await setup.StorageAsync(alice))!.StoredBytes;

        await setup.WithAsync(async sp => await sp.GetRequiredService<ClientAgentPolicyService>().SaveAsync(
            policy with { GroupQuotaBytes = new Dictionary<string, long> { ["developers"] = ClientAgentPolicy.MiB } }, "admin", null, CancellationToken.None));
        var area = await setup.WithAsync(sp => sp.GetRequiredService<PersonalAreaService>().GetAsync(Admin, alice, CancellationToken.None));
        Assert.Equal((ClientAgentPolicy.MiB, "group", "developers"), (area!.QuotaBytes, area.QuotaSource, area.QuotaGroup));
        Assert.Contains(await setup.AuditAsync("agent.policy-changed"),
            a => a.Details!.Contains("groupQuotaBytes.developers: 8388608 → 1048576", StringComparison.Ordinal));

        Assert.Equal((507, ClientAgentErrorCodes.QuotaExceeded),
            await StatusAsync(await SyncAsync(client, source, 1, [.. files, ("data/more.bin", RandomNumberGenerator.GetBytes(1024))])));
        Assert.Equal(stored, (await setup.StorageAsync(alice))!.StoredBytes);
    }

    // ---- Offboarding ----------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Disabling_the_owner_suspends_the_area_at_once_and_enabling_resumes_it(bool postgres)
    {
        await using var setup = await CreateAsync(postgres);
        var host = setup.Host;
        var alice = await host.CreateUserAsync("alice", Roles.Reader);
        var device = await host.AddDeviceAsync(alice);
        await host.AddSourceAsync(alice, device);

        await setup.WithAsync(async sp => { await sp.GetRequiredService<UserService>().UpdateAsync(Admin, alice, "Alice", null, false, Roles.Reader, CancellationToken.None); return 0; });
        var row = await setup.StorageAsync(alice);
        Assert.Equal(PersonalAreaSuspensions.Offboarding, row!.SuspensionReason);
        Assert.All(await setup.ProjectsAsync(alice), p => Assert.NotNull(p.SuspendedAt));
        Assert.Contains("personal area suspended", Assert.Single(await setup.AuditAsync("user.updated")).Details, StringComparison.Ordinal);

        await setup.WithAsync(async sp => { await sp.GetRequiredService<UserService>().UpdateAsync(Admin, alice, "Alice", null, true, Roles.Reader, CancellationToken.None); return 0; });
        Assert.Null((await setup.StorageAsync(alice))!.SuspendedAt);
        Assert.Equal(200, (int)(await host.Device(device).GetAsync(Url(Routes.Sources))).StatusCode);

        // An area an administrator suspended stays suspended when the owner is enabled again.
        await setup.AreasAsync(a => a.SuspendAsync(Admin, alice, CancellationToken.None));
        await setup.WithAsync(async sp => { await sp.GetRequiredService<UserService>().UpdateAsync(Admin, alice, "Alice", null, false, Roles.Reader, CancellationToken.None); return 0; });
        await setup.WithAsync(async sp => { await sp.GetRequiredService<UserService>().UpdateAsync(Admin, alice, "Alice", null, true, Roles.Reader, CancellationToken.None); return 0; });
        Assert.Equal(PersonalAreaSuspensions.Administrator, (await setup.StorageAsync(alice))!.SuspensionReason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Deleting_the_owner_schedules_the_area_and_the_maintenance_deletes_it_when_the_retention_ends(bool postgres)
    {
        await using var setup = await CreateAsync(postgres);
        var host = setup.Host;
        var alice = await host.CreateUserAsync("alice", Roles.Reader);
        var device = await host.AddDeviceAsync(alice);
        var (_, source) = await host.AddSourceAsync(alice, device);
        Assert.True((await SyncAsync(host.Device(device), source, 0, ("src/a.cs", Content))).IsSuccessStatusCode);
        var start = setup.Clock.GetUtcNow();

        await setup.WithAsync(async sp => { await sp.GetRequiredService<UserService>().DeleteAsync(Admin, alice, CancellationToken.None); return 0; });
        var row = await setup.StorageAsync(alice);
        Assert.NotNull(row!.SuspendedAt);
        Assert.Equal(start.AddDays(30).UtcTicks / TimeSpan.TicksPerSecond, row.DeletionDueAt!.Value.UtcTicks / TimeSpan.TicksPerSecond);
        Assert.All(await setup.ProjectsAsync(alice), p => Assert.NotNull(p.RetainUntil));
        var scheduled = Assert.Single(await setup.AuditAsync(PersonalAreaAuditActions.DeletionScheduled));
        Assert.Contains("retention days: 30", scheduled.Details, StringComparison.Ordinal);
        Assert.Contains("personal area deleted on", Assert.Single(await setup.AuditAsync("user.deleted")).Details, StringComparison.Ordinal);

        // Waiting for the deletion: it cannot be resumed.
        await Assert.ThrowsAsync<ValidationException>(() => setup.AreasAsync(a => a.ResumeAsync(Admin, alice, CancellationToken.None)));

        // The daily maintenance before the due date keeps the area.
        setup.Clock.Advance(TimeSpan.FromDays(29));
        Assert.Equal(0, await setup.AreasAsync(a => a.DeleteDueAsync(CancellationToken.None)));
        Assert.Single(await setup.ProjectsAsync(alice));

        // After it: the area is deleted, audited as the system, and the storage row of the deleted owner is gone.
        setup.Clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));
        Assert.Equal(1, await setup.AreasAsync(a => a.DeleteDueAsync(CancellationToken.None)));
        await WaitUntilAsync(async () => (await setup.ProjectsAsync(alice)).Count == 0, "the area's deletion");
        var deleted = Assert.Single(await setup.AuditAsync(PersonalAreaAuditActions.Deleted));
        Assert.Contains("offboarding retention ended", deleted.Details, StringComparison.Ordinal);
        await WaitUntilAsync(async () => await setup.StorageAsync(alice) is null, "the storage row's removal");
        Assert.Equal(0, await setup.AreasAsync(a => a.DeleteDueAsync(CancellationToken.None)));
    }

    [Fact]
    public async Task Without_a_retention_deleting_the_owner_deletes_the_area_at_once()
    {
        await using var setup = await CreateAsync(false, new ClientAgentPolicy { Enabled = true, OffboardingRetentionDays = 0 });
        var host = setup.Host;
        var alice = await host.CreateUserAsync("alice", Roles.Reader);
        var device = await host.AddDeviceAsync(alice);
        await host.AddSourceAsync(alice, device);
        await setup.WithAsync(async sp => { await sp.GetRequiredService<UserService>().DeleteAsync(Admin, alice, CancellationToken.None); return 0; });
        await WaitUntilAsync(async () => (await setup.ProjectsAsync(alice)).Count == 0, "the area's deletion");
        Assert.Empty(await setup.AuditAsync(PersonalAreaAuditActions.DeletionScheduled));
        Assert.Single(await setup.AuditAsync(PersonalAreaAuditActions.Deleted));
    }

    // ---- Groups ---------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_groups_of_the_last_browser_sign_in_decide_whether_the_devices_may_sync()
    {
        await using var setup = await CreateAsync(false, new ClientAgentPolicy { Enabled = true, AllowedGroups = ["developers"] });
        var host = setup.Host;
        var alice = await host.CreateUserAsync("alice", Roles.Reader);

        // A browser session without the group cannot create a code; one with it records the groups for the devices.
        await Assert.ThrowsAnyAsync<Exception>(() => host.AddDeviceAsync(alice, groups: ["sales"]));
        var device = await host.AddDeviceAsync(alice, groups: ["developers"]);
        Assert.Contains("developers", (await setup.StorageAsync(alice))!.Groups, StringComparison.Ordinal);
        Assert.Equal(200, (int)(await host.Device(device).GetAsync(Url(Routes.Sources))).StatusCode);

        // A later sign-in without the group: the device is refused from its next request on.
        setup.Clock.Advance(TimeSpan.FromMinutes(5));
        await setup.WithAsync(async sp =>
        {
            foreach (var participant in sp.GetServices<IUserSignInParticipant>()) await participant.UserSignedInAsync(alice, ["sales"], CancellationToken.None);
            return 0;
        });
        Assert.Equal((403, ClientAgentErrorCodes.NotAllowed), await StatusAsync(await host.Device(device).GetAsync(Url(Routes.Sources))));
        var diagnostics = await setup.WithAsync(sp => sp.GetRequiredService<ClientAgentDiagnosticsService>().ForUserAsync(Admin, alice, CancellationToken.None));
        Assert.False(diagnostics.AllowedByPolicy);
        Assert.Contains(diagnostics.Problems, p => p.Code == ClientAgentProblemCodes.NotAllowed);

        // A user without an area or a device gets no row from a sign-in.
        var bob = await host.CreateUserAsync("bob", Roles.Reader);
        await setup.AreasAsync(async a => { await a.UserSignedInAsync(bob, ["developers"], CancellationToken.None); return 0; });
        Assert.Null(await setup.StorageAsync(bob));
    }

    // ---- Notifications and diagnostics ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_owner_and_the_administrators_are_told_about_full_areas_stale_devices_and_revoked_devices_calling()
    {
        await using var setup = await CreateAsync(false, new ClientAgentPolicy { Enabled = true, StaleDeviceDays = 14, QuotaWarningPercent = 90 });
        var host = setup.Host;
        var alice = await host.CreateUserAsync("alice", Roles.Reader);
        var device = await host.AddDeviceAsync(alice, "alice-pc");
        var (_, source) = await host.AddSourceAsync(alice, device);
        var client = host.Device(device);
        await setup.AreasAsync(a => a.SetQuotaAsync(Admin, alice, ClientAgentPolicy.MiB, CancellationToken.None));

        // 95 % of the quota: a warning after the commit.
        var large = new byte[(int)(ClientAgentPolicy.MiB * 95 / 100)];
        Random.Shared.NextBytes(large);
        Assert.True((await SyncAsync(client, source, 0, ("big.bin", large))).IsSuccessStatusCode);
        var warning = Assert.Single(setup.Notified(NotificationEventTypes.ClientAgentQuotaWarning));
        Assert.Equal(alice, warning.UserId);
        Assert.InRange(int.Parse(warning.Arguments[1], System.Globalization.CultureInfo.InvariantCulture), 90, 95);
        Assert.DoesNotContain("big.bin", warning.Title + warning.Body, StringComparison.Ordinal);

        // Over the quota: the manifest is refused and both are told.
        var more = new byte[(int)(ClientAgentPolicy.MiB / 5)];
        Random.Shared.NextBytes(more);
        var refused = await StatusAsync(await SyncAsync(client, source, 1, ("big.bin", large), ("more.bin", more)));
        Assert.Equal(507, refused.Status);
        Assert.Single(setup.Notified(NotificationEventTypes.ClientAgentQuotaExceeded));
        var user = await setup.WithAsync(sp => sp.GetRequiredService<ClientAgentDiagnosticsService>().ForUserAsync(Admin, alice, CancellationToken.None));
        Assert.Contains(user.Problems, p => p.Code == ClientAgentProblemCodes.QuotaExceeded);
        Assert.Contains(user.Problems, p => p.Code == ClientAgentProblemCodes.SyncErrors);
        Assert.True(user.QuotaPercent >= 90);

        // Not seen for 14 days: one notification per absence.
        setup.Clock.Advance(TimeSpan.FromDays(15));
        var alerts = host.Services.GetRequiredService<ClientAgentAlerts>();
        Assert.Equal(1, await alerts.CheckStaleDevicesAsync(CancellationToken.None));
        var stale = Assert.Single(setup.Notified(NotificationEventTypes.ClientAgentDeviceStale));
        Assert.Equal(["alice-pc", "15"], stale.Arguments.Take(2));
        var deviceDiagnostics = await setup.WithAsync(sp => sp.GetRequiredService<ClientAgentDiagnosticsService>().ForDeviceAsync(Admin, device, CancellationToken.None));
        Assert.Contains(deviceDiagnostics.Problems, p => p.Code == ClientAgentProblemCodes.DeviceStale);
        Assert.Equal(15, deviceDiagnostics.DaysSinceSeen);

        // A revoked device that keeps calling: reported once a day.
        await setup.WithAsync(async sp => { await sp.GetRequiredService<AgentDeviceService>().RevokeDeviceAsync(Admin, device, CancellationToken.None); return 0; });
        Assert.Equal(401, (int)(await client.GetAsync(Url(Routes.Sources))).StatusCode);
        Assert.Equal(401, (int)(await client.GetAsync(Url(Routes.Sources))).StatusCode);
        Assert.Single(setup.Notified(NotificationEventTypes.ClientAgentRevokedDeviceCalling));
        Assert.Equal(1, setup.Meter(ClientAgentUsage.NotifiedRevokedDeviceCalling));
        Assert.Equal(1, setup.Meter(ClientAgentUsage.NotifiedQuotaWarning));
        Assert.Equal(1, setup.Meter(ClientAgentUsage.NotifiedDeviceStale));
    }

    [Fact]
    public void Every_new_notification_type_is_in_the_catalog_and_reaches_the_user()
    {
        foreach (var type in new[]
                 {
                     NotificationEventTypes.ClientAgentDeviceStale, NotificationEventTypes.ClientAgentQuotaWarning, NotificationEventTypes.ClientAgentQuotaExceeded,
                     NotificationEventTypes.ClientAgentSyncFailed, NotificationEventTypes.ClientAgentRevokedDeviceCalling, NotificationEventTypes.ClientAgentTokenReuse,
                 })
        {
            var entry = NotificationCatalog.Find(type);
            Assert.NotNull(entry);
            Assert.Equal(NotificationCatalog.ScopeUser, entry.Scope);
        }
        Assert.True(NotificationCatalog.Find(NotificationEventTypes.ClientAgentTokenReuse)!.AdministratorsOnly);
    }

    [Fact]
    public async Task Diagnostics_are_for_administrators_only()
    {
        await using var setup = await CreateAsync(false);
        var alice = await setup.Host.CreateUserAsync("alice", Roles.Reader);
        var device = await setup.Host.AddDeviceAsync(alice);
        await setup.Host.AddSourceAsync(alice, device);
        var caller = new AccessScope { IsAuthenticated = true, UserId = alice, DisplayName = "alice" };
        await Assert.ThrowsAnyAsync<Exception>(() => setup.WithAsync(sp => sp.GetRequiredService<ClientAgentDiagnosticsService>().ForDeviceAsync(caller, device, CancellationToken.None)));
        var diagnostics = await setup.WithAsync(sp => sp.GetRequiredService<ClientAgentDiagnosticsService>().ForDeviceAsync(Admin, device, CancellationToken.None));
        Assert.Contains(diagnostics.Problems, p => p.Code == ClientAgentProblemCodes.NeverSynced);
        Assert.Equal(1, setup.Meter(ClientAgentUsage.DiagnosticsViewed));
    }
}
