// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring.Diagnostics;

public static class LogLevels
{
    public const string Debug = "Debug";
    public const string Information = "Information";
    public const string Warning = "Warning";
    public const string Error = "Error";

    public static readonly IReadOnlyList<string> All = [Debug, Information, Warning, Error];

    public static int Rank(string level) => level switch { Debug => 0, Information => 1, Warning => 2, Error => 3, _ => 1 };

    public static string? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return value.Trim().ToLowerInvariant() switch
        {
            "debug" or "trace" => Debug,
            "information" or "info" => Information,
            "warning" or "warn" => Warning,
            "error" => Error,
            _ => throw new ArgumentException("level must be debug, information, warning or error."),
        };
    }
}

/// <summary>One chronological entry of an indexing job log: run lifecycle and phase timings, then per-file diagnostics.</summary>
public sealed record IndexLogEntry
{
    public DateTimeOffset Timestamp { get; init; }
    /// <summary>Debug, Information, Warning or Error.</summary>
    public required string Level { get; init; }
    /// <summary>run, scan, read, parse/analyze, store, corpus, link, embed, plugin.</summary>
    public required string Stage { get; init; }
    public string? Component { get; init; }
    /// <summary>Path relative to its source folder.</summary>
    public string? Path { get; init; }
    public int? Line { get; init; }
    public int Attempts { get; init; } = 1;
    public required string Message { get; init; }
    public long? DiagnosticId { get; init; }
}

public sealed record IndexLogPage(int Total, IReadOnlyList<IndexLogEntry> Items, bool PathsRedacted);

/// <summary>
/// A log entry found by <see cref="IndexingLogService.SearchAsync"/>: a diagnostic of a run (<paramref name="DiagnosticId"/>) or the error of
/// a run (stage "run"). <paramref name="Message"/> has absolute server paths redacted unless the caller manages the project.
/// </summary>
public sealed record IndexLogSearchHit(Guid RunId, string ProjectId, DateTimeOffset Timestamp, string Level, string Stage, string? Path, int? Line,
    string Message, long? DiagnosticId);

public sealed record IndexLogQuery
{
    public string? Level { get; init; }
    public string? Stage { get; init; }
    public string? File { get; init; }
    public string? Text { get; init; }
    public bool Descending { get; init; }
    public int Offset { get; init; }
    public int Limit { get; init; } = 200;
}

public sealed record IndexRunQuery
{
    public string? ProjectId { get; init; }
    public string? Status { get; init; }
    public string? Trigger { get; init; }
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    /// <summary>Runs that reported a diagnostic for a path containing this text.</summary>
    public string? File { get; init; }
    public bool? FullRebuild { get; init; }
    public int Offset { get; init; }
    public int Limit { get; init; } = 50;
}

public sealed record IndexRunPage(int Total, IReadOnlyList<IndexRunSummary> Items);

public sealed record IndexRunDetail
{
    public required IndexRunSummary Run { get; init; }
    /// <summary>
    /// The live progress while the run works; after it ended (in this process), its last snapshot with every stage in its final state and
    /// <see cref="IndexProgress.Outcome"/> set; null otherwise.
    /// </summary>
    public IndexProgress? Progress { get; init; }
    public IReadOnlyList<NamedCount> DiagnosticsBySeverity { get; init; } = [];
    public IReadOnlyList<NamedCount> DiagnosticsByStage { get; init; } = [];
    /// <summary>Files with errors in this run (read/store failures are retried by the next run).</summary>
    public int FailedFiles { get; init; }
    public bool CanManage { get; init; }
}

public sealed record RetryFailedResult(IndexRunSummary Run, IReadOnlyList<string> RetriedFiles, IReadOnlyList<string> AnalyzerErrorFiles, string Note);

/// <summary>
/// Searchable per-job indexing logs, run filters, sanitized exports and retry of failed files. Visibility follows project
/// read permission; absolute server paths are redacted for callers who cannot manage the project (and always in exports).
/// </summary>
public sealed class IndexingLogService(IMonitoringDb db, IProjectsDb projectsDb, IIndexProgressTracker progress, PathRedactor redactor,
    IIndexingCoordinator? coordinator = null)
{
    private const int MaxEntries = 20_000;

    public async Task<IndexRunPage> ListRunsAsync(AccessScope scope, IndexRunQuery query, CancellationToken cancellationToken)
    {
        var ids = await ReadableAsync(scope, query.ProjectId, cancellationToken);
        var runs = db.IndexRuns.AsNoTracking().Where(r => ids.Contains(r.ProjectId));
        if (query.Status is { Length: > 0 } status)
        {
            if (!Enum.TryParse<IndexRunStatus>(status, true, out var parsed)) throw new ArgumentException("Unknown status '" + status + "'.");
            runs = runs.Where(r => r.Status == parsed);
        }
        if (query.Trigger is { Length: > 0 } trigger)
        {
            if (!Enum.TryParse<IndexTrigger>(trigger, true, out var parsed)) throw new ArgumentException("Unknown trigger '" + trigger + "'.");
            runs = runs.Where(r => r.Trigger == parsed);
        }
        if (query.FullRebuild is { } full) runs = runs.Where(r => r.FullRebuild == full);
        if (query.From is { } from) runs = runs.Where(r => r.QueuedAt >= from);
        if (query.To is { } to) runs = runs.Where(r => r.QueuedAt < to);
        if (query.File is { Length: > 0 } file)
        {
            var needle = file.Trim().Replace('\\', '/').ToLowerInvariant();
            var matching = db.IndexDiagnostics.Where(d => ids.Contains(d.ProjectId) && d.Path != null && d.Path.ToLower().Contains(needle)).Select(d => d.RunId);
            runs = runs.Where(r => matching.Contains(r.Id));
        }
        var total = await runs.CountAsync(cancellationToken);
        var items = await runs.OrderByDescending(r => r.QueuedAt).Skip(Math.Max(0, query.Offset)).Take(Math.Clamp(query.Limit, 1, 500)).ToListAsync(cancellationToken);
        return new IndexRunPage(total, items.Select(r => Sanitize(IndexRunSummary.From(r), scope)).ToList());
    }

    public async Task<IndexRunDetail> GetRunAsync(AccessScope scope, Guid runId, CancellationToken cancellationToken)
    {
        var run = await FindAsync(scope, runId, cancellationToken);
        var counts = await db.IndexDiagnostics.AsNoTracking().Where(d => d.RunId == runId)
            .GroupBy(d => new { d.Severity, d.Stage }).Select(g => new { g.Key.Severity, g.Key.Stage, Count = g.Count() }).ToListAsync(cancellationToken);
        var failed = await db.IndexDiagnostics.AsNoTracking().Where(d => d.RunId == runId && d.Severity == DiagnosticSeverity.Error && d.Path != null)
            .Select(d => d.Path).Distinct().CountAsync(cancellationToken);
        var live = progress.Get(run.ProjectId);
        return new IndexRunDetail
        {
            Run = Sanitize(IndexRunSummary.From(run), scope),
            // A run that ended in this process keeps its last snapshot: every stage with its final state (outcome set).
            Progress = live?.RunId == runId ? live : progress.Finished(runId) ?? IndexRunSummary.From(run).ToProgress(),
            DiagnosticsBySeverity = counts.GroupBy(c => LevelOf(c.Severity)).Select(g => new NamedCount(g.Key, g.Sum(c => c.Count))).OrderByDescending(c => c.Count).ToList(),
            DiagnosticsByStage = counts.GroupBy(c => c.Stage).Select(g => new NamedCount(g.Key, g.Sum(c => c.Count))).OrderByDescending(c => c.Count).ToList(),
            FailedFiles = failed,
            CanManage = scope.CanManage(run.ProjectId),
        };
    }

    public async Task<IndexLogPage> GetLogAsync(AccessScope scope, Guid runId, IndexLogQuery query, CancellationToken cancellationToken)
    {
        var run = await FindAsync(scope, runId, cancellationToken);
        var redact = !scope.CanManage(run.ProjectId);
        var entries = await EntriesAsync(run, query, redact, cancellationToken);
        var ordered = query.Descending ? entries.OrderByDescending(e => e.Timestamp).ThenByDescending(e => e.DiagnosticId ?? 0).ToList() : entries;
        return new IndexLogPage(ordered.Count, ordered.Skip(Math.Max(0, query.Offset)).Take(Math.Clamp(query.Limit, 1, 1000)).ToList(), redact);
    }

    /// <summary>The run's log as JSON or CSV. Absolute server paths are always redacted in exports.</summary>
    public async Task<(string Content, string ContentType, string FileName)> ExportAsync(AccessScope scope, Guid runId, string? format, IndexLogQuery query,
        CancellationToken cancellationToken)
    {
        var run = await FindAsync(scope, runId, cancellationToken);
        var entries = await EntriesAsync(run, query with { Offset = 0, Limit = MaxEntries }, true, cancellationToken);
        var name = $"contextindex-index-log-{run.ProjectId}-{run.QueuedAt:yyyyMMdd-HHmmss}-{run.Id.ToString("N")[..8]}";
        switch ((format ?? "json").Trim().ToLowerInvariant())
        {
            case "csv":
                var csv = Csv.Write(["timestamp", "level", "stage", "component", "path", "line", "attempts", "message"],
                    entries.Select(e => new object?[] { e.Timestamp, e.Level, e.Stage, e.Component, e.Path, e.Line, e.Attempts, e.Message }));
                return (csv, "text/csv; charset=utf-8", name + ".csv");
            case "json":
                var summary = IndexRunSummary.From(run);
                var json = JsonSerializer.Serialize(new
                {
                    run = summary with { Error = await redactor.RedactAsync(summary.Error, cancellationToken), Summary = await redactor.RedactAsync(summary.Summary, cancellationToken), RequestedBy = null },
                    exportedAt = DateTimeOffset.UtcNow,
                    entries,
                }, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
                return (json, "application/json; charset=utf-8", name + ".json");
            default:
                throw new ArgumentException("format must be json or csv.");
        }
    }

    /// <summary>
    /// Log entries of the indexing runs of every project the caller can read whose message, file, stage or component contains
    /// <paramref name="text"/> (case-insensitive), newest first: diagnostics of the most recent <see cref="SearchWindow"/> entries and the
    /// errors of the most recent <see cref="SearchRunWindow"/> runs (the run pages filter the whole log). For projects the caller cannot
    /// manage, absolute server paths are redacted and an entry only matches by its redacted text, so the search does not reveal them.
    /// </summary>
    public async Task<(IReadOnlyList<IndexLogSearchHit> Items, bool HasMore)> SearchAsync(AccessScope scope, string text, int limit,
        CancellationToken cancellationToken)
    {
        var needle = (text ?? "").Trim().ToLowerInvariant();
        if (needle.Length == 0) return ([], false);
        limit = Math.Clamp(limit, 1, 100);
        var ids = await ReadableAsync(scope, null, cancellationToken);
        if (ids.Count == 0) return ([], false);
        var take = limit * 4 + 1;
        var diagnostics = await db.IndexDiagnostics.AsNoTracking().Where(d => ids.Contains(d.ProjectId))
            .OrderByDescending(d => d.Id).Take(SearchWindow)
            .Where(d => d.Message.ToLower().Contains(needle) || (d.Path != null && d.Path.ToLower().Contains(needle))
                        || d.Stage.ToLower().Contains(needle) || (d.Component != null && d.Component.ToLower().Contains(needle)))
            .OrderByDescending(d => d.Id).Take(take).ToListAsync(cancellationToken);
        var runs = await db.IndexRuns.AsNoTracking().Where(r => ids.Contains(r.ProjectId) && r.Error != null)
            .OrderByDescending(r => r.QueuedAt).Take(SearchRunWindow)
            .Where(r => r.Error!.ToLower().Contains(needle))
            .OrderByDescending(r => r.QueuedAt).Take(take).ToListAsync(cancellationToken);

        var hits = new List<IndexLogSearchHit>(diagnostics.Count + runs.Count);
        foreach (var d in diagnostics)
        {
            var message = scope.CanManage(d.ProjectId) ? d.Message : await redactor.RedactAsync(d.Message, cancellationToken) ?? "";
            if (!scope.CanManage(d.ProjectId) && !Matches(needle, message, d.Path, d.Stage, d.Component)) continue;
            hits.Add(new IndexLogSearchHit(d.RunId, d.ProjectId, d.CreatedAt, LevelOf(d.Severity), d.Stage, d.Path, d.Line, message, d.Id));
        }
        foreach (var r in runs)
        {
            var error = scope.CanManage(r.ProjectId) ? r.Error! : await redactor.RedactAsync(r.Error, cancellationToken) ?? "";
            if (!scope.CanManage(r.ProjectId) && !Matches(needle, error)) continue;
            var level = r.Status == IndexRunStatus.Failed ? LogLevels.Error : LogLevels.Warning;
            hits.Add(new IndexLogSearchHit(r.Id, r.ProjectId, r.FinishedAt ?? r.StartedAt ?? r.QueuedAt, level, "run", null, null, error, null));
        }
        var ordered = hits.OrderByDescending(h => h.Timestamp).ThenByDescending(h => h.DiagnosticId ?? 0).ToList();
        return (ordered.Take(limit).ToList(), ordered.Count > limit || diagnostics.Count == take || runs.Count == take);

        static bool Matches(string needle, params string?[] values) =>
            values.Any(v => v is not null && v.Contains(needle, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Most recent diagnostics searched by <see cref="SearchAsync"/>.</summary>
    public const int SearchWindow = 5000;
    /// <summary>Most recent runs whose errors <see cref="SearchAsync"/> searches.</summary>
    public const int SearchRunWindow = 500;

    /// <summary>Queues an incremental run for the project of <paramref name="runId"/>; files that failed to be read or stored are retried by it.</summary>
    public async Task<RetryFailedResult> RetryFailedAsync(AccessScope scope, Guid runId, bool fullRebuild, CancellationToken cancellationToken)
    {
        var run = await FindAsync(scope, runId, cancellationToken);
        if (!scope.CanManage(run.ProjectId)) throw new AccessDeniedException("You cannot manage this project.");
        if (coordinator is null) throw new InvalidOperationException("Indexing is not available in this process.");
        var failures = await db.IndexDiagnostics.AsNoTracking()
            .Where(d => d.RunId == runId && d.Severity == DiagnosticSeverity.Error && d.Path != null)
            .Select(d => new { d.Path, d.Stage }).Distinct().Take(10_000).ToListAsync(cancellationToken);
        var retried = failures.Where(f => f.Stage is "read" or "store").Select(f => f.Path!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var analyzer = failures.Where(f => f.Stage is not ("read" or "store")).Select(f => f.Path!).Distinct(StringComparer.Ordinal).Except(retried).Order(StringComparer.Ordinal).ToList();
        if (retried.Count == 0 && analyzer.Count == 0 && run.FilesFailed == 0)
            throw new InvalidOperationException("The run has no failed files.");
        var queued = await coordinator.EnqueueAsync(run.ProjectId, IndexTrigger.Manual, fullRebuild, scope.DisplayName, cancellationToken);
        var note = fullRebuild
            ? "A full rebuild was queued: every file, including files with analyzer errors, is processed again."
            : "An incremental run was queued: files that could not be read or stored are retried. Files with analyzer errors were stored and are " +
              "only analyzed again when they change or with a full rebuild (fullRebuild=true).";
        return new RetryFailedResult(IndexRunSummary.From(queued), retried, analyzer, note);
    }

    private async Task<List<IndexLogEntry>> EntriesAsync(IndexRun run, IndexLogQuery query, bool redact, CancellationToken cancellationToken)
    {
        var minimum = LogLevels.Parse(query.Level);
        var diagnostics = db.IndexDiagnostics.AsNoTracking().Where(d => d.RunId == run.Id);
        if (minimum is LogLevels.Warning) diagnostics = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Warning || d.Severity == DiagnosticSeverity.Error);
        else if (minimum is LogLevels.Error) diagnostics = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error);
        if (query.Stage is { Length: > 0 } stage) diagnostics = diagnostics.Where(d => d.Stage == stage);
        if (query.File is { Length: > 0 } file)
        {
            var needle = file.Trim().Replace('\\', '/').ToLowerInvariant();
            diagnostics = diagnostics.Where(d => d.Path != null && d.Path.ToLower().Contains(needle));
        }
        if (query.Text is { Length: > 0 } text)
        {
            var needle = text.Trim().ToLowerInvariant();
            diagnostics = diagnostics.Where(d => d.Message.ToLower().Contains(needle) || (d.Path != null && d.Path.ToLower().Contains(needle)));
        }
        var rows = await diagnostics.OrderBy(d => d.Id).Take(MaxEntries).ToListAsync(cancellationToken);
        var entries = new List<IndexLogEntry>(rows.Count + 16);
        if (query.File is not { Length: > 0 }) entries.AddRange(Lifecycle(run));
        foreach (var d in rows)
        {
            entries.Add(new IndexLogEntry
            {
                Timestamp = d.CreatedAt, Level = LevelOf(d.Severity), Stage = d.Stage, Component = d.Component, Path = d.Path, Line = d.Line, Attempts = d.Attempts,
                Message = redact ? await redactor.RedactAsync(d.Message, cancellationToken) ?? "" : d.Message, DiagnosticId = d.Id,
            });
        }
        IEnumerable<IndexLogEntry> filtered = entries;
        if (minimum is not null) filtered = filtered.Where(e => LogLevels.Rank(e.Level) >= LogLevels.Rank(minimum));
        if (query.Stage is { Length: > 0 } s) filtered = filtered.Where(e => e.Stage == s);
        if (query.Text is { Length: > 0 } t) filtered = filtered.Where(e => e.DiagnosticId is not null || e.Message.Contains(t.Trim(), StringComparison.OrdinalIgnoreCase));
        var list = filtered.OrderBy(e => e.Timestamp).ThenBy(e => e.DiagnosticId ?? 0).ToList();
        if (redact)
        {
            for (var i = 0; i < list.Count; i++)
                if (list[i].DiagnosticId is null) list[i] = list[i] with { Message = await redactor.RedactAsync(list[i].Message, cancellationToken) ?? "" };
        }
        return list;
    }

    /// <summary>Synthesized entries: queued, started (queue wait), phase timings (Debug) and the outcome.</summary>
    internal static IEnumerable<IndexLogEntry> Lifecycle(IndexRun run)
    {
        yield return Entry(run.QueuedAt, LogLevels.Information,
            $"Run queued ({run.Trigger}{(run.FullRebuild ? ", full rebuild" : ", incremental")}).");
        if (run.StartedAt is { } started)
        {
            yield return Entry(started, LogLevels.Information,
                $"Run started after {Math.Max(0, (started - run.QueuedAt).TotalSeconds).ToString("0.0", CultureInfo.InvariantCulture)} s in the queue.");
        }
        if (run.FinishedAt is not { } finished) yield break;
        var timings = IndexRunTimings.From(run);
        if (timings is not null)
        {
            foreach (var (stage, ms) in new[] { ("scan", run.ScanMs), ("read", run.ReadMs), ("parse", run.ParseMs), ("store", run.StoreMs), ("corpus", run.CorpusMs),
                         ("link", run.LinkMs), ("embed", run.EmbedMs) })
                yield return Entry(finished, LogLevels.Debug, $"Phase {stage}: {ms.ToString(CultureInfo.InvariantCulture)} ms.", stage);
            yield return Entry(finished, LogLevels.Debug, string.Create(CultureInfo.InvariantCulture,
                $"Resources: {run.CpuTimeMs} ms CPU time ({timings.CpuPercent?.ToString("0.0", CultureInfo.InvariantCulture) ?? "?"}% average), peak working set {run.PeakWorkingSetBytes / 1_048_576} MB, {run.BytesRead / 1024} KB read."));
        }
        var level = run.Status switch
        {
            IndexRunStatus.Failed => LogLevels.Error,
            IndexRunStatus.CompletedWithErrors or IndexRunStatus.Cancelled or IndexRunStatus.Interrupted => LogLevels.Warning,
            _ => LogLevels.Information,
        };
        var duration = run.Duration is { } d ? $" in {d.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s" : "";
        yield return Entry(finished, level, $"Run {run.Status}{duration}. {run.Summary}{(run.Error is null ? "" : " Error: " + run.Error)}".Trim());

        static IndexLogEntry Entry(DateTimeOffset at, string level, string message, string stage = "run") =>
            new() { Timestamp = at, Level = level, Stage = stage, Message = message };
    }

    private IndexRunSummary Sanitize(IndexRunSummary summary, AccessScope scope)
    {
        if (scope.CanManage(summary.ProjectId)) return summary;
        // Errors of failed runs can contain server paths: readers get them with paths redacted (synchronously from the cache).
        return summary with
        {
            Error = summary.Error is null ? null : PathRedactor.Redact(summary.Error, []),
            Summary = summary.Summary is null ? null : PathRedactor.Redact(summary.Summary, []),
        };
    }

    private async Task<IndexRun> FindAsync(AccessScope scope, Guid runId, CancellationToken cancellationToken)
    {
        var run = await db.IndexRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == runId, cancellationToken);
        if (run is null || !scope.CanRead(run.ProjectId)) throw new NotFoundException("Run not found.");
        return run;
    }

    private async Task<List<string>> ReadableAsync(AccessScope scope, string? projectId, CancellationToken cancellationToken)
    {
        var all = await projectsDb.Projects.AsNoTracking().Select(p => p.Id).ToListAsync(cancellationToken);
        var ids = all.Where(scope.CanRead).Where(p => projectId is null || string.Equals(p, projectId.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (projectId is not null && ids.Count == 0) throw new NotFoundException($"Project '{projectId}' was not found or you do not have access to it.");
        return ids;
    }

    internal static string LevelOf(DiagnosticSeverity severity) => severity switch
    {
        DiagnosticSeverity.Error => LogLevels.Error,
        DiagnosticSeverity.Warning => LogLevels.Warning,
        _ => LogLevels.Information,
    };
}
