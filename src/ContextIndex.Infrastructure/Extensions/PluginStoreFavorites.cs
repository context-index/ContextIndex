// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>One plugin a user marked or unmarked as a favourite, with the time of the change (a removal is kept, so a sync can tell it from "never").</summary>
public sealed record PluginFavoriteMark(string PluginId, bool Favorite, DateTimeOffset ChangedAt);

/// <summary>The favourites of the store (document <c>extension-points.plugin-store-favorites</c>): user id → marks.</summary>
public sealed class PluginStoreFavoritesDocument
{
    public Dictionary<string, List<PluginFavoriteMark>> Users { get; set; } = new(StringComparer.Ordinal);
    /// <summary>User id → when the favourites were last synced with the ContextIndex Cloud account.</summary>
    public Dictionary<string, DateTimeOffset> SyncedAt { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>The caller's favourites of the plugin store.</summary>
/// <param name="PluginIds">The favourite plugin ids, sorted.</param>
/// <param name="Sync"><see cref="PluginFavoritesSyncStates"/>: whether they follow the user through the linked ContextIndex Cloud account.</param>
/// <param name="SyncedAt">The last successful sync, null when none.</param>
public sealed record PluginFavoritesView(IReadOnlyList<string> PluginIds, string Sync, DateTimeOffset? SyncedAt);

/// <summary>The sync states of the favourites.</summary>
public static class PluginFavoritesSyncStates
{
    /// <summary>Commerce is off or this installation is not linked to a ContextIndex Cloud account: the favourites stay on this server.</summary>
    public const string Local = "local";
    /// <summary>Linked, but the cloud account is another user's (only the favourites of the user whose e-mail is the account's follow the account).</summary>
    public const string OtherAccount = "other-account";
    /// <summary>Linked, but the cloud does not offer favourites (yet) or cannot be reached: kept on this server, tried again later.</summary>
    public const string Unavailable = "unavailable";
    /// <summary>Synced with the cloud account.</summary>
    public const string Synced = "synced";
}

/// <summary>The outcome of a sync with the cloud: the merged marks when the cloud took part, otherwise only the state.</summary>
public sealed record PluginFavoritesSyncResult(string State, IReadOnlyList<PluginFavoriteMark>? Merged = null);

/// <summary>
/// Syncs a user's favourites with the linked ContextIndex Cloud account (only plugin ids and change times are sent). Implemented by the cloud
/// (<c>CloudService</c>); until the cloud offers the endpoints the sync reports <see cref="PluginFavoritesSyncStates.Unavailable"/>.
/// </summary>
public interface IPluginFavoritesCloud
{
    Task<PluginFavoritesSyncResult> SyncAsync(AccessScope scope, IReadOnlyList<PluginFavoriteMark> marks, CancellationToken cancellationToken);
}

/// <summary>
/// The favourites (★) of the plugin store, per user and kept on this server (also offline and with commerce off); while the installation is
/// linked to a ContextIndex Cloud account they are merged with the account's (union; for each plugin the newest change wins, a newer removal
/// removes it). A preference, audited like the other user preferences (<c>plugin-store.favorite-changed</c>), counted
/// (<c>plugin-store.favorite.added|removed</c>, <c>plugin-store.favorites.synced</c>).
/// </summary>
public sealed class PluginStoreFavoritesService(ExtensionStateStore state, IServiceScopeFactory scopes, ILogger<PluginStoreFavoritesService> logger,
    ExtensionUsageMeter? meter = null, TimeProvider? time = null)
{
    public const string Document = "plugin-store-favorites";
    public const int MaxFavorites = 500;

    private readonly TimeProvider clock = time ?? TimeProvider.System;

    /// <summary>The caller's favourites (synced with the cloud account first when linked; a failed sync keeps the local ones).</summary>
    public async Task<PluginFavoritesView> GetAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var user = UserOf(scope);
        var sync = await SyncAsync(scope, user, cancellationToken);
        return await ViewAsync(user, sync, cancellationToken);
    }

    /// <summary>Marks (true) or unmarks (false) a plugin as a favourite of the caller. Audited; the cloud account is updated when linked.</summary>
    public async Task<PluginFavoritesView> SetAsync(AccessScope scope, string pluginId, bool favorite, CancellationToken cancellationToken)
    {
        var user = UserOf(scope);
        var id = pluginId?.Trim() ?? "";
        if (id.Length is 0 or > 100 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))
            throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]> { ["pluginId"] = ["A plugin id is 1-100 letters, digits, '.', '-' or '_'."] });
        var before = false;
        var now = clock.GetUtcNow();
        await state.UpdateAsync<PluginStoreFavoritesDocument>(Document, scope.DisplayName, document =>
        {
            var marks = document.Users.GetValueOrDefault(user) ?? [];
            before = marks.Any(m => m.PluginId == id && m.Favorite);
            if (favorite && !before && marks.Count(m => m.Favorite) >= MaxFavorites)
                throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]> { ["pluginId"] = [$"At most {MaxFavorites} favourites."] });
            marks.RemoveAll(m => m.PluginId == id);
            marks.Add(new PluginFavoriteMark(id, favorite, now));
            document.Users[user] = marks;
            return document;
        }, cancellationToken);
        if (before != favorite)
        {
            using var services = scopes.CreateScope();
            await PluginAccess.AuditAsync(services.ServiceProvider.GetRequiredService<IAuditLog>(), scope, "plugin-store.favorite-changed", id, true,
                AuditChanges.Describe(("favorite", before, favorite)) ?? "", cancellationToken);
            meter?.Count("plugin-store.favorite." + (favorite ? "added" : "removed"));
        }
        var sync = await SyncAsync(scope, user, cancellationToken);
        return await ViewAsync(user, sync, cancellationToken);
    }

    /// <summary>
    /// Merges two lists of marks: every plugin of either list; for a plugin in both, the newer change wins (so a removal on another instance
    /// that is newer than the mark here removes it here too).
    /// </summary>
    public static IReadOnlyList<PluginFavoriteMark> Merge(IEnumerable<PluginFavoriteMark> local, IEnumerable<PluginFavoriteMark> remote) =>
        local.Concat(remote).Where(m => m.PluginId is { Length: > 0 and <= 100 })
            .GroupBy(m => m.PluginId, StringComparer.Ordinal)
            .Select(g => g.OrderByDescending(m => m.ChangedAt).ThenByDescending(m => m.Favorite).First())
            .OrderBy(m => m.PluginId, StringComparer.Ordinal).Take(MaxFavorites * 2).ToList();

    private async Task<string> SyncAsync(AccessScope scope, string user, CancellationToken cancellationToken)
    {
        using var services = scopes.CreateScope();
        if (services.ServiceProvider.GetService<IPluginFavoritesCloud>() is not { } cloud) return PluginFavoritesSyncStates.Local;
        var marks = (await state.GetAsync<PluginStoreFavoritesDocument>(Document, cancellationToken)).Users.GetValueOrDefault(user)?.ToList() ?? [];
        PluginFavoritesSyncResult result;
        try
        {
            result = await cloud.SyncAsync(scope, marks, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogInformation("The favourites could not be synced with the ContextIndex Cloud: {Message}", ex.Message);
            return PluginFavoritesSyncStates.Unavailable;
        }
        if (result is { State: PluginFavoritesSyncStates.Synced, Merged: { } merged })
        {
            var now = clock.GetUtcNow();
            await state.UpdateAsync<PluginStoreFavoritesDocument>(Document, scope.DisplayName, document =>
            {
                document.Users[user] = Merge(document.Users.GetValueOrDefault(user) ?? [], merged).ToList();
                document.SyncedAt[user] = now;
                return document;
            }, cancellationToken);
            meter?.Count("plugin-store.favorites.synced");
        }
        return result.State;
    }

    private async Task<PluginFavoritesView> ViewAsync(string user, string sync, CancellationToken cancellationToken)
    {
        var document = await state.GetAsync<PluginStoreFavoritesDocument>(Document, cancellationToken);
        var ids = (document.Users.GetValueOrDefault(user) ?? []).Where(m => m.Favorite).Select(m => m.PluginId).Order(StringComparer.Ordinal).ToList();
        return new PluginFavoritesView(ids, sync, document.SyncedAt.TryGetValue(user, out var at) ? at : null);
    }

    private static string UserOf(AccessScope scope)
    {
        PluginAccess.EnsureAdministrator(scope);
        return scope.UserId is { Length: > 0 } id ? id : throw new AccessDeniedException("Favourites belong to a signed-in user.");
    }
}
