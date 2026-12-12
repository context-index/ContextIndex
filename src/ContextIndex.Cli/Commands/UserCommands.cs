// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Identity.SignIn;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// Administration → Users &amp; Access and → Sign-in methods: users, permission grants, the sign-in policy and OAuth clients. Users and grants work
/// in both modes (the account recovery commands of the first versions stay: reset-password, unlock, reset-sign-in-methods); the sign-in policy and
/// OAuth clients are cached by a running server and are therefore remote only.
/// </summary>
public static class UserCommands
{
    private const string PasswordVariable = "CONTEXTINDEX_USER_PASSWORD";

    public static IEnumerable<CliCommand> All()
    {
        yield return new("users list", "", "List users with roles, state and recovery codes.", CliModes.Both, [], "GET /api/v1/admin/users", [], ListAsync);
        yield return new("users show", "<user>", "One user (id or user name) with the counts of their sign-in methods.", CliModes.Both, [], "GET /api/v1/admin/users/{user}", [],
            ShowAsync);
        yield return new("users create", "<user>", $"Create a local user with a role (password: prompt or {PasswordVariable}).", CliModes.Both,
            [CliOption.Text("role", "role", "Administrator, Maintainer or Reader (required)."), CliOption.Text("display-name", "name", "The name shown."), CliOption.Text("email", "address", "The e-mail address.")],
            "POST /api/v1/admin/users", ["user.created"], CreateAsync);
        yield return new("users update", "<user>", "Change a user's display name, e-mail, role or enabled state.", CliModes.Both,
        [
            CliOption.Text("display-name", "name", "The name shown."), CliOption.Text("email", "address", "The e-mail address (\"\" removes it)."),
            CliOption.Text("role", "role", "Administrator, Maintainer or Reader."), CliOption.Text("enabled", "true|false", "Enable or disable the account."),
        ], "PUT /api/v1/admin/users/{user}", ["user.updated"], UpdateAsync);
        yield return new("users delete", "<user>", "Delete a user with their API keys, permission grants and chat conversations (the question names how many).",
            CliModes.Both, [], "DELETE /api/v1/admin/users/{user}", ["user.deleted"], DeleteAsync, Confirm: true);
        yield return new("users reset-password", "<user>", "Reset a user's password (unlocks the account, ends its sessions; new recovery codes at the next sign-in).",
            CliModes.Both, [], "POST /api/v1/admin/users/{user}/password", ["user.password-reset"], ResetPasswordAsync,
            Details: "The new password comes from CONTEXTINDEX_ADMIN_PASSWORD or a prompt.");
        yield return new("users unlock", "<user>", "Clear a sign-in lockout.", CliModes.Both, [], "POST /api/v1/admin/users/{user}/unlock", ["user.unlocked"], UnlockAsync);
        yield return new("users reset-sign-in-methods", "<user>", "Remove a user's second factors and passkeys and end their sessions.", CliModes.Both, [],
            "POST /api/v1/admin/users/{user}/sign-in-methods/reset", ["user.sign-in-methods-reset"], ResetSignInMethodsAsync, Confirm: true);
        yield return new("users regenerate-recovery-codes", "<user>", "Invalidate a user's recovery codes; they get a new set at the next sign-in.", CliModes.Both, [],
            "POST /api/v1/admin/users/{user}/recovery-codes", ["user.recovery-codes-regenerated"], RegenerateCodesAsync, Confirm: true);
        yield return Api.Get("users sign-in-methods", "<user>", "A user's sign-in methods (kind, name, masked target).", "GET /api/v1/admin/users/{user}/sign-in-methods",
            c => $"api/v1/admin/users/{E(c.Argument(0, "user"))}/sign-in-methods");
        // The account recovery commands of the first versions (local only, unchanged).
        yield return new("reset-password", "<user>", "Same as 'users reset-password' (local).", CliModes.Local, [], null, ["user.password-reset"], ResetPasswordAsync);
        yield return new("unlock", "<user>", "Same as 'users unlock' (local).", CliModes.Local, [], null, ["user.unlocked"], UnlockAsync);
        yield return new("reset-sign-in-methods", "<user>", "Same as 'users reset-sign-in-methods' (local).", CliModes.Local, [], null, ["user.sign-in-methods-reset"],
            ResetSignInMethodsAsync);

        yield return new("permissions list", "", "Project permission grants (users, roles, groups) with their effective level.", CliModes.Both,
            [CliOption.Text("project", "id", "One project.")], "GET /api/v1/admin/permissions", [], PermissionsListAsync);
        yield return new("permissions grant", "", "Grant (or change) a project permission to a user, a role or a group.", CliModes.Both,
        [
            CliOption.Text("project", "id", "The project (* for every project)."), CliOption.Text("user", "user", "A user (id or name)."),
            CliOption.Text("role", "role", "A role (Administrator, Maintainer, Reader)."), CliOption.Text("group", "group", "An identity-provider group."),
            CliOption.Text("level", "level", "read or manage."),
        ], "POST /api/v1/admin/permissions", ["permission.granted"], GrantAsync);
        yield return new("permissions revoke", "<id>", "Revoke a project permission (the id of permissions list).", CliModes.Both, [], "DELETE /api/v1/admin/permissions/{id}",
            ["permission.revoked"], RevokeAsync, Confirm: true);

        yield return Api.Get("sign-in show", "", "The sign-in policy (second factor, allowed methods, remembered devices, SMS provider) and its coverage.",
            "GET /api/v1/admin/sign-in-policy", _ => "api/v1/admin/sign-in-policy");
        yield return new("sign-in set", "", "Change the sign-in policy (--set name=value or --file policy.json).", CliModes.Remote, SetOptions, "PUT /api/v1/admin/sign-in-policy",
            ["sign-in.policy-updated"], c => AccountCommands.SetAsync<Modules.Identity.SignIn.SignInPolicy>(c, "api/v1/admin/sign-in-policy", n => n?["policy"], "api/v1/admin/sign-in-policy"));
        yield return Api.Send("sign-in secret-set", "<name>", "Store an SMS provider secret (sms-twilio-auth-token or sms-http-auth-value; value: prompt or CONTEXTINDEX_SECRET).",
            "PUT /api/v1/admin/sign-in-policy/secrets/{name}", ["sign-in.secret-stored"], c => $"api/v1/admin/sign-in-policy/secrets/{E(c.Argument(0, "secret name"))}",
            c => new JsonObject { ["value"] = c.ReadSecret("Secret value: ", "CONTEXTINDEX_SECRET") });
        yield return Api.Send("sign-in secret-remove", "<name>", "Remove an SMS provider secret.", "DELETE /api/v1/admin/sign-in-policy/secrets/{name}", ["sign-in.secret-removed"],
            c => $"api/v1/admin/sign-in-policy/secrets/{E(c.Argument(0, "secret name"))}", confirm: c => $"Remove the secret {c.Argument(0, "secret name")}?");
        yield return Api.Send("sign-in sms-test", "<phone>", "Send a test SMS with the saved provider settings (E.164 number).", "POST /api/v1/admin/sign-in-policy/sms-test",
            ["sign-in.sms-tested"], _ => "api/v1/admin/sign-in-policy/sms-test", c => new JsonObject { ["phoneNumber"] = c.Argument(0, "phone number") });

        yield return Api.Get("oauth-clients list", "", "Registered OAuth clients (MCP clients with delegated access, read-only unless mcp:write is allowed).", "GET /api/v1/admin/oauth-clients",
            _ => "api/v1/admin/oauth-clients", ["clientId", "displayName", "redirectUris", "dynamic", "createdAt"]);
        yield return Api.Get("oauth-clients show", "<client>", "One OAuth client.", "GET /api/v1/admin/oauth-clients/{clientId}", c => $"api/v1/admin/oauth-clients/{E(c.Argument(0, "client id"))}");
        yield return Api.Send("oauth-clients create", "<client>", "Register a public OAuth client (PKCE).", "POST /api/v1/admin/oauth-clients", ["oauth.client-created"],
            _ => "api/v1/admin/oauth-clients", c => OAuthBody(c, c.Argument(0, "client id")), OAuthOptions);
        yield return Api.Send("oauth-clients update", "<client>", "Change an OAuth client's name or redirect URIs.", "PUT /api/v1/admin/oauth-clients/{clientId}",
            ["oauth.client-updated"], c => $"api/v1/admin/oauth-clients/{E(c.Argument(0, "client id"))}", c => OAuthBody(c, c.Argument(0, "client id")), OAuthOptions);
        yield return Api.Send("oauth-clients delete", "<client>", "Delete an OAuth client (its tokens stop working).", "DELETE /api/v1/admin/oauth-clients/{clientId}",
            ["oauth.client-deleted"], c => $"api/v1/admin/oauth-clients/{E(c.Argument(0, "client id"))}", confirm: c => $"Delete the OAuth client {c.Argument(0, "client id")}?");
    }

    private static readonly CliOption[] OAuthOptions =
        [CliOption.Text("display-name", "name", "The name shown on the consent page."), CliOption.Text("redirect-uri", "uri", "A redirect URI (repeatable).", repeatable: true)];

    private static JsonNode OAuthBody(CliContext c, string clientId) => new JsonObject
    {
        ["clientId"] = clientId, ["displayName"] = c.Value("display-name") ?? clientId,
        ["redirectUris"] = new JsonArray(c.Values("redirect-uri").Select(u => (JsonNode?)u).ToArray()),
    };

    private static AccessScope Admin => CliIdentity.Administrator;

    private static async Task<int> ListAsync(CliContext c)
    {
        JsonNode? users;
        if (c.IsRemote) users = await c.Remote.GetAsync("api/v1/admin/users");
        else
        {
            using var scope = c.CreateScope();
            users = JsonSerializer.SerializeToNode(await scope.ServiceProvider.GetRequiredService<UserService>().ListAsync(Admin, default), CliOutput.Web);
        }
        c.PrintNode(users, "id", "userName", "displayName", "email", "roles", "isEnabled", "isLockedOut", "lastLoginAt");
        return 0;
    }

    private static async Task<int> ShowAsync(CliContext c)
    {
        var user = c.Argument(0, "user");
        if (c.IsRemote) { c.PrintNode(await c.Remote.GetAsync($"api/v1/admin/users/{E(user)}")); return 0; }
        var id = await AccountCommands.ResolveUserIdAsync(c, user);
        using var scope = c.CreateScope();
        var summary = (await scope.ServiceProvider.GetRequiredService<UserService>().ListAsync(Admin, default)).First(u => u.Id == id);
        var counts = (await scope.ServiceProvider.GetRequiredService<SignInMethodService>().CountsAsync(Admin, default)).GetValueOrDefault(id) ?? SignInMethodCounts.None;
        c.PrintNode(JsonSerializer.SerializeToNode(new { user = summary, signInMethods = counts }, CliOutput.Web));
        return 0;
    }

    private static async Task<int> CreateAsync(CliContext c)
    {
        var userName = c.Argument(0, "user name");
        var role = c.Value("role") ?? throw new CliException("--role is required: Administrator, Maintainer or Reader.");
        role = Roles.All.FirstOrDefault(r => string.Equals(r, role, StringComparison.OrdinalIgnoreCase)) ?? role;
        var password = c.ReadSecret("Password of the new user (min. 12 characters): ", PasswordVariable);
        JsonNode? created;
        if (c.IsRemote)
            created = await c.Remote.PostAsync("api/v1/admin/users", new JsonObject
            {
                ["userName"] = userName, ["displayName"] = c.Value("display-name"), ["email"] = c.Value("email"), ["password"] = password, ["role"] = role,
            });
        else
        {
            using var scope = c.CreateScope();
            created = JsonSerializer.SerializeToNode(await scope.ServiceProvider.GetRequiredService<UserService>()
                .CreateAsync(Admin, userName, c.Value("display-name") ?? userName, c.Value("email"), password, role, default), CliOutput.Web);
        }
        if (c.Json) c.PrintNode(created);
        else c.Line($"User '{userName}' created ({role}). They save recovery codes at the first sign-in.");
        return 0;
    }

    private static async Task<int> UpdateAsync(CliContext c)
    {
        var user = c.Argument(0, "user");
        if (!new[] { "display-name", "email", "role", "enabled" }.Any(c.Has)) throw new CliException("Nothing to change: --display-name, --email, --role or --enabled.");
        if (c.IsRemote)
        {
            c.PrintNode(await c.Remote.PutAsync($"api/v1/admin/users/{E(user)}", new JsonObject
            {
                ["displayName"] = c.Value("display-name"), ["email"] = c.Value("email"), ["enabled"] = c.BoolValue("enabled"), ["role"] = c.Value("role"),
            }), "id", "userName", "displayName", "email", "roles", "isEnabled");
            return 0;
        }
        var id = await AccountCommands.ResolveUserIdAsync(c, user);
        using var scope = c.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<UserService>();
        var current = (await service.ListAsync(Admin, default)).First(u => u.Id == id);
        var role = c.Value("role") is { } r ? Roles.All.FirstOrDefault(x => string.Equals(x, r, StringComparison.OrdinalIgnoreCase)) ?? r : current.Roles.FirstOrDefault() ?? Roles.Reader;
        await service.UpdateAsync(Admin, id, c.Value("display-name") ?? current.DisplayName,
            c.Value("email") is { } email ? email.Length == 0 ? null : email : current.Email, c.BoolValue("enabled") ?? current.IsEnabled, role, default);
        c.Line($"User '{current.UserName}' updated.");
        return 0;
    }

    private static async Task<int> DeleteAsync(CliContext c)
    {
        var user = c.Argument(0, "user");
        // Like the dialog: the question names how many conversations are deleted with the account.
        int conversations;
        string? id = null;
        if (c.IsRemote) conversations = (await c.Remote.GetAsync($"api/v1/admin/chat/users/{E(user)}"))?["conversations"]?.GetValue<int>() ?? 0;
        else
        {
            id = await AccountCommands.ResolveUserIdAsync(c, user);
            using var scope = c.CreateScope();
            conversations = (await scope.ServiceProvider.GetRequiredService<Modules.Chat.Conversations.ChatAccountDeletion>().GetAsync(Admin, id, default)).Conversations;
        }
        c.Confirm($"Delete user '{user}' with their API keys, permission grants and {conversations} chat conversation(s)?");
        if (c.IsRemote) await c.Remote.DeleteAsync($"api/v1/admin/users/{E(user)}");
        else
        {
            using var scope = c.CreateScope();
            await scope.ServiceProvider.GetRequiredService<UserService>().DeleteAsync(Admin, id!, default);
        }
        c.Line($"User '{user}' deleted.");
        return 0;
    }

    private static async Task<int> ResetPasswordAsync(CliContext c)
    {
        var name = c.Argument(0, "user");
        var password = c.ReadSecret("New password (min. 12 characters): ", "CONTEXTINDEX_ADMIN_PASSWORD");
        if (c.IsRemote)
        {
            await c.Remote.PostAsync($"api/v1/admin/users/{E(name)}/password", new JsonObject { ["password"] = password });
            c.Line("Password reset; the account is unlocked and existing sessions are signed out.");
            return 0;
        }
        using var scope = c.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByNameAsync(name) ?? await users.FindByIdAsync(name) ?? throw new CliException("User not found.");
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var result = await users.ResetPasswordAsync(user, token, password);
        if (!result.Succeeded) throw new CliException(string.Join(" ", result.Errors.Select(e => e.Description)));
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        // The last resort: the old recovery codes stop working and the user saves a new set at the next sign-in.
        await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().RequireNewCodesAsync(user, CancellationToken.None,
            "contextindex reset-password: new codes at the next sign-in; channel=cli", "cli");
        await users.UpdateSecurityStampAsync(user);
        await AuditAsync(scope.ServiceProvider, "user.password-reset", user);
        c.Line("Password reset; the account is unlocked and existing sessions are signed out.");
        if (user.ExternalProvider is null) c.Line("At the next sign-in the user saves a new set of recovery codes (the old ones no longer work).");
        return 0;
    }

    private static async Task<int> UnlockAsync(CliContext c)
    {
        var name = c.Argument(0, "user");
        if (c.IsRemote)
        {
            await c.Remote.PostAsync($"api/v1/admin/users/{E(name)}/unlock");
            c.Line($"User '{name}' unlocked.");
            return 0;
        }
        using var scope = c.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByNameAsync(name) ?? await users.FindByIdAsync(name) ?? throw new CliException("User not found.");
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        await AuditAsync(scope.ServiceProvider, "user.unlocked", user);
        c.Line($"User '{user.UserName}' unlocked.");
        return 0;
    }

    // The last resort when a user lost every second factor and the recovery codes (docs/SECURITY.md, "Sign-in methods").
    private static async Task<int> ResetSignInMethodsAsync(CliContext c)
    {
        var name = c.Argument(0, "user");
        if (c.Command.Confirm) c.Confirm($"Remove every second factor and passkey of '{name}' and end their sessions?");
        if (c.IsRemote)
        {
            await c.Remote.PostAsync($"api/v1/admin/users/{E(name)}/sign-in-methods/reset");
            c.Line($"The second factors and passkeys of '{name}' were removed; existing sessions are signed out.");
            return 0;
        }
        using var scope = c.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByNameAsync(name) ?? await users.FindByIdAsync(name) ?? throw new CliException("User not found.");
        if (user.ExternalProvider is not null) throw new CliException("The account signs in with an identity provider; its sign-in methods are managed there.");
        await scope.ServiceProvider.GetRequiredService<SignInMethodService>().ResetCoreAsync(user, "", null, "contextindex reset-sign-in-methods (command-line tool)",
            CancellationToken.None);
        c.Line($"The second factors and passkeys of '{user.UserName}' were removed; existing sessions are signed out.");
        c.Line("At the next sign-in the user saves a new set of recovery codes and sets up a second factor again if one is required.");
        return 0;
    }

    private static async Task<int> RegenerateCodesAsync(CliContext c)
    {
        var name = c.Argument(0, "user");
        c.Confirm($"Invalidate the recovery codes of '{name}'? They get a new set at the next sign-in.");
        if (c.IsRemote) await c.Remote.PostAsync($"api/v1/admin/users/{E(name)}/recovery-codes");
        else
        {
            var id = await AccountCommands.ResolveUserIdAsync(c, name);
            using var scope = c.CreateScope();
            await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().RegenerateForUserAsync(Admin, id, default);
        }
        c.Line($"The recovery codes of '{name}' were invalidated; a new set is shown at the next sign-in.");
        return 0;
    }

    // Account changes made with direct access to the data directory are security-relevant too: record them in the audit log.
    private static Task AuditAsync(IServiceProvider services, string action, ApplicationUser user) =>
        services.GetRequiredService<Core.Auditing.IAuditLog>().WriteAsync(new Core.Auditing.AuditEvent { Action = action, Target = user.UserName, Details = "command-line tool" });

    private static async Task<int> PermissionsListAsync(CliContext c)
    {
        JsonNode? grants;
        if (c.IsRemote) grants = await c.Remote.GetAsync(RemoteApi.Query("api/v1/admin/permissions", ("projectId", c.Value("project"))));
        else
        {
            using var scope = c.CreateScope();
            grants = JsonSerializer.SerializeToNode(await scope.ServiceProvider.GetRequiredService<UserService>().ListPermissionsAsync(Admin, c.Value("project"), default),
                CliOutput.Web);
        }
        c.PrintNode(grants, "id", "projectId", "principalType", "principalName", "level", "effectiveLevel");
        return 0;
    }

    private static async Task<int> GrantAsync(CliContext c)
    {
        var project = c.Value("project") ?? throw new CliException("--project is required (* for every project).");
        var level = c.Value("level") ?? throw new CliException("--level read or manage is required.");
        var principals = new[] { ("User", c.Value("user")), ("Role", c.Value("role")), ("Group", c.Value("group")) }.Where(p => p.Item2 is not null).ToList();
        if (principals.Count != 1) throw new CliException("Name exactly one of --user, --role or --group.");
        var (type, principal) = principals[0];
        JsonNode? granted;
        if (c.IsRemote)
            granted = await c.Remote.PostAsync("api/v1/admin/permissions", new JsonObject
            {
                ["projectId"] = project, ["principalType"] = type, ["principalId"] = principal, ["level"] = level,
            });
        else
        {
            var id = type == "User" ? await AccountCommands.ResolveUserIdAsync(c, principal!) : principal!;
            var parsedLevel = ProjectCommands.ParseEnum<AccessLevel>("level", level);
            using var scope = c.CreateScope();
            granted = JsonSerializer.SerializeToNode(await scope.ServiceProvider.GetRequiredService<UserService>()
                .GrantAsync(Admin, project, Enum.Parse<Modules.Identity.PrincipalType>(type), id, parsedLevel, default), CliOutput.Web);
        }
        c.PrintNode(granted);
        return 0;
    }

    private static async Task<int> RevokeAsync(CliContext c)
    {
        var text = c.Argument(0, "permission id");
        if (!long.TryParse(text, out var id)) throw new CliException("The permission id is a number (see permissions list).");
        c.Confirm($"Revoke permission {id}?");
        if (c.IsRemote) await c.Remote.DeleteAsync($"api/v1/admin/permissions/{id}");
        else
        {
            using var scope = c.CreateScope();
            await scope.ServiceProvider.GetRequiredService<UserService>().RevokePermissionAsync(Admin, id, default);
        }
        c.Line($"Permission {id} revoked.");
        return 0;
    }
}
