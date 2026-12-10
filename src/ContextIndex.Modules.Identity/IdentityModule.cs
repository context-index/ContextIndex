// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.Modules.Identity;

public static class Policies
{
    /// <summary>Any authenticated principal with knowledge read access (cookie, API key or OAuth token).</summary>
    public const string KnowledgeRead = "knowledge.read";
    /// <summary>Browser sessions only (cookie): the account's own credentials and sign-in methods. Never API keys or delegated tokens.</summary>
    public const string Interactive = "interactive";
    /// <summary>
    /// Browser sessions, or API keys with the write scope on the HTTP API: the owner's non-administrative actions (project management,
    /// indexing, chat, own notifications). The services check the rights of each project.
    /// </summary>
    public const string Write = "write";
    /// <summary>Administrators or maintainers (per-project checks happen in the services); browser sessions or API keys with the write scope.</summary>
    public const string Manage = "manage";
    /// <summary>Administrators in a browser session, or API keys with the admin scope (re-checked against the database per request).</summary>
    public const string Administrator = "administrator";
    /// <summary>Client agent devices with their device token (<c>cid_</c>): the agent protocol under <c>/api/agent/v1</c> only, nothing else.</summary>
    public const string AgentDevice = "agent-device";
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
