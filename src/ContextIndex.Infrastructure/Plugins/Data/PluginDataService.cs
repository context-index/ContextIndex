// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Plugins.Data;

/// <summary>
/// The plugin data store of the host (plugin API 1.6): the operations behind <see cref="IPluginDataStore"/> (one plugin, optionally acting for a
/// user) and the administration of every plugin's data (usage, quota, export, delete). Writes are refused while the plugin's licence is not
/// usable; reads and exports never depend on the licence. Every write and delete is audited (who, what, old → new) with the value's size and
/// SHA-256 instead of its content: a plugin's data never reaches the audit log.
/// </summary>
public sealed class PluginDataService(IServiceScopeFactory scopes, PluginRuntime runtime, ContextIndexOptions options, FeatureUsageCounters? counters = null,
    TimeProvider? time = null)
{
    /// <summary>The most entries a page of the administration listing returns.</summary>
    public const int MaxListLimit = 500;

    /// <summary>The export format name (first line of an export).</summary>
    public const string ExportFormat = "contextindex.plugin-data";

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, (DateTimeOffset Loaded, IReadOnlyDictionary<string, long> Ttl)> collectionCache = new(StringComparer.Ordinal);

    private PluginDataStoreOptions Limits => options.Plugins.DataStore;

    private static readonly JsonSerializerOptions ExportJson = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    // ------------------------------------------------------------------------------------------------------------- plugin operations

    /// <summary>The store of one plugin (<see cref="IPluginHost.DataStore"/>).</summary>
    public IPluginDataStore For(string pluginId) => new PluginDataStore(this, pluginId, null, true);

    /// <summary>Why writes of the plugin are refused now (its licence), or null when they are allowed.</summary>
    public string? ReadOnlyReason(string pluginId)
    {
        if (!runtime.RequiresLicense(pluginId)) return null;
        var status = runtime.LicenseStatus(pluginId);
        if (status is null)
            return runtime.IsCheckingLicense(pluginId) ? "The plugin's licence is being checked; its data is read-only until the check has run."
                : "The plugin's licence has not been checked yet; its data is read-only until it is.";
        return status.IsUsable ? null : $"The plugin's licence is {status.State}: its data stays readable and exportable, writes are refused.";
    }

    internal async Task<PluginDataEntry?> GetAsync(string pluginId, PluginDataUser? user, PluginDataKey key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        key.Validate();
        if (user is not null && key.ProjectId is { } project && !user.CanRead(project)) throw Denied(project);
        await using var scope = scopes.CreateAsyncScope();
        var db = Db(scope);
        var row = await Find(db, pluginId, key).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (row is null) return null;
        var ttl = await CollectionTtlAsync(db, pluginId, cancellationToken);
        if (IsExpired(row, ttl, clock.GetUtcNow())) return null;
        Count("plugin-data.read");
        return ToEntry(row, ttl, true);
    }

    internal async Task<PluginDataEntry> PutAsync(string pluginId, PluginDataUser? user, bool requireManage, PluginDataWrite write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        var key = write.Key ?? throw new ArgumentException("A key is required.", nameof(write));
        key.Validate();
        var tags = NormalizeTags(write.Tags);
        PluginDataLimits.ValidateTimeToLive(write.TimeToLive);
        if (write.ContentType is { Length: > PluginDataLimits.MaxContentTypeLength } || write.ContentType?.Any(char.IsControl) == true)
            throw new ArgumentException("A content type is at most 100 characters.", nameof(write));
        var value = write.Value ?? throw new ArgumentException("A value is required.", nameof(write));
        if (write.Kind == PluginDataValueKind.Json) value = ValidateJson(value);
        if (user is not null && key.ProjectId is { } writable && !(requireManage ? user.CanManage(writable) : user.CanRead(writable))) throw Denied(writable);
        if (ReadOnlyReason(pluginId) is { } reason)
        {
            Count("plugin-data.refused.read-only");
            throw new PluginDataReadOnlyException(reason);
        }
        if (value.Length > Limits.MaxValueBytes)
        {
            Count("plugin-data.refused.quota");
            throw new PluginDataQuotaExceededException($"A value is limited to {FileSizeLimits.FormatBytes(Limits.MaxValueBytes)} ({FileSizeLimits.FormatBytes(value.Length)} given).");
        }
        var actor = await ActorAsync(pluginId, user);
        var hash = Convert.ToHexStringLower(SHA256.HashData(value));
        for (var attempt = 0; ; attempt++)
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = Db(scope);
            if (key.ProjectId is { } projectId && !await db.Projects.AsNoTracking().AnyAsync(p => p.Id == projectId, cancellationToken))
                throw new ArgumentException($"Project '{projectId}' does not exist.", nameof(write));
            var now = clock.GetUtcNow();
            var ttl = await CollectionTtlAsync(db, pluginId, cancellationToken);
            var row = await Find(db, pluginId, key).FirstOrDefaultAsync(cancellationToken);
            PluginDataRecord? before = null;
            if (row is not null && IsExpired(row, ttl, now))
            {
                // A second writer or the retention job may already have reclaimed this exact version.
                if (!await DeleteVersionAsync(db.PluginData, row.Id, row.Version, cancellationToken))
                {
                    if (attempt < 2 && write.IfMatch is null && !write.OnlyIfAbsent) continue;
                    Count("plugin-data.conflict");
                    throw new PluginDataConflictException($"The entry {key} was changed by another write at the same time.", null);
                }
                db.Entry(row).State = EntityState.Detached;
                row = null;
            }
            if (row is not null) before = Copy(row);
            if (write.OnlyIfAbsent && row is not null)
            {
                Count("plugin-data.conflict");
                throw new PluginDataConflictException($"The entry {key} exists already.", ETag(row));
            }
            if (write.IfMatch is { } expected && (row is null || !string.Equals(ETag(row), expected, StringComparison.Ordinal)))
            {
                Count("plugin-data.conflict");
                throw new PluginDataConflictException(row is null ? $"The entry {key} does not exist." : $"The entry {key} changed (ETag {ETag(row)}).", row is null ? null : ETag(row));
            }
            await EnsureQuotaAsync(db, pluginId, value.Length - (row?.Size ?? 0), row is null ? 1 : 0, cancellationToken);
            var kind = write.Kind == PluginDataValueKind.Json ? PluginDataKinds.Json : PluginDataKinds.Binary;
            if (row is null)
            {
                row = new PluginDataRecord
                {
                    PluginId = pluginId, ProjectId = key.ProjectId ?? "", Collection = key.Collection, Key = key.Key, CreatedAt = now, CreatedBy = actor.Name, Version = 1,
                };
                db.PluginData.Add(row);
            }
            else row.Version++;
            row.Kind = kind;
            row.ContentType = write.Kind == PluginDataValueKind.Binary ? write.ContentType : null;
            row.Value = value;
            row.Size = value.Length;
            row.Sha256 = hash;
            row.Tags = tags.Count == 0 ? "" : "|" + string.Join('|', tags) + "|";
            row.UpdatedAt = now;
            row.UpdatedBy = actor.Name;
            row.TimeToLiveSeconds = write.TimeToLive is { } own ? (long)Math.Ceiling(own.TotalSeconds) : null;
            row.ExpiresAt = write.TimeToLive is { } life ? now + life : null;
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException) when (attempt < 2 && write.IfMatch is null && !write.OnlyIfAbsent)
            {
                // A concurrent writer created or changed the entry first: write again on top of its version (last writer wins).
                continue;
            }
            catch (DbUpdateException)
            {
                Count("plugin-data.conflict");
                throw new PluginDataConflictException($"The entry {key} was changed by another write at the same time.", null);
            }
            await AuditAsync(actor, "plugin.data.written", Target(pluginId, key), true,
                Describe(pluginId, key, before, row), cancellationToken);
            Count("plugin-data.written");
            return ToEntry(row, ttl, true);
        }
    }

    internal async Task<bool> DeleteAsync(string pluginId, PluginDataUser? user, bool requireManage, PluginDataKey key, string? ifMatch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        key.Validate();
        if (user is not null && key.ProjectId is { } project && !(requireManage ? user.CanManage(project) : user.CanRead(project))) throw Denied(project);
        if (ReadOnlyReason(pluginId) is { } reason)
        {
            Count("plugin-data.refused.read-only");
            throw new PluginDataReadOnlyException(reason);
        }
        var actor = await ActorAsync(pluginId, user);
        await using var scope = scopes.CreateAsyncScope();
        var db = Db(scope);
        var entries = Find(db, pluginId, key).AsNoTracking();
        var row = await entries.FirstOrDefaultAsync(cancellationToken);
        if (row is null) return false;

        if (ifMatch is not null && !string.Equals(ETag(row), ifMatch, StringComparison.Ordinal))
            throw DeleteConflict(key, row);

        if (!await DeleteVersionAsync(db.PluginData, row.Id, row.Version, cancellationToken))
        {
            if (ifMatch is not null && await entries.FirstOrDefaultAsync(cancellationToken) is { } current)
                throw DeleteConflict(key, current);
            return false;
        }
        await AuditAsync(actor, "plugin.data.deleted", Target(pluginId, key), true, Describe(pluginId, key, row, null), cancellationToken);
        Count("plugin-data.deleted");
        return true;
    }

    private PluginDataConflictException DeleteConflict(PluginDataKey key, PluginDataRecord row)
    {
        var currentETag = ETag(row);
        Count("plugin-data.conflict");
        return new PluginDataConflictException($"The entry {key} changed (ETag {currentETag}).", currentETag);
    }

    internal async Task<PluginDataPage> QueryAsync(string pluginId, PluginDataUser? user, PluginDataQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Collection is not null) PluginDataLimits.ValidateCollection(query.Collection);
        PluginDataLimits.ValidateProjectId(query.ProjectId);
        PluginDataLimits.ValidateKeyPrefix(query.KeyPrefix);
        if (query.Tag is not null) PluginDataLimits.ValidateTag(query.Tag);
        if (query.Limit is < 1 or > PluginDataLimits.MaxQueryLimit) throw new ArgumentException("The limit is 1-1000.", nameof(query));
        if (user is not null && query.ProjectId is { } project && !user.CanRead(project)) throw Denied(project);
        await using var scope = scopes.CreateAsyncScope();
        var db = Db(scope);
        var rows = db.PluginData.AsNoTracking().Where(d => d.PluginId == pluginId);
        if (query.ProjectId is { } only) rows = rows.Where(d => d.ProjectId == only);
        else if (!query.AllProjects) rows = rows.Where(d => d.ProjectId == "");
        else if (user?.ReadableProjects is { } readable)
        {
            var list = readable.ToList();
            rows = rows.Where(d => d.ProjectId == "" || list.Contains(d.ProjectId));
        }
        var page = await PageAsync(db, rows, pluginId, query.Collection, query.KeyPrefix, query.Tag, query.Limit, query.After, cancellationToken);
        var ttl = await CollectionTtlAsync(db, pluginId, cancellationToken);
        Count("plugin-data.queried");
        return new PluginDataPage(page.Rows.Select(r => ToEntry(r, ttl, query.IncludeValues)).ToList(), page.Next);
    }

    internal async Task SetCollectionRetentionAsync(string pluginId, PluginDataUser? user, string collection, TimeSpan? timeToLive, CancellationToken cancellationToken)
    {
        PluginDataLimits.ValidateCollection(collection);
        PluginDataLimits.ValidateTimeToLive(timeToLive);
        if (ReadOnlyReason(pluginId) is { } reason)
        {
            Count("plugin-data.refused.read-only");
            throw new PluginDataReadOnlyException(reason);
        }
        var actor = await ActorAsync(pluginId, user);
        await using var scope = scopes.CreateAsyncScope();
        var db = Db(scope);
        var row = await db.PluginDataCollections.FirstOrDefaultAsync(c => c.PluginId == pluginId && c.Collection == collection, cancellationToken);
        long? before = row?.TimeToLiveSeconds;
        long? after = timeToLive is { } ttl ? (long)Math.Ceiling(ttl.TotalSeconds) : null;
        if (before == after) return;
        if (after is null) db.PluginDataCollections.Remove(row!);
        else if (row is null)
            db.PluginDataCollections.Add(new PluginDataCollection { PluginId = pluginId, Collection = collection, TimeToLiveSeconds = after.Value, UpdatedAt = clock.GetUtcNow() });
        else
        {
            row.TimeToLiveSeconds = after.Value;
            row.UpdatedAt = clock.GetUtcNow();
        }
        await db.SaveChangesAsync(cancellationToken);
        collectionCache.TryRemove(pluginId, out _);
        await AuditAsync(actor, "plugin.data.retention-changed", $"plugin-data:{pluginId}/{collection}", true,
            $"plugin: {pluginId}; collection: {collection}; " + AuditChanges.Change("timeToLive", Seconds(before), Seconds(after)), cancellationToken);
        Count("plugin-data.retention-changed");
    }

    internal async Task<PluginDataUsage> UsageAsync(string pluginId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = Db(scope);
        var (entries, bytes) = await TotalsAsync(db, pluginId, cancellationToken);
        var (maxBytes, maxEntries, _) = await QuotaAsync(db, pluginId, cancellationToken);
        var reason = ReadOnlyReason(pluginId);
        return new PluginDataUsage(entries, bytes, maxEntries, maxBytes, Limits.MaxValueBytes, reason is null, reason);
    }

    // ------------------------------------------------------------------------------------------------------------- administration

    /// <summary>Every plugin that stores data, has a quota or is active: usage, quota and whether it may write.</summary>
    public async Task<PluginDataOverview> GetOverviewAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        await using var services = scopes.CreateAsyncScope();
        var db = Db(services);
        var totals = await db.PluginData.AsNoTracking().GroupBy(d => d.PluginId)
            .Select(g => new { PluginId = g.Key, Entries = g.LongCount(), Bytes = g.Sum(d => d.Size) }).ToListAsync(cancellationToken);
        var quotas = await db.PluginDataQuotas.AsNoTracking().ToListAsync(cancellationToken);
        var active = runtime.Describe().Where(p => p.State == PluginRuntimeState.Active && p.PluginId is not null).ToList();
        var ids = totals.Select(t => t.PluginId).Concat(quotas.Select(q => q.PluginId)).Concat(active.Select(a => a.PluginId!))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var list = new List<PluginDataSummary>(ids.Count);
        foreach (var id in ids)
        {
            var total = totals.FirstOrDefault(t => t.PluginId == id);
            list.Add(await SummaryAsync(db, id, total?.Entries ?? 0, total?.Bytes ?? 0, quotas.FirstOrDefault(q => q.PluginId == id), active, cancellationToken));
        }
        return new PluginDataOverview(list, new PluginDataDefaults(Limits.DefaultQuotaBytes, Limits.DefaultEntries, Limits.MaxValueBytes));
    }

    /// <summary>One plugin's data: usage per project and per collection, the quota.</summary>
    public async Task<PluginDataDetails> GetPluginAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        pluginId = ValidatePluginId(pluginId);
        await using var services = scopes.CreateAsyncScope();
        var db = Db(services);
        var rows = db.PluginData.AsNoTracking().Where(d => d.PluginId == pluginId);
        var projects = await rows.GroupBy(d => d.ProjectId)
            .Select(g => new { ProjectId = g.Key, Entries = g.LongCount(), Bytes = g.Sum(d => d.Size) }).ToListAsync(cancellationToken);
        var lastWrites = await LastWritesAsync(rows, cancellationToken);
        var collections = await rows.GroupBy(d => d.Collection)
            .Select(g => new { Collection = g.Key, Entries = g.LongCount(), Bytes = g.Sum(d => d.Size) }).ToListAsync(cancellationToken);
        var ttl = await CollectionTtlAsync(db, pluginId, cancellationToken);
        var names = await db.Projects.AsNoTracking().Select(p => new { p.Id, p.Name }).ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
        var quota = await db.PluginDataQuotas.AsNoTracking().FirstOrDefaultAsync(q => q.PluginId == pluginId, cancellationToken);
        var active = runtime.Describe().Where(p => p.State == PluginRuntimeState.Active && p.PluginId is not null).ToList();
        var summary = await SummaryAsync(db, pluginId, projects.Sum(p => p.Entries), projects.Sum(p => p.Bytes), quota, active, cancellationToken);
        return new PluginDataDetails(summary,
            projects.OrderBy(p => p.ProjectId.Length == 0 ? 0 : 1).ThenBy(p => p.ProjectId, StringComparer.Ordinal)
                // Another user's personal project shows as its id with counts only: its name is its owner's.
                .Select(p => new PluginDataProjectUsage(p.ProjectId.Length == 0 ? null : p.ProjectId,
                    p.ProjectId.Length == 0 || scope.IsHidden(p.ProjectId) ? null : names.GetValueOrDefault(p.ProjectId),
                    p.ProjectId.Length > 0 && !names.ContainsKey(p.ProjectId), p.Entries, p.Bytes, lastWrites.GetValueOrDefault(p.ProjectId))).ToList(),
            collections.Select(c => c.Collection).Union(ttl.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal)
                .Select(c => collections.FirstOrDefault(x => x.Collection == c) is { } x
                    ? new PluginDataCollectionUsage(c, x.Entries, x.Bytes, ttl.TryGetValue(c, out var s) ? s : null)
                    : new PluginDataCollectionUsage(c, 0, 0, ttl[c])).ToList());
    }

    /// <summary>The entries of a plugin (metadata only, never values), newest page first by insertion order.</summary>
    public async Task<PluginDataEntryList> ListEntriesAsync(AccessScope scope, string pluginId, PluginDataListRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        return await ListCoreAsync(pluginId, request, null, scope.HiddenProjects, cancellationToken);
    }

    /// <summary>
    /// The read-only listing for MCP: administrators see every entry, other callers only the entries of projects they may read (never the
    /// plugin-wide entries). Without a plugin id: the usage of every plugin the caller can see something of.
    /// </summary>
    public async Task<object> ListForReaderAsync(AccessScope scope, string? pluginId, PluginDataListRequest request, CancellationToken cancellationToken)
    {
        if (!scope.IsAuthenticated) throw new AccessDeniedException("Authentication is required.");
        IReadOnlySet<string>? readable = scope.IsAdministrator ? null : scope.ReadableProjects ?? AllProjectsMarker;
        if (pluginId is null)
        {
            await using var services = scopes.CreateAsyncScope();
            var db = Db(services);
            var rows = Visible(db.PluginData.AsNoTracking(), readable, scope.HiddenProjects);
            if (request.ProjectId is { } project)
            {
                if (!scope.CanRead(project) && (!scope.IsAdministrator || scope.IsHidden(project))) throw new AccessDeniedException($"You may not read project '{project}'.");
                rows = rows.Where(d => d.ProjectId == project);
            }
            var totals = await rows.GroupBy(d => d.PluginId).Select(g => new { PluginId = g.Key, Entries = g.LongCount(), Bytes = g.Sum(d => d.Size), Projects = g.Select(d => d.ProjectId).Distinct().Count() })
                .ToListAsync(cancellationToken);
            return new PluginDataReaderOverview(totals.OrderBy(t => t.PluginId, StringComparer.Ordinal)
                .Select(t => new PluginDataReaderUsage(t.PluginId, t.Entries, t.Bytes, t.Projects, ReadOnlyReason(t.PluginId) is null)).ToList());
        }
        if (request.ProjectId is { } only && (!scope.IsAdministrator || scope.IsHidden(only)) && !scope.CanRead(only)) throw new AccessDeniedException($"You may not read project '{only}'.");
        return await ListCoreAsync(pluginId, request with { PluginWide = request.PluginWide && scope.IsAdministrator }, readable, scope.HiddenProjects, cancellationToken);
    }

    /// <summary>
    /// The entries with their values for MCP (bounded: at most <paramref name="limit"/> entries and about one megabyte of values), with the
    /// visibility of <see cref="ListForReaderAsync"/>. Audited as an export.
    /// </summary>
    public async Task<PluginDataExportPage> ExportForReaderAsync(AccessScope scope, string pluginId, PluginDataListRequest request, CancellationToken cancellationToken)
    {
        if (!scope.IsAuthenticated) throw new AccessDeniedException("Authentication is required.");
        pluginId = ValidatePluginId(pluginId);
        IReadOnlySet<string>? readable = scope.IsAdministrator ? null : scope.ReadableProjects ?? AllProjectsMarker;
        if (request.ProjectId is { } only && (!scope.IsAdministrator || scope.IsHidden(only)) && !scope.CanRead(only)) throw new AccessDeniedException($"You may not read project '{only}'.");
        var limit = Math.Clamp(request.Limit ?? 100, 1, MaxListLimit);
        await using var services = scopes.CreateAsyncScope();
        var db = Db(services);
        var rows = Filter(Visible(db.PluginData.AsNoTracking().Where(d => d.PluginId == pluginId), readable, scope.HiddenProjects), request with { PluginWide = request.PluginWide && scope.IsAdministrator });
        var page = await PageAsync(db, rows, pluginId, request.Collection, request.KeyPrefix, request.Tag, limit, request.After, cancellationToken);
        var ttl = await CollectionTtlAsync(db, pluginId, cancellationToken);
        var entries = new List<PluginDataExportEntry>(page.Rows.Count);
        long budget = 1024 * 1024;
        var truncated = false;
        foreach (var row in page.Rows)
        {
            var include = row.Size <= budget;
            budget -= include ? row.Size : 0;
            truncated |= !include;
            entries.Add(ExportEntry(row, ttl, include));
        }
        await AuditAsync(Actor.Of(scope), "plugin.data.exported", Target(pluginId, request.ProjectId), true,
            $"plugin: {pluginId}; project: {request.ProjectId ?? "(all)"}; entries: {entries.Count}; channel: {scope.Channel}; values: {(truncated ? "partly (size limit)" : "all")}",
            cancellationToken);
        Count("plugin-data.exported." + Channel(scope.Channel));
        return new PluginDataExportPage(pluginId, entries, page.Next, truncated);
    }

    /// <summary>
    /// Checks and audits an export of a plugin's data (all of it, or one project's), then returns the writer of its JSON Lines: a header line
    /// (<see cref="ExportFormat"/>, version 1, plugin, project, time, count) and one line per entry with its metadata and its value (JSON as
    /// JSON, binary as Base64). Exports work whatever the plugin's licence says.
    /// </summary>
    public async Task<PluginDataExport> PrepareExportAsync(AccessScope scope, string pluginId, string? projectId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        pluginId = ValidatePluginId(pluginId);
        PluginDataLimits.ValidateProjectId(projectId);
        // The values of another user's personal project are its content: never exported, also not for administrators.
        if (projectId is not null && scope.IsHidden(projectId)) throw new AccessDeniedException($"You may not read project '{projectId}'.");
        var hidden = scope.HiddenProjects.ToList();
        await using var services = scopes.CreateAsyncScope();
        var db = Db(services);
        var rows = db.PluginData.AsNoTracking().Where(d => d.PluginId == pluginId);
        if (projectId is not null) rows = rows.Where(d => d.ProjectId == projectId);
        if (hidden.Count > 0) rows = rows.Where(d => !hidden.Contains(d.ProjectId));
        var count = await rows.LongCountAsync(cancellationToken);
        var bytes = count == 0 ? 0 : await rows.SumAsync(d => d.Size, cancellationToken);
        await AuditAsync(Actor.Of(scope), "plugin.data.exported", Target(pluginId, projectId), true,
            $"plugin: {pluginId}; project: {projectId ?? "(all)"}; entries: {count}; size: {FileSizeLimits.FormatBytes(bytes)}; channel: {scope.Channel}", cancellationToken);
        Count("plugin-data.exported." + Channel(scope.Channel));
        var name = $"plugin-data-{PluginProtectedStore.PluginDataFolder(pluginId)}{(projectId is null ? "" : "-" + projectId)}-{clock.GetUtcNow():yyyyMMdd-HHmmss}.jsonl";
        return new PluginDataExport(name, count, bytes, (stream, ct) => WriteExportAsync(pluginId, projectId, hidden, count, stream, ct));
    }

    private async Task WriteExportAsync(string pluginId, string? projectId, List<string> hidden, long count, Stream output, CancellationToken cancellationToken)
    {
        await using var services = scopes.CreateAsyncScope();
        var db = Db(services);
        var ttl = await CollectionTtlAsync(db, pluginId, cancellationToken);
        var newline = "\n"u8.ToArray();
        await JsonSerializer.SerializeAsync(output, new PluginDataExportHeader(ExportFormat, 1, pluginId, projectId, clock.GetUtcNow(), count), ExportJson, cancellationToken);
        await output.WriteAsync(newline, cancellationToken);
        long after = 0;
        while (true)
        {
            var batch = db.PluginData.AsNoTracking().Where(d => d.PluginId == pluginId && d.Id > after);
            if (projectId is not null) batch = batch.Where(d => d.ProjectId == projectId);
            if (hidden.Count > 0) batch = batch.Where(d => !hidden.Contains(d.ProjectId));
            var rows = await batch.OrderBy(d => d.Id).Take(200).ToListAsync(cancellationToken);
            if (rows.Count == 0) break;
            foreach (var row in rows)
            {
                await JsonSerializer.SerializeAsync(output, ExportEntry(row, ttl, true), ExportJson, cancellationToken);
                await output.WriteAsync(newline, cancellationToken);
            }
            after = rows[^1].Id;
            db.ChangeTracker.Clear();
            await output.FlushAsync(cancellationToken);
        }
    }

    /// <summary>The whole export as text (tests and small exports).</summary>
    public async Task<string> ExportTextAsync(AccessScope scope, string pluginId, string? projectId, CancellationToken cancellationToken)
    {
        var export = await PrepareExportAsync(scope, pluginId, projectId, cancellationToken);
        using var buffer = new MemoryStream();
        await export.WriteAsync(buffer, cancellationToken);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>Deletes a plugin's data (all of it, or one project's) whatever its licence says. Audited with the counts.</summary>
    public async Task<PluginDataDeleteResult> DeleteDataAsync(AccessScope scope, string pluginId, string? projectId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        pluginId = ValidatePluginId(pluginId);
        PluginDataLimits.ValidateProjectId(projectId);
        var result = await PurgeAsync(pluginId, projectId, cancellationToken);
        await AuditAsync(Actor.Of(scope), "plugin.data.purged", Target(pluginId, projectId), true,
            $"plugin: {pluginId}; project: {projectId ?? "(all)"}; entries: {result.Entries} → 0; size: {FileSizeLimits.FormatBytes(result.Bytes)} → 0 B", cancellationToken);
        Count("plugin-data.purged");
        return result;
    }

    /// <summary>Sets (or, with both values null, resets to the defaults) the quota of a plugin. Audited old → new.</summary>
    public async Task<PluginDataDetails> SetQuotaAsync(AccessScope scope, string pluginId, PluginDataQuotaRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        pluginId = ValidatePluginId(pluginId);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        if (request.MaxMegabytes is < 1 or > 1_048_576) errors["maxMegabytes"] = ["The quota is 1-1048576 MB."];
        if (request.MaxEntries is < 1 or > 100_000_000) errors["maxEntries"] = ["The number of entries is 1-100000000."];
        if (errors.Count > 0) throw new ContextIndex.Modules.Projects.ValidationException(errors);
        await using (var services = scopes.CreateAsyncScope())
        {
            var db = Db(services);
            var row = await db.PluginDataQuotas.FirstOrDefaultAsync(q => q.PluginId == pluginId, cancellationToken);
            var before = (Bytes: row?.MaxBytes ?? Limits.DefaultQuotaBytes, Entries: row?.MaxEntries ?? Limits.DefaultEntries, Custom: row is not null);
            if (request.MaxMegabytes is null && request.MaxEntries is null)
            {
                if (row is not null) db.PluginDataQuotas.Remove(row);
            }
            else
            {
                if (row is null) db.PluginDataQuotas.Add(row = new PluginDataQuota { PluginId = pluginId });
                row.MaxBytes = request.MaxMegabytes is { } mb ? mb * 1024L * 1024 : null;
                row.MaxEntries = request.MaxEntries;
                row.UpdatedAt = clock.GetUtcNow();
                row.UpdatedBy = scope.DisplayName;
            }
            await db.SaveChangesAsync(cancellationToken);
            var after = (Bytes: row?.MaxBytes ?? Limits.DefaultQuotaBytes, Entries: row?.MaxEntries ?? Limits.DefaultEntries,
                Custom: request.MaxMegabytes is not null || request.MaxEntries is not null);
            await AuditAsync(Actor.Of(scope), "plugin.data.quota-changed", "plugin-data:" + pluginId, true,
                $"plugin: {pluginId}; " + (AuditChanges.Describe(("maxSize", FileSizeLimits.FormatBytes(before.Bytes), FileSizeLimits.FormatBytes(after.Bytes)),
                    ("maxEntries", before.Entries, after.Entries), ("custom", before.Custom, after.Custom)) ?? "unchanged"), cancellationToken);
        }
        Count("plugin-data.quota-changed");
        return await GetPluginAsync(scope, pluginId, cancellationToken);
    }

    // ------------------------------------------------------------------------------------------------------------- retention

    /// <summary>Removes every expired entry (own time to live or collection retention); one audit entry per plugin. Returns the count.</summary>
    public async Task<long> PurgeExpiredAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        long total = 0;
        await using var services = scopes.CreateAsyncScope();
        var db = Db(services);
        var collections = await db.PluginDataCollections.AsNoTracking().ToListAsync(cancellationToken);
        var expired = await db.PluginData.AsNoTracking().Where(d => d.ExpiresAt != null && d.ExpiresAt <= now)
            .Select(d => new Expired(d.Id, d.PluginId, d.ProjectId, d.Collection, d.Key, d.Size, d.Version, d.ExpiresAt, d.UpdatedAt, null)).ToListAsync(cancellationToken);
        foreach (var c in collections)
        {
            var cutoff = now - TimeSpan.FromSeconds(c.TimeToLiveSeconds);
            expired.AddRange(await db.PluginData.AsNoTracking()
                .Where(d => d.PluginId == c.PluginId && d.Collection == c.Collection && d.TimeToLiveSeconds == null && d.UpdatedAt <= cutoff)
                .Select(d => new Expired(d.Id, d.PluginId, d.ProjectId, d.Collection, d.Key, d.Size, d.Version, d.ExpiresAt, d.UpdatedAt, c.TimeToLiveSeconds)).ToListAsync(cancellationToken));
        }
        foreach (var plugin in expired.GroupBy(e => e.PluginId))
        {
            var deleted = new List<Expired>();
            foreach (var entry in plugin)
            {
                var candidate = db.PluginData.Where(d => d.ExpiresAt == entry.ExpiresAt && d.UpdatedAt == entry.UpdatedAt);
                if (entry.CollectionTtl is { } ttl)
                {
                    candidate = candidate.Where(d => d.TimeToLiveSeconds == null && db.PluginDataCollections.Any(c =>
                        c.PluginId == d.PluginId && c.Collection == d.Collection && c.TimeToLiveSeconds == ttl));
                }
                if (await DeleteVersionAsync(candidate, entry.Id, entry.Version, cancellationToken)) deleted.Add(entry);
            }
            var removed = deleted.Count;
            if (removed == 0) continue;
            total += removed;
            var keys = deleted.Take(10).Select(e => $"{(e.ProjectId.Length == 0 ? "-" : e.ProjectId)}/{e.Collection}/{e.Key}");
            await AuditAsync(new Actor(AuditActor.System.Actor, null, AuditChannels.System), "plugin.data.expired", "plugin-data:" + plugin.Key, true,
                $"plugin: {plugin.Key}; entries: {removed}; size: {FileSizeLimits.FormatBytes(deleted.Sum(e => e.Size))}; keys: {string.Join(", ", keys)}{(removed > 10 ? ", …" : "")}",
                cancellationToken);
            for (var i = 0; i < removed; i++) Count("plugin-data.expired");
        }
        return total;
    }

    private static async Task<bool> DeleteVersionAsync(IQueryable<PluginDataRecord> candidates, long id, long version, CancellationToken cancellationToken) =>
        await candidates.Where(d => d.Id == id && d.Version == version).ExecuteDeleteAsync(cancellationToken) != 0;

    /// <summary>Removes the data every plugin stored for a deleted project (audited as the system).</summary>
    public async Task OnProjectDeletedAsync(string projectId, CancellationToken cancellationToken)
    {
        await using var services = scopes.CreateAsyncScope();
        var db = Db(services);
        var plugins = await db.PluginData.AsNoTracking().Where(d => d.ProjectId == projectId).Select(d => d.PluginId).Distinct().ToListAsync(cancellationToken);
        foreach (var pluginId in plugins)
        {
            var result = await PurgeAsync(pluginId, projectId, cancellationToken);
            await AuditAsync(new Actor(AuditActor.System.Actor, null, AuditChannels.System), "plugin.data.purged", Target(pluginId, projectId), true,
                $"plugin: {pluginId}; project: {projectId} (deleted); entries: {result.Entries} → 0; size: {FileSizeLimits.FormatBytes(result.Bytes)} → 0 B", cancellationToken);
        }
    }

    // ------------------------------------------------------------------------------------------------------------- helpers

    private static readonly IReadOnlySet<string> AllProjectsMarker = new HashSet<string>(["\u0000all"]);

    /// <summary>
    /// The rows a reader may see: <paramref name="readable"/> (null: every row) without the entries of <paramref name="hidden"/> (other users'
    /// personal projects, hidden also from administrators).
    /// </summary>
    private static IQueryable<PluginDataRecord> Visible(IQueryable<PluginDataRecord> rows, IReadOnlySet<string>? readable, IReadOnlySet<string> hidden)
    {
        if (hidden.Count > 0)
        {
            var excluded = hidden.ToList();
            rows = rows.Where(d => !excluded.Contains(d.ProjectId));
        }
        if (readable is null) return rows;
        if (ReferenceEquals(readable, AllProjectsMarker)) return rows.Where(d => d.ProjectId != "");
        var list = readable.ToList();
        return rows.Where(d => d.ProjectId != "" && list.Contains(d.ProjectId));
    }

    private static IQueryable<PluginDataRecord> Filter(IQueryable<PluginDataRecord> rows, PluginDataListRequest request)
    {
        PluginDataLimits.ValidateProjectId(request.ProjectId);
        if (request.ProjectId is { } project) rows = rows.Where(d => d.ProjectId == project);
        else if (request.PluginWide) rows = rows.Where(d => d.ProjectId == "");
        return rows;
    }

    private async Task<PluginDataEntryList> ListCoreAsync(string pluginId, PluginDataListRequest request, IReadOnlySet<string>? readable, IReadOnlySet<string> hidden,
        CancellationToken cancellationToken)
    {
        pluginId = ValidatePluginId(pluginId);
        var limit = Math.Clamp(request.Limit ?? 100, 1, MaxListLimit);
        await using var services = scopes.CreateAsyncScope();
        var db = Db(services);
        var rows = Filter(Visible(db.PluginData.AsNoTracking().Where(d => d.PluginId == pluginId), readable, hidden), request);
        var page = await PageAsync(db, rows, pluginId, request.Collection, request.KeyPrefix, request.Tag, limit, request.After, cancellationToken);
        var ttl = await CollectionTtlAsync(db, pluginId, cancellationToken);
        return new PluginDataEntryList(page.Rows.Select(r => Info(r, ttl)).ToList(), page.Next);
    }

    private async Task<(List<PluginDataRecord> Rows, string? Next)> PageAsync(ContextIndexDbContext db, IQueryable<PluginDataRecord> rows, string pluginId, string? collection,
        string? prefix, string? tag, int limit, string? after, CancellationToken cancellationToken)
    {
        if (collection is not null)
        {
            PluginDataLimits.ValidateCollection(collection);
            rows = rows.Where(d => d.Collection == collection);
        }
        if (prefix is not null)
        {
            PluginDataLimits.ValidateKeyPrefix(prefix);
            rows = rows.Where(d => d.Key.StartsWith(prefix));
        }
        if (tag is not null)
        {
            PluginDataLimits.ValidateTag(tag);
            var marker = "|" + tag + "|";
            rows = rows.Where(d => d.Tags.Contains(marker));
        }
        if (after is not null)
        {
            if (!long.TryParse(after, NumberStyles.None, CultureInfo.InvariantCulture, out var last)) throw new ArgumentException("The continuation token is not valid.", nameof(after));
            rows = rows.Where(d => d.Id > last);
        }
        var now = clock.GetUtcNow();
        rows = rows.Where(d => d.ExpiresAt == null || d.ExpiresAt > now);
        var page = await rows.OrderBy(d => d.Id).Take(limit + 1).ToListAsync(cancellationToken);
        var more = page.Count > limit;
        if (more) page.RemoveAt(page.Count - 1);
        var next = more && page.Count > 0 ? page[^1].Id.ToString(CultureInfo.InvariantCulture) : null;
        // The collection retention is checked here (the rows of the page): a page can hold fewer entries than the limit.
        var ttl = await CollectionTtlAsync(db, pluginId, cancellationToken);
        return (page.Where(r => !IsExpired(r, ttl, now)).ToList(), next);
    }

    private async Task<PluginDataSummary> SummaryAsync(ContextIndexDbContext db, string pluginId, long entries, long bytes, PluginDataQuota? quota,
        IReadOnlyList<PluginRuntimeInfo> active, CancellationToken cancellationToken)
    {
        var rows = db.PluginData.AsNoTracking().Where(d => d.PluginId == pluginId);
        var projects = await rows.Where(d => d.ProjectId != "").Select(d => d.ProjectId).Distinct().CountAsync(cancellationToken);
        DateTimeOffset? last = entries == 0 ? null : (await rows.Select(d => d.UpdatedAt).ToListAsync(cancellationToken)).DefaultIfEmpty().Max();
        var info = active.FirstOrDefault(a => a.PluginId == pluginId);
        var reason = ReadOnlyReason(pluginId);
        var licence = runtime.HasLicenseCheck(pluginId) || runtime.LicenseStatus(pluginId) is not null
            ? runtime.LicenseStatus(pluginId)?.State ?? PluginLicenseStates.Missing : null;
        return new PluginDataSummary(pluginId, info?.DisplayName, info is not null, entries, bytes, projects, quota?.MaxBytes ?? Limits.DefaultQuotaBytes,
            quota?.MaxEntries ?? Limits.DefaultEntries, quota is not null, reason is null, reason, licence, last);
    }

    private static async Task<Dictionary<string, DateTimeOffset>> LastWritesAsync(IQueryable<PluginDataRecord> rows, CancellationToken cancellationToken)
    {
        // Max over DateTimeOffset is not translated on SQLite (stored as ticks): read the pairs and reduce here.
        var pairs = await rows.Select(d => new { d.ProjectId, d.UpdatedAt }).ToListAsync(cancellationToken);
        return pairs.GroupBy(p => p.ProjectId).ToDictionary(g => g.Key, g => g.Max(p => p.UpdatedAt), StringComparer.Ordinal);
    }

    private async Task EnsureQuotaAsync(ContextIndexDbContext db, string pluginId, long addedBytes, long addedEntries, CancellationToken cancellationToken)
    {
        var (maxBytes, maxEntries, _) = await QuotaAsync(db, pluginId, cancellationToken);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var (entries, bytes) = await TotalsAsync(db, pluginId, cancellationToken);
            if (entries + addedEntries <= maxEntries && bytes + addedBytes <= maxBytes) return;
            // Expired entries count until the cleanup removes them: remove them now before refusing the write.
            if (attempt == 0 && await PurgeExpiredAsync(cancellationToken) > 0) continue;
            Count("plugin-data.refused.quota");
            throw new PluginDataQuotaExceededException(entries + addedEntries > maxEntries
                ? $"The plugin's data store is full: at most {maxEntries:N0} entries."
                : $"The plugin's data store is full: {FileSizeLimits.FormatBytes(bytes)} of {FileSizeLimits.FormatBytes(maxBytes)} used.");
        }
    }

    private async Task<(long MaxBytes, long MaxEntries, bool Custom)> QuotaAsync(ContextIndexDbContext db, string pluginId, CancellationToken cancellationToken)
    {
        var quota = await db.PluginDataQuotas.AsNoTracking().FirstOrDefaultAsync(q => q.PluginId == pluginId, cancellationToken);
        return (quota?.MaxBytes ?? Limits.DefaultQuotaBytes, quota?.MaxEntries ?? Limits.DefaultEntries, quota is not null);
    }

    private static async Task<(long Entries, long Bytes)> TotalsAsync(ContextIndexDbContext db, string pluginId, CancellationToken cancellationToken)
    {
        var rows = db.PluginData.AsNoTracking().Where(d => d.PluginId == pluginId);
        var entries = await rows.LongCountAsync(cancellationToken);
        return (entries, entries == 0 ? 0 : await rows.SumAsync(d => d.Size, cancellationToken));
    }

    private async Task<PluginDataDeleteResult> PurgeAsync(string pluginId, string? projectId, CancellationToken cancellationToken)
    {
        await using var services = scopes.CreateAsyncScope();
        var db = Db(services);
        var rows = db.PluginData.Where(d => d.PluginId == pluginId);
        if (projectId is not null) rows = rows.Where(d => d.ProjectId == projectId);
        var bytes = await rows.AnyAsync(cancellationToken) ? await rows.SumAsync(d => d.Size, cancellationToken) : 0;
        var entries = await rows.ExecuteDeleteAsync(cancellationToken);
        return new PluginDataDeleteResult(pluginId, projectId, entries, bytes);
    }

    private async Task<IReadOnlyDictionary<string, long>> CollectionTtlAsync(ContextIndexDbContext db, string pluginId, CancellationToken cancellationToken)
    {
        if (collectionCache.TryGetValue(pluginId, out var cached) && clock.GetUtcNow() - cached.Loaded < TimeSpan.FromSeconds(30)) return cached.Ttl;
        var ttl = await db.PluginDataCollections.AsNoTracking().Where(c => c.PluginId == pluginId)
            .ToDictionaryAsync(c => c.Collection, c => c.TimeToLiveSeconds, StringComparer.Ordinal, cancellationToken);
        collectionCache[pluginId] = (clock.GetUtcNow(), ttl);
        return ttl;
    }

    private static DateTimeOffset? EffectiveExpiry(PluginDataRecord row, IReadOnlyDictionary<string, long> ttl) =>
        row.ExpiresAt ?? (row.TimeToLiveSeconds is null && ttl.TryGetValue(row.Collection, out var seconds) ? row.UpdatedAt + TimeSpan.FromSeconds(seconds) : null);

    private static bool IsExpired(PluginDataRecord row, IReadOnlyDictionary<string, long> ttl, DateTimeOffset now) => EffectiveExpiry(row, ttl) is { } at && at <= now;

    private static IQueryable<PluginDataRecord> Find(ContextIndexDbContext db, string pluginId, PluginDataKey key)
    {
        var project = key.ProjectId ?? "";
        return db.PluginData.Where(d => d.PluginId == pluginId && d.ProjectId == project && d.Collection == key.Collection && d.Key == key.Key);
    }

    private static ContextIndexDbContext Db(AsyncServiceScope scope) => scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();

    /// <summary>An opaque tag that changes with every write and distinguishes a recreated key from the original entry.</summary>
    public static string ETag(PluginDataRecord row) =>
        string.Create(CultureInfo.InvariantCulture, $"{row.Id}-{row.Version}-{row.Sha256[..Math.Min(16, row.Sha256.Length)]}");

    private static PluginDataEntry ToEntry(PluginDataRecord row, IReadOnlyDictionary<string, long> ttl, bool includeValue) =>
        new(row.Collection, row.Key, row.ProjectId.Length == 0 ? null : row.ProjectId,
            row.Kind == PluginDataKinds.Binary ? PluginDataValueKind.Binary : PluginDataValueKind.Json, row.ContentType, includeValue ? row.Value : null,
            row.Size, row.Sha256, row.Version, ETag(row), SplitTags(row.Tags), row.CreatedAt, row.UpdatedAt, EffectiveExpiry(row, ttl));

    private static PluginDataEntryInfo Info(PluginDataRecord row, IReadOnlyDictionary<string, long> ttl) =>
        new(row.ProjectId.Length == 0 ? null : row.ProjectId, row.Collection, row.Key, row.Kind, row.ContentType, row.Size, row.Sha256, row.Version, ETag(row),
            SplitTags(row.Tags), row.CreatedAt, row.UpdatedAt, EffectiveExpiry(row, ttl), row.UpdatedBy);

    private static PluginDataExportEntry ExportEntry(PluginDataRecord row, IReadOnlyDictionary<string, long> ttl, bool includeValue)
    {
        JsonElement? json = null;
        string? base64 = null;
        if (includeValue)
        {
            if (row.Kind == PluginDataKinds.Json)
            {
                using var document = JsonDocument.Parse(row.Value);
                json = document.RootElement.Clone();
            }
            else base64 = Convert.ToBase64String(row.Value);
        }
        return new PluginDataExportEntry(row.ProjectId.Length == 0 ? null : row.ProjectId, row.Collection, row.Key, row.Kind, row.ContentType, SplitTags(row.Tags),
            row.Version, ETag(row), row.Size, row.Sha256, row.CreatedAt, row.UpdatedAt, EffectiveExpiry(row, ttl), row.CreatedBy, row.UpdatedBy, json, base64);
    }

    private static IReadOnlyList<string> SplitTags(string tags) => tags.Length == 0 ? [] : tags.Split('|', StringSplitOptions.RemoveEmptyEntries);

    private static List<string> NormalizeTags(IReadOnlyList<string>? tags)
    {
        var list = (tags ?? []).Distinct(StringComparer.Ordinal).ToList();
        if (list.Count > PluginDataLimits.MaxTags) throw new ArgumentException("An entry has at most 16 tags.", nameof(tags));
        foreach (var tag in list) PluginDataLimits.ValidateTag(tag);
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    private static byte[] ValidateJson(byte[] value)
    {
        try
        {
            using var document = JsonDocument.Parse(value, new JsonDocumentOptions { MaxDepth = 64 });
            return value;
        }
        catch (JsonException ex)
        {
            throw new ArgumentException("The value is not valid JSON: " + ex.Message, nameof(value));
        }
    }

    private static string ValidatePluginId(string pluginId)
    {
        if (string.IsNullOrWhiteSpace(pluginId) || pluginId.Length > 100 || pluginId.Any(char.IsControl)) throw new ArgumentException("A plugin id is required.", nameof(pluginId));
        return pluginId.Trim();
    }

    private static PluginDataRecord Copy(PluginDataRecord row) => new()
    {
        Id = row.Id, PluginId = row.PluginId, ProjectId = row.ProjectId, Collection = row.Collection, Key = row.Key, Kind = row.Kind, ContentType = row.ContentType,
        Value = row.Value, Size = row.Size, Sha256 = row.Sha256, Version = row.Version, Tags = row.Tags, CreatedAt = row.CreatedAt, UpdatedAt = row.UpdatedAt,
        ExpiresAt = row.ExpiresAt, TimeToLiveSeconds = row.TimeToLiveSeconds, CreatedBy = row.CreatedBy, UpdatedBy = row.UpdatedBy,
    };

    /// <summary>
    /// The audit details of a write or delete: the address, the version and the value old → new as kind, size and SHA-256 (never the content:
    /// a plugin's data may hold anything, and the audit log is read by every administrator), the tags old → new and the expiry.
    /// </summary>
    internal static string Describe(string pluginId, PluginDataKey key, PluginDataRecord? before, PluginDataRecord? after)
    {
        var parts = new List<string>
        {
            $"plugin: {pluginId}", $"project: {key.ProjectId ?? "(plugin-wide)"}", $"collection: {key.Collection}", $"key: {key.Key}",
            $"version: {before?.Version.ToString(CultureInfo.InvariantCulture) ?? "(none)"} → {after?.Version.ToString(CultureInfo.InvariantCulture) ?? "(deleted)"}",
            $"value: {(before is null ? "(none)" : Summary(before))} → {(after is null ? "(deleted)" : Summary(after))}",
        };
        if (AuditChanges.Change("tags", SplitTags(before?.Tags ?? "").ToList(), SplitTags(after?.Tags ?? "").ToList()) is { } tags) parts.Add(tags);
        if (after?.ExpiresAt is { } expires) parts.Add($"expires: {expires.ToUniversalTime():yyyy-MM-dd HH:mm:ss}Z");
        return string.Join("; ", parts);
    }

    /// <summary>"json 12 B, sha256 &lt;64 hex digits&gt;": what the audit records of a value.</summary>
    private static string Summary(PluginDataRecord row) => $"{row.Kind} {FileSizeLimits.FormatBytes(row.Size)}, sha256 {row.Sha256}";

    private static string? Seconds(long? seconds) => seconds is { } s ? TimeSpan.FromSeconds(s).ToString("c", CultureInfo.InvariantCulture) : null;

    private static string Target(string pluginId, PluginDataKey key) => $"plugin-data:{pluginId}/{key.ProjectId ?? "-"}/{key.Collection}/{key.Key}";

    private static string Target(string pluginId, string? projectId) => projectId is null ? "plugin-data:" + pluginId : $"plugin-data:{pluginId}/{projectId}";

    private static string Channel(string channel) => channel is AuditChannels.Ui or AuditChannels.Api or AuditChannels.Cli or AuditChannels.Mcp ? channel : AuditChannels.Api;

    private static PluginDataAccessDeniedException Denied(string projectId) => new($"The user may not access the data of project '{projectId}'.");

    private void Count(string name) => counters?.Count(FeatureUsageKeys.Feature, name);

    /// <summary>Who an audit entry names: the user a plugin acts for, else the ambient actor of the flow, else the plugin itself.</summary>
    private sealed record Actor(string Name, string? Id, string? Channel)
    {
        public static Actor Of(AccessScope scope) => new(scope.DisplayName, scope.UserId, null);
    }

    private static async Task<Actor> ActorAsync(string pluginId, PluginDataUser? user)
    {
        if (user is not null) return new Actor(string.IsNullOrWhiteSpace(user.DisplayName) ? user.UserId ?? "user" : user.DisplayName, user.UserId, null);
        if (await AuditContext.CurrentAsync() is { } current) return new Actor(current.Actor, current.ActorId, null);
        return new Actor("plugin:" + pluginId, null, AuditChannels.System);
    }

    private async Task AuditAsync(Actor actor, string action, string target, bool success, string details, CancellationToken cancellationToken)
    {
        await using var services = scopes.CreateAsyncScope();
        if (services.ServiceProvider.GetService<IAuditLog>() is not { } audit) return;
        await audit.WriteAsync(new AuditEvent
        {
            Actor = actor.Name, ActorId = actor.Id, Channel = actor.Channel, Action = action, Target = PluginAccess.Limit(target, 512), Success = success,
            Details = PluginAccess.Limit(details, 2000),
        }, CancellationToken.None);
    }

    private sealed record Expired(long Id, string PluginId, string ProjectId, string Collection, string Key, long Size, long Version, DateTimeOffset? ExpiresAt, DateTimeOffset UpdatedAt, long? CollectionTtl);
}

/// <summary><see cref="IPluginDataStore"/> of one plugin, optionally acting for a user.</summary>
internal sealed class PluginDataStore(PluginDataService service, string pluginId, PluginDataUser? user, bool requireManage) : IPluginDataStore
{
    public Task<PluginDataEntry?> GetAsync(PluginDataKey key, CancellationToken cancellationToken = default) => service.GetAsync(pluginId, user, key, cancellationToken);

    public Task<PluginDataEntry> PutAsync(PluginDataWrite write, CancellationToken cancellationToken = default) =>
        service.PutAsync(pluginId, user, requireManage, write, cancellationToken);

    public Task<bool> DeleteAsync(PluginDataKey key, string? ifMatch = null, CancellationToken cancellationToken = default) =>
        service.DeleteAsync(pluginId, user, requireManage, key, ifMatch, cancellationToken);

    public Task<PluginDataPage> QueryAsync(PluginDataQuery query, CancellationToken cancellationToken = default) => service.QueryAsync(pluginId, user, query, cancellationToken);

    public Task SetCollectionRetentionAsync(string collection, TimeSpan? timeToLive, CancellationToken cancellationToken = default) =>
        service.SetCollectionRetentionAsync(pluginId, user, collection, timeToLive, cancellationToken);

    public Task<PluginDataUsage> GetUsageAsync(CancellationToken cancellationToken = default) => service.UsageAsync(pluginId, cancellationToken);

    public IPluginDataStore ForUser(PluginDataUser user, bool requireManageForWrites = true)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new PluginDataStore(service, pluginId, user, requireManageForWrites);
    }
}

/// <summary>The plugin data of the installation (Administration → Plugins → Plugin data).</summary>
/// <param name="Defaults">The configured defaults (ContextIndex:Plugins:DataStore).</param>
public sealed record PluginDataOverview(IReadOnlyList<PluginDataSummary> Plugins, PluginDataDefaults Defaults);

/// <summary>The default quota and the largest value.</summary>
public sealed record PluginDataDefaults(long MaxBytes, long MaxEntries, long MaxValueBytes);

/// <summary>One plugin's data store.</summary>
/// <param name="DisplayName">The plugin's name while it is active, else null.</param>
/// <param name="Active">The plugin is loaded (only an active plugin writes).</param>
/// <param name="Projects">Projects the plugin stores data for.</param>
/// <param name="CustomQuota">An administrator set the quota (false: the defaults).</param>
/// <param name="Writable">False while the plugin's licence is not usable: the data is read-only.</param>
/// <param name="LicenseState">The licence state the plugin reported (null for plugins without a licence).</param>
public sealed record PluginDataSummary(string PluginId, string? DisplayName, bool Active, long Entries, long Bytes, int Projects, long MaxBytes, long MaxEntries,
    bool CustomQuota, bool Writable, string? ReadOnlyReason, string? LicenseState, DateTimeOffset? LastWriteAt);

/// <summary>One plugin's data per project and per collection.</summary>
public sealed record PluginDataDetails(PluginDataSummary Summary, IReadOnlyList<PluginDataProjectUsage> Projects, IReadOnlyList<PluginDataCollectionUsage> Collections);

/// <param name="ProjectId">The project, or null for the plugin-wide entries.</param>
/// <param name="ProjectMissing">The project no longer exists (its data is removed with it; this shows leftovers of an interrupted deletion).</param>
public sealed record PluginDataProjectUsage(string? ProjectId, string? ProjectName, bool ProjectMissing, long Entries, long Bytes, DateTimeOffset? LastWriteAt);

/// <param name="TimeToLiveSeconds">The collection's retention set by the plugin, or null.</param>
public sealed record PluginDataCollectionUsage(string Collection, long Entries, long Bytes, long? TimeToLiveSeconds);

/// <summary>An entry without its value.</summary>
public sealed record PluginDataEntryInfo(string? ProjectId, string Collection, string Key, string Kind, string? ContentType, long Size, string Sha256, long Version,
    string ETag, IReadOnlyList<string> Tags, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? ExpiresAt, string UpdatedBy);

/// <param name="Next">The <c>after</c> value of the next page, or null.</param>
public sealed record PluginDataEntryList(IReadOnlyList<PluginDataEntryInfo> Entries, string? Next);

/// <summary>A filter of the listing and the export.</summary>
/// <param name="ProjectId">Only this project's entries.</param>
/// <param name="PluginWide">Only the plugin-wide entries (ignored with a project).</param>
/// <param name="After">The <c>next</c> value of the previous page.</param>
public sealed record PluginDataListRequest(string? ProjectId = null, string? Collection = null, string? KeyPrefix = null, string? Tag = null, int? Limit = null,
    string? After = null, bool PluginWide = false);

/// <summary>A quota (both null: back to the defaults).</summary>
public sealed record PluginDataQuotaRequest(int? MaxMegabytes, long? MaxEntries);

public sealed record PluginDataDeleteResult(string PluginId, string? ProjectId, long Entries, long Bytes);

/// <summary>A prepared export: its file name, size and the writer of its JSON Lines.</summary>
public sealed record PluginDataExport(string FileName, long Entries, long Bytes, Func<Stream, CancellationToken, Task> WriteAsync)
{
    public const string ContentType = "application/x-ndjson";
}

/// <summary>The first line of an export.</summary>
public sealed record PluginDataExportHeader(string Format, int Version, string PluginId, string? ProjectId, DateTimeOffset ExportedAt, long Entries);

/// <summary>An exported entry: the metadata and the value (<see cref="Json"/> for JSON values, <see cref="Base64"/> for binary values).</summary>
public sealed record PluginDataExportEntry(string? ProjectId, string Collection, string Key, string Kind, string? ContentType, IReadOnlyList<string> Tags, long Version,
    string ETag, long Size, string Sha256, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? ExpiresAt, string CreatedBy, string UpdatedBy,
    JsonElement? Json, string? Base64);

/// <summary>A page of exported entries (MCP).</summary>
/// <param name="ValuesTruncated">Some values were left out to keep the answer at about one megabyte (read them with a smaller page).</param>
public sealed record PluginDataExportPage(string PluginId, IReadOnlyList<PluginDataExportEntry> Entries, string? Next, bool ValuesTruncated);

/// <summary>What a reader (MCP) sees of the plugin data: per plugin, the entries of the projects the reader may read.</summary>
public sealed record PluginDataReaderOverview(IReadOnlyList<PluginDataReaderUsage> Plugins);

public sealed record PluginDataReaderUsage(string PluginId, long Entries, long Bytes, int Projects, bool Writable);
