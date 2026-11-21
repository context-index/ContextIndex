using ContextIndex.Core.Indexing;
using ContextIndex.Core.Text;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Events;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Settings;

/// <summary>Database-backed system settings with a short in-memory cache (singleton).</summary>
public sealed class SettingsStore(IServiceScopeFactory scopeFactory) : ISettingsStore
{
    private const string Key = "system";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = false };
    private readonly SemaphoreSlim gate = new(1, 1);
    private SystemSettings? cached;
    private DateTimeOffset cachedAt;

    public async Task<SystemSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        var current = cached;
        if (current is not null && DateTimeOffset.UtcNow - cachedAt < TimeSpan.FromSeconds(30)) return current.Clone();
        await gate.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == Key, cancellationToken);
            cached = row is null ? new SystemSettings() : JsonSerializer.Deserialize<SystemSettings>(row.Value, Json) ?? new SystemSettings();
            cachedAt = DateTimeOffset.UtcNow;
            IndexingCpuBudget.Configure(cached.IndexingMaxCpuPercent);
            return cached.Clone();
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task SaveAsync(SystemSettings settings, string? actor, CancellationToken cancellationToken = default)
    {
        settings.IndexingMaxCpuPercent = Math.Clamp(settings.IndexingMaxCpuPercent, IndexingCpuBudget.MinPercent, IndexingCpuBudget.MaxPercent);
        Validate(settings);
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == Key, cancellationToken);
        var previous = row is null ? new SystemSettings() : JsonSerializer.Deserialize<SystemSettings>(row.Value, Json) ?? new SystemSettings();
        var json = JsonSerializer.Serialize(settings, Json);
        if (row is null) db.Settings.Add(new SettingEntry { Key = Key, Value = json, UpdatedBy = actor });
        else { row.Value = json; row.UpdatedAt = DateTimeOffset.UtcNow; row.UpdatedBy = actor; }
        await db.SaveChangesAsync(cancellationToken);
        cached = settings.Clone();
        cachedAt = DateTimeOffset.UtcNow;
        IndexingCpuBudget.Configure(settings.IndexingMaxCpuPercent);
        // Every change path (UI, HTTP API) goes through this method, so the audit entry is written here.
        if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit && ConfigurationAudit.DescribeChanges(previous, settings) is { } changes)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = actor ?? "system", Action = "settings.updated", Target = "system", Details = changes,
            }, cancellationToken);
        }
        var publisher = scope.ServiceProvider.GetService<IDomainEventPublisher>();
        if (publisher is not null) await publisher.PublishAsync(new SettingsChanged("system"), cancellationToken);
    }

    public static void Validate(SystemSettings s)
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new ArgumentException(message);
        }
        Check(s.DefaultIntervalMinutes is >= 1 and <= 10080, ServiceMessages.SettingsIntervalRange);
        Check(s.WatchDebounceSeconds is >= 1 and <= 600, ServiceMessages.SettingsDebounceRange);
        Check(s.MaxRetryAttempts is >= 1 and <= 10, ServiceMessages.SettingsRetryRange);
        Check(s.MaxFileSizeKb is >= 1 and <= 102_400, ServiceMessages.FolderMaxFileSizeRange);
        Check(s.ChunkTargetCharacters is >= 200 and <= 8000, ServiceMessages.SettingsChunkTargetRange);
        Check(s.ChunkMaxCharacters >= s.ChunkTargetCharacters && s.ChunkMaxCharacters <= 16000, ServiceMessages.SettingsChunkMaxRange);
        Check(s.SearchDefaultPageSize is >= 1 and <= 50 && s.SearchMaxPageSize is >= 1 and <= 50 && s.SearchDefaultPageSize <= s.SearchMaxPageSize,
            ServiceMessages.SettingsPageSizeRange);
        Check(s.DefaultSearchMode is "hybrid" or "keyword" or "semantic", ServiceMessages.SettingsSearchModeInvalid);
        Check(s.GraphDefaultDepth >= 1 && s.GraphDefaultDepth <= s.GraphMaxDepth && s.GraphMaxDepth <= 20, ServiceMessages.SettingsGraphDepthInvalid);
        Check(s.GraphDefaultNodeLimit >= 1 && s.GraphDefaultNodeLimit <= s.GraphMaxNodeLimit && s.GraphMaxNodeLimit <= 5000, ServiceMessages.SettingsGraphNodesInvalid);
        Check(s.UsageRetentionDays is >= 1 and <= 3650 && s.AuditRetentionDays is >= 30 and <= 3650 && s.DiagnosticsRetentionDays is >= 1 and <= 3650,
            ServiceMessages.SettingsRetentionRange);
        foreach (var ext in s.DocumentationExtensions.Concat(s.CodeExtensions))
            Check(ext.StartsWith('.') && ext.Length <= 16 && ext.Skip(1).All(char.IsAsciiLetterOrDigit), ServiceMessages.Format(ServiceMessages.SettingsExtensionInvalid, ext));
        Check(s.GlobalExcludePatterns.Count <= 500, ServiceMessages.SettingsTooManyExcludes);
    }
}

/// <summary>Embedding profiles. Seeds the built-in multilingual default on first use.</summary>
public sealed class EmbeddingProfileStore(ContextIndexDbContext db) : IEmbeddingProfileStore
{
    public async Task<IReadOnlyList<EmbeddingProfile>> ListAsync(CancellationToken cancellationToken = default)
    {
        await EnsureSeededAsync(cancellationToken);
        return await db.EmbeddingProfiles.AsNoTracking().OrderByDescending(p => p.IsDefault).ThenBy(p => p.DisplayName).ToListAsync(cancellationToken);
    }

    public async Task<EmbeddingProfile?> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        await EnsureSeededAsync(cancellationToken);
        return await db.EmbeddingProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
    }

    public async Task<EmbeddingProfile?> GetDefaultAsync(CancellationToken cancellationToken = default)
    {
        await EnsureSeededAsync(cancellationToken);
        return await db.EmbeddingProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.IsDefault && p.Enabled, cancellationToken);
    }

    public async Task SaveAsync(EmbeddingProfile profile, CancellationToken cancellationToken = default)
    {
        await EnsureSeededAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(profile.Id) || profile.Id.Length > 64) throw new ArgumentException(ServiceMessages.ProfileIdRequired);
        if (string.IsNullOrWhiteSpace(profile.Provider) || string.IsNullOrWhiteSpace(profile.Model)) throw new ArgumentException(ServiceMessages.ProfileProviderModelRequired);
        if (profile.BatchSize is < 1 or > 256) throw new ArgumentException(ServiceMessages.ProfileBatchSizeRange);
        if (profile.MaxInputTokens is < 16 or > 8192) throw new ArgumentException(ServiceMessages.ProfileMaxTokensRange);
        if (profile.IsDefault)
        {
            foreach (var other in await db.EmbeddingProfiles.Where(p => p.Id != profile.Id && p.IsDefault).ToListAsync(cancellationToken))
                other.IsDefault = false;
        }
        var existing = await db.EmbeddingProfiles.FirstOrDefaultAsync(p => p.Id == profile.Id, cancellationToken);
        if (existing is null) db.EmbeddingProfiles.Add(profile);
        else db.Entry(existing).CurrentValues.SetValues(profile);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        var existing = await db.EmbeddingProfiles.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (existing is null) return;
        if (await db.Projects.AnyAsync(p => p.EmbeddingProfileId == id, cancellationToken))
            throw new InvalidOperationException(ServiceMessages.ProfileInUse);
        db.EmbeddingProfiles.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task EnsureSeededAsync(CancellationToken cancellationToken)
    {
        if (await db.EmbeddingProfiles.AnyAsync(cancellationToken)) return;
        db.EmbeddingProfiles.Add(ModelCatalog.CreateDefaultProfile());
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); /* seeded concurrently */ }
    }
}
