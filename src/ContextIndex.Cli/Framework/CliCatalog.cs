// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Cli.Commands;

namespace ContextIndex.Cli.Framework;

/// <summary>Every command of the command-line tool, in the order of the help and the reference.</summary>
public static class CliCatalog
{
    private static readonly Lazy<IReadOnlyList<CliCommand>> Commands = new(() =>
    {
        var all = new List<CliCommand>();
        // Database infrastructure commands also run locally (InfrastructureCommands): applied after the definitions below.
        all.AddRange(CoreCommands.All());
        all.AddRange(ContextIndex.Cli.Tray.HostTrayCommands.All());
        all.AddRange(ProjectCommands.All());
        all.AddRange(IndexingCommands.All());
        all.AddRange(KnowledgeCommands.All());
        all.AddRange(AccountCommands.All());
        all.AddRange(UserCommands.All());
        all.AddRange(AgentCommands.All());
        all.AddRange(EmbeddingCommands.All());
        all.AddRange(ChatCommands.All());
        all.AddRange(TokenAnalyticsCommands.All());
        all.AddRange(MonitoringCommands.All());
        all.AddRange(SystemCommands.All());
        all.AddRange(PluginLicenseCommands.All());
        all.AddRange(PluginDataCommands.All());
        all.AddRange(PluginPermissionCommands.All());
        all.AddRange(ExtensionPointCommands.All());
        all.AddRange(TopBarCommands.All());
        all.AddRange(UiContributionCommands.All());
        all.AddRange(CloudCommands.All());
        all = InfrastructureCommands.Localize(all).ToList();
        var duplicates = all.GroupBy(c => c.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (duplicates.Count > 0) throw new InvalidOperationException("Duplicate commands: " + string.Join(", ", duplicates));
        return all;
    });

    public static IReadOnlyList<CliCommand> All => Commands.Value;

    /// <summary>The command whose name is the longest prefix of <paramref name="words"/> (at most four words).</summary>
    public static CliCommand? Find(IReadOnlyList<string> words, out int? consumed)
    {
        for (var length = Math.Min(4, words.Count); length >= 1; length--)
        {
            var name = string.Join(' ', words.Take(length));
            if (All.FirstOrDefault(c => c.Name == name) is { } command)
            {
                consumed = length;
                return command;
            }
        }
        consumed = null;
        return null;
    }

    public static IReadOnlyList<CliCommand> Noun(string noun) => All.Where(c => c.Noun == noun).ToList();
}

/// <summary>Builders of commands that call the HTTP API (remote mode) and helpers of their bodies.</summary>
public static class Api
{
    /// <summary>A remote read: GET the path and print the answer.</summary>
    public static CliCommand Get(string name, string arguments, string summary, string api, Func<CliContext, string> path, string[]? columns = null,
        IReadOnlyList<CliOption>? options = null, string? details = null) =>
        new(name, arguments, summary, CliModes.Remote, options ?? [], api, [], async c =>
        {
            c.PrintNode(await c.Remote.GetAsync(path(c)), columns ?? []);
            return 0;
        }, false, details);

    /// <summary>A remote change: the method of <paramref name="api"/> ("POST /api/v1/..."), the body, an optional confirmation question.</summary>
    public static CliCommand Send(string name, string arguments, string summary, string api, string[] audit, Func<CliContext, string> path,
        Func<CliContext, JsonNode?>? body = null, IReadOnlyList<CliOption>? options = null, Func<CliContext, string>? confirm = null, string[]? columns = null,
        string? details = null) =>
        new(name, arguments, summary, CliModes.Remote, options ?? [], api, audit, async c =>
        {
            var content = body?.Invoke(c);
            if (confirm is not null) c.Confirm(confirm(c));
            c.PrintNode(await c.Remote.SendAsync(Method(api), path(c), content), columns ?? []);
            return 0;
        }, confirm is not null, details);

    public static HttpMethod Method(string api) => api.Split(' ')[0] switch
    {
        "GET" => HttpMethod.Get, "POST" => HttpMethod.Post, "PUT" => HttpMethod.Put, "PATCH" => HttpMethod.Patch, "DELETE" => HttpMethod.Delete,
        var other => throw new ArgumentException($"Unknown method '{other}'."),
    };

    /// <summary>An escaped path segment.</summary>
    public static string E(string value) => Uri.EscapeDataString(value);

    /// <summary>A JSON object of the given options that are present (name in JSON, option name, kind).</summary>
    public static JsonObject Body(CliContext c, params (string Property, string Option, OptionKind Kind)[] map)
    {
        var body = new JsonObject();
        foreach (var (property, option, kind) in map)
        {
            if (!c.Has(option)) continue;
            body[property] = kind switch
            {
                OptionKind.Text => c.Value(option),
                OptionKind.Int => c.IntValue(option),
                OptionKind.Bool => c.BoolValue(option),
                OptionKind.Flag => true,
                OptionKind.List => new JsonArray(c.Values(option).SelectMany(v => v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    .Select(v => (JsonNode?)JsonValue.Create(v)).ToArray()),
                _ => throw new ArgumentOutOfRangeException(nameof(map)),
            };
        }
        return body;
    }

    public enum OptionKind { Text, Int, Bool, Flag, List }

    /// <summary>Reads a JSON file (the --file option of the set commands).</summary>
    public static JsonNode ReadJson(string file)
    {
        try { return JsonNode.Parse(File.ReadAllText(file)) ?? throw new CliException($"'{file}' contains no JSON."); }
        catch (JsonException ex) { throw new CliException($"'{file}' is not valid JSON: {ex.Message}"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new CliException($"'{file}' cannot be read: {ex.Message}"); }
    }

    /// <summary>The options of the generic set commands.</summary>
    public static readonly CliOption[] SetOptions =
    [
        CliOption.Text("set", "name=value", "Change one setting: a property path (case-insensitive, dots for nested objects) and a JSON value or text.", repeatable: true),
        CliOption.Text("file", "settings.json", "Replace the settings with the JSON of a file (the format of the show command's --json)."),
    ];

    /// <summary>
    /// Applies <c>--file</c> (replaces) and every <c>--set path=value</c> (changes one property) to <paramref name="current"/>. Values are
    /// JSON when they parse (numbers, true/false, null, arrays, objects), else text. Unknown properties are errors.
    /// </summary>
    public static JsonNode Patch<T>(CliContext c, JsonNode current)
    {
        var result = c.Value("file") is { } file ? ReadJson(file) : current.DeepClone();
        var sets = c.Values("set");
        if (c.Value("file") is null && sets.Count == 0) throw new CliException("Nothing to change: give --set name=value (repeatable) or --file settings.json.");
        foreach (var assignment in sets)
        {
            var eq = assignment.IndexOf('=');
            if (eq <= 0) throw new CliException($"--set needs name=value, not '{assignment}'.");
            var path = assignment[..eq].Trim().Split('.');
            var text = assignment[(eq + 1)..];
            JsonNode? value;
            try { value = JsonNode.Parse(text); }
            catch (JsonException) { value = JsonValue.Create(text); }
            var target = result;
            Type? settingsType = typeof(T);
            for (var i = 0; i < path.Length; i++)
            {
                if (target is not JsonObject obj) throw new CliException($"'{string.Join('.', path[..i])}' is not an object.");
                var contract = settingsType is null ? null : JsonSerializerOptions.Web.GetTypeInfo(settingsType);
                var properties = contract?.Properties.Where(p => p.Set is not null).ToArray() ?? [];
                var property = properties.FirstOrDefault(p => string.Equals(p.Name, path[i], StringComparison.OrdinalIgnoreCase));
                var names = obj.Select(p => p.Key).Concat(properties.Select(p => p.Name)).Distinct(StringComparer.OrdinalIgnoreCase);
                var key = names.FirstOrDefault(k => string.Equals(k, path[i], StringComparison.OrdinalIgnoreCase))
                          ?? throw new CliException($"Unknown setting '{string.Join('.', path[..(i + 1)])}'. Known: {string.Join(", ", names)}.");
                settingsType = property?.PropertyType ?? contract?.ElementType;
                if (i == path.Length - 1) obj[key] = value;
                else target = obj[key] ??= new JsonObject();
            }
        }
        return result;
    }

    /// <summary>The settable names of a settings document (dotted paths of its scalar and list values) with their JSON type and value.</summary>
    public static JsonArray Keys(JsonNode? node, string prefix = "", Type? settingsType = null)
    {
        var keys = new JsonArray();
        if (node is JsonObject obj)
        {
            var properties = settingsType is null ? [] : JsonSerializerOptions.Web.GetTypeInfo(settingsType).Properties.Where(p => p.Set is not null).ToArray();
            foreach (var key in obj.Select(p => p.Key).Union(properties.Select(p => p.Name)))
            {
                var value = obj[key];
                var path = prefix.Length == 0 ? key : prefix + "." + key;
                if (value is JsonObject) foreach (var child in Keys(value, path, properties.FirstOrDefault(p => p.Name == key)?.PropertyType)) keys.Add(child?.DeepClone());
                else keys.Add(new JsonObject
                {
                    ["name"] = path, ["type"] = value?.GetValueKind().ToString().ToLowerInvariant() ?? "null", ["value"] = value?.DeepClone(),
                });
            }
        }
        return keys;
    }

    /// <summary>The changed properties between two JSON documents ("path: old → new"), for the confirmation and the output.</summary>
    public static IReadOnlyList<string> Changes(JsonNode? before, JsonNode? after, string prefix = "")
    {
        var changes = new List<string>();
        if (before is JsonObject a && after is JsonObject b)
        {
            foreach (var key in a.Select(p => p.Key).Union(b.Select(p => p.Key)))
                changes.AddRange(Changes(a[key], b[key], prefix.Length == 0 ? key : prefix + "." + key));
            return changes;
        }
        var left = before?.ToJsonString() ?? "null";
        var right = after?.ToJsonString() ?? "null";
        if (left != right) changes.Add($"{prefix}: {Short(left)} → {Short(right)}");
        return changes;
    }

    private static string Short(string text) => text.Length <= 80 ? text : text[..79] + "…";

    /// <summary>The integer value of a JSON property (0 when missing).</summary>
    public static int Int(JsonNode? node, string property) =>
        node?[property] is JsonValue value && value.TryGetValue<int>(out var number) ? number : 0;

    /// <summary>Writes the body of a download to a file (or standard output without --output) and says where it went.</summary>
    public static async Task<int> DownloadAsync(CliContext c, string path, string? defaultName)
    {
        using var response = await c.Remote.SendRawAsync(HttpMethod.Get, path, null);
        var output = c.Value("output");
        if (output is null && defaultName is null)
        {
            c.Out.Write(await response.Content.ReadAsStringAsync());
            return 0;
        }
        var name = response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"') ?? defaultName!;
        var target = output is null ? Path.GetFullPath(name) : Directory.Exists(output) ? Path.Combine(output, name) : Path.GetFullPath(output);
        await using (var file = File.Create(target)) await response.Content.CopyToAsync(file);
        c.Line($"Saved {new FileInfo(target).Length:N0} bytes to {target}");
        return 0;
    }

    public static readonly CliOption Output = CliOption.Text("output", "file", "Where to save the file (a file or a folder; default: the server's file name in the current folder).");
}
