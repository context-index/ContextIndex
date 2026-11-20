using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.LlamaCpp;

public static class LlamaCppRegistration
{
    /// <summary>Registers the local GGUF provider (<c>local:</c> model references). Registration does not load anything native.</summary>
    public static IServiceCollection AddLlamaCppChat(this IServiceCollection services)
    {
        services.AddSingleton<LlamaCppChatBackend>();
        services.AddSingleton<IChatBackend>(sp => sp.GetRequiredService<LlamaCppChatBackend>());
        return services;
    }
}
