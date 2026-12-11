// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Api;

/// <summary>The watch state of one project (Indexing page, project page).</summary>
/// <param name="ProjectId">The project.</param>
/// <param name="Mode">Its effective indexing mode (Watch, Interval, Manual).</param>
/// <param name="Watched">True when the project's mode is Watch and it is enabled.</param>
/// <param name="Problems">Folders of the project that are not watched now, with the reason.</param>
public sealed record ProjectWatchState(string ProjectId, string Mode, bool Watched, IReadOnlyList<WatchProblem> Problems);

/// <summary>Whether Git can be used on the server, and the watch state of the readable projects.</summary>
/// <param name="GitAvailable">False when no git executable was found (Git folders are then indexed as plain folders).</param>
/// <param name="Projects">The readable projects with their watch state.</param>
public sealed record IndexingWatchStatus(bool GitAvailable, IReadOnlyList<ProjectWatchState> Projects);

/// <summary>Counts of the diagnostics page (null when the management database could not be read).</summary>
public sealed record DiagnosticsCounts(int Users, int ActiveApiKeys, int Projects, int Folders, int AuditEvents);

/// <summary>The configuration the diagnostics page shows (secrets redacted).</summary>
public sealed record DiagnosticsConfiguration(string DeploymentMode, string? PublicBaseUrl, bool RemoteMcpEnabled, int RemoteMcpRequestsPerMinute,
    bool ExternalSignInEnabled, string? ExternalSignInAuthority, bool PluginsEnabled, string DatabaseProvider, string DatabaseSource, string ConnectionString);

/// <summary>The folders of the installation.</summary>
public sealed record DiagnosticsPaths(string DataDirectory, string ModelsDirectory, string PluginsDirectory, string GitMirrorsDirectory);

/// <summary>Administration → Diagnostics as one document.</summary>
/// <param name="Version">The version and build.</param>
/// <param name="UptimeSeconds">Seconds since the process started.</param>
/// <param name="DatabaseOk">True when the management database answered.</param>
/// <param name="DatabaseLatencyMs">The time of a count query on the management database.</param>
/// <param name="DatabaseError">Why the database could not be read, else null.</param>
/// <param name="Counts">Users, active API keys, projects, folders, audit entries.</param>
/// <param name="Configuration">Deployment, public address, remote MCP, external sign-in, plugins, database.</param>
/// <param name="Paths">The folders of the installation.</param>
/// <param name="GitAvailable">Whether Git can be used.</param>
/// <param name="RunningIndexRuns">Indexing runs running now.</param>
/// <param name="WatchProblems">Folders of watched projects that are not watched now.</param>
/// <param name="RecentErrors">The 25 newest indexing errors.</param>
/// <param name="SourcePolicy">The source-folder policy and its violations.</param>
public sealed record DiagnosticsReport(string Version, double UptimeSeconds, bool DatabaseOk, long? DatabaseLatencyMs, string? DatabaseError, DiagnosticsCounts? Counts,
    DiagnosticsConfiguration Configuration, DiagnosticsPaths Paths, bool GitAvailable, int RunningIndexRuns, int WatchProblems,
    IReadOnlyList<DiagnosticSummary> RecentErrors, SourcePolicyReport SourcePolicy, string BuildState);

/// <summary>
/// Read views of the pages that had no endpoint (docs/CLI-API-PARITY.md): the caller's own MCP usage, the watch state and Git availability,
/// the hardware fit of a model that is not installed, the knowledge storage size and the diagnostics page.
/// </summary>
public static class DiagnosticsEndpoints
{
    public static IEndpointRouteBuilder MapDiagnosticsApi(this IEndpointRouteBuilder app)
    {
        var account = app.MapGroup("/api/v1/account").RequireAuthorization(Policies.Write).AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>()
            .WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api").WithTags("Account").WithProblemResponses();
        account.MapGet("/usage/mcp", async (HttpContext http, RequestAnalyticsService requests, string? range, DateTimeOffset? from, DateTimeOffset? to) =>
            {
                var scope = await http.GetAccessScopeAsync();
                if (string.IsNullOrEmpty(scope.UserId) || scope.UserId == "local") throw new Core.Security.AccessDeniedException(Core.Text.ServiceMessages.NtfSignInRequired);
                await requests.FlushPendingAsync(http.RequestAborted);
                return Results.Ok(await requests.GetMcpAsync(new RequestQuery { Range = range, From = from, To = to, UserId = scope.UserId, MaxGroups = 100 },
                    http.RequestAborted));
            })
            .WithSummary("The caller's own MCP usage (tools, clients, errors, latency) in a range, like My usage (API keys and OAuth tokens count for their owner).")
            .WithDescription("range: 24h, 7d (default), 30d or 365d; or from and to.")
            .Produces<McpAnalytics>();

        var read = app.MapGroup("/api/v1").RequireAuthorization(Policies.KnowledgeRead).AddEndpointFilter<DomainExceptionFilter>()
            .RequireRateLimiting("api").WithTags("Indexing").WithProblemResponses();
        read.MapGet("/indexing/watch", async (HttpContext http, IProjectsDb projects, ISettingsStore settings, IIndexingCoordinator coordinator, IGitInspector git) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var system = await settings.GetAsync(http.RequestAborted);
                var problems = coordinator.WatchProblems;
                var states = (await projects.Projects.AsNoTracking().OrderBy(p => p.Id).ToListAsync(http.RequestAborted))
                    .Where(p => scope.CanRead(p.Id))
                    .Select(p =>
                    {
                        var mode = IndexingCoordinator.EffectiveMode(p, system);
                        return new ProjectWatchState(p.Id, mode.ToString(), p.Enabled && mode == IndexingMode.Watch,
                            problems.Where(w => w.ProjectId == p.Id).ToList());
                    }).ToList();
                return Results.Ok(new IndexingWatchStatus(git.IsGitAvailable, states));
            })
            .WithSummary("Whether Git is available on the server, and the watch state of the readable projects with the folders that are not watched now.")
            .Produces<IndexingWatchStatus>();

        var admin = app.MapGroup("/api/v1/admin").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api")
            .WithTags("Administration").WithProblemResponses();
        admin.MapGet("/embedding-hardware/compatibility", async (HttpContext http, EmbeddingHardwareService hardware, string? model, long? bytes, bool? gpuRecommended) =>
            {
                if (bytes is not > 0) throw ValidationException.For("bytes", "The size of the model in bytes is required.");
                return Results.Ok(await hardware.GetCompatibilityAsync(await http.GetAccessScopeAsync(), string.IsNullOrWhiteSpace(model) ? "candidate" : model.Trim(),
                    new EmbeddingModelTraits(gpuRecommended ?? false, bytes.Value), http.RequestAborted));
            })
            .WithSummary("Where a model that is not installed yet could run here: memory it needs on the CPU and a GPU, the device the default would give it and every option with the reason it cannot work.")
            .WithDescription("bytes: the size of its files; gpuRecommended=true for a precision made for GPUs (fp16). model names it in the answer. Nothing is downloaded.")
            .Produces<EmbeddingModelCompatibility>();
        admin.MapGet("/monitoring/knowledge-storage", async (HttpContext http, IKnowledgeIndexReader reader) =>
                Results.Ok(await reader.GetStorageInfoAsync(http.RequestAborted)))
            .WithTags("Monitoring administration")
            .WithSummary("The knowledge storage of the shared database: provider, size in bytes and a description (System monitor).")
            .Produces<StorageInfo>();
        admin.MapGet("/diagnostics", async (HttpContext http, IIdentityDb identity, IProjectsDb projects, IndexStatusService status, SourcePolicyService policy,
                ContextIndexOptions options, DataPaths paths, EffectiveDatabase database, IGitInspector git, IIndexingCoordinator coordinator,
                Infrastructure.Plugins.HostBuildState build) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var ct = http.RequestAborted;
                var stopwatch = Stopwatch.StartNew();
                DiagnosticsCounts? counts = null;
                long? latency = null;
                string? error = null;
                try
                {
                    var users = await identity.Users.CountAsync(ct);
                    latency = stopwatch.ElapsedMilliseconds;
                    var now = DateTimeOffset.UtcNow;
                    var keys = (await identity.ApiKeys.AsNoTracking().Where(k => k.RevokedAt == null).ToListAsync(ct)).Count(k => k.IsActive(now));
                    counts = new DiagnosticsCounts(users, keys, await projects.Projects.CountAsync(ct), await projects.Projects.SelectMany(p => p.Folders).CountAsync(ct),
                        await identity.AuditEvents.CountAsync(ct));
                }
                catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or System.Data.Common.DbException)
                {
                    error = ex.Message;
                }
                var (errors, _) = await status.GetDiagnosticsAsync(scope, null, null, "error", 0, 25, ct);
                return Results.Ok(new DiagnosticsReport(Core.Versioning.ProductInfo.Current.Describe(),
                    (DateTime.UtcNow - Process.GetCurrentProcess().StartTime.ToUniversalTime()).TotalSeconds, error is null, latency, error, counts,
                    new DiagnosticsConfiguration(options.DeploymentMode.ToString(), options.PublicBaseUrl, options.RemoteMcp.Enabled, options.RemoteMcp.RequestsPerMinute,
                        options.Oidc.Enabled, options.Oidc.Enabled ? options.Oidc.Authority : null, options.Plugins.Enabled, database.Provider.ToString(), database.Source,
                        DatabaseBootstrap.Redact(database.ConnectionString)),
                    new DiagnosticsPaths(paths.DataDirectory, paths.ModelsDirectory, paths.PluginsDirectory, paths.GitMirrorsDirectory),
                    git.IsGitAvailable, coordinator.RunningRuns.Count, coordinator.WatchProblems.Count, errors, await policy.GetReportAsync(scope, ct), build.State));
            })
            .WithSummary("Administration → Diagnostics as one document: version, uptime, database health and latency, counts, configuration (secrets redacted), folders, Git, running runs, watch problems, recent indexing errors and the source policy.")
            .Produces<DiagnosticsReport>();
        return app;
    }
}
