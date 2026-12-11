// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using SourceStates = ContextIndex.Modules.ClientSync.ClientSourceStates;

namespace ContextIndex.Modules.ClientSync;

/// <summary>The meters of synced folders (feature usage, category <c>feature</c>): counts only.</summary>
public static class ClientSourceUsage
{
    /// <summary>A client agent added a synced folder (a new personal project or a folder of an existing one).</summary>
    public const string Added = "agent.source.added";
    /// <summary>A client agent removed a synced folder (its server copy kept, or deleted).</summary>
    public const string Removed = "agent.source.removed";

    public static readonly IReadOnlyList<string> All = [Added, Removed];
}

/// <summary>The audit actions of synced folders (area <c>agent</c>).</summary>
public static class ClientSourceAuditActions
{
    public const string SourceAdded = "agent.source-added";
    public const string SourceRemoved = "agent.source-removed";
}

/// <summary>
/// The synced folders of the client agent (plan section 1.5): <c>POST /sources</c> registers a local folder of the device as a folder of a
/// personal project (a new one with a random id, a dedicated SQLite knowledge database by default and manual indexing, or an existing one of the
/// owner), <c>GET /sources</c> lists the owner's folders, <c>DELETE /sources/{id}</c> stops syncing a folder. Removing a folder keeps its server
/// copy, searchable, unless the agent asks to delete it (owner decision Q21): then the folder's index, manifests and content are removed, with the
/// whole personal project when it was its last folder. Audited (<c>agent.source-added</c>, <c>agent.source-removed</c>) with ids and counts only.
/// </summary>
public sealed class ClientSourceService(
    IClientSyncDb db,
    IProjectsDb projectsDb,
    ProjectService projects,
    PersonalProjectService personal,
    ClientSyncService sync,
    ClientBlobStore store,
    ClientSyncMaintenance maintenance,
    TimeProvider time,
    IAuditLog? audit = null,
    FeatureUsageCounters? counters = null)
{
    /// <summary>
    /// Registers a local folder of the calling device. Idempotent per device and <see cref="CreateClientSourceRequest.RootId"/>: the same folder
    /// added again returns its synced folder (and syncs it again when it had been removed with its server copy kept). <c>Created</c> is true when a
    /// new synced folder was made.
    /// </summary>
    public async Task<(ClientSourceInfo Source, bool Created)> CreateAsync(ClientSyncCaller caller, AccessScope actor, CreateClientSourceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var policy = await sync.EnsureAllowedAsync(caller, cancellationToken);
        var displayName = (request.DisplayName ?? "").Trim();
        if (request.RootId == Guid.Empty || displayName.Length == 0 || displayName.Length > ClientSyncLimits.DisplayNameLength || displayName.Any(char.IsControl))
            throw new ClientSyncException(400, ClientSyncErrorCodes.InvalidBody, ClientSyncMessages.InvalidSource);
        var gitRemote = SanitizeRemote(request.GitRemote);

        var existing = await db.ClientSources.FirstOrDefaultAsync(s => s.DeviceId == caller.DeviceId && s.RootId == request.RootId, cancellationToken);
        if (existing is not null && existing.OwnerUserId == caller.OwnerUserId)
        {
            if (existing.State == SourceStates.Paused)
            {
                existing.State = SourceStates.Active;
                existing.UpdatedAt = time.GetUtcNow();
                await db.SaveChangesAsync(cancellationToken);
                await WriteAuditAsync(ClientSourceAuditActions.SourceAdded, existing.FolderId,
                    $"project: {existing.ProjectId}; device: {caller.DeviceId}; synced again (server copy kept since it was removed)");
                Count(ClientSourceUsage.Added);
            }
            return (await InfoAsync(existing, cancellationToken), false);
        }
        if (await db.ClientSources.CountAsync(s => s.OwnerUserId == caller.OwnerUserId, cancellationToken) >= policy.MaxSourcesPerUser)
        {
            Count(ClientSyncUsage.SyncRejectedPolicy);
            throw new ClientSyncException(409, ClientAgentErrorCodes.Limit, ClientSyncMessages.SourceLimit);
        }

        string projectId;
        var newProject = false;
        if (!string.IsNullOrWhiteSpace(request.ExistingProjectId))
        {
            var requested = request.ExistingProjectId.Trim().ToLowerInvariant();
            // Only a personal project of the caller's own account (404 for anything else: no existence oracle). From here on the project is named
            // by its stored id, never by the request's text (which reaches the audit trail, the logs and the deletion journal).
            var stored = await db.PersonalProjects.AsNoTracking().Where(p => p.ProjectId == requested && p.OwnerUserId == caller.OwnerUserId)
                .Select(p => p.ProjectId).FirstOrDefaultAsync(cancellationToken);
            if (stored is null || await projects.IsBeingDeletedAsync(stored, cancellationToken))
                throw new ClientSyncException(404, ClientSyncErrorCodes.NotFound, ClientSyncMessages.ProjectNotFound);
            projectId = stored;
        }
        else
        {
            var name = string.IsNullOrWhiteSpace(request.ProjectName) ? displayName : request.ProjectName.Trim();
            projectId = (await personal.CreateAsync(actor, caller.OwnerUserId, name, caller.DeviceId, cancellationToken)).Id;
            newProject = true;
        }

        var now = time.GetUtcNow();
        ClientSource? source = null;
        try
        {
            // The kind is detected from the folder's first manifest (before its first index run); until then the folder reads code and documentation.
            await projects.AddClientSyncFolderAsync(projectId, displayName, SourceKind.Mixed, folder =>
            {
                source = new ClientSource
                {
                    FolderId = folder.Id, ProjectId = projectId, OwnerUserId = caller.OwnerUserId, DeviceId = caller.DeviceId, RootId = request.RootId,
                    DisplayName = displayName, GitRemote = gitRemote, State = SourceStates.Active, CreatedAt = now, UpdatedAt = now,
                };
                db.ClientSources.Add(source);
            }, cancellationToken);
        }
        catch (ValidationException) when (!newProject)
        {
            throw new ClientSyncException(409, ClientAgentErrorCodes.Limit, ClientSyncMessages.ProjectFull);
        }
        catch when (newProject)
        {
            // No empty personal project is left behind when its first folder could not be added.
            await projects.RequestPersonalDeletionAsync(actor, projectId, CancellationToken.None);
            throw;
        }
        await WriteAuditAsync(ClientSourceAuditActions.SourceAdded, source!.FolderId,
            $"project: {projectId}; device: {caller.DeviceId}; {(newProject ? "new personal project" : "folder of an existing personal project")}");
        Count(ClientSourceUsage.Added);
        return (await InfoAsync(source, cancellationToken), true);
    }

    /// <summary>The owner's synced folders (of every device of the owner, with the device that syncs each now).</summary>
    public async Task<IReadOnlyList<ClientSourceInfo>> ListAsync(ClientSyncCaller caller, CancellationToken cancellationToken)
    {
        await sync.EnsureAllowedAsync(caller, cancellationToken, write: false);
        var sources = await db.ClientSources.AsNoTracking().Where(s => s.OwnerUserId == caller.OwnerUserId).OrderBy(s => s.CreatedAt).ToListAsync(cancellationToken);
        var kinds = await KindsAsync(sources.Select(s => s.FolderId).ToList(), cancellationToken);
        return sources.Select(s => With(s, kinds)).ToList();
    }

    /// <summary>
    /// Stops syncing a folder (only the device that syncs it). Without <paramref name="deleteServerCopy"/> the folder stays in its personal
    /// project, searchable, and the agent may add it again later; with it, the folder's index, manifests and content are removed, and the
    /// whole personal project when it was its last folder (in the background, like every project deletion). Returns true when a project
    /// deletion was started.
    /// </summary>
    public async Task<bool> RemoveAsync(ClientSyncCaller caller, AccessScope actor, Guid sourceId, bool deleteServerCopy, CancellationToken cancellationToken)
    {
        await sync.EnsureAllowedAsync(caller, cancellationToken);
        var source = await db.ClientSources.FirstOrDefaultAsync(s => s.FolderId == sourceId && s.OwnerUserId == caller.OwnerUserId, cancellationToken)
                     ?? throw new ClientSyncException(404, ClientSyncErrorCodes.NotFound, ClientSyncMessages.SourceNotFound);
        if (source.DeviceId != caller.DeviceId)
            throw new ClientSyncException(409, ClientAgentErrorCodes.SourceTakenOver, ClientSyncMessages.RemoveNotActiveDevice);
        foreach (var open in await db.ClientSyncSessions.AsNoTracking()
                     .Where(s => s.SourceId == source.FolderId && s.State == ClientSyncSessionStates.Open).ToListAsync(cancellationToken))
            await sync.CloseAsync(open, caller.OwnerUserId, ClientSyncSessionStates.Aborted, "source-removed", cancellationToken);

        if (!deleteServerCopy)
        {
            source.State = SourceStates.Paused;
            source.UpdatedAt = time.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
            await WriteAuditAsync(ClientSourceAuditActions.SourceRemoved, source.FolderId,
                $"project: {source.ProjectId}; device: {caller.DeviceId}; server copy kept; files: {source.FileCount}");
            Count(ClientSourceUsage.Removed);
            return false;
        }

        var folders = await projectsDb.SourceFolders.AsNoTracking().CountAsync(f => f.ProjectId == source.ProjectId, cancellationToken);
        if (folders <= 1)
        {
            // The last folder: the whole personal project goes (index, knowledge database, content of its folders: the deletion participants).
            // The folder stops syncing at once; its rows go with the project.
            source.State = SourceStates.Paused;
            source.UpdatedAt = time.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
            await projects.RequestPersonalDeletionAsync(actor, source.ProjectId, cancellationToken);
            await WriteAuditAsync(ClientSourceAuditActions.SourceRemoved, source.FolderId,
                $"project: {source.ProjectId}; device: {caller.DeviceId}; server copy deleted with the personal project; files: {source.FileCount}");
            Count(ClientSourceUsage.Removed);
            return true;
        }
        await projects.RemoveClientSyncFolderAsync(source.ProjectId, source.FolderId, cancellationToken);
        await db.ClientSources.Where(s => s.FolderId == source.FolderId).ExecuteDeleteAsync(cancellationToken);
        store.DeleteManifests(caller.OwnerUserId, source.FolderId);
        var cleanup = await maintenance.CollectAsync(caller.OwnerUserId, TimeSpan.Zero, cancellationToken);
        await maintenance.AuditAsync(cleanup with { ManifestsRemoved = cleanup.ManifestsRemoved + 1 }, "folder " + source.FolderId.ToString("D"));
        await WriteAuditAsync(ClientSourceAuditActions.SourceRemoved, source.FolderId,
            $"project: {source.ProjectId}; device: {caller.DeviceId}; server copy deleted; files: {source.FileCount}");
        Count(ClientSourceUsage.Removed);
        return false;
    }

    /// <summary>A synced folder as the protocol reports it, with the kind of its project folder.</summary>
    internal async Task<ClientSourceInfo> InfoAsync(ClientSource source, CancellationToken cancellationToken) =>
        With(source, await KindsAsync([source.FolderId], cancellationToken));

    private async Task<Dictionary<Guid, SourceKind>> KindsAsync(List<Guid> folderIds, CancellationToken cancellationToken) =>
        folderIds.Count == 0 ? []
            : await projectsDb.SourceFolders.AsNoTracking().Where(f => folderIds.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.Kind, cancellationToken);

    private static ClientSourceInfo With(ClientSource source, Dictionary<Guid, SourceKind> kinds) =>
        ClientSyncService.Info(source) with { Kind = source.Generation > 0 && kinds.TryGetValue(source.FolderId, out var kind) ? kind : null };

    /// <summary>A Git remote without credentials, query or fragment (null when it is not one or too long).</summary>
    internal static string? SanitizeRemote(string? remote)
    {
        var value = remote?.Trim();
        if (string.IsNullOrEmpty(value) || value.Any(char.IsControl)) return null;
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" or "ssh")
        {
            var builder = new UriBuilder(uri) { Password = "", Query = "", Fragment = "" };
            if (uri.Scheme != "ssh") builder.UserName = "";
            value = builder.Uri.GetComponents(UriComponents.SchemeAndServer | UriComponents.UserInfo | UriComponents.Path, UriFormat.UriEscaped);
        }
        else if (value.Contains("://", StringComparison.Ordinal)) return null;
        return value.Length <= ClientSyncLimits.GitRemoteLength ? value : null;
    }

    private async Task WriteAuditAsync(string action, Guid sourceId, string details)
    {
        if (audit is null) return;
        await audit.WriteAsync(new AuditEvent { Action = action, Target = sourceId.ToString("D"), Details = details }, CancellationToken.None);
    }

    private void Count(string name) => counters?.Count(FeatureUsageKeys.Feature, name);
}

/// <summary>Protocol error codes of the sync service that are not in <see cref="ClientAgentErrorCodes"/>.</summary>
internal static class ClientSyncErrorCodes
{
    public const string NotFound = "not-found";
    public const string InvalidBody = "invalid-body";
}
