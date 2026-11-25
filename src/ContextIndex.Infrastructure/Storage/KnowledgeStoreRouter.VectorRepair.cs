using ContextIndex.Core.Storage;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Storage;

public sealed partial class KnowledgeStoreRouter : IEmbeddingVectorRepair
{
    /// <summary>Deletes the vectors in the shared tables and every active project database (a store without the operation is skipped).</summary>
    public async Task<int> DeleteEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> textHashes, CancellationToken cancellationToken)
    {
        if (textHashes.Count == 0) return 0;
        var removed = shared.Store is IEmbeddingVectorRepair sharedRepair ? await sharedRepair.DeleteEmbeddingsAsync(modelKey, textHashes, cancellationToken) : 0;
        foreach (var database in await catalog.ActiveDatabasesAsync(cancellationToken))
        {
            try
            {
                using var handle = await OpenAsync(database, cancellationToken);
                if (handle.Store is IEmbeddingVectorRepair repair) removed += await repair.DeleteEmbeddingsAsync(modelKey, textHashes, cancellationToken);
            }
            catch (ProjectStorageUnavailableException ex)
            {
                logger.LogWarning("Skipping the vector repair of project {Project}: {Reason}", database.ProjectId, ex.Message);
            }
        }
        return removed;
    }
}
