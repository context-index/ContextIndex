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
        services.TryAddSingleton<ILlamaRuntime, LlamaNativeRuntime>();
        services.TryAddSingleton<IGpuProbe, VulkanGpuProbe>();
        services.AddSingleton<LlamaCppChatBackend>();
        services.AddSingleton<IChatBackend>(sp => sp.GetRequiredService<LlamaCppChatBackend>());
        return services;
    }
}
