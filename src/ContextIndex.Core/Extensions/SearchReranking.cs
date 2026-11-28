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
