// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Cloud;

public sealed partial class CloudPluginOffers
{
    private const string Dismissals = "plugin-teaser-dismissals";

    public async Task<IReadOnlyList<PluginSectionOffer>> ForSectionAsync(AccessScope scope, string section, CancellationToken cancellationToken)
    {
        if (!options.Commerce.Enabled || scope.UserId is not { Length: > 0 } user) return [];
        var origin = services.GetRequiredService<CloudClient>().BaseUri;
        var catalog = await store.ReadCatalogAsync(db, cancellationToken);
        if (catalog.Deployment != "production" || catalog.Source != origin.AbsoluteUri || catalog.HostVersion != CloudClient.HostVersion ||
            catalog.Error is not null || catalog.Fingerprint is not { Length: > 0 } || catalog.Commerce is not { SalesOpen: true }) return [];
        var candidates = catalog.Plugins.Where(p => IsSectionOffer(p, section, origin)).ToArray();
        if (candidates.Length == 0) return [];
        var connection = await store.ReadConnectionAsync(db, cancellationToken);
        if (connection.StatusSource != origin.AbsoluteUri || connection.Status is not { SalesOpen: true } status || !IsProduction(status.Deployment)) return [];
        var dismissed = await services.GetRequiredService<ExtensionStateStore>().GetAsync<Dictionary<string, HashSet<string>>>(Dismissals, cancellationToken);
        var licenses = await services.GetRequiredService<PluginLicenseService>().GetAllAsync(candidates.Select(p => p.Id!), cancellationToken);
        var offers = new List<PluginSectionOffer>();
        foreach (var plugin in candidates)
        {
            if (dismissed.GetValueOrDefault(user)?.Contains(plugin.Id!) == true ||
                HasLicensedInstallation(licenses.GetValueOrDefault(plugin.Id!)?.Licensed == true, () => Installed(plugin.Id!))) continue;
            var logo = PluginCatalogImages.Parse(plugin.Logo);
            offers.Add(new(plugin.Id!, plugin.Name!, plugin.StoreUrl!, origin.AbsoluteUri, plugin.Teaser!.Translations,
                logo, PluginCatalogImages.ParseScreenshots(plugin.Screenshots, logo is not null)));
        }
        return offers;
    }

    internal static bool HasLicensedInstallation(bool licensed, Func<bool> installed) => licensed && installed();

    internal static bool IsSectionOffer(CloudCatalogPlugin plugin, string section, Uri origin) =>
        plugin.Premium && plugin.ForSale && plugin.State is "active" or "live" &&
        plugin.Publisher == "ContextIndex" && plugin.Package?.Status == "live" && IsPublishedAcceleratorCandidate(plugin) &&
        plugin.Teaser?.Extends?.Contains(section, StringComparer.Ordinal) == true &&
        plugin.Teaser.Translations?.TryGetValue("en", out var english) == true && english is { Info.Length: > 0, Features.Count: > 0 } &&
        Uri.TryCreate(plugin.StoreUrl, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps &&
        url.GetLeftPart(UriPartial.Authority) == origin.GetLeftPart(UriPartial.Authority) && url.UserInfo.Length == 0;

    public async Task DismissAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken)
    {
        if (scope.UserId is not { Length: > 0 } user) throw new AccessDeniedException("A signed-in user is required.");
        var changed = false;
        var state = services.GetRequiredService<ExtensionStateStore>();
        await state.UpdateAsync<Dictionary<string, HashSet<string>>>(Dismissals, scope.DisplayName, users =>
        {
            if (!users.TryGetValue(user, out var plugins)) users[user] = plugins = [];
            changed = plugins.Add(pluginId);
            return users;
        }, cancellationToken);
        if (changed)
        {
            await PluginAccess.AuditAsync(services.GetRequiredService<IAuditLog>(), scope, "plugins.teaser.dismissed", pluginId,
                true, AuditChanges.Describe(("dismissed", false, true))!, cancellationToken);
            services.GetService<ExtensionUsageMeter>()?.Count("plugins.teaser.dismissed");
        }
    }
}
