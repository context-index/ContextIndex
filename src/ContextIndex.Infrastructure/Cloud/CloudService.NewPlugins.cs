// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Core.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>The wire format of <c>GET /api/v1/catalog/new?since=</c> (contract §3): the plugins that became active after <c>since</c>.</summary>
public sealed record CloudNewPluginsWire(DateTimeOffset? Since, List<CloudCatalogPlugin>? Plugins);

/// <summary>
/// The notification <c>plugin.new</c> (contract §13.14): once a day the maintenance pass asks the cloud for the plugins published since the
/// last check and announces each one (title, short description, a link to the store of Administration → Plugins). The first check only
/// sets the mark (an installation is not flooded with the whole catalog). Recipients turn the type on or off and choose its channels in the
/// notification settings like every other type (default: in-app, administrators). Only with the release switch on.
/// </summary>
public sealed partial class CloudService
{
    /// <summary>The store in the application (the cloud section of Administration → Plugins).</summary>
    public const string StoreLink = Extensions.PluginStoreLinks.Cloud;

    /// <summary>At most this many plugins are announced per check (the rest is in the store).</summary>
    public const int NewPluginsPerCheck = 20;

    private async Task<int> AnnounceNewPluginsAsync(CloudConnectionState state, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (state.NewPluginsCheckedAt is { } last && now - last < LicenseSyncInterval) return 0;
        if (state.NewPluginsCheckedAt is null)
        {
            // First check: start from now.
            await store.UpdateConnectionAsync(db, "system", s => s with { NewPluginsCheckedAt = now }, cancellationToken);
            return 0;
        }
        var since = state.NewPluginsCheckedAt.Value.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
        var result = await client.GetAsync<CloudNewPluginsWire>("api/v1/catalog/new?since=" + Uri.EscapeDataString(since), null, cancellationToken);
        await RecordContactAsync(result, cancellationToken);
        if (!result.Succeeded)
        {
            Count("commerce.plugin-new.check-failed");
            logger.LogInformation("Checking the ContextIndex Cloud for new plugins failed: {Error}", result.Error);
            return 0;
        }
        var plugins = (result.Value!.Plugins ?? [])
            .Where(p => !p.IsTest && p.Id is { Length: > 0 and <= 100 } && p.State is null or "active")
            .GroupBy(p => p.Id, StringComparer.Ordinal).Select(g => g.First())
            .Take(NewPluginsPerCheck).ToList();
        var publisher = services.GetService<INotificationPublisher>();
        foreach (var plugin in plugins)
        {
            var name = Clip(plugin.Name, 200) ?? plugin.Id!;
            var description = Clip(plugin.Description, 300) ?? "";
            if (publisher is not null)
            {
                await publisher.PublishAsync(new NotificationEvent
                {
                    Type = NotificationEventTypes.PluginNew,
                    Severity = NotificationSeverity.Info,
                    Title = $"New in the store: {name}",
                    Body = $"{name} is now available in the ContextIndex Cloud store. {description}".TrimEnd(),
                    Arguments = [name, description, plugin.Id!],
                    Link = StoreLink,
                    DedupKey = $"{NotificationEventTypes.PluginNew}|{plugin.Id}",
                    DedupWindow = TimeSpan.FromDays(400),
                    Data = new Dictionary<string, string> { ["plugin"] = plugin.Id! },
                    OccurredAt = now,
                }, cancellationToken);
            }
            Count("commerce.plugin-new.notified");
        }
        Count("commerce.plugin-new.checked");
        await store.UpdateConnectionAsync(db, "system", s => s with { NewPluginsCheckedAt = now }, cancellationToken);
        return plugins.Count;
    }
}
