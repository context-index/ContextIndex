// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Monitoring.Telemetry;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring.Analytics;

public sealed record ModelPerformance
{
    public required string ProfileId { get; init; }
    public required string DisplayName { get; init; }
    public required string Provider { get; init; }
    public required string Model { get; init; }
    public required string ModelKey { get; init; }
    public int? Dimensions { get; init; }
    public bool Enabled { get; init; }
    public bool IsDefault { get; init; }
    public IReadOnlyList<string> Projects { get; init; } = [];
    /// <summary>Null when not checked (pass check=true); availability checks can contact a local model server.</summary>
    public bool? Available { get; init; }
    public string? AvailabilityMessage { get; init; }
    public long Chunks { get; init; }
    public long EmbeddedChunks { get; init; }
    /// <summary>Chunks of the profile's projects that have no vector of this model yet (embedded by the next indexing run).</summary>
    public long PendingChunks { get; init; }
    public bool ReindexRequired => PendingChunks > 0;
    /// <summary>Indexing throughput of recent runs of the profile's projects.</summary>
    public double? EmbeddingsPerSecond { get; init; }
    /// <summary>Latency of semantic and hybrid searches in the profile's projects (query embedding + vector search + fusion).</summary>
    public double? QueryAverageMs { get; init; }
    public double? QueryP95Ms { get; init; }
    public long Queries { get; init; }
    /// <summary>Size of the model's files in the models directory (local providers).</summary>
    public long? ModelFilesBytes { get; init; }
}

public sealed record ModelPerformanceReport
{
    public IReadOnlyList<ModelPerformance> Profiles { get; init; } = [];
    /// <summary>Vectors stored for model keys no profile uses any more (removed by the daily maintenance).</summary>
    public IReadOnlyList<NamedCount> InactiveModelVectors { get; init; } = [];
    public long ProcessWorkingSetBytes { get; init; }
    public int EmbeddingParallelism { get; init; }
    public string EmbeddingAcceleration { get; init; } = "";
    public long ModelsDirectoryBytes { get; init; }
    public string Note { get; init; } =
        "In-process ONNX models share the process memory; the working set includes them. Throughput comes from indexing runs, latency from searches.";
}

/// <summary>Embedding model performance and reindex requirements (read-only consumer of the embedding services).</summary>
public sealed class ModelPerformanceService(
    IEmbeddingProfileStore profiles,
    IEmbeddingService embeddings,
    IProjectsDb projectsDb,
    IMonitoringDb db,
    IKnowledgeIndexReader reader,
    IMonitoringHostInfo host)
{
    public async Task<ModelPerformanceReport> GetAsync(bool checkAvailability, CancellationToken cancellationToken)
    {
        var all = await profiles.ListAsync(cancellationToken);
        var projects = await projectsDb.Projects.AsNoTracking().Select(p => new { p.Id, p.EmbeddingProfileId }).ToListAsync(cancellationToken);
        var stats = (await reader.GetStatisticsAsync(projects.Select(p => p.Id).ToList(), cancellationToken)).ToDictionary(s => s.ProjectId);
        var defaultProfile = all.FirstOrDefault(p => p.IsDefault && p.Enabled);
        var projectProfile = projects.ToDictionary(p => p.Id, p => p.EmbeddingProfileId ?? defaultProfile?.Id);
        var since = DateTimeOffset.UtcNow.AddDays(-30);
        // Aggregated in the database: one row per project (runs) and per project and distinct duration (searches), never one per run
        // or search. Previously the newest 200,000 searches of the period were loaded and aggregated in memory.
        var runs = await db.IndexRuns.AsNoTracking().Where(r => r.QueuedAt >= since && r.EmbedMs > 0 && r.ChunksEmbedded > 0)
            .GroupBy(r => r.ProjectId)
            .Select(g => new { ProjectId = g.Key, ChunksEmbedded = g.Sum(r => (long)r.ChunksEmbedded), EmbedMs = g.Sum(r => r.EmbedMs) })
            .ToListAsync(cancellationToken);
        var searches = await db.UsageEvents.AsNoTracking()
            .Where(u => u.Operation == "search" && u.Timestamp >= since && u.Success && (u.Mode == "semantic" || u.Mode == "hybrid") && u.ProjectId != null)
            .GroupBy(u => new { u.ProjectId, u.DurationMs })
            .Select(g => new { g.Key.ProjectId, g.Key.DurationMs, Count = g.LongCount() })
            .ToListAsync(cancellationToken);
        var activeKeys = all.Where(p => p.Enabled && projectProfile.Values.Contains(p.Id)).Select(p => p.ModelKey).ToHashSet(StringComparer.Ordinal);
        if (defaultProfile is not null) activeKeys.Add(defaultProfile.ModelKey);

        var result = new List<ModelPerformance>();
        foreach (var profile in all)
        {
            var profileProjects = projectProfile.Where(p => p.Value == profile.Id).Select(p => p.Key).Order(StringComparer.Ordinal).ToList();
            long chunks = 0, embedded = 0;
            foreach (var id in profileProjects)
            {
                if (!stats.TryGetValue(id, out var s)) continue;
                chunks += s.Chunks;
                embedded += s.EmbeddingsByModel.Where(m => string.Equals(m.Key, profile.ModelKey, StringComparison.Ordinal)).Sum(m => m.Count);
            }
            bool? available = null;
            string? message = null;
            if (checkAvailability && profile.Enabled)
            {
                try
                {
                    var provider = await embeddings.GetProviderAsync(profile.Id, cancellationToken);
                    var availability = provider is null ? null : await provider.CheckAvailabilityAsync(cancellationToken);
                    available = availability?.Available ?? false;
                    message = availability?.Message ?? "No provider.";
                }
                catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException or IOException or TaskCanceledException)
                {
                    available = false;
                    message = ex is TaskCanceledException ? "The availability check timed out." : "The availability check failed.";
                }
            }
            var profileRuns = runs.Where(r => profileProjects.Contains(r.ProjectId)).ToList();
            var histogram = new LatencyHistogram();
            long queries = 0, queryMs = 0;
            foreach (var d in searches.Where(s => profileProjects.Contains(s.ProjectId!)))
            {
                histogram.Add(d.DurationMs, d.Count);
                queries += d.Count;
                queryMs += d.DurationMs * d.Count;
            }
            result.Add(new ModelPerformance
            {
                ProfileId = profile.Id, DisplayName = profile.DisplayName, Provider = profile.Provider, Model = profile.Model, ModelKey = profile.ModelKey,
                Dimensions = profile.Dimensions > 0 ? profile.Dimensions : null, Enabled = profile.Enabled, IsDefault = profile.IsDefault,
                Projects = profileProjects, Available = available, AvailabilityMessage = message,
                Chunks = chunks, EmbeddedChunks = embedded, PendingChunks = profile.Enabled ? Math.Max(0, chunks - embedded) : 0,
                EmbeddingsPerSecond = profileRuns.Count == 0 ? null
                    : Math.Round(profileRuns.Sum(r => (double)r.ChunksEmbedded) / Math.Max(0.001, profileRuns.Sum(r => r.EmbedMs) / 1000.0), 2),
                Queries = queries,
                QueryAverageMs = queries == 0 ? null : Math.Round((double)queryMs / queries, 1),
                QueryP95Ms = queries == 0 ? null : histogram.Percentile(95),
                ModelFilesBytes = profile.Provider == "onnx" ? DirectorySize(Path.Combine(host.ModelsDirectory, profile.Model)) : null,
            });
        }
        var inactive = stats.Values.SelectMany(s => s.EmbeddingsByModel).Where(m => !activeKeys.Contains(m.Key))
            .GroupBy(m => m.Key, StringComparer.Ordinal).Select(g => new NamedCount(g.Key, g.Sum(m => m.Count))).ToList();
        return new ModelPerformanceReport
        {
            Profiles = result, InactiveModelVectors = inactive, ProcessWorkingSetBytes = Environment.WorkingSet,
            EmbeddingParallelism = host.EmbeddingParallelism, EmbeddingAcceleration = host.EmbeddingAcceleration,
            ModelsDirectoryBytes = DirectorySize(host.ModelsDirectory) ?? 0,
        };
    }

    internal static long? DirectorySize(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return null;
            return new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
                .Sum(f => f.Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
