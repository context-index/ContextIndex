// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using Bunit;
using ContextIndex.Core.Notifications;
using ContextIndex.Modules.Notifications;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>The notification matrices (My notifications, Administration → Notifications) and the "Send test" buttons.</summary>
public sealed class NotificationUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public NotificationUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    [Theory]
    [InlineData("en", "E-mail is captured")]
    [InlineData("ar", "يلتقط خادم بريد التطوير")]
    public void Development_capture_notice_shows_the_local_inbox(string language, string expected)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var inbox = new Uri("http://127.0.0.1:21080");
        var notice = this.context.Render<ContextIndex.Web.Components.Pages.Admin.DevelopmentMailNotice>(
            parameters => parameters.Add(component => component.Inbox, inbox));
        var banner = One(notice, "[data-ui-id='admin.notifications.mail-capture']");
        Assert.Contains(expected, banner.TextContent, StringComparison.Ordinal);
        Assert.Equal(inbox.AbsoluteUri, banner.QuerySelector("a")!.GetAttribute("href"));
        var hidden = this.context.Render<ContextIndex.Web.Components.Pages.Admin.DevelopmentMailNotice>(
            parameters => parameters.Add(component => component.Inbox, (Uri?)null));
        Assert.Empty(All(hidden, "[data-ui-id='admin.notifications.mail-capture']"));
    }

    private static MyNotificationsView View() => new()
    {
        UserId = "u1",
        Telegram = new MyTelegramView(false, null, false, null, null, null, null),
        Channels =
        [
            new MyChannelView(NotificationChannels.InApp, true, true, true, NotificationSeverities.Info),
            new MyChannelView(NotificationChannels.Email, true, true, false, NotificationSeverities.Info),
            new MyChannelView(NotificationChannels.Telegram, false, true, false, NotificationSeverities.Warning),
            new MyChannelView(NotificationChannels.Webhook, false, false, false, NotificationSeverities.Info),
        ],
        Types =
        [
            new SubscriptionRow(NotificationEventTypes.IndexingFailed, NotificationGroups.System, "critical", NotificationCatalog.ScopeProject,
            [
                new SubscriptionCell(NotificationChannels.InApp, true, true, null),
                new SubscriptionCell(NotificationChannels.Email, true, true, SubscriptionLocks.Mandatory),
                new SubscriptionCell(NotificationChannels.Telegram, false, false, SubscriptionLocks.ChannelNotAllowed),
                new SubscriptionCell(NotificationChannels.Webhook, false, false, SubscriptionLocks.ChannelNotAllowed),
            ]),
            new SubscriptionRow(NotificationEventTypes.IndexStale, NotificationGroups.System, "warning", NotificationCatalog.ScopeProject,
            [
                new SubscriptionCell(NotificationChannels.InApp, true, true, null),
                new SubscriptionCell(NotificationChannels.Email, false, false, null),
                new SubscriptionCell(NotificationChannels.Telegram, false, false, SubscriptionLocks.ChannelNotAllowed),
                new SubscriptionCell(NotificationChannels.Webhook, false, false, SubscriptionLocks.ChannelNotAllowed),
            ]),
        ],
    };

    [Fact]
    public void The_subscription_matrix_shows_locks_and_reports_changes()
    {
        var changes = new List<(string, string, bool)>();
        var pending = new Dictionary<(string Type, string Channel), bool>();
        var cut = context.Render<SubscriptionMatrix>(p => p.Add(c => c.View, View()).Add(c => c.Pending, pending)
            .Add(c => c.OnChange, ((string Type, string Channel, bool Value) change) => changes.Add(change)));

        var rows = All(cut, "[data-testid=myntf-row]");
        Assert.Equal(2, rows.Count);
        Assert.Contains("Indexing failed", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Equal("System", One(cut, ".ci-myntf-group th").TextContent.Trim());
        // Mandatory: checked and disabled with a "Required" label; reserved channels: no checkbox.
        var mandatory = rows[0].QuerySelector("input[data-testid=myntf-cell-email]")!;
        Assert.True(mandatory.HasAttribute("checked"));
        Assert.True(mandatory.HasAttribute("disabled"));
        Assert.Contains("Required", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Null(rows[0].QuerySelector("input[data-testid=myntf-cell-telegram]"));
        Assert.Contains("Not available to you", rows[0].TextContent, StringComparison.Ordinal);
        // Header notes: minimum severity, missing target.
        var header = One(cut, "thead").TextContent;
        Assert.Contains("no target yet", header, StringComparison.Ordinal);

        var stale = rows[1].QuerySelector("input[data-testid=myntf-cell-email]")!;
        Assert.False(stale.HasAttribute("checked"));
        Assert.Equal("Stale index by E-mail", stale.GetAttribute("aria-label") ?? One(cut, $"label[for='{stale.Id}']").TextContent.Trim());
        stale.Change(true);
        Assert.Equal([(NotificationEventTypes.IndexStale, NotificationChannels.Email, true)], changes);

        // A pending change overrides the stored value.
        pending[(NotificationEventTypes.IndexStale, NotificationChannels.Email)] = true;
        cut.Render(p => p.Add(c => c.Pending, pending));
        Assert.True(All(cut, "[data-testid=myntf-row]")[1].QuerySelector("input[data-testid=myntf-cell-email]")!.HasAttribute("checked"));
    }

    private static SubscriptionRow PluginRow(bool available) =>
        new("plugins.acme.insights.weekly-savings", NotificationGroups.Plugins, "info", NotificationCatalog.ScopeSystem,
        [
            new SubscriptionCell(NotificationChannels.InApp, true, true, available ? null : SubscriptionLocks.PluginUnavailable),
            new SubscriptionCell(NotificationChannels.Email, false, false, available ? null : SubscriptionLocks.PluginUnavailable),
            new SubscriptionCell(NotificationChannels.Telegram, false, false, SubscriptionLocks.ChannelNotAllowed),
            new SubscriptionCell(NotificationChannels.Webhook, false, false, SubscriptionLocks.ChannelNotAllowed),
        ])
        {
            PluginId = "acme.insights", PluginName = "Acme insights", Name = "Weekly token savings", Description = "A summary every Monday.",
            Available = available, Unavailable = available ? null : PluginNotificationUnavailable.Licence,
            UnavailableDetail = available ? null : "The plugin's licence is expired.",
        };

    [Fact]
    public void A_plugin_type_shows_its_name_and_plugin_and_while_unavailable_the_reason_with_the_stored_choices_disabled()
    {
        var usable = context.Render<SubscriptionMatrix>(p => p.Add(c => c.View, View() with { Types = [.. View().Types, PluginRow(true)] }));
        var row = One(usable, "[data-testid=myntf-row][data-type='plugins.acme.insights.weekly-savings']");
        Assert.Contains("Weekly token savings", row.TextContent, StringComparison.Ordinal);
        Assert.Contains("From the plugin Acme insights", row.TextContent, StringComparison.Ordinal);
        Assert.Equal("Plugins", All(usable, ".ci-myntf-group th").Last().TextContent.Trim());
        Assert.False(row.QuerySelector("input[data-testid=myntf-cell-inapp]")!.HasAttribute("disabled"));
        Assert.Empty(All(usable, "[data-testid=myntf-unavailable]"));

        var expired = context.Render<SubscriptionMatrix>(p => p.Add(c => c.View, View() with { Types = [.. View().Types, PluginRow(false)] }));
        row = One(expired, "[data-testid=myntf-row][data-type='plugins.acme.insights.weekly-savings']");
        Assert.Equal("false", row.GetAttribute("data-available"));
        var reason = One(expired, "[data-testid=myntf-unavailable]");
        Assert.Contains("the licence of Acme insights does not allow it now", reason.TextContent, StringComparison.Ordinal);
        Assert.Contains("Renew the licence or start a trial", reason.TextContent, StringComparison.Ordinal);
        // The stored choice is shown, but it cannot be changed.
        var inApp = row.QuerySelector("input[data-testid=myntf-cell-inapp]")!;
        Assert.True(inApp.HasAttribute("checked"));
        Assert.True(inApp.HasAttribute("disabled"));
        Assert.True(row.QuerySelector("input[data-testid=myntf-cell-email]")!.HasAttribute("disabled"));
    }

    [Fact]
    public void An_unavailable_plugin_type_is_explained_in_arabic_right_to_left()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var cut = context.Render<SubscriptionMatrix>(p => p.Add(c => c.View, View() with { Types = [PluginRow(false)] }));
        var reason = One(cut, "[data-testid=myntf-unavailable]").TextContent;
        Assert.Contains("غير متاح", reason, StringComparison.Ordinal);
        Assert.Contains("Acme insights", reason, StringComparison.Ordinal);
        Assert.DoesNotContain("Not available", cut.Markup, StringComparison.Ordinal);
        Assert.Equal("المكوّنات الإضافية", One(cut, ".ci-myntf-group th").TextContent.Trim());
        // The plugin's own name stays as the plugin wrote it.
        Assert.Contains("Weekly token savings", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void The_type_matrix_disables_an_unavailable_plugin_type_and_names_the_reason()
    {
        var types = new List<NotificationTypeView>
        {
            new("plugins.acme.insights.weekly-savings", NotificationGroups.Plugins, "info", true, true, false, [NotificationChannels.InApp], [NotificationChannels.InApp],
                NotificationCatalog.ScopeSystem)
            {
                PluginId = "acme.insights", PluginName = "Acme insights", Name = "Weekly token savings", Available = false,
                Unavailable = PluginNotificationUnavailable.NotInstalled,
            },
        };
        var rows = types.ToDictionary(t => t.Id, t => new NotificationTypeRow { AdministratorsOnly = true, Channels = [NotificationChannels.InApp] });
        var cut = context.Render<NotificationTypeMatrix>(p => p.Add(c => c.Types, types).Add(c => c.Rows, rows));
        var row = One(cut, "[data-testid=ntf-type-row]");
        Assert.Contains("Weekly token savings", row.TextContent, StringComparison.Ordinal);
        Assert.Contains("the plugin Acme insights is not installed", One(cut, "[data-testid=ntf-type-unavailable]").TextContent, StringComparison.Ordinal);
        Assert.All(row.QuerySelectorAll("input"), input => Assert.True(input.HasAttribute("disabled")));
        Assert.Single(All(cut, ".ci-ntf-group"));
    }

    [Fact]
    public void The_subscription_matrix_is_localized()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        var cut = context.Render<SubscriptionMatrix>(p => p.Add(c => c.View, View()));
        Assert.DoesNotContain("Indexing failed", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Not available to you", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("E-Mail", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void The_type_matrix_edits_audience_mandatory_and_default_channels()
    {
        var settings = new NotificationSettings();
        var types = NotificationAdminService.TypeViews(settings);
        var rows = types.ToDictionary(t => t.Id, t => new NotificationTypeRow
        {
            AdministratorsOnly = t.AdministratorsOnly, Mandatory = t.Mandatory, Channels = new HashSet<string>(t.DefaultChannels, StringComparer.Ordinal),
        });
        var cut = context.Render<NotificationTypeMatrix>(p => p.Add(c => c.Types, types).Add(c => c.Rows, rows));

        Assert.Equal(NotificationCatalog.All.Count, All(cut, "[data-testid=ntf-type-row]").Count);
        // Every group with a type (the plugins' group only with a plugin type).
        Assert.Equal(NotificationGroups.All.Count(g => NotificationCatalog.All.Any(t => t.Group == g)), All(cut, ".ci-ntf-group").Count);
        var cpu = One(cut, $"[data-testid=ntf-type-row][data-type='{NotificationEventTypes.CpuHigh}']");
        Assert.True(cpu.QuerySelector("input[data-testid=ntf-admin-only]")!.HasAttribute("checked"));
        Assert.True(cpu.QuerySelector("input[data-testid=ntf-default-inapp]")!.HasAttribute("checked"));
        Assert.False(cpu.QuerySelector("input[data-testid=ntf-default-email]")!.HasAttribute("checked"));

        cpu.QuerySelector("input[data-testid=ntf-default-email]")!.Change(true);
        One(cut, $"[data-testid=ntf-type-row][data-type='{NotificationEventTypes.CpuHigh}'] input[data-testid=ntf-admin-only]").Change(false);
        One(cut, $"[data-testid=ntf-type-row][data-type='{NotificationEventTypes.CpuHigh}'] input[data-testid=ntf-mandatory]").Change(true);
        Assert.Contains(NotificationChannels.Email, rows[NotificationEventTypes.CpuHigh].Channels);
        Assert.False(rows[NotificationEventTypes.CpuHigh].AdministratorsOnly);
        Assert.True(rows[NotificationEventTypes.CpuHigh].Mandatory);
    }

    [Fact]
    public async Task The_test_button_shows_success_and_the_sanitized_error()
    {
        var outcome = new NotificationTestResult(true, null, 7);
        var calls = 0;
        var cut = context.Render<NotificationTestButton>(p => p.Add(c => c.TestId, "ntf-test")
            .Add(c => c.OnTest, () => { calls++; return Task.FromResult<NotificationTestResult?>(outcome); })
            .AddChildContent("Send test"));
        Assert.Empty(All(cut, "[data-testid=ntf-test-result]"));
        Assert.Equal("Send test", One(cut, "button[data-testid=ntf-test]").TextContent.Trim());

        await cut.InvokeAsync(() => One(cut, "button[data-testid=ntf-test]").Click());
        var result = One(cut, "[data-testid=ntf-test-result]");
        Assert.Equal("true", result.GetAttribute("data-success"));
        Assert.Equal("status", result.GetAttribute("role"));
        Assert.Contains("The test message was sent.", result.TextContent, StringComparison.Ordinal);

        outcome = new NotificationTestResult(false, "HTTP 404 Not Found", 8);
        await cut.InvokeAsync(() => One(cut, "button[data-testid=ntf-test]").Click());
        result = One(cut, "[data-testid=ntf-test-result]");
        Assert.Equal("false", result.GetAttribute("data-success"));
        Assert.Contains("The test message could not be sent: HTTP 404 Not Found", result.TextContent, StringComparison.Ordinal);
        Assert.Equal(2, calls);
    }

    [Fact]
    public void A_bot_check_without_a_chat_names_the_bot()
    {
        var cut = context.Render<TestOutcome>(p => p.Add(c => c.Result, new NotificationTestResult(true, null, null, "@ci_bot")).Add(c => c.Label, "Telegram").Add(c => c.TestId, "t"));
        Assert.Contains("Telegram: The bot @ci_bot works.", One(cut, "[data-testid=t]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_event_type_channel_group_and_status_has_a_name_in_every_language()
    {
        var localizer = context.Services.GetService(typeof(Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>)) as Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>;
        Assert.NotNull(localizer);
        foreach (var language in UiLanguages.All)
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language.Code);
            foreach (var type in NotificationCatalog.All)
            {
                Assert.NotEqual(type.Id, NotificationUi.TypeName(localizer!, type.Id));
                Assert.False(localizer![NotificationTextKeys.Title(type.Id)].ResourceNotFound, type.Id);
                Assert.False(localizer[NotificationTextKeys.Body(type.Id)].ResourceNotFound, type.Id);
            }
            foreach (var channel in NotificationChannels.All) Assert.NotEqual(channel, NotificationUi.ChannelName(localizer!, channel));
            foreach (var group in NotificationGroups.All) Assert.NotEqual(group, NotificationUi.GroupName(localizer!, group));
            foreach (var status in DeliveryStatus.All) Assert.NotEqual(status, NotificationUi.StatusName(localizer!, status));
            foreach (var format in WebhookFormats.All) Assert.NotEqual(format, NotificationUi.FormatName(localizer!, format));
        }
    }
}
