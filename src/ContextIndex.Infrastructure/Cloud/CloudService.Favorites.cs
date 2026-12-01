// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>The favourites of a cloud account (proposed contract addition: <c>GET</c> and <c>PUT /api/v1/account/favourites</c>).</summary>
public sealed record CloudFavoritesWire(List<CloudFavoriteWire>? Favourites);

/// <summary>One mark: the plugin id, favourite or removed, and when it changed. Nothing else is sent.</summary>
public sealed record CloudFavoriteWire(string? PluginId, bool Favourite, DateTimeOffset ChangedAt);

/// <summary>
/// The store favourites of the linked account (<see cref="IPluginFavoritesCloud"/>). Only while commerce is on and the installation is linked,
/// and only for the ContextIndex user whose e-mail is the linked account's (the account is one person's; the other users' favourites stay on
/// this server). Sent: plugin ids, favourite or removed, and the change time. The cloud does not offer the endpoints yet: a 404, 405 or 501
/// (or any failure) means "unavailable", the favourites stay local and the cloud is asked again after six hours.
/// </summary>
public sealed partial class CloudService : IPluginFavoritesCloud
{
    public const string FavoritesPath = "api/v1/account/favourites";

    private static DateTimeOffset favoritesUnavailableUntil;

    public async Task<PluginFavoritesSyncResult> SyncAsync(AccessScope scope, IReadOnlyList<PluginFavoriteMark> marks, CancellationToken cancellationToken)
    {
        if (!Enabled) return new(PluginFavoritesSyncStates.Local);
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        if (!state.Linked || store.Unprotect(state.ProtectedToken) is not { } token) return new(PluginFavoritesSyncStates.Local);
        if (state.AccountEmail is not { Length: > 0 } accountEmail || scope.UserId is not { Length: > 0 } userId) return new(PluginFavoritesSyncStates.OtherAccount);
        var normalized = accountEmail.Trim().ToUpperInvariant();
        if (!await db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.NormalizedEmail == normalized, cancellationToken))
            return new(PluginFavoritesSyncStates.OtherAccount);
        if (favoritesUnavailableUntil > Now) return new(PluginFavoritesSyncStates.Unavailable);

        var remote = await client.GetAsync<CloudFavoritesWire>(FavoritesPath, token, cancellationToken);
        if (!remote.Succeeded) return Unavailable(remote);
        var merged = PluginStoreFavoritesService.Merge(marks, (remote.Value?.Favourites ?? [])
            .Where(f => f.PluginId is { Length: > 0 and <= 100 }).Select(f => new PluginFavoriteMark(f.PluginId!, f.Favourite, f.ChangedAt)));
        var body = new CloudFavoritesWire(merged.Select(m => new CloudFavoriteWire(m.PluginId, m.Favorite, m.ChangedAt)).ToList());
        var saved = await client.PutAsync<CloudFavoritesWire>(FavoritesPath, body, token, cancellationToken);
        if (!saved.Succeeded) return Unavailable(saved);
        return new(PluginFavoritesSyncStates.Synced, merged);
    }

    private PluginFavoritesSyncResult Unavailable<T>(CloudResult<T> result)
    {
        // Not offered (yet) by this cloud, or no connection: keep the favourites local and ask again later.
        favoritesUnavailableUntil = Now.AddHours(result.HttpStatus is 404 or 405 or 501 ? 6 : 0.25);
        logger.LogDebug("The ContextIndex Cloud keeps no favourites now ({Code}).", result.Code);
        return new(PluginFavoritesSyncStates.Unavailable);
    }

    /// <summary>Forgets that the cloud had no favourites (tests).</summary>
    internal static void ResetFavoritesAvailability() => favoritesUnavailableUntil = default;
}
