// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Infrastructure.Npu;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// Documentation stand-ins for the GPU hints of the AI models settings and of the Hardware tab of Embedding models, which depend on the
/// machine. While <see cref="Enabled"/> is set (the captures of <c>ai-models/vulkan-driver</c>, <c>ai-models/nvidia-vulkan</c>,
/// <c>ai-models/accelerators</c> and their <c>embeddings/*</c> twins) the Vulkan probe reports an NVIDIA GPU that Vulkan cannot enumerate
/// (<see cref="NvidiaVulkanDiagnostic.HostDriver"/>) and the acceleration pack suggestions offer the NPU acceleration plugin for an example
/// Intel NPU. Otherwise both are the product's real services, unchanged; everything that renders the hints is the product's code.
/// </summary>
public static class DocsAcceleratorHints
{
    /// <summary>The example NPU (the name Windows gives the NPU of Intel Core Ultra processors).</summary>
    public const string NpuName = "Intel(R) AI Boost";

    /// <summary>Whether the host sees the stand-ins (set around their captures only).</summary>
    public static volatile bool Enabled;

    /// <summary>Wraps the host's Vulkan probe and pack suggestions.</summary>
    public static void Register(IServiceCollection services)
    {
        services.AddSingleton<IGpuProbe>(sp => new Probe(ActivatorUtilities.CreateInstance<VulkanGpuProbe>(sp)));
        services.AddScoped<IAccelerationPackSuggestions>(sp => new Suggestions(ActivatorUtilities.CreateInstance<AccelerationPackSuggestionService>(sp)));
    }

    private sealed class Probe(IGpuProbe inner) : IGpuProbe
    {
        public GpuProbeResult? Last => Shown(inner.Last);

        public async Task<GpuProbeResult> ProbeAsync(bool refresh = false, CancellationToken cancellationToken = default) =>
            Shown(await inner.ProbeAsync(refresh, cancellationToken))!;

        private static GpuProbeResult? Shown(GpuProbeResult? result) =>
            Enabled && result is not null ? result with { NvidiaVulkanReason = NvidiaVulkanDiagnostic.HostDriver } : result;
    }

    private sealed class Suggestions(IAccelerationPackSuggestions inner) : IAccelerationPackSuggestions
    {
        private static readonly AccelerationPackSuggestion Npu = new(NpuExecutionProviders.PluginId + "|npu:intel:intel(r) ai boost", NpuName, "npu", "intel",
            NpuExecutionProviders.PluginId, NpuExecutionProviders.PluginName, AccelerationPackActions.Install, PluginStoreLinks.For(NpuExecutionProviders.PluginId));

        public Task<AccelerationPackSuggestionList> ListAsync(AccessScope scope, CancellationToken cancellationToken) =>
            Enabled ? Task.FromResult(new AccelerationPackSuggestionList([Npu], 0)) : inner.ListAsync(scope, cancellationToken);

        public Task<IReadOnlyList<AccelerationPackSuggestionView>> ListAllAsync(AccessScope scope, CancellationToken cancellationToken) =>
            inner.ListAllAsync(scope, cancellationToken);

        public Task DismissAsync(AccessScope scope, string key, bool forever, CancellationToken cancellationToken) =>
            inner.DismissAsync(scope, key, forever, cancellationToken);

        public Task ResetAsync(AccessScope scope, CancellationToken cancellationToken) => inner.ResetAsync(scope, cancellationToken);
    }
}
