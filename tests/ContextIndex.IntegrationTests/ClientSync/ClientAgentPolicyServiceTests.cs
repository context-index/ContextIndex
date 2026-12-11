// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Events;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.ClientSync;

/// <summary>
/// The client agent policy (settings key <c>client-agents</c>): off by default, validated, audited with old and new values, counted when it is
/// switched on or off, and announced with <c>SettingsChanged("client-agents")</c>; and the administrator notice that the feature exists and is off.
/// </summary>
public sealed class ClientAgentPolicyServiceTests
{
    private sealed class SettingsEvents : IDomainEventHandler<SettingsChanged>
    {
        public ConcurrentQueue<string> Sections { get; } = new();

        public Task HandleAsync(SettingsChanged domainEvent, CancellationToken cancellationToken)
        {
            Sections.Enqueue(domainEvent.Section);
            return Task.CompletedTask;
        }
    }

    private static readonly Dictionary<string, string?> Central = new() { ["ContextIndex:DeploymentMode"] = "Central" };

    private static Task<TestEnvironment> CreateAsync(TestDatabase database, SettingsEvents? events = null, CapturingPublisher? publisher = null,
        bool central = true) =>
        TestEnvironment.CreateAsync(database: database, settingsOverrides: central ? Central : null, configureServices: services =>
        {
            if (events is not null) services.AddSingleton<IDomainEventHandler<SettingsChanged>>(events);
            if (publisher is not null) services.Replace(ServiceDescriptor.Singleton<INotificationPublisher>(publisher));
        });

    private static async Task<List<AuditEvent>> AuditAsync(TestEnvironment env, string action) =>
        await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action).ToListAsync());

    // Other notifications (the service started, …) are published too.
    private static List<NotificationEvent> Notices(CapturingPublisher publisher) =>
        publisher.Events.Where(e => e.Type == NotificationEventTypes.ClientAgentAvailable).ToList();

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task The_policy_is_off_by_default_and_a_change_is_stored_audited_counted_and_announced(TestDatabase database)
    {
        var events = new SettingsEvents();
        await using var env = await CreateAsync(database, events);
        var service = env.Services.GetRequiredService<ClientAgentPolicyService>();
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        counters.Enabled = true;
        Assert.False((await service.GetAsync()).Enabled);

        var saved = await service.SaveAsync(new ClientAgentPolicy { Enabled = true, AllowedRoles = [" Maintainer "], QuotaBytesPerUser = 2 * ClientAgentPolicy.GiB },
            "alice", "user-alice", CancellationToken.None);
        Assert.True(saved.Enabled);
        Assert.Equal(["Maintainer"], saved.AllowedRoles);
        Assert.Equal("alice", saved.ChangedBy);
        Assert.NotNull(saved.ChangedAt);
        Assert.Contains(ClientAgentPolicyService.SettingsKey, events.Sections);
        Assert.Equal(1, counters.Snapshot().GetValueOrDefault("feature:" + ClientAgentUsage.PolicyEnabled));

        // Another service instance (another process) reads the stored policy.
        using (var scope = env.Services.CreateScope())
        {
            var stored = await ClientAgentPolicyService.ReadAsync(scope.ServiceProvider.GetRequiredService<IClientSyncDb>(), CancellationToken.None);
            Assert.Equal((true, 2 * ClientAgentPolicy.GiB, "Maintainer"), (stored.Enabled, stored.QuotaBytesPerUser, stored.AllowedRoles.Single()));
        }

        var audit = Assert.Single(await AuditAsync(env, ClientAgentPolicyService.ChangedAction));
        Assert.Equal(("alice", "user-alice", ClientAgentPolicyService.SettingsKey, true), (audit.Actor, audit.ActorId, audit.Target, audit.Success));
        Assert.Contains("enabled: False → True", audit.Details, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("quotaBytesPerUser", audit.Details, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Maintainer", audit.Details, StringComparison.Ordinal);
        Assert.NotNull(AuditActions.Find(audit.Action));

        // Saving the same values again changes nothing: no audit entry, no count.
        await service.SaveAsync(saved with { ChangedBy = "bob" }, "bob", "user-bob", CancellationToken.None);
        Assert.Single(await AuditAsync(env, ClientAgentPolicyService.ChangedAction));

        // Switching it off is counted on its own meter.
        var off = await service.SaveAsync(saved with { Enabled = false }, "bob", "user-bob", CancellationToken.None);
        Assert.False(off.Enabled);
        Assert.Equal(1, counters.Snapshot().GetValueOrDefault("feature:" + ClientAgentUsage.PolicyDisabled));
        Assert.Equal(2, (await AuditAsync(env, ClientAgentPolicyService.ChangedAction)).Count);
        Assert.All(ClientAgentUsage.All, key => Assert.True(FeatureUsageKeys.IsAllowed("feature:" + key), key));
    }

    [Fact]
    public async Task An_invalid_policy_is_refused_with_field_errors_and_nothing_is_stored()
    {
        await using var env = await CreateAsync(TestDatabase.Sqlite);
        var service = env.Services.GetRequiredService<ClientAgentPolicyService>();
        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            service.SaveAsync(new ClientAgentPolicy { Enabled = true, MaxDevicesPerUser = 0, SecretScan = "redact" }, "alice", null, CancellationToken.None));
        Assert.Equal([nameof(ClientAgentPolicy.MaxDevicesPerUser), nameof(ClientAgentPolicy.SecretScan)], error.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.False((await service.GetAsync()).Enabled);
        Assert.Empty(await AuditAsync(env, ClientAgentPolicyService.ChangedAction));
        Assert.False(await env.WithScopeAsync(sp => sp.GetRequiredService<IClientSyncDb>().Settings.AnyAsync(s => s.Key == ClientAgentPolicyService.SettingsKey)));
    }

    [Fact]
    public async Task A_change_signalled_by_another_process_is_read_at_once()
    {
        await using var env = await CreateAsync(TestDatabase.Sqlite);
        var service = env.Services.GetRequiredService<ClientAgentPolicyService>();
        Assert.False((await service.GetAsync()).Enabled);
        // Another process writes the policy directly (the cache of this one still says off).
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IClientSyncDb>();
            db.Settings.Add(new Core.Settings.SettingEntry { Key = ClientAgentPolicyService.SettingsKey, Value = """{"enabled":true}""" });
            return await db.SaveChangesAsync();
        });
        Assert.False((await service.GetAsync()).Enabled);
        await service.HandleAsync(new SettingsChanged("system"), CancellationToken.None);
        Assert.False((await service.GetAsync()).Enabled);
        await service.HandleAsync(new SettingsChanged(ClientAgentPolicyService.SettingsKey), CancellationToken.None);
        Assert.True((await service.GetAsync()).Enabled);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task The_administrators_are_told_once_that_the_client_agent_exists_and_is_off(TestDatabase database)
    {
        var publisher = new CapturingPublisher();
        await using var env = await CreateAsync(database, publisher: publisher);
        var notice = env.Services.GetRequiredService<ClientAgentNotice>();
        Assert.Null(await notice.RaisedAtAsync());

        // Several web hosts on one database start at the same time: exactly one raises it.
        var raised = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => notice.RaiseIfNeededAsync())));
        Assert.Equal(1, raised.Count(r => r));
        var notification = Assert.Single(Notices(publisher));
        Assert.Equal(NotificationEventTypes.ClientAgentAvailable, notification.Type);
        Assert.Equal(NotificationSeverity.Info, notification.Severity);
        Assert.Null(notification.ProjectId);
        Assert.Null(notification.UserId);
        // The type is for administrators only, delivered in-app (dismissed in the notification bell).
        var type = NotificationCatalog.Find(notification.Type)!;
        Assert.True(type.AdministratorsOnly);
        Assert.Equal([NotificationChannels.InApp], type.DefaultChannels);
        Assert.Equal(NotificationCatalog.ScopeSystem, type.Scope);
        Assert.NotNull(await notice.RaisedAtAsync());

        var audit = Assert.Single(await AuditAsync(env, ClientAgentNotice.RaisedAction));
        Assert.Equal((AuditActor.System.Actor, AuditChannels.System), (audit.Actor, audit.Channel));
        Assert.NotNull(AuditActions.Find(audit.Action));

        // Later starts, also after the feature was switched on and off again, never raise it again.
        Assert.False(await notice.RaiseIfNeededAsync());
        var service = env.Services.GetRequiredService<ClientAgentPolicyService>();
        await service.SaveAsync(new ClientAgentPolicy { Enabled = true }, "alice", null, CancellationToken.None);
        await service.SaveAsync(new ClientAgentPolicy { Enabled = false }, "alice", null, CancellationToken.None);
        Assert.False(await notice.RaiseIfNeededAsync());
        Assert.Single(Notices(publisher));
    }

    [Fact]
    public async Task No_notice_is_raised_in_local_mode_or_while_the_policy_is_on()
    {
        var publisher = new CapturingPublisher();
        await using (var local = await CreateAsync(TestDatabase.Sqlite, publisher: publisher, central: false))
        {
            Assert.False(await local.Services.GetRequiredService<ClientAgentNotice>().RaiseIfNeededAsync());
            Assert.Null(await local.Services.GetRequiredService<ClientAgentNotice>().RaisedAtAsync());
        }
        await using (var enabled = await CreateAsync(TestDatabase.Sqlite, publisher: publisher))
        {
            await enabled.Services.GetRequiredService<ClientAgentPolicyService>().SaveAsync(new ClientAgentPolicy { Enabled = true }, "alice", null, CancellationToken.None);
            var notice = enabled.Services.GetRequiredService<ClientAgentNotice>();
            Assert.False(await notice.RaiseIfNeededAsync());
            // Not recorded: if the feature is switched off again, the next start tells the administrators.
            Assert.Null(await notice.RaisedAtAsync());
            Assert.Empty(await AuditAsync(enabled, ClientAgentNotice.RaisedAction));
        }
        Assert.Empty(Notices(publisher));
    }

    [Fact]
    public async Task The_web_host_raises_the_notice_once_the_server_has_started()
    {
        var publisher = new CapturingPublisher();
        await using var env = await CreateAsync(TestDatabase.Sqlite, publisher: publisher);
        var lifetime = new TestLifetime();
        var hosted = new ClientAgentNoticeService(env.Services.GetRequiredService<ClientAgentNotice>(), lifetime, NullLogger<ClientAgentNoticeService>.Instance);
        await hosted.StartAsync(CancellationToken.None);
        Assert.Empty(Notices(publisher));
        lifetime.Started();
        var events = await publisher.WaitForAsync(NotificationEventTypes.ClientAgentAvailable);
        Assert.Single(events);
        await hosted.StopAsync(CancellationToken.None);
    }

    private sealed class TestLifetime : IHostApplicationLifetime
    {
        private readonly CancellationTokenSource started = new();

        public CancellationToken ApplicationStarted => started.Token;
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void Started() => started.Cancel();

        public void StopApplication()
        {
        }
    }
}
