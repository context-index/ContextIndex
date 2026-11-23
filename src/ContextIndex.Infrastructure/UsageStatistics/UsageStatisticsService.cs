using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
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
    TimeProvider time, ILogger<UsageStatisticsService> logger)
{
    internal const string SettingsKey = "usage-statistics";
    internal const string StateKey = "usage-statistics.state";
    private const string ProtectorPurpose = "ContextIndex.UsageStatistics.v1";
    /// <summary>An hour is sealed this long after it ended (the request analytics flush every 30 seconds).</summary>
    public static readonly TimeSpan SealDelay = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan SendInterval = TimeSpan.FromHours(24);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Lazy<IDataProtector> protector = new(() =>
        DatabaseBootstrap.CreateProtectionProvider(paths, options.DataProtection).CreateProtector(ProtectorPurpose));

    /// <summary>The build whose channel decides whether the built-in receiver is used (replaceable by tests).</summary>
    internal ProductBuild Build { get; set; } = ProductInfo.Current;

    /// <summary>The clock of the hourly buckets and the send schedule (tests move it forward).</summary>
    internal TimeProvider Clock { get; set; } = time;

    public UsageStatisticsOptions Options => options.UsageStatistics;

    /// <summary>The receiver of this build (null: nothing is sent).</summary>
    public Uri? Endpoint => UsageStatisticsOptions.ResolveEndpoint(options.UsageStatistics, Build, out _);

    public async Task<UsageStatisticsSettings> GetSettingsAsync(CancellationToken cancellationToken) =>
        await ReadAsync<UsageStatisticsSettings>(SettingsKey, cancellationToken) ?? new UsageStatisticsSettings();

    /// <summary>Turns collection and sending on or off (audited). Off takes effect at once; on starts collecting with the current hour.</summary>
    public async Task<UsageStatisticsStatus> SetEnabledAsync(bool enabled, string actor, string? actorId, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var now = Clock.GetUtcNow();
            await WriteAsync(SettingsKey, new UsageStatisticsSettings { Enabled = enabled, ChangedAt = now, ChangedBy = actor }, actor, cancellationToken);
            var state = await GetStateAsync(cancellationToken);
            // A pause is never filled in later: re-enabling starts with the hour in which it happens.
            await WriteAsync(StateKey, state with
            {
                NextHour = enabled ? Hour(now) : null, CollectingSince = enabled ? now : null,
                NextAttemptAt = enabled ? state.NextAttemptAt : null,
            }, actor, cancellationToken);
            await AuditAsync(actor, actorId, enabled ? "usage-statistics.enabled" : "usage-statistics.disabled", null, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
        return await GetStatusAsync(cancellationToken);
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
        if (!(await GetSettingsAsync(cancellationToken)).Enabled) return 0;
        var now = Clock.GetUtcNow();
        var state = await GetStateAsync(cancellationToken);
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
            return prefix.Count;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>"Delete local statistics": removes every stored bucket (sent or not) and starts a new chain (audited).</summary>
    public async Task DeleteLocalDataAsync(string actor, string? actorId, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var deleted = await db.UsageBuckets.ExecuteDeleteAsync(cancellationToken);
            var state = await GetStateAsync(cancellationToken);
            var enabled = (await GetSettingsAsync(cancellationToken)).Enabled;
            var now = Clock.GetUtcNow();
            // The sequence keeps counting (the receiver sees a restart, not replayed history).
            await WriteAsync(StateKey, state with
            {
                Anchor = UsageHashChain.Genesis, NextHour = enabled ? Hour(now) : null, CollectingSince = enabled ? now : null,
                LastBatchId = null, LastBatchBuckets = 0,
            }, actor, cancellationToken);
            await AuditAsync(actor, actorId, "usage-statistics.deleted", $"{deleted} buckets", cancellationToken);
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
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var (rows, batchId) = await NextBatchAsync(db, cancellationToken);
            var check = UsageHashChain.Verify(await db.UsageBuckets.AsNoTracking().OrderBy(b => b.Sequence).ToListAsync(cancellationToken), state.Anchor,
                ChainKey(state, out _));
            return await BuildReportAsync(scope.ServiceProvider, rows, batchId, state.InstallationId, check.Verified, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>The preview as indented JSON (what "Preview the next report" shows).</summary>
    public async Task<string> PreviewJsonAsync(CancellationToken cancellationToken) => UsageReportJson.Pretty(await PreviewAsync(cancellationToken));

    /// <summary>
    /// Sends every unsent bucket (in batches) to the receiver. Background sends are skipped silently while disabled or without a
    /// receiver; "Send now" (<paramref name="manual"/>) throws <see cref="UsageStatisticsUnavailableException"/> instead.
    /// </summary>
    public async Task<UsageStatisticsStatus> SendAsync(bool manual, string actor, string? actorId, CancellationToken cancellationToken)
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
            var result = await SendCoreAsync(endpoint, cancellationToken);
            if (manual) await AuditAsync(actor, actorId, "usage-statistics.sent", result, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
        return await GetStatusAsync(cancellationToken);
    }

    private async Task<string> SendCoreAsync(Uri endpoint, CancellationToken cancellationToken)
    {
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
                var secret = protector.Value.Unprotect(state.ProtectedSecret!);
                result = UsageSendResults.NothingToSend;
                success = true;
                for (var i = 0; i < Math.Max(1, options.UsageStatistics.MaxBatchesPerSend); i++)
                {
                    var (rows, batchId) = await NextBatchAsync(db, cancellationToken);
                    if (rows.Count == 0) break;
                    if (batchId is null)
                    {
                        batchId = Guid.NewGuid().ToString("D");
                        foreach (var row in rows) row.BatchId = batchId;
                        await db.SaveChangesAsync(cancellationToken);
                    }
                    var report = await BuildReportAsync(scope.ServiceProvider, rows, batchId, state.InstallationId, true, cancellationToken);
                    var body = UsageReportJson.Serialize(report);
                    var outcome = await receiver.SendAsync(endpoint, state.InstallationId!, secret, body, cancellationToken);
                    ContextIndex.Core.Diagnostics.ProductMetrics.UsageReport(outcome.Outcome == UsageSendOutcome.Accepted);
                    lastBatch = batchId;
                    if (outcome.Outcome is UsageSendOutcome.Accepted or UsageSendOutcome.Rejected)
                    {
                        // A definitive rejection is also final: the receiver would refuse the same buckets forever.
                        foreach (var row in rows) row.SentAt = Clock.GetUtcNow();
                        await db.SaveChangesAsync(cancellationToken);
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
                    if (outcome.Outcome == UsageSendOutcome.Conflict)
                    {
                        foreach (var row in rows) row.BatchId = null;
                        await db.SaveChangesAsync(cancellationToken);
                        result = UsageSendResults.Failed + ":" + outcome.Code;
                    }
                    else if (outcome.Outcome == UsageSendOutcome.Unauthorized)
                    {
                        // Register again with the next attempt (the receiver may have been reset or its key rotated).
                        state = state with { InstallationId = null, ProtectedSecret = null, RegisteredEndpoint = null };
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
        return result;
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
        if (registration is not { } issued) return false;
        await WriteAsync(StateKey, state with
        {
            InstallationId = issued.InstallationId, ProtectedSecret = protector.Value.Protect(issued.Secret), RegisteredEndpoint = endpoint.AbsoluteUri,
        }, "system", cancellationToken);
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
        bool verified, CancellationToken cancellationToken)
    {
        var (installation, state) = await ActivatorUtilities.CreateInstance<UsageSnapshotBuilder>(services).BuildAsync(cancellationToken);
        return new UsageReport
        {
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

    private async Task AuditAsync(string actor, string? actorId, string action, string? details, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
                await audit.WriteAsync(new AuditEvent { Actor = actor, ActorId = actorId, Action = action, Target = "usage-statistics", Details = details }, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not audit {Action}", action);
        }
    }
}
