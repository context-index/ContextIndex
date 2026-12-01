// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Monitoring;

/// <summary>
/// The AI runtime (chat models, where they run, GPU offload) and the plugins for the diagnostics package. Only states,
/// identifiers, versions and sizes: no endpoints (they may carry credentials), no keys, no prompts; error texts and plugin
/// paths go through the <see cref="PathRedactor"/> (a plugin is identified by its file name).
/// </summary>
internal sealed class RuntimeDiagnosticsContributor(IServiceProvider services) : IDiagnosticsContributor
{
    public async Task<IReadOnlyDictionary<string, object?>> CollectAsync(AccessScope scope, PathRedactor redactor, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (services.GetService<IChatSettingsStore>() is { } chatSettings)
        {
            var settings = await chatSettings.GetAsync(cancellationToken);
            var status = services.GetService<ChatModelRuntime>()?.GetStatus(settings);
            var models = new List<object>();
            foreach (var m in status?.Models ?? [])
            {
                models.Add(new
                {
                    m.Ref, m.Provider, m.State, m.Resident, m.Running, m.Queued, m.MaxParallel, Backend = m.Placement?.Backend, Device = m.Placement?.DeviceName,
                    GpuLayers = m.Placement is { } placement ? $"{placement.LayersOffloaded}/{placement.TotalLayers}" : null,
                    VramBytes = m.Placement?.VramBytes, RamBytes = m.Placement?.RamBytes, GpuFallback = m.Placement?.Reason, m.LastTokensPerSecond,
                    LastError = await redactor.RedactAsync(m.LastError, cancellationToken),
                });
            }
            result["aiRuntime"] = new
            {
                settings.Enabled, settings.DefaultModel, settings.MaxConcurrentGenerations, settings.RetentionDays,
                LoadedModels = status?.LoadedModels, MaxLoadedModels = status?.MaxLoadedModels, MemoryBudgetBytes = status?.MemoryBudgetBytes,
                MemoryReservedBytes = status?.MemoryReservedBytes, EnergySaving = status?.EnergySaving, Running = status?.Running, Queued = status?.Queued,
                Models = models,
            };
        }
        if (services.GetService<PluginAdministrationService>() is { } plugins)
        {
            var overview = await plugins.GetOverviewAsync(scope, cancellationToken);
            result["plugins"] = new
            {
                overview.LoadingEnabled,
                Discovered = overview.Plugins.Count,
                Approvals = overview.Approvals.Count,
                Warnings = await RedactAllAsync(redactor, overview.Warnings, cancellationToken),
                Items = overview.Plugins.Select(p => new
                {
                    p.PluginId, File = Path.GetFileName(p.Path), p.Version, p.Status, p.Publisher, Contributions = string.Join(", ", p.Contributions),
                    p.SizeBytes, Sha256 = p.Sha256.Length > 16 ? p.Sha256[..16] : p.Sha256,
                }).ToList(),
            };
        }
        return result;
    }

    private static async Task<List<string?>> RedactAllAsync(PathRedactor redactor, IEnumerable<string> values, CancellationToken cancellationToken)
    {
        var list = new List<string?>();
        foreach (var value in values) list.Add(await redactor.RedactAsync(value, cancellationToken));
        return list;
    }
}
