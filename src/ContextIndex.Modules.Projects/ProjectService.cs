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
    IEmbeddingProfileStore? embeddingProfiles = null)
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
        var projects = await db.Projects.AsNoTracking()
            .Include(p => p.Folders).Include(p => p.Links).AsSplitQuery()
            .OrderBy(p => p.Name).ToListAsync(cancellationToken);
        return projects.Where(p => scope.CanRead(p.Id)).ToList();
    }

    public async Task<IReadOnlyList<string>> GetAllIdsAsync(CancellationToken cancellationToken = default) =>
        await db.Projects.AsNoTracking().Select(p => p.Id).ToListAsync(cancellationToken);

    public async Task<Project?> GetAsync(AccessScope scope, string id, CancellationToken cancellationToken = default)
    {
        var project = await db.Projects.AsNoTracking().Include(p => p.Folders).Include(p => p.Links).AsSplitQuery()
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
        ProjectValidation.ValidateProject(project);
        ThrowIfAny(policy.ValidateFolders(project.Folders));
        if (mixingGuard is not null) await mixingGuard.EnsureAllowedAsync(project.Folders, cancellationToken);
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
                provisioned is null ? null : $"knowledge database: {provisioned.Info.Label}",
                $"embedding profile: {project.EmbeddingProfileId ?? "(default)"}",
            }.Where(d => d is not null)),
        }, cancellationToken);
        await events.PublishAsync(new ProjectChanged(project.Id, "created"), cancellationToken);
        logger.LogInformation("Project {ProjectId} created by {Actor}", project.Id, scope.DisplayName);
        return project;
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
        ("Links", p.Links.Select(l => $"{l.LinkedProjectId} ({l.Kind})").OrderBy(l => l, StringComparer.Ordinal).ToList()),
        ("Folders", p.Folders.OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => AuditChanges.RedactUrls(
            $"{f.Name}={f.Path} [{f.Kind}, {(f.Enabled ? "on" : "off")}, git {f.GitMode}{(f.GitRef is null ? "" : " " + f.GitRef)}{(f.RemoteUrl is null ? "" : ", remote " + f.RemoteUrl)}, " +
            $"{f.Scope}, include {string.Join(" ", f.IncludeExtensions)}, exclude {string.Join(" ", f.ExcludePatterns)}, gitignore {(f.RespectGitIgnore ? "on" : "off")}, " +
            $"max {f.MaxFileSizeKb} KB]")).ToList()),
    ];

    private static string Override(int? value) => value switch { null => "(global)", 0 => "automatic", _ => value.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) };

    /// <summary>Updates project settings, folders (matched by id) and links. Removed folders lose their indexed data.</summary>
    public async Task<Project> UpdateAsync(AccessScope scope, Project update, CancellationToken cancellationToken = default)
    {
        if (!scope.CanManage(update.Id)) throw new AccessDeniedException(ServiceMessages.Format(ServiceMessages.ProjectCannotManage, update.Id));
        Normalize(update);
        ProjectValidation.ValidateProject(update);
        var existing = await db.Projects.Include(p => p.Folders).Include(p => p.Links).AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == update.Id, cancellationToken)
            ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectNotFound, update.Id));
        var previousProfile = existing.EmbeddingProfileId;
        var before = AuditState(existing);
        if (!string.Equals(previousProfile, update.EmbeddingProfileId, StringComparison.Ordinal))
            await EnsureEmbeddingProfileExistsAsync(update.EmbeddingProfileId, cancellationToken);

        // Where and what is read (path, Git mode, remote, Git ref, extension list or kind, .gitignore handling) and the knowledge scope
        // label are administrator-only; maintainers may still rename, schedule, enable/disable, change exclusions and remove folders.
        var locationChanged = update.Folders.Where(f => existing.Folders.FirstOrDefault(e => e.Id == f.Id) is not { } current || LocationDiffers(current, f)).ToList();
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

    public async Task DeleteAsync(AccessScope scope, string id, CancellationToken cancellationToken = default)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.ProjectDeleteAdminOnly);
        var existing = await db.Projects.Include(p => p.Folders).Include(p => p.Links).AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectNotFound, id));
        var participants = deletionParticipants?.ToList() ?? [];
        // Cancel and await running indexing first, so no run writes documents after the index data is removed.
        foreach (var participant in participants) await participant.OnProjectDeletingAsync(id, cancellationToken);
        var inbound = await db.ProjectLinks.Where(l => l.LinkedProjectId == id).ToListAsync(cancellationToken);
        db.ProjectLinks.RemoveRange(inbound);
        db.Projects.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        await index.DeleteProjectAsync(id, cancellationToken);
        if (storageProvisioner is not null) await storageProvisioner.OnProjectDeletedAsync(id, scope.DisplayName, cancellationToken);
        // Permissions, API-key project scopes, runs and diagnostics (the audit log is kept).
        foreach (var participant in participants) await participant.OnProjectDeletedAsync(id, cancellationToken);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.deleted", Target = id,
            Details = "Index data removed. Original source files are untouched." }, cancellationToken);
        await events.PublishAsync(new ProjectChanged(id, "deleted"), cancellationToken);
    }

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
        var rejected = ids.Where(id => !known.Contains(id, StringComparer.Ordinal) || !scope.CanManage(id)).ToList();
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

    private static void Normalize(Project project)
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
                ? "" : ProjectValidation.NormalizePath(folder.Path);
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
