// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// <c>contextindex api-keys ...</c> (both modes: locally an administrator issues keys for named users, like a password reset), the caller's own
/// account over the API (<c>account ...</c>: notifications, language, usage) and the notification bell (<c>alerts ...</c>).
/// </summary>
public static class AccountCommands
{
    public static IEnumerable<CliCommand> All()
    {
        yield return new("api-keys list", "", "List API keys (local: every key; remote: yours, --all every user's for administrators).", CliModes.Both,
            [CliOption.Flag("all", "Remote: every user's keys (administrators)."), CliOption.Text("user", "user", "Only the keys of this user."), CliOption.Flag("inactive", "Also revoked and expired keys.")],
            "GET /api/v1/account/api-keys", [], ListAsync);
        yield return new("api-keys create", "", "Create an API key and print its secret once.", CliModes.Both,
        [
            CliOption.Text("name", "text", "The key's name (1-100 characters)."),
            CliOption.Text("user", "user", "The owner (id or user name). Required in local mode; remote: default yourself (other users: administrators)."),
            CliOption.Text("scope", "scope", "read, write, admin or mcp:write (repeatable or comma-separated). Required in local mode.", repeatable: true),
            CliOption.Text("expires-in-days", "n", "1-3650 days. Local mode needs it or --no-expiry."), CliOption.Flag("no-expiry", "The key never expires."),
            CliOption.Text("project", "id", "Limit the key to this project (repeatable; not with admin).", repeatable: true),
        ], "POST /api/v1/account/api-keys", ["apikey.created"], CreateAsync,
            Details: "Scopes: read (always) reads knowledge; write adds the owner's non-administrative actions over the HTTP API (project management, indexing, " +
                     "chat, own notifications); admin adds administration (the owner must be an administrator; no project list). Elevated scopes never apply " +
                     "on MCP and never exceed what the owner may do. Local mode is the trust boundary of the data directory (like reset-password): name the " +
                     "user, the scopes and the expiry. The secret is printed once (to standard output; --json prints it in the JSON).");
        yield return new("api-keys revoke", "<id|prefix>", "Revoke an API key immediately.", CliModes.Both, [], "DELETE /api/v1/account/api-keys/{id}", ["apikey.revoked"],
            RevokeAsync, Confirm: true);
        yield return new("api-keys rotate", "<id|prefix>", "Revoke an API key and issue its replacement in one step (same name, projects, scopes, expiry); prints the new secret once.",
            CliModes.Both, [], "POST /api/v1/account/api-keys/{id}/rotate", ["apikey.rotated"], RotateAsync, Confirm: true,
            Details: "Owner only (administrators use api-keys revoke on another user's key instead); local mode is the trust boundary of the data directory and may " +
                     "rotate any user's key, like api-keys create --user.");

        yield return Api.Get("account notifications show", "", "Your notification subscriptions, channels and settings.", "GET /api/v1/account/notifications",
            _ => "api/v1/account/notifications");
        yield return Api.Send("account notifications preferences", "", "Subscribe or unsubscribe notification types per channel (type:channel).",
            "PUT /api/v1/account/notifications/preferences", ["notifications.preferences-saved"], _ => "api/v1/account/notifications/preferences",
            c =>
            {
                var changes = c.Values("subscribe").Select(v => Preference(v, true)).Concat(c.Values("unsubscribe").Select(v => Preference(v, false))).ToArray();
                if (changes.Length == 0) throw new CliException("Give --subscribe type:channel or --unsubscribe type:channel (see account notifications show).");
                return new JsonArray(changes);
            },
            [
                CliOption.Text("subscribe", "type:channel", "Turn a notification type on for a channel (email, telegram, webhook, inapp; repeatable).", repeatable: true),
                CliOption.Text("unsubscribe", "type:channel", "Turn it off (repeatable).", repeatable: true),
            ]);
        yield return Api.Send("account notifications reset", "", "Reset your subscriptions to the defaults.", "DELETE /api/v1/account/notifications/preferences",
            ["notifications.preferences-reset"], _ => "api/v1/account/notifications/preferences", confirm: _ => "Reset your notification subscriptions to the defaults?");
        yield return new("account notifications settings", "", "Change your quiet hours, time zone and language of notifications (--set or --file).", CliModes.Remote,
            SetOptions, "PUT /api/v1/account/notifications/settings", ["notifications.my-settings-saved"],
            c => SetAsync<Modules.Notifications.MySettingsUpdate>(c, "api/v1/account/notifications", n => new JsonObject
            {
                ["quietHoursStart"] = n?["quietHoursStart"]?.DeepClone(), ["quietHoursEnd"] = n?["quietHoursEnd"]?.DeepClone(),
                ["timeZoneId"] = n?["timeZoneId"]?.DeepClone(), ["language"] = n?["language"]?.DeepClone(),
            }, "api/v1/account/notifications/settings"));
        yield return Api.Send("account notifications telegram-code", "", "Create a code that connects your Telegram chat (send it to the bot).",
            "POST /api/v1/account/notifications/telegram/code", ["notifications.telegram-code-created"], _ => "api/v1/account/notifications/telegram/code");
        yield return Api.Send("account notifications telegram-verify", "", "Check that the bot received your code and connect the chat.",
            "POST /api/v1/account/notifications/telegram/verify", ["notifications.telegram-linked"], _ => "api/v1/account/notifications/telegram/verify");
        yield return Api.Send("account notifications telegram-disconnect", "", "Disconnect your Telegram chat.", "DELETE /api/v1/account/notifications/telegram",
            ["notifications.telegram-removed"], _ => "api/v1/account/notifications/telegram");
        yield return new("account notifications webhook", "", "Create or change your personal webhook (--file webhook.json or options).", CliModes.Remote,
            WebhookOptions, "PUT /api/v1/account/notifications/webhook", ["notifications.webhook-created", "notifications.webhook-updated"],
            async c => { c.PrintNode(await c.Remote.PutAsync("api/v1/account/notifications/webhook", WebhookBody(c))); return 0; });
        yield return Api.Send("account notifications webhook-remove", "", "Delete your personal webhook.", "DELETE /api/v1/account/notifications/webhook",
            ["notifications.webhook-deleted"], _ => "api/v1/account/notifications/webhook", confirm: _ => "Delete your personal webhook?");
        yield return Api.Send("account notifications test", "[channel]", "Send yourself a test notification (email, telegram, webhook or inapp).",
            "POST /api/v1/account/notifications/test", ["notifications.test-sent"], _ => "api/v1/account/notifications/test",
            c => new JsonObject { ["channel"] = c.OptionalArgument(0) });
        yield return Api.Send("account language", "<code>", "Set the language of the interface and of your notifications (en, de, fr, es, it, pt, tr, el, ar).",
            "PUT /api/v1/account/language", ["user.language-changed"], _ => "api/v1/account/language", c => new JsonObject { ["language"] = c.Argument(0, "language code") });
        yield return Api.Get("account usage", "", "Your chat usage (the My usage page).", "GET /api/v1/chat/usage",
            c => RemoteApi.Query("api/v1/chat/usage", ("from", c.Value("from")), ("to", c.Value("to"))), null,
            [CliOption.Text("from", "time", "From (ISO 8601)."), CliOption.Text("to", "time", "To (ISO 8601).")]);
        yield return new("account usage-export", "", "Export your chat usage as CSV.", CliModes.Remote,
            [CliOption.Text("from", "time", "From (ISO 8601)."), CliOption.Text("to", "time", "To (ISO 8601)."), Api.Output], "GET /api/v1/chat/usage.csv", ["chat.usage-exported"],
            c => DownloadAsync(c, RemoteApi.Query("api/v1/chat/usage.csv", ("from", c.Value("from")), ("to", c.Value("to"))), "contextindex-chat-usage.csv"));

        yield return Api.Get("account mcp-usage", "", "Your own MCP usage: tools, clients, errors and latency (the My usage page).", "GET /api/v1/account/usage/mcp",
            c => RemoteApi.Query("api/v1/account/usage/mcp", ("range", c.Value("range")), ("from", c.Value("from")), ("to", c.Value("to"))), null,
            [CliOption.Text("range", "range", "24h, 7d (default), 30d or 365d."), CliOption.Text("from", "time", "From (ISO 8601)."), CliOption.Text("to", "time", "To (ISO 8601).")]);
        yield return Api.Get("alerts list", "", "The notifications of the bell (alerts of your projects and the system).", "GET /api/v1/monitoring/notifications",
            c => RemoteApi.Query("api/v1/monitoring/notifications", ("includeResolved", c.Has("resolved") ? true : null), ("projectId", c.Value("project")),
                ("limit", c.IntValue("limit"))),
            ["id", "severity", "type", "title", "createdAt", "acknowledgedAt"],
            [CliOption.Flag("resolved", "Include resolved ones."), CliOption.Text("project", "id", "One project."), CliOption.Text("limit", "n", "At most n.")]);
        yield return Api.Send("alerts ack", "<id>", "Acknowledge a notification.", "POST /api/v1/monitoring/notifications/{id}/acknowledge", ["notifications.acknowledged"],
            c => $"api/v1/monitoring/notifications/{E(c.Argument(0, "notification id"))}/acknowledge");
    }

    private static JsonNode Preference(string value, bool enabled)
    {
        var parts = value.Split(':', 2, StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0) throw new CliException($"'{value}' must be type:channel, e.g. indexing.failed:email.");
        return new JsonObject { ["type"] = parts[0], ["channel"] = parts[1], ["enabled"] = enabled };
    }

    public static readonly CliOption[] WebhookOptions =
    [
        CliOption.Text("file", "webhook.json", "The webhook as JSON (name, url, format, eventTypes, minSeverity, language, enabled, secret...)."),
        CliOption.Text("name", "text", "Name."), CliOption.Text("url", "url", "The HTTPS address."), CliOption.Text("format", "format", "json, slack, teams or discord."),
        CliOption.Text("event", "type", "An event type (repeatable; none: all).", repeatable: true), CliOption.Text("min-severity", "severity", "info, warning or critical."),
        CliOption.Text("language", "code", "Language of the messages."), CliOption.Text("enabled", "true|false", "Enabled (default true)."),
    ];

    public static JsonNode WebhookBody(CliContext c)
    {
        if (c.Value("file") is { } file) return ReadJson(file);
        var body = Body(c, ("name", "name", OptionKind.Text), ("url", "url", OptionKind.Text), ("format", "format", OptionKind.Text),
            ("eventTypes", "event", OptionKind.List), ("minSeverity", "min-severity", OptionKind.Text), ("language", "language", OptionKind.Text),
            ("enabled", "enabled", OptionKind.Bool));
        body["format"] ??= "json";
        body["minSeverity"] ??= "warning";
        body["language"] ??= "en";
        body["enabled"] ??= true;
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_WEBHOOK_SECRET") is { Length: > 0 } secret) body["signingKey"] = secret;
        return body;
    }

    /// <summary>The generic set command: reads the current object, applies --set/--file, writes it and prints the changes.</summary>
    public static async Task<int> SetAsync<T>(CliContext c, string getPath, Func<JsonNode?, JsonNode?> select, string putPath, Func<JsonNode, string>? putQuery = null,
        HttpMethod? method = null, Func<JsonNode, JsonNode>? wrap = null)
    {
        var current = select(await c.Remote.GetAsync(getPath)) ?? new JsonObject();
        var next = Patch<T>(c, current);
        var changes = Changes(current, next);
        var path = putQuery is null ? putPath : putPath + putQuery(next);
        var saved = await c.Remote.SendAsync(method ?? HttpMethod.Put, path, wrap is null ? next : wrap(next));
        if (c.Json) c.PrintNode(saved);
        else
        {
            foreach (var change in changes) c.Line(change);
            c.Line(changes.Count == 0 ? "No changes." : "Saved.");
        }
        return 0;
    }

    private static AccessScope Admin => CliIdentity.Administrator;

    private static async Task<int> ListAsync(CliContext c)
    {
        JsonNode? keys;
        if (c.IsRemote)
            keys = await c.Remote.GetAsync(RemoteApi.Query("api/v1/account/api-keys", ("all", c.Has("all") ? true : null)));
        else
        {
            using var scope = c.CreateScope();
            var list = await scope.ServiceProvider.GetRequiredService<ApiKeyService>().ListAsync(Admin, all: true, default);
            keys = JsonSerializer.SerializeToNode(list.Select(k => new
            {
                k.Id, k.Name, k.Prefix, k.OwnerUserId, k.ProjectIds, k.CreatedAt, k.ExpiresAt, k.LastUsedAt, k.RevokedAt, Scopes = ApiKeyScopes.Normalize(k.Scopes),
            }), CliOutput.Web);
        }
        var userId = c.Value("user") is { } user ? await ResolveUserIdAsync(c, user) : null;
        var filtered = new JsonArray((keys as JsonArray ?? []).Where(k => (userId is null || k?["ownerUserId"]?.GetValue<string>() == userId)
            && (c.Has("inactive") || (k?["revokedAt"] is null && (k?["expiresAt"] is not JsonValue expires || expires.GetValue<DateTimeOffset>() > DateTimeOffset.UtcNow))))
            .Select(k => k?.DeepClone()).ToArray());
        c.PrintNode(filtered, "id", "prefix", "name", "ownerUserId", "scopes", "projectIds", "expiresAt", "lastUsedAt", "revokedAt");
        return 0;
    }

    private static async Task<int> CreateAsync(CliContext c)
    {
        var name = c.Value("name") ?? throw new CliException("--name is required.");
        var scopes = c.Values("scope");
        int? expires = c.Has("no-expiry") ? null : c.IntValue("expires-in-days");
        if (c.Has("no-expiry") && c.Has("expires-in-days")) throw new CliException("--expires-in-days and --no-expiry exclude each other.");
        var projects = c.Values("project").SelectMany(p => p.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToList();
        JsonNode? created;
        if (c.IsRemote)
        {
            var owner = c.Value("user") is { } user ? await ResolveUserIdAsync(c, user) : null;
            created = await c.Remote.PostAsync("api/v1/account/api-keys", new JsonObject
            {
                ["name"] = name, ["projectIds"] = new JsonArray(projects.Select(p => (JsonNode?)p).ToArray()), ["expiresInDays"] = expires,
                ["scopes"] = new JsonArray(scopes.Select(s => (JsonNode?)s).ToArray()), ["ownerUserId"] = owner,
            });
        }
        else
        {
            if (c.Value("user") is not { } user) throw new CliException("Local mode needs --user <name>: the user the key acts as.");
            if (scopes.Count == 0) throw new CliException("Local mode needs --scope read, write, admin or mcp:write (comma-separated or repeated).");
            if (expires is null && !c.Has("no-expiry")) throw new CliException("Local mode needs --expires-in-days <n> or --no-expiry.");
            var owner = await ResolveUserIdAsync(c, user);
            using var scope = c.CreateScope();
            var key = await scope.ServiceProvider.GetRequiredService<ApiKeyService>().CreateAsync(Admin, name, projects, expires, owner, scopes, default);
            created = JsonSerializer.SerializeToNode(new
            {
                key.Key.Id, key.Key.Name, key.Key.Prefix, key.Secret, key.Key.ExpiresAt, key.Key.ProjectIds, Scopes = ApiKeyScopes.Normalize(key.Key.Scopes),
                key.Key.OwnerUserId,
            }, CliOutput.Web);
        }
        if (c.Json)
        {
            c.PrintNode(created);
            return 0;
        }
        c.Error.WriteLine($"API key '{created?["name"]}' created ({created?["prefix"]}…; scopes {CliOutput.Scalar(created?["scopes"])}; " +
                          $"expires {(created?["expiresAt"] is null ? "never" : CliOutput.Scalar(created?["expiresAt"]))}). The secret is shown only now:");
        c.Line(created?["secret"]?.GetValue<string>() ?? "");
        c.Error.WriteLine("Store it in a secret store; use it as CONTEXTINDEX_API_KEY, the X-Api-Key header or Authorization: Bearer.");
        return 0;
    }

    private static async Task<int> RevokeAsync(CliContext c)
    {
        var reference = c.Argument(0, "key id or prefix");
        if (c.IsRemote)
        {
            var keys = await c.Remote.GetAsync("api/v1/account/api-keys?all=true") as JsonArray ?? [];
            var key = keys.FirstOrDefault(k => Matches(k?["id"]?.GetValue<string>(), k?["prefix"]?.GetValue<string>(), reference))
                      ?? throw new CliException($"No API key '{reference}' among the keys you can see.");
            c.Confirm($"Revoke the API key '{key["name"]}' ({key["prefix"]}…)? Tools that use it stop working at once.");
            await c.Remote.DeleteAsync($"api/v1/account/api-keys/{key["id"]}");
            c.Line($"Revoked {key["prefix"]}….");
            return 0;
        }
        using var scope = c.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ApiKeyService>();
        var local = (await service.ListAsync(Admin, true, default)).FirstOrDefault(k => Matches(k.Id.ToString(), k.Prefix, reference))
                    ?? throw new CliException($"No API key '{reference}'.");
        c.Confirm($"Revoke the API key '{local.Name}' ({local.Prefix}…)? Tools that use it stop working at once.");
        await service.RevokeAsync(Admin, local.Id, default);
        c.Line($"Revoked {local.Prefix}….");
        return 0;
    }

    private static async Task<int> RotateAsync(CliContext c)
    {
        var reference = c.Argument(0, "key id or prefix");
        JsonNode? rotated;
        string name;
        string prefix;
        if (c.IsRemote)
        {
            var keys = await c.Remote.GetAsync("api/v1/account/api-keys?all=true") as JsonArray ?? [];
            var key = keys.FirstOrDefault(k => Matches(k?["id"]?.GetValue<string>(), k?["prefix"]?.GetValue<string>(), reference))
                      ?? throw new CliException($"No API key '{reference}' among the keys you can see.");
            name = key["name"]?.GetValue<string>() ?? "";
            prefix = key["prefix"]?.GetValue<string>() ?? "";
            c.Confirm($"Rotate the API key '{name}' ({prefix}…)? The old key stops working immediately and a new secret is issued in its place.");
            rotated = await c.Remote.PostAsync($"api/v1/account/api-keys/{key["id"]}/rotate");
        }
        else
        {
            using var scope = c.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<ApiKeyService>();
            var local = (await service.ListAsync(Admin, true, default)).FirstOrDefault(k => Matches(k.Id.ToString(), k.Prefix, reference))
                        ?? throw new CliException($"No API key '{reference}'.");
            name = local.Name;
            prefix = local.Prefix;
            c.Confirm($"Rotate the API key '{name}' ({prefix}…)? The old key stops working immediately and a new secret is issued in its place.");
            var key = await service.RotateAsync(Admin, local.Id, allowOtherOwner: true, default);
            rotated = JsonSerializer.SerializeToNode(new
            {
                key.Key.Id, key.Key.Name, key.Key.Prefix, key.Secret, key.Key.ExpiresAt, key.Key.ProjectIds, Scopes = ApiKeyScopes.Normalize(key.Key.Scopes),
                key.Key.OwnerUserId,
            }, CliOutput.Web);
        }
        if (c.Json)
        {
            c.PrintNode(rotated);
            return 0;
        }
        c.Error.WriteLine($"Rotated {prefix}…: API key '{rotated?["name"]}' now has a new secret ({rotated?["prefix"]}…). The secret is shown only now:");
        c.Line(rotated?["secret"]?.GetValue<string>() ?? "");
        c.Error.WriteLine("Store it in a secret store; use it as CONTEXTINDEX_API_KEY, the X-Api-Key header or Authorization: Bearer.");
        return 0;
    }

    private static bool Matches(string? id, string? prefix, string reference) =>
        string.Equals(id, reference, StringComparison.OrdinalIgnoreCase) || string.Equals(prefix, reference.TrimEnd('…', '.'), StringComparison.Ordinal);

    /// <summary>A user's id from an id or a user name (remote: the users API, which needs the admin scope; local: the database).</summary>
    public static async Task<string> ResolveUserIdAsync(CliContext c, string user)
    {
        if (c.IsRemote)
            return (await c.Remote.GetAsync($"api/v1/admin/users/{E(user)}"))?["user"]?["id"]?.GetValue<string>() ?? throw new CliException($"User '{user}' not found.");
        using var scope = c.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var found = await users.FindByIdAsync(user) ?? await users.FindByNameAsync(user) ?? throw new CliException($"User '{user}' not found.");
        return found.Id;
    }
}
