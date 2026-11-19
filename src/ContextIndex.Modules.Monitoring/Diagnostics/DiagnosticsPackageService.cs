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
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring.Diagnostics;

/// <summary>
/// Builds a support package (ZIP): version, OS/runtime, modules and providers, health, resources, settings,
/// configuration validation, sanitized recent errors and indexing failure summaries. Never included: secrets, tokens,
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
    PathRedactor redactor)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter() },
    };

    public async Task<(byte[] Content, string FileName)> BuildAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException("Administrator permission is required.");
        var since = DateTimeOffset.UtcNow.AddDays(-30);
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
                LastFailure = lastFailed is null ? null : new { lastFailed.QueuedAt, Error = await redactor.RedactAsync(lastFailed.Error, cancellationToken) },
            });
        }

        var recentErrors = new List<object?[]>();
        foreach (var d in errors)
            recentErrors.Add([d.CreatedAt, d.ProjectId, d.Stage, d.Component, d.Path, d.Line, await redactor.RedactAsync(d.Message, cancellationToken)]);

        var package = new
        {
            GeneratedAt = DateTimeOffset.UtcNow,
            Product = "ContextIndex",
            host.Version,
            host.HostKind,
            host.DeploymentMode,
            OperatingSystem = RuntimeInformation.OSDescription,
            Architecture = RuntimeInformation.OSArchitecture.ToString(),
            Runtime = RuntimeInformation.FrameworkDescription,
            Environment.ProcessorCount,
            Database = new { host.DatabaseProvider, Reachable = reachable, storage.DatabaseSizeBytes },
            Modules = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => a.GetName().Name?.StartsWith("ContextIndex.", StringComparison.Ordinal) == true)
                .Select(a => new { Name = a.GetName().Name, Version = a.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? a.GetName().Version?.ToString() })
                .OrderBy(a => a.Name, StringComparer.Ordinal).ToList(),
            EmbeddingProviders = providerFactories.Select(f => new { f.ProviderId, f.DisplayName }).ToList(),
            // Endpoints are omitted: they may carry credentials.
            EmbeddingProfiles = (await profiles.ListAsync(cancellationToken)).Select(p => new { p.Id, p.Provider, p.Model, p.Dimensions, p.Enabled, p.IsDefault, HasEndpoint = p.Endpoint is not null, p.AllowRemoteEndpoint }).ToList(),
            Features = new { host.OAuthEnabled, host.RemoteMcpEnabled, host.OpenTelemetryExportConfigured, host.EmbeddingAcceleration, host.EmbeddingParallelism },
            ConfigurationFindings = host.ValidateConfiguration(),
            Resources = resources is null ? null : resources with { Disk = resources.Disk is null ? null : resources.Disk with { Volume = "<data volume>" } },
            SystemSettings = await systemSettings.GetAsync(cancellationToken),
            MonitoringSettings = await monitoringSettings.GetAsync(cancellationToken),
            Projects = projectSummaries,
            OpenNotifications = (await notifications.ListAsync(scope, false, null, 100, cancellationToken)).Items
                .Select(n => new { n.Kind, n.Severity, n.Title, n.ProjectId, n.CreatedAt, n.UpdatedAt, n.Occurrences }).ToList(),
            RecentErrorCount = errors.Count,
        };

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            await WriteAsync(zip, "diagnostics.json", JsonSerializer.Serialize(package, Json));
            await WriteAsync(zip, "recent-errors.csv", Csv.Write(["timestamp", "project", "stage", "component", "path", "line", "message"], recentErrors));
            await WriteAsync(zip, "indexing-runs.csv", Csv.Write(
                ["queued_at", "project", "status", "trigger", "full_rebuild", "duration_s", "files_discovered", "files_failed", "chunks_embedded", "cpu_ms", "peak_working_set_bytes"],
                runs.OrderByDescending(r => r.QueuedAt).Take(1000).Select(r => new object?[]
                {
                    r.QueuedAt, r.ProjectId, r.Status.ToString(), r.Trigger.ToString(), r.FullRebuild, r.Duration?.TotalSeconds, r.FilesDiscovered, r.FilesFailed,
                    r.ChunksEmbedded, r.CpuTimeMs, r.PeakWorkingSetBytes,
                })));
            await WriteAsync(zip, "README.txt",
                "ContextIndex diagnostics package.\r\nContains no secrets, tokens, connection strings, embedding endpoints, document contents or query texts; " +
                "server paths are replaced by placeholders such as <project/folder>, <data>, <home> and <path>.\r\n");
        }
        return (buffer.ToArray(), $"contextindex-diagnostics-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.zip");
    }

    private static async Task WriteAsync(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        await using var stream = entry.Open();
        await stream.WriteAsync(Encoding.UTF8.GetBytes(content));
    }

    private static async Task<bool> SafeAsync(Func<Task<bool>> check)
    {
        try { return await check(); }
        catch (Exception ex) when (ex is not OperationCanceledException) { return false; }
    }
}
