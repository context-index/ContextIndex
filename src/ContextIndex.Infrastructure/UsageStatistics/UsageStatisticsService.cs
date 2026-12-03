// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Usage;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Monitoring;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>The administrator's choice (stored in the management database). Absent: on, the default.</summary>
public sealed record UsageStatisticsSettings
{
    public bool Enabled { get; init; } = true;
    /// <summary>"Include feature usage": reports carry the feature section (schema 2). Absent: on, the default while statistics are on.</summary>
    public bool FeatureUsage { get; init; } = true;
    /// <summary>
    /// The plugins whose "Share this plugin's usage statistics" switch is off (plugin ids, ordinal order). Absent or empty: every plugin follows
    /// the settings above, the default. An excluded plugin's meters are neither recorded nor reported.
    /// </summary>
    public IReadOnlyList<string> ExcludedPlugins { get; init; } = [];
    public DateTimeOffset? ChangedAt { get; init; }
    public string? ChangedBy { get; init; }
}

/// <summary>Bookkeeping of the collector and sender (stored in the management database; secrets encrypted with Data Protection).</summary>
public sealed record UsageStatisticsState
{
    /// <summary>The first hour that is not sealed yet; null: collection starts with the current hour.</summary>
    public DateTimeOffset? NextHour { get; init; }
    public DateTimeOffset? CollectingSince { get; init; }
    public long NextSequence { get; init; } = 1;
    /// <summary>The previous hash of the oldest stored bucket (genesis, or the hash of the last pruned bucket).</summary>
    public string Anchor { get; init; } = UsageHashChain.Genesis;
    /// <summary>The MAC key of the chain, protected.</summary>
    public string? ProtectedChainKey { get; init; }
    public string? InstallationId { get; init; }
    public string? ProtectedSecret { get; init; }
    /// <summary>The receiver the installation id belongs to (another receiver means a new registration).</summary>
    public string? RegisteredEndpoint { get; init; }
    public DateTimeOffset? LastAttemptAt { get; init; }
    public DateTimeOffset? LastSuccessAt { get; init; }
    public string? LastResult { get; init; }
    public string? LastBatchId { get; init; }
    public int LastBatchBuckets { get; init; }
    public int ConsecutiveFailures { get; init; }
    public DateTimeOffset? NextAttemptAt { get; init; }
    /// <summary>Start of the current feature usage period (the end of the previous one).</summary>
    public DateTimeOffset? FeaturesSince { get; init; }
    /// <summary>The batch whose report carries <see cref="PendingFeatures"/> (a retry sends exactly the same section).</summary>
    public string? PendingFeaturesBatchId { get; init; }
    /// <summary>The feature section taken for <see cref="PendingFeaturesBatchId"/> and not yet acknowledged.</summary>
    public UsageFeatures? PendingFeatures { get; init; }
    /// <summary>The receiver refused schema 2: reports are sent as schema 1 (without feature usage) until then.</summary>
    public DateTimeOffset? FeaturesRefusedUntil { get; init; }
}

/// <summary>Results of the last send (<see cref="UsageStatisticsState.LastResult"/>).</summary>
public static class UsageSendResults
{
    public const string Sent = "sent";
    public const string NothingToSend = "nothing-to-send";
    public const string Disabled = "disabled";
    public const string NoEndpoint = "no-endpoint";
    public const string ChainBroken = "chain-broken";
    public const string RegistrationFailed = "registration-failed";
    public const string Unauthorized = "unauthorized";
    public const string Rejected = "rejected";
    public const string Failed = "failed";
}

/// <summary>What the administration page and the API show.</summary>
public sealed record UsageStatisticsStatus
{
    public bool Enabled { get; init; }
    /// <summary>A receiver is configured: reports are sent once a day.</summary>
    public bool EndpointConfigured { get; init; }
    /// <summary>The receiver's host name (never a path or a token).</summary>
    public string? EndpointHost { get; init; }
    /// <summary>configuration, built-in, off, development-build, placeholder or invalid.</summary>
    public required string EndpointSource { get; init; }
    public bool Registered { get; init; }
    public string? InstallationId { get; init; }
    public DateTimeOffset? CollectingSince { get; init; }
    public int PendingBuckets { get; init; }
    public int SentBuckets { get; init; }
    public DateTimeOffset? OldestPendingHour { get; init; }
    public bool ChainVerified { get; init; }
    public long? ChainBrokenAtSequence { get; init; }
    public DateTimeOffset? LastAttemptAt { get; init; }
    public DateTimeOffset? LastSuccessAt { get; init; }
    public string? LastResult { get; init; }
    public string? LastBatchId { get; init; }
    public int LastBatchBuckets { get; init; }
    public DateTimeOffset? NextAttemptAt { get; init; }
    public int RetentionDays { get; init; }
    /// <summary>"Include feature usage" is on (reports carry the feature section while statistics are on).</summary>
    public bool FeatureUsage { get; init; }
    /// <summary>Start of the feature usage period of the next report (null while statistics or feature usage are off).</summary>
    public DateTimeOffset? FeatureUsageSince { get; init; }
    /// <summary>The receiver does not accept feature usage yet: reports are sent without it until this time.</summary>
    public DateTimeOffset? FeatureUsageRefusedUntil { get; init; }
}

/// <summary>Where a change of the usage statistics came from (recorded in the audit details).</summary>
public static class UsageAuditChannels
{
    /// <summary>The administration page.</summary>
    public const string Ui = "ui";
    /// <summary>The HTTP API (<c>/api/v1/admin/usage-statistics</c>).</summary>
    public const string Api = "api";
    /// <summary>The first-run setup.</summary>
    public const string Setup = "setup";
    /// <summary>ContextIndex itself (the daily send, retention, registration).</summary>
    public const string System = "system";
    /// <summary>The send triggered when connectivity returned (a ContextIndex Cloud contact after being offline).</summary>
    public const string Reconnect = "reconnect";
}

/// <summary>"Send now" or a send of the background service could not run.</summary>
public sealed class UsageStatisticsUnavailableException(string code, string message) : InvalidOperationException(message)
{
    /// <summary><c>usage-statistics-disabled</c> or <c>usage-statistics-no-endpoint</c>.</summary>
    public string Code { get; } = code;
}

/// <summary>
/// Anonymous usage statistics: collects counters of closed hours locally (<see cref="UsageSourceReader"/>, hash-chained buckets), sends all
/// unsent buckets once a day as one report per batch (signed, idempotent batch ids, retried with back-off), marks what was sent and prunes
/// it after the retention. Disabling stops collection and sending at once. Nothing is sent while no receiver is configured.
/// </summary>
public sealed class UsageStatisticsService(IServiceScopeFactory scopes, ContextIndexOptions options, DataPaths paths, UsageReceiverClient receiver,
    FeatureUsageCounters featureCounters, FeatureUsageStore featureStore, TimeProvider time, ILogger<UsageStatisticsService> logger,
    IDataProtectionProvider? dataProtection = null, PluginUsageSharing? pluginSharing = null)
{
    internal const string SettingsKey = "usage-statistics";
    internal const string StateKey = "usage-statistics.state";
    private const string ProtectorPurpose = "ContextIndex.UsageStatistics.v1";
    /// <summary>An hour is sealed this long after it ended (the request analytics flush every 30 seconds).</summary>
    public static readonly TimeSpan SealDelay = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan SendInterval = TimeSpan.FromHours(24);
    /// <summary>After a receiver refused schema 2, reports are sent as schema 1 this long before schema 2 is tried again.</summary>
    public static readonly TimeSpan FeatureRetryAfter = TimeSpan.FromDays(7);
    /// <summary>The number of sent reports kept locally (exact body and answer; "Last sent report" on the page). Older ones are deleted.</summary>
    public const int SentReportHistory = 10;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Lazy<IDataProtector> protector = new(() =>
        (dataProtection ?? DatabaseBootstrap.CreateProtectionProvider(paths, options.DataProtection)).CreateProtector(ProtectorPurpose));

    /// <summary>The build whose channel decides whether the built-in receiver is used (replaceable by tests).</summary>
    internal ProductBuild Build { get; set; } = ProductInfo.Current;

    /// <summary>The clock of the hourly buckets and the send schedule (tests move it forward).</summary>
    internal TimeProvider Clock { get; set; } = time;

    public UsageStatisticsOptions Options => options.UsageStatistics;

    /// <summary>The receiver of this build (null: nothing is sent).</summary>
    public Uri? Endpoint => UsageStatisticsOptions.ResolveEndpoint(options.UsageStatistics, Build, out _);

    /// <summary>The stored settings (defaults when none or unreadable), read with the caller's own database context.</summary>
    internal static async Task<UsageStatisticsSettings> ReadSettingsAsync(ContextIndexDbContext db, CancellationToken cancellationToken)
    {
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == SettingsKey, cancellationToken);
        if (row is null) return new UsageStatisticsSettings();
        try
        {
            return JsonSerializer.Deserialize<UsageStatisticsSettings>(row.Value, Json) ?? new UsageStatisticsSettings();
        }
        catch (JsonException)
        {
            return new UsageStatisticsSettings();
        }
    }

    public async Task<UsageStatisticsSettings> GetSettingsAsync(CancellationToken cancellationToken) =>
        await ReadAsync<UsageStatisticsSettings>(SettingsKey, cancellationToken) ?? new UsageStatisticsSettings();

    /// <inheritdoc cref="SetEnabledAsync(bool, string, string?, string, CancellationToken)"/>
    public Task<UsageStatisticsStatus> SetEnabledAsync(bool enabled, string actor, string? actorId, CancellationToken cancellationToken) =>
        SetEnabledAsync(enabled, actor, actorId, UsageAuditChannels.System, cancellationToken);

    /// <summary>
    /// Turns collection and sending on or off (audited with the old and new value and the channel). Off takes effect at once and discards
    /// the feature usage counts; on starts collecting with the current hour.
    /// </summary>
    public async Task<UsageStatisticsStatus> SetEnabledAsync(bool enabled, string actor, string? actorId, string channel, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var now = Clock.GetUtcNow();
            var settings = await GetSettingsAsync(cancellationToken);
            await WriteAsync(SettingsKey, settings with { Enabled = enabled, ChangedAt = now, ChangedBy = actor }, actor, cancellationToken);
            var features = enabled && settings.FeatureUsage;
            var discarded = enabled ? 0 : await DiscardFeaturesAsync(cancellationToken);
            featureCounters.Enabled = features;
            var state = await GetStateAsync(cancellationToken);
            // A pause is never filled in later: re-enabling starts with the hour in which it happens.
            await WriteAsync(StateKey, state with
            {
                NextHour = enabled ? Hour(now) : null, CollectingSince = enabled ? now : null,
                NextAttemptAt = enabled ? state.NextAttemptAt : null,
                FeaturesSince = features ? now : null,
                PendingFeaturesBatchId = enabled ? state.PendingFeaturesBatchId : null, PendingFeatures = enabled ? state.PendingFeatures : null,
            }, actor, cancellationToken);
            await AuditAsync(actor, actorId, enabled ? "usage-statistics.enabled" : "usage-statistics.disabled",
                Describe(channel, $"Enabled: {Bool(settings.Enabled)} → {Bool(enabled)}", discarded > 0 ? $"feature usage counts discarded: {discarded} keys" : null),
                true, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
        return await GetStatusAsync(cancellationToken);
    }

    /// <inheritdoc cref="SetFeatureUsageAsync(bool, string, string?, string, CancellationToken)"/>
    public Task<UsageStatisticsStatus> SetFeatureUsageAsync(bool include, string actor, string? actorId, CancellationToken cancellationToken) =>
        SetFeatureUsageAsync(include, actor, actorId, UsageAuditChannels.System, cancellationToken);

    /// <summary>
    /// "Include feature usage" on or off (audited with the old and new value and the channel). Off discards the feature counts at once
    /// (stored and in memory) and the next reports are schema 1; on starts a new counting period.
    /// </summary>
    public async Task<UsageStatisticsStatus> SetFeatureUsageAsync(bool include, string actor, string? actorId, string channel, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var now = Clock.GetUtcNow();
            var settings = await GetSettingsAsync(cancellationToken);
            await WriteAsync(SettingsKey, settings with { FeatureUsage = include, ChangedAt = now, ChangedBy = actor }, actor, cancellationToken);
            var discarded = include ? 0 : await DiscardFeaturesAsync(cancellationToken);
            featureCounters.Enabled = settings.Enabled && include;
            var state = await GetStateAsync(cancellationToken);
            await WriteAsync(StateKey, include
                ? state with { FeaturesSince = settings.Enabled ? state.FeaturesSince ?? now : null }
                : state with { FeaturesSince = null, PendingFeaturesBatchId = null, PendingFeatures = null }, actor, cancellationToken);
            await AuditAsync(actor, actorId, include ? "usage-statistics.feature-usage-enabled" : "usage-statistics.feature-usage-disabled",
                Describe(channel, $"FeatureUsage: {Bool(settings.FeatureUsage)} → {Bool(include)}", discarded > 0 ? $"feature usage counts discarded: {discarded} keys" : null),
                true, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
        return await GetStatusAsync(cancellationToken);
    }

    /// <summary>The ids of the plugins that are excluded from the usage statistics (their switch "Share this plugin's usage statistics" is off).</summary>
    public async Task<IReadOnlyList<string>> GetExcludedPluginsAsync(CancellationToken cancellationToken)
    {
        var excluded = (await GetSettingsAsync(cancellationToken)).ExcludedPlugins;
        pluginSharing?.Update(excluded);
        return excluded;
    }

    /// <inheritdoc cref="SetPluginSharingAsync(string, bool, string, string?, string, CancellationToken)"/>
    public Task<bool> SetPluginSharingAsync(string pluginId, bool share, string actor, string? actorId, CancellationToken cancellationToken) =>
        SetPluginSharingAsync(pluginId, share, actor, actorId, UsageAuditChannels.System, cancellationToken);

    /// <summary>
    /// "Share this plugin's usage statistics" of one plugin (audited with the plugin id, the old and the new value and the channel). A plugin
    /// follows the global settings until it is switched off here; off takes effect at once: its meters stop, and the ones already counted
    /// (stored, in memory and in a report that is waiting to be delivered) are discarded. On follows the global settings again. Returns whether
    /// the choice changed.
    /// </summary>
    public async Task<bool> SetPluginSharingAsync(string pluginId, bool share, string actor, string? actorId, string channel, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var settings = await GetSettingsAsync(cancellationToken);
            var before = !settings.ExcludedPlugins.Contains(pluginId, StringComparer.Ordinal);
            var excluded = settings.ExcludedPlugins.Where(id => !string.Equals(id, pluginId, StringComparison.Ordinal));
            if (!share) excluded = excluded.Append(pluginId);
            var list = excluded.Order(StringComparer.Ordinal).ToList();
            await WriteAsync(SettingsKey, settings with { ExcludedPlugins = list, ChangedAt = Clock.GetUtcNow(), ChangedBy = actor }, actor, cancellationToken);
            pluginSharing?.Update(list);
            var discarded = share ? 0 : await DiscardPluginCountsAsync(pluginId, cancellationToken);
            if (before != share) featureCounters.Count(FeatureUsageKeys.Feature, share ? "plugins.usage-sharing.enabled" : "plugins.usage-sharing.disabled");
            await AuditAsync(actor, actorId, share ? "usage-statistics.plugin-usage-enabled" : "usage-statistics.plugin-usage-disabled",
                Describe(channel, $"Share usage statistics: {Bool(before)} → {Bool(share)}", discarded > 0 ? $"feature usage counts discarded: {discarded} keys" : null),
                true, cancellationToken, pluginId);
            return before != share;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Deletes the feature counts of a first-party plugin's meters (stored, in memory and in the section of a report that waits for its
    /// delivery); returns the number of keys. Nothing to delete for other plugins: their meters are only part of the third-party totals.
    /// </summary>
    private async Task<int> DiscardPluginCountsAsync(string pluginId, CancellationToken cancellationToken)
    {
        if (PluginUsageSharing.KeyPrefix(pluginId) is not { } prefix) return 0;
        var matches = (string key) => key.StartsWith(prefix, StringComparison.Ordinal);
        var memory = featureCounters.Drain();
        featureCounters.Restore(memory.Where(c => !matches(c.Key)).ToDictionary(c => c.Key, c => c.Value, StringComparer.Ordinal));
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var stored = (await db.FeatureUsage.AsNoTracking().Select(f => f.Key).ToListAsync(cancellationToken)).Where(matches).ToList();
        if (stored.Count > 0) await db.FeatureUsage.Where(f => stored.Contains(f.Key)).ExecuteDeleteAsync(cancellationToken);
        var discarded = new HashSet<string>(stored, StringComparer.Ordinal);
        discarded.UnionWith(memory.Keys.Where(matches));
        var state = await GetStateAsync(cancellationToken);
        if (state.PendingFeatures is { } pending && pending.Counts.Keys.Where(matches).ToList() is { Count: > 0 } pendingKeys)
        {
            discarded.UnionWith(pendingKeys);
            await WriteAsync(StateKey, state with
            {
                PendingFeatures = pending with { Counts = new SortedDictionary<string, long>(pending.Counts.Where(c => !matches(c.Key)).ToDictionary(c => c.Key, c => c.Value, StringComparer.Ordinal), StringComparer.Ordinal) },
            }, "system", cancellationToken);
        }
        return discarded.Count;
    }

    public async Task<UsageStatisticsStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        var settings = await GetSettingsAsync(cancellationToken);
        var state = await GetStateAsync(cancellationToken);
        var endpoint = UsageStatisticsOptions.ResolveEndpoint(options.UsageStatistics, Build, out var source);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var rows = await db.UsageBuckets.AsNoTracking().OrderBy(b => b.Sequence).ToListAsync(cancellationToken);
        var check = UsageHashChain.Verify(rows, state.Anchor, ChainKey(state, out _));
        var pending = rows.Where(r => r.SentAt == null).ToList();
        return new UsageStatisticsStatus
        {
            Enabled = settings.Enabled,
            EndpointConfigured = endpoint is not null,
            EndpointHost = endpoint?.Host,
            EndpointSource = source,
            Registered = state.InstallationId is not null && endpoint is not null && state.RegisteredEndpoint == endpoint.AbsoluteUri,
            InstallationId = state.InstallationId,
            CollectingSince = settings.Enabled ? state.CollectingSince : null,
            PendingBuckets = pending.Count,
            SentBuckets = rows.Count - pending.Count,
            OldestPendingHour = pending.FirstOrDefault()?.HourStart,
            ChainVerified = check.Verified,
            ChainBrokenAtSequence = check.BrokenAtSequence,
            LastAttemptAt = state.LastAttemptAt,
            LastSuccessAt = state.LastSuccessAt,
            LastResult = state.LastResult,
            LastBatchId = state.LastBatchId,
            LastBatchBuckets = state.LastBatchBuckets,
            NextAttemptAt = settings.Enabled && endpoint is not null ? state.NextAttemptAt : null,
            RetentionDays = options.UsageStatistics.RetentionDays,
            FeatureUsage = settings.FeatureUsage,
            FeatureUsageSince = settings.Enabled && settings.FeatureUsage ? state.FeaturesSince : null,
            FeatureUsageRefusedUntil = settings.Enabled && settings.FeatureUsage && state.FeaturesRefusedUntil > Clock.GetUtcNow() ? state.FeaturesRefusedUntil : null,
        };
    }

    /// <summary>
    /// Seals every closed hour since the last one into a chained bucket (also empty hours: the receiver sees that the installation ran).
    /// Does nothing while disabled. Returns the number of new buckets.
    /// </summary>
    public async Task<int> SealAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            return await SealCoreAsync(cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<int> SealCoreAsync(CancellationToken cancellationToken)
    {
        var settings = await GetSettingsAsync(cancellationToken);
        if (!settings.Enabled) return 0;
        var now = Clock.GetUtcNow();
        var state = await GetStateAsync(cancellationToken);
        if (settings.FeatureUsage && state.FeaturesSince is null)
        {
            // Installations that collected before feature usage existed start their first period now.
            state = state with { FeaturesSince = now };
            await WriteAsync(StateKey, state, "system", cancellationToken);
        }
        var key = ChainKey(state, out var protectedKey);
        if (state.NextHour is not { } next)
        {
            await WriteAsync(StateKey, state with { NextHour = Hour(now), CollectingSince = state.CollectingSince ?? now, ProtectedChainKey = protectedKey }, "system", cancellationToken);
            return 0;
        }
        var end = Hour(now - SealDelay);
        var oldest = Hour(now.AddDays(-Math.Max(1, options.UsageStatistics.UnsentRetentionDays)));
        if (next < oldest) next = oldest;
        var sealedCount = 0;
        while (next < end)
        {
            var to = next.AddHours(Math.Min(72, (end - next).TotalHours));
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var counters = await new UsageSourceReader(db).ReadAsync(next, to, cancellationToken);
            var last = await db.UsageBuckets.AsNoTracking().OrderByDescending(b => b.Sequence).Select(b => new { b.Sequence, b.Hash }).FirstOrDefaultAsync(cancellationToken);
            var previous = last?.Hash ?? state.Anchor;
            var sequence = Math.Max(state.NextSequence, (last?.Sequence ?? 0) + 1);
            for (var hour = next; hour < to; hour = hour.AddHours(1))
            {
                var values = counters.TryGetValue(hour, out var set) ? set.Values : new Dictionary<string, long>();
                var bucket = UsageHashChain.Seal(key, sequence++, hour, previous, values, now);
                db.UsageBuckets.Add(bucket);
                previous = bucket.Hash;
                sealedCount++;
            }
            state = state with { NextHour = to, NextSequence = sequence, ProtectedChainKey = protectedKey };
            Upsert(db, StateKey, state, "system");
            await db.SaveChangesAsync(cancellationToken);
            next = to;
        }
        return sealedCount;
    }

    /// <summary>
    /// Deletes sent buckets older than the retention and unsent buckets older than the unsent retention. Only a prefix of the chain is ever
    /// removed; the anchor becomes the hash of the last removed bucket, so the rest still verifies.
    /// </summary>
    public async Task<int> PruneAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var now = Clock.GetUtcNow();
            var sentBefore = now.AddDays(-Math.Max(1, options.UsageStatistics.RetentionDays));
            var createdBefore = now.AddDays(-Math.Max(1, options.UsageStatistics.UnsentRetentionDays));
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var candidates = await db.UsageBuckets.OrderBy(b => b.Sequence).Take(5000).ToListAsync(cancellationToken);
            var prefix = candidates.TakeWhile(b => (b.SentAt is { } sent && sent < sentBefore) || b.HourStart < createdBefore).ToList();
            if (prefix.Count == 0) return 0;
            var state = await GetStateAsync(cancellationToken);
            db.UsageBuckets.RemoveRange(prefix);
            Upsert(db, StateKey, state with { Anchor = prefix[^1].Hash }, "system");
            await db.SaveChangesAsync(cancellationToken);
            await AuditAsync("system", null, "usage-statistics.pruned",
                Describe(UsageAuditChannels.System, $"{prefix.Count} buckets older than the retention", $"sequence {prefix[0].Sequence}-{prefix[^1].Sequence}"), true,
                cancellationToken);
            return prefix.Count;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc cref="DeleteLocalDataAsync(string, string?, string, CancellationToken)"/>
    public Task DeleteLocalDataAsync(string actor, string? actorId, CancellationToken cancellationToken) =>
        DeleteLocalDataAsync(actor, actorId, UsageAuditChannels.System, cancellationToken);

    /// <summary>
    /// "Delete local statistics": removes every stored bucket (sent or not), the feature usage counts and the history of sent reports and starts a
    /// new chain (audited).
    /// </summary>
    public async Task DeleteLocalDataAsync(string actor, string? actorId, string channel, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var deleted = await db.UsageBuckets.ExecuteDeleteAsync(cancellationToken);
            var history = await db.UsageSentReports.ExecuteDeleteAsync(cancellationToken);
            var discarded = await DiscardFeaturesAsync(cancellationToken);
            var state = await GetStateAsync(cancellationToken);
            var settings = await GetSettingsAsync(cancellationToken);
            var enabled = settings.Enabled;
            var now = Clock.GetUtcNow();
            // The sequence keeps counting (the receiver sees a restart, not replayed history).
            await WriteAsync(StateKey, state with
            {
                Anchor = UsageHashChain.Genesis, NextHour = enabled ? Hour(now) : null, CollectingSince = enabled ? now : null,
                LastBatchId = null, LastBatchBuckets = 0,
                FeaturesSince = enabled && settings.FeatureUsage ? now : null, PendingFeaturesBatchId = null, PendingFeatures = null,
            }, actor, cancellationToken);
            await AuditAsync(actor, actorId, "usage-statistics.deleted",
                Describe(channel, $"{deleted} buckets", $"feature usage counts discarded: {discarded} keys", $"sent reports deleted: {history}"), true, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// The report the next send would transmit first, built from the real stored buckets (closed hours are sealed first while enabled).
    /// Its batch id is the pending batch's id, or null when the next send assigns a new one.
    /// </summary>
    public async Task<UsageReport> PreviewAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            await SealCoreAsync(cancellationToken);
            var state = await GetStateAsync(cancellationToken);
            var settings = await GetSettingsAsync(cancellationToken);
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            await featureStore.FlushAsync(db, cancellationToken);
            var (rows, batchId) = await NextBatchAsync(db, cancellationToken);
            var check = UsageHashChain.Verify(await db.UsageBuckets.AsNoTracking().OrderBy(b => b.Sequence).ToListAsync(cancellationToken), state.Anchor,
                ChainKey(state, out _));
            // The feature section the next send transmits: the one taken for a pending batch, else the counts stored so far.
            UsageFeatures? features = null;
            if (settings.Enabled && settings.FeatureUsage)
            {
                if (batchId is not null) features = state.PendingFeaturesBatchId == batchId ? state.PendingFeatures : null;
                else if (!(state.FeaturesRefusedUntil > Clock.GetUtcNow())) features = await CurrentFeaturesAsync(scope.ServiceProvider, db, state, cancellationToken);
            }
            return await BuildReportAsync(scope.ServiceProvider, rows, batchId, state.InstallationId, check.Verified, features, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>The feature section of the current period: the stored counts until now (nothing is moved).</summary>
    private async Task<UsageFeatures> CurrentFeaturesAsync(IServiceProvider services, ContextIndexDbContext db, UsageStatisticsState state, CancellationToken cancellationToken)
    {
        var now = Clock.GetUtcNow();
        // Meters of plugins whose "Share this plugin's usage statistics" switch is off never reach a report, whatever is still stored.
        var sharing = new PluginUsageSharing();
        sharing.Update((await GetSettingsAsync(cancellationToken)).ExcludedPlugins);
        return new UsageFeatures
        {
            From = Timestamp(state.FeaturesSince ?? state.CollectingSince ?? now),
            To = Timestamp(now),
            Counts = sharing.WithoutExcluded(await FeatureUsageStore.ReadAsync(db, cancellationToken)),
            Settings = await FeatureUsageStore.BuildSettingsAsync(services, db, cancellationToken),
        };
    }

    /// <summary>
    /// Takes the stored feature counts for the report of <paramref name="batchId"/>: they move from the table into the state (so a retry sends
    /// exactly the same section and new counts start the next period).
    /// </summary>
    private async Task<UsageFeatures> TakeFeaturesAsync(IServiceProvider services, ContextIndexDbContext db, string batchId, CancellationToken cancellationToken)
    {
        var state = await GetStateAsync(cancellationToken);
        // A section left from a batch that is no longer pending goes back into the counts.
        if (state.PendingFeatures is { } stale) await FeatureUsageStore.AddAsync(db, stale.Counts, cancellationToken);
        var features = await CurrentFeaturesAsync(services, db, state, cancellationToken);
        await FeatureUsageStore.SubtractAsync(db, features.Counts, cancellationToken);
        await WriteAsync(StateKey, state with { PendingFeaturesBatchId = batchId, PendingFeatures = features, FeaturesSince = Clock.GetUtcNow() }, "system",
            cancellationToken);
        return features;
    }

    /// <summary>The pending feature section was delivered (or refused for good): it is dropped.</summary>
    private async Task ClearPendingFeaturesAsync(string batchId, DateTimeOffset? refusedUntil, CancellationToken cancellationToken)
    {
        var state = await GetStateAsync(cancellationToken);
        if (state.PendingFeaturesBatchId != batchId && refusedUntil is null) return;
        await WriteAsync(StateKey, state with
        {
            PendingFeaturesBatchId = state.PendingFeaturesBatchId == batchId ? null : state.PendingFeaturesBatchId,
            PendingFeatures = state.PendingFeaturesBatchId == batchId ? null : state.PendingFeatures,
            FeaturesRefusedUntil = refusedUntil ?? state.FeaturesRefusedUntil,
        }, "system", cancellationToken);
    }

    /// <summary>Deletes the stored and in-memory feature counts; returns the number of keys that had counts.</summary>
    private async Task<int> DiscardFeaturesAsync(CancellationToken cancellationToken)
    {
        var inMemory = featureCounters.Snapshot().Keys;
        featureCounters.Clear();
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var stored = await db.FeatureUsage.AsNoTracking().Select(f => f.Key).ToListAsync(cancellationToken);
        await FeatureUsageStore.ClearAsync(db, cancellationToken);
        return stored.Union(inMemory, StringComparer.Ordinal).Count();
    }

    private static string Timestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The preview as indented JSON (what "Preview the next report" shows).</summary>
    public async Task<string> PreviewJsonAsync(CancellationToken cancellationToken) => UsageReportJson.Pretty(await PreviewAsync(cancellationToken));

    /// <inheritdoc cref="SendAsync(bool, string, string?, string, CancellationToken)"/>
    public Task<UsageStatisticsStatus> SendAsync(bool manual, string actor, string? actorId, CancellationToken cancellationToken) =>
        SendAsync(manual, actor, actorId, manual ? UsageAuditChannels.Ui : UsageAuditChannels.System, cancellationToken);

    /// <summary>
    /// Sends every unsent bucket (in batches) to the receiver. Every send that reached the receiver is audited (<c>usage-statistics.sent</c> or
    /// <c>usage-statistics.send-failed</c>, by the administrator for "Send now", else by <c>system</c>); background sends are skipped silently
    /// while disabled or without a receiver, "Send now" (<paramref name="manual"/>) throws <see cref="UsageStatisticsUnavailableException"/> instead.
    /// </summary>
    public async Task<UsageStatisticsStatus> SendAsync(bool manual, string actor, string? actorId, string channel, CancellationToken cancellationToken)
    {
        var enabled = (await GetSettingsAsync(cancellationToken)).Enabled;
        var endpoint = Endpoint;
        if (!enabled)
        {
            if (manual) throw new UsageStatisticsUnavailableException("usage-statistics-disabled", "Usage statistics are turned off.");
            return await GetStatusAsync(cancellationToken);
        }
        if (endpoint is null)
        {
            if (manual) throw new UsageStatisticsUnavailableException("usage-statistics-no-endpoint", "No usage statistics receiver is configured (ContextIndex:UsageStatistics:Endpoint).");
            return await GetStatusAsync(cancellationToken);
        }
        await gate.WaitAsync(cancellationToken);
        try
        {
            await SealCoreAsync(cancellationToken);
            var (result, details) = await SendCoreAsync(endpoint, channel, cancellationToken);
            var ok = result is UsageSendResults.Sent or UsageSendResults.NothingToSend;
            // A background send with nothing to send changed nothing; everything else is recorded.
            if (manual || result != UsageSendResults.NothingToSend)
                await AuditAsync(manual ? actor : "system", manual ? actorId : null, ok ? "usage-statistics.sent" : "usage-statistics.send-failed",
                    Describe(channel, "result: " + result, details), ok, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
        return await GetStatusAsync(cancellationToken);
    }

    /// <summary>
    /// Connectivity returned (for example a free-licence renewal reached the ContextIndex Cloud after a month offline): sends the pending
    /// usage statistics now instead of waiting for the next scheduled attempt or the back-off - only when the user enabled usage statistics and
    /// a receiver is configured (nothing is sent otherwise). Never throws; the send is audited like every background send (channel
    /// <see cref="UsageAuditChannels.Reconnect"/>). Returns the send result, or null when nothing was attempted.
    /// </summary>
    public async Task<string?> SendOnReconnectAsync(string reason, CancellationToken cancellationToken)
    {
        try
        {
            if (!(await GetSettingsAsync(cancellationToken)).Enabled || Endpoint is null) return null;
            var state = await GetStateAsync(cancellationToken);
            // Something is due: buckets are waiting (the daily send is not done yet, or it failed while offline).
            var now = Clock.GetUtcNow();
            if (state.ConsecutiveFailures == 0 && state.LastSuccessAt is { } last && now - last < TimeSpan.FromHours(1)) return null;
            logger.LogInformation("Connectivity returned ({Reason}): sending the pending usage statistics now", reason);
            var status = await SendAsync(manual: false, "system", null, UsageAuditChannels.Reconnect + ": " + reason, cancellationToken);
            return status.LastResult;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogInformation(ex, "Sending the usage statistics after the reconnect failed; the next scheduled attempt sends them");
            return UsageSendResults.Failed;
        }
    }

    /// <summary>One send; returns the result and the audit details (batches, buckets, schema, feature counts moved out, fallback).</summary>
    private async Task<(string Result, string? Details)> SendCoreAsync(Uri endpoint, string channel, CancellationToken cancellationToken)
    {
        var notes = new List<string>();
        var now = Clock.GetUtcNow();
        var state = await GetStateAsync(cancellationToken);
        string result;
        var sentBuckets = 0;
        string? lastBatch = state.LastBatchId;
        var success = false;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var check = UsageHashChain.Verify(await db.UsageBuckets.AsNoTracking().OrderBy(b => b.Sequence).ToListAsync(cancellationToken), state.Anchor,
                ChainKey(state, out _));
            if (!check.Verified)
            {
                logger.LogWarning("Usage statistics are not sent: the stored chain is broken at bucket {Sequence} ({Reason})", check.BrokenAtSequence, check.Reason);
                result = UsageSendResults.ChainBroken;
            }
            else if (!await EnsureRegisteredAsync(endpoint, state, cancellationToken))
            {
                result = UsageSendResults.RegistrationFailed;
            }
            else
            {
                state = await GetStateAsync(cancellationToken);
                var settings = await GetSettingsAsync(cancellationToken);
                var secret = protector.Value.Unprotect(state.ProtectedSecret!);
                // Feature usage rides along with the first new report of a send (schema 2), unless it is off or the receiver refused it lately.
                await featureStore.FlushAsync(db, cancellationToken);
                var takeFeatures = settings.FeatureUsage && !(state.FeaturesRefusedUntil > now);
                result = UsageSendResults.NothingToSend;
                success = true;
                for (var i = 0; i < Math.Max(1, options.UsageStatistics.MaxBatchesPerSend); i++)
                {
                    var (rows, batchId) = await NextBatchAsync(db, cancellationToken);
                    if (rows.Count == 0) break;
                    UsageFeatures? features = null;
                    if (batchId is null)
                    {
                        batchId = Guid.NewGuid().ToString("D");
                        foreach (var row in rows) row.BatchId = batchId;
                        await db.SaveChangesAsync(cancellationToken);
                        if (takeFeatures)
                        {
                            features = await TakeFeaturesAsync(scope.ServiceProvider, db, batchId, cancellationToken);
                            takeFeatures = false;
                        }
                    }
                    else if (settings.FeatureUsage && await GetStateAsync(cancellationToken) is { } current && current.PendingFeaturesBatchId == batchId)
                    {
                        features = current.PendingFeatures;
                    }
                    var report = await BuildReportAsync(scope.ServiceProvider, rows, batchId, state.InstallationId, true, features, cancellationToken);
                    var outcome = await TransmitAsync(db, endpoint, state.InstallationId!, secret, report, rows.Count, channel, cancellationToken);
                    lastBatch = batchId;
                    DateTimeOffset? refusedUntil = null;
                    if (features is not null && outcome.Outcome == UsageSendOutcome.Rejected)
                    {
                        // A receiver that knows only schema 1 refuses schema 2 ("invalid-schema"): the same report goes again as schema 1, the
                        // feature counts of this period are dropped, and schema 2 is tried again after FeatureRetryAfter.
                        logger.LogInformation("The usage statistics receiver refused report {BatchId} with feature usage ({Code}); it is sent without", batchId, outcome.Code);
                        outcome = await TransmitAsync(db, endpoint, state.InstallationId!, secret, report with { Schema = UsageReport.BasicSchema, Features = null },
                            rows.Count, channel, cancellationToken);
                        refusedUntil = Clock.GetUtcNow() + FeatureRetryAfter;
                        takeFeatures = false;
                    }
                    ContextIndex.Core.Diagnostics.ProductMetrics.UsageReport(outcome.Outcome == UsageSendOutcome.Accepted);
                    if (outcome.Outcome is UsageSendOutcome.Accepted or UsageSendOutcome.Rejected)
                    {
                        // A definitive rejection is also final: the receiver would refuse the same buckets forever.
                        foreach (var row in rows) row.SentAt = Clock.GetUtcNow();
                        await db.SaveChangesAsync(cancellationToken);
                        await ClearPendingFeaturesAsync(batchId, outcome.Outcome == UsageSendOutcome.Accepted ? refusedUntil : null, cancellationToken);
                        notes.Add($"batch {batchId}: {(outcome.Outcome == UsageSendOutcome.Accepted ? "accepted" : "rejected " + outcome.Code)}, {rows.Count} buckets, schema "
                                  + (features is null || refusedUntil is not null ? UsageReport.BasicSchema : UsageReport.CurrentSchema)
                                  + (features is null ? "" : $", feature usage counts reset: {features.Counts.Count} keys")
                                  + (refusedUntil is null ? "" : ", the receiver refused schema 2: sent as schema 1"));
                        if (outcome.Outcome == UsageSendOutcome.Rejected)
                        {
                            logger.LogWarning("The usage statistics receiver rejected report {BatchId}: {Code}", batchId, outcome.Code);
                            result = UsageSendResults.Rejected + ":" + outcome.Code;
                            success = false;
                            continue;
                        }
                        sentBuckets += rows.Count;
                        if (success) result = UsageSendResults.Sent;
                        continue;
                    }
                    success = false;
                    notes.Add($"batch {batchId}: {outcome.Outcome.ToString().ToLowerInvariant()} {outcome.Code}, {rows.Count} buckets kept");
                    if (outcome.Outcome == UsageSendOutcome.Conflict)
                    {
                        foreach (var row in rows) row.BatchId = null;
                        await db.SaveChangesAsync(cancellationToken);
                        // The buckets get a new batch id: the feature section goes back into the counts and is taken again with it.
                        if (features is not null)
                        {
                            await FeatureUsageStore.AddAsync(db, features.Counts, cancellationToken);
                            await ClearPendingFeaturesAsync(batchId, null, cancellationToken);
                        }
                        result = UsageSendResults.Failed + ":" + outcome.Code;
                    }
                    else if (outcome.Outcome == UsageSendOutcome.Unauthorized)
                    {
                        // Register again with the next attempt (the receiver may have been reset or its key rotated).
                        state = await GetStateAsync(cancellationToken) with { InstallationId = null, ProtectedSecret = null, RegisteredEndpoint = null };
                        await WriteAsync(StateKey, state, "system", cancellationToken);
                        result = UsageSendResults.Unauthorized;
                    }
                    else result = UsageSendResults.Failed + ":" + outcome.Code;
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or CryptographicException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(ex, "Sending usage statistics failed; the buckets stay and are sent later");
            result = UsageSendResults.Failed + ":network";
            success = false;
        }
        state = await GetStateAsync(cancellationToken);
        var failures = success ? 0 : state.ConsecutiveFailures + 1;
        var nextAttempt = success ? now + SendInterval + Jitter(TimeSpan.FromHours(1)) : now + Backoff(failures);
        await WriteAsync(StateKey, state with
        {
            LastAttemptAt = now, LastSuccessAt = success ? now : state.LastSuccessAt, LastResult = result, LastBatchId = lastBatch,
            LastBatchBuckets = sentBuckets > 0 ? sentBuckets : state.LastBatchBuckets, ConsecutiveFailures = failures, NextAttemptAt = nextAttempt,
        }, "system", cancellationToken);
        return (result, notes.Count == 0 ? null : string.Join("; ", notes));
    }

    /// <summary>
    /// Sends one report and records it in the local history of sent reports: the exact body, the time and the receiver's answer (the
    /// history keeps the last <see cref="SentReportHistory"/>; it never leaves this server).
    /// </summary>
    private async Task<UsageSendResult> TransmitAsync(ContextIndexDbContext db, Uri endpoint, string installationId, string secret, UsageReport report, int buckets,
        string channel, CancellationToken cancellationToken)
    {
        var body = UsageReportJson.Serialize(report);
        var sentAt = Clock.GetUtcNow();
        var outcome = await receiver.SendAsync(endpoint, installationId, secret, body, cancellationToken);
        var entry = new UsageSentReport
        {
            SentAt = sentAt, BatchId = report.BatchId ?? "", Schema = report.Schema, Buckets = buckets, Payload = System.Text.Encoding.UTF8.GetString(body),
            PayloadBytes = body.Length, Outcome = UsageSentReportOutcomes.Of(outcome.Outcome), StatusCode = outcome.StatusCode,
            Code = outcome.Code is { } code ? code[..Math.Min(code.Length, UsageSentReport.CodeLength)] : null, Duplicate = outcome.Duplicate,
            Channel = SentChannel(channel),
        };
        try
        {
            db.UsageSentReports.Add(entry);
            await db.SaveChangesAsync(cancellationToken);
            var pruned = await db.UsageSentReports.OrderByDescending(r => r.SentAt).ThenByDescending(r => r.Id).Skip(SentReportHistory).Select(r => r.Id)
                .ToListAsync(cancellationToken);
            if (pruned.Count > 0) await db.UsageSentReports.Where(r => pruned.Contains(r.Id)).ExecuteDeleteAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            // The history is a convenience: a failure to record it never changes what was sent.
            logger.LogWarning(ex, "Could not record the sent usage statistics report {BatchId}", report.BatchId);
        }
        finally
        {
            // Never tracked beyond this call: a failed insert must not be retried by the send's next SaveChanges (the buckets' SentAt).
            db.Entry(entry).State = EntityState.Detached;
        }
        return outcome;
    }

    /// <summary>The channel of a send as stored in the history: ui, api, setup, system or reconnect (the reconnect reason is dropped).</summary>
    internal static string SentChannel(string channel)
    {
        var colon = channel.IndexOf(':');
        var name = (colon < 0 ? channel : channel[..colon]).Trim();
        return name is UsageAuditChannels.Ui or UsageAuditChannels.Api or UsageAuditChannels.Setup or UsageAuditChannels.Reconnect ? name : UsageAuditChannels.System;
    }

    /// <summary>The last sent reports, newest first (at most <see cref="SentReportHistory"/>; without their payload).</summary>
    public async Task<IReadOnlyList<UsageSentReportSummary>> ListSentReportsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var rows = await db.UsageSentReports.AsNoTracking().OrderByDescending(r => r.SentAt).ThenByDescending(r => r.Id).Take(SentReportHistory)
            .ToListAsync(cancellationToken);
        return rows.Select(UsageSentReportSummary.From).ToList();
    }

    /// <summary>One sent report with its exact payload; <paramref name="id"/> null: the last one. Null when there is none.</summary>
    public async Task<UsageSentReportDetail?> GetSentReportAsync(long? id, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var query = db.UsageSentReports.AsNoTracking();
        var row = id is { } wanted
            ? await query.FirstOrDefaultAsync(r => r.Id == wanted, cancellationToken)
            : await query.OrderByDescending(r => r.SentAt).ThenByDescending(r => r.Id).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : UsageSentReportDetail.From(row);
    }

    /// <summary>Retry delay after <paramref name="failures"/> failed attempts: 15 min doubling to 12 h, with up to 25 % jitter.</summary>
    public static TimeSpan Backoff(int failures)
    {
        var minutes = Math.Min(12 * 60, 15 * Math.Pow(2, Math.Clamp(failures - 1, 0, 10)));
        var delay = TimeSpan.FromMinutes(minutes);
        return delay + Jitter(delay / 4);
    }

    internal static TimeSpan Jitter(TimeSpan max) => TimeSpan.FromSeconds(RandomNumberGenerator.GetInt32(0, Math.Max(1, (int)max.TotalSeconds)));

    /// <summary>When the background service should send next (first time: a random delay after start, so installations do not send together).</summary>
    public async Task<DateTimeOffset?> EnsureScheduleAsync(CancellationToken cancellationToken)
    {
        var state = await GetStateAsync(cancellationToken);
        if (state.NextAttemptAt is { } next) return next;
        var first = Clock.GetUtcNow() + TimeSpan.FromMinutes(5) + Jitter(TimeSpan.FromMinutes(25));
        await WriteAsync(StateKey, state with { NextAttemptAt = first }, "system", cancellationToken);
        return first;
    }

    private async Task<bool> EnsureRegisteredAsync(Uri endpoint, UsageStatisticsState state, CancellationToken cancellationToken)
    {
        if (state.InstallationId is not null && state.ProtectedSecret is not null && state.RegisteredEndpoint == endpoint.AbsoluteUri) return true;
        var registration = await receiver.RegisterAsync(endpoint, ProductInfo.Current.Version.Split('+')[0], cancellationToken);
        if (registration is not { } issued)
        {
            await AuditAsync("system", null, "usage-statistics.registration-failed", Describe(UsageAuditChannels.System, "receiver: " + endpoint.Host), false,
                cancellationToken);
            return false;
        }
        await WriteAsync(StateKey, state with
        {
            InstallationId = issued.InstallationId, ProtectedSecret = protector.Value.Protect(issued.Secret), RegisteredEndpoint = endpoint.AbsoluteUri,
        }, "system", cancellationToken);
        await AuditAsync("system", null, "usage-statistics.registered",
            Describe(UsageAuditChannels.System, "receiver: " + endpoint.Host, $"InstallationId: {state.InstallationId ?? "(none)"} → {issued.InstallationId}"), true,
            cancellationToken);
        return true;
    }

    /// <summary>The buckets of the next report: a batch that was attempted but not acknowledged (same id again), else the oldest unsent ones.</summary>
    private async Task<(List<UsageBucket> Rows, string? BatchId)> NextBatchAsync(ContextIndexDbContext db, CancellationToken cancellationToken)
    {
        var pendingBatch = await db.UsageBuckets.Where(b => b.SentAt == null && b.BatchId != null).OrderBy(b => b.Sequence)
            .Select(b => b.BatchId).FirstOrDefaultAsync(cancellationToken);
        if (pendingBatch is not null)
            return (await db.UsageBuckets.Where(b => b.BatchId == pendingBatch && b.SentAt == null).OrderBy(b => b.Sequence).ToListAsync(cancellationToken), pendingBatch);
        var take = Math.Clamp(options.UsageStatistics.MaxBucketsPerBatch, 1, 400);
        var rows = await db.UsageBuckets.Where(b => b.SentAt == null && b.BatchId == null).OrderBy(b => b.Sequence).Take(take).ToListAsync(cancellationToken);
        // Keep the body small: a backlog with many counters per hour is split into more reports.
        while (rows.Count > 1 && rows.Sum(r => r.Counters.Length + 300) > UsageStatisticsOptions.MaxBodyBytes) rows = rows.Take(rows.Count / 2).ToList();
        return (rows, null);
    }

    private static async Task<UsageReport> BuildReportAsync(IServiceProvider services, IReadOnlyList<UsageBucket> rows, string? batchId, string? installationId,
        bool verified, UsageFeatures? features, CancellationToken cancellationToken)
    {
        var (installation, state) = await ActivatorUtilities.CreateInstance<UsageSnapshotBuilder>(services).BuildAsync(cancellationToken);
        return new UsageReport
        {
            Schema = features is null ? UsageReport.BasicSchema : UsageReport.CurrentSchema,
            Features = features,
            BatchId = batchId,
            InstallationId = installationId,
            CreatedAt = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture),
            Installation = installation,
            State = state,
            Buckets = rows.Select(r => new UsageReportBucket
            {
                Sequence = r.Sequence, Hour = UsageHashChain.HourText(r.HourStart), PreviousHash = r.PreviousHash, Hash = r.Hash,
                Counters = UsageHashChain.ParseCounters(r.Counters),
            }).ToList(),
            Chain = new UsageChainInfo { Verified = verified },
        };
    }

    private byte[] ChainKey(UsageStatisticsState state, out string protectedKey)
    {
        if (state.ProtectedChainKey is { } stored)
        {
            try
            {
                protectedKey = stored;
                return Convert.FromBase64String(protector.Value.Unprotect(stored));
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                // A lost key ring: every stored bucket fails verification (shown as a broken chain); new buckets use a new key.
                logger.LogWarning("The usage statistics chain key cannot be decrypted; a new key is used");
            }
        }
        var key = RandomNumberGenerator.GetBytes(32);
        protectedKey = protector.Value.Protect(Convert.ToBase64String(key));
        return key;
    }

    private static DateTimeOffset Hour(DateTimeOffset value) => Resolution.Floor(value, Resolution.Hour);

    private async Task<UsageStatisticsState> GetStateAsync(CancellationToken cancellationToken) =>
        await ReadAsync<UsageStatisticsState>(StateKey, cancellationToken) ?? new UsageStatisticsState();

    private async Task<T?> ReadAsync<T>(string key, CancellationToken cancellationToken) where T : class
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (row is null) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(row.Value, Json);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Ignoring unreadable usage statistics data {Key}", key);
            return null;
        }
    }

    private async Task WriteAsync<T>(string key, T value, string actor, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        Upsert(db, key, value, actor);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static void Upsert<T>(ContextIndexDbContext db, string key, T value, string actor)
    {
        var json = JsonSerializer.Serialize(value, Json);
        var row = db.Settings.Local.FirstOrDefault(s => s.Key == key) ?? db.Settings.FirstOrDefault(s => s.Key == key);
        if (row is null) db.Settings.Add(new SettingEntry { Key = key, Value = json, UpdatedBy = actor });
        else
        {
            row.Value = json;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            row.UpdatedBy = actor;
        }
    }

    /// <summary>"channel: x; part; part" (the audit details of every usage statistics event).</summary>
    internal static string Describe(string channel, params string?[] parts) =>
        string.Join("; ", new[] { "channel: " + channel }.Concat(parts.Where(p => !string.IsNullOrEmpty(p)))!);

    private static string Bool(bool value) => value ? "true" : "false";

    private async Task AuditAsync(string actor, string? actorId, string action, string? details, bool success, CancellationToken cancellationToken,
        string target = "usage-statistics")
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = actor, ActorId = actorId, Action = action, Target = target, Details = details, Success = success,
                }, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not audit {Action}", action);
        }
    }
}
