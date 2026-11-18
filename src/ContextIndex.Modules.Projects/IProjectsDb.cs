using ContextIndex.Core.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Projects;

/// <summary>Persistence surface owned by the Projects module (implemented by the shared DbContext).</summary>
public interface IProjectsDb
{
    DbSet<Project> Projects { get; }
    DbSet<SourceFolder> SourceFolders { get; }
    DbSet<ProjectLink> ProjectLinks { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
