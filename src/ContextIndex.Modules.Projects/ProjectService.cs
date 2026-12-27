// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Events;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Projects;

/// <summary>
/// Manages projects and their read-only source folders. Only ContextIndex configuration is changed here;
/// original repositories and documentation are never written.
/// </summary>
public sealed class ProjectService(
    IProjectsDb db,
    IKnowledgeIndexWriter index,
    IDomainEventPublisher events,
    IAuditLog audit,
    ILogger<ProjectService> logger,
    SourcePathPolicy? pathPolicy = null,
    IEnumerable<IProjectDeletionParticipant>? deletionParticipants = null,
    WorktreeMixingGuard? mixingGuard = null,
    IProjectStorageProvisioner? storageProvisioner = null,
    IEmbeddingProfileStore? embeddingProfiles = null,
    IProjectDeletionQueue? deletionQueue = null,
    Core.Usage.FeatureUsageCounters? usage = null,
    IPersonalProjectDirectory? personalProjects = null)
{
    private readonly SourcePathPolicy policy = pathPolicy ?? SourcePathPolicy.Unrestricted;

    /// <summary>
    /// A copy of the project for display to the caller: absolute paths, remote URLs and include/exclude lists are only
    /// returned to callers who can manage the project; links to projects the caller cannot read are omitted.
    /// </summary>
    public static Project ForCaller(AccessScope scope, Project project)
    {
        var manage = scope.CanManage(project.Id);
        return new Project
        {
            Id = project.Id, Name = project.Name, Description = project.Description, Enabled = project.Enabled, IndexingMode = project.IndexingMode,
            IntervalMinutes = project.IntervalMinutes, EmbeddingProfileId = project.EmbeddingProfileId, CreatedAt = project.CreatedAt, UpdatedAt = project.UpdatedAt,
            IndexingParseWorkers = project.IndexingParseWorkers, EmbeddingSessionsPerDevice = project.EmbeddingSessionsPerDevice,
            EmbeddingBatchSize = project.EmbeddingBatchSize, EmbeddingQueueDepth = project.EmbeddingQueueDepth,
            GpuLimitPercent = project.GpuLimitPercent, CpuLimitPercent = project.CpuLimitPercent, MaxFileSizeKb = project.MaxFileSizeKb,
            Folders = project.Folders.Select(f => new SourceFolder
            {
                Id = f.Id, ProjectId = f.ProjectId, Name = f.Name, Kind = f.Kind, Enabled = f.Enabled, GitMode = f.GitMode, GitRef = f.GitRef,
                Scope = f.Scope, RespectGitIgnore = f.RespectGitIgnore, MaxFileSizeKb = f.MaxFileSizeKb, LastIndexedAt = f.LastIndexedAt,
                LastIndexedCommit = f.LastIndexedCommit, LastIndexedBranch = f.LastIndexedBranch,
                Path = manage ? f.Path : "", RemoteUrl = manage ? f.RemoteUrl : null,
                IncludeExtensions = manage ? [.. f.IncludeExtensions] : [], ExcludePatterns = manage ? [.. f.ExcludePatterns] : [],
            }).ToList(),
            Links = project.Links.Where(l => scope.CanRead(l.LinkedProjectId))
                .Select(l => new ProjectLink { ProjectId = l.ProjectId, LinkedProjectId = l.LinkedProjectId, Kind = l.Kind }).ToList(),
        };
    }

    public async Task<IReadOnlyList<Project>> ListAsync(AccessScope scope, CancellationToken cancellationToken = default)
    {
        var projects = await db.NotBeingDeleted().AsNoTracking()
            .Include(p => p.Folders).Include(p => p.Links).AsSplitQuery()
            .OrderBy(p => p.Name).ToListAsync(cancellationToken);
        return projects.Where(p => scope.CanRead(p.Id)).ToList();
    }

    public async Task<IReadOnlyList<string>> GetAllIdsAsync(CancellationToken cancellationToken = default) =>
        await db.NotBeingDeleted().AsNoTracking().Select(p => p.Id).ToListAsync(cancellationToken);

    public async Task<Project?> GetAsync(AccessScope scope, string id, CancellationToken cancellationToken = default)
    {
        var project = await db.NotBeingDeleted().AsNoTracking().Include(p => p.Folders).Include(p => p.Links).AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        return project is not null && scope.CanRead(project.Id) ? project : null;
    }

    public Task<Project> CreateAsync(AccessScope scope, Project project, CancellationToken cancellationToken = default) =>
        CreateAsync(scope, project, null, cancellationToken);

    /// <summary>
    /// Creates a project and its knowledge database (<paramref name="storage"/>: provider choice, or installation defaults). The
    /// database is provisioned first; when that fails, nothing is created.
    /// </summary>
    public async Task<Project> CreateAsync(AccessScope scope, Project project, ProjectStorageRequest? storage, CancellationToken cancellationToken = default)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.ProjectCreateAdminOnly);
        Normalize(project);
        ThrowIfUnsharedHostFolders(project);
        ProjectValidation.ValidateProject(project);
        // The personal namespace (client agent) is never used by a company project, so no id there can be probed or confused.
        if (PersonalProjectIds.IsReserved(project.Id)) throw ValidationException.For(nameof(Project.Id), ServiceMessages.PersonalProjectIdReserved);
        return await CreateCoreAsync(scope, project, storage, null, cancellationToken);
    }

    /// <summary>
    /// Creates the project of an imported bundle (administrators only). The folders in <paramref name="unmapped"/> keep the path of the
    /// exporting server for information: they are disabled, so nothing reads them, and their documents stay as imported. The project is
    /// disabled and announced to nobody until <paramref name="populate"/> has filled its database; when that fails, it is deleted again.
    /// </summary>
    public async Task<Project> CreateImportedAsync(AccessScope scope, Project project, IReadOnlySet<Guid> unmapped, ProjectStorageRequest? storage,
        Func<Task> populate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(populate);
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.ProjectCreateAdminOnly);
        Normalize(project);
        foreach (var folder in project.Folders.Where(f => unmapped.Contains(f.Id)))
        {
            folder.Enabled = false;
            // Not validated below, so a remote that could not be saved by hand (credentials in the URL, another scheme) is not stored.
            if (folder.RemoteUrl is { } remote && !ProjectValidation.IsSupportedRemote(remote)) folder.RemoteUrl = null;
            if (folder.Path.Length > 4096) throw ValidationException.For(nameof(SourceFolder.Path), ServiceMessages.FolderPathNotAbsolute);
        }
        // Everything is validated as for a new project; only the paths of unmapped folders are not looked at (they are not read).
        var checkedCopy = new Project
        {
            Id = project.Id, Name = project.Name, Description = project.Description, Enabled = project.Enabled, IndexingMode = project.IndexingMode,
            IntervalMinutes = project.IntervalMinutes, MaxFileSizeKb = project.MaxFileSizeKb, EmbeddingProfileId = project.EmbeddingProfileId,
            Folders = project.Folders.Where(f => !unmapped.Contains(f.Id)).ToList(),
        };
        ThrowIfUnsharedHostFolders(checkedCopy);
        ProjectValidation.ValidateProject(checkedCopy);
        if (PersonalProjectIds.IsReserved(project.Id)) throw ValidationException.For(nameof(Project.Id), ServiceMessages.PersonalProjectIdReserved);
        ThrowIfAny(policy.ValidateFolders(checkedCopy.Folders));
        if (mixingGuard is not null) await mixingGuard.EnsureAllowedAsync(checkedCopy.Folders, cancellationToken);
        if (await IsBeingDeletedAsync(project.Id, cancellationToken))
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ProjectIdBeingDeleted, project.Id));
        if (await db.Projects.AnyAsync(p => p.Id == project.Id, cancellationToken))
            throw ValidationException.For(nameof(Project.Id), ServiceMessages.Format(ServiceMessages.ProjectIdExists, project.Id));
        await EnsureEmbeddingProfileExistsAsync(project.EmbeddingProfileId, cancellationToken);
        project.CreatedAt = project.UpdatedAt = DateTimeOffset.UtcNow;
        foreach (var folder in project.Folders) folder.ProjectId = project.Id;
        var enabled = project.Enabled;
        project.Enabled = false;
        var provisioned = storageProvisioner is null ? null
            : await storageProvisioner.PrepareAsync(project.Id, scope.DisplayName, scope.UserId, storage, cancellationToken);
        var saved = false;
        try
        {
            db.Projects.Add(project);
            await db.SaveChangesAsync(cancellationToken);
            saved = true;
            if (provisioned is not null) await provisioned.CommitAsync(cancellationToken);
            await populate();
        }
        catch
        {
            if (saved)
            {
                if (storageProvisioner is not null) await storageProvisioner.RemoveProjectStorageAsync(project.Id, CancellationToken.None);
                db.Projects.Remove(project);
                await db.SaveChangesAsync(CancellationToken.None);
            }
            else if (provisioned is not null) await provisioned.AbortAsync(CancellationToken.None);
            throw;
        }
        project.Enabled = enabled;
        await db.SaveChangesAsync(CancellationToken.None);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.created", Target = project.Id,
            Details = $"imported from a project bundle; embedding profile: {project.EmbeddingProfileId ?? "(default)"}",
        }, CancellationToken.None);
        await events.PublishAsync(new ProjectChanged(project.Id, "created"), CancellationToken.None);
        return project;
    }

    /// <summary>
    /// Creates a personal project of <paramref name="ownerUserId"/> (client agent module only): a random id in the personal namespace, no folders
    /// (the module adds its synced folders), the knowledge database of <paramref name="storage"/>. <paramref name="stageOwnership"/> adds the
    /// ownership row to the same unit of work, so the project and its owner are saved together; the project is announced to the directory
    /// before that, so it is never visible as a company project. Audited as <c>project.created</c> without the name (names are the owner's).
    /// </summary>
    internal async Task<Project> CreatePersonalAsync(AccessScope actor, string ownerUserId, Project project, ProjectStorageRequest? storage,
        Action<Project> stageOwnership, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerUserId);
        ArgumentNullException.ThrowIfNull(stageOwnership);
        if (personalProjects is null) throw new InvalidOperationException("Personal projects need the personal project directory.");
        Normalize(project);
        if (!PersonalProjectIds.IsWellFormed(project.Id)) throw ValidationException.For(nameof(Project.Id), ServiceMessages.ProjectIdInvalid);
        if (project.Folders.Count > 0 || project.Links.Count > 0) throw ValidationException.For(nameof(Project.Folders), ServiceMessages.Format(ServiceMessages.PersonalProjectFoldersFixed, project.Id));
        ProjectValidation.ValidateProject(project);
        personalProjects.Announce(project.Id, ownerUserId);
        try
        {
            return await CreateCoreAsync(actor, project, storage, () => stageOwnership(project), cancellationToken);
        }
        finally
        {
            personalProjects.Invalidate();
        }
    }

    /// <summary>
    /// Adds a folder synced by the client agent to a personal project (client agent module only): <see cref="GitMode.ClientSync"/>, no server
    /// path, a name unique in the project derived from <paramref name="displayName"/>. <paramref name="stage"/> adds the module's row of the
    /// folder to the same unit of work. Not audited here: the module audits <c>agent.source-added</c> (names stay the owner's).
    /// </summary>
    internal async Task<SourceFolder> AddClientSyncFolderAsync(string projectId, string displayName, SourceKind kind, Action<SourceFolder> stage,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stage);
        if (!await IsPersonalAsync(projectId, cancellationToken)) throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectNotFound, projectId));
        var project = await db.Projects.Include(p => p.Folders).FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectNotFound, projectId));
        if (await IsBeingDeletedAsync(projectId, cancellationToken))
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ProjectBeingDeleted, projectId));
        if (project.Folders.Count >= ProjectValidation.MaxFolders) throw ValidationException.For(nameof(Project.Folders), ServiceMessages.ProjectTooManyFolders);
        var folder = new SourceFolder
        {
            ProjectId = projectId, Name = UniqueFolderName(project, displayName), Path = "", Kind = kind, GitMode = GitMode.ClientSync,
            // The agent already applied .gitignore on the employee's computer; the knowledge is a developer's working copy.
            RespectGitIgnore = false, Scope = KnowledgeScope.Local,
        };
        ProjectValidation.ValidateFolder(folder);
        project.Folders.Add(folder);
        db.SourceFolders.Add(folder);
        project.UpdatedAt = DateTimeOffset.UtcNow;
        stage(folder);
        await db.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(new ProjectChanged(projectId, "updated"), cancellationToken);
        return folder;
    }

    /// <summary>
    /// Removes a folder synced by the client agent from its personal project with its indexed documents (client agent module only; the module
    /// audits <c>agent.source-removed</c>). False when the folder is not a synced folder of the project.
    /// </summary>
    internal async Task<bool> RemoveClientSyncFolderAsync(string projectId, Guid folderId, CancellationToken cancellationToken = default)
    {
        var folder = await db.SourceFolders.FirstOrDefaultAsync(f => f.Id == folderId && f.ProjectId == projectId, cancellationToken);
        if (folder is null || folder.GitMode != GitMode.ClientSync) return false;
        db.SourceFolders.Remove(folder);
        await db.SaveChangesAsync(cancellationToken);
        await index.DeleteSourceAsync(projectId, folderId, cancellationToken);
        await events.PublishAsync(new ProjectChanged(projectId, "updated"), cancellationToken);
        return true;
    }

    /// <summary>Sets the kind of a folder synced by the client agent (detected from its first manifest); false when it is not one.</summary>
    internal async Task<bool> SetClientSyncFolderKindAsync(Guid folderId, SourceKind kind, CancellationToken cancellationToken = default)
    {
        var folder = await db.SourceFolders.FirstOrDefaultAsync(f => f.Id == folderId, cancellationToken);
        if (folder is null || folder.GitMode != GitMode.ClientSync) return false;
        if (folder.Kind == kind) return true;
        folder.Kind = kind;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>A folder name (slug) from the agent's display name, unique in the project (<c>app</c>, <c>app-2</c>, ...).</summary>
    private static string UniqueFolderName(Project project, string displayName)
    {
        var slug = ProjectValidation.Slugify(displayName ?? "");
        if (slug.Length > 56) slug = slug[..56].TrimEnd('-', '_');
        if (!ProjectValidation.IsValidSlug(slug)) slug = "folder";
        var taken = project.Folders.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var name = slug;
        for (var n = 2; taken.Contains(name); n++) name = $"{slug}-{n}";
        return name;
    }

    private async Task<Project> CreateCoreAsync(AccessScope scope, Project project, ProjectStorageRequest? storage, Action? stage, CancellationToken cancellationToken)
    {
        var personal = stage is not null;
        if (!personal) EnsureNoClientSyncFolders(project.Folders);
        ThrowIfAny(policy.ValidateFolders(project.Folders));
        if (mixingGuard is not null) await mixingGuard.EnsureAllowedAsync(project.Folders, cancellationToken);
        // An id whose earlier project is still being deleted is refused until that deletion finished: the new project must never meet
        // the old project's databases, grants or runs.
        if (await IsBeingDeletedAsync(project.Id, cancellationToken))
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ProjectIdBeingDeleted, project.Id));
        if (await db.Projects.AnyAsync(p => p.Id == project.Id, cancellationToken))
            throw ValidationException.For(nameof(Project.Id), ServiceMessages.Format(ServiceMessages.ProjectIdExists, project.Id));
        await EnsureEmbeddingProfileExistsAsync(project.EmbeddingProfileId, cancellationToken);
        await EnsureLinksAllowedAsync(scope, project.Links.Select(l => l.LinkedProjectId), cancellationToken);
        project.CreatedAt = project.UpdatedAt = DateTimeOffset.UtcNow;
        foreach (var folder in project.Folders) folder.ProjectId = project.Id;
        foreach (var link in project.Links) link.ProjectId = project.Id;
        var provisioned = storageProvisioner is null ? null
            : await storageProvisioner.PrepareAsync(project.Id, scope.DisplayName, scope.UserId, storage, cancellationToken);
        try
        {
            db.Projects.Add(project);
            stage?.Invoke();
            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            if (provisioned is not null) await provisioned.AbortAsync(CancellationToken.None);
            throw;
        }
        if (provisioned is not null)
        {
            try
            {
                await provisioned.CommitAsync(cancellationToken);
            }
            catch
            {
                // Without an active database the project must not exist (no silent fallback to another database).
                db.Projects.Remove(project);
                await db.SaveChangesAsync(CancellationToken.None);
                await provisioned.AbortAsync(CancellationToken.None);
                throw;
            }
        }
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.created", Target = project.Id,
            Details = string.Join("; ", new[]
            {
                personal ? "personal project" : null,
                provisioned is null ? null : $"knowledge database: {provisioned.Info.Label}",
                $"embedding profile: {project.EmbeddingProfileId ?? "(default)"}",
            }.Where(d => d is not null)),
        }, cancellationToken);
        await events.PublishAsync(new ProjectChanged(project.Id, "created"), cancellationToken);
        logger.LogInformation("Project {ProjectId} created by {Actor}", LogText.OneLine(project.Id), scope.DisplayName);
        return project;
    }

    /// <summary>True when <paramref name="projectId"/> is a personal project (client agent); false without the directory.</summary>
    private async Task<bool> IsPersonalAsync(string projectId, CancellationToken cancellationToken) =>
        personalProjects is not null && (await personalProjects.GetAsync(cancellationToken)).IsPersonal(projectId);

    /// <summary>Folders synced by the client agent exist only in personal projects, added by the client agent module.</summary>
    private static void EnsureNoClientSyncFolders(IEnumerable<SourceFolder> folders)
    {
        if (folders.Any(f => f.GitMode == GitMode.ClientSync))
            throw ValidationException.For(nameof(Project.Folders), ServiceMessages.ClientSyncFolderNotAllowed);
    }

    /// <summary>
    /// The audited configuration of a project: settings, links and one entry per folder (path, kind, Git mode and reference, remote without
    /// credentials, filters), so a change lists added, removed and changed folders.
    /// </summary>
    private static (string Name, object? Value)[] AuditState(Project p) =>
    [
        ("Name", p.Name), ("Description", p.Description), ("Enabled", p.Enabled), ("IndexingMode", p.IndexingMode), ("IntervalMinutes", p.IntervalMinutes),
        ("EmbeddingProfile", p.EmbeddingProfileId ?? "(default)"),
        ("IndexingParseWorkers", Override(p.IndexingParseWorkers)), ("EmbeddingSessionsPerDevice", Override(p.EmbeddingSessionsPerDevice)),
        ("EmbeddingBatchSize", Override(p.EmbeddingBatchSize)), ("EmbeddingQueueDepth", Override(p.EmbeddingQueueDepth)),
        ("GpuLimitPercent", Limit(p.GpuLimitPercent)), ("CpuLimitPercent", Limit(p.CpuLimitPercent)),
        ("MaxFileSize", p.MaxFileSizeKb is { } projectLimit ? Core.Indexing.FileSizeLimits.Format(projectLimit) : "(server default)"),
        ("Links", p.Links.Select(l => $"{l.LinkedProjectId} ({l.Kind})").OrderBy(l => l, StringComparer.Ordinal).ToList()),
        ("Folders", p.Folders.OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => AuditChanges.RedactUrls(
            $"{f.Name}={f.Path} [{f.Kind}, {(f.Enabled ? "on" : "off")}, git {f.GitMode}{(f.GitRef is null ? "" : " " + f.GitRef)}{(f.RemoteUrl is null ? "" : ", remote " + f.RemoteUrl)}, " +
            $"{f.Scope}, include {string.Join(" ", f.IncludeExtensions)}, exclude {string.Join(" ", f.ExcludePatterns)}, gitignore {(f.RespectGitIgnore ? "on" : "off")}, " +
            $"max {FolderLimit(f.MaxFileSizeKb)}]")).ToList()),
    ];

    /// <summary>A project's resource limit in the audit: "(global)" when it inherits, "100 % (no limit)", else "60 %".</summary>
    private static string Limit(int? value) => value switch
    {
        null => "(global)",
        >= Core.Resources.ResourceLimits.MaxPercent => "100 % (no limit)",
        _ => value.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + " %",
    };

    /// <summary>A folder's maximum file size in the audit: "inherited" (the project's or the server's) or the size.</summary>
    private static string FolderLimit(int kb) => kb > 0 ? Core.Indexing.FileSizeLimits.Format(kb) : "inherited";

    private static string Override(int? value) => value switch { null => "(global)", 0 => "automatic", _ => value.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) };

    /// <summary>Updates project settings, folders (matched by id) and links. Removed folders lose their indexed data.</summary>
    public async Task<Project> UpdateAsync(AccessScope scope, Project update, CancellationToken cancellationToken = default)
    {
        if (!scope.CanManage(update.Id)) throw new AccessDeniedException(ServiceMessages.Format(ServiceMessages.ProjectCannotManage, update.Id));
        Normalize(update);
        ThrowIfUnsharedHostFolders(update);
        ProjectValidation.ValidateProject(update);
        var existing = await db.Projects.Include(p => p.Folders).Include(p => p.Links).AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == update.Id, cancellationToken)
            ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectNotFound, update.Id));
        if (await IsBeingDeletedAsync(existing.Id, cancellationToken))
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ProjectBeingDeleted, existing.Id));
        if (await IsPersonalAsync(existing.Id, cancellationToken))
        {
            // A personal project reads only what its owner's client agent uploads: no server path, link or other folder is ever added to it.
            var foldersChanged = update.Folders.Count != existing.Folders.Count
                || update.Folders.Any(f => existing.Folders.FirstOrDefault(e => e.Id == f.Id) is not { } current || LocationDiffers(current, f));
            var linksChanged = !update.Links.Select(l => (l.LinkedProjectId, l.Kind)).ToHashSet().SetEquals(existing.Links.Select(l => (l.LinkedProjectId, l.Kind)));
            if (foldersChanged || linksChanged)
            {
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.updated", Target = existing.Id, Success = false,
                    Details = "Refused: the folders and links of a personal project are managed by the client agent only.",
                }, cancellationToken);
                throw new AccessDeniedException(ServiceMessages.Format(ServiceMessages.PersonalProjectFoldersFixed, existing.Id));
            }
        }
        else EnsureNoClientSyncFolders(update.Folders);
        var previousProfile = existing.EmbeddingProfileId;
        var before = AuditState(existing);
        if (!string.Equals(previousProfile, update.EmbeddingProfileId, StringComparison.Ordinal))
            await EnsureEmbeddingProfileExistsAsync(update.EmbeddingProfileId, cancellationToken);

        // Where and what is read (path, Git mode, remote, Git ref, extension list or kind, .gitignore handling) and the knowledge scope
        // label are administrator-only; maintainers may still rename, schedule, enable/disable, change exclusions and remove folders.
        // A folder turning enabled is checked too, even with the same stored path: an unmapped folder from a project import keeps the
        // bundle's own claimed path or remote while disabled, unchecked by design (it is not read); enabling it is the moment it is read.
        var locationChanged = update.Folders.Where(f => existing.Folders.FirstOrDefault(e => e.Id == f.Id) is not { } current
            || LocationDiffers(current, f) || (!current.Enabled && f.Enabled)).ToList();
        if (!scope.IsAdministrator && locationChanged.Count > 0)
            throw new AccessDeniedException(ServiceMessages.ProjectLocationAdminOnly);
        ThrowIfAny(policy.ValidateFolders(locationChanged));
        // Worktree mixing is checked on every save: a project configured before the policy applied must be fixed first.
        if (mixingGuard is not null) await mixingGuard.EnsureAllowedAsync(update.Folders, cancellationToken);

        // Links: new links require manage permission on the linked project; links the caller cannot see are kept.
        var existingLinks = existing.Links.Select(l => l.LinkedProjectId).ToHashSet(StringComparer.Ordinal);
        await EnsureLinksAllowedAsync(scope, update.Links.Select(l => l.LinkedProjectId).Where(id => !existingLinks.Contains(id)), cancellationToken);
        var hiddenLinks = existing.Links.Where(l => !scope.CanRead(l.LinkedProjectId) && update.Links.All(u => u.LinkedProjectId != l.LinkedProjectId))
            .Select(l => new ProjectLink { ProjectId = existing.Id, LinkedProjectId = l.LinkedProjectId, Kind = l.Kind }).ToList();

        existing.Name = update.Name;
        existing.Description = update.Description;
        existing.Enabled = update.Enabled;
        existing.IndexingMode = update.IndexingMode;
        existing.IntervalMinutes = update.IntervalMinutes;
        existing.EmbeddingProfileId = update.EmbeddingProfileId;
        existing.IndexingParseWorkers = update.IndexingParseWorkers;
        existing.EmbeddingSessionsPerDevice = update.EmbeddingSessionsPerDevice;
        existing.EmbeddingBatchSize = update.EmbeddingBatchSize;
        existing.EmbeddingQueueDepth = update.EmbeddingQueueDepth;
        Core.Resources.ResourceLimitUsage.Count(usage, Core.Resources.ResourceLimitUsage.ProjectChanges(existing.GpuLimitPercent, update.GpuLimitPercent,
            existing.CpuLimitPercent, update.CpuLimitPercent));
        existing.GpuLimitPercent = update.GpuLimitPercent;
        existing.CpuLimitPercent = update.CpuLimitPercent;
        CountFileSizeLimit("project", existing.MaxFileSizeKb, update.MaxFileSizeKb);
        existing.MaxFileSizeKb = update.MaxFileSizeKb;
        existing.UpdatedAt = DateTimeOffset.UtcNow;

        var removed = existing.Folders.Where(f => update.Folders.All(u => u.Id != f.Id)).ToList();
        foreach (var folder in removed) existing.Folders.Remove(folder);
        foreach (var folder in update.Folders)
        {
            var current = existing.Folders.FirstOrDefault(f => f.Id == folder.Id);
            if (current is null)
            {
                folder.ProjectId = existing.Id;
                existing.Folders.Add(folder);
                // New folders already carry a client-generated id; without an explicit Add, EF Core treats an entity
                // with a set key as existing and issues an UPDATE that affects no rows.
                db.SourceFolders.Add(folder);
                continue;
            }
            CountFileSizeLimit("folder", current.MaxFileSizeKb == 0 ? null : current.MaxFileSizeKb, folder.MaxFileSizeKb == 0 ? null : folder.MaxFileSizeKb);
            CopyFolder(folder, current);
        }

        existing.Links.Clear();
        foreach (var link in update.Links.Concat(hiddenLinks).DistinctBy(l => (l.LinkedProjectId, l.Kind)))
            existing.Links.Add(new ProjectLink { ProjectId = existing.Id, LinkedProjectId = link.LinkedProjectId, Kind = link.Kind });

        await db.SaveChangesAsync(cancellationToken);
        foreach (var folder in removed)
            await index.DeleteSourceAsync(existing.Id, folder.Id, cancellationToken);

        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.updated", Target = existing.Id,
            Details = AuditChanges.Describe(before.Zip(AuditState(existing), (b, a) => (b.Name, b.Value, a.Value)).ToArray()) ?? "no changes",
        }, cancellationToken);
        await events.PublishAsync(new ProjectChanged(existing.Id, "updated"), cancellationToken);
        return existing;
    }

    /// <summary>
    /// Sets the maximum file size of one source folder (<paramref name="folderId"/>) or of the project (null), in KB; null makes it inherit
    /// (the folder: the project's limit, else the server default; the project: the server default). The one-click "raise the limit for this
    /// folder" of the run page and the quality tab, and <c>projects file-size-limit</c>. Audited as <c>project.file-size-limit-changed</c>
    /// (old → new); the configuration change queues a run that indexes the files the old limit skipped.
    /// </summary>
    public async Task<Project> SetFileSizeLimitAsync(AccessScope scope, string projectId, Guid? folderId, int? maxFileSizeKb, CancellationToken cancellationToken = default)
    {
        projectId = projectId.Trim().ToLowerInvariant();
        if (!scope.CanManage(projectId)) throw new AccessDeniedException(ServiceMessages.Format(ServiceMessages.ProjectCannotManage, projectId));
        if (maxFileSizeKb is { } requested && !Core.Indexing.FileSizeLimits.IsValidKb(requested))
            throw ValidationException.For(nameof(Project.MaxFileSizeKb), ServiceMessages.MaxFileSizeRange);
        var project = await db.Projects.Include(p => p.Folders).FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken)
            ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectNotFound, projectId));
        if (await IsBeingDeletedAsync(project.Id, cancellationToken))
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ProjectBeingDeleted, project.Id));
        string target, before, after;
        if (folderId is { } id)
        {
            var folder = project.Folders.FirstOrDefault(f => f.Id == id)
                ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.FolderNotFound, id.ToString()));
            target = "folder " + folder.Name;
            before = FolderLimit(folder.MaxFileSizeKb);
            CountFileSizeLimit("folder", folder.MaxFileSizeKb == 0 ? null : folder.MaxFileSizeKb, maxFileSizeKb);
            folder.MaxFileSizeKb = maxFileSizeKb ?? Core.Indexing.FileSizeLimits.Inherit;
            after = FolderLimit(folder.MaxFileSizeKb);
        }
        else
        {
            target = "project";
            before = project.MaxFileSizeKb is { } old ? Core.Indexing.FileSizeLimits.Format(old) : "(server default)";
            CountFileSizeLimit("project", project.MaxFileSizeKb, maxFileSizeKb);
            project.MaxFileSizeKb = maxFileSizeKb;
            after = project.MaxFileSizeKb is { } now ? Core.Indexing.FileSizeLimits.Format(now) : "(server default)";
        }
        project.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.file-size-limit-changed", Target = project.Id,
            Details = $"Maximum file size of the {target}: {before} → {after}",
        }, cancellationToken);
        await events.PublishAsync(new ProjectChanged(project.Id, "updated"), cancellationToken);
        return ForCaller(scope, project);
    }

    /// <summary>Usage counts of a changed maximum file size: where it was set, and whether above the warning threshold.</summary>
    private void CountFileSizeLimit(string level, int? before, int? after)
    {
        if (usage is null || before == after) return;
        usage.Count(Core.Usage.FeatureUsageKeys.Feature, "file-size-limit." + level + (after is null ? ".inherit" : ".set"));
        if (after > Core.Indexing.FileSizeLimits.WarningKb) usage.Count(Core.Usage.FeatureUsageKeys.Feature, "file-size-limit.above-warning");
    }

    /// <summary>
    /// Deletes a project and waits until the deletion has finished (UI, local CLI, tests). <paramref name="cancellationToken"/> only stops
    /// waiting: the deletion itself runs in the background and always runs to the end (or is resumed after a restart). Throws when it failed.
    /// </summary>
    public async Task DeleteAsync(AccessScope scope, string id, CancellationToken cancellationToken = default)
    {
        var status = await DeleteAndWaitAsync(scope, id, Timeout.InfiniteTimeSpan, cancellationToken);
        if (status.State == ProjectDeletionStates.Failed)
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ProjectDeletionFailed, status.ProjectId, status.Error ?? ""));
    }

    /// <summary>Requests the deletion and waits for it up to <paramref name="wait"/>; the status says whether it finished.</summary>
    public async Task<ProjectDeletionStatus> DeleteAndWaitAsync(AccessScope scope, string id, TimeSpan wait, CancellationToken cancellationToken = default)
    {
        var requested = await RequestDeletionAsync(scope, id, cancellationToken);
        return await WaitForDeletionAsync(requested.ProjectId, wait, cancellationToken);
    }

    /// <summary>
    /// Marks the project as being deleted (journal row <c>ci_project_deletions</c>, audited as <c>project.deletion-requested</c>) and starts the
    /// deletion in the background. Idempotent: a deletion that is already pending or running is joined (nothing is done twice), a failed one is
    /// retried. Not tied to <paramref name="cancellationToken"/> once the journal row is written.
    /// </summary>
    public async Task<ProjectDeletionStatus> RequestDeletionAsync(AccessScope scope, string id, CancellationToken cancellationToken = default)
    {
        if (!scope.IsAdministrator || scope.IsReadOnlyApiKey) throw new AccessDeniedException(ServiceMessages.ProjectDeleteAdminOnly);
        id = id.Trim().ToLowerInvariant();
        // Another user's personal project does not exist for this caller (its area is deleted through the client agent administration).
        if (scope.IsHidden(id)) throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectNotFound, id));
        return await RequestDeletionCoreAsync(scope, id, cancellationToken);
    }

    /// <summary>
    /// Requests the deletion of a personal project on behalf of its owner (client agent module only: the owner's agent removes a synced folder
    /// with its server copy; the owner is no administrator and never manages the project otherwise). Same steps as
    /// <see cref="RequestDeletionAsync"/>.
    /// </summary>
    internal async Task<ProjectDeletionStatus> RequestPersonalDeletionAsync(AccessScope actor, string id, CancellationToken cancellationToken = default)
    {
        id = id.Trim().ToLowerInvariant();
        if (!await IsPersonalAsync(id, cancellationToken)) throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectNotFound, id));
        return await RequestDeletionCoreAsync(actor, id, cancellationToken);
    }

    private async Task<ProjectDeletionStatus> RequestDeletionCoreAsync(AccessScope scope, string id, CancellationToken cancellationToken)
    {
        var actor = await AuditContext.CurrentAsync();
        var journal = await db.ProjectDeletions.FirstOrDefaultAsync(d => d.ProjectId == id, cancellationToken);
        if (journal is not null && ProjectDeletionStates.IsUnfinished(journal.State))
        {
            var retry = journal.State == ProjectDeletionStates.Failed;
            if (retry)
            {
                journal.State = ProjectDeletionStates.Pending;
                journal.Error = null;
                await db.SaveChangesAsync(CancellationToken.None);
            }
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.deletion-requested", Target = id,
                Details = retry
                    ? $"Retry of the failed deletion of project '{journal.ProjectName}' (attempts so far: {journal.Attempts})."
                    : $"The deletion of project '{journal.ProjectName}' requested by {journal.RequestedBy} at {journal.RequestedAt:u} is still running; this request joined it.",
            }, CancellationToken.None);
            Schedule(id);
            return ProjectDeletionStatus.From(journal);
        }
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectNotFound, id));
        if (journal is null)
        {
            journal = new ProjectDeletion { ProjectId = id };
            db.ProjectDeletions.Add(journal);
        }
        // A personal project's name is its owner's: the journal (and the audit entries written from it) name it by its id.
        journal.ProjectName = await IsPersonalAsync(id, cancellationToken) ? id : project.Name;
        journal.State = ProjectDeletionStates.Pending;
        journal.RequestedAt = DateTimeOffset.UtcNow;
        journal.RequestedBy = scope.DisplayName;
        journal.RequestedById = scope.UserId == "local" ? null : scope.UserId;
        journal.RequestedChannel = actor?.Channel;
        journal.RequestedCredential = actor?.Credential;
        journal.Attempts = 0;
        journal.StartedAt = journal.CompletedAt = null;
        journal.Error = journal.Summary = null;
        try
        {
            // From here on the deletion no longer depends on the caller: the journal row is the commitment to finish it.
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateException)
        {
            // Another request marked the project at the same moment: join it.
            db.ProjectDeletions.Entry(journal).State = EntityState.Detached;
            var current = await db.ProjectDeletions.AsNoTracking().FirstOrDefaultAsync(d => d.ProjectId == id, CancellationToken.None)
                          ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectNotFound, id));
            Schedule(id);
            return ProjectDeletionStatus.From(current);
        }
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.deletion-requested", Target = id,
            Details = $"Project '{journal.ProjectName}' is being deleted: indexing is cancelled, its databases are removed, then the project. " +
                      "Original source files are untouched.",
        }, CancellationToken.None);
        logger.LogInformation("Deletion of project {ProjectId} requested by {Actor}", LogText.OneLine(id), scope.DisplayName);
        Schedule(id);
        return ProjectDeletionStatus.From(journal);
    }

    /// <summary>The deletion state of a project (null when it was never deleted); administrators only.</summary>
    public async Task<ProjectDeletionStatus?> GetDeletionAsync(AccessScope scope, string id, CancellationToken cancellationToken = default)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.ProjectDeleteAdminOnly);
        id = id.Trim().ToLowerInvariant();
        if (scope.IsHidden(id)) return null;
        var row = await db.ProjectDeletions.AsNoTracking().FirstOrDefaultAsync(d => d.ProjectId == id, cancellationToken);
        return row is null ? null : ProjectDeletionStatus.From(row);
    }

    /// <summary>Deletions that have not finished (pending, running or failed), oldest first; administrators only.</summary>
    public async Task<IReadOnlyList<ProjectDeletionStatus>> ListUnfinishedDeletionsAsync(AccessScope scope, CancellationToken cancellationToken = default)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.ProjectDeleteAdminOnly);
        var rows = await db.ProjectDeletions.AsNoTracking().Where(d => ProjectDeletionStates.Unfinished.Contains(d.State)).ToListAsync(cancellationToken);
        return rows.Where(r => !scope.IsHidden(r.ProjectId)).OrderBy(r => r.RequestedAt).Select(ProjectDeletionStatus.From).ToList();
    }

    /// <summary>Waits until the deletion finished or failed (at most <paramref name="wait"/>; the token only stops waiting) and returns its state.</summary>
    public async Task<ProjectDeletionStatus> WaitForDeletionAsync(string id, TimeSpan wait, CancellationToken cancellationToken = default)
    {
        if (deletionQueue is null) await RunDeletionAsync(id, CancellationToken.None);
        else await deletionQueue.WaitAsync(id, wait, cancellationToken);
        var row = await db.ProjectDeletions.AsNoTracking().FirstOrDefaultAsync(d => d.ProjectId == id, CancellationToken.None)
                  ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectNotFound, id));
        return ProjectDeletionStatus.From(row);
    }

    /// <summary>Starts every deletion that has not finished (after a restart): called once at startup.</summary>
    public async Task<int> ResumeDeletionsAsync(CancellationToken cancellationToken = default)
    {
        var ids = await db.ProjectDeletions.AsNoTracking().Where(d => d.State == ProjectDeletionStates.Pending || d.State == ProjectDeletionStates.Running
                || d.State == ProjectDeletionStates.Failed)
            .Select(d => d.ProjectId).ToListAsync(cancellationToken);
        foreach (var id in ids)
        {
            logger.LogWarning("Resuming the unfinished deletion of project {ProjectId}", id);
            usage?.Count(ProjectDeletionUsage.Category, ProjectDeletionUsage.Resumed);
            Schedule(id);
        }
        return ids.Count;
    }

    private void Schedule(string id)
    {
        // Without a queue (a host that runs the deletion itself) WaitForDeletionAsync runs it.
        deletionQueue?.Schedule(id);
    }

    /// <summary>
    /// The deletion steps (background, one at a time per project; resumable: every step is idempotent). 1. cancel queued runs and cancel and
    /// await the running run; 2. retire the project's databases and remove them (files and PostgreSQL databases), and its rows in the shared
    /// tables; 3. remove the project, its links and its grants, permissions, runs and diagnostics; 4. record the outcome: one
    /// <c>project.deleted</c> audit entry (success or failure with its reason). <paramref name="cancellationToken"/> is the host's stop.
    /// </summary>
    public async Task RunDeletionAsync(string id, CancellationToken cancellationToken)
    {
        var journal = await db.ProjectDeletions.FirstOrDefaultAsync(d => d.ProjectId == id, cancellationToken);
        if (journal is null || journal.State == ProjectDeletionStates.Completed) return;
        var resumed = journal.Attempts > 0;
        journal.State = ProjectDeletionStates.Running;
        journal.Attempts++;
        journal.StartedAt = DateTimeOffset.UtcNow;
        journal.Error = null;
        await db.SaveChangesAsync(cancellationToken);
        var project = await db.Projects.Include(p => p.Folders).Include(p => p.Links).AsSplitQuery().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        var participants = deletionParticipants?.ToList() ?? [];
        try
        {
            // 1. No run may write into a database that is about to be removed.
            foreach (var participant in participants) await participant.OnProjectDeletingAsync(id, cancellationToken);
            // 2. The project's own databases (retired first, so nothing routes to them, then removed), then its rows in the shared tables
            //    (projects without an own database, and copies left there by a database change).
            var removal = storageProvisioner is null ? ProjectStorageRemoval.None : await storageProvisioner.RemoveProjectStorageAsync(id, cancellationToken);
            await index.DeleteProjectAsync(id, cancellationToken);
            // 3. The project last: until here it stays hidden but present, so an interrupted deletion knows what to resume.
            var inbound = await db.ProjectLinks.Where(l => l.LinkedProjectId == id).ToListAsync(cancellationToken);
            db.ProjectLinks.RemoveRange(inbound);
            if (project is not null) db.Projects.Remove(project);
            await db.SaveChangesAsync(cancellationToken);
            // Permissions, API-key project scopes, runs and diagnostics (the audit log is kept).
            foreach (var participant in participants) await participant.OnProjectDeletedAsync(id, cancellationToken);

            journal.State = ProjectDeletionStates.Completed;
            journal.CompletedAt = DateTimeOffset.UtcNow;
            journal.Summary = Clip($"databases removed: {removal.Describe()}; folders: {project?.Folders.Count ?? 0}; inbound links removed: {inbound.Count}", 4000);
            await db.SaveChangesAsync(CancellationToken.None);
            await audit.WriteAsync(new AuditEvent
            {
                Actor = journal.RequestedBy, ActorId = journal.RequestedById, Channel = journal.RequestedChannel, Credential = journal.RequestedCredential,
                Action = "project.deleted", Target = id,
                Details = Clip($"Project '{journal.ProjectName}': active → deleted ({journal.Summary}; requested {journal.RequestedAt:u}, attempt {journal.Attempts}" +
                               (resumed ? ", resumed" : "") + "). Original source files are untouched.", 4000),
            }, CancellationToken.None);
            usage?.Count(ProjectDeletionUsage.Category, resumed ? ProjectDeletionUsage.CompletedAfterResume : ProjectDeletionUsage.Completed);
            logger.LogInformation("Project {ProjectId} deleted ({Summary})", LogText.OneLine(id), journal.Summary);
            await events.PublishAsync(new ProjectChanged(id, "deleted"), CancellationToken.None);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The host stops: the journal stays "running" and the deletion is resumed at the next start.
            throw;
        }
        catch (Exception ex)
        {
            var reason = SafeErrors.MessageFor(ex);
            logger.LogError(ex, "Deleting project {ProjectId} failed (attempt {Attempt})", LogText.OneLine(id), journal.Attempts);
            // Nothing half-done of the failed step may be saved with the failure record.
            Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.EntityFrameworkCore.Infrastructure.ICurrentDbContext>(db.Projects)
                .Context.ChangeTracker.Clear();
            var failed = await db.ProjectDeletions.FirstAsync(d => d.ProjectId == id, CancellationToken.None);
            failed.State = ProjectDeletionStates.Failed;
            failed.Error = Clip(reason, 2000);
            await db.SaveChangesAsync(CancellationToken.None);
            await audit.WriteAsync(new AuditEvent
            {
                Actor = failed.RequestedBy, ActorId = failed.RequestedById, Channel = failed.RequestedChannel, Credential = failed.RequestedCredential,
                Action = "project.deleted", Target = id, Success = false,
                Details = Clip($"Project '{failed.ProjectName}' could not be deleted (attempt {failed.Attempts}): {reason} It stays hidden and is retried at the next " +
                               "start or when it is deleted again.", 4000),
            }, CancellationToken.None);
            usage?.Count(ProjectDeletionUsage.Category, ProjectDeletionUsage.Failed);
        }
    }

    /// <summary>True while the project is being deleted (it is hidden, cannot be changed or indexed, and its id cannot be reused).</summary>
    public Task<bool> IsBeingDeletedAsync(string id, CancellationToken cancellationToken = default) =>
        db.ProjectDeletions.AnyAsync(d => d.ProjectId == id && d.State != ProjectDeletionStates.Completed, cancellationToken);

    private static string Clip(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";

    /// <summary>Projects linked from <paramref name="projectId"/> (outgoing) that the caller may read.</summary>
    public async Task<IReadOnlyList<string>> GetLinkedProjectIdsAsync(AccessScope scope, string projectId, CancellationToken cancellationToken = default)
    {
        var links = await db.ProjectLinks.AsNoTracking().Where(l => l.ProjectId == projectId)
            .Select(l => l.LinkedProjectId).ToListAsync(cancellationToken);
        return links.Where(scope.CanRead).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Linked projects must exist and be manageable by the caller. Unknown and inaccessible projects produce the same
    /// message, so links cannot be used to probe for project ids.
    /// </summary>
    private async Task EnsureLinksAllowedAsync(AccessScope scope, IEnumerable<string> linkedIds, CancellationToken cancellationToken)
    {
        var ids = linkedIds.Distinct(StringComparer.Ordinal).ToList();
        if (ids.Count == 0) return;
        var known = await db.Projects.Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToListAsync(cancellationToken);
        // A personal project is never linked: a link would show its knowledge to the readers of the linking project.
        var personal = personalProjects is null ? PersonalProjectMap.Empty : await personalProjects.GetAsync(cancellationToken);
        var rejected = ids.Where(id => !known.Contains(id, StringComparer.Ordinal) || !scope.CanManage(id) || personal.IsPersonal(id)).ToList();
        if (rejected.Count > 0)
            throw ValidationException.For("Links", ServiceMessages.Format(ServiceMessages.ProjectLinkRejected, string.Join(", ", rejected)));
    }

    /// <summary>A project's own embedding profile must exist (null: the system default profile).</summary>
    private async Task EnsureEmbeddingProfileExistsAsync(string? profileId, CancellationToken cancellationToken)
    {
        if (profileId is null || embeddingProfiles is null) return;
        if (await embeddingProfiles.GetAsync(profileId, cancellationToken) is null)
            throw ValidationException.For(nameof(Project.EmbeddingProfileId), ServiceMessages.Format(ServiceMessages.ProjectEmbeddingProfileUnknown, profileId));
    }

    /// <summary>
    /// True when an administrator-only folder setting changes: what is read (path, Git mode, remote, Git ref, the extension list, the kind when
    /// it decides the extensions, whether .gitignore is honoured) or the knowledge scope (approved vs local).
    /// </summary>
    private static bool LocationDiffers(SourceFolder current, SourceFolder update) =>
        !string.Equals(current.Path, update.Path, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
        || current.GitMode != update.GitMode
        || !string.Equals(current.RemoteUrl, update.RemoteUrl, StringComparison.Ordinal)
        || !string.Equals(NullIfEmpty(current.GitRef), NullIfEmpty(update.GitRef), StringComparison.Ordinal)
        || !current.IncludeExtensions.Order(StringComparer.Ordinal).SequenceEqual(update.IncludeExtensions.Order(StringComparer.Ordinal), StringComparer.Ordinal)
        || (update.IncludeExtensions.Count == 0 && current.Kind != update.Kind)
        || current.Scope != update.Scope
        || current.RespectGitIgnore != update.RespectGitIgnore;

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void ThrowIfAny(Dictionary<string, string[]> errors)
    {
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    /// <summary>
    /// A Windows path on a Linux or macOS server (ContextIndex in Docker) that no mounted host folder covers gets the policy's message (share
    /// the folder with the start file) instead of "the path must be absolute".
    /// </summary>
    private void ThrowIfUnsharedHostFolders(Project project)
    {
        if (OperatingSystem.IsWindows()) return;
        ThrowIfAny(policy.ValidateFolders(project.Folders.Where(f => f.GitMode != GitMode.RemoteMirror && SourcePathPolicy.IsWindowsDrivePath(f.Path))));
    }

    private void Normalize(Project project)
    {
        project.Id = project.Id?.Trim().ToLowerInvariant() ?? "";
        project.Name = project.Name?.Trim() ?? "";
        project.Description = string.IsNullOrWhiteSpace(project.Description) ? null : project.Description.Trim();
        project.EmbeddingProfileId = string.IsNullOrWhiteSpace(project.EmbeddingProfileId) ? null : project.EmbeddingProfileId.Trim();
        foreach (var folder in project.Folders)
        {
            folder.ProjectId = project.Id;
            folder.Name = folder.Name?.Trim().ToLowerInvariant() ?? "";
            folder.Path = folder.GitMode == GitMode.RemoteMirror && string.IsNullOrWhiteSpace(folder.Path)
                ? "" : ProjectValidation.NormalizePath(policy.ToServerPath(folder.Path ?? ""));
            folder.GitRef = string.IsNullOrWhiteSpace(folder.GitRef) ? null : folder.GitRef.Trim();
            folder.RemoteUrl = string.IsNullOrWhiteSpace(folder.RemoteUrl) ? null : folder.RemoteUrl.Trim();
            folder.IncludeExtensions = folder.IncludeExtensions
                .Select(e => e.Trim().ToLowerInvariant()).Where(e => e.Length > 0)
                .Select(e => e.StartsWith('.') ? e : "." + e).Distinct().ToList();
            folder.ExcludePatterns = folder.ExcludePatterns.Select(p => p.Trim()).Where(p => p.Length > 0).Distinct().ToList();
        }
        foreach (var link in project.Links)
        {
            link.ProjectId = project.Id;
            link.LinkedProjectId = link.LinkedProjectId?.Trim().ToLowerInvariant() ?? "";
        }
    }

    private static void CopyFolder(SourceFolder from, SourceFolder to)
    {
        to.Name = from.Name;
        to.Path = from.Path;
        to.Kind = from.Kind;
        to.Enabled = from.Enabled;
        to.IncludeExtensions = from.IncludeExtensions;
        to.ExcludePatterns = from.ExcludePatterns;
        to.GitMode = from.GitMode;
        to.GitRef = from.GitRef;
        to.RemoteUrl = from.RemoteUrl;
        to.Scope = from.Scope;
        to.RespectGitIgnore = from.RespectGitIgnore;
        to.MaxFileSizeKb = from.MaxFileSizeKb;
    }
}
