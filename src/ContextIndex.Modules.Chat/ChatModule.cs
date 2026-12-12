// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Modules.Chat.Analytics;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Rag;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Chat.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.Modules.Chat;

public static class ChatModule
{
    /// <summary>
    /// Registers the chat services. Backends (<see cref="IChatBackend"/>), the settings and secret stores and the model store are registered by
    /// the infrastructure and the hosts. Nothing here loads a model or a native library.
    /// </summary>
    public static IServiceCollection AddChatModule(this IServiceCollection services, ChatOptions options)
    {
        services.TryAddSingleton(options);
        services.TryAddSingleton(TimeProvider.System);
        // The model runtime's events are queued in memory and stored in batches (ModelEventFlushService of the web host).
        services.TryAddSingleton<ModelEventLog>();
        services.TryAddSingleton<IModelEventSink>(sp => sp.GetRequiredService<ModelEventLog>());
        services.TryAddScoped<ModelEventService>();
        services.TryAddSingleton<ChatModelRuntime>();
        services.TryAddSingleton<ChatGenerationRegistry>();
        // Answers of the chat page that continue without the page (one per conversation, a few per user) and the restart recovery.
        services.TryAddSingleton<ChatAnswerManager>();
        services.TryAddScoped<ChatAnswerRecovery>();
        services.TryAddScoped<EvidenceRetriever>();
        services.TryAddScoped<ChatService>();
        services.TryAddScoped<ChatRetentionService>();
        // Deleting a user account deletes the user's conversations with it.
        services.TryAddScoped<ChatAccountDeletion>();
        services.AddScoped<ContextIndex.Core.Security.IUserDeletionParticipant>(sp => sp.GetRequiredService<ChatAccountDeletion>());
        services.TryAddScoped<ProjectKnowledgeTools>();
        services.TryAddScoped<ChatAnalyticsService>();
        return services;
    }
}
