// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ContextIndex.Core.Plugins;

/// <summary>
/// The data store of one plugin (plugin API 1.6, <see cref="IPluginHost.DataStore"/>): versioned entries of JSON or binary values, kept by
/// the host in its management database (SQLite or PostgreSQL). Every entry belongs to the calling plugin and either to the whole plugin
/// (<see cref="PluginDataKey.ProjectId"/> null) or to one project; a plugin never sees another plugin's entries. Entries are grouped in
/// collections, carry tags, a version and an <see cref="PluginDataEntry.ETag"/> for optimistic concurrency, and may expire (a time to live
/// per entry or per collection; the host removes expired entries in the background).
/// <para>
/// The host enforces a quota per plugin (entries and bytes; administrators change it under Administration → Plugins → Plugin data), writes
/// one audit entry per write and delete (who, what, old → new; large values as size and SHA-256), and refuses writes while the plugin's
/// licence is not usable (<see cref="PluginDataReadOnlyException"/>): the data stays readable and exportable after a subscription ended.
/// Administrators export and delete the data per plugin or per project (user interface, REST, CLI; MCP lists and exports read-only).
/// </para>
/// <para>
/// When the plugin acts for a user (an MCP tool call, a request of the user), use <see cref="ForUser"/>: the returned view only reads entries of
/// projects the user may read and only writes entries of projects the user may manage. Without it the plugin acts as itself (background work).
/// </para>
/// </summary>
public interface IPluginDataStore
{
    /// <summary>The entry, or null when it does not exist or has expired.</summary>
    Task<PluginDataEntry?> GetAsync(PluginDataKey key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates or replaces an entry. With <see cref="PluginDataWrite.IfMatch"/> the entry must still have that ETag, with
    /// <see cref="PluginDataWrite.OnlyIfAbsent"/> it must not exist yet; otherwise <see cref="PluginDataConflictException"/>. Throws
    /// <see cref="PluginDataQuotaExceededException"/> beyond the quota and <see cref="PluginDataReadOnlyException"/> without a usable licence.
    /// </summary>
    Task<PluginDataEntry> PutAsync(PluginDataWrite write, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes an entry. In plugin API 1.7, supplying <paramref name="ifMatch"/> makes the delete atomic with respect to changes to
    /// the entry. Returns true if this call deleted the entry and false if the stored entry was absent, including after a competing delete.
    /// </summary>
    /// <param name="key">The address of the entry.</param>
    /// <param name="ifMatch">The opaque <see cref="PluginDataEntry.ETag"/> from a read or write, or null to omit the condition.
    /// Read the entry again after upgrading a host from plugin API 1.6 to obtain a current ETag.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="PluginDataConflictException">A stored entry exists with a different ETag.</exception>
    Task<bool> DeleteAsync(PluginDataKey key, string? ifMatch = null, CancellationToken cancellationToken = default);

    /// <summary>Entries by collection, key prefix and tag, oldest first, in pages (<see cref="PluginDataQuery.After"/>).</summary>
    Task<PluginDataPage> QueryAsync(PluginDataQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// The time to live of a collection: entries without their own <see cref="PluginDataWrite.TimeToLive"/> expire that long after their last
    /// write (null: they do not expire). Applies to the existing entries too.
    /// </summary>
    Task SetCollectionRetentionAsync(string collection, TimeSpan? timeToLive, CancellationToken cancellationToken = default);

    /// <summary>What the plugin stores, its quota and whether writes are allowed now.</summary>
    Task<PluginDataUsage> GetUsageAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// A view of the store for a user the plugin acts for: reads of project entries need read access to the project; writes and deletes of
    /// project entries need manage access (<paramref name="requireManageForWrites"/> false: read access is enough). Plugin-wide entries
    /// (no project) are the plugin's own and stay accessible. The audit entries name the user.
    /// </summary>
    IPluginDataStore ForUser(PluginDataUser user, bool requireManageForWrites = true);
}

/// <summary>The address of an entry.</summary>
/// <param name="Collection">1-64 characters <c>[a-z0-9._-]</c>, starting with a letter or digit (for example <c>memory</c> or <c>baselines</c>).</param>
/// <param name="Key">1-256 characters <c>[A-Za-z0-9._:/@=+-]</c> (for example <c>agent/42/notes</c>); prefix queries match its beginning.</param>
/// <param name="ProjectId">The project the entry belongs to, or null for an entry of the whole plugin.</param>
public sealed record PluginDataKey(string Collection, string Key, string? ProjectId = null)
{
    /// <summary>Throws <see cref="ArgumentException"/> when the collection, the key or the project id is not valid.</summary>
    public void Validate()
    {
        PluginDataLimits.ValidateCollection(Collection);
        PluginDataLimits.ValidateKey(Key);
        PluginDataLimits.ValidateProjectId(ProjectId);
    }

    public override string ToString() => $"{ProjectId ?? "-"}/{Collection}/{Key}";
}

/// <summary>What a value is.</summary>
public enum PluginDataValueKind
{
    /// <summary>UTF-8 JSON (validated by the host).</summary>
    Json,

    /// <summary>Bytes (optionally with a media type).</summary>
    Binary,
}

/// <summary>A write of an entry. Create one with <see cref="Json(PluginDataKey,string)"/>, <see cref="Json{T}"/> or <see cref="Binary"/>.</summary>
/// <param name="Key">Where to write.</param>
/// <param name="Kind">JSON or binary.</param>
/// <param name="Value">The value (UTF-8 JSON text for <see cref="PluginDataValueKind.Json"/>).</param>
public sealed record PluginDataWrite(PluginDataKey Key, PluginDataValueKind Kind, byte[] Value)
{
    /// <summary>Up to 16 tags of 1-64 characters <c>[a-z0-9._:-]</c> (queries filter by one tag).</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Only write when the entry still has this ETag (optimistic concurrency); null: write whatever the entry holds.</summary>
    public string? IfMatch { get; init; }

    /// <summary>Only create the entry: refused when it exists.</summary>
    public bool OnlyIfAbsent { get; init; }

    /// <summary>The entry expires this long after the write (overrides the collection's retention); null: the collection's retention.</summary>
    public TimeSpan? TimeToLive { get; init; }

    /// <summary>Optional media type of a binary value (for example <c>application/octet-stream</c>, at most 100 characters).</summary>
    public string? ContentType { get; init; }

    /// <summary>A JSON value from its text (validated).</summary>
    public static PluginDataWrite Json(PluginDataKey key, string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return new PluginDataWrite(key, PluginDataValueKind.Json, Encoding.UTF8.GetBytes(json));
    }

    /// <summary>A JSON value serialized from <paramref name="value"/> (web defaults unless <paramref name="options"/> are given).</summary>
    public static PluginDataWrite Json<T>(PluginDataKey key, T value, JsonSerializerOptions? options = null) =>
        new(key, PluginDataValueKind.Json, JsonSerializer.SerializeToUtf8Bytes(value, options ?? PluginDataLimits.JsonOptions));

    /// <summary>A binary value.</summary>
    public static PluginDataWrite Binary(PluginDataKey key, byte[] value, string? contentType = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new PluginDataWrite(key, PluginDataValueKind.Binary, value) { ContentType = contentType };
    }
}

/// <summary>A stored entry.</summary>
/// <param name="Value">The value; null in query results without values (<see cref="PluginDataQuery.IncludeValues"/> false).</param>
/// <param name="Size">The value's size in bytes.</param>
/// <param name="Sha256">SHA-256 of the value (lower-case hex).</param>
/// <param name="Version">1 for a new entry, increased by every write.</param>
/// <param name="ETag">Opaque token for this entry version. Pass it to <see cref="PluginDataWrite.IfMatch"/> or
/// <see cref="IPluginDataStore.DeleteAsync"/>.</param>
/// <param name="ExpiresAt">When the entry expires (null: never).</param>
public sealed record PluginDataEntry(
    string Collection,
    string Key,
    string? ProjectId,
    PluginDataValueKind Kind,
    string? ContentType,
    byte[]? Value,
    long Size,
    string Sha256,
    long Version,
    string ETag,
    IReadOnlyList<string> Tags,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ExpiresAt)
{
    /// <summary>The address of the entry.</summary>
    public PluginDataKey Address => new(Collection, Key, ProjectId);

    /// <summary>The JSON text of a JSON value (null for binary values and results without values).</summary>
    public string? Text => Kind == PluginDataValueKind.Json && Value is not null ? Encoding.UTF8.GetString(Value) : null;

    /// <summary>Deserializes a JSON value (web defaults unless <paramref name="options"/> are given).</summary>
    public T? Deserialize<T>(JsonSerializerOptions? options = null) =>
        Kind == PluginDataValueKind.Json && Value is not null ? JsonSerializer.Deserialize<T>(Value, options ?? PluginDataLimits.JsonOptions) : default;
}

/// <summary>A query of the store.</summary>
public sealed record PluginDataQuery
{
    /// <summary>Only this collection (null: every collection).</summary>
    public string? Collection { get; init; }

    /// <summary>Only entries of this project. Null: only the plugin-wide entries, unless <see cref="AllProjects"/>.</summary>
    public string? ProjectId { get; init; }

    /// <summary>The plugin-wide entries and the entries of every project (a user view: of every project the user may read).</summary>
    public bool AllProjects { get; init; }

    /// <summary>Only keys that start with this text.</summary>
    public string? KeyPrefix { get; init; }

    /// <summary>Only entries with this tag.</summary>
    public string? Tag { get; init; }

    /// <summary>Entries per page (1-1000, default 100).</summary>
    public int Limit { get; init; } = 100;

    /// <summary>The <see cref="PluginDataPage.ContinuationToken"/> of the previous page.</summary>
    public string? After { get; init; }

    /// <summary>Return the values (false: only the metadata).</summary>
    public bool IncludeValues { get; init; } = true;
}

/// <summary>A page of query results.</summary>
/// <param name="ContinuationToken">Pass it as <see cref="PluginDataQuery.After"/> for the next page; null on the last page.</param>
public sealed record PluginDataPage(IReadOnlyList<PluginDataEntry> Entries, string? ContinuationToken);

/// <summary>What a plugin stores and may store.</summary>
/// <param name="Writable">False while the plugin's licence is not usable: the data is read-only.</param>
/// <param name="ReadOnlyReason">Why writes are refused (English), or null.</param>
public sealed record PluginDataUsage(long Entries, long Bytes, long MaxEntries, long MaxBytes, long MaxValueBytes, bool Writable, string? ReadOnlyReason);

/// <summary>The user a plugin acts for (<see cref="IPluginDataStore.ForUser"/>).</summary>
/// <param name="ReadableProjects">Projects the user may read; null means all.</param>
/// <param name="ManageableProjects">Projects the user may manage; null means all.</param>
public sealed record PluginDataUser(string? UserId, string DisplayName, IReadOnlySet<string>? ReadableProjects, IReadOnlySet<string>? ManageableProjects)
{
    public bool CanRead(string projectId) => ReadableProjects is null || ReadableProjects.Contains(projectId);
    public bool CanManage(string projectId) => ManageableProjects is null || ManageableProjects.Contains(projectId);

    /// <summary>The caller of a plugin MCP tool.</summary>
    public static PluginDataUser From(McpCaller caller)
    {
        ArgumentNullException.ThrowIfNull(caller);
        return new PluginDataUser(caller.UserId, caller.DisplayName, caller.ReadableProjects, caller.ManageableProjects);
    }
}

/// <summary>The limits and formats of the data store.</summary>
public static partial class PluginDataLimits
{
    public const int MaxCollectionLength = 64;
    public const int MaxKeyLength = 256;
    public const int MaxTags = 16;
    public const int MaxTagLength = 64;
    public const int MaxContentTypeLength = 100;
    public const int MaxQueryLimit = 1000;

    /// <summary>The longest time to live (10 years).</summary>
    public static readonly TimeSpan MaxTimeToLive = TimeSpan.FromDays(3650);

    /// <summary>The shortest time to live (one second).</summary>
    public static readonly TimeSpan MinTimeToLive = TimeSpan.FromSeconds(1);

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static void ValidateCollection(string? collection)
    {
        if (collection is null || !CollectionPattern().IsMatch(collection))
            throw new ArgumentException("Collections are 1-64 characters [a-z0-9._-] starting with a letter or digit.", nameof(collection));
    }

    public static void ValidateKey(string? key)
    {
        if (key is null || !KeyPattern().IsMatch(key)) throw new ArgumentException("Keys are 1-256 characters [A-Za-z0-9._:/@=+-].", nameof(key));
    }

    public static void ValidateKeyPrefix(string? prefix)
    {
        if (prefix is not null && (prefix.Length == 0 || !KeyPattern().IsMatch(prefix)))
            throw new ArgumentException("A key prefix is 1-256 characters [A-Za-z0-9._:/@=+-].", nameof(prefix));
    }

    public static void ValidateTag(string? tag)
    {
        if (tag is null || !TagPattern().IsMatch(tag)) throw new ArgumentException("Tags are 1-64 characters [a-z0-9._:-].", nameof(tag));
    }

    public static void ValidateProjectId(string? projectId)
    {
        if (projectId is not null && !ProjectPattern().IsMatch(projectId))
            throw new ArgumentException("A project id is 1-63 characters [a-z0-9_-] starting with a letter or digit.", nameof(projectId));
    }

    public static void ValidateTimeToLive(TimeSpan? timeToLive)
    {
        if (timeToLive is { } ttl && (ttl < MinTimeToLive || ttl > MaxTimeToLive))
            throw new ArgumentException("A time to live is between one second and ten years.", nameof(timeToLive));
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex CollectionPattern();

    [GeneratedRegex("^[A-Za-z0-9._:/@=+-]{1,256}$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();

    [GeneratedRegex("^[a-z0-9._:-]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{0,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex ProjectPattern();
}

/// <summary>A write or delete precondition failed. See <see cref="PluginDataWrite.IfMatch"/>,
/// <see cref="PluginDataWrite.OnlyIfAbsent"/>, and <see cref="IPluginDataStore.DeleteAsync"/>.</summary>
/// <param name="currentETag">The entry's ETag now, or null when it does not exist.</param>
public sealed class PluginDataConflictException(string message, string? currentETag) : InvalidOperationException(message)
{
    public string? CurrentETag { get; } = currentETag;
}

/// <summary>The write would exceed the plugin's quota (entries, bytes or the largest value).</summary>
public sealed class PluginDataQuotaExceededException(string message) : InvalidOperationException(message);

/// <summary>Writes are refused while the plugin's licence is not usable; reads and exports keep working.</summary>
public sealed class PluginDataReadOnlyException(string message) : InvalidOperationException(message);

/// <summary>The user the plugin acts for may not read or change the project's entries.</summary>
public sealed class PluginDataAccessDeniedException(string message) : UnauthorizedAccessException(message);
