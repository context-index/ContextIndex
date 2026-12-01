// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.Extensions;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Notifications.Delivery;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.IntegrationTests.Notifications;

/// <summary>
/// The extension point notification-types (plugin API 1.6): a plugin's own notification types are listed in the users' and the
/// administrators' settings and delivered through the host's channels while the plugin is usable; when it stops being usable (here: its
/// licence expires) nothing of it is delivered, the settings show the types as unavailable with the reason and refuse to switch them on, every
/// stored choice is kept, and everything applies again once the licence is renewed. Raising, refusals and availability changes are audited.
/// </summary>
public sealed class PluginNotificationTypeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string TypeId = "plugins.test.plugin.weekly-savings";

    private sealed class SavingsNotifications() : TestExtension("notifications"), INotificationTypeProvider
    {
        public IPluginNotifications? Sender { get; private set; }
        public int Attached;

        public IReadOnlyList<PluginNotificationType> GetNotificationTypes() =>
        [
            new("weekly-savings", "Weekly token savings", "A summary of last week's savings.")
            {
                AdministratorsOnly = false, DefaultChannels = [PluginNotificationChannels.InApp], Severity = PluginNotificationSeverities.Info,
                Translations = new Dictionary<string, PluginNotificationText> { ["de"] = new("Wöchentliche Token-Ersparnis", "Eine Zusammenfassung der letzten Woche.") },
            },
            new("budget-exceeded", "Budget exceeded", "The daily token budget was exceeded.") { Group = "unknown-group", Severity = PluginNotificationSeverities.Warning },
            // Left out: an invalid id, a duplicate, a type without a name.
            new("Bad Id", "Bad", ""),
            new("weekly-savings", "Duplicate", ""),
            new("no-name", " ", ""),
        ];

        public void AttachNotifications(IPluginNotifications notifications)
        {
            Sender = notifications;
            Interlocked.Increment(ref Attached);
        }
    }

    private sealed record Kit(TestEnvironment Env, FakeExtensionResolver Resolver, PluginNotificationTypeService Service, SavingsNotifications Plugin,
        AccessScope Admin, AccessScope Reader) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Env.DisposeAsync();

        public Task<T> WithAsync<T>(Func<IServiceProvider, Task<T>> action) => Env.WithScopeAsync(action);

        public Task<List<NotificationDelivery>> DeliveriesAsync() =>
            WithAsync(sp => sp.GetRequiredService<INotificationsDb>().NotificationDeliveries.AsNoTracking().Where(d => d.EventType == TypeId).ToListAsync(Ct));

        public Task<List<AuditEvent>> AuditAsync(string action) =>
            WithAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync(Ct));

        public Task<MyNotificationsView> MyAsync(AccessScope scope) => WithAsync(sp => sp.GetRequiredService<MyNotificationsService>().GetAsync(scope, Ct));
    }

    private static async Task<Kit> CreateAsync()
    {
        var resolver = new FakeExtensionResolver();
        var env = await TestEnvironment.CreateAsync(configureServices: s =>
        {
            s.AddSingleton<IExtensionPointResolver>(resolver);
            // The test host is a CLI host (no delivery); the outbox is filled as on the web host.
            s.Replace(ServiceDescriptor.Singleton<INotificationPublisher>(sp => sp.GetRequiredService<NotificationPublisher>()));
        });
        var (adminId, readerId) = await env.WithScopeAsync(async sp =>
        {
            var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
            foreach (var role in Roles.All)
                if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));
            var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = new ApplicationUser { UserName = "pn-admin", DisplayName = "Admin", Email = "admin@example.com" };
            var reader = new ApplicationUser { UserName = "pn-reader", DisplayName = "Reader", Email = "reader@example.com" };
            Assert.True((await users.CreateAsync(admin, "Correct-Horse-Battery-1")).Succeeded);
            Assert.True((await users.CreateAsync(reader, "Correct-Horse-Battery-2")).Succeeded);
            await users.AddToRoleAsync(admin, Roles.Administrator);
            await users.AddToRoleAsync(reader, Roles.Reader);
            return (admin.Id, reader.Id);
        });
        var plugin = new SavingsNotifications();
        resolver.Add(PluginExtensionPoints.NotificationTypes, plugin);
        var admin = new AccessScope
        {
            IsAuthenticated = true, UserId = adminId, DisplayName = "pn-admin", IsAdministrator = true, CanManageAll = true, ReadableProjects = null, ManageableProjects = null,
        };
        var reader = new AccessScope { IsAuthenticated = true, UserId = readerId, DisplayName = "pn-reader", ReadableProjects = new HashSet<string>(), ManageableProjects = new HashSet<string>() };
        return new Kit(env, resolver, env.Services.GetRequiredService<PluginNotificationTypeService>(), plugin, admin, reader);
    }

    [Fact]
    public async Task A_plugins_types_are_listed_and_delivered_while_it_is_usable_and_kept_but_unavailable_after_its_licence_expired()
    {
        await using var kit = await CreateAsync();
        var availability = kit.Env.Services.GetRequiredService<NotificationTypeAvailability>();
        Assert.Same(kit.Service, availability.Plugins);

        // Usable: both valid types, checked (an unknown group is filed under the plugins' group), with the sender handed over once.
        var types = kit.Service.Types();
        Assert.Equal(["plugins.test.plugin.budget-exceeded", TypeId], types.Select(t => t.Type.Id).Order(StringComparer.Ordinal));
        Assert.All(types, t => Assert.True(t.Usable));
        Assert.Equal(NotificationGroups.Plugins, types.Single(t => t.Type.Id.EndsWith("budget-exceeded", StringComparison.Ordinal)).Type.Group);
        kit.Service.Types();
        Assert.Equal(1, kit.Plugin.Attached);
        await kit.Service.FlushAsync();
        Assert.Equal(2, (await kit.AuditAsync("notification-type.registered")).Count);

        // The reader sees the per-user type (not the administrators' one), in her language, and subscribes to e-mail as well.
        var my = await kit.MyAsync(kit.Reader);
        var row = Assert.Single(my.Types, t => t.PluginId is not null);
        Assert.Equal((TypeId, "Weekly token savings", "Test plugin", true), (row.Type, row.Name, row.PluginName, row.Available));
        await kit.WithAsync(sp => sp.GetRequiredService<MyNotificationsService>().SavePreferencesAsync(kit.Reader,
            [new PreferenceChange(TypeId, NotificationChannels.Email, true)], Ct));
        var previousCulture = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("de-CH");
        try { Assert.Equal("Wöchentliche Token-Ersparnis", Assert.Single((await kit.MyAsync(kit.Reader)).Types, t => t.PluginId is not null).Name); }
        finally { System.Globalization.CultureInfo.CurrentUICulture = previousCulture; }

        // Raised by the plugin: delivered like a built-in notification and audited.
        var sender = Assert.IsAssignableFrom<IPluginNotifications>(kit.Plugin.Sender);
        var raised = await sender.RaiseAsync(new PluginNotification("weekly-savings", "1.2 M tokens saved", "Last week the index saved 1.2 M tokens.")
        {
            UserId = kit.Reader.UserId, Link = "/plugins/test.plugin/insights",
        }, Ct);
        Assert.True(raised.Accepted);
        var deliveries = await kit.DeliveriesAsync();
        Assert.Contains(deliveries, d => d.UserId == kit.Reader.UserId && d.Channel == NotificationChannels.InApp && d.Title == "1.2 M tokens saved");
        Assert.All(deliveries, d => Assert.Equal("/plugins/test.plugin/insights", d.Link));
        Assert.Equal((false, PluginNotificationResult.UnknownType),
            ((await sender.RaiseAsync(new PluginNotification("other-plugins-type", "x", "y"), Ct)).Accepted, (await sender.RaiseAsync(new PluginNotification("other-plugins-type", "x", "y"), Ct)).Reason));
        var audit = await kit.AuditAsync("plugin.notification-raised");
        Assert.Equal(("plugin:test.plugin", TypeId, true), (audit[0].Actor, audit[0].Target, audit[0].Success));

        // The licence expires: nothing is delivered any more, the settings show the type as unavailable with the reason.
        kit.Resolver.Clear(PluginExtensionPoints.NotificationTypes);
        kit.Service.Explain = _ => (PluginNotificationUnavailable.Licence, "The plugin's licence is expired.");
        var expired = kit.Service.Types().Single(t => t.Type.Id == TypeId);
        Assert.Equal((false, PluginNotificationUnavailable.Licence, "Weekly token savings"), (expired.Usable, expired.Reason, expired.Type.Name));
        await kit.Service.FlushAsync();
        var change = Assert.Single(await kit.AuditAsync("notification-type.availability-changed"), a => a.Target == TypeId);
        Assert.Contains("yes", change.Details, StringComparison.Ordinal);
        Assert.Contains("no (licence)", change.Details, StringComparison.Ordinal);

        var before = (await kit.DeliveriesAsync()).Count;
        var refused = await sender.RaiseAsync(new PluginNotification("weekly-savings", "Still there?", "No.") { UserId = kit.Reader.UserId }, Ct);
        Assert.Equal((false, PluginNotificationResult.NotUsable), (refused.Accepted, refused.Reason));
        await kit.Env.Services.GetRequiredService<INotificationPublisher>().PublishAsync(new NotificationEvent { Type = TypeId, Title = "Direct", UserId = kit.Reader.UserId }, Ct);
        Assert.Equal(before, (await kit.DeliveriesAsync()).Count);
        Assert.Contains(await kit.AuditAsync("plugin.notification-raised"), a => !a.Success && a.Details!.Contains("not-usable", StringComparison.Ordinal));

        my = await kit.MyAsync(kit.Reader);
        row = Assert.Single(my.Types, t => t.PluginId is not null);
        Assert.Equal((false, PluginNotificationUnavailable.Licence), (row.Available, row.Unavailable));
        // The stored choice is kept (and shown), every cell is locked.
        Assert.True(row.Cells.Single(c => c.Channel == NotificationChannels.Email).Subscribed);
        Assert.All(row.Cells.Where(c => c.Lock != SubscriptionLocks.ChannelNotAllowed), c => Assert.Equal(SubscriptionLocks.PluginUnavailable, c.Lock));
        var cannot = await Assert.ThrowsAsync<ValidationException>(() => kit.WithAsync(sp => sp.GetRequiredService<MyNotificationsService>().SavePreferencesAsync(kit.Reader,
            [new PreferenceChange(TypeId, NotificationChannels.Webhook, true)], Ct)));
        Assert.Contains("cannot be switched on while its plugin is not usable", cannot.Errors.Values.Single().Single(), StringComparison.Ordinal);

        // Administrators see it in the matrix as unavailable; its policy cannot change, other settings can be saved.
        var adminView = await kit.WithAsync(sp => sp.GetRequiredService<NotificationAdminService>().GetAsync(kit.Admin, Ct));
        var type = Assert.Single(adminView.Types, t => t.Id == TypeId);
        Assert.Equal((false, PluginNotificationUnavailable.Licence, "Test plugin"), (type.Available, type.Unavailable, type.PluginName));
        var changed = adminView.Settings.Clone();
        changed.Types[TypeId] = new TypePolicy { Mandatory = true };
        await Assert.ThrowsAsync<ValidationException>(() => kit.WithAsync(sp => sp.GetRequiredService<NotificationAdminService>().SaveAsync(kit.Admin,
            new NotificationSettingsUpdate { Settings = changed }, Ct)));
        var unchanged = adminView.Settings.Clone();
        unchanged.Delivery.MaxPerRecipientPerHour = 50;
        await kit.WithAsync(sp => sp.GetRequiredService<NotificationAdminService>().SaveAsync(kit.Admin, new NotificationSettingsUpdate { Settings = unchanged }, Ct));

        // Renewed: available again with the kept choice, delivered again.
        kit.Resolver.Add(PluginExtensionPoints.NotificationTypes, kit.Plugin);
        Assert.True(kit.Service.Types().Single(t => t.Type.Id == TypeId).Usable);
        row = Assert.Single((await kit.MyAsync(kit.Reader)).Types, t => t.PluginId is not null);
        Assert.True(row.Available);
        Assert.True(row.Cells.Single(c => c.Channel == NotificationChannels.Email).Subscribed);
        Assert.True((await sender.RaiseAsync(new PluginNotification("weekly-savings", "Back again", "Renewed.") { UserId = kit.Reader.UserId }, Ct)).Accepted);
        Assert.Contains(await kit.DeliveriesAsync(), d => d.Title == "Back again");
        await kit.Service.FlushAsync();
        Assert.Contains(await kit.AuditAsync("notification-type.availability-changed"), a => a.Target == TypeId && a.Details!.Contains("no (licence) → yes", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Raising_is_checked_plain_text_only_safe_links_and_limited_per_minute()
    {
        await using var kit = await CreateAsync();
        kit.Service.Types();
        var sender = kit.Plugin.Sender!;
        Assert.Equal(PluginNotificationResult.Invalid, (await sender.RaiseAsync(new PluginNotification("weekly-savings", " ", "x"), Ct)).Reason);
        Assert.True((await sender.RaiseAsync(new PluginNotification("weekly-savings", "Saved\u0007 <b>tokens</b>", "Line one\nLine two")
        {
            Link = "javascript:alert(1)", UserId = kit.Reader.UserId,
        }, Ct)).Accepted);
        var delivery = (await kit.DeliveriesAsync()).First();
        Assert.Equal("Saved <b>tokens</b>", delivery.Title);
        Assert.Null(delivery.Link);
        var accepted = 1;
        for (var i = 0; i < PluginNotificationLimits.MaxPerMinute + 5; i++)
            if ((await sender.RaiseAsync(new PluginNotification("weekly-savings", "n" + i, "b") { DedupKey = "k" + i }, Ct)).Accepted) accepted++;
        Assert.Equal(PluginNotificationLimits.MaxPerMinute, accepted);
        Assert.Equal(PluginNotificationResult.RateLimited, (await sender.RaiseAsync(new PluginNotification("weekly-savings", "late", "b"), Ct)).Reason);
    }

    [Fact]
    public async Task Types_of_a_plugin_that_was_removed_keep_their_name_and_are_explained_as_not_installed()
    {
        await using var kit = await CreateAsync();
        kit.Service.Types();
        await kit.Service.FlushAsync();
        kit.Resolver.Clear(PluginExtensionPoints.NotificationTypes);
        // The real reason: no contribution of the plugin is active in the host (it was removed).
        var state = kit.Service.Types().Single(t => t.Type.Id == TypeId);
        Assert.Equal((false, PluginNotificationUnavailable.NotInstalled, "Weekly token savings"), (state.Usable, state.Reason, state.Type.Name));
        Assert.Contains("not installed", state.Detail, StringComparison.Ordinal);
        // The settings document keeps the type's policy (its id has the form of a plugin type).
        var settings = new NotificationSettings();
        settings.Types[TypeId] = new TypePolicy { Mandatory = true };
        settings.Validate();
        settings.Types["plugins..bad"] = new TypePolicy();
        Assert.Throws<ValidationException>(() => settings.Validate());
    }
}
