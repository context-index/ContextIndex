// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using ContextIndex.Modules.ClientSync;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// <c>contextindex agents ...</c>: the client agent's devices (remote: your own, administrators every user's) and enrollment codes (created
/// locally on the server for a named user, like a password reset: the help desk hands the code to the employee).
/// </summary>
public static class AgentCommands
{
    private static readonly string[] DeviceColumns = ["id", "name", "ownerName", "platform", "agentVersion", "enrolledVia", "lastSeenAt", "revokedAt"];
    private static readonly string[] AreaColumns =
        ["ownerUserId", "ownerName", "projectCount", "sourceCount", "activeDeviceCount", "fileCount", "storedBytes", "quotaBytes", "quotaSource", "quotaGroup", "lastCommitAt", "suspensionReason", "deletionDueAt"];

    public static IEnumerable<CliCommand> All()
    {
        yield return new("agents codes create", "", "Create a one-time enrollment code for a user's client agent (on the server; prints the code once).", CliModes.Local,
        [
            CliOption.Text("user", "user", "The user the agent will upload for (id or user name)."),
            CliOption.Text("purpose", "purpose", "interactive (default: valid for minutes) or installer (valid for days)."),
        ], "POST /api/v1/account/agent/codes", ["agent.code-created"], CreateCodeAsync,
            Details: "Runs on the server (local mode), within the trust boundary of the data directory: the help desk creates a code for a named user and " +
                     "hands it over. Users create their own codes in their account. The client agent policy must be on and allow the user. The code works once.");
        yield return Send("agents codes revoke", "<id>", "Withdraw an unused enrollment code before it expires.", "DELETE /api/v1/account/agent/codes/{id}",
            ["agent.code-revoked"], c => $"api/v1/account/agent/codes/{E(c.Argument(0, "code id"))}");
        yield return new("agents devices list", "", "List client agent devices (yours; --all every user's for administrators).", CliModes.Remote,
        [
            CliOption.Flag("all", "Every user's devices (administrators)."), CliOption.Text("user", "user", "With --all: only this user's devices (id or user name)."),
            CliOption.Flag("revoked", "Also revoked devices."),
        ], "GET /api/v1/account/agent/devices, GET /api/v1/admin/client-agents/devices", [], ListAsync);
        yield return new("agents devices rename", "<id>", "Rename a client agent device.", CliModes.Remote,
            [CliOption.Text("name", "text", "The new name (1-64 characters).")], "PATCH /api/v1/account/agent/devices/{id}", ["agent.device-renamed"], RenameAsync);
        yield return new("agents devices revoke", "<id>", "Revoke a client agent device: its token stops working at once (administrators: any user's device).",
            CliModes.Remote, [], "DELETE /api/v1/account/agent/devices/{id}, DELETE /api/v1/admin/client-agents/devices/{id}", ["agent.device-revoked"], RevokeAsync,
            Confirm: true);
        yield return new("agents policy show", "", "Show the client agent policy (administrators).", CliModes.Remote, [], "GET /api/v1/admin/client-agents/policy", [],
            async c => { c.PrintNode(await c.Remote.GetAsync("api/v1/admin/client-agents/policy")); return 0; });
        yield return new("agents policy set", "", "Change the client agent policy (administrators; options left out keep their value).", CliModes.Remote,
        [
            CliOption.Text("enabled", "true|false", "Switch the client agent on or off."),
            CliOption.Text("allowed-roles", "list", "Roles that may use it, comma-separated (empty: no restriction by role)."),
            CliOption.Text("allowed-groups", "list", "Identity-provider groups that may use it, comma-separated."),
            CliOption.Text("allowed-users", "list", "User ids or user names that may use it, comma-separated."),
            CliOption.Text("quota-mb", "number", "Storage quota per user in MB."),
            CliOption.Text("group-quota-mb", "list", "Storage quotas of identity-provider groups as group=MB, comma-separated; replaces them all (empty: none)."),
            CliOption.Text("max-file-mb", "number", "Largest file the agent uploads, in MB."),
            CliOption.Text("max-devices", "number", "Devices per user."),
            CliOption.Text("max-folders", "number", "Synced folders per user."),
            CliOption.Text("code-minutes", "number", "How long an enrollment code is valid, in minutes."),
            CliOption.Text("secret-scan", "skip|warn|off", "What the agent does with a file that looks like it contains a secret."),
            CliOption.Text("exclusions", "list", "Extra exclusion patterns (.gitignore syntax), comma-separated (empty: none)."),
            CliOption.Text("offboarding-days", "number", "Days a deleted user's personal area is kept before it is deleted (0: at once)."),
            CliOption.Text("stale-device-days", "number", "Days without contact after which the owner and the administrators are told about a device (0: never)."),
            CliOption.Text("quota-warning-percent", "number", "Share of the quota at which the owner is told (50-99; 0: never)."),
            CliOption.Text("file", "path", "A JSON file with the whole policy (as printed by agents policy show --json); the other options change it further."),
        ], "PUT /api/v1/admin/client-agents/policy", ["agent.policy-changed"], SetPolicyAsync);
        yield return new("agents packages list", "", "Show the client agent packages this server offers its users (administrators).", CliModes.Remote, [],
            "GET /api/v1/admin/client-agents/packages", [], ListPackagesAsync);
        yield return new("agents packages fetch", "", "Fetch the client agent packages of the server's version from its release (administrators).", CliModes.Remote,
            [CliOption.Flag("no-wait", "Start the fetch and return; follow it with agents packages list.")],
            "POST /api/v1/admin/client-agents/packages/fetch, GET /api/v1/admin/client-agents/packages", ["agent.packages-fetch-started", "agent.packages-fetched"],
            FetchPackagesAsync,
            Details: "Every package is checked against the release's SHA256SUMS.txt and, when the release publishes it, the owner's signature SHA256SUMS.txt.sig. " +
                     "The server needs HTTPS access to the release host; without it use agents packages import.");
        yield return new("agents packages import", "<file...>", "Import client agent packages into this server (offline sites; administrators).", CliModes.Remote, [],
            "POST /api/v1/admin/client-agents/packages/import", ["agent.packages-imported"], ImportPackagesAsync,
            Details: "Pass the release's SHA256SUMS.txt, SHA256SUMS.txt.sig when it is published, and the contextindex-agent packages of the server's version " +
                     "(or a folder that holds them). All files are verified before any is offered.");
        yield return new("agents packages remove", "", "Remove the client agent packages from this server (users get the links to the release again).", CliModes.Remote, [],
            "DELETE /api/v1/admin/client-agents/packages", ["agent.packages-removed"], async c =>
            {
                c.Confirm("Remove the client agent packages from this server?");
                await c.Remote.DeleteAsync("api/v1/admin/client-agents/packages");
                c.Line("Removed the client agent packages from this server.");
                return 0;
            }, Confirm: true);
        yield return Get("agents areas list", "", "List every user's personal area (administrators; metadata only: counts, bytes, quota, suspension, offboarding).",
            "GET /api/v1/admin/client-agents/areas", _ => "api/v1/admin/client-agents/areas", AreaColumns);
        yield return Get("agents areas show", "<user>", "Show one user's personal area (administrators; metadata only).", "GET /api/v1/admin/client-agents/areas/{user}",
            c => $"api/v1/admin/client-agents/areas/{E(c.Argument(0, "user"))}");
        yield return new("agents areas suspend", "<user>", "Suspend a user's personal area: no sync and no new synced folder until it is resumed (administrators).",
            CliModes.Remote, [], "POST /api/v1/admin/client-agents/areas/{user}/suspend", ["agent.area-suspended"],
            c => AreaActionAsync(c, HttpMethod.Post, "suspend", $"Suspend the personal area of {c.Argument(0, "user")}? Its agents stop syncing until it is resumed.",
                "Suspended the personal area of {0}."), Confirm: true);
        yield return new("agents areas resume", "<user>", "Resume a suspended personal area (administrators).", CliModes.Remote, [],
            "POST /api/v1/admin/client-agents/areas/{user}/resume", ["agent.area-resumed"],
            c => AreaActionAsync(c, HttpMethod.Post, "resume", null, "Resumed the personal area of {0}."));
        yield return new("agents areas delete", "<user>", "Delete a user's personal area now: its personal projects, synced folders and uploaded content (administrators).",
            CliModes.Remote, [], "DELETE /api/v1/admin/client-agents/areas/{user}", ["agent.area-deleted"],
            c => AreaActionAsync(c, HttpMethod.Delete, null, $"Delete the personal area of {c.Argument(0, "user")} with all its personal projects and content? This cannot be undone.",
                "Deleted the personal area of {0}."), Confirm: true);
        yield return new("agents areas quota", "<user>", "Set a user's own storage quota instead of the policy's (administrators).", CliModes.Remote,
        [
            CliOption.Text("mb", "number", "The quota in MB."), CliOption.Flag("policy", "Use the policy's quota per user again."),
        ], "PUT /api/v1/admin/client-agents/areas/{user}/quota", ["agent.area-quota-changed"], SetQuotaAsync);
        yield return new("agents usage show", "", "Show the client agent usage of the last days (yours; --all per user and per team for administrators).",
            CliModes.Remote,
        [
            CliOption.Flag("all", "Every user's and team's usage (administrators)."),
            CliOption.Text("days", "number", "The length of the period in days (default 30, at most the server's usage retention)."),
        ], "GET /api/v1/account/agent/usage, GET /api/v1/admin/client-agents/usage", [], UsageAsync,
            Details: "Numbers only: computers, folders, storage, syncs, uploads and indexing time; never folder names or content. A team is an " +
                     "identity-provider group; a user of several groups counts in each.");
        yield return Get("agents diagnostics device", "<id>", "Diagnostics of a client agent device (administrators): last contact, token, version, folders, sessions, problems.",
            "GET /api/v1/admin/client-agents/diagnostics/devices/{id}", c => $"api/v1/admin/client-agents/diagnostics/devices/{E(c.Argument(0, "device id"))}");
        yield return Get("agents diagnostics user", "<user>", "Diagnostics of a user's personal area and devices (administrators): policy, quota, offboarding, sessions, problems.",
            "GET /api/v1/admin/client-agents/diagnostics/users/{user}", c => $"api/v1/admin/client-agents/diagnostics/users/{E(c.Argument(0, "user"))}");
    }

    private static readonly string[] UsageColumns =
        ["usage.devices", "usage.folders", "usage.files", "usage.storedBytes", "usage.syncs", "usage.failedSyncs", "usage.uploadedBytes", "usage.indexingSeconds", "usage.lastSyncAt"];

    private static async Task<int> UsageAsync(CliContext c)
    {
        var all = c.Has("all");
        var report = await c.Remote.GetAsync(RemoteApi.Query(all ? "api/v1/admin/client-agents/usage" : "api/v1/account/agent/usage", ("days", c.Value("days"))));
        if (c.Json || !all || report is null)
        {
            c.PrintNode(report);
            return 0;
        }
        c.Line($"Last {report["days"]} days");
        c.Line();
        c.Line("Teams");
        CliOutput.Table(c.Out, report["teams"]!.AsArray(), ["team", "users", .. UsageColumns]);
        c.Line();
        c.Line("Users");
        CliOutput.Table(c.Out, report["users"]!.AsArray(), ["name", "userId", "teams", .. UsageColumns]);
        c.Line();
        c.Line("Total");
        c.PrintNode(report["total"]);
        return 0;
    }

    private static readonly string[] PackageColumns = ["fileName", "runtimeIdentifier", "kind", "sizeBytes", "sha256"];

    private static async Task<int> ListPackagesAsync(CliContext c)
    {
        var status = await c.Remote.GetAsync("api/v1/admin/client-agents/packages");
        if (c.Json)
        {
            c.PrintNode(status);
            return 0;
        }
        var mirror = status?["mirror"];
        c.Line(mirror is null
            ? $"No client agent packages on this server (version {status?["serverVersion"]}); users get the links to the release."
            : $"Version {mirror["version"]}, {mirror["source"]} by {mirror["storedBy"]} at {CliOutput.Scalar(mirror["storedAt"])}; owner signature " +
              (mirror["signatureVerified"]?.GetValue<bool>() == true ? "verified." : "not published."));
        if (mirror?["files"] is JsonArray files) c.PrintNode(files, PackageColumns);
        if (status?["fetch"]?["state"]?.GetValue<string>() is "Running" or "running") c.Line("A fetch is running.");
        return 0;
    }

    private static async Task<int> FetchPackagesAsync(CliContext c)
    {
        await c.Remote.PostAsync("api/v1/admin/client-agents/packages/fetch", new JsonObject());
        if (c.Has("no-wait"))
        {
            c.Line("Fetching the client agent packages; follow it with: contextindex agents packages list");
            return 0;
        }
        while (true)
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
            var status = await c.Remote.GetAsync("api/v1/admin/client-agents/packages");
            var fetch = status?["fetch"];
            var state = fetch?["state"]?.ToString();
            if (state is "Running" or "running") continue;
            if (fetch is not null && state is "Failed" or "failed") throw new CliException("Fetching the client agent packages failed: " + fetch["error"]);
            if (c.Json) c.PrintNode(status?["mirror"]);
            else c.Line($"Fetched {(status?["mirror"]?["files"] as JsonArray)?.Count ?? 0} client agent packages of version {status?["mirror"]?["version"]}.");
            return 0;
        }
    }

    private static async Task<int> ImportPackagesAsync(CliContext c)
    {
        var files = new List<string>();
        foreach (var argument in c.Arguments)
        {
            if (Directory.Exists(argument))
                files.AddRange(Directory.GetFiles(argument).Where(f => Path.GetFileName(f) is var n
                    && (n.StartsWith("contextindex-agent-", StringComparison.Ordinal) || n is "SHA256SUMS.txt" or "SHA256SUMS.txt.sig")));
            else if (File.Exists(argument)) files.Add(argument);
            else throw new CliException($"{argument} does not exist.");
        }
        if (files.Count == 0) throw new CliException("Pass SHA256SUMS.txt and the contextindex-agent packages (or a folder that holds them).");
        using var form = new System.Net.Http.MultipartFormDataContent();
        var streams = new List<Stream>();
        try
        {
            foreach (var file in files)
            {
                var stream = File.OpenRead(file);
                streams.Add(stream);
                form.Add(new System.Net.Http.StreamContent(stream), "files", Path.GetFileName(file));
            }
            using var response = await c.Remote.SendRawAsync(HttpMethod.Post, "api/v1/admin/client-agents/packages/import", form);
            var mirror = JsonNode.Parse(await response.Content.ReadAsStringAsync());
            if (c.Json) c.PrintNode(mirror);
            else c.Line($"Imported {(mirror?["files"] as JsonArray)?.Count ?? 0} client agent packages of version {mirror?["version"]}" +
                        (mirror?["signatureVerified"]?.GetValue<bool>() == true ? " (owner signature verified)." : "."));
            return 0;
        }
        finally
        {
            foreach (var stream in streams) await stream.DisposeAsync();
        }
    }

    private static async Task<int> AreaActionAsync(CliContext c, HttpMethod method, string? action, string? confirm, string done)
    {
        var user = c.Argument(0, "user");
        if (confirm is not null) c.Confirm(confirm);
        await c.Remote.SendAsync(method, $"api/v1/admin/client-agents/areas/{E(user)}" + (action is null ? "" : "/" + action), null);
        c.Line(string.Format(System.Globalization.CultureInfo.InvariantCulture, done, user));
        return 0;
    }

    private static async Task<int> SetQuotaAsync(CliContext c)
    {
        var user = c.Argument(0, "user");
        long? bytes;
        if (c.Has("policy"))
        {
            if (c.Has("mb")) throw new CliException("Use either --mb or --policy.");
            bytes = null;
        }
        else
        {
            bytes = long.TryParse(c.Value("mb"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var mb) && mb > 0
                ? mb * ClientAgentPolicy.MiB : throw new CliException("--mb <number> or --policy is required.");
        }
        await c.Remote.PutAsync($"api/v1/admin/client-agents/areas/{E(user)}/quota", new JsonObject { ["quotaBytes"] = bytes });
        c.Line(bytes is { } b ? $"The quota of {user} is {b / ClientAgentPolicy.MiB} MB." : $"{user} has the policy's quota again.");
        return 0;
    }

    private static async Task<int> SetPolicyAsync(CliContext c)
    {
        var policy = c.Value("file") is { } file
            ? JsonNode.Parse(await File.ReadAllTextAsync(file)) as JsonObject ?? throw new CliException($"{file} does not contain a JSON object.")
            : await c.Remote.GetAsync("api/v1/admin/client-agents/policy") as JsonObject ?? new JsonObject();
        if (c.Value("enabled") is { } enabled)
            policy["enabled"] = bool.TryParse(enabled, out var on) ? on : throw new CliException("--enabled must be true or false.");
        static JsonArray List(string value) => new(value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(v => (JsonNode?)v).ToArray());
        if (c.Value("allowed-roles") is { } roles) policy["allowedRoles"] = List(roles);
        if (c.Value("allowed-groups") is { } groups) policy["allowedGroups"] = List(groups);
        if (c.Value("allowed-users") is { } users) policy["allowedUsers"] = List(users);
        long Number(string option) => long.TryParse(c.Value(option), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) && n >= 0
            ? n : throw new CliException($"--{option} must be a whole number.");
        if (c.Has("quota-mb")) policy["quotaBytesPerUser"] = Number("quota-mb") * ClientAgentPolicy.MiB;
        if (c.Value("group-quota-mb") is { } groupQuotas) policy["groupQuotaBytes"] = GroupQuotas(groupQuotas);
        if (c.Has("max-file-mb")) policy["maxFileBytes"] = Number("max-file-mb") * ClientAgentPolicy.MiB;
        if (c.Has("max-devices")) policy["maxDevicesPerUser"] = Number("max-devices");
        if (c.Has("max-folders")) policy["maxSourcesPerUser"] = Number("max-folders");
        if (c.Has("code-minutes")) policy["enrollmentCodeMinutes"] = Number("code-minutes");
        if (c.Value("secret-scan") is { } scan) policy["secretScan"] = scan;
        if (c.Value("exclusions") is { } exclusions) policy["extraExcludePatterns"] = List(exclusions);
        if (c.Has("offboarding-days")) policy["offboardingRetentionDays"] = Number("offboarding-days");
        if (c.Has("stale-device-days")) policy["staleDeviceDays"] = Number("stale-device-days");
        if (c.Has("quota-warning-percent")) policy["quotaWarningPercent"] = Number("quota-warning-percent");
        policy.Remove("changedAt");
        policy.Remove("changedBy");
        var saved = await c.Remote.PutAsync("api/v1/admin/client-agents/policy", policy);
        if (c.Json) c.PrintNode(saved);
        else c.Line($"Saved the client agent policy (client agent {(saved?["enabled"]?.GetValue<bool>() == true ? "on" : "off")}).");
        return 0;
    }

    private static JsonObject GroupQuotas(string value)
    {
        var quotas = new JsonObject();
        foreach (var entry in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // The last '=': a group name may contain one.
            var at = entry.LastIndexOf('=');
            if (at < 1 || !long.TryParse(entry[(at + 1)..].Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var mb)
                || mb > long.MaxValue / ClientAgentPolicy.MiB)
                throw new CliException("--group-quota-mb must be a list of group=MB, comma-separated.");
            quotas[entry[..at].Trim()] = mb * ClientAgentPolicy.MiB;
        }
        return quotas;
    }

    private static async Task<int> CreateCodeAsync(CliContext c)
    {
        if (c.Value("user") is not { } user) throw new CliException("--user <name> is required: the user the agent will upload for.");
        var owner = await AccountCommands.ResolveUserIdAsync(c, user);
        using var scope = c.CreateScope();
        CreatedEnrollmentCode created;
        try
        {
            created = await scope.ServiceProvider.GetRequiredService<AgentDeviceService>().CreateCodeAsync(CliIdentity.Administrator, owner, c.Value("purpose"), null, default);
        }
        catch (ClientAgentException ex)
        {
            throw new CliException(ex.Message);
        }
        var server = scope.ServiceProvider.GetService<Infrastructure.Configuration.ContextIndexOptions>()?.PublicBaseUrl?.TrimEnd('/') is { Length: > 0 } url ? url : "<server address>";
        var response = new JsonObject
        {
            ["id"] = created.Id.ToString(), ["code"] = created.Code, ["purpose"] = created.Purpose, ["ownerUserId"] = created.OwnerUserId,
            ["expiresAt"] = created.ExpiresAt, ["enrollCommand"] = $"contextindex-agent enroll {server} --code {created.Code}",
        };
        if (c.Json)
        {
            c.PrintNode(response);
            return 0;
        }
        c.Error.WriteLine($"Enrollment code for '{user}' ({created.Purpose}; expires {CliOutput.Scalar(response["expiresAt"])}; works once). The code is shown only now:");
        c.Line(created.Code);
        c.Error.WriteLine("On the employee's computer: " + response["enrollCommand"]);
        return 0;
    }

    private static async Task<int> ListAsync(CliContext c)
    {
        JsonNode? devices;
        if (c.Has("all"))
        {
            devices = await c.Remote.GetAsync(RemoteApi.Query("api/v1/admin/client-agents/devices", ("user", c.Value("user")), ("includeRevoked", c.Has("revoked") ? true : null)));
        }
        else
        {
            if (c.Has("user")) throw new CliException("--user needs --all (administrators).");
            devices = await c.Remote.GetAsync(RemoteApi.Query("api/v1/account/agent/devices", ("includeRevoked", c.Has("revoked") ? true : null)));
        }
        c.PrintNode(devices, DeviceColumns);
        return 0;
    }

    private static async Task<int> RenameAsync(CliContext c)
    {
        var id = c.Argument(0, "device id");
        var name = c.Value("name") ?? throw new CliException("--name is required.");
        var renamed = await c.Remote.PatchAsync($"api/v1/account/agent/devices/{E(id)}", new JsonObject { ["name"] = name });
        if (c.Json) c.PrintNode(renamed);
        else c.Line($"Renamed the device to '{renamed?["name"]}'.");
        return 0;
    }

    private static async Task<int> RevokeAsync(CliContext c)
    {
        var id = c.Argument(0, "device id");
        // Your own device through your account; any other device through the administration (administrators).
        var own = await c.Remote.GetAsync("api/v1/account/agent/devices") as JsonArray ?? [];
        var mine = own.FirstOrDefault(d => string.Equals(d?["id"]?.GetValue<string>(), id, StringComparison.OrdinalIgnoreCase));
        c.Confirm(mine is null
            ? $"Revoke the client agent device {id}? Its agent stops syncing at once."
            : $"Revoke your device '{mine["name"]}'? Its agent stops syncing at once.");
        await c.Remote.DeleteAsync(mine is null ? $"api/v1/admin/client-agents/devices/{E(id)}" : $"api/v1/account/agent/devices/{E(id)}");
        c.Line($"Revoked the device {id}.");
        return 0;
    }
}
