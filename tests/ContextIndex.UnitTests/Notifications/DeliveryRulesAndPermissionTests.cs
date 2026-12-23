// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Notifications.Channels;
using ContextIndex.Modules.Notifications.Delivery;
using ContextIndex.Modules.Projects;

namespace ContextIndex.UnitTests.Notifications;

/// <summary>SSRF guard, backoff, deduplication/rate limiting, quiet hours, settings validation and subscription resolution with permissions.</summary>
public sealed class DeliveryRulesAndPermissionTests
{
    // ---------------------------------------------------------------- SSRF guard

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.1.2.3")]
    [InlineData("172.16.0.1")]
    [InlineData("192.168.1.10")]
    [InlineData("100.64.0.1")]
    [InlineData("::1")]
    [InlineData("fd00::1")]
    [InlineData("2002:a00:1::1")]
    [InlineData("2001:0:4136:e378::1")]
    [InlineData("192.88.99.1")]
    [InlineData("::ffff:127.0.0.1")]
    public void Internal_addresses_are_blocked_unless_allowed(string address)
    {
        var ip = IPAddress.Parse(address);
        Assert.False(new WebhookTargetGuard(false, false).IsAllowed(ip));
        Assert.True(new WebhookTargetGuard(true, false).IsAllowed(ip));
    }

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("224.0.0.1")]
    [InlineData("255.255.255.255")]
    [InlineData("::")]
    [InlineData("ff02::1")]
    [InlineData("169.254.169.254")]
    [InlineData("169.254.0.1")]
    [InlineData("168.63.129.16")]
    [InlineData("100.100.100.200")]
    [InlineData("fd00:ec2::254")]
    [InlineData("fe80::1")]
    [InlineData("::ffff:169.254.169.254")]
    public void Unspecified_link_local_multicast_and_broadcast_are_never_allowed(string address)
    {
        Assert.False(new WebhookTargetGuard(true, true).IsAllowed(IPAddress.Parse(address)));
    }

    [Fact]
    public void Personal_webhooks_never_reach_internal_targets_even_when_internal_targets_are_allowed()
    {
        var policy = new WebhookPolicySettings { AllowInternalTargets = true };
        Assert.True(WebhookTargetGuard.For(policy).IsAllowed(IPAddress.Parse("10.0.0.5")));
        Assert.False(WebhookTargetGuard.For(policy, personal: true).IsAllowed(IPAddress.Parse("10.0.0.5")));
        Assert.False(WebhookTargetGuard.For(policy, personal: true).IsAllowed(IPAddress.Loopback));
        Assert.True(WebhookTargetGuard.For(policy, personal: true).IsAllowed(IPAddress.Parse("52.96.1.1")));
    }

    [Fact]
    public void Public_addresses_are_allowed() => Assert.True(new WebhookTargetGuard(false, false).IsAllowed(IPAddress.Parse("52.96.1.1")));

    [Theory]
    [InlineData("https://hooks.example.com/x", false, null)]
    [InlineData("http://hooks.example.com/x", false, ServiceMessages.NtfWebhookHttpNotAllowed)]
    [InlineData("http://hooks.example.com/x", true, null)]
    [InlineData("https://user:pass@hooks.example.com/x", true, ServiceMessages.NtfWebhookUrlInvalid)]
    [InlineData("ftp://hooks.example.com/x", true, ServiceMessages.NtfWebhookUrlInvalid)]
    [InlineData("/relative", true, ServiceMessages.NtfWebhookUrlInvalid)]
    [InlineData("", true, ServiceMessages.NtfWebhookUrlInvalid)]
    public void Urls_must_be_absolute_https_without_credentials(string url, bool allowHttp, string? error)
    {
        Assert.Equal(error, new WebhookTargetGuard(true, allowHttp).CheckUrl(url, out _));
    }

    [Fact]
    public async Task A_host_that_resolves_to_any_internal_address_is_blocked()
    {
        var ct = TestContext.Current.CancellationToken;
        var mixed = new WebhookTargetGuard(false, false, (_, _) => Task.FromResult(new[] { IPAddress.Parse("52.96.1.1"), IPAddress.Parse("10.0.0.5") }));
        Assert.Equal(ServiceMessages.Format(ServiceMessages.NtfWebhookTargetBlocked, "hooks.example.com"),
            await mixed.CheckTargetAsync(new Uri("https://hooks.example.com/x"), ct));
        var rebinding = new WebhookTargetGuard(false, false, (_, _) => Task.FromResult(new[] { IPAddress.Loopback }));
        Assert.NotNull(await rebinding.CheckTargetAsync(new Uri("https://evil.example.com/x"), ct));
        var literal = new WebhookTargetGuard(false, false);
        Assert.NotNull(await literal.CheckTargetAsync(new Uri("https://169.254.169.254/latest/meta-data"), ct));
        Assert.NotNull(await literal.CheckTargetAsync(new Uri("https://[::1]/x"), ct));
        var publicOnly = new WebhookTargetGuard(false, false, (_, _) => Task.FromResult(new[] { IPAddress.Parse("52.96.1.1") }));
        Assert.Null(await publicOnly.CheckTargetAsync(new Uri("https://hooks.example.com/x"), ct));
        var internalAllowed = new WebhookTargetGuard(true, false, (_, _) => Task.FromResult(new[] { IPAddress.Parse("10.0.0.5") }));
        Assert.Null(await internalAllowed.CheckTargetAsync(new Uri("https://teams.corp.local/x"), ct));
        var unresolvable = new WebhookTargetGuard(true, false, (_, _) => throw new System.Net.Sockets.SocketException());
        Assert.Equal(ServiceMessages.Format(ServiceMessages.NtfWebhookUnresolvable, "nowhere.invalid"), await unresolvable.CheckTargetAsync(new Uri("https://nowhere.invalid/"), ct));
    }

    [Fact]
    public void Webhook_display_is_scheme_host_and_port_only()
    {
        Assert.Equal("https://prod-12.westeurope.logic.azure.com", WebhookTargetGuard.Display(new Uri("https://prod-12.westeurope.logic.azure.com/workflows/abc?sig=SECRET")));
        Assert.Equal("http://127.0.0.1:8080", WebhookTargetGuard.Display(new Uri("http://127.0.0.1:8080/hook?token=x")));
    }

    // ---------------------------------------------------------------- backoff, deduplication, rate limit, quiet hours

    [Fact]
    public void Backoff_doubles_from_30_seconds_up_to_one_hour()
    {
        Assert.Equal(TimeSpan.FromSeconds(30), DeliveryBackoff.DelayAfter(1, 0));
        Assert.Equal(TimeSpan.FromSeconds(60), DeliveryBackoff.DelayAfter(2, 0));
        Assert.Equal(TimeSpan.FromSeconds(120), DeliveryBackoff.DelayAfter(3, 0));
        Assert.Equal(TimeSpan.FromSeconds(240), DeliveryBackoff.DelayAfter(4, 0));
        Assert.Equal(TimeSpan.FromHours(1), DeliveryBackoff.DelayAfter(12, 0));
        Assert.Equal(TimeSpan.FromHours(1), DeliveryBackoff.DelayAfter(500, 0));
        // Jitter adds at most 20 %.
        Assert.InRange(DeliveryBackoff.DelayAfter(1, 0.999).TotalSeconds, 30, 36);
        Assert.True(DeliveryBackoff.DelayAfter(2, 0.5) > DeliveryBackoff.DelayAfter(2, 0));
    }

    [Fact]
    public void A_longer_retry_after_wins_but_is_capped()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), DeliveryBackoff.DelayAfter(1, 0, TimeSpan.FromMinutes(5)));
        Assert.Equal(TimeSpan.FromSeconds(30), DeliveryBackoff.DelayAfter(1, 0, TimeSpan.FromSeconds(1)));
        Assert.Equal(TimeSpan.FromHours(1), DeliveryBackoff.DelayAfter(1, 0, TimeSpan.FromDays(1)));
    }

    [Fact]
    public void Duplicates_within_the_window_are_suppressed_and_rate_limits_spare_critical_events()
    {
        var now = DateTimeOffset.UtcNow;
        var window = TimeSpan.FromMinutes(30);
        Assert.Equal(ThrottleDecision.Duplicate, DeliveryThrottle.Decide(NotificationSeverity.Critical, now, now.AddMinutes(-10), window, 0, 30));
        Assert.Equal(ThrottleDecision.Send, DeliveryThrottle.Decide(NotificationSeverity.Warning, now, now.AddMinutes(-31), window, 0, 30));
        Assert.Equal(ThrottleDecision.Send, DeliveryThrottle.Decide(NotificationSeverity.Warning, now, now.AddMinutes(-1), TimeSpan.Zero, 0, 30));
        Assert.Equal(ThrottleDecision.RateLimited, DeliveryThrottle.Decide(NotificationSeverity.Warning, now, null, window, 30, 30));
        Assert.Equal(ThrottleDecision.Send, DeliveryThrottle.Decide(NotificationSeverity.Warning, now, null, window, 29, 30));
        Assert.Equal(ThrottleDecision.Send, DeliveryThrottle.Decide(NotificationSeverity.Critical, now, null, window, 500, 30));
    }

    [Fact]
    public void Quiet_hours_cross_midnight_and_end_at_the_local_end_time()
    {
        var utc = TimeZoneInfo.Utc;
        var night = new DateTimeOffset(2026, 11, 21, 23, 15, 0, TimeSpan.Zero);
        Assert.Equal(new DateTimeOffset(2026, 11, 22, 7, 0, 0, TimeSpan.Zero), QuietHours.QuietUntil(night, 22 * 60, 7 * 60, utc));
        var early = new DateTimeOffset(2026, 11, 22, 3, 0, 0, TimeSpan.Zero);
        Assert.Equal(new DateTimeOffset(2026, 11, 22, 7, 0, 0, TimeSpan.Zero), QuietHours.QuietUntil(early, 22 * 60, 7 * 60, utc));
        Assert.Null(QuietHours.QuietUntil(new DateTimeOffset(2026, 11, 22, 12, 0, 0, TimeSpan.Zero), 22 * 60, 7 * 60, utc));
        Assert.Equal(new DateTimeOffset(2026, 11, 22, 14, 0, 0, TimeSpan.Zero), QuietHours.QuietUntil(new DateTimeOffset(2026, 11, 22, 13, 0, 0, TimeSpan.Zero), 12 * 60, 14 * 60, utc));
        Assert.Null(QuietHours.QuietUntil(night, 8 * 60, 8 * 60, utc));
        Assert.Null(QuietHours.QuietUntil(night, null, 7 * 60, utc));
        var plusTwo = TimeZoneInfo.CreateCustomTimeZone("plus2", TimeSpan.FromHours(2), "plus2", "plus2");
        // 21:30 UTC = 23:30 local: quiet until 07:00 local = 05:00 UTC.
        Assert.Equal(new DateTimeOffset(2026, 11, 22, 5, 0, 0, TimeSpan.Zero), QuietHours.QuietUntil(new DateTimeOffset(2026, 11, 21, 21, 30, 0, TimeSpan.Zero), 22 * 60, 7 * 60, plusTwo));
    }

    /// <summary>Without a saved (or with an unknown) time zone, quiet hours follow the server's local time zone, not UTC.</summary>
    [Fact]
    public void Quiet_hours_without_a_saved_time_zone_use_the_server_time_zone()
    {
        Assert.Same(TimeZoneInfo.Local, QuietHours.FindZone(null));
        Assert.Same(TimeZoneInfo.Local, QuietHours.FindZone("   "));
        Assert.Same(TimeZoneInfo.Local, QuietHours.FindZone("No/Such_Zone"));
        Assert.Null(QuietHours.TryFindZone(null));
        Assert.Null(QuietHours.TryFindZone("No/Such_Zone"));
        Assert.Equal(TimeZoneInfo.Utc.Id, QuietHours.FindZone(TimeZoneInfo.Utc.Id).Id);

        var server = TimeZoneInfo.CreateCustomTimeZone("plus5", TimeSpan.FromHours(5), "plus5", "plus5");
        Assert.Same(server, QuietHours.FindZone(null, server));
        Assert.Equal(TimeZoneInfo.Utc.Id, QuietHours.FindZone(TimeZoneInfo.Utc.Id, server).Id);
        // 20:00 UTC = 01:00 at the server: inside 22:00-07:00 there, quiet until 07:00 server time = 02:00 UTC.
        Assert.Equal(new DateTimeOffset(2026, 11, 22, 2, 0, 0, TimeSpan.Zero),
            QuietHours.QuietUntil(new DateTimeOffset(2026, 11, 21, 20, 0, 0, TimeSpan.Zero), 22 * 60, 7 * 60, QuietHours.FindZone(null, server)));
    }

    // ---------------------------------------------------------------- settings

    [Fact]
    public void Settings_validation_reports_field_keys()
    {
        var settings = new NotificationSettings
        {
            PublicBaseUrl = "ftp://x",
            Email = new EmailChannelSettings { Enabled = true, Port = 0, Security = "ssl", FromAddress = "not-an-address" },
            Delivery = new DeliverySettings { MaxAttempts = 0 },
            Channels = { ["pager"] = new ChannelPolicy() },
            Types = { ["no.such.type"] = new TypePolicy() },
        };
        var ex = Assert.Throws<ValidationException>(settings.Validate);
        foreach (var key in new[] { "publicBaseUrl", "email.port", "email.security", "email.host", "email.fromAddress", "delivery.maxAttempts", "channels", "types" })
            Assert.True(ex.Errors.ContainsKey(key), key);
        new NotificationSettings().Validate();
    }

    // ---------------------------------------------------------------- subscriptions and permissions

    private static readonly IReadOnlyDictionary<(string, string), bool> None = new Dictionary<(string, string), bool>();

    private static NotificationRecipient Admin => new("admin", true, null);

    private static NotificationRecipient Reader(params string[] projects) => new("reader", false, projects.ToHashSet());

    private static NotificationEvent Event(string type, NotificationSeverity severity = NotificationSeverity.Warning, string? projectId = null, string? userId = null) =>
        new() { Type = type, Severity = severity, Title = "t", ProjectId = projectId, UserId = userId };

    [Fact]
    public void Administrators_receive_every_type_users_only_what_concerns_them()
    {
        var settings = new NotificationSettings();
        var cpu = settings.TypePolicyFor(NotificationCatalog.Find(NotificationEventTypes.CpuHigh)!);
        var indexing = settings.TypePolicyFor(NotificationCatalog.Find(NotificationEventTypes.IndexingFailed)!);
        Assert.True(SubscriptionResolver.CanReceive(cpu, Admin, Event(cpu.Type.Id)));
        Assert.False(SubscriptionResolver.CanReceive(cpu, Reader("shop"), Event(cpu.Type.Id)));
        Assert.False(SubscriptionResolver.CanSubscribe(cpu, Reader("shop")));
        Assert.True(SubscriptionResolver.CanSubscribe(indexing, Reader()));
        Assert.True(SubscriptionResolver.CanReceive(indexing, Reader("shop"), Event(indexing.Type.Id, projectId: "shop")));
        Assert.False(SubscriptionResolver.CanReceive(indexing, Reader("shop"), Event(indexing.Type.Id, projectId: "hr")));
        Assert.True(SubscriptionResolver.CanReceive(indexing, Admin, Event(indexing.Type.Id, projectId: "hr")));
    }

    [Fact]
    public void Security_types_are_admin_only_by_default_and_then_reach_only_the_affected_user()
    {
        var settings = new NotificationSettings();
        var key = NotificationCatalog.Find(NotificationEventTypes.ApiKeyCreated)!;
        Assert.False(SubscriptionResolver.CanReceive(settings.TypePolicyFor(key), Reader(), Event(key.Id, userId: "reader")));
        settings.Types[key.Id] = new TypePolicy { AdministratorsOnly = false };
        var opened = settings.TypePolicyFor(key);
        Assert.True(SubscriptionResolver.CanReceive(opened, Reader(), Event(key.Id, userId: "reader")));
        Assert.False(SubscriptionResolver.CanReceive(opened, Reader(), Event(key.Id, userId: "someone-else")));
        Assert.True(SubscriptionResolver.CanReceive(opened, Admin, Event(key.Id, userId: "someone-else")));
    }

    [Fact]
    public void Channels_follow_defaults_preferences_mandatory_policies_and_minimum_severity()
    {
        var settings = new NotificationSettings();
        var type = NotificationCatalog.Find(NotificationEventTypes.IndexingFailed)!;
        var reader = Reader("shop");
        var notification = Event(type.Id, NotificationSeverity.Critical, "shop");
        Assert.Equal([NotificationChannels.InApp, NotificationChannels.Email],
            SubscriptionResolver.ChannelsFor(settings, settings.TypePolicyFor(type), reader, notification, None));

        // The user's choice wins over the default.
        var prefs = new Dictionary<(string, string), bool> { [(type.Id, NotificationChannels.Email)] = false, [(type.Id, NotificationChannels.Telegram)] = true };
        Assert.Equal([NotificationChannels.InApp, NotificationChannels.Telegram],
            SubscriptionResolver.ChannelsFor(settings, settings.TypePolicyFor(type), reader, notification, prefs));

        // Mandatory: the default channels cannot be turned off.
        settings.Types[type.Id] = new TypePolicy { Mandatory = true };
        var mandatory = settings.TypePolicyFor(type);
        Assert.Contains(NotificationChannels.Email, SubscriptionResolver.ChannelsFor(settings, mandatory, reader, notification, prefs));
        Assert.Equal(SubscriptionLocks.Mandatory, SubscriptionResolver.LockOf(settings, mandatory, NotificationChannels.Email, reader));
        Assert.Null(SubscriptionResolver.LockOf(settings, mandatory, NotificationChannels.Telegram, reader));

        // A channel reserved for administrators is never used for users, but still for administrators.
        settings.Channels[NotificationChannels.Telegram] = new ChannelPolicy { AllowUsers = false };
        Assert.DoesNotContain(NotificationChannels.Telegram, SubscriptionResolver.ChannelsFor(settings, mandatory, reader, notification, prefs));
        Assert.Equal(SubscriptionLocks.ChannelNotAllowed, SubscriptionResolver.LockOf(settings, mandatory, NotificationChannels.Telegram, reader));
        Assert.False(SubscriptionResolver.IsSubscribed(settings, mandatory, NotificationChannels.Telegram, reader, prefs));
        Assert.Contains(NotificationChannels.Telegram, SubscriptionResolver.ChannelsFor(settings, mandatory, Admin, notification,
            new Dictionary<(string, string), bool> { [(type.Id, NotificationChannels.Telegram)] = true }));

        // Events below a channel's minimum severity are not sent on it.
        settings.Channels[NotificationChannels.Email] = new ChannelPolicy { MinSeverity = NotificationSeverities.Critical };
        Assert.DoesNotContain(NotificationChannels.Email,
            SubscriptionResolver.ChannelsFor(settings, mandatory, reader, Event(type.Id, NotificationSeverity.Warning, "shop"), None));
        Assert.Contains(NotificationChannels.Email, SubscriptionResolver.ChannelsFor(settings, mandatory, reader, notification, None));
    }

    [Fact]
    public void Every_catalog_type_has_a_unique_id_a_known_group_and_valid_default_channels()
    {
        Assert.Equal(NotificationCatalog.All.Count, NotificationCatalog.All.Select(t => t.Id).Distinct().Count());
        foreach (var type in NotificationCatalog.All)
        {
            Assert.Contains(type.Group, NotificationGroups.All);
            Assert.All(type.DefaultChannels, c => Assert.True(NotificationChannels.IsValid(c)));
            Assert.Contains(type.Scope, new[] { NotificationCatalog.ScopeProject, NotificationCatalog.ScopeUser, NotificationCatalog.ScopeSystem });
        }
        // Resource and security events are for administrators by default.
        Assert.All(NotificationCatalog.All.Where(t => t.Group is NotificationGroups.Resources or NotificationGroups.Security), t => Assert.True(t.AdministratorsOnly, t.Id));
    }
}
