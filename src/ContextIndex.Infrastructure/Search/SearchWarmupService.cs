// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Search;

/// <summary>What one warm-up prepared (logs, tests).</summary>
/// <param name="Projects">Enabled projects whose databases the keyword search opened.</param>
/// <param name="Models">Local ONNX models loaded.</param>
/// <param name="SkippedModels">Local ONNX models not loaded: not installed, or not enough free memory.</param>
/// <param name="VectorCaches">Loaded models whose projects' vectors were loaded too (not with too little free memory for them).</param>
public sealed record SearchWarmupResult(int Projects, int Models, int SkippedModels, int VectorCaches, TimeSpan Elapsed);

/// <summary>
/// Prepares the first search in the background once the web host or the stdio MCP server has started, so that it does not pay for everything that is loaded
/// lazily: the project databases and their full-text indexes, the database queries and the compiled code of the search (one keyword
/// search over the enabled projects, through a search service that records no usage), and, with <see cref="SearchWarmUpMode.Auto"/>,
/// the local ONNX embedding models the projects use (session and tokenizer) and their vectors (SQLite: the in-memory vector cache;
/// PostgreSQL: the pgvector index pages).
/// <list type="bullet">
/// <item>Startup and requests never wait for it: it starts after the host reported "started", runs at most
/// <see cref="Budget"/>, and a search that needs something still being loaded shares that load instead of starting another one.</item>
/// <item>Any hardware: a model is only loaded when the machine has at least <see cref="MinimumTotalMemory"/> and enough free memory for
/// it, and its vectors only when there is enough for them too (<see cref="EnoughMemory"/>), otherwise only the keyword part runs;
/// <see cref="SearchWarmUpMode.Keyword"/> never loads models or vectors and <see cref="SearchWarmUpMode.Off"/> switches it off
/// (<c>ContextIndex:Search:WarmUp</c>).</item>
/// <item>Only configured models: the models of enabled profiles that enabled projects use; models of embedding servers (Ollama,
/// OpenAI-compatible) are never called, nothing is downloaded. The vector cache is dropped again after the usual idle time.</item>
/// </list>
/// </summary>
public sealed class SearchWarmupService(
    IServiceScopeFactory scopes,
    IHostApplicationLifetime lifetime,
    ContextIndexOptions options,
    IEmbeddingService embeddings,
    ILogger<SearchWarmupService> logger) : BackgroundService
{
    /// <summary>The warm-up stops after this long (a slow disk or a very large index); the first search loads the rest.</summary>
    public static readonly TimeSpan Budget = TimeSpan.FromMinutes(3);
    /// <summary>Machines with less memory never load a model ahead of the first semantic search.</summary>
    public const long MinimumTotalMemory = 4L * 1024 * 1024 * 1024;
    /// <summary>Free memory that must remain after loading a model (about twice its files).</summary>
    public const long FreeMemoryReserve = 1L * 1024 * 1024 * 1024;
    /// <summary>A common word: the keyword search finds results, so building them is prepared too. It is never recorded.</summary>
    internal const string Query = "the";

    /// <summary>The last warm-up, null before it finished (diagnostics, tests).</summary>
    public SearchWarmupResult? LastResult { get; private set; }

    /// <summary>Total and used physical memory of the machine (or container limit) in bytes; replaceable by tests.</summary>
    internal Func<(long Total, long Used)> Memory { get; set; } = () =>
    {
        var info = GC.GetGCMemoryInfo();
        return (info.TotalAvailableMemoryBytes, info.MemoryLoadBytes);
    };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var mode = options.Search.WarmUp;
        if (mode == SearchWarmUpMode.Off) return;
        if (!await StartedAsync(stoppingToken)) return;
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        budget.CancelAfter(Budget);
        try
        {
            LastResult = await WarmUpAsync(mode, budget.Token);
            logger.LogInformation("Search warm-up: {Projects} project(s), {Models} embedding model(s) loaded ({Vectors} with vectors), {Skipped} skipped, {Seconds:0.0} s",
                LastResult.Projects, LastResult.Models, LastResult.VectorCaches, LastResult.SkippedModels, LastResult.Elapsed.TotalSeconds);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host shutdown.
        }
        catch (Exception ex)
        {
            // Best effort: whatever was not prepared is loaded by the first search, as without the warm-up.
            logger.LogInformation(ex, "Search warm-up stopped early; the first search loads what is missing");
        }
    }

    /// <summary>Waits until the host started serving (never delays startup); false when it stops before.</summary>
    private async Task<bool> StartedAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var onStarted = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        using var onStopping = stoppingToken.Register(() => started.TrySetCanceled(stoppingToken));
        try
        {
            await started.Task;
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    internal async Task<SearchWarmupResult> WarmUpAsync(SearchWarmUpMode mode, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        using var scope = scopes.CreateScope();
        var services = scope.ServiceProvider;
        var administrator = AccessScope.LocalAdministrator("warm-up");
        var projects = await services.GetRequiredService<ProjectScopeService>().ResolveAsync(administrator, null, false, cancellationToken);
        if (projects.Count == 0 || mode == SearchWarmUpMode.Off) return new SearchWarmupResult(projects.Count, 0, 0, 0, stopwatch.Elapsed);

        // The keyword part of a real search over every enabled project, with a search service that records no usage.
        var search = ActivatorUtilities.CreateInstance<SearchService>(services, NoUsage.Instance);
        await search.SearchAsync(administrator, new SearchRequest { Query = Query, Mode = SearchModes.Keyword, PageSize = 5, Rerank = false }, cancellationToken);
        if (mode != SearchWarmUpMode.Auto) return new SearchWarmupResult(projects.Count, 0, 0, 0, stopwatch.Elapsed);

        // Local ONNX models of the projects (one per model key) with their projects' vectors.
        var groups = new Dictionary<string, (OnnxEmbeddingProvider Provider, List<string> Projects)>(StringComparer.Ordinal);
        foreach (var project in projects)
        {
            if (MeteredEmbeddingProvider.Unwrap(await embeddings.GetProviderForProjectAsync(project, cancellationToken)) is not OnnxEmbeddingProvider provider) continue;
            if (!groups.TryGetValue(provider.ModelKey, out var group)) groups[provider.ModelKey] = group = (provider, []);
            group.Projects.Add(project);
        }
        int loaded = 0, skipped = 0, vectorCaches = 0;
        if (groups.Count == 0) return new SearchWarmupResult(projects.Count, 0, 0, 0, stopwatch.Elapsed);
        var reader = services.GetRequiredService<IKnowledgeIndexReader>();
        var statistics = (await reader.GetStatisticsAsync(groups.Values.SelectMany(g => g.Projects).ToList(), cancellationToken))
            .ToDictionary(s => s.ProjectId, StringComparer.Ordinal);
        foreach (var (modelKey, (provider, modelProjects)) in groups)
        {
            // The session and its buffers take about twice the model's files.
            var modelBytes = 2 * DirectoryBytes(provider.ModelDirectory);
            if (!(await provider.CheckAvailabilityAsync(cancellationToken)).Available || !EnoughMemory(modelBytes))
            {
                skipped++;
                logger.LogDebug("Search warm-up skips the embedding model {Model} (not installed or not enough free memory)", modelKey);
                continue;
            }
            // The in-memory vectors (SQLite) take about one byte per dimension and vector plus bookkeeping.
            var vectors = modelProjects.Sum(p => statistics.GetValueOrDefault(p)?.EmbeddingsByModel
                .Where(m => string.Equals(m.Key, modelKey, StringComparison.Ordinal)).Sum(m => m.Count) ?? 0);
            var withVectors = provider.Dimensions > 0 && EnoughMemory(modelBytes + vectors * (provider.Dimensions + VectorOverheadBytes));
            // The model and the vectors load at the same time (on a large project each takes many seconds).
            var embed = provider.EmbedAsync([Query], EmbeddingPurpose.Query, cancellationToken);
            var load = withVectors
                ? Task.Run(() => reader.PrepareVectorSearchAsync(new VectorSearchRequest(modelKey, [], new KnowledgeFilter { ProjectIds = modelProjects }, 5)
                    { Failures = new PartialFailureCollector() }, cancellationToken), cancellationToken)
                : Task.CompletedTask;
            await Task.WhenAll(embed, load);
            loaded++;
            if (withVectors) vectorCaches++;
        }
        return new SearchWarmupResult(projects.Count, loaded, skipped, vectorCaches, stopwatch.Elapsed);
    }

    /// <summary>Bookkeeping per cached vector beyond its int8 values (scale, text hash, ids).</summary>
    private const long VectorOverheadBytes = 64;

    /// <summary>
    /// <paramref name="bytes"/> are only loaded ahead of time when the machine has at least <see cref="MinimumTotalMemory"/> and keeps
    /// <see cref="FreeMemoryReserve"/> free beyond them.
    /// </summary>
    internal bool EnoughMemory(long bytes)
    {
        var (total, used) = Memory();
        if (total < MinimumTotalMemory) return false;
        var free = total - Math.Clamp(used, 0, total);
        return free >= FreeMemoryReserve + Math.Max(0, bytes);
    }

    private static long DirectoryBytes(string path)
    {
        try
        {
            return Directory.Exists(path)
                ? new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Sum(f => f.Length)
                : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>The warm-up search is not a user's search: it is not recorded in the usage statistics.</summary>
    private sealed class NoUsage : IUsageRecorder
    {
        public static readonly NoUsage Instance = new();
        public void Record(UsageEvent usageEvent)
        {
        }
    }
}
