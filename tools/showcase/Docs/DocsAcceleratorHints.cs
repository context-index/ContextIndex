// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// Documentation stand-ins for the hardware hints of the AI models settings and of the Hardware tab of Embedding models, which depend on the
/// machine. <see cref="Shown"/> selects one state, set around its own captures only:
/// <list type="bullet">
/// <item><see cref="Hint.VulkanDriver"/>: no GPU is usable yet and the Vulkan driver instructions apply (<see cref="IVulkanDriverInstructions"/>),
/// without an NVIDIA diagnosis: the instructions for the distributions' packages.</item>
/// <item><see cref="Hint.NvidiaVulkan"/>: an NVIDIA GPU that Vulkan cannot enumerate (<see cref="NvidiaVulkanDiagnostic.HostDriver"/>; the
/// chat's Vulkan probe and the embedding overview).</item>
/// <item><see cref="Hint.AccelerationPack"/>: the Intel acceleration plugin (of the release catalog) suggested for an example Intel GPU.</item>
/// <item><see cref="Hint.Calibration"/>: the automatic placement's measurement on every loaded local embedding model (an example GPU, faster
/// than the CPU).</item>
/// </list>
/// With <see cref="Hint.None"/> every wrapper returns the product's real answer unchanged; everything that renders the hints is the product's code.
/// </summary>
public static class DocsAcceleratorHints
{
    public enum Hint { None, VulkanDriver, NvidiaVulkan, AccelerationPack, Calibration }

    /// <summary>The example Intel GPU (the name Windows gives it).</summary>
    public const string IntelGpuName = "Intel(R) Arc(TM) A770 Graphics";

    /// <summary>The acceleration plugin of the release catalog that serves it.</summary>
    private const string IntelPluginId = "contextindex.intel-acceleration";

    /// <summary>The example GPU the calibration compared with the CPU.</summary>
    public const string CalibrationGpu = "AMD Radeon RX 7600";

    /// <summary>The state the host shows (set around its captures only).</summary>
    public static volatile Hint Shown;

    /// <summary>
    /// Wraps the host's Vulkan probe, pack suggestions, Vulkan driver decision and embedding hardware overview, and gives its chat backend
    /// the memory of <see cref="DocsSystemMemory"/> (always, not only while a hint is shown).
    /// </summary>
    public static void Register(IServiceCollection services)
    {
        DocsSystemMemory.Register(services);
        services.AddSingleton<IGpuProbe>(sp => new Probe(ActivatorUtilities.CreateInstance<VulkanGpuProbe>(sp)));
        services.AddScoped<IAccelerationPackSuggestions>(sp => new Suggestions(ActivatorUtilities.CreateInstance<AccelerationPackSuggestionService>(sp)));
        services.AddSingleton<IVulkanDriverInstructions>(new Instructions(SystemVulkanDriverInstructions.Instance));
        services.AddScoped<IEmbeddingHardwareService>(sp => new Hardware(sp.GetRequiredService<EmbeddingHardwareService>()));
    }

    /// <summary>Whether the shown state sets the NVIDIA diagnosis (<see cref="NvidiaReason"/>): the two Vulkan states.</summary>
    private static bool VulkanState => Shown is Hint.VulkanDriver or Hint.NvidiaVulkan;

    /// <summary>The NVIDIA diagnosis of the two Vulkan states.</summary>
    private static string? NvidiaReason => Shown == Hint.NvidiaVulkan ? NvidiaVulkanDiagnostic.HostDriver : null;

    private sealed class Probe(IGpuProbe inner) : IGpuProbe
    {
        public GpuProbeResult? Last => With(inner.Last);

        public async Task<GpuProbeResult> ProbeAsync(bool refresh = false, CancellationToken cancellationToken = default) =>
            With(await inner.ProbeAsync(refresh, cancellationToken))!;

        private static GpuProbeResult? With(GpuProbeResult? result) =>
            VulkanState && result is not null ? result with { NvidiaVulkanReason = NvidiaReason } : result;
    }

    private sealed class Instructions(IVulkanDriverInstructions inner) : IVulkanDriverInstructions
    {
        public bool Needed(bool hasUsableGpu, bool nvidiaOnlyThroughDriver) => Shown switch
        {
            Hint.VulkanDriver => true,
            Hint.NvidiaVulkan => false,
            _ => inner.Needed(hasUsableGpu, nvidiaOnlyThroughDriver),
        };
    }

    private sealed class Hardware(IEmbeddingHardwareService inner) : IEmbeddingHardwareService
    {
        // 38.4 and 96.1 texts/s: the GPU 2.5 times faster.
        private static readonly EmbeddingCalibration Measured = new(CalibrationGpu, 38.4, 96.1, true);

        public async Task<EmbeddingHardwareOverview> GetOverviewAsync(AccessScope scope, bool refresh, CancellationToken cancellationToken)
        {
            var overview = await inner.GetOverviewAsync(scope, refresh, cancellationToken);
            // The detection keeps its NVIDIA diagnosis until it is made again: the overview answers for the shown state instead.
            if (VulkanState) return overview with { NvidiaVulkanReason = NvidiaReason };
            return Shown != Hint.Calibration ? overview : overview with
            {
                Profiles = [.. overview.Profiles.Select(p => p is { Local: true, Running: { } running } ? p with { Running = running with { Calibration = Measured } } : p)],
            };
        }
    }

    private sealed class Suggestions(IAccelerationPackSuggestions inner) : IAccelerationPackSuggestions
    {
        private static readonly AccelerationPackSuggestion IntelGpu = new(IntelPluginId + "|gpu:intel:" + IntelGpuName.ToLowerInvariant(), IntelGpuName, "gpu", "intel",
            IntelPluginId, "Intel acceleration", AccelerationPackActions.Install, PluginStoreLinks.For(IntelPluginId));

        public Task<AccelerationPackSuggestionList> ListAsync(AccessScope scope, CancellationToken cancellationToken) =>
            Shown == Hint.AccelerationPack ? Task.FromResult(new AccelerationPackSuggestionList([IntelGpu], 0)) : inner.ListAsync(scope, cancellationToken);

        public Task<IReadOnlyList<AccelerationPackSuggestionView>> ListAllAsync(AccessScope scope, CancellationToken cancellationToken) =>
            inner.ListAllAsync(scope, cancellationToken);

        public Task DismissAsync(AccessScope scope, string key, bool forever, CancellationToken cancellationToken) =>
            inner.DismissAsync(scope, key, forever, cancellationToken);

        public Task ResetAsync(AccessScope scope, CancellationToken cancellationToken) => inner.ResetAsync(scope, cancellationToken);
    }
}
