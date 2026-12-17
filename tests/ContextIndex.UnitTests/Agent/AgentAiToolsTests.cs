// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using ContextIndex.Agent;
using ContextIndex.Agent.AiTools;
using ContextIndex.Agent.Cli;
using ContextIndex.Agent.Protocol;

namespace ContextIndex.UnitTests.Agent;

/// <summary>
/// <c>contextindex-agent tools</c>: merging the MCP entry into the configuration files of the AI tools. Every file lives below a temporary
/// home: the environment of the command is a dictionary, so the real configuration of this computer is never read or written.
/// </summary>
public sealed class AgentAiToolsTests : IDisposable
{
    private const string Server = "https://ci.example.org";
    private const string Mcp = Server + "/mcp";
    private const string Secret = "Bearer cix_do_not_print_this_secret";
    private readonly string home = Path.Combine(Path.GetTempPath(), "ci-agent-tools-" + Guid.NewGuid().ToString("N")[..12]);
    private readonly Dictionary<string, string> variables = new(StringComparer.Ordinal);
    private readonly Discovery discovery = new();

    public AgentAiToolsTests()
    {
        Directory.CreateDirectory(home);
        variables[AgentPaths.HomeVariable] = Path.Combine(home, "agent");
        variables["USERPROFILE"] = variables["HOME"] = home;
        variables["APPDATA"] = Path.Combine(home, "appdata");
        AgentHttp.HandlerFactory = () => discovery;
    }

    public void Dispose()
    {
        AgentHttp.HandlerFactory = null;
        try { Directory.Delete(home, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private AiTool Tool(string id) => AiToolConfig.For(variables.GetValueOrDefault).Single(t => t.Id == id);

    private void Put(string id, string content)
    {
        var path = Tool(id).ConfigFile;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private JsonObject Json(string id) => JsonNode.Parse(File.ReadAllText(Tool(id).ConfigFile))!.AsObject();

    private string[] Backups(string id) =>
        Directory.Exists(Path.GetDirectoryName(Tool(id).ConfigFile))
            ? Directory.GetFiles(Path.GetDirectoryName(Tool(id).ConfigFile)!, "*.contextindex-backup-*")
            : [];

    private async Task<(int Exit, string Output, string Error)> RunAsync(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exit = await AgentApplication.RunAsync(args, output, error, new StringReader(""), inputRedirected: true, environment: variables.GetValueOrDefault,
            cancellationToken: TestContext.Current.CancellationToken);
        return (exit, output.ToString(), error.ToString());
    }

    [Fact]
    public async Task Setup_merges_the_entry_and_keeps_everything_else_with_a_backup()
    {
        const string before = "{\n  \"numStartups\": 12345678901234567890,\n  \"note\": \"Zürich <&>\",\n  \"mcpServers\": {\n    \"other\": {\n      \"url\": \"https://other\",\n" +
                              "      \"headers\": {\n        \"Authorization\": \"" + Secret + "\"\n      }\n    }\n  }\n}\n";
        Put("claude", before);

        var run = await RunAsync("tools", "setup", "claude", "--server", Server, "--auth", "oauth");

        Assert.True(run.Exit == 0, run.Error);
        var text = File.ReadAllText(Tool("claude").ConfigFile);
        Assert.Contains("12345678901234567890", text, StringComparison.Ordinal);
        Assert.Contains("Zürich <&>", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", text, StringComparison.Ordinal);
        var servers = Json("claude")["mcpServers"]!.AsObject();
        Assert.Equal(Secret, servers["other"]!["headers"]!["Authorization"]!.GetValue<string>());
        Assert.True(JsonNode.DeepEquals(servers["contextindex"], new JsonObject { ["type"] = "http", ["url"] = Mcp }));
        Assert.Equal(before, File.ReadAllText(Assert.Single(Backups("claude"))));
        Assert.DoesNotContain("cix_do_not", run.Output + run.Error, StringComparison.Ordinal);

        // Again: nothing to change, nothing written, no second backup.
        var again = await RunAsync("tools", "setup", "claude", "--server", Server, "--auth", "oauth");
        Assert.Equal(0, again.Exit);
        Assert.Contains("nothing to change", again.Output, StringComparison.Ordinal);
        Assert.Single(Backups("claude"));
    }

    [Fact]
    public async Task A_dry_run_shows_the_file_and_the_entry_and_writes_nothing()
    {
        Put("cursor", "{ \"mcpServers\": {} }");

        var run = await RunAsync("tools", "setup", "cursor", "--server", Server, "--auth", "api-key", "--dry-run");

        Assert.Equal(0, run.Exit);
        Assert.Contains(Tool("cursor").ConfigFile, run.Output, StringComparison.Ordinal);
        Assert.Contains("would add", run.Output, StringComparison.Ordinal);
        Assert.Contains("Bearer ${env:CONTEXTINDEX_API_KEY}", run.Output, StringComparison.Ordinal);
        Assert.Equal("{ \"mcpServers\": {} }", File.ReadAllText(Tool("cursor").ConfigFile));
        Assert.Empty(Backups("cursor"));
    }

    [Theory]
    [InlineData("{ \"servers\": { } // a comment\n}")]
    [InlineData("{ \"servers\": {}, }")]
    [InlineData("{ \"servers\": [] }")]
    [InlineData("{ \"servers\": null }")]
    [InlineData("{ \"a\": 1, \"a\": 2 }")]
    [InlineData("[]")]
    [InlineData("{ \"token\": \"cix_do_not_print_this_secret\" ")]
    public async Task A_file_that_cannot_be_merged_is_left_untouched(string content)
    {
        Put("vscode", content);
        foreach (var action in new[] { "setup", "remove" })
        {
            var run = action == "setup"
                ? await RunAsync("tools", action, "vscode", "--server", Server, "--auth", "oauth")
                : await RunAsync("tools", action, "vscode", "--server", Server);

            Assert.Equal(AgentExitCodes.Failed, run.Exit);
            Assert.Contains("left untouched", run.Error, StringComparison.Ordinal);
            Assert.DoesNotContain("cix_do_not", run.Output + run.Error, StringComparison.Ordinal);
        }
        Assert.Equal(content, File.ReadAllText(Tool("vscode").ConfigFile));
        Assert.Empty(Backups("vscode"));
    }

    [Fact]
    public async Task Remove_deletes_only_our_entry_and_our_input()
    {
        Put("vscode", "{ \"inputs\": [ { \"id\": \"mine\", \"type\": \"promptString\" } ], \"servers\": { \"other\": { \"url\": \"https://other\" } }, \"x\": true }");
        Assert.Equal(0, (await RunAsync("tools", "setup", "vscode", "--server", Server, "--auth", "api-key")).Exit);
        Assert.Equal(["mine", "contextindex-api-key"], Json("vscode")["inputs"]!.AsArray().Select(i => i!["id"]!.GetValue<string>()));

        var run = await RunAsync("tools", "remove", "vscode", "--server", Server);

        Assert.True(run.Exit == 0, run.Error);
        var root = Json("vscode");
        Assert.Equal("mine", Assert.Single(root["inputs"]!.AsArray())!["id"]!.GetValue<string>());
        Assert.Equal("other", Assert.Single(root["servers"]!.AsObject()).Key);
        Assert.True(root["x"]!.GetValue<bool>());
        Assert.Equal(2, Backups("vscode").Length);
    }

    [Fact]
    public async Task A_contextindex_server_of_the_user_is_neither_overwritten_nor_removed()
    {
        const string own = "{ \"mcpServers\": { \"contextindex\": { \"command\": \"contextindex\", \"args\": [ \"mcp\" ] } } }";
        Put("claude", own);

        var setup = await RunAsync("tools", "setup", "claude", "--server", Server, "--auth", "oauth");
        var remove = await RunAsync("tools", "remove", "claude", "--server", Server);

        Assert.Equal((AgentExitCodes.Negative, AgentExitCodes.Negative), (setup.Exit, remove.Exit));
        Assert.Equal(own, File.ReadAllText(Tool("claude").ConfigFile));
        Assert.Equal(0, (await RunAsync("tools", "setup", "claude", "--server", Server, "--auth", "oauth", "--replace")).Exit);
        Assert.Equal(Mcp, Json("claude")["mcpServers"]!["contextindex"]!["url"]!.GetValue<string>());
    }

    [Fact]
    public async Task All_sets_up_the_found_tools_only_and_one_broken_file_does_not_stop_the_others()
    {
        Put("claude", "not json");
        Directory.CreateDirectory(Path.GetDirectoryName(Tool("cursor").ConfigFile)!);

        var run = await RunAsync("tools", "setup", "all", "--server", Server, "--auth", "oauth");

        Assert.Equal(AgentExitCodes.Failed, run.Exit);
        Assert.Equal(Mcp, Json("cursor")["mcpServers"]!["contextindex"]!["url"]!.GetValue<string>());
        Assert.False(File.Exists(Tool("vscode").ConfigFile));
        var list = await RunAsync("tools", "list", "--server", Server);
        Assert.Contains("set up (OAuth)", list.Output, StringComparison.Ordinal);
        Assert.Contains("unreadable", list.Output, StringComparison.Ordinal);
        Assert.Contains("not found", list.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "{ \"registration_endpoint\": \"https://ci.example.org/connect/register\" }", false)]
    [InlineData(HttpStatusCode.OK, "{ \"issuer\": \"https://ci.example.org/\" }", true)]
    [InlineData(HttpStatusCode.NotFound, "", true)]
    public async Task Without_auth_the_server_decides_between_oauth_and_the_api_key(HttpStatusCode status, string body, bool apiKey)
    {
        discovery.Answer = () => new HttpResponseMessage(status) { Content = new StringContent(body) };

        var run = await RunAsync("tools", "setup", "claude", "--server", Server);

        Assert.True(run.Exit == 0, run.Error);
        Assert.Equal(Server + "/.well-known/oauth-authorization-server", discovery.Asked);
        Assert.Equal(apiKey, Json("claude")["mcpServers"]!["contextindex"]!["headers"] is not null);
    }

    [Fact]
    public async Task An_unreachable_server_writes_nothing_and_wrong_usage_is_refused()
    {
        discovery.Answer = () => throw new HttpRequestException("no route");
        Assert.Equal(AgentExitCodes.Unreachable, (await RunAsync("tools", "setup", "claude", "--server", Server)).Exit);
        Assert.False(File.Exists(Tool("claude").ConfigFile));

        Assert.Equal(2, (await RunAsync("tools", "setup", "--server", Server)).Exit);
        Assert.Equal(2, (await RunAsync("tools", "setup", "emacs", "--server", Server)).Exit);
        Assert.Equal(2, (await RunAsync("tools", "setup", "claude")).Exit);
        Assert.Equal(2, (await RunAsync("tools", "setup", "claude", "--server", "http://ci.example.org", "--auth", "oauth")).Exit);
        Assert.Equal(2, (await RunAsync("tools", "remove", "claude", "--server", Server, "--replace")).Exit);
        Assert.Equal(2, (await RunAsync("tools", "setup", "claude", "--server", Server, "--auth", "api-key", "--client-id", "x")).Exit);
    }

    [Fact]
    public async Task A_client_id_goes_where_each_tool_reads_it()
    {
        Assert.Equal(0, (await RunAsync("tools", "setup", "claude", "--server", Server, "--client-id", "ci-tools")).Exit);
        Assert.Equal(0, (await RunAsync("tools", "setup", "cursor", "--server", Server, "--client-id", "ci-tools")).Exit);

        Assert.Equal("ci-tools", Json("claude")["mcpServers"]!["contextindex"]!["oauth"]!["clientId"]!.GetValue<string>());
        Assert.Equal("ci-tools", Json("cursor")["mcpServers"]!["contextindex"]!["auth"]!["CLIENT_ID"]!.GetValue<string>());
        Assert.Null(discovery.Asked);
    }

    [Fact]
    public async Task A_set_up_tool_is_reported_to_the_enrolled_server_once()
    {
        using var host = new AgentTestHost();
        foreach (var name in new[] { "USERPROFILE", "HOME", "APPDATA" }) host.Variables[name] = Path.Combine(host.Home, "profile");
        await host.EnrollAndAddAsync();
        async Task RunOkAsync(params string[] args)
        {
            var run = await host.RunAsync(args);
            Assert.True(run.Exit == 0, run.Error);
        }
        // A dry run and another server are not reported.
        await RunOkAsync("tools", "setup", "cursor", "--auth", "oauth", "--dry-run");
        await RunOkAsync("tools", "setup", "vscode", "--auth", "oauth", "--server", Server);
        await RunOkAsync("tools", "setup", "claude", "--auth", "oauth");
        await RunOkAsync("sync");
        await RunOkAsync("tools", "setup", "claude", "--auth", "oauth");
        await RunOkAsync("sync");

        Assert.Equal(["claude"], host.Server.Hellos.SelectMany(h => h.AiToolsSetUp ?? []));
    }

    [Fact]
    public void A_file_changed_since_the_plan_is_not_overwritten_and_crlf_and_bom_survive()
    {
        var tool = Tool("claude");
        Directory.CreateDirectory(home);
        File.WriteAllText(tool.ConfigFile, "{\r\n  \"a\": 1\r\n}\r\n", new UTF8Encoding(true));
        var mcp = new Uri(Mcp);
        var plan = AiToolConfig.PlanSetup(tool, mcp, AiToolConfig.Entry(tool, mcp, false, null), false);
        File.AppendAllText(tool.ConfigFile, " ");

        Assert.Throws<AgentException>(() => AiToolConfig.Apply(plan));
        Assert.Empty(Backups("claude"));
        Assert.Empty(Directory.GetFiles(home, "*.tmp"));

        AiToolConfig.Apply(AiToolConfig.PlanSetup(tool, mcp, AiToolConfig.Entry(tool, mcp, false, null), false));
        var bytes = File.ReadAllBytes(tool.ConfigFile);
        Assert.Equal(Encoding.UTF8.Preamble.ToArray(), bytes[..3]);
        Assert.DoesNotContain("\n", Encoding.UTF8.GetString(bytes).Replace("\r\n", "", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public void The_files_are_where_each_tool_reads_them_on_every_system()
    {
        static string Path3(params string[] parts) => Path.Combine(parts);
        var root = Path.GetFullPath(home);
        var environment = new Dictionary<string, string> { ["HOME"] = root, ["USERPROFILE"] = root, ["APPDATA"] = Path3(root, "Roaming") };
        string[] Files(OSPlatform os) => [.. AiToolConfig.For(environment.GetValueOrDefault, os).Select(t => t.ConfigFile)];

        Assert.Equal([Path3(root, ".claude.json"), Path3(root, "Roaming", "Code", "User", "mcp.json"), Path3(root, ".cursor", "mcp.json")], Files(OSPlatform.Windows));
        Assert.Equal(Path3(root, "Library", "Application Support", "Code", "User", "mcp.json"), Files(OSPlatform.OSX)[1]);
        Assert.Equal(Path3(root, ".config", "Code", "User", "mcp.json"), Files(OSPlatform.Linux)[1]);
        environment["CLAUDE_CONFIG_DIR"] = Path3(root, "claude");
        environment["XDG_CONFIG_HOME"] = Path3(root, "xdg");
        Assert.Equal(Path3(root, "claude", ".claude.json"), Files(OSPlatform.Linux)[0]);
        Assert.Equal(Path3(root, "xdg", "Code", "User", "mcp.json"), Files(OSPlatform.Linux)[1]);
        environment.Remove("HOME");
        Assert.Throws<AgentException>(() => Files(OSPlatform.Linux));
    }

    /// <summary>The server's discovery document; by default the server has none (404).</summary>
    private sealed class Discovery : HttpMessageHandler
    {
        public Func<HttpResponseMessage> Answer { get; set; } = () => new HttpResponseMessage(HttpStatusCode.NotFound);

        public string? Asked { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked = request.RequestUri!.AbsoluteUri;
            return Task.FromResult(Answer());
        }
    }
}
