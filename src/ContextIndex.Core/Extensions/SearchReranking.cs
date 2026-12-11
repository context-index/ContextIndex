// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;

namespace ContextIndex.Core.Extensions;

/// <summary>
/// The <c>search-reranker</c> extension point in the search path (implemented by the host). <see cref="Resolve"/> is called on every search
/// and is cheap (a cached selection lookup, nothing allocated without a selection); <see cref="RerankAsync"/> runs the reranker within the
/// time limit and validates its answer.
/// </summary>
public interface ISearchRerankDispatcher
{
    /// <summary>
    /// The reranker in use for a search over these projects: the one selected for each of them (a project's selection first, else the
    /// installation's). Null when none is selected; <see cref="SearchRerankResolution.Mixed"/> when the projects use different rerankers.
    /// </summary>
    SearchRerankResolution? Resolve(IReadOnlyList<string> projectIds);

    /// <summary>
    /// Runs the reranker. Never throws for a reranker's failure (only when <paramref name="cancellationToken"/> is cancelled): a timeout, an
    /// exception or an invalid answer is reported as a fallback (audited, rate-limited) and the outcome carries no order.
    /// </summary>
    Task<SearchRerankOutcome> RerankAsync(ActiveExtension<ISearchReranker> reranker, SearchRerankRequest request, CancellationToken cancellationToken);
}

/// <summary>The reranker of a search, or <see cref="Mixed"/>.</summary>
public sealed record SearchRerankResolution(ActiveExtension<ISearchReranker>? Reranker, bool Mixed)
{
    /// <summary>The projects of the search use different rerankers (or some none): the fused order is kept.</summary>
    public static SearchRerankResolution MixedSelection { get; } = new(null, true);
}

/// <summary>What a reranker call produced.</summary>
/// <param name="Order">Every candidate id in the new order (the reranker's order, then the candidates it left out in the fused order); null on a fallback.</param>
/// <param name="Scores">The reranker's scores by candidate id (only those it gave).</param>
/// <param name="FallbackReason">timeout, failed, refused or invalid-output (<see cref="SearchRerankReasons"/>); null when applied.</param>
public sealed record SearchRerankOutcome(IReadOnlyList<string>? Order, IReadOnlyDictionary<string, double> Scores, string? FallbackReason, long DurationMs)
{
    public bool Applied => Order is not null;
}

/// <summary>The status of reranking in a search response (<c>reranking.status</c>).</summary>
public static class SearchRerankStatuses
{
    /// <summary>The reranker ordered the leading results.</summary>
    public const string Applied = "applied";
    /// <summary>The reranker was not used this time (see the reason); the results keep the fused order.</summary>
    public const string Fallback = "fallback";
    /// <summary>A reranker is selected but was not needed (see the reason); the results keep the fused order.</summary>
    public const string Skipped = "skipped";
}

/// <summary>The reasons of <see cref="SearchRerankStatuses.Fallback"/> and <see cref="SearchRerankStatuses.Skipped"/> (<c>reranking.reason</c>).</summary>
public static class SearchRerankReasons
{
    public const string Timeout = "timeout";
    public const string Failed = "failed";
    /// <summary>The reranker refused the work (no usable licence).</summary>
    public const string Refused = "refused";
    public const string InvalidOutput = "invalid-output";
    /// <summary>The projects of the search use different rerankers.</summary>
    public const string MixedSelection = "mixed-selection";
    /// <summary>Fewer than two results.</summary>
    public const string TooFewResults = "too-few-results";
    /// <summary>The requested page lies after the reranked top-k (its order is the fused one).</summary>
    public const string BeyondTopK = "beyond-top-k";
}

/// <summary>
/// Anonymous usage counts of the search reranker (opt-in usage statistics, feature usage section). Never a query, a plugin name, a project or
/// a value other than its bucket.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><c>search-reranker.applied</c>: a search was reranked; <c>search-reranker.fallback.&lt;reason&gt;</c> (timeout, failed, refused,
/// invalid-output): the reranker was not used; <c>search-reranker.skipped.&lt;reason&gt;</c> (mixed-selection, too-few-results, beyond-top-k):
/// a reranker is selected but the search did not need it.</item>
/// <item><c>search-reranker.candidates.&lt;bucket&gt;</c> (2-10, 11-50, 51-200) and <c>search-reranker.duration.&lt;bucket&gt;</c> (0-100ms,
/// 101-500ms, 501-1500ms, 1501ms-plus): the size and the time of a reranker call (applied or fallen back).</item>
/// <item><c>search-reranker.top-k.&lt;bucket&gt;</c> / <c>search-reranker.time-limit.&lt;bucket&gt;</c> (lowered, default, raised): an
/// administrator changed the setting.</item>
/// </list>
/// </remarks>
public static class SearchRerankUsage
{
    public const string Applied = "search-reranker.applied";
    public static readonly IReadOnlyList<string> FallbackReasons =
        [SearchRerankReasons.Timeout, SearchRerankReasons.Failed, SearchRerankReasons.Refused, SearchRerankReasons.InvalidOutput];
    public static readonly IReadOnlyList<string> SkipReasons =
        [SearchRerankReasons.MixedSelection, SearchRerankReasons.TooFewResults, SearchRerankReasons.BeyondTopK];
    public static readonly IReadOnlyList<string> CandidateBuckets = ["2-10", "11-50", "51-200"];
    public static readonly IReadOnlyList<string> DurationBuckets = ["0-100ms", "101-500ms", "501-1500ms", "1501ms-plus"];
    public static readonly IReadOnlyList<string> SettingBuckets = ["lowered", "default", "raised"];

    /// <summary>Every key this class can count (they are in feature-usage-keys.json; a test checks it).</summary>
    public static IEnumerable<string> Names =>
        new[] { Applied }
            .Concat(FallbackReasons.Select(r => "search-reranker.fallback." + r))
            .Concat(SkipReasons.Select(r => "search-reranker.skipped." + r))
            .Concat(CandidateBuckets.Select(b => "search-reranker.candidates." + b))
            .Concat(DurationBuckets.Select(b => "search-reranker.duration." + b))
            .Concat(SettingBuckets.Select(b => "search-reranker.top-k." + b))
            .Concat(SettingBuckets.Select(b => "search-reranker.time-limit." + b));

    /// <summary>The keys of a search the reranker took part in: its status (with the reason), and for a call its size and time.</summary>
    public static IReadOnlyList<string> Search(string status, string? reason, int candidates, long durationMs, bool called)
    {
        var keys = new List<string>(3);
        switch (status)
        {
            case SearchRerankStatuses.Applied: keys.Add(Applied); break;
            case SearchRerankStatuses.Fallback when reason is not null && FallbackReasons.Contains(reason): keys.Add("search-reranker.fallback." + reason); break;
            case SearchRerankStatuses.Skipped when reason is not null && SkipReasons.Contains(reason): keys.Add("search-reranker.skipped." + reason); break;
        }
        if (!called) return keys;
        keys.Add("search-reranker.candidates." + (candidates <= 10 ? "2-10" : candidates <= 50 ? "11-50" : "51-200"));
        keys.Add("search-reranker.duration." + durationMs switch { <= 100 => "0-100ms", <= 500 => "101-500ms", <= 1500 => "501-1500ms", _ => "1501ms-plus" });
        return keys;
    }

    /// <summary>The keys of the reranker settings that differ between two saved settings.</summary>
    public static IReadOnlyList<string> SettingsChanges(Settings.SystemSettings before, Settings.SystemSettings after)
    {
        var keys = new List<string>(2);
        if (before.SearchRerankTopK != after.SearchRerankTopK) keys.Add("search-reranker.top-k." + Bucket(after.SearchRerankTopK, SearchRerankLimits.DefaultTopK));
        if (before.SearchRerankTimeoutMs != after.SearchRerankTimeoutMs)
            keys.Add("search-reranker.time-limit." + Bucket(after.SearchRerankTimeoutMs, SearchRerankLimits.DefaultTimeoutMs));
        return keys;
    }

    private static string Bucket(int value, int defaultValue) => value < defaultValue ? "lowered" : value == defaultValue ? "default" : "raised";
}
