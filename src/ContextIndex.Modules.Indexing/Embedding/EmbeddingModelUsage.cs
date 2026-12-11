// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Events;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Indexing.Embedding;

/// <summary>
/// Embedding progress of a profile: the enabled projects that use it (explicitly or as the system default), their distinct
/// chunk texts and how many of them still have no vector of the profile's model.
/// </summary>
public sealed record EmbeddingProfileUsage(EmbeddingProfile Profile, IReadOnlyList<string> ProjectIds, long Chunks, long Pending)
{
    public long Embedded => Math.Max(0, Chunks - Pending);
}

/// <summary>Which projects use which embedding profile, how far their embedding is, and queuing of re-embedding runs.</summary>
public sealed class EmbeddingModelUsageService(IEmbeddingProfileStore profiles, IProjectsDb projectsDb, IKnowledgeIndexWriter writer,
    IIndexingCoordinator coordinator)
{
    /// <summary>A model key that never has vectors: counting chunks "pending" for it counts all distinct chunk texts.</summary>
    private const string NoModelKey = "count:all-chunks@none";

    /// <summary>Usage of every profile (default first).</summary>
    public async Task<IReadOnlyList<EmbeddingProfileUsage>> GetUsageAsync(CancellationToken cancellationToken)
    {
        var all = await profiles.ListAsync(cancellationToken);
        var projects = await EnabledProjectsAsync(cancellationToken);
        var defaultId = all.FirstOrDefault(p => p.IsDefault && p.Enabled)?.Id;
        var result = new List<EmbeddingProfileUsage>();
        foreach (var profile in all)
        {
            var ids = projects.Where(p => (p.EmbeddingProfileId ?? defaultId) == profile.Id).Select(p => p.Id).ToList();
            result.Add(await CountAsync(profile, ids, cancellationToken));
        }
        return result;
    }

    /// <summary>Chunk and pending counts of <paramref name="projectIds"/> for <paramref name="profile"/> (e.g. before switching to it).</summary>
    public async Task<EmbeddingProfileUsage> CountAsync(EmbeddingProfile profile, IReadOnlyList<string> projectIds, CancellationToken cancellationToken)
    {
        if (projectIds.Count == 0 || !profile.Enabled) return new EmbeddingProfileUsage(profile, projectIds, 0, 0);
        var chunks = await writer.CountPendingEmbeddingsAsync(NoModelKey, projectIds, cancellationToken);
        var pending = await writer.CountPendingEmbeddingsAsync(profile.ModelKey, projectIds, cancellationToken);
        return new EmbeddingProfileUsage(profile, projectIds, chunks, pending);
    }

    /// <summary>Distinct chunk texts of <paramref name="projectIds"/> (whatever their vectors).</summary>
    public Task<long> CountChunksAsync(IReadOnlyList<string> projectIds, CancellationToken cancellationToken) =>
        projectIds.Count == 0 ? Task.FromResult(0L) : writer.CountPendingEmbeddingsAsync(NoModelKey, projectIds, cancellationToken);

    /// <summary>Distinct chunk texts of <paramref name="projectIds"/> without a vector of <paramref name="modelKey"/>.</summary>
    public Task<long> CountPendingAsync(string modelKey, IReadOnlyList<string> projectIds, CancellationToken cancellationToken) =>
        projectIds.Count == 0 ? Task.FromResult(0L) : writer.CountPendingEmbeddingsAsync(modelKey, projectIds, cancellationToken);

    /// <summary>
    /// Counts for a profile that is about to be saved: the enabled projects that select it explicitly plus, when it is or becomes
    /// the default, those without an own profile, and how many of their chunks have no vector of its model yet.
    /// </summary>
    public async Task<EmbeddingProfileUsage> PreviewAsync(EmbeddingProfile candidate, bool asDefault, CancellationToken cancellationToken)
    {
        var projects = await EnabledProjectsAsync(cancellationToken);
        asDefault |= candidate.IsDefault;
        var ids = projects.Where(p => p.EmbeddingProfileId == candidate.Id || (asDefault && p.EmbeddingProfileId is null)).Select(p => p.Id).ToList();
        return await CountAsync(candidate, ids, cancellationToken);
    }

    /// <summary>Enabled projects whose effective profile (own or the default) uses <paramref name="provider"/>/<paramref name="model"/>.</summary>
    public async Task<IReadOnlyList<EmbeddingProfileUsage>> UsageOfModelAsync(string provider, string model, CancellationToken cancellationToken) =>
        (await GetUsageAsync(cancellationToken))
            .Where(u => u.Profile.Enabled && string.Equals(u.Profile.Provider, provider, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(u.Profile.Model, model, StringComparison.OrdinalIgnoreCase))
            .ToList();

    /// <summary>Queues an indexing run per project; the run embeds every chunk that has no vector of the project's current model.</summary>
    public async Task<int> EnqueueAsync(IEnumerable<string> projectIds, string requestedBy, CancellationToken cancellationToken)
    {
        var count = 0;
        foreach (var id in projectIds.Distinct(StringComparer.Ordinal))
        {
            await coordinator.EnqueueAsync(id, IndexTrigger.ConfigurationChange, false, requestedBy, cancellationToken);
            count++;
        }
        return count;
    }

    private async Task<List<Project>> EnabledProjectsAsync(CancellationToken cancellationToken) =>
        await projectsDb.Projects.AsNoTracking().Where(p => p.Enabled).ToListAsync(cancellationToken);
}

/// <summary>
/// After a model download: queues indexing runs for the projects that use the model and still have chunks without vectors
/// (setting <see cref="SystemSettings.AutoIndexAfterModelDownload"/>; projects in manual mode are left alone). Only in hosts
/// that run the indexing queue (the server), not in the command-line tool.
/// </summary>
public sealed class ModelInstalledHandler(IServiceScopeFactory scopeFactory, IndexingOptions options, ILogger<ModelInstalledHandler> logger)
    : IDomainEventHandler<ModelInstalled>
{
    public async Task HandleAsync(ModelInstalled domainEvent, CancellationToken cancellationToken)
    {
        if (!options.EnableBackgroundScheduling) return;
        using var scope = scopeFactory.CreateScope();
        var settings = await scope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync(cancellationToken);
        if (!settings.AutoIndexAfterModelDownload)
        {
            logger.LogInformation("Model {Model} installed; automatic indexing after downloads is disabled", domainEvent.ModelId);
            return;
        }
        var usage = scope.ServiceProvider.GetRequiredService<EmbeddingModelUsageService>();
        var projects = await scope.ServiceProvider.GetRequiredService<IProjectsDb>().Projects.AsNoTracking().ToDictionaryAsync(p => p.Id, cancellationToken);
        var targets = new List<string>();
        foreach (var profileUsage in await usage.UsageOfModelAsync("onnx", domainEvent.ModelId, cancellationToken))
        {
            foreach (var id in profileUsage.ProjectIds)
            {
                if (!projects.TryGetValue(id, out var project) || IndexingCoordinator.EffectiveMode(project, settings) == IndexingMode.Manual) continue;
                if ((await usage.CountAsync(profileUsage.Profile, [id], cancellationToken)).Pending > 0) targets.Add(id);
            }
        }
        var queued = await usage.EnqueueAsync(targets, "model-download", cancellationToken);
        logger.LogInformation("Model {Model} installed; queued {Count} indexing run(s) to embed pending chunks", domainEvent.ModelId, queued);
    }
}
