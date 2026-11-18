using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Indexing.Coordination;

/// <summary>Removes indexing runs and diagnostics of deleted projects.</summary>
public sealed class IndexingProjectData(IIndexingDb db) : IProjectDeletionParticipant
{
    public async Task OnProjectDeletedAsync(string projectId, CancellationToken cancellationToken)
    {
        await db.IndexDiagnostics.Where(d => d.ProjectId == projectId).ExecuteDeleteAsync(cancellationToken);
        await db.IndexRuns.Where(r => r.ProjectId == projectId).ExecuteDeleteAsync(cancellationToken);
    }
}
