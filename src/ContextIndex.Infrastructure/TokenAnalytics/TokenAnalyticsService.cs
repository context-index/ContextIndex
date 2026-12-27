// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.TokenAnalytics;

/// <summary>The period and filters of a token analytics summary or export.</summary>
public sealed record TokenAnalyticsQuery
{
    /// <summary>7d, 30d (default), 90d, 365d (1y) or all (since the oldest day with data); ignored when <see cref="From"/> and <see cref="To"/> are given.</summary>
    public string? Range { get; init; }
    /// <summary>Custom period (UTC days, both inclusive): both or neither.</summary>
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public string? ProjectId { get; init; }
    /// <summary>One user (administrators only; everyone else always sees their own usage).</summary>
    public string? UserId { get; init; }
    /// <summary>One of <see cref="TokenClientKinds"/>.</summary>
    public string? ClientKind { get; init; }
    public string? ClientId { get; init; }
    /// <summary>ui, api, mcp or chat.</summary>
    public string? Channel { get; init; }
    /// <summary>Only the caller's own usage, also for administrators.</summary>
    public bool OwnOnly { get; init; }
}

/// <summary>Totals of a set of measured calls (counts only).</summary>
/// <param name="NaiveCalls">Calls with an estimate of the tokens without the index.</param>
/// <param name="NaiveReturnedTokens">The returned tokens of those calls.</param>
/// <param name="EstimatedCalls">Calls whose returned tokens are an estimate (characters / 4) rather than a tokenizer count.</param>
public sealed record TokenAnalyticsTotals(long Calls, long ReturnedTokens, long NaiveTokens, long NaiveCalls, long NaiveReturnedTokens, long Results, long DurationMs,
    long EstimatedCalls, long NaiveCountedTokens = 0)
{
    public static readonly TokenAnalyticsTotals Empty = new(0, 0, 0, 0, 0, 0, 0, 0);

    /// <summary>Tokens the index saved on the calls that have an estimate (never negative).</summary>
    public long SavedTokens => Math.Max(0, NaiveTokens - NaiveReturnedTokens);

    /// <summary>The share of the estimated tokens a client did not have to read (0-100), or null without an estimate.</summary>
    public double? SavedPercent => NaiveTokens > 0 ? Math.Round(100.0 * SavedTokens / NaiveTokens, 1) : null;

    internal TokenAnalyticsTotals Add(TokenAnalyticsTotals other) => new(Calls + other.Calls, ReturnedTokens + other.ReturnedTokens, NaiveTokens + other.NaiveTokens,
        NaiveCalls + other.NaiveCalls, NaiveReturnedTokens + other.NaiveReturnedTokens, Results + other.Results, DurationMs + other.DurationMs, EstimatedCalls + other.EstimatedCalls,
        NaiveCountedTokens + other.NaiveCountedTokens);
}

public sealed record TokenAnalyticsDay(DateOnly Day, long Calls, long ReturnedTokens, long NaiveTokens, long SavedTokens);

public sealed record TokenAnalyticsChannelTotals(string Channel, TokenAnalyticsTotals Totals);

/// <summary>The free summary: totals, tokens per day and per channel of a period. The detailed views (per client and agent, prices) are the plugin's.</summary>
public sealed record TokenAnalyticsSummary
{
    public required string Range { get; init; }
    public DateOnly From { get; init; }
    public DateOnly To { get; init; }
    public bool Enabled { get; init; }
    public int RawRetentionDays { get; init; }
    /// <summary>The oldest day with data, or null when nothing was collected yet.</summary>
    public DateOnly? OldestDay { get; init; }
    /// <summary>The summary is limited to the caller's own usage.</summary>
    public bool OwnOnly { get; init; }
    public required TokenAnalyticsTotals Totals { get; init; }
    public IReadOnlyList<TokenAnalyticsDay> ByDay { get; init; } = [];
    public IReadOnlyList<TokenAnalyticsChannelTotals> ByChannel { get; init; } = [];
    /// <summary>How the returned tokens were counted (<see cref="TokenCountingMethods"/>) and how the savings were estimated.</summary>
    public string EstimationMethod { get; init; } = TokenEstimationMethods.WholeFiles;
    public int EstimationVersion { get; init; } = TokenEstimationMethods.WholeFilesVersion;
    /// <summary>The measured overhead of the collection in this process (administrators' installation-wide summaries only).</summary>
    public TokenAnalyticsOverhead? Overhead { get; init; }
}

/// <summary>An export: the file content, its name and media type, and the rows it holds.</summary>
public sealed record TokenAnalyticsExport(string FileName, string ContentType, string Content, int Rows);

/// <summary>What a deletion removed.</summary>
public sealed record TokenAnalyticsDeletion(DateOnly? From, DateOnly? To, int Records, int DailyRows);

/// <summary>The kinds and formats of an export.</summary>
public static class TokenAnalyticsExports
{
    public const string Records = "records";
    public const string Daily = "daily";
    public const string Csv = "csv";
    public const string Json = "json";
    public static readonly IReadOnlyList<string> Kinds = [Records, Daily];
    public static readonly IReadOnlyList<string> Formats = [Csv, Json];

    /// <summary>Rows of one export at most.</summary>
    public const int MaxRows = 100_000;
}

/// <summary>
/// The token analytics of the free core: summaries (administrators: everyone, with filters; everyone else: their own usage), CSV and JSON
/// exports and deletion (administrators, audited), the daily rollup and the retention of the raw records, and the reader handed to the
/// <c>savings-report</c> plugins (plugin API 1.6). The records hold counts only.
/// </summary>
public sealed class TokenAnalyticsService(IServiceScopeFactory scopes, ExtensionStateStore state, IExtensionPointResolver resolver, TokenAnalyticsRecorder recorder,
    ILogger<TokenAnalyticsService> logger, FeatureUsageCounters? counters = null, TimeProvider? time = null)
{
    /// <summary>The state document (<c>extension-points.token-analytics.state</c>): the last rolled-up day.</summary>
    public const string StateDocument = "token-analytics.state";

    /// <summary>Days before the last rolled-up day that every rollup recomputes (records of slow writers such as a stdio server).</summary>
    public const int RollupOverlapDays = 2;

    public static readonly IReadOnlyList<string> Ranges = ["7d", "30d", "90d", "365d", "all"];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly ConditionalWeakTable<object, object> attached = new();
    private TokenAnalyticsReader? reader;

    /// <summary>The state of the rollup.</summary>
    public sealed class RollupState
    {
        /// <summary>The last day whose rollup is complete (<see cref="DateOnly.DayNumber"/>), or null.</summary>
        public int? RolledUpThrough { get; set; }
    }

    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    /// <summary>The reader the <c>savings-report</c> plugins get (whole installation, bounded calls).</summary>
    public ITokenAnalyticsReader Reader => reader ??= new TokenAnalyticsReader(this);

    // ------------------------------------------------------------------------------------------------------------------------------------ reads

    public async Task<TokenAnalyticsInfo> GetInfoAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var settings = await scope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync(cancellationToken);
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var oldestRecord = await db.TokenUsage.AsNoTracking().OrderBy(r => r.Id).Select(r => (DateTimeOffset?)r.Timestamp).FirstOrDefaultAsync(cancellationToken);
        var oldestRaw = await db.TokenUsage.AsNoTracking().MinAsync(r => (int?)r.Day, cancellationToken);
        var oldestRollup = await db.TokenUsageDaily.AsNoTracking().MinAsync(r => (int?)r.Day, cancellationToken);
        var oldest = new[] { oldestRaw, oldestRollup }.Where(d => d is not null).Select(d => d!.Value).DefaultIfEmpty(-1).Min();
        var rolled = (await state.GetAsync<RollupState>(StateDocument, cancellationToken)).RolledUpThrough;
        return new TokenAnalyticsInfo(settings.TokenAnalyticsEnabled, settings.TokenAnalyticsRawRetentionDays, oldestRecord,
            oldest < 0 ? null : DateOnly.FromDayNumber(oldest), rolled is { } r ? DateOnly.FromDayNumber(r) : null, TokenEstimationMethods.WholeFilesVersion);
    }

    /// <summary>The raw records of a filter, oldest first (bounded by the filter's limit).</summary>
    public async Task<IReadOnlyList<TokenUsageRecordView>> ReadRecordsAsync(TokenAnalyticsFilter filter, int maxRows, CancellationToken cancellationToken)
    {
        Check(filter);
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var rows = await Records(db, filter).Where(r => r.Id > filter.AfterId).OrderBy(r => r.Id).Take(Math.Clamp(filter.Limit, 1, maxRows)).ToListAsync(cancellationToken);
        return rows.Select(View).ToList();
    }

    /// <summary>
    /// The daily totals of a filter: rollups for the rolled-up days, the raw records for the later ones. Oldest day first and within a day in
    /// the ordinal order of the combination (<see cref="DailyKey"/>), at most the filter's limit after its cursor
    /// (<see cref="TokenAnalyticsFilter.AfterCursor"/>); every row carries its own cursor. The order is the same for rollups and raw records,
    /// so a page that ends on a day that is rolled up before the next page continues exactly after its last row.
    /// </summary>
    public async Task<IReadOnlyList<TokenUsageDailyView>> ReadDailyAsync(TokenAnalyticsFilter filter, int maxRows, CancellationToken cancellationToken)
    {
        Check(filter);
        var after = DailyCursor.Parse(filter.AfterCursor);
        var rolled = (await state.GetAsync<RollupState>(StateDocument, cancellationToken)).RolledUpThrough ?? int.MinValue;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var limit = Math.Clamp(filter.Limit, 1, maxRows);
        var floor = after?.Day ?? int.MinValue;
        var result = new List<TokenUsageDaily>(Math.Min(limit, 1024));

        // Rollups: whole days only (sorted here, so that the order within a day does not depend on the database's collation or row ids).
        var dayCounts = await Daily(db, filter).Where(d => d.Day <= rolled && d.Day >= floor).GroupBy(d => d.Day)
            .Select(g => new { Day = g.Key, Rows = g.Count() }).OrderBy(g => g.Day).ToListAsync(cancellationToken);
        var days = new List<int>();
        var budget = 0;
        foreach (var day in dayCounts)
        {
            days.Add(day.Day);
            budget += day.Rows;
            if (budget >= limit + (after is not null && day.Day == after.Day ? day.Rows : 0)) break;
        }
        if (days.Count > 0)
        {
            var (first, last) = (days[0], days[^1]);
            var rows = await Daily(db, filter).Where(d => d.Day >= first && d.Day <= last && d.Day <= rolled).ToListAsync(cancellationToken);
            result.AddRange(Page(rows, after, limit));
        }

        // The days after the last rollup, computed from the raw records one day at a time.
        if (result.Count < limit)
        {
            var start = Math.Max(floor, rolled == int.MinValue ? int.MinValue : rolled + 1);
            var freshDays = await Records(db, filter).Where(r => r.Day >= start).Select(r => r.Day).Distinct().OrderBy(d => d).ToListAsync(cancellationToken);
            foreach (var day in freshDays)
            {
                var rows = await Aggregate(Records(db, filter).Where(r => r.Day == day)).ToListAsync(cancellationToken);
                result.AddRange(Page(rows, after, limit - result.Count));
                if (result.Count >= limit) break;
            }
        }
        return result.Select(d => new TokenUsageDailyView(DateOnly.FromDayNumber(d.Day), d.Channel, d.Operation, NullIfEmpty(d.ProjectId), NullIfEmpty(d.UserId),
            d.ClientKind, NullIfEmpty(d.ClientId), NullIfEmpty(d.ClientName), d.CountingMethod, d.Calls, d.ReturnedTokens, d.NaiveTokens, d.NaiveCalls,
            d.NaiveReturnedTokens, d.Results, d.DurationMs) { Cursor = DailyCursor.Of(d), NaiveCountedTokens = d.NaiveCountedTokens }).ToList();
    }

    /// <summary>The rows after the cursor in the daily order, at most <paramref name="take"/>.</summary>
    private static IEnumerable<TokenUsageDaily> Page(IEnumerable<TokenUsageDaily> rows, DailyCursor? after, int take) =>
        rows.Select(r => (Row: r, Key: DailyCursor.Of(r.Day, DailyKey(r))))
            .Where(r => after is null || DailyCursor.Compare(r.Key, after) > 0)
            .OrderBy(r => r.Key, DailyCursor.Comparer)
            .Take(Math.Max(0, take)).Select(r => r.Row);

    /// <summary>The combination of a daily row (its identity within a day).</summary>
    private static string[] DailyKey(TokenUsageDaily d) =>
        [d.Channel ?? "", d.Operation ?? "", d.ProjectId ?? "", d.UserId ?? "", d.ClientKind ?? "", d.ClientId ?? "", d.ClientName ?? "", d.CountingMethod ?? ""];

    /// <summary>
    /// The position of a daily row: its day and combination, compared ordinally. Written as <c>d1.</c> followed by base64url JSON
    /// (<c>[day, channel, operation, project, user, client kind, client id, client name, counting method]</c>).
    /// </summary>
    internal sealed record DailyCursor(int Day, string[] Key)
    {
        public static readonly IComparer<DailyCursor> Comparer = Comparer<DailyCursor>.Create(Compare);

        public static DailyCursor Of(int day, string[] key) => new(day, key);

        public static string Of(TokenUsageDaily d)
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(new object[] { d.Day }.Concat(DailyKey(d)).ToArray());
            return "d1." + Convert.ToBase64String(json).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        public static int Compare(DailyCursor? a, DailyCursor? b)
        {
            if (a is null || b is null) return a is null ? (b is null ? 0 : -1) : 1;
            var day = a.Day.CompareTo(b.Day);
            if (day != 0) return day;
            for (var i = 0; i < Math.Min(a.Key.Length, b.Key.Length); i++)
            {
                var c = string.CompareOrdinal(a.Key[i], b.Key[i]);
                if (c != 0) return c;
            }
            return a.Key.Length.CompareTo(b.Key.Length);
        }

        /// <summary>The cursor of a page, or null for the first page; anything else than a cursor of a row is refused.</summary>
        public static DailyCursor? Parse(string? cursor)
        {
            if (string.IsNullOrWhiteSpace(cursor)) return null;
            try
            {
                if (!cursor.StartsWith("d1.", StringComparison.Ordinal) || cursor.Length > 4096) throw new FormatException();
                var text = cursor[3..].Replace('-', '+').Replace('_', '/');
                text = text.PadRight(text.Length + (4 - text.Length % 4) % 4, '=');
                using var document = JsonDocument.Parse(Convert.FromBase64String(text));
                var items = document.RootElement.EnumerateArray().ToList();
                if (items.Count != 9 || !items[0].TryGetInt32(out var day) || items.Skip(1).Any(i => i.ValueKind != JsonValueKind.String)) throw new FormatException();
                return new DailyCursor(day, items.Skip(1).Select(i => i.GetString() ?? "").ToArray());
            }
            catch (Exception ex) when (ex is FormatException or JsonException or InvalidOperationException)
            {
                throw new ArgumentException("afterCursor is not a cursor of a daily row (use the cursor of the last row of the previous page).");
            }
        }
    }

    /// <summary>
    /// The display names of ids of the token analytics for a viewer (the plugins' reader): projects the viewer can read; every user, API key
    /// and OAuth client for administrators; otherwise the viewer's own name, own API keys and the OAuth clients the viewer authorized. Names
    /// only (never key prefixes, hashes, secrets, e-mail addresses or redirect addresses).
    /// </summary>
    public async Task<TokenAnalyticsNames> ResolveNamesAsync(TokenNameQuery query, CancellationToken cancellationToken)
    {
        static List<string> Ids(IReadOnlyCollection<string>? ids) =>
            (ids ?? []).Where(i => !string.IsNullOrWhiteSpace(i) && i.Length <= 200).Select(i => i.Trim()).Distinct(StringComparer.Ordinal).Take(TokenNameQuery.MaxIds).ToList();
        if (string.IsNullOrWhiteSpace(query?.ViewerUserId)) return TokenAnalyticsNames.Empty;
        using var services = scopes.CreateScope();
        var viewer = await ViewerAsync(services.ServiceProvider, query.ViewerUserId.Trim(), cancellationToken);
        if (viewer is null || !viewer.IsAuthenticated || string.IsNullOrEmpty(viewer.UserId)) return TokenAnalyticsNames.Empty;
        var db = services.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var admin = viewer.IsAdministrator;

        var projectIds = Ids(query.ProjectIds).Where(viewer.CanRead).ToList();
        var projects = projectIds.Count == 0 ? new Dictionary<string, string>(StringComparer.Ordinal)
            : (await db.Projects.AsNoTracking().Where(p => projectIds.Contains(p.Id)).Select(p => new { p.Id, p.Name }).ToListAsync(cancellationToken))
                .ToDictionary(p => p.Id, p => string.IsNullOrWhiteSpace(p.Name) ? p.Id : p.Name, StringComparer.Ordinal);

        var userIds = Ids(query.UserIds).Where(id => admin || id == viewer.UserId).ToList();
        var users = userIds.Count == 0 ? new Dictionary<string, string>(StringComparer.Ordinal)
            : (await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).Select(u => new { u.Id, u.DisplayName, u.UserName }).ToListAsync(cancellationToken))
                .ToDictionary(u => u.Id, u => string.IsNullOrWhiteSpace(u.DisplayName) ? u.UserName ?? u.Id : u.DisplayName, StringComparer.Ordinal);

        var keyIds = Ids(query.ApiKeyIds).Select(k => Guid.TryParse(k, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).Distinct().ToList();
        var keyRows = keyIds.Count == 0 ? []
            : await db.ApiKeys.AsNoTracking().Where(k => keyIds.Contains(k.Id) && (admin || k.OwnerUserId == viewer.UserId))
                .Select(k => new { k.Id, k.Name }).ToListAsync(cancellationToken);
        var requestedKeys = Ids(query.ApiKeyIds);
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var requested in requestedKeys)
            if (Guid.TryParse(requested, out var g) && keyRows.FirstOrDefault(k => k.Id == g) is { } row) keys[requested] = row.Name;

        var clientIds = Ids(query.OAuthClientIds);
        var clients = new Dictionary<string, string>(StringComparer.Ordinal);
        if (clientIds.Count > 0)
        {
            var applications = db.Set<OpenIddict.EntityFrameworkCore.Models.OpenIddictEntityFrameworkCoreApplication>().AsNoTracking()
                .Where(a => a.ClientId != null && clientIds.Contains(a.ClientId));
            if (!admin)
            {
                // Clients the viewer authorized (a consent or a token of his) only.
                var userId = viewer.UserId;
                var authorized = db.Set<OpenIddict.EntityFrameworkCore.Models.OpenIddictEntityFrameworkCoreAuthorization>().AsNoTracking()
                    .Where(z => z.Subject == userId && z.Application != null).Select(z => z.Application!.Id)
                    .Concat(db.Set<OpenIddict.EntityFrameworkCore.Models.OpenIddictEntityFrameworkCoreToken>().AsNoTracking()
                        .Where(t => t.Subject == userId && t.Application != null).Select(t => t.Application!.Id));
                applications = applications.Where(a => authorized.Contains(a.Id));
            }
            foreach (var app in await applications.Select(a => new { a.ClientId, a.DisplayName }).ToListAsync(cancellationToken))
                clients[app.ClientId!] = string.IsNullOrWhiteSpace(app.DisplayName) ? app.ClientId! : app.DisplayName;
        }
        Count("token-analytics.reader.names-resolved");
        return new TokenAnalyticsNames(Plain(projects), Plain(users), Plain(keys), Plain(clients));
    }

    private static Dictionary<string, string> Plain(Dictionary<string, string> names) =>
        names.ToDictionary(n => n.Key, n => TopBarIndicatorService.Ellipsis(TopBarIndicatorService.Plain(n.Value), 200), StringComparer.Ordinal);

    /// <summary>The access of a user as the host resolves it for a sign-in (null: unknown or disabled).</summary>
    private static async Task<AccessScope?> ViewerAsync(IServiceProvider services, string userId, CancellationToken cancellationToken)
    {
        if (services.GetService<IAccessScopeResolver>() is not { } resolver) return null;
        // A disabled account sees nothing (the resolver of a sign-in does not ask).
        if (!await services.GetRequiredService<ContextIndexDbContext>().Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.IsEnabled, cancellationToken)) return null;
        var identity = new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, userId)], "plugin-names");
        var scope = await resolver.ResolveAsync(new System.Security.Claims.ClaimsPrincipal(identity), cancellationToken);
        return scope.IsAuthenticated && scope.UserId == userId ? scope : null;
    }

    /// <summary>The free summary of a period: totals, per day and per channel.</summary>
    public async Task<TokenAnalyticsSummary> SummaryAsync(AccessScope scope, TokenAnalyticsQuery query, string channel, CancellationToken cancellationToken)
    {
        if (!scope.IsAuthenticated || string.IsNullOrEmpty(scope.UserId)) throw new AccessDeniedException("Authentication is required.");
        var info = await GetInfoAsync(cancellationToken);
        var (range, from, to) = Period(query, info.OldestDay);
        var filter = Filter(scope, query, from, to, out var ownOnly);
        var rolled = info.RolledUpThrough?.DayNumber ?? int.MinValue;
        var groups = new List<(int Day, string Channel, TokenAnalyticsTotals Totals)>();
        using (var services = scopes.CreateScope())
        {
            var db = services.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var daily = await Daily(db, filter).Where(d => d.Day <= rolled)
                .GroupBy(d => new { d.Day, d.Channel, Estimated = d.CountingMethod == TokenCountingMethods.Chars4 })
                .Select(g => new
                {
                    g.Key.Day, g.Key.Channel, g.Key.Estimated, Calls = g.Sum(d => d.Calls), Returned = g.Sum(d => d.ReturnedTokens), Naive = g.Sum(d => d.NaiveTokens),
                    NaiveCalls = g.Sum(d => d.NaiveCalls), NaiveReturned = g.Sum(d => d.NaiveReturnedTokens), Results = g.Sum(d => d.Results), Duration = g.Sum(d => d.DurationMs),
                    Counted = g.Sum(d => d.NaiveCountedTokens),
                }).ToListAsync(cancellationToken);
            groups.AddRange(daily.Select(g => (g.Day, g.Channel, new TokenAnalyticsTotals(g.Calls, g.Returned, g.Naive, g.NaiveCalls, g.NaiveReturned, g.Results, g.Duration,
                g.Estimated ? g.Calls : 0, g.Counted))));
            var raw = await Records(db, filter).Where(r => r.Day > rolled)
                .GroupBy(r => new { r.Day, r.Channel, Estimated = r.CountingMethod == TokenCountingMethods.Chars4 })
                .Select(g => new
                {
                    g.Key.Day, g.Key.Channel, g.Key.Estimated, Calls = (long)g.Count(), Returned = g.Sum(r => r.ReturnedTokens), Naive = g.Sum(r => r.NaiveTokens ?? 0),
                    NaiveCalls = (long)g.Count(r => r.NaiveTokens != null), NaiveReturned = g.Sum(r => r.NaiveTokens != null ? r.ReturnedTokens : 0),
                    Results = g.Sum(r => (long)r.ResultCount), Duration = g.Sum(r => (long)r.DurationMs), Counted = g.Sum(r => r.NaiveCountedTokens),
                }).ToListAsync(cancellationToken);
            groups.AddRange(raw.Select(g => (g.Day, g.Channel, new TokenAnalyticsTotals(g.Calls, g.Returned, g.Naive, g.NaiveCalls, g.NaiveReturned, g.Results, g.Duration,
                g.Estimated ? g.Calls : 0, g.Counted))));
        }
        var totals = groups.Aggregate(TokenAnalyticsTotals.Empty, (sum, g) => sum.Add(g.Totals));
        // The overview reads the summary on every load for its tiles: the page itself counts token-analytics.summary.overview, once per view.
        if (channel != "overview") Count("token-analytics.summary." + (channel is "ui" or "api" or "mcp" ? channel : "api"));
        return new TokenAnalyticsSummary
        {
            Range = range, From = from, To = to, Enabled = info.Enabled, RawRetentionDays = info.RawRetentionDays, OldestDay = info.OldestDay, OwnOnly = ownOnly,
            Totals = totals, Overhead = ownOnly ? null : recorder.Overhead,
            ByDay = groups.GroupBy(g => g.Day).OrderBy(g => g.Key).Select(g =>
            {
                var day = g.Aggregate(TokenAnalyticsTotals.Empty, (sum, x) => sum.Add(x.Totals));
                return new TokenAnalyticsDay(DateOnly.FromDayNumber(g.Key), day.Calls, day.ReturnedTokens, day.NaiveTokens, day.SavedTokens);
            }).ToList(),
            ByChannel = groups.GroupBy(g => g.Channel, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new TokenAnalyticsChannelTotals(g.Key, g.Aggregate(TokenAnalyticsTotals.Empty, (sum, x) => sum.Add(x.Totals)))).ToList(),
        };
    }

    // ------------------------------------------------------------------------------------------------------------------------------------ export and delete

    /// <summary>Exports the raw records or the daily totals of a period as CSV or JSON (administrators; audited as token-analytics.exported).</summary>
    public async Task<TokenAnalyticsExport> ExportAsync(AccessScope scope, TokenAnalyticsQuery query, string kind, string format, CancellationToken cancellationToken)
    {
        EnsureAdministrator(scope, write: false);
        kind = string.IsNullOrWhiteSpace(kind) ? TokenAnalyticsExports.Records : kind.Trim().ToLowerInvariant();
        format = string.IsNullOrWhiteSpace(format) ? TokenAnalyticsExports.Csv : format.Trim().ToLowerInvariant();
        if (!TokenAnalyticsExports.Kinds.Contains(kind)) throw new ArgumentException("kind must be one of: " + string.Join(", ", TokenAnalyticsExports.Kinds) + ".");
        if (!TokenAnalyticsExports.Formats.Contains(format)) throw new ArgumentException("format must be one of: " + string.Join(", ", TokenAnalyticsExports.Formats) + ".");
        var info = await GetInfoAsync(cancellationToken);
        var (_, from, to) = Period(query, info.OldestDay);
        var filter = Filter(scope, query with { OwnOnly = false }, from, to, out _) with { Limit = TokenAnalyticsExports.MaxRows };
        string content;
        int rows;
        if (kind == TokenAnalyticsExports.Records)
        {
            var records = await ReadRecordsAsync(filter, TokenAnalyticsExports.MaxRows, cancellationToken);
            rows = records.Count;
            content = format == TokenAnalyticsExports.Json ? JsonSerializer.Serialize(records, Json) : RecordsCsv(records);
        }
        else
        {
            var daily = await ReadDailyAsync(filter, TokenAnalyticsExports.MaxRows, cancellationToken);
            rows = daily.Count;
            content = format == TokenAnalyticsExports.Json ? JsonSerializer.Serialize(daily, Json) : DailyCsv(daily);
        }
        var name = $"contextindex-token-{kind}-{from:yyyy-MM-dd}-{to:yyyy-MM-dd}.{format}";
        await AuditAsync(scope, "token-analytics.exported", kind, true,
            $"format={format} kind={kind} from={from:yyyy-MM-dd} to={to:yyyy-MM-dd}{FilterText(filter)} rows={rows}", cancellationToken);
        Count("token-analytics.export." + format);
        Count("token-analytics.export." + kind);
        return new TokenAnalyticsExport(name, format == TokenAnalyticsExports.Json ? "application/json" : "text/csv", content, rows);
    }

    /// <summary>
    /// Deletes the raw records and the daily rollups of a period (both days inclusive; without a period: everything). Administrators only;
    /// audited as token-analytics.deleted with what was removed.
    /// </summary>
    public async Task<TokenAnalyticsDeletion> DeleteAsync(AccessScope scope, DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        EnsureAdministrator(scope, write: true);
        if (from is null != to is null) throw new ArgumentException("Give both 'from' and 'to', or neither to delete everything.");
        if (from is { } f && to is { } t && t < f) throw new ArgumentException("'to' must not be before 'from'.");
        // Records still in the queue belong to the deleted period too.
        await recorder.FlushAsync(cancellationToken);
        int records, daily;
        using (var services = scopes.CreateScope())
        {
            var db = services.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var low = from?.DayNumber ?? int.MinValue;
            var high = to?.DayNumber ?? int.MaxValue;
            records = await db.TokenUsage.Where(r => r.Day >= low && r.Day <= high).ExecuteDeleteAsync(cancellationToken);
            daily = await db.TokenUsageDaily.Where(d => d.Day >= low && d.Day <= high).ExecuteDeleteAsync(cancellationToken);
        }
        await AuditAsync(scope, "token-analytics.deleted", from is null ? "all" : $"{from:yyyy-MM-dd}..{to:yyyy-MM-dd}", true,
            $"from={(from is { } a ? a.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "(all)")} to={(to is { } b ? b.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "(all)")} records={records} rollups={daily}",
            cancellationToken);
        Count("token-analytics.delete." + (from is null ? "all" : "period"));
        return new TokenAnalyticsDeletion(from, to, records, daily);
    }

    // ------------------------------------------------------------------------------------------------------------------------------------ maintenance

    /// <summary>
    /// The daily maintenance (web host): rolls up the completed days, deletes raw records older than the raw retention and counts the
    /// state meters (collection on or off, calls of yesterday as a range, counting methods in use).
    /// </summary>
    public async Task MaintainAsync(CancellationToken cancellationToken)
    {
        var rolled = await RollupAsync(cancellationToken);
        var purged = await PurgeAsync(cancellationToken);
        using var scope = scopes.CreateScope();
        var settings = await scope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync(cancellationToken);
        Count("token-analytics.collection." + (settings.TokenAnalyticsEnabled ? "enabled" : "disabled"));
        Count("token-analytics.raw-retention." + RetentionBucket(settings.TokenAnalyticsRawRetentionDays));
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var yesterday = Today.AddDays(-1).DayNumber;
        var methods = await db.TokenUsageDaily.AsNoTracking().Where(d => d.Day == yesterday).GroupBy(d => d.CountingMethod)
            .Select(g => new { Method = g.Key, Calls = g.Sum(d => d.Calls) }).ToListAsync(cancellationToken);
        Count("token-analytics.daily-calls." + CallsBucket(methods.Sum(m => m.Calls)));
        foreach (var method in methods.Where(m => m.Calls > 0 && TokenCountingMethods.All.Contains(m.Method))) Count("token-analytics.counting." + method.Method);
        logger.LogDebug("Token analytics: {Days} day(s) rolled up, {Records} raw record(s) older than the retention deleted", rolled, purged);
    }

    /// <summary>Recomputes the rollups of the completed days that have raw records since the last rollup (minus the overlap); returns the days.</summary>
    public async Task<int> RollupAsync(CancellationToken cancellationToken)
    {
        await recorder.FlushAsync(cancellationToken);
        var yesterday = Today.AddDays(-1).DayNumber;
        var current = (await state.GetAsync<RollupState>(StateDocument, cancellationToken)).RolledUpThrough;
        var start = current is { } r ? r + 1 - RollupOverlapDays : int.MinValue;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var days = await db.TokenUsage.AsNoTracking().Where(x => x.Day >= start && x.Day <= yesterday).Select(x => x.Day).Distinct().OrderBy(d => d).ToListAsync(cancellationToken);
        foreach (var day in days)
        {
            var rows = await Aggregate(db.TokenUsage.AsNoTracking().Where(x => x.Day == day)).ToListAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.TokenUsageDaily.Where(d => d.Day == day).ExecuteDeleteAsync(cancellationToken);
            db.TokenUsageDaily.AddRange(rows);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            db.ChangeTracker.Clear();
        }
        if (current is null || current < yesterday)
            await state.UpdateAsync<RollupState>(StateDocument, "system", s => { s.RolledUpThrough = yesterday; return s; }, cancellationToken);
        return days.Count;
    }

    /// <summary>Deletes the raw records older than the raw retention (their days are rolled up first); returns the records deleted.</summary>
    public async Task<int> PurgeAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var settings = await scope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync(cancellationToken);
        var rolled = (await state.GetAsync<RollupState>(StateDocument, cancellationToken)).RolledUpThrough ?? int.MinValue;
        var cutoff = Today.AddDays(-Math.Clamp(settings.TokenAnalyticsRawRetentionDays, 7, 3650)).DayNumber;
        // Never delete a day that has no rollup yet: its totals would be lost.
        var limit = Math.Min(cutoff, rolled + 1);
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        return await db.TokenUsage.Where(r => r.Day < limit).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>Hands the reader to every <c>savings-report</c> provider that has not got it yet (plugin API 1.6).</summary>
    public void AttachReaders()
    {
        foreach (var provider in resolver.ResolveAll<ISavingsReportProvider>(PluginExtensionPoints.SavingsReport))
        {
            if (attached.TryGetValue(provider.Extension, out _)) continue;
            try
            {
                provider.Extension.AttachTokenAnalytics(Reader);
                attached.AddOrUpdate(provider.Extension, provider.Key);
                Count("token-analytics.reader." + ExtensionUsageMeter.Party(provider.PluginId));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                resolver.ReportFallback(PluginExtensionPoints.SavingsReport, provider.Key, "Attaching the token analytics failed: " + ex.GetType().Name);
            }
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------------ helpers

    private static IQueryable<TokenUsageRecord> Records(ContextIndexDbContext db, TokenAnalyticsFilter filter)
    {
        var from = filter.From.DayNumber;
        var to = filter.To.DayNumber;
        var rows = db.TokenUsage.AsNoTracking().Where(r => r.Day >= from && r.Day <= to);
        if (NullIfEmpty(filter.ProjectId) is { } project) rows = rows.Where(r => r.ProjectId == project);
        if (NullIfEmpty(filter.UserId) is { } user) rows = rows.Where(r => r.UserId == user);
        if (NullIfEmpty(filter.ClientKind) is { } kind) rows = rows.Where(r => r.ClientKind == kind);
        if (NullIfEmpty(filter.ClientId) is { } client) rows = rows.Where(r => r.ClientId == client || r.ClientName == client);
        if (NullIfEmpty(filter.Channel) is { } channel) rows = rows.Where(r => r.Channel == channel);
        return rows;
    }

    private static IQueryable<TokenUsageDaily> Daily(ContextIndexDbContext db, TokenAnalyticsFilter filter)
    {
        var from = filter.From.DayNumber;
        var to = filter.To.DayNumber;
        var rows = db.TokenUsageDaily.AsNoTracking().Where(d => d.Day >= from && d.Day <= to);
        if (NullIfEmpty(filter.ProjectId) is { } project) rows = rows.Where(d => d.ProjectId == project);
        if (NullIfEmpty(filter.UserId) is { } user) rows = rows.Where(d => d.UserId == user);
        if (NullIfEmpty(filter.ClientKind) is { } kind) rows = rows.Where(d => d.ClientKind == kind);
        if (NullIfEmpty(filter.ClientId) is { } client) rows = rows.Where(d => d.ClientId == client || d.ClientName == client);
        if (NullIfEmpty(filter.Channel) is { } channel) rows = rows.Where(d => d.Channel == channel);
        return rows;
    }

    /// <summary>Raw records grouped into rollup rows (one per day and combination), computed by the database.</summary>
    private static IQueryable<TokenUsageDaily> Aggregate(IQueryable<TokenUsageRecord> records) =>
        records.GroupBy(r => new
            {
                r.Day, r.Channel, r.Operation, ProjectId = r.ProjectId ?? "", UserId = r.UserId ?? "", r.ClientKind, ClientId = r.ClientId ?? "",
                ClientName = r.ClientName ?? "", r.CountingMethod,
            })
            .Select(g => new TokenUsageDaily
            {
                Day = g.Key.Day, Channel = g.Key.Channel, Operation = g.Key.Operation, ProjectId = g.Key.ProjectId, UserId = g.Key.UserId, ClientKind = g.Key.ClientKind,
                ClientId = g.Key.ClientId, ClientName = g.Key.ClientName, CountingMethod = g.Key.CountingMethod, Calls = g.Count(), ReturnedTokens = g.Sum(r => r.ReturnedTokens),
                NaiveTokens = g.Sum(r => r.NaiveTokens ?? 0), NaiveCountedTokens = g.Sum(r => r.NaiveCountedTokens), NaiveCalls = g.Count(r => r.NaiveTokens != null),
                NaiveReturnedTokens = g.Sum(r => r.NaiveTokens != null ? r.ReturnedTokens : 0), Results = g.Sum(r => (long)r.ResultCount),
                DurationMs = g.Sum(r => (long)r.DurationMs),
            })
            .OrderBy(d => d.Day).ThenBy(d => d.Channel).ThenBy(d => d.Operation);

    private (string Range, DateOnly From, DateOnly To) Period(TokenAnalyticsQuery query, DateOnly? oldest)
    {
        var today = Today;
        if (query.From is { } customFrom && query.To is { } customTo)
        {
            if (customTo < customFrom) throw new ArgumentException("'to' must not be before 'from'.");
            if (customTo.DayNumber - customFrom.DayNumber > TokenAnalyticsFilter.MaxDays)
                throw new ArgumentException($"The period is limited to {TokenAnalyticsFilter.MaxDays} days.");
            return ("custom", customFrom, customTo);
        }
        if (query.From is not null || query.To is not null) throw new ArgumentException("Give both 'from' and 'to', or a range.");
        var range = string.IsNullOrWhiteSpace(query.Range) ? "30d" : query.Range.Trim().ToLowerInvariant();
        if (range == "1y") range = "365d";
        if (!Ranges.Contains(range, StringComparer.Ordinal)) throw new ArgumentException("range must be one of: " + string.Join(", ", Ranges) + ".");
        if (range == "all")
        {
            var start = oldest is { } o && o < today ? o : today;
            if (today.DayNumber - start.DayNumber > TokenAnalyticsFilter.MaxDays) start = today.AddDays(-TokenAnalyticsFilter.MaxDays);
            return (range, start, today);
        }
        var days = int.Parse(range[..^1], CultureInfo.InvariantCulture);
        return (range, today.AddDays(1 - days), today);
    }

    private static TokenAnalyticsFilter Filter(AccessScope scope, TokenAnalyticsQuery query, DateOnly from, DateOnly to, out bool ownOnly)
    {
        ownOnly = !scope.IsAdministrator || query.OwnOnly;
        if (query.ClientKind is { Length: > 0 } kind && !TokenClientKinds.All.Contains(kind))
            throw new ArgumentException("clientKind must be one of: " + string.Join(", ", TokenClientKinds.All) + ".");
        return new TokenAnalyticsFilter(from, to, NullIfEmpty(query.ProjectId), ownOnly ? scope.UserId : NullIfEmpty(query.UserId), NullIfEmpty(query.ClientKind),
            NullIfEmpty(query.ClientId), NullIfEmpty(query.Channel));
    }

    private static void Check(TokenAnalyticsFilter filter)
    {
        if (filter.To < filter.From) throw new ArgumentException("'to' must not be before 'from'.");
        if (filter.To.DayNumber - filter.From.DayNumber > TokenAnalyticsFilter.MaxDays)
            throw new ArgumentException($"The period is limited to {TokenAnalyticsFilter.MaxDays} days.");
    }

    private static void EnsureAdministrator(AccessScope scope, bool write)
    {
        if (!scope.IsAuthenticated || !scope.IsAdministrator || (write && scope.IsReadOnlyApiKey))
            throw new AccessDeniedException("Administrator permission is required.");
    }

    private async Task AuditAsync(AccessScope scope, string action, string target, bool success, string details, CancellationToken cancellationToken)
    {
        using var services = scopes.CreateScope();
        if (services.ServiceProvider.GetService<IAuditLog>() is not { } audit) return;
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = action, Target = target, Success = success, Details = details,
        }, cancellationToken);
    }

    private static string FilterText(TokenAnalyticsFilter filter)
    {
        var text = new StringBuilder();
        if (filter.ProjectId is { } project) text.Append(" project=").Append(project);
        if (filter.UserId is { } user) text.Append(" user=").Append(user);
        if (filter.ClientKind is { } kind) text.Append(" clientKind=").Append(kind);
        if (filter.ClientId is { } client) text.Append(" client=").Append(client);
        if (filter.Channel is { } channel) text.Append(" channel=").Append(channel);
        return text.ToString();
    }

    internal static string RecordsCsv(IReadOnlyList<TokenUsageRecordView> rows)
    {
        var csv = new StringBuilder("id,timestamp,channel,operation,project,user,client_kind,client_id,client_name,returned_tokens,naive_tokens,estimation_method,estimation_version,counting_method,results,duration_ms,naive_counted_tokens\r\n");
        foreach (var r in rows)
        {
            csv.Append(string.Join(",", N(r.Id), r.Timestamp.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture), Escape(r.Channel), Escape(r.Operation),
                Escape(r.ProjectId), Escape(r.UserId), Escape(r.ClientKind), Escape(r.ClientId), Escape(r.ClientName), N(r.ReturnedTokens),
                r.NaiveTokens is { } n ? N(n) : "", Escape(r.EstimationMethod), N(r.EstimationVersion), Escape(r.CountingMethod), N(r.ResultCount), N(r.DurationMs),
                N(r.NaiveCountedTokens))).Append("\r\n");
        }
        return csv.ToString();
    }

    internal static string DailyCsv(IReadOnlyList<TokenUsageDailyView> rows)
    {
        var csv = new StringBuilder("day,channel,operation,project,user,client_kind,client_id,client_name,counting_method,calls,returned_tokens,naive_tokens,naive_calls,naive_returned_tokens,results,duration_ms,naive_counted_tokens\r\n");
        foreach (var d in rows)
        {
            csv.Append(string.Join(",", d.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Escape(d.Channel), Escape(d.Operation), Escape(d.ProjectId), Escape(d.UserId),
                Escape(d.ClientKind), Escape(d.ClientId), Escape(d.ClientName), Escape(d.CountingMethod), N(d.Calls), N(d.ReturnedTokens), N(d.NaiveTokens), N(d.NaiveCalls),
                N(d.NaiveReturnedTokens), N(d.Results), N(d.DurationMs), N(d.NaiveCountedTokens))).Append("\r\n");
        }
        return csv.ToString();
    }

    private static string N(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>CSV field: quoted when needed; a leading formula character is neutralized (spreadsheet injection).</summary>
    private static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (value[0] is '=' or '+' or '-' or '@' or '\t' or '\r') value = "'" + value;
        return value.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
    }

    private static TokenUsageRecordView View(TokenUsageRecord r) => new(r.Id, r.Timestamp, r.Channel, r.Operation, r.ProjectId, r.UserId, r.ClientKind, r.ClientId,
        r.ClientName, r.ReturnedTokens, r.NaiveTokens, r.EstimationMethod, r.EstimationVersion, r.CountingMethod, r.ResultCount, r.DurationMs) { NaiveCountedTokens = r.NaiveCountedTokens };

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>The calls of a day as a range (0, 1-10, 11-100, 101-1k, 1k-10k, 10k-plus).</summary>
    internal static string CallsBucket(long calls) => calls switch
    {
        <= 0 => "0",
        <= 10 => "1-10",
        <= 100 => "11-100",
        <= 1000 => "101-1k",
        <= 10_000 => "1k-10k",
        _ => "10k-plus",
    };

    internal static string RetentionBucket(int days) => days switch
    {
        <= 30 => "7-30",
        <= 90 => "31-90",
        <= 365 => "91-365",
        _ => "366-plus",
    };

    private void Count(string name) => counters?.Count(FeatureUsageKeys.Feature, name);

    /// <summary>The plugins' reader: the whole installation, bounded calls.</summary>
    private sealed class TokenAnalyticsReader(TokenAnalyticsService service) : ITokenAnalyticsReader
    {
        public Task<TokenAnalyticsInfo> GetInfoAsync(CancellationToken cancellationToken) => service.GetInfoAsync(cancellationToken);

        public Task<IReadOnlyList<TokenUsageRecordView>> ReadRecordsAsync(TokenAnalyticsFilter filter, CancellationToken cancellationToken) =>
            service.ReadRecordsAsync(filter, TokenAnalyticsFilter.MaxLimit, cancellationToken);

        public Task<IReadOnlyList<TokenUsageDailyView>> ReadDailyAsync(TokenAnalyticsFilter filter, CancellationToken cancellationToken) =>
            service.ReadDailyAsync(filter, TokenAnalyticsFilter.MaxLimit, cancellationToken);

        public Task<TokenAnalyticsNames> ResolveNamesAsync(TokenNameQuery query, CancellationToken cancellationToken) =>
            service.ResolveNamesAsync(query, cancellationToken);
    }
}

/// <summary>The settings meters of the token analytics (counted when an administrator changes them).</summary>
public static class TokenAnalyticsUsage
{
    public static void CountSettingsChange(FeatureUsageCounters? counters, SystemSettings before, SystemSettings after)
    {
        if (counters is null) return;
        if (before.TokenAnalyticsEnabled != after.TokenAnalyticsEnabled)
            counters.Count(FeatureUsageKeys.Feature, "token-analytics.setting." + (after.TokenAnalyticsEnabled ? "enabled" : "disabled"));
        if (before.TokenAnalyticsRawRetentionDays != after.TokenAnalyticsRawRetentionDays)
            counters.Count(FeatureUsageKeys.Feature, "token-analytics.setting.raw-retention." + TokenAnalyticsService.RetentionBucket(after.TokenAnalyticsRawRetentionDays));
    }
}
