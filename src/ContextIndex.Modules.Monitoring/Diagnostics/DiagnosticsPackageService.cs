// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Monitoring.Notifications;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring.Diagnostics;

/// <summary>Formats of the diagnostics package.</summary>
public static class DiagnosticsFormats
{
    public const string Zip = "zip";
    public const string Html = "html";
    public const string Pdf = "pdf";
    public static readonly IReadOnlyList<string> All = [Zip, Html, Pdf];
}

/// <summary>
/// Further sections of the diagnostics package contributed by other layers (AI runtime, plugins). Values are serialized into
/// <c>diagnostics.json</c> and rendered by the HTML and PDF reports; they must never contain secrets, tokens, endpoints with
/// credentials or unredacted server paths (use the <see cref="PathRedactor"/>).
/// </summary>
public interface IDiagnosticsContributor
{
    Task<IReadOnlyDictionary<string, object?>> CollectAsync(AccessScope scope, PathRedactor redactor, CancellationToken cancellationToken);
}

/// <summary>
/// Everything a diagnostics package contains, already sanitized: the ZIP, the HTML report and the PDF report are rendered from
/// this one object, so the three formats show the same facts with exactly the same redaction.
/// </summary>
public sealed record DiagnosticsData
{
    public DateTimeOffset GeneratedAt { get; init; }
    /// <summary>The content of <c>diagnostics.json</c>.</summary>
    public required JsonElement Package { get; init; }
    public IReadOnlyList<string> ErrorColumns { get; init; } = [];
    public IReadOnlyList<object?[]> RecentErrors { get; init; } = [];
    public IReadOnlyList<string> RunColumns { get; init; } = [];
    public IReadOnlyList<object?[]> Runs { get; init; } = [];

    public const string Readme =
        "ContextIndex diagnostics package.\r\nContains no secrets, tokens, connection strings, embedding endpoints, document contents or query texts; " +
        "server paths are replaced by placeholders such as <project/folder>, <data>, <home> and <path>.\r\n";
}

/// <summary>
/// Builds a support package as ZIP (<c>diagnostics.json</c>, CSV files), as a self-contained HTML report or as a PDF report:
/// version, OS/runtime, modules and providers, health, resources (with a 7-day summary), settings, configuration validation,
/// AI runtime and GPU, plugins, sanitized recent errors and indexing failure summaries. Never included: secrets, tokens,
/// connection strings, embedding endpoints, document contents, query texts or unredacted server paths.
/// </summary>
public sealed class DiagnosticsPackageService(
    IMonitoringHostInfo host,
    IMonitoringDb db,
    IProjectsDb projectsDb,
    IKnowledgeIndexReader reader,
    ISettingsStore systemSettings,
    IMonitoringSettingsStore monitoringSettings,
    IEmbeddingProfileStore profiles,
    IEnumerable<IEmbeddingProviderFactory> providerFactories,
    OperationsService operations,
    NotificationService notifications,
    PathRedactor redactor,
    ResourceHistoryService history,
    IEnumerable<IDiagnosticsContributor> contributors)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Metrics of the 7-day resource summary (hourly averages and maxima).</summary>
    public static readonly IReadOnlyList<string> SummaryMetrics =
    [
        ResourceMetrics.HostCpuPercent, ResourceMetrics.ProcessCpuPercent, ResourceMetrics.HostMemoryUsedPercent, ResourceMetrics.DiskActivePercent,
        ResourceMetrics.GpuUtilizationPercent, ResourceMetrics.TemperatureMaxCelsius,
    ];

    /// <summary>The ZIP package (the original format).</summary>
    public async Task<(byte[] Content, string FileName)> BuildAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var data = await CollectAsync(scope, cancellationToken);
        return (Zip(data), FileName(data, DiagnosticsFormats.Zip));
    }

    /// <summary>The package in <paramref name="format"/> (zip, html or pdf) with the report labels of <paramref name="text"/>.</summary>
    public async Task<(byte[] Content, string ContentType, string FileName)> BuildAsync(AccessScope scope, string? format, DiagnosticsReportText? text,
        CancellationToken cancellationToken)
    {
        var kind = string.IsNullOrWhiteSpace(format) ? DiagnosticsFormats.Zip : format.Trim().ToLowerInvariant();
        if (!DiagnosticsFormats.All.Contains(kind)) throw new ArgumentException("format must be one of: " + string.Join(", ", DiagnosticsFormats.All) + ".");
        var data = await CollectAsync(scope, cancellationToken);
        text ??= DiagnosticsReportText.English;
        return kind switch
        {
            DiagnosticsFormats.Html => (Encoding.UTF8.GetBytes(DiagnosticsHtmlReport.Render(data, text)), "text/html; charset=utf-8", FileName(data, kind)),
            DiagnosticsFormats.Pdf => (DiagnosticsPdfReport.Render(data, text), "application/pdf", FileName(data, kind)),
            _ => (Zip(data), "application/zip", FileName(data, kind)),
        };
    }

    public static string FileName(DiagnosticsData data, string format) =>
        $"contextindex-diagnostics-{data.GeneratedAt.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.{format}";

    /// <summary>Collects and sanitizes the package content (administrators only).</summary>
    public async Task<DiagnosticsData> CollectAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException("Administrator permission is required.");
        var generatedAt = DateTimeOffset.UtcNow;
        var since = generatedAt.AddDays(-30);
        var reachable = await SafeAsync(() => db.CanConnectAsync(cancellationToken));
        var projects = await projectsDb.Projects.AsNoTracking().Include(p => p.Folders).OrderBy(p => p.Id).ToListAsync(cancellationToken);
        var stats = (await reader.GetStatisticsAsync(projects.Select(p => p.Id).ToList(), cancellationToken)).ToDictionary(s => s.ProjectId);
        var runs = await db.IndexRuns.AsNoTracking().Where(r => r.QueuedAt >= since).ToListAsync(cancellationToken);
        var errors = await db.IndexDiagnostics.AsNoTracking().Where(d => d.Severity == DiagnosticSeverity.Error)
            .OrderByDescending(d => d.Id).Take(200).ToListAsync(cancellationToken);
        var storage = await reader.GetStorageInfoAsync(cancellationToken);
        var resources = operations.Current();

        var projectSummaries = new List<object>();
        foreach (var project in projects)
        {
            stats.TryGetValue(project.Id, out var s);
            var projectRuns = runs.Where(r => r.ProjectId == project.Id).OrderByDescending(r => r.QueuedAt).ToList();
            var lastFailed = projectRuns.FirstOrDefault(r => r.Status == IndexRunStatus.Failed);
            projectSummaries.Add(new
            {
                project.Id, project.Enabled, IndexingMode = project.IndexingMode.ToString(), Folders = project.Folders.Count,
                FolderKinds = project.Folders.Select(f => $"{f.Kind}/{f.GitMode}").Distinct().ToList(),
                Documents = s?.Documents ?? 0, Chunks = s?.Chunks ?? 0, EmbeddedChunks = s?.EmbeddedChunks ?? 0, UnresolvedRelations = s?.UnresolvedRelations ?? 0,
                RunsLast30Days = projectRuns.Count,
                RunsByStatus = projectRuns.GroupBy(r => r.Status.ToString()).ToDictionary(g => g.Key, g => g.Count()),
                FilesFailedLast30Days = projectRuns.Sum(r => r.FilesFailed),
                LastRun = projectRuns.FirstOrDefault() is { } last ? new { Status = last.Status.ToString(), last.QueuedAt, last.FinishedAt, DurationSeconds = last.Duration?.TotalSeconds } : null,
                // Another user's personal project: counts and states only (its error texts can name its files).
                LastFailure = lastFailed is null ? null : new
                {
                    lastFailed.QueuedAt,
                    Error = scope.IsHidden(project.Id) ? null : await redactor.RedactAsync(lastFailed.Error, cancellationToken),
                },
            });
        }

        var recentErrors = new List<object?[]>();
        foreach (var d in errors)
            recentErrors.Add(scope.IsHidden(d.ProjectId)
                ? [d.CreatedAt, d.ProjectId, d.Stage, d.Component, null, null, null]
                : [d.CreatedAt, d.ProjectId, d.Stage, d.Component, d.Path, d.Line, await redactor.RedactAsync(d.Message, cancellationToken)]);

        var package = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["generatedAt"] = generatedAt,
            ["product"] = "ContextIndex",
            ["version"] = host.Version,
            ["hostKind"] = host.HostKind,
            ["deploymentMode"] = host.DeploymentMode,
            ["operatingSystem"] = RuntimeInformation.OSDescription,
            ["architecture"] = RuntimeInformation.OSArchitecture.ToString(),
            ["runtime"] = RuntimeInformation.FrameworkDescription,
            ["processorCount"] = Environment.ProcessorCount,
            ["database"] = new { host.DatabaseProvider, Reachable = reachable, storage.DatabaseSizeBytes, StorageDescription = await redactor.RedactAsync(storage.Description, cancellationToken) },
            ["modules"] = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => a.GetName().Name?.StartsWith("ContextIndex.", StringComparison.Ordinal) == true)
                .Select(a => new { Name = a.GetName().Name, Version = a.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? a.GetName().Version?.ToString() })
                .OrderBy(a => a.Name, StringComparer.Ordinal).ToList(),
            ["embeddingProviders"] = providerFactories.Select(f => new { f.ProviderId, f.DisplayName }).ToList(),
            // Endpoints are omitted: they may carry credentials.
            ["embeddingProfiles"] = (await profiles.ListAsync(cancellationToken)).Select(p => new { p.Id, p.Provider, p.Model, p.Dimensions, p.Enabled, p.IsDefault, HasEndpoint = p.Endpoint is not null, p.AllowRemoteEndpoint }).ToList(),
            ["features"] = new { host.OAuthEnabled, host.RemoteMcpEnabled, host.OpenTelemetryExportConfigured, host.EmbeddingAcceleration, host.EmbeddingParallelism },
            ["configurationFindings"] = host.ValidateConfiguration(),
            ["resources"] = resources is null ? null : resources with { Disk = resources.Disk is null ? null : resources.Disk with { Volume = "<data volume>" } },
            ["resourceSummary"] = await SummaryAsync(cancellationToken),
            ["systemSettings"] = await systemSettings.GetAsync(cancellationToken),
            ["monitoringSettings"] = await monitoringSettings.GetAsync(cancellationToken),
            ["projects"] = projectSummaries,
            ["openNotifications"] = (await notifications.ListAsync(scope, false, null, 100, cancellationToken)).Items
                .Select(n => new { n.Kind, n.Severity, n.Title, n.ProjectId, n.CreatedAt, n.UpdatedAt, n.Occurrences }).ToList(),
            ["recentErrorCount"] = errors.Count,
        };
        foreach (var contributor in contributors)
        {
            try
            {
                foreach (var (key, value) in await contributor.CollectAsync(scope, redactor, cancellationToken))
                    if (!package.ContainsKey(key)) package[key] = value;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A failing section must not prevent the package (the exception text is not included: it may contain paths).
                package["contributor:" + contributor.GetType().Name] = new { Error = ex.GetType().Name };
            }
        }

        return new DiagnosticsData
        {
            GeneratedAt = generatedAt,
            Package = JsonSerializer.SerializeToElement(package, Json),
            ErrorColumns = ["timestamp", "project", "stage", "component", "path", "line", "message"],
            RecentErrors = recentErrors,
            RunColumns = ["queued_at", "project", "status", "trigger", "full_rebuild", "duration_s", "files_discovered", "files_failed", "chunks_embedded", "cpu_ms", "peak_working_set_bytes"],
            Runs = runs.OrderByDescending(r => r.QueuedAt).Take(1000).Select(r => new object?[]
            {
                r.QueuedAt, r.ProjectId, r.Status.ToString(), r.Trigger.ToString(), r.FullRebuild, r.Duration?.TotalSeconds, r.FilesDiscovered, r.FilesFailed,
                r.ChunksEmbedded, r.CpuTimeMs, r.PeakWorkingSetBytes,
            }).ToList(),
        };
    }

    /// <summary>Hourly averages and maxima of the last 7 days (the resource charts of the reports).</summary>
    private async Task<object?> SummaryAsync(CancellationToken cancellationToken)
    {
        try
        {
            var summary = await history.GetAsync(SummaryMetrics, "7d", null, null, null, cancellationToken);
            return new
            {
                summary.From, summary.To, summary.Resolution, summary.Instance,
                Series = summary.Series.Where(s => s.Points.Count > 0).Select(s => new
                {
                    s.Metric,
                    Points = s.Points.Select(p => new[] { p.Start.ToUnixTimeSeconds(), p.Average, p.Max }).ToList(),
                }).ToList(),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    public static byte[] Zip(DiagnosticsData data)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, "diagnostics.json", JsonSerializer.Serialize(data.Package, Json));
            Write(zip, "recent-errors.csv", Csv.Write(data.ErrorColumns, data.RecentErrors));
            Write(zip, "indexing-runs.csv", Csv.Write(data.RunColumns, data.Runs));
            Write(zip, "README.txt", DiagnosticsData.Readme);
        }
        return buffer.ToArray();
    }

    private static void Write(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(Encoding.UTF8.GetBytes(content));
    }

    private static async Task<bool> SafeAsync(Func<Task<bool>> check)
    {
        try { return await check(); }
        catch (Exception ex) when (ex is not OperationCanceledException) { return false; }
    }
}
