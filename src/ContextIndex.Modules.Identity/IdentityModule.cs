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
        // Limits of failed attempts per account, kept per host.
        services.TryAddSingleton<AccountThrottles>();
        // Sign-in methods (docs/SECURITY.md, "Sign-in methods"): the policy, second factors, codes and confirmations of identity.
        services.TryAddSingleton<SignIn.SignInPolicyStore>();
        services.TryAddSingleton<SignIn.TwoFactorEnrollmentGate>();
        services.TryAddSingleton(_ => new SignIn.OneTimeCodeStore());
        services.TryAddSingleton(_ => new SignIn.ReauthenticationTokens());
        services.TryAddSingleton(_ => new SignIn.PendingAuthenticatorKeys());
        services.TryAddScoped<SignIn.SignInMethodService>();
        services.TryAddScoped<SignIn.SecondFactorService>();
        services.TryAddSingleton<SignIn.SignInLinks>();
        // Replaced by the notifications module (e-mail) when the host has it.
        services.TryAddSingleton<SignIn.ISignInMailer, SignIn.UnavailableSignInMailer>();
        // SMS codes through the provider of the sign-in policy (Twilio or an HTTP gateway; nothing is sent while no provider is set up).
        services.AddHttpClient(SignIn.SmsSender.HttpClientName);
        services.TryAddSingleton<SignIn.ISmsSender, SignIn.SmsSender>();
        services.TryAddScoped<SignIn.SmsAdministration>();
        services.AddScoped<Projects.IProjectDeletionParticipant, IdentityProjectData>();
        return services;
    }
}
