// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Knowledge.Search;

/// <summary>
/// Keyword (BM25/full-text), semantic (vector) and hybrid search with reciprocal-rank fusion, project/kind/branch filters,
/// per-document grouping, pagination, compact excerpts and relationship-aware context.
/// </summary>
/// <remarks>
/// Federated project search: the requested projects are authorized one by one, the knowledge index reads each project's own
/// database (SQLite or PostgreSQL) with bounded concurrency, and databases that fail or time out are reported as
/// <see cref="SearchResponse.FailedProjects"/> instead of failing the search. Results carry project, storage and a citation;
/// identical passages of different projects are collapsed; results of projects outside the authorized set are discarded.
/// </remarks>
public sealed class SearchService(
    IKnowledgeIndexReader reader,
    IEmbeddingService embeddingService,
    ProjectScopeService projectScope,
    ISettingsStore settingsStore,
    IUsageRecorder usage,
    ILogger<SearchService> logger,
    IProjectStorageDirectory? storageDirectory = null,
    ContextIndex.Core.Extensions.IVectorSearchDispatcher? vectorSearch = null,
    ContextIndex.Core.Extensions.ISavingsMeter? savings = null,
    Attachments.AttachmentLookup? attachments = null,
    ContextIndex.Core.Usage.FeatureUsageCounters? featureUsage = null,
    ContextIndex.Core.Extensions.ISearchRerankDispatcher? reranking = null)
{
    private const int RrfK = 60;
    private const int MaxOffset = 1000;
    /// <summary>Leading documents the test-file prior classifies (a mild prior only reorders neighbours; the tail is not read).</summary>
    private const int TestPriorCandidates = 200;

    public async Task<SearchResponse> SearchAsync(AccessScope scope, SearchRequest request, CancellationToken cancellationToken)
    {
        using var operation = (reader as IKnowledgeStoreOperations)?.BeginOperation();
        var stopwatch = Stopwatch.StartNew();
        var success = false;
        var resultCount = 0;
        IReadOnlyList<string> projects = [];
        // Quality signals for monitoring (no query text unless the administrator enabled RecordQueryText).
        string? usedMode = null, recordedQuery = null;
        bool lowConfidence = false, degraded = false;
        try
        {
            var query = request.Query?.Trim() ?? "";
            if (query.Length is 0 or > 1000) throw new ArgumentException("The query must contain 1-1000 characters.");
            var mode = (request.Mode ?? SearchModes.Hybrid).Trim().ToLowerInvariant();
            if (!SearchModes.IsValid(mode)) throw new ArgumentException("Mode must be hybrid, keyword or semantic.");
            var settings = await settingsStore.GetAsync(cancellationToken);
            if (settings.RecordQueryText) recordedQuery = query;
            var pageSize = Math.Clamp(request.PageSize ?? settings.SearchDefaultPageSize, 1, settings.SearchMaxPageSize);
            var page = Math.Max(1, request.Page);
            if ((page - 1) * pageSize > MaxOffset) throw new ArgumentException($"Pagination is limited to the first {MaxOffset} results; refine the query.");

            projects = await projectScope.ResolveAsync(scope, request.Projects, request.IncludeLinkedProjects, cancellationToken);
            var warnings = new List<string>();
            if (projects.Count == 0)
            {
                success = true;
                return Empty(query, mode, page, pageSize, ["No readable projects match the request."], stopwatch);
            }
            var filter = new KnowledgeFilter
            {
                ProjectIds = projects,
                // Kinds or kind groups ("documentation", "code", "schema", "configuration"): the kind is the file's, whatever folder it is in.
                DocumentKinds = request.DocumentKinds is { Count: > 0 } kinds && ContextIndex.Core.Text.DocumentKindGroups.Expand(kinds) is { Count: > 0 } expanded
                    ? expanded : null,
                Branch = string.IsNullOrWhiteSpace(request.Branch) ? null : request.Branch.Trim(),
                PathPrefix = string.IsNullOrWhiteSpace(request.PathPrefix) ? null : request.PathPrefix.Trim().Replace('\\', '/'),
                Scope = request.ApprovedOnly ? KnowledgeScope.Approved : null,
                CommittedOnly = request.CommittedOnly,
            };
            var candidateLimit = Math.Min(600, page * pageSize * 4 + 20);
            var failures = new PartialFailureCollector();
            var authorized = projects.Where(scope.CanRead).ToHashSet(StringComparer.Ordinal);

            // Keyword retrieval, semantic retrieval (query embedding + vector search) and the related-entity lookup are
            // independent reads (each opens its own connection), so they run concurrently: hybrid latency becomes the
            // slowest of them rather than the sum. Each starts on its own thread-pool task: the SQLite provider and the local
            // embedding model work synchronously, so started inline they used to run one after the other. Task.WhenAll observes
            // every task, also when one of them fails.
            var keywordTask = mode != SearchModes.Semantic
                ? Task.Run(() => reader.KeywordSearchAsync(new KeywordSearchRequest(query, filter, candidateLimit) { Failures = failures }, cancellationToken), cancellationToken)
                : Task.FromResult<IReadOnlyList<ChunkScore>>([]);
            var semanticTask = mode != SearchModes.Keyword
                ? Task.Run(() => SemanticSearchAsync(query, filter, projects, candidateLimit, warnings, failures, cancellationToken), cancellationToken)
                : Task.FromResult((new List<IReadOnlyList<ChunkScore>>(), false));
            var relatedTask = request.IncludeRelatedEntities
                ? Task.Run(() => RelatedEntitiesSafeAsync(scope, query, projects, cancellationToken), cancellationToken)
                : Task.FromResult<IReadOnlyList<RelatedEntitySummary>>([]);
            await Task.WhenAll(keywordTask, semanticTask, relatedTask);
            var keyword = await keywordTask;
            var (semanticLists, semanticAvailable) = await semanticTask;
            var related = await relatedTask;

            var modeUsed = mode switch
            {
                SearchModes.Hybrid when !semanticAvailable => SearchModes.Keyword,
                _ => mode,
            };
            if (mode == SearchModes.Hybrid && !semanticAvailable)
                warnings.Add("Semantic search is unavailable for the selected projects; results are keyword-only.");
            usedMode = modeUsed;
            degraded = mode != SearchModes.Keyword && !semanticAvailable;

            var fused = Fuse(keyword, semanticLists);
            if (related.Count > 0) BoostDefiningDocuments(fused, related);
            // Documents the test-file prior has read already (reused for the page below).
            var known = settings.SearchTestFilePenaltyPercent > 0 && fused.Count > 1
                ? await ApplyTestFilePriorAsync(fused, query, projects, related, request.IncludeRelatedEntities, settings.SearchTestFilePenaltyPercent, cancellationToken)
                : null;

            var ordered = fused.Values.OrderByDescending(f => f.Score).ThenBy(f => f.DocumentId).ThenBy(f => f.ChunkId).ToList();
            List<FusedHit> grouped;
            if (request.GroupByDocument)
            {
                grouped = [];
                foreach (var g in ordered.GroupBy(f => f.DocumentId))
                {
                    var best = g.First();
                    best.OtherMatches = g.Count() - 1;
                    grouped.Add(best);
                }
                grouped = grouped.OrderByDescending(f => f.Score).ThenBy(f => f.DocumentId).ThenBy(f => f.ChunkId).ToList();
            }
            else grouped = ordered;

            // Identical passages of different projects (vendored or copied files) are collapsed into the best result.
            var duplicates = new Dictionary<long, List<long>>();
            if (request.CollapseDuplicates && projects.Count > 1 && grouped.Count > 1) grouped = await CollapseDuplicatesAsync(grouped, duplicates, cancellationToken);

            var total = grouped.Count;
            // Hybrid results whose best hit was found by only one retriever are a weak (low-confidence) answer.
            lowConfidence = modeUsed == SearchModes.Hybrid && grouped.Count > 0 && !(grouped[0].Keyword && grouped[0].Semantic);
            // The fused relevance is normalized by the best fused score (a reranker may move another result first).
            var maxScore = grouped.Count > 0 ? grouped[0].Score : 1;
            // Search reranker (extension point search-reranker): re-orders the leading results. Without a selection this is one cached lookup.
            SearchRerankInfo? rerankInfo = null;
            Dictionary<long, ChunkRecord>? rerankChunks = null;
            if (reranking is not null && request.Rerank && reranking.Resolve(projects) is { } resolution)
            {
                (rerankInfo, rerankChunks, known) = await RerankAsync(resolution, query, modeUsed, projects, grouped, page, pageSize, settings, known, authorized, cancellationToken);
                if (featureUsage is not null)
                    foreach (var key in SearchRerankUsage.Search(rerankInfo.Status, rerankInfo.Reason, rerankInfo.Candidates, rerankInfo.DurationMs,
                                 called: rerankInfo.Status != SearchRerankStatuses.Skipped))
                        featureUsage.Count(ContextIndex.Core.Usage.FeatureUsageKeys.Feature, key);
            }
            var pageItems = grouped.Skip((page - 1) * pageSize).Take(pageSize).ToList();
            var duplicateChunks = pageItems.SelectMany(p => duplicates.GetValueOrDefault(p.ChunkId) ?? []).ToList();
            var wanted = pageItems.Select(p => p.ChunkId).Concat(duplicateChunks).Where(id => rerankChunks?.ContainsKey(id) != true).ToList();
            var chunks = (wanted.Count > 0 ? await reader.GetChunksAsync(wanted, cancellationToken) : Array.Empty<ChunkRecord>()).ToDictionary(c => c.Id);
            if (rerankChunks is not null)
                foreach (var id in pageItems.Select(p => p.ChunkId).Concat(duplicateChunks))
                    if (rerankChunks.TryGetValue(id, out var cached)) chunks.TryAdd(id, cached);
            var documentIds = pageItems.Select(p => p.DocumentId).Concat(chunks.Values.Select(c => c.DocumentId)).Distinct().ToList();
            var missing = known is null ? documentIds : documentIds.Where(id => !known.ContainsKey(id)).ToList();
            var documents = (missing.Count > 0 ? await reader.GetDocumentsAsync(missing, cancellationToken) : Array.Empty<DocumentRecord>())
                .Concat(known is null ? Enumerable.Empty<DocumentRecord>() : documentIds.Where(known.ContainsKey).Select(id => known[id]))
                // Defense in depth: nothing outside the authorized projects leaves the search, whatever a database returned.
                .Where(d => authorized.Contains(d.ProjectId)).ToDictionary(d => d.Id);
            var names = await projectScope.GetNamesAsync(projects, cancellationToken);
            var storage = storageDirectory is null ? new Dictionary<string, ProjectStorageInfo>()
                : await storageDirectory.GetManyAsync(projects, cancellationToken);
            var terms = ExcerptBuilder.Terms(query);
            var results = new List<SearchResultItem>(pageItems.Count);
            foreach (var hit in pageItems)
            {
                if (!chunks.TryGetValue(hit.ChunkId, out var chunk) || !documents.TryGetValue(hit.DocumentId, out var doc)) continue;
                var (excerpt, exStart, exEnd) = ExcerptBuilder.Build(chunk.Text, chunk.StartLine, terms);
                results.Add(new SearchResultItem
                {
                    DocumentId = doc.Id, ChunkId = chunk.Id, ProjectId = doc.ProjectId, Source = doc.SourceName, Path = doc.Path,
                    Title = doc.Title, Kind = doc.Kind, HeadingPath = chunk.HeadingPath, StartLine = chunk.StartLine, EndLine = chunk.EndLine,
                    Excerpt = excerpt, ExcerptStartLine = exStart, ExcerptEndLine = exEnd,
                    Score = Math.Round(maxScore > 0 ? hit.Score / maxScore : 0, 4),
                    MatchedBy = hit.Keyword && hit.Semantic ? SearchModes.Hybrid : hit.Semantic ? SearchModes.Semantic : SearchModes.Keyword,
                    Branch = doc.GitBranch, Commit = doc.GitCommit is { Length: > 12 } c ? c[..12] : doc.GitCommit, Uncommitted = doc.Uncommitted,
                    Scope = Mapping.ScopeName(doc.Scope), OtherMatchesInDocument = hit.OtherMatches,
                    ProjectName = names.GetValueOrDefault(doc.ProjectId), Storage = storage.GetValueOrDefault(doc.ProjectId)?.Label,
                    Citation = CitationFormatter.Location(doc.ProjectId, doc.SourceName, doc.Path, chunk.StartLine, chunk.EndLine),
                    AlsoFoundIn = (duplicates.GetValueOrDefault(hit.ChunkId) ?? [])
                        .Select(id => chunks.GetValueOrDefault(id) is { } c && documents.GetValueOrDefault(c.DocumentId) is { } d
                            ? new DuplicateLocation(d.ProjectId, d.SourceName, d.Path, c.StartLine, d.Id) : null)
                        .OfType<DuplicateLocation>().ToList(),
                    Reranked = hit.Reranked ? true : null, RerankScore = hit.RerankScore,
                });
            }
            if (attachments is not null && results.Count > 0) results = await DecorateAttachmentsAsync(results, documents.Values, authorized, cancellationToken);
            resultCount = results.Count;
            success = true;
            // Savings facts (free core metering): the excerpts returned against reading the whole documents they come from.
            // A document counted by the tokenizer while indexing contributes that count, any other its size in bytes / 4.
            var read = results.Select(r => r.DocumentId).Distinct().Select(id => documents.GetValueOrDefault(id)).OfType<DocumentRecord>().ToList();
            var counted = read.Sum(d => d.TokenCount ?? 0);
            var estimated = read.Where(d => d.TokenCount is null).Sum(d => d.SizeBytes) / 4;
            savings?.Record(new ContextIndex.Core.Extensions.SavingsObservation(scope.Channel, scope.Channel == "mcp" ? "search_knowledge" : "search-" + modeUsed,
                projects.Count == 1 ? projects[0] : null, scope.UserId, results.Sum(r => (long)(r.Excerpt?.Length ?? 0)) / 4,
                counted + estimated, stopwatch.ElapsedMilliseconds, results.Count) { NaiveCountedTokens = counted });
            var failed = failures.Failures;
            if (failed.Count > 0)
                warnings.Add($"{failed.Count} of {projects.Count} project(s) could not be searched; their results are missing: " +
                             string.Join(", ", failed.Select(f => f.ProjectId)) + ".");
            return new SearchResponse
            {
                Query = query, ModeRequested = mode, ModeUsed = modeUsed, Page = page, PageSize = pageSize, TotalResults = total,
                HasMore = page * pageSize < total, ProjectsSearched = projects, Results = results, RelatedEntities = related,
                Warnings = warnings, ElapsedMs = stopwatch.ElapsedMilliseconds, FailedProjects = failed, Reranking = rerankInfo,
                Projects = projects.Select(p => new SearchedProject
                {
                    Id = p, Name = names.GetValueOrDefault(p), Storage = storage.GetValueOrDefault(p)?.Label,
                    Status = failures.Contains(p) ? "failed" : "searched", Error = failed.FirstOrDefault(f => f.ProjectId == p)?.Reason,
                }).ToList(),
            };
        }
        finally
        {
            usage.Record(new UsageEvent
            {
                Channel = scope.Channel, Operation = request.UsageOperation is "search" or "quick_search" ? request.UsageOperation : "search", ProjectId = projects.Count == 1 ? projects[0] : null, UserId = scope.UserId,
                DurationMs = (int)stopwatch.ElapsedMilliseconds, ResultCount = resultCount, Success = success,
                Mode = usedMode, LowConfidence = lowConfidence, Degraded = degraded, Detail = recordedQuery,
            });
        }
    }

    /// <summary>
    /// Attachments of the page's results: passages of PDF, Office files and images carry their attachment (with the page, slide or sheet), passages of
    /// Markdown and HTML the images and files they reference. A failure leaves the results as they are (context only).
    /// </summary>
    private async Task<List<SearchResultItem>> DecorateAttachmentsAsync(List<SearchResultItem> results, IEnumerable<DocumentRecord> documents,
        IReadOnlyCollection<string> authorized, CancellationToken cancellationToken)
    {
        try
        {
            var passages = results.Select(r => new Attachments.AttachmentPassage(r.DocumentId, r.StartLine, r.EndLine, r.HeadingPath)).ToList();
            var found = await attachments!.DecorateAsync(authorized, documents.ToList(), passages, cancellationToken);
            if (found.Documents.Count == 0 && found.References.Count == 0) return results;
            featureUsage?.Count(ContextIndex.Core.Usage.FeatureUsageKeys.Feature, "search.attachment-results");
            return results.Select((r, i) => r with { Attachment = found.For(passages[i]), Attachments = found.ReferencesOf(passages[i]) }).ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(ex, "Attachments of the search results were not looked up");
            return results;
        }
    }

    private async Task<(List<IReadOnlyList<ChunkScore>> Lists, bool Available)> SemanticSearchAsync(string query, KnowledgeFilter filter,
        IReadOnlyList<string> projects, int limit, List<string> warnings, PartialFailureCollector failures, CancellationToken cancellationToken)
    {
        // Projects may use different embedding models; each model is searched in its own vector space and fused by rank.
        var groups = new Dictionary<string, (IEmbeddingProvider Provider, List<string> Projects)>(StringComparer.Ordinal);
        var withoutModel = new List<string>();
        foreach (var project in projects)
        {
            var provider = await embeddingService.GetProviderForProjectAsync(project, cancellationToken);
            if (provider is null) { withoutModel.Add(project); continue; }
            if (!groups.TryGetValue(provider.ModelKey, out var group)) groups[provider.ModelKey] = group = (provider, []);
            group.Projects.Add(project);
        }
        if (withoutModel.Count > 0 && groups.Count > 0)
            warnings.Add($"No embedding model is configured for: {string.Join(", ", withoutModel)}.");
        var lists = new List<IReadOnlyList<ChunkScore>>();
        foreach (var (modelKey, (provider, groupProjects)) in groups)
        {
            try
            {
                var availability = await provider.CheckAvailabilityAsync(cancellationToken);
                if (!availability.Available)
                {
                    warnings.Add($"Embedding model '{modelKey}' is unavailable: {availability.Message}");
                    continue;
                }
                var groupFilter = filter with { ProjectIds = groupProjects };
                // The built-in vector search loads its vectors while the model loads and embeds the query (both take seconds when cold);
                // a failure here only means the search below loads them itself.
                var prepare = Task.Run(() => reader.PrepareVectorSearchAsync(new VectorSearchRequest(modelKey, [], groupFilter, limit) { Failures = new PartialFailureCollector() },
                    cancellationToken), cancellationToken);
                var vectors = await provider.EmbedAsync([query], EmbeddingPurpose.Query, cancellationToken);
                try
                {
                    await prepare;
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    logger.LogDebug(ex, "Preparing the vector search failed; the search loads the vectors itself");
                }
                var vectorRequest = new VectorSearchRequest(modelKey, vectors[0], filter with { ProjectIds = groupProjects }, limit) { Failures = failures };
                // A vector search plugin selected for these projects answers first (vector-search extension point); otherwise the built-in search.
                var hits = (vectorSearch is null ? null : await vectorSearch.TrySearchAsync(vectorRequest, cancellationToken))
                           ?? await reader.VectorSearchAsync(vectorRequest, cancellationToken);
                lists.Add(hits);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Semantic search with {Model} failed", modelKey);
                warnings.Add($"Semantic search with '{modelKey}' failed: {ex.Message}");
            }
        }
        return (lists, lists.Count > 0);
    }

    internal static Dictionary<long, FusedHit> Fuse(IReadOnlyList<ChunkScore> keyword, IReadOnlyList<IReadOnlyList<ChunkScore>> semanticLists)
    {
        var fused = new Dictionary<long, FusedHit>();
        void Add(IReadOnlyList<ChunkScore> list, bool semantic)
        {
            for (var rank = 0; rank < list.Count; rank++)
            {
                var item = list[rank];
                if (!fused.TryGetValue(item.ChunkId, out var hit)) fused[item.ChunkId] = hit = new FusedHit(item.ChunkId, item.DocumentId);
                hit.Score += 1.0 / (RrfK + rank + 1);
                if (semantic) hit.Semantic = true; else hit.Keyword = true;
            }
        }
        Add(keyword, false);
        foreach (var list in semanticLists) Add(list, true);
        return fused;
    }

    private static void BoostDefiningDocuments(Dictionary<long, FusedHit> fused, IReadOnlyList<RelatedEntitySummary> related)
    {
        var defining = new HashSet<long>(related.Select(r => r.DocumentId));
        foreach (var hit in fused.Values)
        {
            if (defining.Contains(hit.DocumentId)) hit.Score += 0.5 / (RrfK + 1);
        }
    }

    /// <summary>
    /// The test-file prior: when the query names a symbol (an identifier-like term, see <see cref="TestFiles.SymbolTerms"/>) that a source
    /// document among the leading candidates defines, the hits of test documents (<see cref="TestFiles.IsTestPath"/>) lose
    /// <paramref name="penaltyPercent"/> percent of their score, so the definition ranks above the tests that use it. Mild by design: a test
    /// file that matches much better still comes first. Nothing changes when the query is about tests, when no candidate is a test file or
    /// when no non-test candidate defines the symbol. A source document defines the symbol when its file name is the symbol
    /// ("OrderService" → OrderService.cs, order_service.go) or when the index has an entity of that name in it.
    /// </summary>
    /// <returns>The candidate documents read for the decision (null when none were read).</returns>
    private async Task<Dictionary<long, DocumentRecord>?> ApplyTestFilePriorAsync(Dictionary<long, FusedHit> fused, string query, IReadOnlyList<string> projects,
        IReadOnlyList<RelatedEntitySummary> related, bool relatedSearched, int penaltyPercent, CancellationToken cancellationToken)
    {
        if (TestFiles.IsAboutTests(query)) return null;
        var symbols = TestFiles.SymbolTerms(query);
        if (symbols.Count == 0) return null;
        var candidates = fused.Values.OrderByDescending(f => f.Score).ThenBy(f => f.DocumentId).ThenBy(f => f.ChunkId)
            .Select(f => f.DocumentId).Distinct().Take(TestPriorCandidates).ToList();
        var documents = (await reader.GetDocumentsAsync(candidates, cancellationToken)).ToDictionary(d => d.Id);
        var tests = documents.Values.Where(d => TestFiles.IsTestPath(d.Path)).Select(d => d.Id).ToHashSet();
        if (tests.Count == 0) return documents;
        var sources = documents.Values.Where(d => !tests.Contains(d.Id)).ToList();
        if (sources.Count == 0) return documents;

        var names = symbols.Select(TestFiles.Normalize).ToHashSet(StringComparer.Ordinal);
        var defined = sources.Any(d => !TestFiles.IsProseKind(d.Kind) && names.Contains(TestFiles.NormalizedStem(d.Path)))
                      || related.Any(r => documents.ContainsKey(r.DocumentId) && !tests.Contains(r.DocumentId));
        if (!defined && !relatedSearched) defined = await DefinedInAsync(symbols, projects, sources.Select(d => d.Id).ToHashSet(), cancellationToken);
        if (!defined) return documents;

        var factor = 1 - Math.Clamp(penaltyPercent, 0, 50) / 100.0;
        foreach (var hit in fused.Values)
        {
            if (tests.Contains(hit.DocumentId)) hit.Score *= factor;
        }
        return documents;
    }

    /// <summary>Whether one of <paramref name="documents"/> defines an entity named like a symbol term (exact name, any project in scope).</summary>
    private async Task<bool> DefinedInAsync(IReadOnlyList<string> symbols, IReadOnlyList<string> projects, HashSet<long> documents,
        CancellationToken cancellationToken)
    {
        try
        {
            foreach (var symbol in symbols)
            {
                var entities = await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = projects, ExactName = symbol, Limit = 20 }, cancellationToken);
                if (entities.Any(e => documents.Contains(e.DocumentId) && e.Kind is not (EntityKinds.Document or EntityKinds.Section or EntityKinds.DiagramNode)))
                    return true;
            }
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // A ranking hint only: an unavailable project database must not fail the search.
            logger.LogDebug(ex, "Test-file prior skipped: entities could not be read");
            return false;
        }
    }

    /// <summary>Related entities are context only: an unavailable project database must not fail the search.</summary>
    private async Task<IReadOnlyList<RelatedEntitySummary>> RelatedEntitiesSafeAsync(AccessScope scope, string query, IReadOnlyList<string> projects,
        CancellationToken cancellationToken)
    {
        try
        {
            return await RelatedEntitiesAsync(scope, query, projects, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(ex, "Related entities skipped: a project database could not be read");
            return [];
        }
    }

    /// <summary>
    /// Keeps the best-ranked occurrence of passages that appear identically (same text hash) in several projects and records
    /// the other locations. Passages repeated within one project are not collapsed (they are separate documents there).
    /// </summary>
    private async Task<List<FusedHit>> CollapseDuplicatesAsync(List<FusedHit> grouped, Dictionary<long, List<long>> duplicates, CancellationToken cancellationToken)
    {
        var chunks = (await reader.GetChunksAsync(grouped.Select(g => g.ChunkId).ToList(), cancellationToken)).ToDictionary(c => c.Id);
        var documents = (await reader.GetDocumentsAsync(chunks.Values.Select(c => c.DocumentId).Distinct().ToList(), cancellationToken)).ToDictionary(d => d.Id);
        var first = new Dictionary<string, (FusedHit Hit, string ProjectId)>(StringComparer.Ordinal);
        var result = new List<FusedHit>(grouped.Count);
        foreach (var hit in grouped)
        {
            if (!chunks.TryGetValue(hit.ChunkId, out var chunk) || !documents.TryGetValue(chunk.DocumentId, out var document))
            {
                result.Add(hit);
                continue;
            }
            if (first.TryGetValue(chunk.TextHash, out var kept) && kept.ProjectId != document.ProjectId)
            {
                if (!duplicates.TryGetValue(kept.Hit.ChunkId, out var list)) duplicates[kept.Hit.ChunkId] = list = [];
                list.Add(hit.ChunkId);
                continue;
            }
            first.TryAdd(chunk.TextHash, (hit, document.ProjectId));
            result.Add(hit);
        }
        return result;
    }

    /// <summary>Entities whose name exactly matches a query term, with a few direct relationships for context.</summary>
    private async Task<IReadOnlyList<RelatedEntitySummary>> RelatedEntitiesAsync(AccessScope scope, string query, IReadOnlyList<string> projects, CancellationToken cancellationToken)
    {
        var tokens = query.Split([' ', ',', ';', '\t', '\n', '?', '!', '(', ')', '"', '\''], StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim('.', ':')).Where(t => t.Length >= 3).Distinct(StringComparer.OrdinalIgnoreCase).Take(5).ToList();
        if (tokens.Count == 0) return [];
        var results = new List<RelatedEntitySummary>();
        foreach (var token in tokens)
        {
            var entities = await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = projects, ExactName = token, Limit = 10 }, cancellationToken);
            foreach (var entity in entities.Where(e => e.Kind is not (EntityKinds.Document or EntityKinds.Section or EntityKinds.DiagramNode))
                         .OrderBy(e => e.Certainty).DistinctBy(e => e.Key).Take(3))
            {
                if (results.Any(r => r.Key == entity.Key)) continue;
                var relations = Graph.RelationVisibility.Redact(await reader.GetRelationsAsync(new RelationQuery
                {
                    ProjectIds = projects, Keys = [entity.Key], Direction = RelationDirection.Both, MaxCertainty = Certainty.Documented, Limit = 12,
                }, cancellationToken), scope);
                var lines = relations.Where(r => r.Kind != RelationKinds.Contains).Take(6).Select(r =>
                    r.FromKey == entity.Key ? $"{r.Kind} → {r.TargetKey} ({r.Certainty.ToWire()})" : $"{r.FromKey} → {r.Kind} ({r.Certainty.ToWire()})").ToList();
                results.Add(new RelatedEntitySummary(entity.Key, entity.Kind, entity.Name, entity.ProjectId, entity.DocumentId,
                    $"{entity.SourceName}/{entity.DocumentPath}:{entity.StartLine}", lines));
                if (results.Count >= 5) return results;
            }
        }
        return results;
    }

    /// <summary>
    /// Hands the leading <see cref="SystemSettings.SearchRerankTopK"/> results (with their passage text) to the reranker and re-orders
    /// <paramref name="grouped"/> in place by its answer; the results after the top-k keep the fused order. Skipped when the page lies after
    /// the top-k (its order does not change) or there are fewer than two results; any failure of the reranker keeps the fused order.
    /// </summary>
    /// <returns>The info of the response, the chunks and the documents read for the candidates (reused for the page).</returns>
    private async Task<(SearchRerankInfo Info, Dictionary<long, ChunkRecord>? Chunks, Dictionary<long, DocumentRecord>? Documents)> RerankAsync(
        SearchRerankResolution resolution, string query, string mode, IReadOnlyList<string> projects, List<FusedHit> grouped, int page, int pageSize,
        SystemSettings settings, Dictionary<long, DocumentRecord>? known, HashSet<string> authorized, CancellationToken cancellationToken)
    {
        if (resolution.Reranker is not { } reranker)
            return (new SearchRerankInfo { Status = SearchRerankStatuses.Skipped, Reason = SearchRerankReasons.MixedSelection }, null, known);
        SearchRerankInfo Skipped(string reason, int candidates = 0) => new()
        {
            Status = SearchRerankStatuses.Skipped, Reranker = reranker.Key, Name = reranker.Extension.DisplayName, Candidates = candidates, Reason = reason,
        };
        var topK = Math.Clamp(settings.SearchRerankTopK, SearchRerankLimits.MinTopK, SearchRerankLimits.MaxTopK);
        if (grouped.Count < 2) return (Skipped(SearchRerankReasons.TooFewResults), null, known);
        if ((page - 1) * pageSize >= topK) return (Skipped(SearchRerankReasons.BeyondTopK), null, known);

        var top = grouped.Take(topK).ToList();
        var chunks = (await reader.GetChunksAsync(top.Select(h => h.ChunkId).ToList(), cancellationToken)).ToDictionary(c => c.Id);
        var documents = known ?? [];
        var missing = top.Select(h => h.DocumentId).Distinct().Where(id => !documents.ContainsKey(id)).ToList();
        if (missing.Count > 0)
            foreach (var document in await reader.GetDocumentsAsync(missing, cancellationToken)) documents.TryAdd(document.Id, document);
        var candidates = new List<SearchRerankCandidate>(top.Count);
        var byId = new Dictionary<string, FusedHit>(top.Count, StringComparer.Ordinal);
        for (var i = 0; i < top.Count; i++)
        {
            var hit = top[i];
            // Only passages of the authorized projects leave the search (also towards a plugin).
            if (!chunks.TryGetValue(hit.ChunkId, out var chunk) || !documents.TryGetValue(hit.DocumentId, out var document) || !authorized.Contains(document.ProjectId)) continue;
            var id = hit.ChunkId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            byId[id] = hit;
            candidates.Add(new SearchRerankCandidate
            {
                Id = id, ChunkId = chunk.Id, DocumentId = document.Id, ProjectId = document.ProjectId, Source = document.SourceName, Path = document.Path,
                Title = document.Title, Kind = document.Kind, HeadingPath = chunk.HeadingPath, StartLine = chunk.StartLine, EndLine = chunk.EndLine,
                Text = chunk.Text.Length > SearchRerankLimits.MaxCandidateTextCharacters ? chunk.Text[..SearchRerankLimits.MaxCandidateTextCharacters] : chunk.Text,
                FusedScore = hit.Score, FusedRank = i + 1, MatchedByKeyword = hit.Keyword, MatchedBySemantic = hit.Semantic,
            });
        }
        if (candidates.Count < 2) return (Skipped(SearchRerankReasons.TooFewResults, candidates.Count), chunks, documents);

        var timeLimit = TimeSpan.FromMilliseconds(Math.Clamp(settings.SearchRerankTimeoutMs, SearchRerankLimits.MinTimeoutMs, SearchRerankLimits.MaxTimeoutMs));
        var outcome = await reranking!.RerankAsync(reranker, new SearchRerankRequest(query, mode, projects, candidates, timeLimit), cancellationToken);
        var info = new SearchRerankInfo
        {
            Status = outcome.Applied ? SearchRerankStatuses.Applied : SearchRerankStatuses.Fallback, Reranker = reranker.Key, Name = reranker.Extension.DisplayName,
            Candidates = candidates.Count, DurationMs = outcome.DurationMs, Reason = outcome.FallbackReason,
        };
        if (outcome.Order is not { } order) return (info, chunks, documents);
        // The reranked candidates take the leading positions in the reranker's order; the top-k hits without a candidate (not readable) and
        // the rest follow unchanged.
        var reordered = new List<FusedHit>(grouped.Count);
        foreach (var id in order)
        {
            var hit = byId[id];
            hit.Reranked = true;
            hit.RerankScore = outcome.Scores.TryGetValue(id, out var score) ? Math.Round(score, 6) : null;
            reordered.Add(hit);
        }
        reordered.AddRange(top.Where(h => !h.Reranked));
        reordered.AddRange(grouped.Skip(top.Count));
        grouped.Clear();
        grouped.AddRange(reordered);
        return (info, chunks, documents);
    }

    private static SearchResponse Empty(string query, string mode, int page, int pageSize, List<string> warnings, Stopwatch stopwatch) => new()
    {
        Query = query, ModeRequested = mode, ModeUsed = mode, Page = page, PageSize = pageSize, Warnings = warnings, ElapsedMs = stopwatch.ElapsedMilliseconds,
    };

    internal sealed class FusedHit(long chunkId, long documentId)
    {
        public long ChunkId { get; } = chunkId;
        public long DocumentId { get; } = documentId;
        public double Score { get; set; }
        public bool Keyword { get; set; }
        public bool Semantic { get; set; }
        public int OtherMatches { get; set; }
        public bool Reranked { get; set; }
        public double? RerankScore { get; set; }
    }
}
