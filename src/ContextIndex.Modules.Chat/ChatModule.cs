using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Rag;
using ContextIndex.Modules.Chat.Runtime;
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
        services.TryAddSingleton<ChatModelRuntime>();
        services.TryAddSingleton<ChatGenerationRegistry>();
        services.TryAddScoped<EvidenceRetriever>();
        services.TryAddScoped<ChatService>();
        services.TryAddScoped<ChatRetentionService>();
        return services;
    }
}
