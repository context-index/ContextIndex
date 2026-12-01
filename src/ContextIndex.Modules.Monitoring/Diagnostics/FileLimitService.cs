// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring.Diagnostics;

/// <summary>A file a run skipped or indexed with a limit (<see cref="FileLimitReasons"/>).</summary>
/// <param name="CanRaise">A file skipped for its size that a higher folder limit (below the ceiling) would include.</param>
/// <param name="SuggestedLimitKb">The folder limit that would include it (the next power of two in MB).</param>
public sealed record FileLimitItem(Guid? FolderId, string? Folder, string Path, string Reason, string Severity, long? SizeBytes, string Message,
    bool CanRaise, int? SuggestedLimitKb);

/// <summary>The effective maximum file size of a source folder and where it comes from (folder, project or server).</summary>
public sealed record FolderFileLimit(Guid FolderId, string Folder, int LimitKb, string Source, int? FolderKb, int SkippedFiles, long LargestSkippedBytes,
    int? SuggestedLimitKb);

/// <summary>
/// What the files above the warning threshold (50 MB) of a project cost in a full run: estimated chunks, how many of them get vectors (the
/// per-file embedding limit), and the time of the file stage (streaming, chunking and storing at about <see cref="BytesPerSecond"/>). The embedding
/// time follows from <see cref="EmbeddedChunks"/> and the project's embedding model (shown by the pages).
/// </summary>
public sealed record LargeFileEstimate(int Files, long Bytes, long Chunks, long EmbeddedChunks, long KeywordOnlyChunks, double FileStageSeconds, int SkippedFiles)
{
    /// <summary>Text per chunk of streamed files, measured on large Markdown and JSON files (about 1.3 to 1.8 KB).</summary>
    public const int BytesPerChunk = 1600;
    /// <summary>The file stage's speed on large files (measured 3 to 4 MB/s on SQLite with a CPU of 2024).</summary>
    public const double BytesPerSecond = 3.0 * 1024 * 1024;
}

/// <summary>
/// The files of a run that were skipped or indexed with a limit, counted by reason, with the limits per folder: what the run page and the
/// project's quality tab show (never silent), and what "raise the limit for this folder" changes.
/// </summary>
public sealed record FileLimitReport
{
    public Guid? RunId { get; init; }
    public required string ProjectId { get; init; }
    public DateTimeOffset? RunFinishedAt { get; init; }
    public IReadOnlyList<NamedCount> ByReason { get; init; } = [];
    public IReadOnlyList<FileLimitItem> Items { get; init; } = [];
    public bool ItemsTruncated { get; init; }
    public IReadOnlyList<FolderFileLimit> Folders { get; init; } = [];
    public int ServerLimitKb { get; init; }
    public int? ProjectLimitKb { get; init; }
    public int CeilingKb { get; init; } = FileSizeLimits.CeilingKb;
    public int WarningKb { get; init; } = FileSizeLimits.WarningKb;
    public bool CanManage { get; init; }
    /// <summary>Files above the warning threshold (indexed as streamed files, or skipped for their size): their cost in a full run; null when none.</summary>
    public LargeFileEstimate? Estimate { get; init; }
}

/// <summary>Builds <see cref="FileLimitReport"/>s from a run's diagnostics (the reason and size of each limited file).</summary>
public sealed class FileLimitService(IMonitoringDb db, IProjectsDb projectsDb, ISettingsStore settings)
{
    public const int MaxItems = 500;

    /// <summary>The limited files of one run.</summary>
    public async Task<FileLimitReport> GetForRunAsync(AccessScope scope, Guid runId, CancellationToken cancellationToken)
    {
        var run = await db.IndexRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == runId, cancellationToken);
        if (run is null || !scope.CanRead(run.ProjectId)) throw new NotFoundException("Run not found.");
        return await BuildAsync(scope, run.ProjectId, run, cancellationToken);
    }

    /// <summary>The limited files of the project's latest finished run (the quality tab); no run yet: the folder limits only.</summary>
    public async Task<FileLimitReport> GetForProjectAsync(AccessScope scope, string projectId, CancellationToken cancellationToken)
    {
        projectId = projectId.Trim().ToLowerInvariant();
        if (!scope.CanRead(projectId)) throw new NotFoundException($"Project '{projectId}' was not found or you do not have access to it.");
        var run = await db.IndexRuns.AsNoTracking().Where(r => r.ProjectId == projectId && r.FinishedAt != null)
            .OrderByDescending(r => r.FinishedAt).FirstOrDefaultAsync(cancellationToken);
        return await BuildAsync(scope, projectId, run, cancellationToken);
    }

    private async Task<FileLimitReport> BuildAsync(AccessScope scope, string projectId, IndexRun? run, CancellationToken cancellationToken)
    {
        var project = await projectsDb.Projects.AsNoTracking().Include(p => p.Folders).FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken)
            ?? throw new NotFoundException($"Project '{projectId}' was not found or you do not have access to it.");
        var system = await settings.GetAsync(cancellationToken);
        var rows = run is null ? [] : await db.IndexDiagnostics.AsNoTracking()
            .Where(d => d.RunId == run.Id && d.Reason != null)
            .OrderBy(d => d.Id)
            .Select(d => new { d.SourceId, d.Path, d.Reason, d.Severity, d.SizeBytes, d.Message })
            .ToListAsync(cancellationToken);
        var folders = project.Folders.ToDictionary(f => f.Id);
        var manage = scope.CanManage(projectId);
        var items = rows.Take(MaxItems).Select(d =>
        {
            folders.TryGetValue(d.SourceId ?? Guid.Empty, out var folder);
            var raisable = d.Reason == FileLimitReasons.Size && d.SizeBytes is { } size && !FileSizeLimits.BeyondCeiling(size) && folder is not null;
            return new FileLimitItem(d.SourceId, folder?.Name, d.Path ?? "", d.Reason!, IndexingLogService.LevelOf(d.Severity), d.SizeBytes, d.Message,
                raisable && manage, raisable ? FileSizeLimits.SuggestKbFor(d.SizeBytes!.Value) : null);
        }).ToList();
        var skippedBySize = rows.Where(d => d.Reason == FileLimitReasons.Size && d.SourceId is not null).GroupBy(d => d.SourceId!.Value)
            .ToDictionary(g => g.Key, g => (Count: g.Count(), Largest: g.Max(d => d.SizeBytes ?? 0)));
        return new FileLimitReport
        {
            RunId = run?.Id, ProjectId = projectId, RunFinishedAt = run?.FinishedAt,
            ByReason = rows.GroupBy(d => d.Reason!).Select(g => new NamedCount(g.Key, g.Count())).OrderByDescending(c => c.Count).ToList(),
            Items = items, ItemsTruncated = rows.Count > items.Count,
            Folders = project.Folders.OrderBy(f => f.Name, StringComparer.Ordinal).Select(f =>
            {
                skippedBySize.TryGetValue(f.Id, out var skipped);
                var suggested = skipped.Count > 0 && !FileSizeLimits.BeyondCeiling(skipped.Largest) ? FileSizeLimits.SuggestKbFor(skipped.Largest) : (int?)null;
                return new FolderFileLimit(f.Id, f.Name, FileSizeLimits.ResolveKb(f.MaxFileSizeKb, project.MaxFileSizeKb, system.MaxFileSizeKb),
                    FileSizeLimits.SourceOf(f.MaxFileSizeKb, project.MaxFileSizeKb), f.MaxFileSizeKb > 0 ? f.MaxFileSizeKb : null, skipped.Count, skipped.Largest, suggested);
            }).ToList(),
            ServerLimitKb = system.MaxFileSizeKb, ProjectLimitKb = project.MaxFileSizeKb, CanManage = manage,
            Estimate = EstimateOf(rows.Where(d => d.Reason is FileLimitReasons.Streamed or FileLimitReasons.Size).Select(d => (d.Path, d.Reason!, d.SizeBytes ?? 0)),
                system.EmbeddingMaxChunksPerFile),
        };
    }

    /// <summary>The full-run cost of the files above 50 MB (one entry per path; skipped files counted as if the limit were raised).</summary>
    internal static LargeFileEstimate? EstimateOf(IEnumerable<(string? Path, string Reason, long SizeBytes)> files, int embeddingLimit)
    {
        var large = files.Where(f => f.SizeBytes > FileSizeLimits.WarningKb * 1024L).DistinctBy(f => f.Path).ToList();
        if (large.Count == 0) return null;
        long chunks = 0, embedded = 0;
        foreach (var file in large)
        {
            var perFile = Math.Max(1, file.SizeBytes / LargeFileEstimate.BytesPerChunk);
            chunks += perFile;
            embedded += embeddingLimit > 0 ? Math.Min(perFile, embeddingLimit) : perFile;
        }
        var bytes = large.Sum(f => f.SizeBytes);
        return new LargeFileEstimate(large.Count, bytes, chunks, embedded, chunks - embedded, Math.Round(bytes / LargeFileEstimate.BytesPerSecond, 0),
            large.Count(f => f.Reason == FileLimitReasons.Size));
    }
}
