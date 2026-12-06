// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// Whether the instructions to install a Vulkan driver are shown (the Hardware tab of Embedding models and the AI models settings). Both pages
/// ask this service, so they decide the same way; it answers this question only.
/// </summary>
public interface IVulkanDriverInstructions
{
    /// <param name="hasUsableGpu">A GPU the runtime can use already (a Vulkan GPU, or one an acceleration pack serves).</param>
    /// <param name="nvidiaOnlyThroughDriver">An NVIDIA GPU that only its driver lists: the NVIDIA diagnosis explains it instead.</param>
    bool Needed(bool hasUsableGpu, bool nvidiaOnlyThroughDriver);
}

/// <summary>The product's decision: on Linux, where the distribution's packages provide the Vulkan driver (<see cref="EmbeddingHardwareService.NeedsVulkanDriver"/>).</summary>
public sealed class SystemVulkanDriverInstructions : IVulkanDriverInstructions
{
    public static readonly SystemVulkanDriverInstructions Instance = new();

    public bool Needed(bool hasUsableGpu, bool nvidiaOnlyThroughDriver) =>
        EmbeddingHardwareService.NeedsVulkanDriver(OperatingSystem.IsLinux(), hasUsableGpu, nvidiaOnlyThroughDriver);
}
