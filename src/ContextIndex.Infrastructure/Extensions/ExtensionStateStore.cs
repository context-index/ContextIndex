// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Text.Json;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>
/// Small JSON documents of the extension points in the management database's settings table (one row per document, key
/// <c>extension-points.&lt;name&gt;</c>): the selections, the vector space versions, the project compositions and the plugin catalog. No
/// schema migration is needed; every process (web host, CLI) reads the same rows. Reads are cached for a few seconds, so a change made by
/// another process (the CLI) takes effect within <see cref="CacheLifetime"/>.
/// </summary>
public sealed class ExtensionStateStore(IServiceScopeFactory scopes, TimeProvider? time = null)
{
    public const string KeyPrefix = "extension-points.";
    public static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(5);

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, (DateTimeOffset At, string? Value)> cache = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim writeGate = new(1, 1);

    /// <summary>The document, or a new one when it does not exist (or cannot be read).</summary>
    public async Task<T> GetAsync<T>(string name, CancellationToken cancellationToken) where T : class, new()
    {
        var json = await ReadAsync(name, cancellationToken);
        return Deserialize<T>(json);
    }

    /// <summary>
    /// The cached document without waiting for the database when the cache is fresh (hot paths: searches, embedding calls). The document is
    /// shared by every caller until its JSON changes (it is parsed once per change, not per call): read it, never change it.
    /// </summary>
    public T GetCached<T>(string name) where T : class, new()
    {
        if (cache.TryGetValue(name, out var entry))
        {
            // Stale: answer with the cached copy and refresh it in the background (one refresh at a time per document).
            if (clock.GetUtcNow() - entry.At >= CacheLifetime && refreshing.TryAdd(name, 0)) Refresh(name);
            if (parsed.TryGetValue((name, typeof(T)), out var known) && string.Equals(known.Json, entry.Value, StringComparison.Ordinal)) return (T)known.Value;
            var document = Deserialize<T>(entry.Value);
            parsed[(name, typeof(T))] = (entry.Value, document);
            return document;
        }
        return ReadNow<T>(name);
    }

    /// <summary>The first read of a document (not cached yet), waiting for the database (its own method for the reason of <see cref="Refresh"/>).</summary>
    private T ReadNow<T>(string name) where T : class, new()
    {
        try { return Task.Run(() => GetAsync<T>(name, CancellationToken.None)).GetAwaiter().GetResult(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return new T(); }
    }

    private readonly ConcurrentDictionary<string, byte> refreshing = new(StringComparer.Ordinal);

    /// <summary>
    /// Reads a stale document again in the background. A method of its own: a lambda in <see cref="GetCached{T}"/> that captures the name would
    /// allocate its closure on every call, also on the hot path that only reads the cache.
    /// </summary>
    private void Refresh(string name) =>
        _ = Task.Run(async () =>
        {
            try { await ReadAsync(name, CancellationToken.None, force: true); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { /* keep the cached copy */ }
            finally { refreshing.TryRemove(name, out _); }
        });

    /// <summary>The parsed documents of <see cref="GetCached{T}"/> with the JSON they were parsed from.</summary>
    private readonly ConcurrentDictionary<(string Name, Type Type), (string? Json, object Value)> parsed = new();

    /// <summary>
    /// Changes a document under a process-wide lock: <paramref name="change"/> gets the current document and returns the new one (or null to
    /// keep it). Returns (before, after) as JSON for the audit entry.
    /// </summary>
    public async Task<(string? Before, string After)> UpdateAsync<T>(string name, string? actor, Func<T, T?> change, CancellationToken cancellationToken)
        where T : class, new()
    {
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var key = KeyPrefix + name;
            var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
            var before = row?.Value;
            var updated = change(Deserialize<T>(before));
            if (updated is null) return (before, before ?? JsonSerializer.Serialize(new T(), Json));
            var after = JsonSerializer.Serialize(updated, Json);
            if (row is null) db.Settings.Add(row = new SettingEntry { Key = key, Value = after });
            row.Value = after;
            row.UpdatedAt = clock.GetUtcNow();
            row.UpdatedBy = actor;
            await db.SaveChangesAsync(cancellationToken);
            cache[name] = (clock.GetUtcNow(), after);
            return (before, after);
        }
        finally
        {
            writeGate.Release();
        }
    }

    /// <summary>Drops the cached copies (tests; after a change signalled by another process).</summary>
    public void Invalidate()
    {
        cache.Clear();
        parsed.Clear();
    }

    private async Task<string?> ReadAsync(string name, CancellationToken cancellationToken, bool force = false)
    {
        if (!force && cache.TryGetValue(name, out var entry) && clock.GetUtcNow() - entry.At < CacheLifetime) return entry.Value;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var key = KeyPrefix + name;
        var value = await db.Settings.AsNoTracking().Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync(cancellationToken);
        cache[name] = (clock.GetUtcNow(), value);
        return value;
    }

    private static T Deserialize<T>(string? json) where T : class, new()
    {
        if (string.IsNullOrWhiteSpace(json)) return new T();
        try { return JsonSerializer.Deserialize<T>(json, Json) ?? new T(); }
        catch (JsonException) { return new T(); }
    }
}
