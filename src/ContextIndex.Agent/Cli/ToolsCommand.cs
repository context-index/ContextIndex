// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Agent.AiTools;
using ContextIndex.Agent.Protocol;

namespace ContextIndex.Agent.Cli;

/// <summary><c>contextindex-agent tools list|setup|remove [tool]</c>: the MCP entry of the company server in the AI tools of this OS user.</summary>
internal static class ToolsCommand
{
    private const string Metadata = ".well-known/oauth-authorization-server";

    public static async Task<int> RunAsync(AgentContext context)
    {
        var action = context.Argument(0);
        if (action is not ("list" or "setup" or "remove")) throw new AgentException($"tools needs list, setup or remove, not '{action}'.");
        var which = context.Argument(1);
        var tools = AiToolConfig.For(context.Environment);
        var names = string.Join(", ", tools.Select(t => t.Id));
        if (which is not null and not "all" && tools.All(t => t.Id != which))
            throw new AgentException($"Unknown tool '{which}'. Tools: {names}, or all.");
        if (which is null && action != "list") throw new AgentException($"tools {action} needs the tool: {names}, or all.");
        foreach (var (option, only) in new[] { ("auth", "setup"), ("client-id", "setup"), ("replace", "setup"), ("dry-run", "setup remove") })
            if (context.Has(option) && !only.Split(' ').Contains(action))
                throw new AgentException($"--{option} does not work with tools {action}.");
        var auth = context.Get("auth");
        if (auth is not (null or "oauth" or "api-key")) throw new AgentException($"--auth must be oauth or api-key, not '{auth}'.");
        var clientId = context.Get("client-id");
        if (clientId is not null && auth == "api-key") throw new AgentException("--client-id works with OAuth only.");
        if (clientId is not null && (clientId.Length > 100 || !clientId.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or ':' or '-')))
            throw new AgentException("The client ID has letters, digits, '.', '_', ':' and '-' only.");

        var workspace = context.Workspace;
        var serverText = context.Get("server") ?? workspace.EnrolledServer?.ToString() ?? workspace.Settings.Settings.Server;
        var server = serverText is null ? null : AgentHttp.ParseServer(serverText);
        var mcp = server is null ? null : new Uri(server, "mcp");

        var selected = which is null or "all" ? tools : [.. tools.Where(t => t.Id == which)];
        if (action == "list") return List(context, selected, mcp);
        if (mcp is null) throw new AgentException("Which server? Enroll this computer first, or pass --server <url>.");
        if (which == "all") selected = [.. selected.Where(t => t.Detected)];
        if (selected.Count == 0) throw new AgentException($"None of the tools ({names}) was found for this OS user; name one to set it up anyway.");

        var dryRun = context.Has("dry-run");
        var apiKey = false;
        string? note = null;
        if (action == "setup")
            (apiKey, note) = auth switch
            {
                "oauth" => (false, null),
                "api-key" => (true, null),
                _ when clientId is not null => (false, null),
                _ => await ChooseAsync(context, server!),
            };

        var results = new JsonArray();
        var exit = AgentExitCodes.Success;
        var written = false;
        foreach (var tool in selected)
        {
            var result = new JsonObject { ["tool"] = tool.Id, ["file"] = tool.ConfigFile };
            results.Add((JsonNode)result);
            try
            {
                var plan = action == "setup"
                    ? AiToolConfig.PlanSetup(tool, mcp, AiToolConfig.Entry(tool, mcp, apiKey, clientId), context.Has("replace"))
                    : AiToolConfig.PlanRemove(tool, mcp);
                var backup = dryRun ? null : AiToolConfig.Apply(plan);
                var changed = plan.Content is not null;
                written |= changed && !dryRun;
                result["change"] = plan.Change.ToString().ToLowerInvariant();
                result["written"] = changed && !dryRun;
                result["backup"] = backup;
                if (plan.Entry is not null) result["entry"] = plan.Entry.DeepClone();
                if (plan.Change == AiToolChange.Foreign) exit = AgentExitCodes.Negative;
                // For the usage meter: the next handshake with the enrolled server reports it, once per tool.
                else if (action == "setup" && !dryRun && workspace.EnrolledServer == server && workspace.State.GetMeta(AgentMeta.AiTool + tool.Id) is null)
                    workspace.State.SetMeta(AgentMeta.AiTool + tool.Id, "pending");
                if (changed && !dryRun) workspace.Log.Info($"tools {action}: {tool.Id}: {plan.Change.ToString().ToLowerInvariant()} {tool.ConfigFile}.");
                if (!context.Json) Describe(context, tool, plan, dryRun, backup);
            }
            // One broken file must not keep the other tools from being set up.
            catch (Exception ex) when (ex is AgentException or IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                exit = AgentExitCodes.Failed;
                result["error"] = ex.Message;
                context.Error.WriteLine("error: " + ex.Message);
            }
        }
        if (context.Json)
        {
            context.WriteJson(new JsonObject
            {
                ["server"] = mcp.AbsoluteUri, ["auth"] = action == "setup" ? apiKey ? "api-key" : "oauth" : null, ["dryRun"] = dryRun, ["tools"] = results,
            });
            return exit;
        }
        if (note is not null) context.Output.WriteLine(note);
        if (dryRun) context.Output.WriteLine("Dry run: nothing was written.");
        else if (written && action == "setup")
        {
            context.Output.WriteLine(apiKey
                ? $"Next: create a read-only API key in the dashboard (Developers > API access). VS Code asks for it; for Claude Code and Cursor put it in the environment variable {AiToolConfig.ApiKeyVariable} of your user, then restart the tool."
                : "Next: restart the tool and sign in when it asks (Claude Code: /mcp). The access is read-only and yours; no password or key is stored by this command.");
        }
        return exit;
    }

    private static int List(AgentContext context, IReadOnlyList<AiTool> tools, Uri? mcp)
    {
        var results = new JsonArray();
        foreach (var tool in tools)
        {
            string state;
            try
            {
                var entry = AiToolConfig.Current(tool);
                state = entry is null ? tool.Detected ? "not set up" : "not found"
                    : mcp is null || !AiToolConfig.PointsTo(entry, mcp) ? "other contextindex server"
                    : entry.ContainsKey("headers") ? "set up (API key)"
                    : "set up (OAuth)";
            }
            catch (Exception ex) when (ex is AgentException or IOException or UnauthorizedAccessException)
            {
                state = "unreadable";
                context.Error.WriteLine("warning: " + ex.Message);
            }
            results.Add((JsonNode)new JsonObject { ["tool"] = tool.Id, ["state"] = state, ["file"] = tool.ConfigFile });
            if (!context.Json) context.Output.WriteLine($"{tool.Id.PadRight(8)} {state.PadRight(28)} {tool.ConfigFile}");
        }
        if (context.Json) context.WriteJson(new JsonObject { ["server"] = mcp?.AbsoluteUri, ["tools"] = results });
        return AgentExitCodes.Success;
    }

    private static void Describe(AgentContext context, AiTool tool, AiToolPlan plan, bool dryRun, string? backup)
    {
        context.Output.WriteLine($"{tool.Name}: {tool.ConfigFile}");
        context.Output.WriteLine("  " + plan.Change switch
        {
            AiToolChange.Create => dryRun ? "would create the file with the server \"contextindex\":" : "created the file with the server \"contextindex\":",
            AiToolChange.Add => dryRun ? "would add the server \"contextindex\":" : "added the server \"contextindex\":",
            AiToolChange.Update => dryRun ? "would change the server \"contextindex\" to:" : "changed the server \"contextindex\" to:",
            AiToolChange.Remove => dryRun ? "would remove the server \"contextindex\"; everything else stays." : "removed the server \"contextindex\"; everything else stays.",
            AiToolChange.Foreign => plan.Entry is null
                ? "has a server \"contextindex\" that points elsewhere; left unchanged (pass --server <url> to remove that one)."
                : "has a server \"contextindex\" that points elsewhere; left unchanged (--replace overwrites it).",
            _ => "nothing to change.",
        });
        // Only our own entry is printed, never what the file held: that can contain secrets.
        if (plan.Content is not null && plan.Entry is not null)
            foreach (var line in plan.Entry.ToJsonString(new JsonSerializerOptions { WriteIndented = true }).ReplaceLineEndings("\n").Split('\n'))
                context.Output.WriteLine("    " + line);
        if (backup is not null) context.Output.WriteLine($"  The previous file is kept as {backup}");
    }

    /// <summary>OAuth when the server lets the tool register itself (its public discovery document says so), else the API key.</summary>
    private static async Task<(bool ApiKey, string? Note)> ChooseAsync(AgentContext context, Uri server)
    {
        using var http = new HttpClient(AgentHttp.CreateHandler(context.Workspace.Settings.Settings)) { Timeout = TimeSpan.FromSeconds(30) };
        try
        {
            using var response = await http.GetAsync(new Uri(server, Metadata), context.CancellationToken);
            if (response.IsSuccessStatusCode)
            {
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(context.CancellationToken));
                if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("registration_endpoint", out _))
                    return (false, null);
            }
            return (true, "This server does not let applications register for OAuth themselves, so the entries use an API key. " +
                          "With a client ID from your administrator, use --client-id <id>.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || (ex is OperationCanceledException && !context.CancellationToken.IsCancellationRequested))
        {
            throw new AgentException($"{server} could not be asked how to sign in ({ex.Message}). Pass --auth oauth or --auth api-key.", AgentExitCodes.Unreachable, ex);
        }
    }
}
