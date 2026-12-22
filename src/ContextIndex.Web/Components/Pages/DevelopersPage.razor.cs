// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.ComponentModel;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Mcp;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.Localization;
using ModelContextProtocol.Server;

namespace ContextIndex.Web.Components.Pages;

public partial class DevelopersPage
{
    private string toolSearch = "";
    private IReadOnlyList<DeveloperToolInfo> tools = [];
    private IEnumerable<DeveloperToolInfo> FilteredTools => this.tools.Where(t =>
        t.Name.Contains(this.toolSearch, StringComparison.OrdinalIgnoreCase) ||
        this.ToolText(t).Contains(this.toolSearch, StringComparison.CurrentCultureIgnoreCase) ||
        (t.Plugin ?? this.L["ExtensionPointBuiltIn"].Value).Contains(this.toolSearch, StringComparison.CurrentCultureIgnoreCase));

    internal static readonly PageTab[] DeveloperTabs =
    [
        new("local", "LocalStdioTab", "local-client", "tools-title"),
        new("remote", "RemoteHttpTab", "remote-client"),
        new("cli", "Trigger_Cli"),
        new("api", "Trigger_Api", "http-api"),
    ];

    /// <summary>The tools of the MCP server, read from the tool type so the directory always matches what agents see.</summary>
    private static readonly IReadOnlyList<DeveloperToolInfo> BuiltInTools = typeof(KnowledgeTools)
        .GetMethods(BindingFlags.Public | BindingFlags.Instance)
        .Select(m => (Method: m, Tool: m.GetCustomAttribute<McpServerToolAttribute>()))
        .Where(t => t.Tool?.Name is not null)
        .Select(t => new DeveloperToolInfo(t.Tool!.Name!, t.Tool.ReadOnly, t.Method.GetCustomAttribute<DescriptionAttribute>()?.Description))
        .ToList();

    private string localClient = "claude";
    private string remoteClient = "claude";
    private IReadOnlyList<UiOption<string>> localClients = [];
    private IReadOnlyList<UiOption<string>> remoteClients = [];

    /// <summary>The bundled CLI (full path), or null: the commands then use <c>contextindex</c> from the PATH (.NET tool, container wrapper).</summary>
    private string? bundledCli;

    protected override void OnInitialized()
    {
        this.tools = [.. BuiltInTools, .. PluginMcpTools.Catalog(this.Services).Select(t =>
            new DeveloperToolInfo(t.Definition.Name, t.Definition.Effect == ContextIndex.Core.Plugins.McpToolEffect.Read, t.Definition.Description, t.Provider.PluginName))];
        this.bundledCli = (Services.GetService<CliInstallation>() ?? CliInstallation.Current).Bundled;
        this.localClients = [new("claude", "Claude Code"), new("codex", "Codex CLI"), new("json", L["AnyMcpClientJson"]), new("source", L["FromSource"])];
        this.remoteClients = [new("claude", "Claude Code"), new("codex", "Codex CLI"), new("vscode", "VS Code"), new("cursor", "Cursor")];
    }

    private string ToolText(DeveloperToolInfo tool)
    {
        if (tool.Plugin is not null) return tool.Description ?? tool.Name;
        var text = L["Tool_" + tool.Name];
        return text.ResourceNotFound ? tool.Description ?? tool.Name : text.Value;
    }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private string BaseUrl => (string.IsNullOrWhiteSpace(Options.PublicBaseUrl) ? Navigation.BaseUri : Options.PublicBaseUrl).TrimEnd('/');

    private string McpUrl => BaseUrl + "/mcp";

    /// <summary>The base URL of the versioned REST API (every endpoint is below it).</summary>
    private string ApiUrl => BaseUrl + "/api/v1";

    /// <summary>The interactive API reference with the OpenAPI document.</summary>
    private string DocsUrl => BaseUrl + "/api/docs";

    /// <summary>The CLI installed with the web host (next to it, or the release archive's cli/ folder), else <c>contextindex</c> on the PATH.</summary>
    private string CliCommand => this.bundledCli ?? CliLocator.PathCommand;

    /// <summary>"Installing the CLI" on the documentation site in the UI language, or null without a documentation address.</summary>
    private string? CliInstallDocs =>
        DocumentationLinks.ForPage(Options.Documentation.BaseUrl, DocumentationLinks.CliInstallPage, System.Globalization.CultureInfo.CurrentUICulture, Options.Documentation.ResolveVersion());

    private static string Quote(string value) => value.Contains(' ', StringComparison.Ordinal) ? $"\"{value}\"" : value;

    private string ClaudeLocalCommand =>
        $"claude mcp add --transport stdio contextindex --env ContextIndex__DataDirectory={Quote(Paths.DataDirectory)} -- {Quote(CliCommand)} mcp";

    private string LocalConfig => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["mcpServers"] = new Dictionary<string, object>
        {
            ["contextindex"] = new Dictionary<string, object>
            {
                ["command"] = CliCommand,
                ["args"] = new[] { "mcp" },
                ["env"] = new Dictionary<string, string> { ["ContextIndex__DataDirectory"] = Paths.DataDirectory },
            },
        },
    }, Json);

    private string LocalSourceConfig => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["mcpServers"] = new Dictionary<string, object>
        {
            ["contextindex"] = new Dictionary<string, object>
            {
                ["command"] = "dotnet",
                ["args"] = new[] { "run", "--project", "src/ContextIndex.Cli", "--", "mcp" },
                ["env"] = new Dictionary<string, string> { ["ContextIndex__DataDirectory"] = Paths.DataDirectory },
            },
        },
    }, Json);

    /// <summary>
    /// A TOML string for Codex's config.toml: a literal string ('...', no escapes) for values with backslashes such as Windows paths,
    /// otherwise a basic string ("...") with the TOML escapes.
    /// </summary>
    internal static string TomlString(string value)
    {
        if (value.Contains('\\', StringComparison.Ordinal) && !value.Contains('\'', StringComparison.Ordinal) && !value.Any(char.IsControl))
            return $"'{value}'";
        var escaped = new System.Text.StringBuilder(value.Length + 2).Append('"');
        foreach (var c in value)
        {
            escaped.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                _ when char.IsControl(c) => $"\\u{(int)c:X4}",
                _ => c.ToString(),
            });
        }
        return escaped.Append('"').ToString();
    }

    /// <summary>Codex CLI (~/.codex/config.toml), local: the same CLI and data directory as the other local presets.</summary>
    private string CodexLocalCommand =>
        $"codex mcp add contextindex --env ContextIndex__DataDirectory={Quote(Paths.DataDirectory)} -- {Quote(CliCommand)} mcp";

    private string CodexLocalToml =>
        $"[mcp_servers.contextindex]\ncommand = {TomlString(CliCommand)}\nargs = [\"mcp\"]\n\n" +
        $"[mcp_servers.contextindex.env]\nContextIndex__DataDirectory = {TomlString(Paths.DataDirectory)}\n";

    /// <summary>Codex CLI, remote (streamable HTTP): the API key comes from an environment variable and is sent as a bearer token.</summary>
    private const string CodexApiKeyVariable = "CONTEXTINDEX_API_KEY";

    private string CodexRemoteCommand => $"codex mcp add contextindex --url {McpUrl} --bearer-token-env-var {CodexApiKeyVariable}";

    private string CodexRemoteToml =>
        $"[mcp_servers.contextindex]\nurl = {TomlString(McpUrl)}\nbearer_token_env_var = \"{CodexApiKeyVariable}\"\n";

    private string ClaudeRemoteCommand =>
        $"claude mcp add --transport http contextindex {McpUrl} --header \"Authorization: Bearer cix_YOUR_API_KEY\"";

    private string ClaudeRemoteJson => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["mcpServers"] = new Dictionary<string, object>
        {
            ["contextindex"] = new Dictionary<string, object>
            {
                ["type"] = "http",
                ["url"] = McpUrl,
                ["headers"] = new Dictionary<string, string> { ["Authorization"] = "Bearer ${CONTEXTINDEX_API_KEY}" },
            },
        },
    }, Json);

    private string VsCodeConfig => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["inputs"] = new object[]
        {
            new Dictionary<string, object>
            {
                ["type"] = "promptString", ["id"] = "contextindex-api-key", ["description"] = "ContextIndex API key (cix_...)", ["password"] = true,
            },
        },
        ["servers"] = new Dictionary<string, object>
        {
            ["contextindex"] = new Dictionary<string, object>
            {
                ["type"] = "http",
                ["url"] = McpUrl,
                ["headers"] = new Dictionary<string, string> { ["Authorization"] = "Bearer ${input:contextindex-api-key}" },
            },
        },
    }, Json);

    private string CursorConfig => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["mcpServers"] = new Dictionary<string, object>
        {
            ["contextindex"] = new Dictionary<string, object>
            {
                ["url"] = McpUrl,
                ["headers"] = new Dictionary<string, string> { ["Authorization"] = "Bearer cix_YOUR_API_KEY" },
            },
        },
    }, Json);

    private string CurlExample =>
        $"# Search (hybrid, first page)\ncurl -H \"X-Api-Key: cix_YOUR_API_KEY\" \\\n  \"{BaseUrl}/api/v1/search?q=order%20status&mode=hybrid&pageSize=10\"\n\n" +
        $"# Read a document (lines 1-200)\ncurl -H \"X-Api-Key: cix_YOUR_API_KEY\" \\\n  \"{BaseUrl}/api/v1/documents/42?startLine=1&maxLines=200&outline=true\"\n\n" +
        $"# Impact analysis\ncurl -H \"X-Api-Key: cix_YOUR_API_KEY\" \\\n  \"{BaseUrl}/api/v1/graph/impact?key=table:dbo.orders&depth=3\"";

    private string CSharpExample =>
        "using System.Net.Http.Json;\nusing System.Text.Json;\n\n" +
        "using var http = new HttpClient { BaseAddress = new Uri(\"" + BaseUrl + "/\") };\n" +
        "http.DefaultRequestHeaders.Add(\"X-Api-Key\", Environment.GetEnvironmentVariable(\"CONTEXTINDEX_API_KEY\"));\n\n" +
        "var query = Uri.EscapeDataString(\"order status\");\n" +
        "var response = await http.GetFromJsonAsync<JsonElement>($\"api/v1/search?q={query}&mode=hybrid&pageSize=10\");\n" +
        "foreach (var result in response.GetProperty(\"results\").EnumerateArray())\n" +
        "{\n" +
        "    Console.WriteLine($\"{result.GetProperty(\"projectId\")}/{result.GetProperty(\"path\")}:{result.GetProperty(\"startLine\")}\");\n" +
        "    Console.WriteLine(result.GetProperty(\"excerpt\").GetString());\n" +
        "}";
}
