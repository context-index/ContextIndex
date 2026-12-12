// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Modules.Notifications;

namespace ContextIndex.IntegrationTests.Cloud;

/// <summary>
/// The notification <c>plugin.licensing_change</c> (card "free plugin becomes paid with 30-day notice"): which notices the maintenance pass
/// raises for the catalog's <c>licensingChangesAt</c> of an installed free plugin whose free-plugin licence is held. The end-to-end pass against
/// the fake cloud is in <see cref="FreePluginLicenceTests"/>.
/// </summary>
public sealed class CloudLicensingChangeTests
{
    private const string Plugin = "acme.free-lines";
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Date = new(2027, 3, 1, 0, 0, 0, TimeSpan.Zero);

    private static CloudConnectionState State(string kind = CloudFreeLicenseKinds.Free, bool becamePaid = false,
        CloudLicensingChangeNotified? told = null) => new()
    {
        FreeLicenses = new Dictionary<string, CloudFreeLicenseState>(StringComparer.Ordinal)
        {
            [Plugin] = new() { Kind = kind, PluginId = Plugin, LicenseId = "L-1", ExpiresAt = Now.AddDays(10), BecamePaid = becamePaid },
        },
        LicensingChangesNotified = told is null
            ? new Dictionary<string, CloudLicensingChangeNotified>(StringComparer.Ordinal)
            : new Dictionary<string, CloudLicensingChangeNotified>(StringComparer.Ordinal) { [Plugin] = told },
    };

    private static Dictionary<string, CloudCatalogPlugin> Catalog(DateTimeOffset? date, string state = "active") => new(StringComparer.Ordinal)
    {
        [Plugin] = new CloudCatalogPlugin
        {
            Id = Plugin, Name = "Free lines", State = state,
            LicensingModel = new CloudCatalogLicensingModel { Scenario = "A", Personal = "none", SeatModel = "device", LicensingChangesAt = date },
        },
    };

    private static readonly IReadOnlySet<string> Installed = new HashSet<string>(StringComparer.Ordinal) { Plugin };

    private static CloudService.LicensingChangePlan Plan(CloudConnectionState state, Dictionary<string, CloudCatalogPlugin> catalog, DateTimeOffset now,
        IReadOnlySet<string>? installed = null) => CloudService.LicensingChangeNotices(state, catalog, installed ?? Installed, now);

    [Fact]
    public void The_type_is_an_in_app_licences_type_for_administrators_offered_with_the_release_switch()
    {
        var type = NotificationCatalog.Find(NotificationEventTypes.PluginLicensingChange);
        Assert.NotNull(type);
        Assert.Equal("plugin.licensing_change", type.Id);
        Assert.Equal(NotificationGroups.Licenses, type.Group);
        Assert.True(type.AdministratorsOnly);
        Assert.Equal([NotificationChannels.InApp], type.DefaultChannels);
        Assert.Equal(NotificationCatalog.ScopeSystem, type.Scope);
        Assert.True(type.Commerce);
    }

    [Fact]
    public void An_announced_date_is_notified_once_with_a_neutral_text_and_a_link_to_the_plugin()
    {
        var plan = Plan(State(), Catalog(Date), Now);
        var notice = Assert.Single(plan.Notices);
        Assert.Equal(LicensingChangeStages.Announcement, notice.Stage);
        var e = notice.Event;
        Assert.Equal(NotificationEventTypes.PluginLicensingChange, e.Type);
        Assert.Equal(NotificationSeverity.Info, e.Severity);
        Assert.Equal("Licensing change of Free lines on 2027-03-01", e.Title);
        Assert.Equal(ServiceMessages.Format(ServiceMessages.CloudLicensingChangeAnnounced, "Free lines", "2027-03-01"), e.Body);
        Assert.Equal(["Free lines", "2027-03-01", e.Body], e.Arguments);
        Assert.Equal(PluginStoreLinks.Installed(Plugin), e.Link);
        Assert.Equal("plugin.licensing_change|acme.free-lines|2027-03-01|announcement", e.EffectiveDedupKey);
        // No sales wording in any stage (the texts are shown whatever the cloud's sales switch).
        foreach (var text in new[] { ServiceMessages.CloudLicensingChangeAnnounced, ServiceMessages.CloudLicensingChangeReminder, ServiceMessages.CloudLicensingChangeWithdrawn })
            Assert.DoesNotMatch("(?i)price|buy|purchase|offer|sale|discount|promotion", text);
        Assert.Equal(new CloudLicensingChangeNotified(Date, LicensingChangeStages.Announcement), plan.Notified[Plugin]);

        // The next pass with the same date raises nothing.
        Assert.Empty(Plan(State(told: plan.Notified[Plugin]), Catalog(Date), Now.AddDays(1)).Notices);
    }

    [Fact]
    public void Seven_days_or_fewer_before_the_date_the_reminder_follows_once_and_a_first_sight_that_late_is_the_reminder_only()
    {
        var told = new CloudLicensingChangeNotified(Date, LicensingChangeStages.Announcement);
        Assert.Empty(Plan(State(told: told), Catalog(Date), Date.AddDays(-8)).Notices);
        var reminder = Assert.Single(Plan(State(told: told), Catalog(Date), Date.AddDays(-7)).Notices);
        Assert.Equal((LicensingChangeStages.Reminder, NotificationSeverity.Warning), (reminder.Stage, reminder.Event.Severity));
        Assert.Equal(ServiceMessages.Format(ServiceMessages.CloudLicensingChangeReminder, "Free lines", "2027-03-01", "7"), reminder.Event.Body);
        Assert.Empty(Plan(State(told: new(Date, LicensingChangeStages.Reminder)), Catalog(Date), Date.AddDays(-2)).Notices);

        var late = Assert.Single(Plan(State(), Catalog(Date), Date.AddDays(-3)).Notices);
        Assert.Equal(LicensingChangeStages.Reminder, late.Stage);
    }

    [Fact]
    public void A_moved_date_is_a_new_announcement_and_a_reached_date_is_forgotten_quietly()
    {
        var later = Date.AddDays(30);
        var moved = Plan(State(told: new(Date, LicensingChangeStages.Reminder)), Catalog(later), Date.AddDays(-2));
        Assert.Equal(LicensingChangeStages.Announcement, Assert.Single(moved.Notices).Stage);
        Assert.Equal(later, moved.Notified[Plugin].Date);

        var reached = Plan(State(told: new(Date, LicensingChangeStages.Reminder)), Catalog(Date), Date.AddHours(1));
        Assert.Empty(reached.Notices);
        Assert.Empty(reached.Notified);
    }

    [Fact]
    public void A_date_that_disappears_before_it_is_reached_says_the_change_no_longer_applies_once()
    {
        var told = new CloudLicensingChangeNotified(Date, LicensingChangeStages.Announcement);
        var plan = Plan(State(told: told), Catalog(null), Now);
        var notice = Assert.Single(plan.Notices);
        Assert.Equal((LicensingChangeStages.Withdrawn, NotificationSeverity.Info), (notice.Stage, notice.Event.Severity));
        Assert.Equal(ServiceMessages.Format(ServiceMessages.CloudLicensingChangeWithdrawn, "Free lines", "2027-03-01"), notice.Event.Body);
        Assert.Equal("plugin.licensing_change|acme.free-lines|2027-03-01|withdrawn", notice.Event.EffectiveDedupKey);
        Assert.Empty(plan.Notified);

        // A catalog that does not list the plugin decides nothing (kept for a later pass).
        var unlisted = Plan(State(told: told), new Dictionary<string, CloudCatalogPlugin>(StringComparer.Ordinal), Now);
        Assert.Empty(unlisted.Notices);
        Assert.Equal(told, unlisted.Notified[Plugin]);
    }

    [Fact]
    public void Nothing_is_raised_without_the_held_free_plugin_licence_of_an_installed_plugin()
    {
        // A Personal licence, a plugin that already became paid, a plugin not installed, a retired catalog entry, a date in the past.
        Assert.Empty(Plan(State(kind: CloudFreeLicenseKinds.Personal), Catalog(Date), Now).Notices);
        Assert.Empty(Plan(State(becamePaid: true), Catalog(Date), Now).Notices);
        Assert.Empty(Plan(State(), Catalog(Date), Now, new HashSet<string>(StringComparer.Ordinal)).Notices);
        Assert.Empty(Plan(State(), Catalog(Date, state: "retired"), Now).Notices);
        Assert.Empty(Plan(State(), Catalog(Now.AddMinutes(-1)), Now).Notices);
        // ... and none of them hears "no longer applies" either: the record is dropped quietly.
        var told = new CloudLicensingChangeNotified(Date, LicensingChangeStages.Announcement);
        var uninstalled = Plan(State(told: told), Catalog(null), Now, new HashSet<string>(StringComparer.Ordinal));
        Assert.Empty(uninstalled.Notices);
        Assert.Empty(uninstalled.Notified);
        Assert.Empty(Plan(State(becamePaid: true, told: told), Catalog(null), Now).Notices);
    }
}
