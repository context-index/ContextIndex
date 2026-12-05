// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// A documentation stand-in for a plugin of the extension point <c>search-reranker</c>, named as an example ("Example reranker"): it orders
/// the leading results by how many words of the query their passage contains (ties keep the fused order), deterministic and without a model.
/// It is the reranker of every project only while <see cref="Enabled"/> is set (the capture of <c>search/reranked</c>), so every other
/// screenshot shows the fused order. Everything around it (the time limit, the validation of its answer, the new order, the response's
/// reranking info and the badge) is the product's real code.
/// </summary>
public sealed class DocsSearchReranker : ISearchReranker
{
    public const string PluginId = "example.reranker";
    public const string PluginName = "Example reranker";

    /// <summary>Whether the host uses the stand-in (set around its capture only).</summary>
    public static volatile bool Enabled;

    public string Id => "word-overlap";
    public string DisplayName => PluginName;

    public Task<SearchRerankResult> RerankAsync(SearchRerankRequest request, ISearchRerankResources resources, CancellationToken cancellationToken)
    {
        var words = request.Query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Trim('?', '.', ',', '!', ':', ';')).Where(w => w.Length > 2).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        // OrderByDescending is stable: candidates with the same score keep the fused order they arrive in.
        var order = request.Candidates
            .Select(c => (c.Id, Score: words.Count == 0 ? 0 : words.Count(w => $"{c.Title} {c.Path} {c.Text}".Contains(w, StringComparison.OrdinalIgnoreCase)) / (double)words.Count))
            .OrderByDescending(c => c.Score)
            .Select(c => new SearchRerankedCandidate(c.Id, Math.Round(c.Score, 4))).ToList();
        return Task.FromResult(new SearchRerankResult(order));
    }

    /// <summary>
    /// Wraps the host's dispatcher: while <see cref="Enabled"/>, the stand-in is the reranker selected for the searched projects; the product's
    /// dispatcher runs it.
    /// </summary>
    public static void Register(IServiceCollection services) =>
        services.AddSingleton<ISearchRerankDispatcher>(sp => new Dispatcher(sp.GetRequiredService<SearchRerankDispatcher>()));

    private sealed class Dispatcher(SearchRerankDispatcher inner) : ISearchRerankDispatcher
    {
        private static readonly DocsSearchReranker Reranker = new();
        private readonly SearchRerankResolution standIn =
            new(new ActiveExtension<ISearchReranker>(PluginExtensionPoints.ContributionKey(PluginId, Reranker.Id), PluginId, PluginName, "1.0.0", Reranker), false);

        public SearchRerankResolution? Resolve(IReadOnlyList<string> projectIds) => Enabled && projectIds.Count > 0 ? standIn : inner.Resolve(projectIds);

        public Task<SearchRerankOutcome> RerankAsync(ActiveExtension<ISearchReranker> reranker, SearchRerankRequest request, CancellationToken cancellationToken) =>
            inner.RerankAsync(reranker, request, cancellationToken);
    }
}
