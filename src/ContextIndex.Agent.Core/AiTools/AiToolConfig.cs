// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ContextIndex.Agent.AiTools;

/// <summary>An AI tool of this OS user whose user-wide MCP configuration the agent can write.</summary>
/// <param name="Id">The name on the command line (<c>claude</c>, <c>vscode</c>, <c>cursor</c>).</param>
/// <param name="ServersKey">The object of the file that holds the servers.</param>
/// <param name="Detected">Whether the tool has left files of its own for this OS user.</param>
public sealed record AiTool(string Id, string Name, string ConfigFile, string ServersKey, bool Detected);

/// <summary>What an entry would do to a configuration file.</summary>
public enum AiToolChange
{
    /// <summary>Nothing to do: the file already says what was asked for.</summary>
    None,
    /// <summary>The file does not exist and is created.</summary>
    Create,
    /// <summary>Our entry is added to an existing file.</summary>
    Add,
    /// <summary>Our entry is changed.</summary>
    Update,
    /// <summary>Our entry is removed.</summary>
    Remove,
    /// <summary>A server with our name that points somewhere else: left alone.</summary>
    Foreign,
}

/// <summary>
/// A planned change: <see cref="Content"/> is the whole new file (null when nothing is written), <see cref="Original"/> the bytes it was
/// computed from (null when the file did not exist).
/// </summary>
public sealed record AiToolPlan(AiTool Tool, AiToolChange Change, JsonObject? Entry, byte[]? Original, byte[]? Content);

/// <summary>
/// The MCP entry of ContextIndex in the configuration files of Claude Code, VS Code and Cursor. A file is merged, never rebuilt: other servers
/// and unknown settings stay; a file that is not plain JSON is left untouched; writes are atomic and keep a backup. No secret is ever written:
/// the tool signs in with OAuth by itself, or the entry names where the tool reads the API key from.
/// </summary>
public static class AiToolConfig
{
    public const string EntryName = "contextindex";

    /// <summary>The names of the tools on the command line.</summary>
    public static readonly IReadOnlyList<string> Ids = ["claude", "vscode", "cursor"];

    /// <summary>The environment variable Claude Code and Cursor read the API key from.</summary>
    public const string ApiKeyVariable = "CONTEXTINDEX_API_KEY";

    /// <summary>The input VS Code asks the API key with (and keeps in its secret storage).</summary>
    public const string VsCodeInputId = "contextindex-api-key";

    private const string VsCodeInputReference = "${input:" + VsCodeInputId + "}";

    /// <summary>
    /// The tools and their user-wide files (Claude Code: <c>.claude.json</c> in the home or <c>CLAUDE_CONFIG_DIR</c>; VS Code: <c>mcp.json</c>
    /// of the default profile; Cursor: <c>~/.cursor/mcp.json</c>). The home directory comes from <paramref name="environment"/> only, so a
    /// test can never reach the real files.
    /// </summary>
    public static IReadOnlyList<AiTool> For(Func<string, string?> environment, OSPlatform? platform = null)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var os = platform ?? (OperatingSystem.IsWindows() ? OSPlatform.Windows : OperatingSystem.IsMacOS() ? OSPlatform.OSX : OSPlatform.Linux);
        string Required(string name) => environment(name) is { Length: > 0 } value && Path.IsPathRooted(value)
            ? value
            : throw new AgentException($"The environment variable {name} is not set; the configuration files of the AI tools cannot be found.");
        var home = Required(os == OSPlatform.Windows ? "USERPROFILE" : "HOME");

        var claudeDirectory = environment("CLAUDE_CONFIG_DIR") is { Length: > 0 } custom && Path.IsPathRooted(custom) ? custom : null;
        var claude = Path.Combine(claudeDirectory ?? home, ".claude.json");
        var userData = os == OSPlatform.Windows ? Required("APPDATA")
            : os == OSPlatform.OSX ? Path.Combine(home, "Library", "Application Support")
            : environment("XDG_CONFIG_HOME") is { Length: > 0 } xdg && Path.IsPathRooted(xdg) ? xdg
            : Path.Combine(home, ".config");
        var vsCodeUser = Path.Combine(userData, "Code", "User");
        var cursorDirectory = Path.Combine(home, ".cursor");
        return
        [
            new("claude", "Claude Code", claude, "mcpServers", File.Exists(claude) || Directory.Exists(claudeDirectory ?? Path.Combine(home, ".claude"))),
            new("vscode", "VS Code", Path.Combine(vsCodeUser, "mcp.json"), "servers", Directory.Exists(vsCodeUser)),
            new("cursor", "Cursor", Path.Combine(cursorDirectory, "mcp.json"), "mcpServers", Directory.Exists(cursorDirectory)),
        ];
    }

    /// <summary>
    /// The entry of <paramref name="tool"/>. Without <paramref name="apiKey"/> it only names the server (with <paramref name="clientId"/> when
    /// the server does not let applications register themselves) and the tool signs the user in with OAuth.
    /// </summary>
    public static JsonObject Entry(AiTool tool, Uri mcp, bool apiKey, string? clientId)
    {
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(mcp);
        var entry = new JsonObject();
        if (tool.Id != "cursor") entry["type"] = "http";
        entry["url"] = mcp.AbsoluteUri;
        if (apiKey)
        {
            var reference = tool.Id switch
            {
                "claude" => "${" + ApiKeyVariable + "}",
                "cursor" => "${env:" + ApiKeyVariable + "}",
                _ => VsCodeInputReference,
            };
            entry["headers"] = new JsonObject { ["Authorization"] = "Bearer " + reference };
        }
        else if (clientId is not null)
        {
            if (tool.Id == "cursor") entry["auth"] = new JsonObject { ["CLIENT_ID"] = clientId };
            else entry["oauth"] = new JsonObject { ["clientId"] = clientId };
        }
        return entry;
    }

    /// <summary>The <c>contextindex</c> entry of the tool's file, or null when the file or the entry does not exist.</summary>
    public static JsonObject? Current(AiTool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);
        var (root, _) = Read(tool);
        return Servers(tool, root)?[EntryName] as JsonObject;
    }

    /// <summary>Whether an entry points to <paramref name="mcp"/>: only such an entry is ours to change or remove.</summary>
    public static bool PointsTo(JsonNode? entry, Uri mcp) =>
        entry is JsonObject o && o["url"] is JsonValue value && value.TryGetValue<string>(out var text)
        && Uri.TryCreate(text, UriKind.Absolute, out var url)
        && Uri.Compare(url, mcp, UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.Unescaped, StringComparison.Ordinal) == 0;

    /// <summary>Plans adding or updating our entry; a foreign <c>contextindex</c> server is replaced only with <paramref name="replace"/>.</summary>
    public static AiToolPlan PlanSetup(AiTool tool, Uri mcp, JsonObject entry, bool replace)
    {
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(entry);
        var (root, original) = Read(tool);
        var servers = Servers(tool, root);
        var existed = servers is not null && servers.ContainsKey(EntryName);
        var current = existed ? servers![EntryName] : null;
        if (existed && !replace && !PointsTo(current, mcp)) return new(tool, AiToolChange.Foreign, entry, original, null);
        var before = root.ToJsonString();
        if (servers is null) root[tool.ServersKey] = servers = new JsonObject();
        var wanted = (JsonObject)entry.DeepClone();
        // Settings the user or the tool added to our entry (timeouts, disabled, ...) stay.
        if (current is JsonObject old && PointsTo(old, mcp))
            foreach (var (name, value) in old)
                if (name is not ("type" or "url" or "headers" or "oauth" or "auth"))
                    wanted[name] = value?.DeepClone();
        if (!JsonNode.DeepEquals(current, wanted)) servers[EntryName] = wanted;
        if (tool.Id == "vscode") SetVsCodeInput(tool, root, wanted.ToJsonString().Contains(VsCodeInputReference, StringComparison.Ordinal));
        if (root.ToJsonString() == before) return new(tool, AiToolChange.None, entry, original, null);
        var change = original is null ? AiToolChange.Create : existed ? AiToolChange.Update : AiToolChange.Add;
        return new(tool, change, entry, original, Serialize(root, original));
    }

    /// <summary>Plans removing our entry, and nothing else.</summary>
    public static AiToolPlan PlanRemove(AiTool tool, Uri mcp)
    {
        ArgumentNullException.ThrowIfNull(tool);
        var (root, original) = Read(tool);
        var servers = Servers(tool, root);
        if (servers is null || !servers.ContainsKey(EntryName)) return new(tool, AiToolChange.None, null, original, null);
        if (!PointsTo(servers[EntryName], mcp)) return new(tool, AiToolChange.Foreign, null, original, null);
        servers.Remove(EntryName);
        if (tool.Id == "vscode") SetVsCodeInput(tool, root, false);
        return new(tool, AiToolChange.Remove, null, original, Serialize(root, original));
    }

    /// <summary>
    /// Writes a plan atomically and returns the backup of the previous file (null when there was none). Fails without writing when the file
    /// changed since it was read.
    /// </summary>
    public static string? Apply(AiToolPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Content is null) return null;
        var path = plan.Tool.ConfigFile;
        // A linked file (dotfiles) is written where it points, so the link survives.
        if (File.Exists(path)) path = File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path;
        else Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".contextindex-" + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = File.Exists(path) ? File.GetUnixFileMode(path) : UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var stream = new FileStream(temp, options))
            {
                stream.Write(plan.Content);
                stream.Flush(flushToDisk: true);
            }
            // Claude Code rewrites its file while it runs: never write over a change made since the plan.
            if (File.Exists(path) != (plan.Original is not null) || (plan.Original is not null && !File.ReadAllBytes(path).AsSpan().SequenceEqual(plan.Original)))
                throw new AgentException($"{path} changed while it was being updated; nothing was written. Close {plan.Tool.Name} and run the command again.");
            if (plan.Original is null)
            {
                File.Move(temp, path);
                return null;
            }
            // Two writes in the same millisecond (a fast machine) must not share a backup name: File.Replace would overwrite the older
            // backup, and with it the user's original file.
            var stamp = path + ".contextindex-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            var backup = stamp;
            for (var n = 2; File.Exists(backup); n++) backup = stamp + "-" + n.ToString(CultureInfo.InvariantCulture);
            File.Replace(temp, path, backup);
            return backup;
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static (JsonObject Root, byte[]? Original) Read(AiTool tool)
    {
        var path = tool.ConfigFile;
        if (!File.Exists(path))
        {
            if (Directory.Exists(path)) throw Unusable(tool, "it is a directory");
            return (new JsonObject(), null);
        }
        var bytes = File.ReadAllBytes(path);
        try
        {
            var text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('\uFEFF');
            if (string.IsNullOrWhiteSpace(text)) return (new JsonObject(), bytes);
            // Strict: comments and trailing commas would be lost by rewriting, so such a file is not touched.
            var root = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }) as JsonObject
                       ?? throw Unusable(tool, "its content is not a JSON object");
            return (root, bytes);
        }
        catch (JsonException ex)
        {
            // Only the line: the parser's message can quote the file, and the file can hold secrets.
            throw Unusable(tool, "it is not plain JSON (comments, trailing commas or a syntax error)" +
                                 (ex.LineNumber is { } line ? $" near line {line + 1}" : ""));
        }
        catch (DecoderFallbackException)
        {
            throw Unusable(tool, "it is not UTF-8 text");
        }
    }

    private static AgentException Unusable(AiTool tool, string why) =>
        new($"{tool.ConfigFile} was left untouched: {why}. Fix the file, or add the server to {tool.Name} by hand.");

    private static JsonObject? Servers(AiTool tool, JsonObject root) => root[tool.ServersKey] switch
    {
        null when !root.ContainsKey(tool.ServersKey) => null,
        JsonObject servers => servers,
        _ => throw Unusable(tool, $"\"{tool.ServersKey}\" is not an object"),
    };

    /// <summary>Adds or removes our input of VS Code; other inputs stay, and ours stays while another server still refers to it.</summary>
    private static void SetVsCodeInput(AiTool tool, JsonObject root, bool wanted)
    {
        if (root.ContainsKey("inputs") && root["inputs"] is not JsonArray)
        {
            if (wanted) throw Unusable(tool, "\"inputs\" is not an array");
            return;
        }
        var inputs = root["inputs"] as JsonArray;
        var ours = inputs?.FirstOrDefault(i => i is JsonObject o && o["id"] is JsonValue v && v.TryGetValue<string>(out var id) && id == VsCodeInputId);
        if (wanted)
        {
            if (ours is not null) return;
            if (inputs is null) root["inputs"] = inputs = new JsonArray();
            inputs.Add((JsonNode)new JsonObject
            {
                ["type"] = "promptString", ["id"] = VsCodeInputId, ["description"] = "ContextIndex API key (cix_...)", ["password"] = true,
            });
            return;
        }
        if (ours is null || root[tool.ServersKey]!.ToJsonString().Contains(VsCodeInputReference, StringComparison.Ordinal)) return;
        inputs!.Remove(ours);
        if (inputs.Count == 0) root.Remove("inputs");
    }

    private static byte[] Serialize(JsonObject root, byte[]? original)
    {
        var crlf = original is null ? OperatingSystem.IsWindows() : original.AsSpan().IndexOf("\r\n"u8) >= 0;
        var newLine = crlf ? "\r\n" : "\n";
        var text = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, NewLine = newLine, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        if (original is null || original.AsSpan().EndsWith("\n"u8)) text += newLine;
        var bom = original is not null && original.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        return bom ? [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(text)] : Encoding.UTF8.GetBytes(text);
    }
}
