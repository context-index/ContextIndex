// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>The vector space versions of every project (document <c>extension-points.vector-spaces</c>).</summary>
public sealed class VectorSpaceDocument
{
    public List<VectorSpaceVersionInfo> Versions { get; set; } = [];
}

/// <summary>A request to build a new vector space version of a project with another embedding profile.</summary>
public sealed record VectorSpaceCreateRequest(string? ProfileId);

/// <summary>
/// The core of the zero-downtime embedding model switch (extension point <c>vector-space-builder</c>): the versions of each project's vector
/// space, the atomic swap of the active version, the rollback to the previous one and the retention of the vectors of every version that is
/// building, ready or retired. Building a version needs a selected, licensed builder plugin; without one nothing here changes the behaviour
/// (a project switches its model as before, in place). Every change is audited.
/// </summary>
public sealed class VectorSpaceService(ExtensionStateStore state, IExtensionPointResolver resolver, IServiceScopeFactory scopes, ILogger<VectorSpaceService> logger,
    ExtensionUsageMeter? meter = null, TimeProvider? time = null) : IVectorSpaceBuildHost
{
    public const string Document = "vector-spaces";

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, (CancellationTokenSource Cancel, Task Build)> builds = new(StringComparer.Ordinal);

    /// <summary>The versions of a project, newest first.</summary>
    public async Task<IReadOnlyList<VectorSpaceVersionInfo>> ListAsync(AccessScope scope, string projectId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var document = await state.GetAsync<VectorSpaceDocument>(Document, cancellationToken);
        return document.Versions.Where(v => v.ProjectId == Normalize(projectId)).OrderByDescending(v => v.Version).ToList();
    }

    /// <summary>The model keys whose vectors must be kept: every version that is building, ready or retired (for maintenance).</summary>
    public async Task<IReadOnlyCollection<string>> RetainedModelKeysAsync(CancellationToken cancellationToken)
    {
        var document = await state.GetAsync<VectorSpaceDocument>(Document, cancellationToken);
        return document.Versions.Where(v => v.State is VectorSpaceStates.Building or VectorSpaceStates.Ready or VectorSpaceStates.Retired)
            .Select(v => v.ModelKey).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>Creates a version for another embedding profile and starts building it with the selected builder plugin.</summary>
    public async Task<VectorSpaceVersionInfo> CreateAsync(AccessScope scope, string projectId, VectorSpaceCreateRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var builder = resolver.Resolve<IVectorSpaceBuilder>(PluginExtensionPoints.VectorSpaceBuilder)
                      ?? throw new InvalidOperationException("Building a vector space in the background needs a vector-space-builder plugin (Administration → Plugins → Extension points).");
        projectId = Normalize(projectId);
        using var scopeServices = scopes.CreateScope();
        var db = scopeServices.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken)
                      ?? throw new NotFoundException($"Project '{projectId}' was not found.");
        var profiles = scopeServices.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>();
        var profile = string.IsNullOrWhiteSpace(request.ProfileId) ? null : await profiles.GetAsync(request.ProfileId.Trim(), cancellationToken);
        if (profile is null || !profile.Enabled)
            throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]> { ["profileId"] = ["An enabled embedding profile is required."] });
        var current = project.EmbeddingProfileId is { } own ? await profiles.GetAsync(own, cancellationToken) : await profiles.GetDefaultAsync(cancellationToken);
        if (current is not null && string.Equals(current.ModelKey, profile.ModelKey, StringComparison.Ordinal))
            throw new InvalidOperationException("The project already uses this model; a new vector space needs another model.");
        VectorSpaceVersionInfo? created = null;
        await state.UpdateAsync<VectorSpaceDocument>(Document, scope.DisplayName, document =>
        {
            var mine = document.Versions.Where(v => v.ProjectId == projectId).ToList();
            if (mine.Any(v => v.State == VectorSpaceStates.Building))
                throw new InvalidOperationException("A vector space of this project is being built already; cancel it first.");
            var now = clock.GetUtcNow();
            // The vector space in use before versions were recorded becomes version 1.
            if (current is not null && mine.All(v => v.State != VectorSpaceStates.Active))
            {
                var first = new VectorSpaceVersionInfo(NewId(), projectId, mine.Select(v => v.Version).DefaultIfEmpty(0).Max() + 1, current.Id, current.ModelKey,
                    VectorSpaceStates.Active, now, now, now, null, null, null, "The vector space in use when versions were first recorded.");
                document.Versions.Add(first);
                mine.Add(first);
            }
            created = new VectorSpaceVersionInfo(NewId(), projectId, mine.Select(v => v.Version).DefaultIfEmpty(0).Max() + 1, profile.Id, profile.ModelKey,
                VectorSpaceStates.Building, now, null, null, null, 0, null, null);
            document.Versions.Add(created);
            return document;
        }, cancellationToken);
        await AuditAsync(scope.DisplayName, scope.UserId, "vector-space.version-created", Target(created!), true,
            $"version {created!.Version}; profile {profile.Id}; model {profile.ModelKey}; builder {builder.Key}", cancellationToken);
        meter?.Count("vector-spaces.created");
        Start(created!, builder);
        return created!;
    }

    /// <summary>Cancels a build (the version is marked failed; its vectors are kept until it is removed).</summary>
    public async Task<VectorSpaceVersionInfo> CancelAsync(AccessScope scope, string versionId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        if (builds.TryRemove(versionId, out var running)) await running.Cancel.CancelAsync();
        var version = await ChangeAsync(versionId, scope.DisplayName, v => v.State == VectorSpaceStates.Building
            ? v with { State = VectorSpaceStates.Failed, Note = "Cancelled by an administrator." }
            : throw new InvalidOperationException("Only a version that is being built can be cancelled."), cancellationToken);
        await AuditAsync(scope.DisplayName, scope.UserId, "vector-space.build-cancelled", Target(version), true, $"version {version.Version}", cancellationToken);
        meter?.Count("vector-spaces.cancelled");
        return version;
    }

    /// <summary>Activates a ready version (an administrator; plugins use <see cref="IVectorSpaceBuildHost.ActivateAsync"/>).</summary>
    public Task<VectorSpaceVersionInfo> ActivateAsync(AccessScope scope, string versionId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        return ActivateCoreAsync(versionId, scope.DisplayName, scope.UserId, "vector-space.version-activated", cancellationToken);
    }

    /// <summary>Returns the project to its newest retired version (the active one is retired).</summary>
    public async Task<VectorSpaceVersionInfo> RollbackAsync(AccessScope scope, string projectId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        projectId = Normalize(projectId);
        var document = await state.GetAsync<VectorSpaceDocument>(Document, cancellationToken);
        var previous = document.Versions.Where(v => v.ProjectId == projectId && v.State == VectorSpaceStates.Retired).OrderByDescending(v => v.RetiredAt).FirstOrDefault()
                       ?? throw new InvalidOperationException("The project has no previous vector space to return to.");
        return await ActivateCoreAsync(previous.Id, scope.DisplayName, scope.UserId, "vector-space.rolled-back", cancellationToken, allowRetired: true);
    }

    /// <summary>Removes a retired or failed version (its vectors are deleted by the next maintenance when nothing else uses the model).</summary>
    public async Task RemoveAsync(AccessScope scope, string versionId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        VectorSpaceVersionInfo? removed = null;
        await state.UpdateAsync<VectorSpaceDocument>(Document, scope.DisplayName, document =>
        {
            removed = document.Versions.FirstOrDefault(v => v.Id == versionId) ?? throw new NotFoundException($"Vector space version '{versionId}' was not found.");
            if (removed.State is not (VectorSpaceStates.Retired or VectorSpaceStates.Failed))
                throw new InvalidOperationException("Only retired or failed versions can be removed.");
            document.Versions.Remove(removed);
            return document;
        }, cancellationToken);
        await AuditAsync(scope.DisplayName, scope.UserId, "vector-space.version-removed", Target(removed!), true, $"version {removed!.Version}; model {removed.ModelKey}",
            cancellationToken);
        meter?.Count("vector-spaces.removed");
    }

    /// <summary>Starts the builds that were in progress when the host stopped (when a builder is selected).</summary>
    public async Task ResumeAsync(CancellationToken cancellationToken)
    {
        var builder = resolver.Resolve<IVectorSpaceBuilder>(PluginExtensionPoints.VectorSpaceBuilder);
        if (builder is null) return;
        var document = await state.GetAsync<VectorSpaceDocument>(Document, cancellationToken);
        foreach (var version in document.Versions.Where(v => v.State == VectorSpaceStates.Building)) Start(version, builder);
    }

    // ------------------------------------------------------------------ IVectorSpaceBuildHost (called by the builder plugin)

    public async Task<long> CountPendingAsync(string versionId, CancellationToken cancellationToken)
    {
        var version = await FindAsync(versionId, cancellationToken);
        using var scope = scopes.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IKnowledgeIndexWriter>().CountPendingEmbeddingsAsync(version.ModelKey, [version.ProjectId], cancellationToken);
    }

    public async Task<int> EmbedNextBatchAsync(string versionId, int maxTexts, CancellationToken cancellationToken)
    {
        var version = await FindAsync(versionId, cancellationToken);
        if (version.State != VectorSpaceStates.Building) throw new InvalidOperationException("The version is not being built.");
        using var scope = scopes.CreateScope();
        var writer = scope.ServiceProvider.GetRequiredService<IKnowledgeIndexWriter>();
        var items = await writer.GetPendingEmbeddingsAsync(version.ModelKey, [version.ProjectId], Math.Clamp(maxTexts, 1, 512), cancellationToken);
        if (items.Count == 0) return 0;
        var provider = await scope.ServiceProvider.GetRequiredService<IEmbeddingService>().GetProviderAsync(version.ProfileId, cancellationToken)
                       ?? throw new InvalidOperationException("The version's embedding profile is disabled or missing.");
        if (!string.Equals(provider.ModelKey, version.ModelKey, StringComparison.Ordinal))
            throw new InvalidOperationException("The embedding profile now uses another model than the version; create a new version.");
        var result = await EmbeddingTokenCount.EmbedAsync(provider, items.Select(i => i.Text).ToList(), EmbeddingPurpose.Passage, cancellationToken);
        var vectors = items.Select((item, i) => (item.TextHash, result.Vectors[i])).ToList();
        await writer.StoreEmbeddingsAsync(version.ProjectId, version.ModelKey, vectors[0].Item2.Length, vectors, cancellationToken);
        return items.Count;
    }

    public async Task ReportProgressAsync(string versionId, long embedded, long total, CancellationToken cancellationToken) =>
        await ChangeAsync(versionId, null, v => v with { Embedded = Math.Max(0, embedded), Total = Math.Max(0, total) }, cancellationToken);

    public async Task MarkReadyAsync(string versionId, CancellationToken cancellationToken)
    {
        if (await CountPendingAsync(versionId, cancellationToken) > 0) throw new InvalidOperationException("Texts of the project have no vector of this model yet.");
        var version = await ChangeAsync(versionId, null, v => v.State == VectorSpaceStates.Building
            ? v with { State = VectorSpaceStates.Ready, ReadyAt = clock.GetUtcNow() }
            : throw new InvalidOperationException("Only a version that is being built can become ready."), cancellationToken);
        await AuditAsync("system", null, "vector-space.version-ready", Target(version), true, $"version {version.Version}; model {version.ModelKey}", cancellationToken);
    }

    public async Task MarkFailedAsync(string versionId, string reason, CancellationToken cancellationToken)
    {
        var text = string.IsNullOrWhiteSpace(reason) ? "Failed." : reason.Length > 500 ? reason[..500] : reason;
        var version = await ChangeAsync(versionId, null, v => v with { State = VectorSpaceStates.Failed, Note = text }, cancellationToken);
        await AuditAsync("system", null, "vector-space.version-failed", Target(version), false, $"version {version.Version}: {text}", cancellationToken);
    }

    Task IVectorSpaceBuildHost.ActivateAsync(string versionId, CancellationToken cancellationToken) =>
        ActivateCoreAsync(versionId, "system", null, "vector-space.version-activated", cancellationToken);

    // ------------------------------------------------------------------

    private void Start(VectorSpaceVersionInfo version, ActiveExtension<IVectorSpaceBuilder> builder)
    {
        var cancel = new CancellationTokenSource();
        var task = Task.Run(async () =>
        {
            try
            {
                var document = await state.GetAsync<VectorSpaceDocument>(Document, CancellationToken.None);
                var active = document.Versions.FirstOrDefault(v => v.ProjectId == version.ProjectId && v.State == VectorSpaceStates.Active);
                await builder.Extension.BuildAsync(new VectorSpaceBuildRequest(version, active), this, cancel.Token);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                // Cancelled by an administrator or the host stops: the state was set by CancelAsync, or the build resumes at the next start.
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger.LogWarning(ex, "Building vector space version {Version} of {Project} failed", version.Version, version.ProjectId);
                resolver.ReportFallback(PluginExtensionPoints.VectorSpaceBuilder, builder.Key, "The build failed: " + ex.GetType().Name);
                try { await MarkFailedAsync(version.Id, "The builder plugin failed: " + ex.GetType().Name, CancellationToken.None); }
                catch (Exception inner) when (inner is not OutOfMemoryException) { logger.LogDebug(inner, "Marking the version failed did not work"); }
            }
            finally
            {
                builds.TryRemove(version.Id, out _);
            }
        });
        builds[version.Id] = (cancel, task);
    }

    /// <summary>Stops the running builds (host shutdown); they resume at the next start.</summary>
    public void StopAll()
    {
        foreach (var build in builds.Values) build.Cancel.Cancel();
    }

    private async Task<VectorSpaceVersionInfo> ActivateCoreAsync(string versionId, string actor, string? actorId, string action, CancellationToken cancellationToken,
        bool allowRetired = false)
    {
        var target = await FindAsync(versionId, cancellationToken);
        if (!(target.State == VectorSpaceStates.Ready || (allowRetired && target.State == VectorSpaceStates.Retired)))
            throw new InvalidOperationException("Only a ready version can be activated.");
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == target.ProjectId, cancellationToken)
                      ?? throw new NotFoundException($"Project '{target.ProjectId}' was not found.");
        var before = project.EmbeddingProfileId;
        VectorSpaceVersionInfo? previous = null;
        // The swap: one row of the management database. Searches and indexing of the project use the new model from their next call.
        project.EmbeddingProfileId = target.ProfileId;
        project.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        await state.UpdateAsync<VectorSpaceDocument>(Document, actor, document =>
        {
            var now = clock.GetUtcNow();
            for (var i = 0; i < document.Versions.Count; i++)
            {
                var v = document.Versions[i];
                if (v.ProjectId != target.ProjectId) continue;
                if (v.State == VectorSpaceStates.Active && v.Id != target.Id)
                {
                    previous = v;
                    document.Versions[i] = v with { State = VectorSpaceStates.Retired, RetiredAt = now };
                }
                else if (v.Id == target.Id)
                    document.Versions[i] = v with { State = VectorSpaceStates.Active, ActivatedAt = now, RetiredAt = null };
            }
            return document;
        }, cancellationToken);
        scope.ServiceProvider.GetService<IEmbeddingService>()?.Invalidate();
        await AuditAsync(actor, actorId, action, Target(target), true,
            AuditChanges.Change("embeddingProfileId", before ?? "default", target.ProfileId) + $"; version {previous?.Version.ToString() ?? "none"} → {target.Version}",
            cancellationToken);
        meter?.Count(action == "vector-space.rolled-back" ? "vector-spaces.rolled-back" : "vector-spaces.activated");
        return await FindAsync(versionId, cancellationToken);
    }

    private async Task<VectorSpaceVersionInfo> ChangeAsync(string versionId, string? actor, Func<VectorSpaceVersionInfo, VectorSpaceVersionInfo> change,
        CancellationToken cancellationToken)
    {
        VectorSpaceVersionInfo? result = null;
        await state.UpdateAsync<VectorSpaceDocument>(Document, actor ?? "system", document =>
        {
            var index = document.Versions.FindIndex(v => v.Id == versionId);
            if (index < 0) throw new NotFoundException($"Vector space version '{versionId}' was not found.");
            document.Versions[index] = result = change(document.Versions[index]);
            return document;
        }, cancellationToken);
        return result!;
    }

    private async Task<VectorSpaceVersionInfo> FindAsync(string versionId, CancellationToken cancellationToken)
    {
        state.Invalidate();
        var document = await state.GetAsync<VectorSpaceDocument>(Document, cancellationToken);
        return document.Versions.FirstOrDefault(v => v.Id == versionId) ?? throw new NotFoundException($"Vector space version '{versionId}' was not found.");
    }

    private async Task AuditAsync(string actor, string? actorId, string action, string target, bool success, string details, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
            await audit.WriteAsync(new AuditEvent
            {
                Actor = actor, ActorId = actorId, Action = action, Target = ExtensionPointHost.Clip(target, 512), Success = success,
                Details = ExtensionPointHost.Clip(details, 2000),
            }, cancellationToken);
    }

    private static string Target(VectorSpaceVersionInfo version) => $"project {version.ProjectId}, vector space {version.Version}";
    private static string Normalize(string projectId) => projectId.Trim().ToLowerInvariant();
    private static string NewId() => Guid.NewGuid().ToString("n")[..16];
}

/// <summary>Resumes interrupted vector space builds after the start and stops them at shutdown (web host).</summary>
public sealed class VectorSpaceBuildService(VectorSpaceService service, ILogger<VectorSpaceBuildService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            await service.ResumeAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Resuming vector space builds failed");
        }
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        service.StopAll();
        return base.StopAsync(cancellationToken);
    }
}
