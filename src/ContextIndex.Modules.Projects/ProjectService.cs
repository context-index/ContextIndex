using ContextIndex.Core.Auditing;
using ContextIndex.Core.Events;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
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
    ILogger<ProjectService> logger)
{
    public async Task<IReadOnlyList<Project>> ListAsync(AccessScope scope, CancellationToken cancellationToken = default)
    {
        var projects = await db.Projects.AsNoTracking()
            .Include(p => p.Folders).Include(p => p.Links)
            .OrderBy(p => p.Name).ToListAsync(cancellationToken);
        return projects.Where(p => scope.CanRead(p.Id)).ToList();
    }

    public async Task<IReadOnlyList<string>> GetAllIdsAsync(CancellationToken cancellationToken = default) =>
        await db.Projects.AsNoTracking().Select(p => p.Id).ToListAsync(cancellationToken);

    public async Task<Project?> GetAsync(AccessScope scope, string id, CancellationToken cancellationToken = default)
    {
        var project = await db.Projects.AsNoTracking().Include(p => p.Folders).Include(p => p.Links)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        return project is not null && scope.CanRead(project.Id) ? project : null;
    }

    public async Task<Project> CreateAsync(AccessScope scope, Project project, CancellationToken cancellationToken = default)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException("Only administrators can create projects.");
        Normalize(project);
        ProjectValidation.ValidateProject(project);
        if (await db.Projects.AnyAsync(p => p.Id == project.Id, cancellationToken))
            throw ValidationException.For(nameof(Project.Id), $"A project with id '{project.Id}' already exists.");
        await EnsureLinkedProjectsExistAsync(project, cancellationToken);
        project.CreatedAt = project.UpdatedAt = DateTimeOffset.UtcNow;
        foreach (var folder in project.Folders) folder.ProjectId = project.Id;
        foreach (var link in project.Links) link.ProjectId = project.Id;
        db.Projects.Add(project);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.created", Target = project.Id }, cancellationToken);
        await events.PublishAsync(new ProjectChanged(project.Id, "created"), cancellationToken);
        logger.LogInformation("Project {ProjectId} created by {Actor}", project.Id, scope.DisplayName);
        return project;
    }

    /// <summary>Updates project settings, folders (matched by id) and links. Removed folders lose their indexed data.</summary>
    public async Task<Project> UpdateAsync(AccessScope scope, Project update, CancellationToken cancellationToken = default)
    {
        if (!scope.CanManage(update.Id)) throw new AccessDeniedException($"You cannot manage project '{update.Id}'.");
        Normalize(update);
        ProjectValidation.ValidateProject(update);
        await EnsureLinkedProjectsExistAsync(update, cancellationToken);
        var existing = await db.Projects.Include(p => p.Folders).Include(p => p.Links)
            .FirstOrDefaultAsync(p => p.Id == update.Id, cancellationToken)
            ?? throw new NotFoundException($"Project '{update.Id}' was not found.");

        existing.Name = update.Name;
        existing.Description = update.Description;
        existing.Enabled = update.Enabled;
        existing.IndexingMode = update.IndexingMode;
        existing.IntervalMinutes = update.IntervalMinutes;
        existing.EmbeddingProfileId = update.EmbeddingProfileId;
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
        foreach (var link in update.Links.DistinctBy(l => (l.LinkedProjectId, l.Kind)))
            existing.Links.Add(new ProjectLink { ProjectId = existing.Id, LinkedProjectId = link.LinkedProjectId, Kind = link.Kind });

        await db.SaveChangesAsync(cancellationToken);
        foreach (var folder in removed)
            await index.DeleteSourceAsync(folder.Id, cancellationToken);

        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.updated", Target = existing.Id,
            Details = removed.Count > 0 ? $"removed folders: {string.Join(", ", removed.Select(f => f.Name))}" : null,
        }, cancellationToken);
        await events.PublishAsync(new ProjectChanged(existing.Id, "updated"), cancellationToken);
        return existing;
    }

    public async Task DeleteAsync(AccessScope scope, string id, CancellationToken cancellationToken = default)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException("Only administrators can delete projects.");
        var existing = await db.Projects.Include(p => p.Folders).Include(p => p.Links)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw new NotFoundException($"Project '{id}' was not found.");
        var inbound = await db.ProjectLinks.Where(l => l.LinkedProjectId == id).ToListAsync(cancellationToken);
        db.ProjectLinks.RemoveRange(inbound);
        db.Projects.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        await index.DeleteProjectAsync(id, cancellationToken);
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

    private async Task EnsureLinkedProjectsExistAsync(Project project, CancellationToken cancellationToken)
    {
        var ids = project.Links.Select(l => l.LinkedProjectId).Distinct().ToList();
        if (ids.Count == 0) return;
        var known = await db.Projects.Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToListAsync(cancellationToken);
        var missing = ids.Except(known, StringComparer.Ordinal).ToList();
        if (missing.Count > 0) throw ValidationException.For("Links", $"Unknown linked project(s): {string.Join(", ", missing)}");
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
