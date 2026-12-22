// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Events;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>
/// The <c>vector-search</c> extension point in the search path. A semantic search goes to the backend selected for its projects when the same
/// backend is selected for every project of the search and is ready for each; the backend answers with text hashes (four times the requested
/// number, so the filters still find enough), the stores map them to chunks with every filter applied. Otherwise - and whenever the backend
/// fails or exceeds <see cref="SearchTimeout"/> - the built-in search answers. It also keeps the backends' indexes current: it prepares a
/// project when the backend is selected and after each indexing run of the project.
/// </summary>
public sealed class VectorSearchDispatcher(IExtensionPointResolver resolver, IServiceScopeFactory scopes, ILogger<VectorSearchDispatcher> logger,
    ExtensionUsageMeter? meter = null) : IVectorSearchDispatcher, IDomainEventHandler<IndexRunCompleted>
{
    public static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(10);
    private readonly ConcurrentDictionary<string, Task> preparing = new(StringComparer.Ordinal);

    public async Task<IReadOnlyList<ChunkScore>?> TrySearchAsync(VectorSearchRequest request, CancellationToken cancellationToken)
    {
        var projects = request.Filter.ProjectIds.ToList();
        if (projects.Count == 0) return null;
        var backends = projects.Select(p => resolver.Resolve<IVectorSearchBackend>(PluginExtensionPoints.VectorSearch, p)).ToList();
        if (backends.Any(b => b is null) || backends.Select(b => b!.Key).Distinct(StringComparer.Ordinal).Count() != 1) return null;
        var backend = backends[0]!;
        try
        {
            if (projects.Any(p => backend.Extension.GetReadiness(new VectorSearchTarget(p, request.ModelKey)) != VectorBackendReadiness.Ready))
            {
                meter?.Count("vector-search.backend.not-ready");
                return null;
            }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(SearchTimeout);
            var query = new VectorSearchQuery(request.ModelKey, request.Vector, projects, Math.Clamp(request.Limit * 4, 1, 8000));
            var hits = await Task.Run(() => backend.Extension.SearchAsync(query, timeout.Token), timeout.Token).WaitAsync(timeout.Token);
            var scores = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var hit in hits ?? [])
                if (hit is { TextHash.Length: 64 } && double.IsFinite(hit.Score) && !scores.ContainsKey(hit.TextHash)) scores[hit.TextHash] = hit.Score;
            using var scope = scopes.CreateScope();
            if (scope.ServiceProvider.GetService<IVectorExport>() is not { } export) return null;
            var result = await export.MapVectorHitsAsync(request, scores, cancellationToken);
            meter?.Count("vector-search.backend.plugin");
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            resolver.ReportFallback(PluginExtensionPoints.VectorSearch, backend.Key,
                ex is OperationCanceledException or TimeoutException ? "The search did not answer in time." : "The search failed: " + ex.GetType().Name);
            return null;
        }
    }

    /// <summary>After an indexing run the backend of the project refreshes its index (in the background).</summary>
    public Task HandleAsync(IndexRunCompleted domainEvent, CancellationToken cancellationToken)
    {
        Prepare(domainEvent.Run.ProjectId);
        return Task.CompletedTask;
    }

    /// <summary>Asks the backend selected for a project to (re)build its index of the project's vectors, in the background.</summary>
    public void Prepare(string projectId)
    {
        var backend = resolver.Resolve<IVectorSearchBackend>(PluginExtensionPoints.VectorSearch, projectId);
        if (backend is null) return;
        if (preparing.TryGetValue(projectId, out var running) && !running.IsCompleted) return;
        preparing[projectId] = Task.Run(async () =>
        {
            try
            {
                using var scope = scopes.CreateScope();
                var provider = await scope.ServiceProvider.GetRequiredService<IEmbeddingService>().GetProviderForProjectAsync(projectId, CancellationToken.None);
                if (provider is null) return;
                await backend.Extension.PrepareAsync(new VectorSearchTarget(projectId, provider.ModelKey), new Source(scopes), CancellationToken.None);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger.LogWarning(ex, "The vector search backend {Backend} could not prepare project {Project}", backend.Key, LogText.OneLine(projectId));
                resolver.ReportFallback(PluginExtensionPoints.VectorSearch, backend.Key, "Preparing a project failed: " + ex.GetType().Name);
            }
        });
    }

    /// <summary>
    /// At the start of the web host: every enabled project with a selected, usable vector search backend is prepared once in the background, so
    /// projects indexed by another process (the CLI) while the server was down are synchronized. Returns the number of projects started.
    /// </summary>
    public async Task<int> PrepareAtStartupAsync(CancellationToken cancellationToken)
    {
        List<string> ids;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Persistence.ContextIndexDbContext>();
            ids = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AsNoTracking(db.Projects).Where(p => p.Enabled).OrderBy(p => p.Id).Select(p => p.Id),
                cancellationToken);
        }
        var started = 0;
        foreach (var id in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (resolver.Resolve<IVectorSearchBackend>(PluginExtensionPoints.VectorSearch, id) is null) continue;
            Prepare(id);
            started++;
        }
        if (started > 0) meter?.Count("vector-search.backend.startup-prepare");
        if (started > 0) logger.LogInformation("Preparing {Count} project(s) with their vector search backend after the start", started);
        return started;
    }

    /// <summary>The stored vectors of a project in pages (read access for the backend).</summary>
    private sealed class Source(IServiceScopeFactory scopes) : IVectorSource
    {
        public async IAsyncEnumerable<StoredVector> ReadAsync(VectorSearchTarget target, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            long after = 0;
            while (true)
            {
                IReadOnlyList<VectorExportRow> page;
                using (var scope = scopes.CreateScope())
                    page = await scope.ServiceProvider.GetRequiredService<IVectorExport>().ReadVectorPageAsync(target.ProjectId, target.ModelKey, after, 2000, cancellationToken);
                if (page.Count == 0) yield break;
                foreach (var row in page) yield return new StoredVector(row.TextHash, row.Vector);
                after = page[^1].Id;
            }
        }
    }
}
