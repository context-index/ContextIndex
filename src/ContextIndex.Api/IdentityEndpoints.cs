// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Identity.SignIn;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

/// <summary>A new user (Administration → Users &amp; Access → Add user).</summary>
/// <param name="UserName">The sign-in name.</param>
/// <param name="DisplayName">The name shown (default: the user name).</param>
/// <param name="Email">Optional e-mail address.</param>
/// <param name="Password">The initial password (at least 12 characters; the user saves recovery codes at the first sign-in).</param>
/// <param name="Role">Administrator, Maintainer or Reader.</param>
public sealed record CreateUserRequest(string UserName, string? DisplayName, string? Email, string Password, string Role);

/// <summary>Changes of a user (Edit user). Omitted values keep the current value.</summary>
public sealed record UpdateUserRequest(string? DisplayName, string? Email, bool? Enabled, string? Role);

/// <summary>A new password set by an administrator (also unlocks the account and ends its sessions).</summary>
public sealed record ResetUserPasswordRequest(string Password);

/// <summary>A project permission (Users &amp; Access → Grant).</summary>
/// <param name="ProjectId">A project id, or * for every project.</param>
/// <param name="PrincipalType">User, Role or Group.</param>
/// <param name="PrincipalId">The user (id or user name), the role name or the identity-provider group.</param>
/// <param name="Level">Read or Manage.</param>
public sealed record GrantPermissionRequest(string ProjectId, string PrincipalType, string PrincipalId, string Level);

/// <summary>A user with the counts of their sign-in methods.</summary>
public sealed record UserDetails(UserSummary User, SignInMethodCounts SignInMethods);

/// <summary>The sign-in policy with the state the page shows next to it.</summary>
/// <param name="Policy">Second factor requirement, allowed methods, remembered devices, SMS provider.</param>
/// <param name="LocalUsers">Local accounts.</param>
/// <param name="LocalUsersWithSecondFactor">Local accounts that have a second factor the policy accepts.</param>
/// <param name="StoredSecrets">The names of the SMS provider secrets that are stored (values are never returned).</param>
/// <param name="LastSmsTest">The last SMS test (time, success, error), or null.</param>
public sealed record SignInPolicyView(SignInPolicy Policy, int LocalUsers, int LocalUsersWithSecondFactor, IReadOnlyList<string> StoredSecrets,
    SmsTestRecord? LastSmsTest);

/// <summary>A secret of the SMS provider (sms-twilio-auth-token or sms-http-auth-value).</summary>
public sealed record SignInSecretRequest(string Value);

/// <summary>The phone number (E.164) a test SMS is sent to.</summary>
public sealed record SmsTestRequest(string PhoneNumber);

/// <summary>
/// Users, permissions and the sign-in policy under <c>/api/v1/admin</c> (Administration → Users &amp; Access, → Sign-in methods): the
/// actions of those pages for the HTTP API and the command line, with the same services and audit entries. Administrators in a browser
/// session or API keys with the admin scope; users are addressed by id or user name.
/// </summary>
public static class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapIdentityAdministration(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api")
            .WithTags("Users and access").WithProblemResponses();

        admin.MapGet("/users/{user}", async (HttpContext http, UserService users, SignInMethodService methods, UserManager<ApplicationUser> manager, string user) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var id = await ResolveUserIdAsync(manager, user);
                var summary = (await users.ListAsync(scope, http.RequestAborted)).First(u => u.Id == id);
                var counts = (await methods.CountsAsync(scope, http.RequestAborted)).GetValueOrDefault(id) ?? SignInMethodCounts.None;
                return Results.Ok(new UserDetails(summary, counts));
            })
            .WithSummary("One user (by id or user name) with roles, lockout, recovery codes and the counts of their sign-in methods.").Produces<UserDetails>();

        admin.MapPost("/users", async (HttpContext http, UserService users, CreateUserRequest request) =>
            {
                var created = await users.CreateAsync(await http.GetAccessScopeAsync(), request.UserName ?? "", request.DisplayName ?? request.UserName ?? "",
                    string.IsNullOrWhiteSpace(request.Email) ? null : request.Email, request.Password ?? "", request.Role ?? "", http.RequestAborted);
                return Results.Created($"/api/v1/admin/users/{created.Id}", created);
            })
            .Audited("user.created").WithSummary("Create a local user with a role (audited).")
            .WithDescription("The password must meet the password policy (at least 12 characters). The user saves recovery codes at the first sign-in " +
                             "and sets up a second factor when the sign-in policy requires one.")
            .Produces<UserSummary>(StatusCodes.Status201Created);

        admin.MapPut("/users/{user}", async (HttpContext http, UserService users, UserManager<ApplicationUser> manager, string user, UpdateUserRequest request) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var id = await ResolveUserIdAsync(manager, user);
                var current = (await users.ListAsync(scope, http.RequestAborted)).First(u => u.Id == id);
                await users.UpdateAsync(scope, id, request.DisplayName ?? current.DisplayName, request.Email is null ? current.Email : request.Email.Length == 0 ? null : request.Email,
                    request.Enabled ?? current.IsEnabled, request.Role ?? current.Roles.FirstOrDefault() ?? Roles.Reader, http.RequestAborted);
                return Results.Ok((await users.ListAsync(scope, http.RequestAborted)).First(u => u.Id == id));
            })
            .Audited("user.updated").WithSummary("Change a user's display name, e-mail, role or enabled state (omitted values stay; audited old → new).")
            .WithDescription("Administrators cannot remove their own administrator role or disable themselves, and the last administrator stays one.")
            .Produces<UserSummary>();

        admin.MapDelete("/users/{user}", async (HttpContext http, UserService users, UserManager<ApplicationUser> manager, string user) =>
            {
                await users.DeleteAsync(await http.GetAccessScopeAsync(), await ResolveUserIdAsync(manager, user), http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("user.deleted").WithSummary("Delete a user, their API keys, permission grants and chat conversations (not your own account; audited).")
            .Produces(StatusCodes.Status204NoContent);

        admin.MapPost("/users/{user}/password", async (HttpContext http, UserService users, UserManager<ApplicationUser> manager, string user,
                ResetUserPasswordRequest request) =>
            {
                await users.ResetPasswordAsync(await http.GetAccessScopeAsync(), await ResolveUserIdAsync(manager, user), request.Password ?? "", http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("user.password-reset").WithSummary("Set a new password for a local user (unlocks the account, ends its sessions; new recovery codes at the next sign-in; audited).")
            .Produces(StatusCodes.Status204NoContent);

        admin.MapPost("/users/{user}/unlock", async (HttpContext http, UserService users, UserManager<ApplicationUser> manager, string user) =>
            {
                await users.UnlockAsync(await http.GetAccessScopeAsync(), await ResolveUserIdAsync(manager, user), http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("user.unlocked").WithSummary("Clear a sign-in lockout (audited).").Produces(StatusCodes.Status204NoContent);

        admin.MapPost("/users/{user}/recovery-codes", async (HttpContext http, PasswordRecoveryService recovery, UserManager<ApplicationUser> manager, string user) =>
            {
                await recovery.RegenerateForUserAsync(await http.GetAccessScopeAsync(), await ResolveUserIdAsync(manager, user), http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("user.recovery-codes-regenerated")
            .WithSummary("Invalidate a local user's recovery codes; the user sees a new set at the next sign-in (audited).").Produces(StatusCodes.Status204NoContent);

        admin.MapPost("/users/{user}/sign-in-methods/reset", async (HttpContext http, SignInMethodService methods, UserManager<ApplicationUser> manager, string user) =>
            {
                await methods.ResetForUserAsync(await http.GetAccessScopeAsync(), await ResolveUserIdAsync(manager, user), http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("user.sign-in-methods-reset")
            .WithSummary("Remove every second factor and passkey of a local user and end their sessions (audited with the methods before and after).")
            .Produces(StatusCodes.Status204NoContent);

        admin.MapGet("/users/{user}/sign-in-methods", async (HttpContext http, SignInMethodService methods, UserManager<ApplicationUser> manager, string user) =>
                Results.Ok(await methods.ListForUserAsync(await http.GetAccessScopeAsync(), await ResolveUserIdAsync(manager, user), http.RequestAborted)))
            .WithSummary("The sign-in methods of a user as an administrator sees them (kind, name, masked target; never a key).")
            .Produces<IReadOnlyList<SignInMethodInfo>>();

        admin.MapPost("/permissions", async (HttpContext http, UserService users, UserManager<ApplicationUser> manager, GrantPermissionRequest request) =>
            {
                if (!Enum.TryParse<PrincipalType>(request.PrincipalType, ignoreCase: true, out var type) || !Enum.IsDefined(type))
                    throw ValidationException.For("principalType", "Use User, Role or Group.");
                if (!Enum.TryParse<AccessLevel>(request.Level, ignoreCase: true, out var level) || level is not (AccessLevel.Read or AccessLevel.Manage))
                    throw ValidationException.For("level", "Use Read or Manage.");
                var principal = type == PrincipalType.User ? await ResolveUserIdAsync(manager, request.PrincipalId ?? "") : request.PrincipalId ?? "";
                var granted = await users.GrantAsync(await http.GetAccessScopeAsync(), request.ProjectId ?? "", type, principal, level, http.RequestAborted);
                return Results.Ok(granted);
            })
            .Audited("permission.granted").WithSummary("Grant (or change) a project permission to a user, a role or an identity-provider group (audited old → new level).")
            .WithDescription("projectId * grants every project. The user's role caps the grant: a Manage grant to a Reader reads only (effectiveLevel).")
            .Produces<PermissionSummary>();

        admin.MapDelete("/permissions/{id:long}", async (HttpContext http, UserService users, long id) =>
            {
                await users.RevokePermissionAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("permission.revoked").WithSummary("Revoke a project permission (audited).").Produces(StatusCodes.Status204NoContent);

        var signIn = admin.MapGroup("/sign-in-policy").WithTags("Sign-in methods");
        signIn.MapGet("", async (HttpContext http, SignInMethodService methods, SignInPolicyStore store) =>
                Results.Ok(await ViewAsync(await http.GetAccessScopeAsync(), methods, store, http.RequestAborted)))
            .WithSummary("The sign-in policy, how many local accounts have a second factor it accepts, which SMS secrets are stored and the last SMS test.")
            .Produces<SignInPolicyView>();
        signIn.MapPut("", async (HttpContext http, SignInMethodService methods, SignInPolicyStore store, SignInPolicy policy) =>
            {
                var scope = await http.GetAccessScopeAsync();
                await methods.SavePolicyAsync(scope, policy, http.RequestAborted);
                return Results.Ok(await ViewAsync(scope, methods, store, http.RequestAborted));
            })
            .Audited("sign-in.policy-updated", "sign-in")
            .WithSummary("Replace the sign-in policy (validated; audited old → new). SMS codes can be allowed only after a successful test SMS with the same provider settings.")
            .Produces<SignInPolicyView>();
        signIn.MapPut("/secrets/{name}", async (HttpContext http, SmsAdministration sms, string name, SignInSecretRequest request) =>
            {
                if (!SignInSecrets.IsKnown(name)) return Results.Problem($"Unknown secret '{name}'. Use {SignInSecrets.TwilioAuthToken} or {SignInSecrets.SmsHttpAuthValue}.", statusCode: 404);
                if (string.IsNullOrWhiteSpace(request.Value)) throw ValidationException.For("value", "A value is required (DELETE removes the secret).");
                await sms.SetSecretAsync(await http.GetAccessScopeAsync(), name, request.Value, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("sign-in.secret-stored").WithSummary("Store an SMS provider secret encrypted (the value is never returned or recorded; audited).")
            .Produces(StatusCodes.Status204NoContent);
        signIn.MapDelete("/secrets/{name}", async (HttpContext http, SmsAdministration sms, string name) =>
            {
                if (!SignInSecrets.IsKnown(name)) return Results.Problem($"Unknown secret '{name}'.", statusCode: 404);
                await sms.SetSecretAsync(await http.GetAccessScopeAsync(), name, null, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("sign-in.secret-removed").WithSummary("Remove an SMS provider secret (audited).").Produces(StatusCodes.Status204NoContent);
        signIn.MapPost("/sms-test", async (HttpContext http, SmsAdministration sms, SmsTestRequest request) =>
                Results.Ok(await sms.TestAsync(await http.GetAccessScopeAsync(), request.PhoneNumber, http.RequestAborted)))
            .Audited("sign-in.sms-tested", "sign-in")
            .WithSummary("Send a test SMS with the saved provider settings and record the result (the condition for allowing SMS codes; audited, number masked).")
            .Produces<SignInSendResult>();
        return app;
    }

    private static async Task<SignInPolicyView> ViewAsync(AccessScope scope, SignInMethodService methods, SignInPolicyStore store, CancellationToken cancellationToken)
    {
        var policy = await methods.GetPolicyAsync(scope, cancellationToken);
        var (local, withSecondFactor) = await methods.CoverageAsync(scope, cancellationToken);
        var stored = new List<string>();
        foreach (var name in new[] { SignInSecrets.TwilioAuthToken, SignInSecrets.SmsHttpAuthValue })
            if (await store.HasSecretAsync(name, cancellationToken)) stored.Add(name);
        return new SignInPolicyView(policy, local, withSecondFactor, stored, await store.GetSmsTestAsync(cancellationToken));
    }

    /// <summary>A user by id, else by user name (case-insensitive, as Identity normalizes names).</summary>
    public static async Task<string> ResolveUserIdAsync(UserManager<ApplicationUser> users, string user)
    {
        if (string.IsNullOrWhiteSpace(user)) throw new NotFoundException(Core.Text.ServiceMessages.UserNotFound);
        var found = await users.FindByIdAsync(user) ?? await users.FindByNameAsync(user);
        return found?.Id ?? throw new NotFoundException(Core.Text.ServiceMessages.UserNotFound);
    }
}
