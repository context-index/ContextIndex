// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The system memory the local chat backend plans with in a documentation host: this machine's total, with only the operating system's
/// reserve free. An integrated GPU may use the free system memory minus that reserve, so it never has room for a layer: a model pinned to it
/// always falls back to the dedicated GPU, with the notice that ai-models/card-pinned documents, and ai-models/gpu-panel, status and
/// tab-loaded always name the dedicated GPU. With the real figure all of them depended on the memory that happened to be free during the run.
/// <para>
/// Only the planning for integrated GPUs reads the free figure: dedicated GPUs, the CPU and the memory budget (a share of the total) are
/// not affected, and no memory is taken. The placement, the fallback and everything that renders them are the product's code.
/// </para>
/// </summary>
public static class DocsSystemMemory
{
    /// <summary><paramref name="machine"/> with exactly the operating system's reserve free.</summary>
    public static SystemMemory Scarce(SystemMemory machine) => machine with { FreeBytes = machine.ReserveBytes };

    /// <summary>Registers it in a documentation host: the product's backend, with this memory in place of the real reading.</summary>
    public static void Register(IServiceCollection services) =>
        services.AddSingleton(sp =>
        {
            var backend = ActivatorUtilities.CreateInstance<LlamaCppChatBackend>(sp);
            backend.SystemMemoryProvider = () => Scarce(SystemMemory.Current());
            return backend;
        });
}
