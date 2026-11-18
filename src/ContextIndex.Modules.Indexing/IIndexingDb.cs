using ContextIndex.Core.Indexing;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Indexing;

/// <summary>Persistence surface owned by the Indexing module.</summary>
public interface IIndexingDb
{
    DbSet<IndexRun> IndexRuns { get; }
    DbSet<IndexDiagnostic> IndexDiagnostics { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
