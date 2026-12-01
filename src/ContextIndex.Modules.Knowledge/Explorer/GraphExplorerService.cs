// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Knowledge.Explorer;

/// <summary>Per-request state shared by the explorer views.</summary>
internal sealed class ExplorerContext
{
    public required AccessScope Scope { get; init; }
    public required IReadOnlyList<string> ProjectIds { get; init; }
    public required IReadOnlyDictionary<string, string> ProjectNames { get; init; }
    public required Certainty MaxCertainty { get; init; }
    public required EvidenceFilter? Evidence { get; init; }
    public required int Depth { get; init; }
    public required int MaxNodes { get; init; }
    public required int MaxEdges { get; init; }
    public required ExplorerRequest Request { get; init; }
    public Stopwatch Stopwatch { get; } = Stopwatch.StartNew();
    public PartialFailureCollector Failures { get; } = new();
    public IReadOnlyList<SearchedProject> Projects { get; set; } = [];
    public long Generation { get; init; }
    public HashSet<string>? RelationKinds { get; init; }
    public HashSet<string>? NodeKinds { get; init; }
    public RelationDirection Direction { get; init; } = RelationDirection.Both;

    public string ProjectName(string projectId) => ProjectNames.GetValueOrDefault(projectId) ?? projectId;
}

/// <summary>
/// The architecture and graph explorer: file graph, architecture map, knowledge graph and cross-project map. Every view is
/// bounded (depth, node, edge and scan limits), lazily expandable (the client sends the nodes to expand), cancellable, and
/// built from indexed, source-backed facts only. Every project is authorized individually and read from its own database;
/// entities of different projects are never merged by name — they connect only through relations that the linker resolved
/// across a project link.
/// </summary>
public sealed partial class GraphExplorerService(
    IKnowledgeIndexReader reader,
    ProjectScopeService projectScope,
    ISettingsStore settingsStore,
    IUsageRecorder usage,
    IProjectsDb projectsDb,
    IMemoryCache cache,
    ILogger<GraphExplorerService> logger,
    IProjectStorageDirectory? storageDirectory = null)
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(90);

    /// <summary>Builds one view. Results of identical requests are cached briefly per caller and knowledge generation.</summary>
    public async Task<ExplorerGraph> GetAsync(AccessScope scope, string view, ExplorerRequest request, CancellationToken cancellationToken)
    {
        if (!ExplorerViews.IsValid(view)) throw new ArgumentException($"Unknown view '{view}'. Use {string.Join(", ", ExplorerViews.All)}.");
        if (request.Expand is { Count: > ExplorerLimits.MaxExpansions })
            throw new ArgumentException(ServiceMessages.Format(ServiceMessages.ExplorerTooManyExpansions, ExplorerLimits.MaxExpansions));
        var context = await CreateContextAsync(scope, view, request, cancellationToken);
        var cacheKey = view == ExplorerViews.CrossProject ? null : CacheKey(scope, view, context);
        if (cacheKey is not null && cache.TryGetValue(cacheKey, out ExplorerGraph? cached) && cached is not null) return cached;

        var graph = view switch
        {
            ExplorerViews.Files => await BuildFileGraphAsync(context, cancellationToken),
            ExplorerViews.Architecture => await BuildArchitectureAsync(context, cancellationToken),
            ExplorerViews.Knowledge => await BuildKnowledgeGraphAsync(context, cancellationToken),
            _ => await BuildCrossProjectAsync(context, cancellationToken),
        };
        usage.Record(new UsageEvent
        {
            Channel = scope.Channel, Operation = "graph_explorer_" + view.Replace('-', '_'), UserId = scope.UserId,
            ProjectId = context.ProjectIds.Count == 1 ? context.ProjectIds[0] : null,
            DurationMs = (int)graph.ElapsedMs, ResultCount = graph.Nodes.Count,
        });
        // Partial results (a project's database failed) are not cached: the next request retries.
        if (cacheKey is not null && !graph.Partial)
            cache.Set(cacheKey, graph, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheDuration, Size = 1 });
        return graph;
    }

    /// <summary>Mermaid flowchart of a view (groups become subgraphs).</summary>
    public async Task<string> GetMermaidAsync(AccessScope scope, string view, ExplorerRequest request, CancellationToken cancellationToken) =>
        ExplorerMermaid.Render(await GetAsync(scope, view, request, cancellationToken));

    private async Task<ExplorerContext> CreateContextAsync(AccessScope scope, string view, ExplorerRequest request, CancellationToken cancellationToken)
    {
        var settings = await settingsStore.GetAsync(cancellationToken);
        // Every requested project is authorized individually (unknown or unreadable ones are reported as not found).
        var projects = await projectScope.ResolveAsync(scope, request.Projects, false, cancellationToken);
        var filter = new GraphFilter
        {
            Branch = request.Branch, ApprovedOnly = request.ApprovedOnly, CommittedOnly = request.CommittedOnly, MinimumCertainty = request.MinimumCertainty,
        };
        var direction = request.Direction?.Trim().ToLowerInvariant() switch
        {
            null or "" or "both" => RelationDirection.Both,
            "outgoing" or "downstream" => RelationDirection.Outgoing,
            "incoming" or "upstream" => RelationDirection.Incoming,
            _ => throw new ArgumentException(ServiceMessages.ExplorerDirectionInvalid),
        };
        var maxNodes = Math.Clamp(request.MaxNodes ?? Math.Max(settings.GraphDefaultNodeLimit, view == ExplorerViews.Knowledge ? 100 : 150), 1, settings.GraphMaxNodeLimit);
        var maxEdges = Math.Clamp(request.MaxEdges ?? maxNodes * 4, 1, Math.Max(4, settings.GraphMaxNodeLimit * 4));
        var depthDefault = view == ExplorerViews.Knowledge ? Math.Min(2, settings.GraphDefaultDepth) : 1;
        var names = await projectScope.GetNamesAsync(projects, cancellationToken);
        return new ExplorerContext
        {
            Scope = scope, ProjectIds = projects, ProjectNames = names, Request = request,
            MaxCertainty = GraphFilters.MaxCertainty(filter), Evidence = GraphFilters.Evidence(filter),
            Depth = Math.Clamp(request.Depth ?? depthDefault, 1, settings.GraphMaxDepth), MaxNodes = maxNodes, MaxEdges = maxEdges,
            Generation = await reader.GetGenerationAsync(cancellationToken),
            RelationKinds = Normalize(request.RelationKinds), NodeKinds = Normalize(request.EntityKinds), Direction = direction,
        };
    }

    private static HashSet<string>? Normalize(IReadOnlyList<string>? values) =>
        values is { Count: > 0 } ? values.Select(v => v.Trim().ToLowerInvariant()).Where(v => v.Length > 0).ToHashSet(StringComparer.Ordinal) : null;

    private static string CacheKey(AccessScope scope, string view, ExplorerContext context)
    {
        // The caller's readable projects are part of the key: a permission change never serves a cached graph.
        var json = JsonSerializer.Serialize(new
        {
            view, context.Request, context.ProjectIds, user = scope.UserId, admin = scope.IsAdministrator,
            readable = context.ProjectIds.Where(scope.CanRead).Order(StringComparer.Ordinal).ToList(),
            context.Generation, context.MaxNodes, context.MaxEdges, context.Depth,
        });
        return "explorer:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }

    // ------------------------------------------------------------------ shared helpers

    /// <summary>The certainty used for display and filtering: relations resolved only by name across projects are potential (inferred).</summary>
    internal static Certainty EffectiveCertainty(RelationRecord relation) =>
        relation.Resolution == "name" && relation.ResolvedProjectId is not null && !string.Equals(relation.ResolvedProjectId, relation.ProjectId, StringComparison.Ordinal)
            ? CertaintyExtensions.Weakest(relation.Certainty, Certainty.Inferred)
            : relation.Certainty;

    /// <summary>A reference the linker could not resolve. Structural containment is never resolved by the linker (it is exact by construction).</summary>
    internal static bool IsUnresolved(RelationRecord relation) =>
        relation.Kind != RelationKinds.Contains && relation.ResolvedKey is null && relation.Resolution is "unresolved" or "ambiguous" or "pending" or "external";

    /// <summary>Relations of <paramref name="query"/> with links into unreadable projects redacted.</summary>
    private async Task<IReadOnlyList<RelationRecord>> RelationsAsync(AccessScope scope, RelationQuery query, CancellationToken cancellationToken) =>
        RelationVisibility.Redact(await reader.GetRelationsAsync(query, cancellationToken), scope);

    /// <summary>Relations for many keys, in batches, bounded by <paramref name="budget"/> rows overall.</summary>
    private async Task<List<RelationRecord>> RelationsBatchedAsync(ExplorerContext context, IReadOnlyCollection<string> projects, IEnumerable<string> keys,
        RelationDirection direction, IReadOnlyCollection<string>? kinds, Certainty maxCertainty, int budget, ExplorerGraphBuilder? builder, CancellationToken cancellationToken)
    {
        var result = new List<RelationRecord>();
        foreach (var batch in keys.Distinct(StringComparer.Ordinal).Chunk(ExplorerLimits.KeyBatch))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (result.Count >= budget)
            {
                if (builder is not null) builder.ScanLimitReached = true;
                break;
            }
            var rows = await RelationsAsync(context.Scope, new RelationQuery
            {
                ProjectIds = projects, Keys = batch, Direction = direction, Kinds = kinds, MaxCertainty = maxCertainty, Evidence = context.Evidence,
                Limit = Math.Min(20000, budget - result.Count + 1),
            }, cancellationToken);
            result.AddRange(rows);
        }
        if (result.Count > budget)
        {
            result.RemoveRange(budget, result.Count - budget);
            if (builder is not null) builder.ScanLimitReached = true;
        }
        return result;
    }

    /// <summary>Entity definitions of many keys in one project's database (batched), summarized per key.</summary>
    private async Task<Dictionary<string, EntitySummary>> SummariesAsync(IReadOnlyCollection<string> projects, IEnumerable<string> keys, EvidenceFilter? evidence,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, EntitySummary>(StringComparer.Ordinal);
        foreach (var batch in keys.Distinct(StringComparer.Ordinal).Chunk(ExplorerLimits.KeyBatch))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var records = await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = projects, Keys = batch, Evidence = evidence, Limit = 20000 }, cancellationToken);
            foreach (var summary in Mapping.Summarize(records)) result[summary.Key] = summary;
        }
        return result;
    }

    /// <summary>Runs a per-project step; a failing project database is reported (partial result) instead of failing the view.</summary>
    private async Task<T?> ForProjectAsync<T>(ExplorerContext context, string projectId, Func<Task<T>> action, CancellationToken cancellationToken) where T : class
    {
        try
        {
            return await action();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (ProjectStorageUnavailableException ex)
        {
            context.Failures.Add([projectId], ex.Message);
            return null;
        }
        catch (Exception ex) when (ex is not (ArgumentException or NotFoundException or AccessDeniedException or AmbiguousEntityException))
        {
            logger.LogWarning(ex, "Graph explorer query failed for project {Project}", projectId);
            context.Failures.Add([projectId], ServiceMessages.StorageQueryError);
            return null;
        }
    }

    private async Task<IReadOnlyList<SearchedProject>> DescribeProjectsAsync(ExplorerContext context, IEnumerable<string> projectIds, CancellationToken cancellationToken)
    {
        var ids = projectIds.Distinct(StringComparer.Ordinal).ToList();
        var storage = storageDirectory is null ? new Dictionary<string, ProjectStorageInfo>()
            : await storageDirectory.GetManyAsync(ids, cancellationToken);
        return ids.Select(p => new SearchedProject
        {
            Id = p, Name = context.ProjectName(p), Storage = storage.GetValueOrDefault(p)?.Label,
            Status = context.Failures.Contains(p) ? "failed" : "searched",
            Error = context.Failures.Failures.FirstOrDefault(f => f.ProjectId == p)?.Reason,
        }).ToList();
    }

    internal static string EntityId(string projectId, string key) => "e:" + projectId + "|" + key;

    internal static string ProjectNodeId(string projectId) => "p:" + projectId;

    /// <summary>Kind of an entity key (for unresolved targets without a definition).</summary>
    private static string KindOfKey(string key)
    {
        var prefix = EntityKey.KindPrefix(key);
        return prefix switch
        {
            "" => "unknown",
            "type" => EntityKinds.Class,
            "any" => "unknown",
            _ => prefix,
        };
    }

    private static string LabelOfKey(string key)
    {
        var name = EntityKey.ShortName(key);
        return name.Length == 0 ? key : name;
    }

    internal static bool IsGroupKind(string category) =>
        category is ExplorerCategories.Directory or ExplorerCategories.Source or ExplorerCategories.Project or ExplorerCategories.Module;
}
