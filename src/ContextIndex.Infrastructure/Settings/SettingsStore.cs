// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Projects;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Events;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Resources;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Resources;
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

    /// <summary>Forgets the cached settings: the next read comes from the database (a change by another process was signalled).</summary>
    public void Invalidate() => cached = null;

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
            // Settings stored by an earlier version get the defaults added since (new code extensions, exclusions).
            cached = (row is null ? new SystemSettings() : JsonSerializer.Deserialize<SystemSettings>(row.Value, Json) ?? new SystemSettings()).UpgradeDefaults();
            cachedAt = DateTimeOffset.UtcNow;
            ApplyLimits(cached, scope.ServiceProvider);
            return cached.Clone();
        }
        finally
        {
            gate.Release();
        }
    }

    public Task SaveAsync(SystemSettings settings, string? actor, CancellationToken cancellationToken = default) =>
        SaveAsync(settings, actor, confirmAuditCleanup: false, cancellationToken);

    /// <summary>
    /// True when the change turns the deletion of audit entries on or shortens it: such a change needs a second confirmation
    /// (<paramref name="before"/>: the stored settings).
    /// </summary>
    public static bool NeedsAuditCleanupConfirmation(SystemSettings before, SystemSettings after) =>
        after.AuditRetentionDays > 0 && (before.AuditRetentionDays == 0 || after.AuditRetentionDays < before.AuditRetentionDays);

    public async Task SaveAsync(SystemSettings settings, string? actor, bool confirmAuditCleanup, CancellationToken cancellationToken = default)
    {
        settings.IndexingMaxCpuPercent = Math.Clamp(settings.IndexingMaxCpuPercent, IndexingCpuBudget.MinPercent, IndexingCpuBudget.MaxPercent);
        // Field-keyed (property names), so the UI and the API's validation problem name the field of every message.
        if (ValidateFields(settings) is { Count: > 0 } errors) throw new ValidationException(errors);
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == Key, cancellationToken);
        var previous = (row is null ? new SystemSettings() : JsonSerializer.Deserialize<SystemSettings>(row.Value, Json) ?? new SystemSettings()).UpgradeDefaults();
        if (!confirmAuditCleanup && NeedsAuditCleanupConfirmation(previous, settings))
            throw new ValidationException(new Dictionary<string, string[]> { [nameof(SystemSettings.AuditRetentionDays)] = [ServiceMessages.SettingsAuditCleanupConfirmation] });
        // What is saved is what the administrator chose: later reads must not add the upgrade defaults again.
        settings.DefaultsRevision = SystemSettings.CurrentDefaultsRevision;
        var json = JsonSerializer.Serialize(settings, Json);
        if (row is null) db.Settings.Add(new SettingEntry { Key = Key, Value = json, UpdatedBy = actor });
        else { row.Value = json; row.UpdatedAt = DateTimeOffset.UtcNow; row.UpdatedBy = actor; }
        await db.SaveChangesAsync(cancellationToken);
        cached = settings.Clone();
        cachedAt = DateTimeOffset.UtcNow;
        ApplyLimits(settings, scope.ServiceProvider);
        // Every change path (UI, HTTP API) goes through this method, so the audit entry is written here.
        if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit && ConfigurationAudit.DescribeChanges(previous, settings) is { } changes)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = actor ?? "system", Action = "settings.updated", Target = "system", Details = changes,
            }, cancellationToken);
        }
        ResourceLimitUsage.Count(scope.ServiceProvider.GetService<Core.Usage.FeatureUsageCounters>(), ResourceLimitUsage.SettingsChanges(previous, settings));
        ResourceLimitUsage.Count(scope.ServiceProvider.GetService<Core.Usage.FeatureUsageCounters>(), Core.Extensions.SearchRerankUsage.SettingsChanges(previous, settings));
        TokenAnalytics.TokenAnalyticsUsage.CountSettingsChange(scope.ServiceProvider.GetService<Core.Usage.FeatureUsageCounters>(), previous, settings);
        var publisher = scope.ServiceProvider.GetService<IDomainEventPublisher>();
        if (publisher is not null) await publisher.PublishAsync(new SettingsChanged("system"), cancellationToken);
    }

    /// <summary>
    /// Applies the CPU and GPU limits of the stored settings to the running process: the indexing CPU budget, the resource limits of every
    /// consumer (<see cref="ResourceLimits"/>), on Windows the GPU scheduling priority of background work, and the PDF and
    /// Office readers of this host (<see cref="PdfReaderSelection"/>, <see cref="OfficeReaderSelection"/>).
    /// </summary>
    private static void ApplyLimits(SystemSettings settings, IServiceProvider services)
    {
        if (services.GetService<PdfReaderSelection>() is { } pdf) pdf.UseEngineReader = settings.AttachmentPdfEngineReader;
        if (services.GetService<OfficeReaderSelection>() is { } office) office.UseEngineReader = settings.AttachmentOfficeEngineReader;
        IndexingCpuBudget.Configure(settings.IndexingMaxCpuPercent);
        ResourceLimits.Configure(settings);
        GpuSchedulingPriority.Apply(settings.BackgroundPriority);
    }

    /// <summary>Throws <see cref="ArgumentException"/> with the first problem (see <see cref="ValidateFields"/>).</summary>
    public static void Validate(SystemSettings s)
    {
        if (ValidateFields(s) is { Count: > 0 } errors) throw new ArgumentException(errors.First().Value[0]);
    }

    /// <summary>
    /// The problems of a settings object keyed by the property that has to change (a rule between two values, e.g. the
    /// default and the maximum page size, is reported on the value that breaks it).
    /// </summary>
    public static Dictionary<string, string[]> ValidateFields(SystemSettings s)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        void Check(bool ok, string field, string message)
        {
            if (!ok && !errors.ContainsKey(field)) errors[field] = [message];
        }
        void Range(int value, int min, int max, string field) => Check(value >= min && value <= max, field, ServiceMessages.Format(ServiceMessages.ChatRange, min, max));
        Check(s.DefaultIntervalMinutes is >= 1 and <= 10080, nameof(s.DefaultIntervalMinutes), ServiceMessages.SettingsIntervalRange);
        Check(s.WatchDebounceSeconds is >= 1 and <= 600, nameof(s.WatchDebounceSeconds), ServiceMessages.SettingsDebounceRange);
        Check(s.MaxRetryAttempts is >= 1 and <= 10, nameof(s.MaxRetryAttempts), ServiceMessages.SettingsRetryRange);
        Check(Core.Indexing.FileSizeLimits.IsValidKb(s.MaxFileSizeKb), nameof(s.MaxFileSizeKb), ServiceMessages.MaxFileSizeRange);
        Range(s.EmbeddingMaxChunksPerFile, 0, 10_000_000, nameof(s.EmbeddingMaxChunksPerFile));
        Range(s.AttachmentPdfMaxMb, AttachmentFormats.MinMb, AttachmentFormats.MaxMbCeiling, nameof(s.AttachmentPdfMaxMb));
        Range(s.AttachmentWordMaxMb, AttachmentFormats.MinMb, AttachmentFormats.MaxMbCeiling, nameof(s.AttachmentWordMaxMb));
        Range(s.AttachmentPowerPointMaxMb, AttachmentFormats.MinMb, AttachmentFormats.MaxMbCeiling, nameof(s.AttachmentPowerPointMaxMb));
        Range(s.AttachmentExcelMaxMb, AttachmentFormats.MinMb, AttachmentFormats.MaxMbCeiling, nameof(s.AttachmentExcelMaxMb));
        Range(s.AttachmentImageMaxMb, AttachmentFormats.MinMb, AttachmentFormats.MaxMbCeiling, nameof(s.AttachmentImageMaxMb));
        Range(s.AttachmentTimeoutSeconds, AttachmentFormats.MinTimeoutSeconds, AttachmentFormats.MaxTimeoutSeconds, nameof(s.AttachmentTimeoutSeconds));
        Range(s.AttachmentLinkMinutes, AttachmentFormats.MinLinkMinutes, AttachmentFormats.MaxLinkMinutes, nameof(s.AttachmentLinkMinutes));
        Check(s.ChunkTargetCharacters is >= 200 and <= 8000, nameof(s.ChunkTargetCharacters), ServiceMessages.SettingsChunkTargetRange);
        Check(s.ChunkMaxCharacters >= s.ChunkTargetCharacters && s.ChunkMaxCharacters <= 16000, nameof(s.ChunkMaxCharacters), ServiceMessages.SettingsChunkMaxRange);
        Check(s.SearchMaxPageSize is >= 1 and <= 50, nameof(s.SearchMaxPageSize), ServiceMessages.SettingsPageSizeRange);
        Check(s.SearchDefaultPageSize is >= 1 and <= 50 && s.SearchDefaultPageSize <= s.SearchMaxPageSize, nameof(s.SearchDefaultPageSize), ServiceMessages.SettingsPageSizeRange);
        Check(s.DefaultSearchMode is "hybrid" or "keyword" or "semantic", nameof(s.DefaultSearchMode), ServiceMessages.SettingsSearchModeInvalid);
        Check(s.SearchTestFilePenaltyPercent is >= 0 and <= 50, nameof(s.SearchTestFilePenaltyPercent), ServiceMessages.SettingsTestFilePenaltyRange);
        Range(s.SearchRerankTopK, SearchRerankLimits.MinTopK, SearchRerankLimits.MaxTopK, nameof(s.SearchRerankTopK));
        Range(s.SearchRerankTimeoutMs, SearchRerankLimits.MinTimeoutMs, SearchRerankLimits.MaxTimeoutMs, nameof(s.SearchRerankTimeoutMs));
        Check(s.GraphMaxDepth is >= 1 and <= 20, nameof(s.GraphMaxDepth), ServiceMessages.SettingsGraphDepthInvalid);
        Check(s.GraphDefaultDepth >= 1 && s.GraphDefaultDepth <= s.GraphMaxDepth, nameof(s.GraphDefaultDepth), ServiceMessages.SettingsGraphDepthInvalid);
        Check(s.GraphMaxNodeLimit is >= 1 and <= 5000, nameof(s.GraphMaxNodeLimit), ServiceMessages.SettingsGraphNodesInvalid);
        Check(s.GraphDefaultNodeLimit >= 1 && s.GraphDefaultNodeLimit <= s.GraphMaxNodeLimit, nameof(s.GraphDefaultNodeLimit), ServiceMessages.SettingsGraphNodesInvalid);
        Check(s.UsageRetentionDays is >= 1 and <= 3650, nameof(s.UsageRetentionDays), ServiceMessages.SettingsRetentionRange);
        Check(s.AuditRetentionDays is 0 or (>= 30 and <= 3650), nameof(s.AuditRetentionDays), ServiceMessages.SettingsRetentionRange);
        Check(s.DiagnosticsRetentionDays is >= 1 and <= 3650, nameof(s.DiagnosticsRetentionDays), ServiceMessages.SettingsRetentionRange);
        Check(s.TokenAnalyticsRawRetentionDays is >= 7 and <= 3650, nameof(s.TokenAnalyticsRawRetentionDays), ServiceMessages.Format(ServiceMessages.ChatRange, 7, 3650));
        foreach (var ext in s.DocumentationExtensions)
            Check(IsExtension(ext), nameof(s.DocumentationExtensions), ServiceMessages.Format(ServiceMessages.SettingsExtensionInvalid, ext));
        foreach (var ext in s.CodeExtensions)
            Check(IsExtension(ext), nameof(s.CodeExtensions), ServiceMessages.Format(ServiceMessages.SettingsExtensionInvalid, ext));
        Check(s.GlobalExcludePatterns.Count <= 500, nameof(s.GlobalExcludePatterns), ServiceMessages.SettingsTooManyExcludes);
        Range(s.IndexingParseWorkers, 0, 64, nameof(s.IndexingParseWorkers));
        Range(s.IndexingWriteBatchSize, 0, 1000, nameof(s.IndexingWriteBatchSize));
        Range(s.IndexingProgressPersistSeconds, 2, 300, nameof(s.IndexingProgressPersistSeconds));
        Check(Enum.IsDefined(s.EmbeddingOverlap), nameof(s.EmbeddingOverlap), ServiceMessages.Format(ServiceMessages.ChatRange, 0, 2));
        Range(s.EmbeddingBatchSize, 0, 1024, nameof(s.EmbeddingBatchSize));
        Range(s.EmbeddingQueueDepth, 0, 64, nameof(s.EmbeddingQueueDepth));
        Range(s.EmbeddingSessionsPerDevice, 0, 16, nameof(s.EmbeddingSessionsPerDevice));
        Range(s.EmbeddingSessionsMin, 1, 16, nameof(s.EmbeddingSessionsMin));
        Range(s.EmbeddingSessionsMax, 1, 16, nameof(s.EmbeddingSessionsMax));
        Check(s.EmbeddingSessionsMin <= s.EmbeddingSessionsMax, nameof(s.EmbeddingSessionsMin), ServiceMessages.SettingsEmbeddingSessionsOrder);
        Check(s.EmbeddingScheduler == SystemSettings.DefaultEmbeddingScheduler || ModelPlacementApi.IsValidStrategyId(s.EmbeddingScheduler),
            nameof(s.EmbeddingScheduler), ServiceMessages.SettingsEmbeddingSchedulerInvalid);
        Range(s.EmbeddingSkipMinChunks, 0, 100_000_000, nameof(s.EmbeddingSkipMinChunks));
        Check(s.EmbeddingSkipFolders.Count <= 100, nameof(s.EmbeddingSkipFolders), ServiceMessages.SettingsTooManyExcludes);
        foreach (var folder in s.EmbeddingSkipFolders)
            Check(IsFolderName(folder), nameof(s.EmbeddingSkipFolders), ServiceMessages.Format(ServiceMessages.SettingsEmbeddingSkipFolderInvalid, folder));
        Range(s.VectorIndexDeferMinVectors, 0, 10_000_000, nameof(s.VectorIndexDeferMinVectors));
        Range(s.VectorIndexBuildMemoryMb, 64, 65_536, nameof(s.VectorIndexBuildMemoryMb));
        // Resource limits: 10-100 % (100 = no limit; above 80 % is allowed and shown with a warning).
        void Percent(int? value, string field)
        {
            if (value is { } v) Range(v, ResourceLimits.MinPercent, ResourceLimits.MaxPercent, field);
        }
        Percent(s.GpuLimitPercent, nameof(s.GpuLimitPercent));
        Percent(s.CpuLimitPercent, nameof(s.CpuLimitPercent));
        Percent(s.EmbeddingGpuLimitPercent, nameof(s.EmbeddingGpuLimitPercent));
        Percent(s.EmbeddingCpuLimitPercent, nameof(s.EmbeddingCpuLimitPercent));
        Percent(s.ChatGpuLimitPercent, nameof(s.ChatGpuLimitPercent));
        Percent(s.ChatCpuLimitPercent, nameof(s.ChatCpuLimitPercent));
        Check(s.GpuDeviceLimits.Count <= ResourceLimits.MaxDeviceLimits, nameof(s.GpuDeviceLimits),
            ServiceMessages.Format(ServiceMessages.SettingsTooManyDeviceLimits, ResourceLimits.MaxDeviceLimits));
        var deviceKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var device in s.GpuDeviceLimits)
        {
            Check(IsDeviceKey(device.DeviceKey) && deviceKeys.Add(device.DeviceKey), nameof(s.GpuDeviceLimits),
                ServiceMessages.Format(ServiceMessages.SettingsGpuDeviceKeyInvalid, device.DeviceKey));
            Check(device.Percent is >= ResourceLimits.MinPercent and <= ResourceLimits.MaxPercent && (device.Name?.Length ?? 0) <= 200, nameof(s.GpuDeviceLimits),
                ServiceMessages.Format(ServiceMessages.ChatRange, ResourceLimits.MinPercent, ResourceLimits.MaxPercent));
        }
        Check(s.ModelResourceLimits.Count <= ResourceLimits.MaxModelLimits, nameof(s.ModelResourceLimits),
            ServiceMessages.Format(ServiceMessages.SettingsTooManyModelLimits, ResourceLimits.MaxModelLimits));
        var models = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var model in s.ModelResourceLimits)
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var valid = ModelKinds.IsValid(model.Kind) && model.Model is { Length: > 0 and <= 300 } && model.Model.Trim() == model.Model
                        && !model.Model.Any(char.IsControl) && models.Add(model.Kind + ":" + model.Model) && model.Devices.Count <= ResourceLimits.MaxDeviceLimits + 1
                        && model.Devices.All(d => (d.DeviceKey == ResourceLimits.CpuDeviceKey || IsDeviceKey(d.DeviceKey)) && keys.Add(d.DeviceKey)
                                                  && d.Percent is >= ResourceLimits.MinPercent and <= ResourceLimits.MaxPercent && (d.Name?.Length ?? 0) <= 200);
            Check(valid, nameof(s.ModelResourceLimits), ServiceMessages.Format(ServiceMessages.SettingsModelLimitInvalid, model.Kind + ":" + model.Model));
        }
        return errors;
    }

    /// <summary>A single folder name: no separators, wildcards or control characters, not "." or "..".</summary>
    internal static bool IsFolderName(string? name) =>
        name is { Length: >= 1 and <= 100 } && name is not ("." or "..") && name.Trim() == name
        && !name.Any(c => c is '/' or '\\' or '*' or '?' or '[' or ']' or ':' || char.IsControl(c));

    /// <summary>A stable device key of a per-device GPU limit: <c>pci:</c>, <c>uuid:</c> or <c>name:</c> and up to 200 printable characters.</summary>
    internal static bool IsDeviceKey(string? key) =>
        key is { Length: > 4 and <= 205 } && (key.StartsWith("pci:", StringComparison.Ordinal) || key.StartsWith("uuid:", StringComparison.Ordinal)
                                              || key.StartsWith("name:", StringComparison.Ordinal))
        && key.Trim() == key && !key.Any(char.IsControl) && key[(key.IndexOf(':') + 1)..].Length > 0;

    private static bool IsExtension(string ext) => ext.StartsWith('.') && ext.Length <= 16 && ext.Skip(1).All(char.IsAsciiLetterOrDigit);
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
        if (profile.QueryPrefix?.Length > 256 || profile.PassagePrefix?.Length > 256) throw new ArgumentException(ServiceMessages.ProfilePrefixTooLong);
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
