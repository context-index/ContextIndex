// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Notifications;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Notifications;
using ContextIndex.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.Cloud.CloudServiceTests;

namespace ContextIndex.IntegrationTests.Cloud;

/// <summary>
/// The notification <c>plugin.new</c>: the maintenance pass asks the fake cloud once a day for the plugins published since the last check
/// (<c>GET /api/v1/catalog/new?since=</c>) and announces each new active plugin once, with a link to the store; the first check only sets the mark.
/// </summary>
public sealed class CloudNewPluginTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task New_plugins_are_announced_once_with_a_link_to_the_store()
    {
        var publisher = new CapturingPublisher();
        await using var setup = await CreateAsync(configure: s => s.AddSingleton<INotificationPublisher>(publisher));

        // The type is in the notification settings (administrators, in-app by default).
        var type = NotificationCatalog.Find(NotificationEventTypes.PluginNew);
        Assert.NotNull(type);
        Assert.True(type.AdministratorsOnly);
        Assert.Equal([NotificationChannels.InApp], type.DefaultChannels);

        // The first check only sets the mark: the existing catalog is not announced.
        var first = await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        Assert.Equal(0, first.NewPlugins);
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == "/api/v1/catalog/new");
        Assert.Contains("newPluginsCheckedAt", await setup.SettingAsync(CloudStateStore.ConnectionKey), StringComparison.Ordinal);

        // A plugin is published; within the day nothing is asked.
        setup.Time.Now += TimeSpan.FromHours(2);
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.graph-view", "Graph view", PublishedAt: setup.Time.Now));
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.gone", "Gone", State: "retired", PublishedAt: setup.Time.Now));
        Assert.Equal(0, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).NewPlugins);
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == "/api/v1/catalog/new");

        // The next day: one notification for the new active plugin.
        setup.Time.Now += TimeSpan.FromDays(1);
        Assert.Equal(1, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).NewPlugins);
        var call = Assert.Single(setup.Cloud.Calls, c => c.Path == "/api/v1/catalog/new");
        Assert.Contains("since=", call.Query, StringComparison.Ordinal);
        Assert.False(call.Headers.ContainsKey("Authorization"));
        var notification = Assert.Single(publisher.Events, e => e.Type == NotificationEventTypes.PluginNew);
        Assert.Equal("New in the store: Graph view", notification.Title);
        Assert.Equal("Graph view is now available in the ContextIndex Cloud store. Graph view for tests.", notification.Body);
        Assert.Equal(["Graph view", "Graph view for tests.", "contextindex.graph-view"], notification.Arguments);
        Assert.Equal(CloudService.StoreLink, notification.Link);
        Assert.Equal("plugin.new|contextindex.graph-view", notification.EffectiveDedupKey);

        // The day after: the plugin is not announced again.
        setup.Time.Now += TimeSpan.FromDays(1);
        Assert.Equal(0, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).NewPlugins);
        Assert.Single(publisher.Events, e => e.Type == NotificationEventTypes.PluginNew);
    }

    [Fact]
    public async Task Offline_the_check_is_retried_and_nothing_is_lost()
    {
        var publisher = new CapturingPublisher();
        await using var setup = await CreateAsync(configure: s => s.AddSingleton<INotificationPublisher>(publisher));
        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        setup.Time.Now += TimeSpan.FromHours(1);
        setup.Cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.graph-view", "Graph view", PublishedAt: setup.Time.Now));
        setup.Time.Now += TimeSpan.FromDays(1);
        setup.Cloud.Offline = true;
        Assert.Equal(0, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).NewPlugins);
        setup.Cloud.Offline = false;
        setup.Time.Now += TimeSpan.FromHours(1);
        Assert.Equal(1, (await setup.RunAsync(s => s.RunMaintenanceAsync(Ct))).NewPlugins);
        Assert.Single(publisher.Events, e => e.Type == NotificationEventTypes.PluginNew);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_type_is_offered_in_the_notification_settings_only_with_the_release_switch_on(bool enabled)
    {
        await using var setup = await CreateAsync(enabled: enabled);
        await using var scope = setup.Env.Services.CreateAsyncScope();
        var view = await scope.ServiceProvider.GetRequiredService<NotificationAdminService>().GetAsync(TestEnvironment.Admin, Ct);
        Assert.Equal(enabled, view.Types.Any(t => t.Id == NotificationEventTypes.PluginNew));
        Assert.Contains(view.Types, t => t.Id == NotificationEventTypes.UpdateAvailable);
    }
}
