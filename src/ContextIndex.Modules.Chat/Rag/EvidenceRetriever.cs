// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Chat.Rag;

/// <summary>Evidence for one question plus what the retrieval had to report.</summary>
public sealed record RetrievalResult(IReadOnlyList<ChatEvidence> Evidence, IReadOnlyList<string> Warnings, IReadOnlyList<string> ProjectsSearched,
    int Candidates, long ElapsedMs);

/// <summary>Limits of one retrieval.</summary>
public sealed record RetrievalLimits(int MaxEvidence, int BudgetTokens, bool RelationshipExpansion, Func<string, int>? CountTokens = null)
{
    /// <summary>The question is about the projects in general ("all my projects"): every project with a hit gets a passage, also a weak one.</summary>
    public bool Broad { get; init; }
}

/// <summary>
/// Retrieval for the chat: the existing hybrid search (keyword + semantic, federated over the authorized projects, partial results
/// reported) supplies ranked passages; passages that define entities named in the question and, one hop further, the entities they
/// relate to are added (bounded relationship expansion over verified/documented relations); duplicates and overlapping line ranges are
/// removed; secret-like values are redacted; the evidence is cut to the token budget. It only reads, and only from
/// <paramref name="projects"/> - the projects already authorized for the caller (every passage is checked again).
/// <para>
/// Several projects are balanced: one large project must not crowd out the small ones. Projects that the federated ranking left without a
/// passage are searched on their own (bounded: at most <see cref="MaxBalancedProjects"/> projects, a few results each), and every project's
/// best passage that matches the question's words (keyword or hybrid match; any passage for broad questions about all projects) is placed
/// before the rest of the ranking, so it fits into the evidence limit.
/// </para>
/// </summary>
public sealed class EvidenceRetriever(SearchService search, IKnowledgeIndexReader reader, ILogger<EvidenceRetriever> logger,
    ContextIndex.Modules.Knowledge.Attachments.AttachmentLookup? attachments = null, ContextIndex.Core.Usage.FeatureUsageCounters? featureUsage = null)
{
    private const int MaxPerDocument = 2;
    private const int MaxExpansions = 4;
    private const int MinTruncatedTokens = 120;
    /// <summary>Projects searched on their own when the federated ranking has no passage of them.</summary>
    public const int MaxBalancedProjects = 8;

    public async Task<RetrievalResult> RetrieveAsync(AccessScope scope, string question, QuestionAnalysis analysis, IReadOnlyList<string> projects,
        RetrievalLimits limits, CancellationToken cancellationToken)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        var authorized = projects.Where(scope.CanRead).ToHashSet(StringComparer.Ordinal);
        var warnings = new List<string>();
        if (authorized.Count == 0) return new RetrievalResult([], ["No readable projects match the conversation scope."], [], 0, started.ElapsedMilliseconds);

        var response = await search.SearchAsync(scope, new SearchRequest
        {
            Query = analysis.RetrievalQuery, Mode = SearchModes.Hybrid, Projects = authorized.ToList(), GroupByDocument = false,
            IncludeRelatedEntities = limits.RelationshipExpansion, PageSize = Math.Min(50, limits.MaxEvidence * 3),
        }, cancellationToken);
        warnings.AddRange(response.Warnings);

        var candidates = new List<Candidate>();
        var chunkIds = response.Results.Where(r => authorized.Contains(r.ProjectId)).Select(r => r.ChunkId).Distinct().ToList();
        var chunks = (await reader.GetChunksAsync(chunkIds, cancellationToken)).ToDictionary(c => c.Id);
        foreach (var result in response.Results)
        {
            if (!authorized.Contains(result.ProjectId) || !chunks.TryGetValue(result.ChunkId, out var chunk)) continue;
            candidates.Add(new Candidate(result.ProjectId, result.ProjectName, result.DocumentId, chunk.Id, result.Source, result.Path, result.Title,
                chunk.HeadingPath, chunk.StartLine, chunk.EndLine, chunk.Text, result.MatchedBy, result.Score, result.Branch, result.Commit, result.Uncommitted, null));
        }
        if (authorized.Count > 1)
        {
            try
            {
                candidates = await BalanceAsync(scope, analysis, authorized, candidates, limits, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogInformation(ex, "Balancing the passages of several projects was skipped");
            }
        }

        if (limits.RelationshipExpansion)
        {
            try
            {
                candidates.AddRange(await ExpandAsync(analysis, response, authorized, candidates, cancellationToken));
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // Context only: an unavailable project database must not fail the question.
                logger.LogInformation(ex, "Relationship expansion skipped");
            }
        }

        var selected = Select(candidates, limits, warnings);
        if (attachments is not null && selected.Count > 0) selected = await DecorateAttachmentsAsync(selected, authorized, cancellationToken);
        return new RetrievalResult(selected, warnings.Distinct(StringComparer.Ordinal).ToList(), response.ProjectsSearched, candidates.Count, started.ElapsedMilliseconds);
    }

    /// <summary>
    /// The attachments of the selected passages (the passage of a PDF, Office file or image; the images and files a Markdown or HTML passage shows
    /// or links), so the chat lists them with the answer. Context only: a failure leaves the evidence as it is.
    /// </summary>
    private async Task<List<ChatEvidence>> DecorateAttachmentsAsync(List<ChatEvidence> selected, IReadOnlyCollection<string> authorized, CancellationToken cancellationToken)
    {
        try
        {
            var documents = await reader.GetDocumentsAsync(selected.Select(e => e.DocumentId).Distinct().ToList(), cancellationToken);
            var passages = selected.Select(e => new ContextIndex.Modules.Knowledge.Attachments.AttachmentPassage(e.DocumentId, e.StartLine, e.EndLine, e.HeadingPath)).ToList();
            var found = await attachments!.DecorateAsync(authorized, documents.Where(d => authorized.Contains(d.ProjectId)).ToList(), passages, cancellationToken);
            if (found.Documents.Count == 0 && found.References.Count == 0) return selected;
            featureUsage?.Count(ContextIndex.Core.Usage.FeatureUsageKeys.Feature, "chat.attachment-sources");
            return selected.Select((e, i) => e with { Attachment = found.For(passages[i]), Attachments = found.ReferencesOf(passages[i]) }).ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(ex, "Attachments of the chat sources were not looked up");
            return selected;
        }
    }

    /// <summary>
    /// Searches the projects that have no candidate yet on their own and puts each project's best matching passage first (see the type's
    /// remarks).
    /// </summary>
    private async Task<List<Candidate>> BalanceAsync(AccessScope scope, QuestionAnalysis analysis, HashSet<string> authorized, List<Candidate> candidates,
        RetrievalLimits limits, CancellationToken cancellationToken)
    {
        var represented = candidates.Select(c => c.ProjectId).ToHashSet(StringComparer.Ordinal);
        var missing = authorized.Where(p => !represented.Contains(p)).OrderBy(p => p, StringComparer.Ordinal).Take(MaxBalancedProjects).ToList();
        var extra = new List<Candidate>();
        if (missing.Count > 0)
        {
            var perProject = Math.Clamp(limits.MaxEvidence / Math.Max(1, authorized.Count), 1, 2) + 1;
            using var gate = new SemaphoreSlim(3);
            var searches = missing.Select(async project =>
            {
                await gate.WaitAsync(cancellationToken);
                try
                {
                    var single = await search.SearchAsync(scope, new SearchRequest
                    {
                        Query = analysis.RetrievalQuery, Mode = SearchModes.Hybrid, Projects = [project], GroupByDocument = false, IncludeRelatedEntities = false,
                        PageSize = perProject,
                    }, cancellationToken);
                    return single.Results.Where(r => r.ProjectId == project && authorized.Contains(r.ProjectId)).ToList();
                }
                finally
                {
                    gate.Release();
                }
            });
            var results = (await Task.WhenAll(searches)).SelectMany(r => r).ToList();
            var chunks = (await reader.GetChunksAsync(results.Select(r => r.ChunkId).Distinct().ToList(), cancellationToken)).ToDictionary(c => c.Id);
            foreach (var result in results)
            {
                if (!chunks.TryGetValue(result.ChunkId, out var chunk)) continue;
                extra.Add(new Candidate(result.ProjectId, result.ProjectName, result.DocumentId, chunk.Id, result.Source, result.Path, result.Title,
                    chunk.HeadingPath, chunk.StartLine, chunk.EndLine, chunk.Text, result.MatchedBy, result.Score, result.Branch, result.Commit, result.Uncommitted,
                    null));
            }
        }
        return Balance(candidates, extra, limits.Broad);
    }

    /// <summary>
    /// The federated ranking with each project's best passage moved to the front (in the order of the projects' best ranks). A passage found
    /// only by meaning (semantic) is a weak guess for another project and is only moved for broad questions.
    /// </summary>
    internal static List<Candidate> Balance(IReadOnlyList<Candidate> ranked, IReadOnlyList<Candidate> extra, bool broad)
    {
        var all = ranked.Concat(extra).ToList();
        var guaranteed = new List<Candidate>();
        foreach (var group in all.GroupBy(c => c.ProjectId, StringComparer.Ordinal))
        {
            var best = group.FirstOrDefault(c => broad || c.MatchedBy is SearchModes.Keyword or SearchModes.Hybrid);
            if (best is not null) guaranteed.Add(best);
        }
        if (guaranteed.Count <= 1) return all;
        return guaranteed.Concat(all.Where(c => !guaranteed.Contains(c))).ToList();
    }

    /// <summary>Dedupe, per-document cap, redaction, numbering and the token budget.</summary>
    internal static List<ChatEvidence> Select(IReadOnlyList<Candidate> candidates, RetrievalLimits limits, List<string> warnings)
    {
        var count = limits.CountTokens ?? Runtime.TokenEstimator.Estimate;
        var selected = new List<ChatEvidence>();
        var perDocument = new Dictionary<long, List<(int Start, int End)>>();
        var used = 0;
        var truncatedAny = false;
        foreach (var candidate in candidates)
        {
            if (selected.Count >= limits.MaxEvidence) break;
            if (string.IsNullOrWhiteSpace(candidate.Text)) continue;
            if (!perDocument.TryGetValue(candidate.DocumentId, out var ranges)) perDocument[candidate.DocumentId] = ranges = [];
            if (ranges.Count >= MaxPerDocument || ranges.Any(r => r.Start <= candidate.EndLine && candidate.StartLine <= r.End)) continue;
            string text;
            bool redacted;
            try
            {
                text = SecretRedactor.Redact(candidate.Text, out redacted);
            }
            catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
            {
                continue; // Never risk an unredacted passage.
            }
            var tokens = count(text);
            var truncated = false;
            var endLine = candidate.EndLine;
            if (used + tokens > limits.BudgetTokens)
            {
                var remaining = limits.BudgetTokens - used;
                if (remaining < MinTruncatedTokens) { truncatedAny = true; break; }
                (text, endLine) = Truncate(text, candidate.StartLine, remaining, count);
                tokens = count(text);
                truncated = truncatedAny = true;
            }
            ranges.Add((candidate.StartLine, endLine));
            used += tokens;
            selected.Add(new ChatEvidence
            {
                Id = ContextIndex.Modules.Knowledge.CitationFormatter.PassageId(selected.Count + 1), ProjectId = candidate.ProjectId, ProjectName = candidate.ProjectName, DocumentId = candidate.DocumentId,
                ChunkId = candidate.ChunkId, Source = candidate.Source, Path = candidate.Path, Title = candidate.Title, HeadingPath = candidate.HeadingPath,
                StartLine = candidate.StartLine, EndLine = endLine, Text = text, MatchedBy = candidate.MatchedBy, Score = candidate.Score,
                Branch = candidate.Branch, Commit = candidate.Commit, Uncommitted = candidate.Uncommitted, Reason = candidate.Reason,
                EstimatedTokens = tokens, Truncated = truncated, Redacted = redacted,
            });
            if (truncated) break;
        }
        if (truncatedAny) warnings.Add("Some retrieved passages did not fit into the evidence budget and were shortened or left out.");
        return selected;
    }

    /// <summary>Cuts a passage at a line boundary so that it fits <paramref name="budget"/> tokens.</summary>
    private static (string Text, int EndLine) Truncate(string text, int startLine, int budget, Func<string, int> count)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var keep = lines.Length;
        // The most lines that fit (a binary search; cutting a quarter at a time could drop far more than needed).
        int low = 1, high = lines.Length;
        while (low < high)
        {
            var mid = (low + high + 1) / 2;
            if (count(string.Join('\n', lines[..mid])) <= budget) low = mid; else high = mid - 1;
        }
        keep = low;
        var result = string.Join('\n', lines[..keep]);
        if (count(result) > budget) result = result[..Math.Max(1, Math.Min(result.Length, budget * 3))];
        return (result, startLine + keep - 1);
    }

    /// <summary>
    /// Entities named in the question (identifiers, else the search's related entities): the passage that defines each, and for up to two of
    /// its verified/documented relations the passage that defines the related entity.
    /// </summary>
    private async Task<List<Candidate>> ExpandAsync(QuestionAnalysis analysis, SearchResponse response, HashSet<string> authorized,
        IReadOnlyList<Candidate> existing, CancellationToken cancellationToken)
    {
        var projects = authorized.ToList();
        var names = analysis.Identifiers.Select(i => i.Contains('.') ? i[(i.LastIndexOf('.') + 1)..] : i).Where(n => n.Length >= 3).ToList();
        foreach (var related in response.RelatedEntities.Take(3))
            if (!names.Contains(related.Name, StringComparer.OrdinalIgnoreCase)) names.Add(related.Name);
        var result = new List<Candidate>();
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in names.Distinct(StringComparer.OrdinalIgnoreCase).Take(3))
        {
            if (result.Count >= MaxExpansions) break;
            var entities = await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = projects, ExactName = name, Limit = 5 }, cancellationToken);
            var entity = entities.Where(e => authorized.Contains(e.ProjectId) && e.Kind is not (EntityKinds.Document or EntityKinds.Section or EntityKinds.DiagramNode or EntityKinds.JsonValue))
                .OrderBy(e => e.Certainty).FirstOrDefault();
            if (entity is null || !seenKeys.Add(entity.ProjectId + "|" + entity.Key)) continue;
            if (await DefiningPassageAsync(entity, $"defines {entity.Kind} {entity.Name}", existing.Concat(result), authorized, cancellationToken) is { } definition)
                result.Add(definition);
            var relations = await reader.GetRelationsAsync(new RelationQuery
            {
                ProjectIds = projects, Keys = [entity.Key], Direction = RelationDirection.Outgoing, MaxCertainty = Certainty.Documented, Limit = 20,
            }, cancellationToken);
            foreach (var relation in relations.Where(r => r.Kind != RelationKinds.Contains && r.ResolvedKey is not null
                                                          && authorized.Contains(r.ResolvedProjectId ?? r.ProjectId)).Take(2))
            {
                if (result.Count >= MaxExpansions) break;
                var targets = await reader.FindEntitiesAsync(new EntityQuery
                {
                    ProjectIds = [relation.ResolvedProjectId ?? relation.ProjectId], Keys = [relation.ResolvedKey!], Limit = 1,
                }, cancellationToken);
                var target = targets.FirstOrDefault(t => authorized.Contains(t.ProjectId));
                if (target is null || !seenKeys.Add(target.ProjectId + "|" + target.Key)) continue;
                if (await DefiningPassageAsync(target, $"{entity.Name} {relation.Kind} {target.Name}", existing.Concat(result), authorized, cancellationToken) is { } passage)
                    result.Add(passage);
            }
        }
        return result;
    }

    private async Task<Candidate?> DefiningPassageAsync(EntityRecord entity, string reason, IEnumerable<Candidate> existing, HashSet<string> authorized,
        CancellationToken cancellationToken)
    {
        if (existing.Any(c => c.DocumentId == entity.DocumentId && c.StartLine <= entity.StartLine && entity.StartLine <= c.EndLine)) return null;
        var document = await reader.GetDocumentAsync(entity.DocumentId, includeContent: false, cancellationToken);
        if (document is null || !authorized.Contains(document.ProjectId)) return null;
        var chunks = await reader.GetDocumentChunksAsync(entity.DocumentId, cancellationToken);
        var chunk = chunks.FirstOrDefault(c => c.StartLine <= entity.StartLine && entity.StartLine <= c.EndLine)
                    ?? chunks.OrderBy(c => Math.Abs(c.StartLine - entity.StartLine)).FirstOrDefault();
        if (chunk is null) return null;
        return new Candidate(document.ProjectId, null, document.Id, chunk.Id, document.SourceName, document.Path, document.Title, chunk.HeadingPath,
            chunk.StartLine, chunk.EndLine, chunk.Text, "relationship", 0, document.GitBranch,
            document.GitCommit is { Length: > 12 } c ? c[..12] : document.GitCommit, document.Uncommitted, reason);
    }

    internal sealed record Candidate(string ProjectId, string? ProjectName, long DocumentId, long ChunkId, string Source, string Path, string? Title,
        string? HeadingPath, int StartLine, int EndLine, string Text, string MatchedBy, double Score, string? Branch, string? Commit, bool Uncommitted,
        string? Reason);
}
