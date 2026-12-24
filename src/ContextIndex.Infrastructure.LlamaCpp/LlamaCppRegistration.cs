// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.Infrastructure.LlamaCpp;

public static class LlamaCppRegistration
{
    /// <summary>
    /// Registers the local GGUF provider (<c>local:</c> model references) with its native layer and the Vulkan GPU probe. Registration does not
    /// load anything native; tests replace <see cref="ILlamaRuntime"/> and <see cref="IGpuProbe"/>.
    /// </summary>
    public static IServiceCollection AddLlamaCppChat(this IServiceCollection services)
    {
        // llama.cpp's builds used here (CPU, Vulkan, CUDA through a plugin) have no backend for NPUs: chat models never run on one.
        Core.Resources.NpuSupport.Register(Core.Resources.ModelKinds.Chat, () => new Core.Resources.NpuSupportStatus(Core.Resources.ModelKinds.Chat, false,
            Core.Resources.NpuSupportReasons.NoLlamaNpuBackend, "llama.cpp backends of this build: CPU, Vulkan (CUDA with a plugin); none for NPUs."));
        // CUDA's compiled kernels are kept with the chat models (once per machine, not per process).
        services.TryAddSingleton<ILlamaRuntime>(sp => new LlamaNativeRuntime(sp.GetService<IChatModelStore>() is { } store
            ? Path.Combine(store.ModelsDirectory, LlamaNativeRuntime.CudaCacheFolder) : null, sp.GetService<ChatOptions>()?.EngineLlamaCppRuntime ?? true));
        services.TryAddSingleton<IGpuProbe, VulkanGpuProbe>();
        services.AddSingleton<LlamaCppChatBackend>();
        services.AddSingleton<IChatBackend>(sp => sp.GetRequiredService<LlamaCppChatBackend>());
        return services;
    }
}
