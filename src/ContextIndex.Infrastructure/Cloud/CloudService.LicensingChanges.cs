// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>
/// The notification <c>plugin.licensing_change</c> (a free plugin becomes paid on an announced date, at least 30 days ahead): the signed catalog
/// carries the date (<c>licensingModel.licensingChangesAt</c>) while the change is announced. Once a day the maintenance pass tells the
/// administrators of an installation that holds the free-plugin licence of an installed plugin with such a date: at first sight
/// (<see cref="LicensingChangeStages.Announcement"/>), again when 7 days or fewer are left (<see cref="LicensingChangeStages.Reminder"/>), and,
/// when the date disappears from the catalog before it is reached (cancelled, or held while sales are closed), that the announced change no
/// longer applies (<see cref="LicensingChangeStages.Withdrawn"/>). The free licence is renewed until the date; licences issued before run until
/// they expire, then the plugin pauses; ContextIndex keeps working. Neutral texts (no sales wording); in-app by default.
/// </summary>
public sealed partial class CloudService
{
    /// <summary>The reminder is raised when this many days or fewer are left until the date.</summary>
    public const int LicensingChangeReminderDays = 7;

    /// <summary>
    /// Raises the due <c>plugin.licensing_change</c> notices; the catalog is fetched first when the stored one is older than a day (only while a
    /// free-plugin licence is held). Returns the number of notices raised.
    /// </summary>
    private async Task<int> NotifyLicensingChangesAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var held = state.FreeLicenses.Values.Where(f => f.Kind == CloudFreeLicenseKinds.Free && !f.BecamePaid).Select(f => f.PluginId).ToHashSet(StringComparer.Ordinal);
        if (held.Count == 0 && state.LicensingChangesNotified.Count == 0) return 0;
        var catalog = await store.ReadCatalogAsync(db, cancellationToken);
        if (held.Count > 0 && (catalog.FetchedAt is not { } fetched || now - fetched >= LicenseSyncInterval))
        {
            try
            {
                await RefreshCatalogAsync(SystemScope, cancellationToken);
            }
            catch (Exception ex) when (ex is ValidationException or CloudUnavailableException)
            {
                logger.LogInformation("Refreshing the catalog for the licensing changes failed: {Message}", ex.Message);
            }
            catalog = await store.ReadCatalogAsync(db, cancellationToken);
        }
        // Without a fresh catalog of this cloud and version nothing is decided (a failed fetch or a missing catalog never withdraws a notice).
        if (catalog.Source != client.BaseUri.AbsoluteUri || catalog.HostVersion != CloudClient.HostVersion || catalog.Error is not null || catalog.Plugins.Count == 0)
            return 0;
        var installed = await InstalledFreePluginsAsync(cancellationToken);
        var entries = catalog.Plugins.Where(p => p.Id is { Length: > 0 } && !p.IsTest).GroupBy(p => p.Id!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var plan = LicensingChangeNotices(state, entries, installed, now);
        var publisher = services.GetService<INotificationPublisher>();
        foreach (var notice in plan.Notices)
        {
            if (publisher is not null) await publisher.PublishAsync(notice.Event, cancellationToken);
            Count("commerce.licensing-change.notified." + notice.Stage);
        }
        if (plan.Notified.Count != state.LicensingChangesNotified.Count
            || plan.Notified.Any(n => !state.LicensingChangesNotified.TryGetValue(n.Key, out var told) || told != n.Value))
            await store.UpdateConnectionAsync(db, "system", s => s with { LicensingChangesNotified = plan.Notified }, cancellationToken);
        return plan.Notices.Count;
    }

    /// <summary>A notice to raise and its stage (<see cref="LicensingChangeStages"/>).</summary>
    internal sealed record LicensingChangeNotice(string PluginId, string Stage, NotificationEvent Event);

    /// <summary>The notices due now and the new record of the announced dates this installation was told about.</summary>
    internal sealed record LicensingChangePlan(IReadOnlyList<LicensingChangeNotice> Notices, Dictionary<string, CloudLicensingChangeNotified> Notified);

    /// <summary>
    /// Decides the notices (pure): for every installed plugin whose free-plugin licence is held and whose catalog entry carries a date still ahead,
    /// the announcement (more than 7 days left) or the reminder, each once per date; for every date told about before that the catalog entry no
    /// longer carries (the plugin still installed, its licence still held, the date not reached), the withdrawn notice. A moved date is a new
    /// announcement. The notification centre also drops a repeated notice by its <c>DedupKey</c> (plugin, date, stage).
    /// </summary>
    internal static LicensingChangePlan LicensingChangeNotices(CloudConnectionState state, IReadOnlyDictionary<string, CloudCatalogPlugin> catalog,
        IReadOnlySet<string> installed, DateTimeOffset now)
    {
        var notices = new List<LicensingChangeNotice>();
        var notified = new Dictionary<string, CloudLicensingChangeNotified>(StringComparer.Ordinal);
        foreach (var free in state.FreeLicenses.Values.Where(f => f.Kind == CloudFreeLicenseKinds.Free && !f.BecamePaid).OrderBy(f => f.PluginId, StringComparer.Ordinal))
        {
            if (!installed.Contains(free.PluginId) || !catalog.TryGetValue(free.PluginId, out var plugin) || plugin.State == "retired") continue;
            if (LicensingOf(plugin)?.LicensingChangesAt is not { } date || date <= now) continue;
            var days = (int)Math.Ceiling((date - now).TotalDays);
            var stage = days <= LicensingChangeReminderDays ? LicensingChangeStages.Reminder : LicensingChangeStages.Announcement;
            var told = state.LicensingChangesNotified.GetValueOrDefault(free.PluginId);
            notified[free.PluginId] = new CloudLicensingChangeNotified(date, stage);
            if (told is not null && told.Date == date && (told.Stage == stage || told.Stage == LicensingChangeStages.Reminder)) continue;
            notices.Add(new LicensingChangeNotice(free.PluginId, stage, LicensingChangeEvent(free.PluginId, NameOf(plugin), date, days, stage, now)));
        }
        foreach (var (pluginId, told) in state.LicensingChangesNotified.OrderBy(n => n.Key, StringComparer.Ordinal))
        {
            if (notified.ContainsKey(pluginId) || told.Date <= now) continue;
            // Only a plugin still installed with its free licence held hears that the change no longer applies; anything else is forgotten quietly.
            if (!installed.Contains(pluginId) || !state.FreeLicenses.TryGetValue(pluginId, out var free) || free.Kind != CloudFreeLicenseKinds.Free || free.BecamePaid) continue;
            if (!catalog.TryGetValue(pluginId, out var plugin))
            {
                notified[pluginId] = told; // not listed in this catalog: decided on a later pass
                continue;
            }
            if (LicensingOf(plugin)?.LicensingChangesAt is not null) continue; // a date in the past: the change happened
            notices.Add(new LicensingChangeNotice(pluginId, LicensingChangeStages.Withdrawn,
                LicensingChangeEvent(pluginId, NameOf(plugin), told.Date, 0, LicensingChangeStages.Withdrawn, now)));
        }
        return new LicensingChangePlan(notices, notified);
    }

    private static string NameOf(CloudCatalogPlugin plugin) => Clip(plugin.Name, 200) ?? plugin.Id!;

    /// <summary>The notification of one stage: arguments plugin name, date (UTC, yyyy-MM-dd), the stage's message (a translated service message).</summary>
    internal static NotificationEvent LicensingChangeEvent(string pluginId, string name, DateTimeOffset date, int days, string stage, DateTimeOffset now)
    {
        var day = date.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var message = stage switch
        {
            LicensingChangeStages.Reminder => ServiceMessages.Format(ServiceMessages.CloudLicensingChangeReminder, name, day, days.ToString(CultureInfo.InvariantCulture)),
            LicensingChangeStages.Withdrawn => ServiceMessages.Format(ServiceMessages.CloudLicensingChangeWithdrawn, name, day),
            _ => ServiceMessages.Format(ServiceMessages.CloudLicensingChangeAnnounced, name, day),
        };
        return new NotificationEvent
        {
            Type = NotificationEventTypes.PluginLicensingChange,
            Severity = stage == LicensingChangeStages.Reminder ? NotificationSeverity.Warning : NotificationSeverity.Info,
            Title = $"Licensing change of {name} on {day}",
            Body = message,
            Arguments = [name, day, message],
            Link = Extensions.PluginStoreLinks.Installed(pluginId),
            DedupKey = $"{NotificationEventTypes.PluginLicensingChange}|{pluginId}|{day}|{stage}",
            // Repeats are prevented by the record of what was told (LicensingChangesNotified); a short window lets a date announced again
            // after it was withdrawn (sales closed and reopened) be told again.
            DedupWindow = TimeSpan.FromDays(1),
            Data = new Dictionary<string, string> { ["plugin"] = pluginId, ["date"] = day, ["stage"] = stage },
            OccurredAt = now,
        };
    }
}

/// <summary>The stages of the notification <c>plugin.licensing_change</c> (also the suffix of its usage counts).</summary>
public static class LicensingChangeStages
{
    /// <summary>First sight of an announced date more than 7 days ahead.</summary>
    public const string Announcement = "announcement";
    /// <summary>7 days or fewer before the date.</summary>
    public const string Reminder = "reminder";
    /// <summary>The announced date disappeared from the catalog before it was reached.</summary>
    public const string Withdrawn = "withdrawn";
}
