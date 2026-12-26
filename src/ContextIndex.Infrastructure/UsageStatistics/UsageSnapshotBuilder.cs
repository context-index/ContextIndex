// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Runtime.InteropServices;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>
/// The installation and state sections of a report: software and hardware classes and current totals. Exact values that could
/// fingerprint a machine (GPU or CPU model names, exact memory sizes) are reduced to classes.
/// </summary>
public sealed class UsageSnapshotBuilder(IServiceProvider services, ILogger<UsageSnapshotBuilder> logger)
{
    public async Task<(UsageInstallation Installation, UsageState State)> BuildAsync(CancellationToken cancellationToken)
    {
        var options = services.GetRequiredService<ContextIndexOptions>();
        var database = services.GetRequiredService<EffectiveDatabase>();
        var db = services.GetRequiredService<ContextIndexDbContext>();
        var snapshot = Sample();
        var installation = new UsageInstallation
        {
            ProductVersion = ProductInfo.Current.Version.Split('+')[0],
            Channel = ProductInfo.Current.Channel,
            Os = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsLinux() ? "linux" : OperatingSystem.IsMacOS() ? "macos" : "other",
            Architecture = RuntimeInformation.OSArchitecture switch
            {
                Architecture.X64 => "x64",
                Architecture.Arm64 => "arm64",
                Architecture.X86 => "x86",
                Architecture.Arm => "arm",
                _ => "other",
            },
            Container = string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase),
            DeploymentMode = options.DeploymentMode == Core.Settings.DeploymentMode.Central ? "central" : "local",
            ManagementDatabase = database.Provider == DatabaseProvider.PostgreSql ? "postgresql" : "sqlite",
            CpuCores = UsageClasses.CpuCores(snapshot?.Cpu.LogicalCores ?? Environment.ProcessorCount),
            Memory = UsageClasses.Memory(snapshot?.Memory.HostTotalBytes),
            Gpus = (snapshot?.Gpus ?? []).Where(g => g.Kind == "gpu").Select(g =>
                {
                    var vendor = UsageClasses.GpuVendor(g.Name);
                    return new UsageGpu { Vendor = vendor, Kind = UsageClasses.GpuKind(vendor, g.Name), Memory = UsageClasses.GpuMemory(g.MemoryTotalBytes) };
                })
                .OrderBy(g => g.Vendor, StringComparer.Ordinal).ThenBy(g => g.Kind, StringComparer.Ordinal).ThenBy(g => g.Memory, StringComparer.Ordinal)
                .Take(8).ToList(),
            UiLanguages = await LanguagesAsync(db, cancellationToken),
        };

        var projects = await db.Projects.AsNoTracking().Select(p => p.Id).ToListAsync(cancellationToken);
        var dedicated = await db.ProjectDatabases.AsNoTracking().Where(d => d.State == ProjectDatabaseStates.Active)
            .Select(d => new { d.ProjectId, d.Provider }).ToListAsync(cancellationToken);
        var byDatabase = new SortedDictionary<string, int>(StringComparer.Ordinal) { ["postgresql"] = 0, ["shared"] = 0, ["sqlite"] = 0 };
        foreach (var project in projects)
        {
            var active = dedicated.FirstOrDefault(d => d.ProjectId == project);
            var key = active is null ? "shared" : active.Provider == StorageProviderKind.PostgreSql ? "postgresql" : "sqlite";
            byDatabase[key]++;
        }
        long? files = null, chunks = null, entities = null, relations = null;
        if (projects.Count == 0) files = chunks = entities = relations = 0;
        else
        {
            try
            {
                var statistics = await services.GetRequiredService<IKnowledgeIndexReader>().GetStatisticsAsync(projects, cancellationToken);
                files = statistics.Sum(s => s.Documents);
                chunks = statistics.Sum(s => s.Chunks);
                entities = statistics.Sum(s => s.Entities);
                relations = statistics.Sum(s => s.Relations);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogDebug(ex, "Knowledge totals unavailable for the usage statistics");
            }
        }
        var embedding = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var model in (await new UsageSourceReader(db).EmbeddingModelsByProjectAsync(cancellationToken)).Values)
            embedding[model] = embedding.GetValueOrDefault(model) + 1;

        var chatModels = new SortedSet<string>(StringComparer.Ordinal);
        var installedChat = new List<InstalledChatModel>();
        try
        {
            installedChat.AddRange(services.GetRequiredService<IChatModelStore>().List());
            foreach (var model in installedChat)
                chatModels.Add(model.CatalogId is { } id && ChatModelCatalog.Models.Any(m => m.Id == id) ? id : "custom");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(ex, "Installed chat models unavailable for the usage statistics");
        }
        var placements = await PlacementsAsync(installedChat, cancellationToken);
        var embeddingModels = new List<string>();
        var downloads = services.GetService<ModelDownloadService>();
        if (downloads is not null)
            foreach (var model in ModelCatalog.Models)
            {
                try
                {
                    if (downloads.GetState(model.Id).Installed) embeddingModels.Add(model.Id);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    logger.LogDebug(ex, "Embedding model state unavailable");
                }
            }
        // Models installed from Hugging Face count as their class only (never the repository: it can be private or confidential).
        if (HfEmbeddingModels.All.Count > 0) embeddingModels.Add(UsageClasses.HuggingFaceEmbeddingModel);
        embeddingModels.Sort(StringComparer.Ordinal);
        var hardware = await EmbeddingHardwareAsync(db, cancellationToken);

        var state = new UsageState
        {
            Projects = projects.Count,
            ProjectsByDatabase = byDatabase,
            Files = files?.ToString(CultureInfo.InvariantCulture) ?? "unknown",
            Chunks = chunks?.ToString(CultureInfo.InvariantCulture) ?? "unknown",
            Entities = entities?.ToString(CultureInfo.InvariantCulture) ?? "unknown",
            Relations = relations?.ToString(CultureInfo.InvariantCulture) ?? "unknown",
            EmbeddingModels = embedding,
            InstalledChatModels = chatModels.ToList(),
            InstalledEmbeddingModels = embeddingModels,
            ChatModelPlacements = placements,
            EmbeddingDeviceChoices = hardware.Choices,
            EmbeddingDevices = hardware.Devices,
            EmbeddingFallbacks = hardware.Fallbacks,
            EmbeddingFallbackPolicy = hardware.FallbackPolicy,
            EmbeddingSessionsPerGpu = hardware.SessionsPerGpu,
            EmbeddingConsistency = hardware.Consistency,
            EmbeddingBatchIndependence = hardware.BatchIndependence,
            EmbeddingVectorChecks = hardware.VectorChecks,
            ApprovedPlugins = await db.PluginApprovals.AsNoTracking().CountAsync(p => p.RevokedAt == null, cancellationToken),
            RequestAnalytics = services.GetService<RequestTelemetry>()?.Enabled ?? false,
        };
        return (installation, state);
    }

    /// <summary>
    /// Installed local chat models per configured placement (<see cref="ModelPlacementChoices"/>, every class listed, zero included). The
    /// models' references are only looked up in the settings; neither they nor the pinned devices leave this method.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, int>> PlacementsAsync(IReadOnlyList<InstalledChatModel> installed, CancellationToken cancellationToken)
    {
        var result = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var choice in ModelPlacementChoices.All) result[choice] = 0;
        if (installed.Count == 0) return result;
        ChatRuntimeSettings runtime;
        try
        {
            runtime = services.GetService<IChatSettingsStore>() is { } store ? (await store.GetAsync(cancellationToken)).Runtime : new ChatRuntimeSettings();
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Chat settings unavailable for the usage statistics");
            runtime = new ChatRuntimeSettings();
        }
        foreach (var model in installed)
        {
            var choice = ModelPlacementChoices.Of(runtime.For(new ChatModelRef(LocalProvider, model.Id).ToString()));
            result[choice]++;
        }
        return result;
    }

    /// <summary>The hardware classes of the local embedding models in use (every class listed, zero included).</summary>
    private async Task<EmbeddingHardwareUsageState> EmbeddingHardwareAsync(ContextIndexDbContext db, CancellationToken cancellationToken)
    {
        try
        {
            return await EmbeddingHardwareUsage.CountAsync(services, db, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Embedding hardware unavailable for the usage statistics");
            static IReadOnlyDictionary<string, int> Zero(IReadOnlyList<string> keys) => new SortedDictionary<string, int>(keys.ToDictionary(k => k, _ => 0), StringComparer.Ordinal);
            return new EmbeddingHardwareUsageState(Zero(EmbeddingHardwareUsage.ChoiceClasses), Zero(EmbeddingHardwareUsage.DeviceClasses), Zero(EmbeddingHardwareUsage.FallbackClasses));
        }
    }

    /// <summary>The provider of installed (local llama.cpp) chat models.</summary>
    private const string LocalProvider = "local";

    private ResourceSnapshot? Sample()
    {
        try
        {
            var monitor = services.GetService<ResourceMonitor>();
            return monitor?.Latest ?? monitor?.SampleNow();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Hardware classes unavailable for the usage statistics");
            return null;
        }
    }

    /// <summary>Users per UI language they last chose (stored for notifications); <c>default</c> for users who never chose one.</summary>
    private static async Task<IReadOnlyDictionary<string, int>> LanguagesAsync(ContextIndexDbContext db, CancellationToken cancellationToken)
    {
        var users = await db.Users.AsNoTracking().Select(u => u.Id).ToListAsync(cancellationToken);
        var chosen = await db.NotificationUserSettings.AsNoTracking().Where(s => s.Language != null)
            .Select(s => new { s.UserId, s.Language }).ToListAsync(cancellationToken);
        var known = new HashSet<string>(["en", "de", "fr", "es", "it", "pt", "tr", "el", "ar"], StringComparer.Ordinal);
        var result = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var user in users)
        {
            var language = chosen.FirstOrDefault(c => c.UserId == user)?.Language?.ToLowerInvariant();
            var key = language is not null && known.Contains(language) ? language : "default";
            result[key] = result.GetValueOrDefault(key) + 1;
        }
        return result;
    }
}
