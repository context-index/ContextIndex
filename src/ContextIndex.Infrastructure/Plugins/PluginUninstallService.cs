// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>The kinds of data a removed plugin can leave behind (the values of the API, the CLI and the audit log).</summary>
public static class PluginDataKindNames
{
    public const string DataStore = "data-store";
    public const string ProtectedStore = "protected-store";
    public const string Credentials = "credentials";
    public const string Permissions = "permissions";
    public const string Licence = "licence";
    public const string Selections = "selections";
    public const string Settings = "settings";
    /// <summary>The indexed documents of the source folders the plugin's connector reads (only for plugins with a connector).</summary>
    public const string IndexedDocuments = "indexed-documents";

    public static readonly IReadOnlyList<string> All = [DataStore, ProtectedStore, Credentials, Permissions, Licence, Selections, Settings, IndexedDocuments];
}

/// <summary>One kind of data of a plugin: how many items, and their size where it is known.</summary>
public sealed record PluginDataKindInfo(string Kind, long Count, long? Bytes);

/// <summary>What a plugin keeps: the listing shown before it is removed (a dry run).</summary>
public sealed record PluginUninstallPreview(string PluginId, IReadOnlyList<PluginDataKindInfo> Data);

/// <summary>
/// The result of removing a plugin. <paramref name="Deleted"/>: the data that was deleted, with the counts before the deletion;
/// <paramref name="Failed"/>: the selected kinds that could not be deleted (the plugin is removed all the same).
/// </summary>
public sealed record PluginUninstallResult(string Outcome, string Message, PluginInfo? Plugin, bool ReindexRecommended,
    IReadOnlyList<PluginDataKindInfo> Deleted, IReadOnlyList<string> Failed);

/// <summary>
/// Removing a plugin with a choice about its data: <see cref="PreviewAsync"/> lists every kind of data with its counts,
/// <see cref="UninstallAsync"/> removes the package (<see cref="PluginPackageInstaller"/>) and deletes exactly the selected kinds.
/// Nothing selected: the data stays and a reinstall uses it again. Deleting needs the typed plugin id and writes one audit event per kind.
/// Plugins have no tables of their own (the SDK offers no database API), so everything deleted here is rows of ContextIndex's tables,
/// settings documents, files below <c>plugin-data</c> and index entries. Records of decisions (approval history, accepted free-plugin
/// terms, the usage sharing choice) are not plugin data and stay.
/// </summary>
public sealed class PluginUninstallService(
    PluginRuntime runtime,
    PluginPackageInstaller installer,
    ContextIndexDbContext db,
    IAuditLog audit,
    ExtensionStateStore state,
    DataPaths paths,
    IKnowledgeIndexWriter index,
    IEnumerable<ISourceConnector> connectors,
    PluginLicenseService licences,
    ILogger<PluginUninstallService> logger,
    FeatureUsageCounters? usage = null)
{
    public const string DeletedAction = "plugin.uninstall.data-deleted";

    public async Task<PluginUninstallPreview> PreviewAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var id = InstalledId(pluginId);
        return new PluginUninstallPreview(id, await ListAsync(id, cancellationToken));
    }

    /// <param name="deleteData">Kinds (<see cref="PluginDataKindNames"/>) to delete; null or empty keeps everything.</param>
    /// <param name="confirmPluginId">The plugin id as the administrator typed it; required when something is deleted.</param>
    public async Task<PluginUninstallResult> UninstallAsync(AccessScope scope, string pluginId, IReadOnlyCollection<string>? deleteData,
        string? confirmPluginId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var requested = (deleteData ?? []).Select(k => (k ?? "").Trim()).Where(k => k.Length > 0).ToHashSet(StringComparer.Ordinal);
        if (requested.Any(k => !PluginDataKindNames.All.Contains(k, StringComparer.Ordinal)))
            throw ValidationException.For("delete", "The data kinds are: " + string.Join(", ", PluginDataKindNames.All) + ".");
        // Rebuilt from the constants, in their fixed order.
        var kinds = PluginDataKindNames.All.Where(requested.Contains).ToList();
        if (kinds.Count > 0 && !string.Equals(confirmPluginId?.Trim(), pluginId, StringComparison.Ordinal))
            throw ValidationException.For("confirm", "Type the plugin id to confirm that its data is deleted.");

        var deleted = new List<PluginDataKindInfo>();
        var failed = new List<string>();
        // Which folders the plugin's connector reads is only known while the plugin is still loaded.
        List<SourceFolder> folders = [];
        var id = "";
        if (kinds.Count > 0)
        {
            id = InstalledId(pluginId);
            if (kinds.Contains(PluginDataKindNames.IndexedDocuments)) folders = await ConnectorFoldersAsync(id, cancellationToken) ?? [];
        }

        var removed = await installer.UninstallAsync(scope, pluginId, cancellationToken, async () =>
        {
            foreach (var kind in kinds)
            {
                try
                {
                    // The package is gone: a cancelled request no longer stops the deletion half way.
                    var info = await DeleteAsync(scope, id, kind, folders, CancellationToken.None);
                    if (info.Count == 0) continue;
                    deleted.Add(info);
                    await PluginAccess.AuditAsync(audit, scope, DeletedAction, $"{id} {kind}", true,
                        $"plugin: {id}; data: {kind}; items: {info.Count} → 0" +
                        (info.Bytes is { } bytes ? $"; size: {FileSizeLimits.FormatBytes(bytes)} → 0 B" : ""), CancellationToken.None);
                    usage?.Count(FeatureUsageKeys.Feature, "plugin-uninstall.deleted." + kind);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    logger.LogError(ex, "Deleting the {Kind} data of a removed plugin failed", kind);
                    failed.Add(kind);
                    await PluginAccess.AuditAsync(audit, scope, DeletedAction, $"{id} {kind}", false,
                        $"plugin: {id}; data: {kind}; not deleted ({ex.GetType().Name})", CancellationToken.None);
                }
            }
        });

        var message = removed.Message
                      + (deleted.Count == 0 && failed.Count == 0 ? " Its data is kept."
                          : deleted.Count == 0 ? ""
                          : " Deleted: " + string.Join(", ", deleted.Select(d => $"{d.Kind} ({d.Count})")) + ".")
                      + (failed.Count == 0 ? "" : " Could not delete: " + string.Join(", ", failed) + " (see the server log).")
                      + (deleted.Count > 0 && removed.Outcome == "restart-required" ? " The plugin runs until the restart and may write new data until then." : "");
        return new PluginUninstallResult(removed.Outcome, message, removed.Plugin, removed.ReindexRecommended, deleted, failed);
    }

    /// <summary>The id as the installation knows it (from the plugin directory or the running plugins), never the caller's text.</summary>
    private string InstalledId(string pluginId) =>
        runtime.Scan().Packages.Select(p => p.Manifest?.Id ?? p.ExpectedPluginId)
            .Concat(runtime.Describe().Where(r => r.State is PluginRuntimeState.Active or PluginRuntimeState.PendingRestart).Select(r => r.PluginId))
            .FirstOrDefault(known => known is { Length: > 0 and <= 100 } && string.Equals(known, pluginId, StringComparison.Ordinal))
        ?? throw new NotFoundException("No installed plugin has this id.");

    private async Task<IReadOnlyList<PluginDataKindInfo>> ListAsync(string id, CancellationToken cancellationToken)
    {
        var data = db.PluginData.AsNoTracking().Where(d => d.PluginId == id);
        var entries = await data.LongCountAsync(cancellationToken);
        var entryBytes = entries == 0 ? 0 : await data.SumAsync(d => d.Size, cancellationToken);
        var dataSettings = await db.PluginDataCollections.CountAsync(c => c.PluginId == id, cancellationToken)
                           + await db.PluginDataQuotas.CountAsync(q => q.PluginId == id, cancellationToken);

        var values = await db.PluginProtectedValues.AsNoTracking().Where(v => v.PluginId == id)
            .Select(v => new { v.Key, v.Value.Length }).ToListAsync(cancellationToken);
        var files = ProtectedFiles(id).Select(f => new FileInfo(f)).ToList();
        var keys = values.Select(v => v.Key).Concat(files.Where(f => f.Extension == ".bin").Select(f => Path.GetFileNameWithoutExtension(f.Name))).Distinct(StringComparer.Ordinal).Count();

        var list = new List<PluginDataKindInfo>
        {
            new(PluginDataKindNames.DataStore, entries + dataSettings, entryBytes),
            new(PluginDataKindNames.ProtectedStore, keys, values.Sum(v => (long)v.Length) + files.Sum(f => f.Length)),
            new(PluginDataKindNames.Credentials, await db.PluginCredentials.CountAsync(c => c.PluginId == id, cancellationToken), null),
            new(PluginDataKindNames.Permissions, await db.PluginPermissionGrants.CountAsync(g => g.PluginId == id, cancellationToken), null),
            new(PluginDataKindNames.Licence, await db.PluginLicenses.CountAsync(l => l.PluginId == id && l.RemovedAt == null, cancellationToken), null),
            new(PluginDataKindNames.Selections, await RemoveSelectionsAsync(null, id, false, cancellationToken), null),
            new(PluginDataKindNames.Settings, await RemoveSettingsAsync(null, id, false, cancellationToken), null),
        };
        if (await ConnectorFoldersAsync(id, cancellationToken) is { } folders)
        {
            var documents = await DocumentsAsync(folders, cancellationToken);
            list.Add(new(PluginDataKindNames.IndexedDocuments, documents.Count, documents.Bytes));
        }
        return list;
    }

    private async Task<PluginDataKindInfo> DeleteAsync(AccessScope scope, string id, string kind, IReadOnlyList<SourceFolder> folders,
        CancellationToken cancellationToken)
    {
        switch (kind)
        {
            case PluginDataKindNames.DataStore:
            {
                var rows = db.PluginData.Where(d => d.PluginId == id);
                var bytes = await rows.AnyAsync(cancellationToken) ? await rows.SumAsync(d => d.Size, cancellationToken) : 0;
                long count = await rows.ExecuteDeleteAsync(cancellationToken);
                count += await db.PluginDataCollections.Where(c => c.PluginId == id).ExecuteDeleteAsync(cancellationToken);
                count += await db.PluginDataQuotas.Where(q => q.PluginId == id).ExecuteDeleteAsync(cancellationToken);
                return new(kind, count, bytes);
            }
            case PluginDataKindNames.ProtectedStore:
            {
                var before = (await ListAsync(id, cancellationToken)).First(k => k.Kind == kind);
                foreach (var file in ProtectedFiles(id)) File.Delete(file);
                DeleteEmptyProtectedDirectories(id);
                await db.PluginProtectedValues.Where(v => v.PluginId == id).ExecuteDeleteAsync(cancellationToken);
                return before;
            }
            case PluginDataKindNames.Credentials:
                return new(kind, await db.PluginCredentials.Where(c => c.PluginId == id).ExecuteDeleteAsync(cancellationToken), null);
            case PluginDataKindNames.Permissions:
            {
                var count = await db.PluginPermissionGrants.Where(g => g.PluginId == id).ExecuteDeleteAsync(cancellationToken);
                await runtime.Grants.ReloadAsync(db, DateTimeOffset.UtcNow, cancellationToken);
                return new(kind, count, null);
            }
            case PluginDataKindNames.Licence:
            {
                var count = await db.PluginLicenses.CountAsync(l => l.PluginId == id && l.RemovedAt == null, cancellationToken);
                if (count > 0) await licences.RemoveAsync(scope, id, cancellationToken);
                return new(kind, count, null);
            }
            case PluginDataKindNames.Selections:
            {
                var count = await RemoveSelectionsAsync(scope.DisplayName, id, true, cancellationToken);
                if (count > 0) runtime.NotifyStateChanged(PluginChangeReasons.Selection);
                return new(kind, count, null);
            }
            case PluginDataKindNames.Settings:
                return new(kind, await RemoveSettingsAsync(scope.DisplayName, id, true, cancellationToken), null);
            case PluginDataKindNames.IndexedDocuments:
            {
                var documents = await DocumentsAsync(folders, cancellationToken);
                foreach (var folder in folders)
                {
                    await index.DeleteSourceAsync(folder.ProjectId, folder.Id, cancellationToken);
                    // The next run of the folder (with another connector) reads everything again.
                    await db.SourceFolders.Where(f => f.Id == folder.Id).ExecuteUpdateAsync(s => s
                        .SetProperty(f => f.LastIndexedAt, (DateTimeOffset?)null)
                        .SetProperty(f => f.LastIndexedCommit, (string?)null)
                        .SetProperty(f => f.LastIndexedBranch, (string?)null), cancellationToken);
                }
                return new(kind, documents.Count, documents.Bytes);
            }
            default:
                throw new InvalidOperationException("Unknown data kind.");
        }
    }

    // ------------------------------------------------------------------------------------------------ indexed documents

    /// <summary>The folders a connector of the plugin reads (the same choice as the indexer's); null when the plugin has no connector.</summary>
    private async Task<List<SourceFolder>?> ConnectorFoldersAsync(string id, CancellationToken cancellationToken)
    {
        var own = runtime.SourceConnectorsOf(id);
        if (own.Count == 0) return null;
        var all = connectors.Concat(own).Distinct().ToList();
        var folders = await db.SourceFolders.AsNoTracking().ToListAsync(cancellationToken);
        return folders.Where(folder => all.Where(c => CanHandle(c, folder)).OrderByDescending(c => c.Priority).FirstOrDefault() is { } chosen
                                       && own.Contains(chosen)).ToList();
    }

    private static bool CanHandle(ISourceConnector connector, SourceFolder folder)
    {
        try { return connector.CanHandle(folder); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }

    private async Task<(long Count, long Bytes)> DocumentsAsync(IReadOnlyList<SourceFolder> folders, CancellationToken cancellationToken)
    {
        long count = 0, bytes = 0;
        foreach (var folder in folders)
        {
            var documents = await index.GetDocumentStatesAsync(folder.ProjectId, folder.Id, cancellationToken);
            count += documents.Count;
            bytes += documents.Sum(d => d.SizeBytes);
        }
        return (count, bytes);
    }

    // ------------------------------------------------------------------------------------------------ protected files

    /// <summary>
    /// The protected store's directory of a plugin, found by listing <c>plugin-data</c> (no path is built from the id); null when there is
    /// none. Symbolic links and other reparse points are never followed.
    /// </summary>
    private string? ProtectedDirectory(string id)
    {
        var root = new DirectoryInfo(Path.Combine(paths.DataDirectory, "plugin-data"));
        if (!root.Exists || IsLink(root)) return null;
        var name = PluginProtectedStore.PluginDataFolder(id);
        var plugin = root.EnumerateDirectories().FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.Ordinal));
        if (plugin is null || IsLink(plugin)) return null;
        var directory = plugin.EnumerateDirectories().FirstOrDefault(d => d.Name == "protected");
        return directory is null || IsLink(directory) ? null : directory.FullName;
    }

    private static bool IsLink(FileSystemInfo info) => (info.Attributes & FileAttributes.ReparsePoint) != 0;

    private List<string> ProtectedFiles(string id) => ProtectedDirectory(id) is not { } directory
        ? []
        : new DirectoryInfo(directory).EnumerateFiles().Where(f => f.Extension is ".bin" or ".tmp").Select(f => f.FullName).ToList();

    private void DeleteEmptyProtectedDirectories(string id)
    {
        if (ProtectedDirectory(id) is not { } directory || Directory.EnumerateFileSystemEntries(directory).Any()) return;
        var parent = Path.GetDirectoryName(directory)!;
        Directory.Delete(directory);
        if (!Directory.EnumerateFileSystemEntries(parent).Any()) Directory.Delete(parent);
    }

    // ------------------------------------------------------------------------------------------------ settings documents

    /// <summary>Counts (and with <paramref name="delete"/> removes) the administrators' choices of the plugin's contributions.</summary>
    private async Task<int> RemoveSelectionsAsync(string? actor, string id, bool delete, CancellationToken cancellationToken)
    {
        var prefix = id + "/";
        var count = 0;
        count += await ChangeAsync<ExtensionSelections>(ExtensionPointHost.SelectionsDocument, document =>
        {
            var n = 0;
            foreach (var map in document.Projects.Values.Prepend(document.Global).ToList())
                foreach (var (key, selected) in map.ToList())
                {
                    n += selected.RemoveAll(k => k.StartsWith(prefix, StringComparison.Ordinal));
                    if (selected.Count == 0) map.Remove(key);
                }
            foreach (var (point, projects) in document.Projects.ToList())
                if (projects.Count == 0) document.Projects.Remove(point);
            return n;
        }, actor, delete, cancellationToken);
        count += await ChangeAsync<ExecutionProviderSelections>(ExecutionProviderHost.SelectionsDocument,
            document => Remove(document.Devices, pair => pair.Value.StartsWith(prefix, StringComparison.Ordinal)), actor, delete, cancellationToken);
        return count;
    }

    /// <summary>Counts (and with <paramref name="delete"/> removes) the stored values of the plugin's settings forms and hide marks.</summary>
    private async Task<int> RemoveSettingsAsync(string? actor, string id, bool delete, CancellationToken cancellationToken)
    {
        var prefix = id + "/";
        bool Own<T>(KeyValuePair<string, T> pair) => pair.Key.StartsWith(prefix, StringComparison.Ordinal);
        var count = await ChangeAsync<UiSettingsDocument>(UiContributionService.SettingsDocument, document =>
            Remove(document.Global, Own) + document.Users.Values.Sum(user => Remove(user, Own)), actor, delete, cancellationToken);
        count += await ChangeAsync<TopBarSettingsDocument>(TopBarIndicatorService.SettingsDocument,
            document => document.Users.Values.Sum(user => Remove(user, Own)), actor, delete, cancellationToken);
        count += await ChangeAsync<UiHiddenDocument>(UiContributionService.HiddenDocument, document =>
        {
            Remove(document.Marks, Own);
            return document.Hidden.RemoveAll(k => k.StartsWith(prefix, StringComparison.Ordinal));
        }, actor, delete, cancellationToken);
        return count;
    }

    private static int Remove<TValue>(Dictionary<string, TValue> map, Func<KeyValuePair<string, TValue>, bool> matches)
    {
        var keys = map.Where(matches).Select(p => p.Key).ToList();
        foreach (var key in keys) map.Remove(key);
        return keys.Count;
    }

    private async Task<int> ChangeAsync<T>(string name, Func<T, int> remove, string? actor, bool delete, CancellationToken cancellationToken)
        where T : class, new()
    {
        var count = 0;
        // Also for a dry run through the store's lock: the change works on a fresh copy, and null keeps the stored document.
        await state.UpdateAsync<T>(name, actor, document =>
        {
            count = remove(document);
            return delete && count > 0 ? document : null;
        }, cancellationToken);
        return count;
    }
}
