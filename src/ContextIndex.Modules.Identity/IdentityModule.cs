using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.Modules.Identity;

public static class Policies
{
    /// <summary>Any authenticated principal with knowledge read access (cookie, API key or OAuth token).</summary>
    public const string KnowledgeRead = "knowledge.read";
    /// <summary>Signed-in users (cookie or delegated token), excluding API keys.</summary>
    public const string Interactive = "interactive";
    /// <summary>Administrators or maintainers (per-project checks happen in the services).</summary>
    public const string Manage = "manage";
    public const string Administrator = "administrator";
}

public static class IdentityModule
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services)
    {
        services.AddMemoryCache();
        services.TryAddScoped<AccessScopeResolver>();
        services.TryAddScoped<IAccessScopeResolver>(sp => sp.GetRequiredService<AccessScopeResolver>());
        services.TryAddScoped<IAuditLog, AuditLog>();
        services.TryAddScoped<ApiKeyService>();
        services.TryAddScoped<SetupService>();
        services.TryAddScoped<UserService>();
        services.TryAddScoped<PasswordRecoveryService>();
        services.TryAddSingleton<RecoveryCodeGate>();
        services.AddScoped<Projects.IProjectDeletionParticipant, IdentityProjectData>();
        return services;
    }
}
