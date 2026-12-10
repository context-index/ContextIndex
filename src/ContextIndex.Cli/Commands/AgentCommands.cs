// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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
