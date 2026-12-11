// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>The project compositions (document <c>extension-points.compositions</c>).</summary>
public sealed class ProjectCompositionDocument
{
    public List<ProjectCompositionInfo> Compositions { get; set; } = [];
}

/// <summary>A composition to save: its name and member project ids.</summary>
public sealed record ProjectCompositionRequest(string? Name, IReadOnlyList<string>? Members);

/// <summary>
/// The core of monorepo partitioning (extension point <c>project-partitioning</c>): compositions - one logical project made of member
/// projects - and their expansion in searches (a search for the composition id searches the members the caller may read). Compositions are
/// managed and expanded only while a partitioning plugin is selected and licensed; without it nothing changes (stored compositions are kept
/// and work again when the plugin returns). Changes are audited.
/// </summary>
public sealed partial class ProjectCompositionService(ExtensionStateStore state, IExtensionPointResolver resolver, IServiceScopeFactory scopes,
    ExtensionUsageMeter? meter = null, TimeProvider? time = null) : IProjectCompositionExpander
{
    public const string Document = "compositions";
    public const int MaxMembers = 200;

    private readonly TimeProvider clock = time ?? TimeProvider.System;

    /// <summary>True while a partitioning plugin is selected and licensed.</summary>
    public bool Enabled => resolver.Resolve<IProjectPartitioner>(PluginExtensionPoints.ProjectPartitioning) is not null;

    public IReadOnlyList<string>? Expand(string id)
    {
        if (!Enabled) return null;
        var composition = state.GetCached<ProjectCompositionDocument>(Document).Compositions.FirstOrDefault(c => c.Id == id);
        if (composition is null) return null;
        meter?.Count("project-compositions.searched");
        return composition.Members;
    }

    public async Task<IReadOnlyList<ProjectCompositionInfo>> ListAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        return (await state.GetAsync<ProjectCompositionDocument>(Document, cancellationToken)).Compositions.OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>Creates or replaces a composition (needs the partitioning plugin).</summary>
    public async Task<ProjectCompositionInfo> SaveAsync(AccessScope scope, string id, ProjectCompositionRequest request, CancellationToken cancellationToken, string? memberProject = null)
    {
        PluginAccess.EnsureAdministrator(scope);
        var partitioner = RequirePartitioner();
        id = (id ?? "").Trim().ToLowerInvariant();
        var members = (request.Members ?? []).Select(m => m.Trim().ToLowerInvariant()).Where(m => m.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!IdPattern().IsMatch(id)) errors["id"] = ["The id is 1-64 lower-case letters, digits and '-' or '_' (like a project id)."];
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 200) errors["name"] = ["A name of at most 200 characters is required."];
        if (members.Count is 0 or > MaxMembers) errors["members"] = [$"1-{MaxMembers} member projects are required."];
        using var services = scopes.CreateScope();
        var db = services.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var projects = await db.Projects.AsNoTracking().Select(p => p.Id).ToListAsync(cancellationToken);
        if (projects.Contains(id, StringComparer.Ordinal)) errors["id"] = ["A project has this id; a composition needs an id of its own."];
        // Another user's personal project is unknown here (same message, so no id can be probed).
        var unknown = members.Where(m => !projects.Contains(m, StringComparer.Ordinal) || scope.IsHidden(m)).ToList();
        if (unknown.Count > 0) errors["members"] = ["Unknown projects: " + string.Join(", ", unknown.Take(10)) + "."];
        if (errors.Count > 0) throw new ContextIndex.Modules.Projects.ValidationException(errors);
        ProjectCompositionInfo? before = null;
        var saved = new ProjectCompositionInfo(id, request.Name!.Trim(), members, partitioner.Key, clock.GetUtcNow(), scope.DisplayName);
        await state.UpdateAsync<ProjectCompositionDocument>(Document, scope.DisplayName, document =>
        {
            before = document.Compositions.FirstOrDefault(c => c.Id == id);
            if (memberProject is not null && (!members.Contains(memberProject, StringComparer.Ordinal)
                || before is not null && !before.Members.Contains(memberProject, StringComparer.Ordinal)))
                throw new NotFoundException($"Project composition '{id}' was not found.");
            document.Compositions.RemoveAll(c => c.Id == id);
            document.Compositions.Add(saved);
            return document;
        }, cancellationToken);
        await AuditAsync(services.ServiceProvider, scope, "project-composition.saved", id,
            AuditChanges.Change("members", before is null ? null : string.Join(", ", before.Members), string.Join(", ", members)) ?? "unchanged", cancellationToken);
        meter?.Count("project-compositions.saved");
        return saved;
    }

    public async Task DeleteAsync(AccessScope scope, string id, CancellationToken cancellationToken, string? memberProject = null)
    {
        PluginAccess.EnsureAdministrator(scope);
        RequirePartitioner();
        var removed = false;
        await state.UpdateAsync<ProjectCompositionDocument>(Document, scope.DisplayName, document =>
        {
            removed = document.Compositions.RemoveAll(c => c.Id == id && (memberProject is null || c.Members.Contains(memberProject, StringComparer.Ordinal))) > 0;
            return removed ? document : null;
        }, cancellationToken);
        if (!removed) throw new NotFoundException($"Project composition '{id}' was not found.");
        using var services = scopes.CreateScope();
        await AuditAsync(services.ServiceProvider, scope, "project-composition.deleted", id, "deleted", cancellationToken);
        meter?.Count("project-compositions.deleted");
    }

    /// <summary>The partitioner's proposal for a project (read-only; nothing is created).</summary>
    public async Task<IReadOnlyList<ProjectPartitionProposal>> ProposeAsync(AccessScope scope, string projectId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var partitioner = RequirePartitioner();
        using var services = scopes.CreateScope();
        var db = services.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        projectId = projectId.Trim().ToLowerInvariant();
        if (scope.IsHidden(projectId) || !await db.Projects.AnyAsync(p => p.Id == projectId, cancellationToken))
            throw new NotFoundException($"Project '{projectId}' was not found.");
        var folders = await db.SourceFolders.AsNoTracking().Where(f => f.ProjectId == projectId).ToListAsync(cancellationToken);
        var request = new ProjectPartitionRequest(projectId, folders.GroupBy(f => f.Name).ToDictionary(g => g.Key, g => g.First().Path, StringComparer.Ordinal));
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            var proposals = await Task.Run(() => partitioner.Extension.ProposeAsync(request, timeout.Token), timeout.Token);
            meter?.Count("project-compositions.proposed");
            return (proposals ?? []).Take(MaxMembers).ToList();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not OperationCanceledException)
        {
            resolver.ReportFallback(PluginExtensionPoints.ProjectPartitioning, partitioner.Key, "The proposal failed: " + ex.GetType().Name);
            throw new InvalidOperationException("The partitioning plugin could not propose partitions.");
        }
    }

    private ActiveExtension<IProjectPartitioner> RequirePartitioner() =>
        resolver.Resolve<IProjectPartitioner>(PluginExtensionPoints.ProjectPartitioning)
        ?? throw new InvalidOperationException("Project compositions need a project-partitioning plugin (Administration → Plugins → Extension points).");

    private static Task AuditAsync(IServiceProvider services, AccessScope scope, string action, string id, string details, CancellationToken cancellationToken) =>
        PluginAccess.AuditAsync(services.GetRequiredService<IAuditLog>(), scope, action, "composition " + id, true, details, cancellationToken);

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{0,63}$")]
    private static partial Regex IdPattern();
}
