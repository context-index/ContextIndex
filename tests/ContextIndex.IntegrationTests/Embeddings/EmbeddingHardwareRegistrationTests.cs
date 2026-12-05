// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>The hardware overview's interface and the Vulkan driver decision resolve the product's own implementations by default.</summary>
public sealed class EmbeddingHardwareRegistrationTests
{
    [Fact]
    public async Task The_hardware_overview_and_the_Vulkan_driver_decision_resolve_the_product_services()
    {
        await using var factory = new WebTestFactory();
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        Assert.Same(services.GetRequiredService<EmbeddingHardwareService>(), services.GetRequiredService<IEmbeddingHardwareService>());
        Assert.Same(SystemVulkanDriverInstructions.Instance, services.GetRequiredService<IVulkanDriverInstructions>());
    }
}
