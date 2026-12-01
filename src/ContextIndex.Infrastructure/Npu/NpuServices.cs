// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Npu;

/// <summary>
/// Registration of the host side of NPU acceleration (extension point <c>npu-acceleration</c>): the NPU runtime itself comes from the selected
/// pack (an NPU plugin); without one the NPU option is offered with a hint where to get one, never used.
/// </summary>
public static class NpuServices
{
    public static IServiceCollection AddNpuSupport(this IServiceCollection services, ContextIndexOptions options)
    {
        services.TryAddSingleton<IOrtEpRegistry, OrtEpRegistry>();
        services.TryAddSingleton<INpuPreparationRunner, ProcessNpuPreparationRunner>();
        services.TryAddSingleton(sp => new NpuExecutionProviders(() => ResolvePack(sp), sp.GetRequiredService<IOrtEpRegistry>(), options.Embeddings.Npu,
            sp.GetRequiredService<IDataPaths>().DataDirectory, sp.GetService<ILogger<NpuExecutionProviders>>(),
            () => sp.GetService<PluginRuntime>()?.LicenseStatus(NpuExecutionProviders.PluginId)));
        services.TryAddSingleton(sp => new NpuModelStore(sp.GetRequiredService<IDataPaths>().DataDirectory));
        services.TryAddSingleton(sp => new NpuModelPreparationService(sp.GetRequiredService<NpuExecutionProviders>(), sp.GetRequiredService<NpuModelStore>(),
            sp.GetRequiredService<INpuPreparationRunner>(), sp.GetRequiredService<IDataPaths>(), options, sp.GetService<IServiceScopeFactory>(),
            sp.GetService<Core.Usage.FeatureUsageCounters>(), sp.GetService<ILogger<NpuModelPreparationService>>(), sp.GetService<TimeProvider>()));
        return services;
    }

    /// <summary>Makes the NPU support of this host the process's (the embedding provider and the NPU evaluator use it).</summary>
    public static void UseNpuSupport(this IServiceProvider services)
    {
        if (services.GetService<NpuModelPreparationService>() is not { } npu) return;
        NpuExecutionProviders.Shared = npu.Providers;
        NpuModelPreparationService.Shared = npu;
        // A host that stops gives the process-wide instances up (tests start several hosts in one process; a stopped host's services are disposed).
        services.GetService<Microsoft.Extensions.Hosting.IHostApplicationLifetime>()?.ApplicationStopping.Register(() =>
        {
            if (ReferenceEquals(NpuModelPreparationService.Shared, npu)) NpuModelPreparationService.Shared = null;
            if (ReferenceEquals(NpuExecutionProviders.Shared, npu.Providers)) NpuExecutionProviders.Shared = null;
        });
    }

    /// <summary>The selected, licensed pack of the extension point and the folder its plugin was installed into.</summary>
    internal static NpuPackHandle? ResolvePack(IServiceProvider services)
    {
        if (services.GetService<IExtensionPointResolver>()?.Resolve<INpuAccelerationPack>(PluginExtensionPoints.NpuAcceleration) is not { } active) return null;
        string? directory = null;
        if (services.GetService<PluginRuntime>() is { } runtime
            && runtime.Describe().FirstOrDefault(p => string.Equals(p.PluginId, active.PluginId, StringComparison.Ordinal)) is { } plugin)
            directory = Path.GetDirectoryName(Path.Combine(runtime.PluginsDirectory, plugin.RelativePath));
        return new NpuPackHandle(active.Extension, active.Key, directory);
    }
}
