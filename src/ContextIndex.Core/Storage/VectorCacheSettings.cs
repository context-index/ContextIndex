namespace ContextIndex.Core.Storage;

/// <summary>
/// Process-wide settings of in-memory vector caches (SQLite projects): set by the host from
/// <c>ContextIndex:Storage:VectorCacheIdleMinutes</c>.
/// </summary>
public static class VectorCacheSettings
{
    /// <summary>Cached vectors of a model are dropped after this long without a semantic query (zero: never). Default 15 minutes.</summary>
    public static TimeSpan IdleEviction { get; set; } = TimeSpan.FromMinutes(15);
}
