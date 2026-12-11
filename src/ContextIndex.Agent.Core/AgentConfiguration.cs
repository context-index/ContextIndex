// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ContextIndex.Agent;

/// <summary>The effective settings of the agent (<see cref="AgentConfiguration.Load"/>).</summary>
public sealed record AgentSettings
{
    /// <summary>The server address used by <c>enroll</c> when none is given (installers and MDM set it).</summary>
    public string? Server { get; init; }
    /// <summary>The device name sent at enrollment (default: the computer name).</summary>
    public string? DeviceName { get; init; }
    /// <summary>An explicit proxy (<c>http://host:port</c>); default: the system proxy, <c>HTTPS_PROXY</c>/<c>NO_PROXY</c>.</summary>
    public string? Proxy { get; init; }
    /// <summary>A PEM or DER file with an extra trusted root certificate (TLS-inspecting proxies, a private CA).</summary>
    public string? ExtraRootCertificate { get; init; }
    /// <summary><c>run</c>: seconds without further changes before a folder is synced.</summary>
    public int DebounceSeconds { get; init; } = 10;
    /// <summary><c>run</c>: minutes between full rescans (the safety net behind the file watchers).</summary>
    public int RescanMinutes { get; init; } = 360;
    /// <summary><c>run</c>: minutes between handshakes with the server (heartbeat, token rotation, policy changes).</summary>
    public int HeartbeatMinutes { get; init; } = 15;
    /// <summary>Exclusion patterns added to the server's (the agent can only be stricter).</summary>
    public IReadOnlyList<string> ExtraExcludePatterns { get; init; } = [];
}

/// <summary>A setting of the agent: its JSON name in <c>agent.json</c>, its environment variable and its command-line option.</summary>
/// <param name="Name">The JSON name (dotted for nested objects: <c>tls.extraRootCertificate</c>).</param>
/// <param name="Variable">The environment variable.</param>
/// <param name="Option">The command-line option, or null when the setting has none.</param>
/// <param name="IsList">The setting is a list of texts (environment: separated by ';'); the lists of every source are combined.</param>
public sealed record AgentSettingKey(string Name, string Variable, string? Option, bool IsList = false)
{
    public static readonly AgentSettingKey Server = new("server", "CONTEXTINDEX_AGENT_SERVER", "server");
    public static readonly AgentSettingKey DeviceName = new("deviceName", "CONTEXTINDEX_AGENT_DEVICE_NAME", "device-name");
    public static readonly AgentSettingKey Proxy = new("proxy", "CONTEXTINDEX_AGENT_PROXY", "proxy");
    public static readonly AgentSettingKey ExtraRootCertificate = new("tls.extraRootCertificate", "CONTEXTINDEX_AGENT_EXTRA_ROOT_CERTIFICATE", "extra-root-certificate");
    public static readonly AgentSettingKey DebounceSeconds = new("debounceSeconds", "CONTEXTINDEX_AGENT_DEBOUNCE_SECONDS", null);
    public static readonly AgentSettingKey RescanMinutes = new("rescanMinutes", "CONTEXTINDEX_AGENT_RESCAN_MINUTES", null);
    public static readonly AgentSettingKey HeartbeatMinutes = new("heartbeatMinutes", "CONTEXTINDEX_AGENT_HEARTBEAT_MINUTES", null);
    public static readonly AgentSettingKey ExtraExcludePatterns = new("extraExcludePatterns", "CONTEXTINDEX_AGENT_EXTRA_EXCLUDE", "extra-exclude", IsList: true);

    public static IReadOnlyList<AgentSettingKey> All { get; } =
        [Server, DeviceName, Proxy, ExtraRootCertificate, DebounceSeconds, RescanMinutes, HeartbeatMinutes, ExtraExcludePatterns];

    public static AgentSettingKey? Find(string name) =>
        All.FirstOrDefault(k => string.Equals(k.Name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(k.Option, name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Where the effective value of a setting came from, highest precedence first.</summary>
public static class AgentSettingSources
{
    /// <summary>The Windows policy key (Group Policy, Intune), the macOS managed preferences of an MDM profile or a locked machine configuration (<c>"locked": true</c>).</summary>
    public const string Policy = "policy";
    public const string Option = "option";
    public const string Environment = "environment";
    public const string User = "user";
    public const string Machine = "machine";
    /// <summary>Written by the MSI from its properties (Windows registry, <see cref="AgentRegistrySettings.InstallerKey"/>).</summary>
    public const string Installer = "installer";
    public const string Default = "default";
}

/// <summary>The settings with the source of every value and the problems found while reading them.</summary>
public sealed record EffectiveAgentSettings(AgentSettings Settings, IReadOnlyDictionary<string, string> Sources, IReadOnlyList<string> Problems);

/// <summary>
/// Reads the agent's settings. Precedence, highest first: (1) policy: the Windows policy key (Group Policy, Intune), the macOS managed
/// preferences of an MDM profile (<see cref="AgentManagedPreferences"/>) and a locked machine configuration (<c>"locked": true</c>),
/// (2) command-line options, (3) environment variables <c>CONTEXTINDEX_AGENT_*</c>, (4) the user configuration, (5) the machine
/// configuration (written by installers and MDM), (6) the MSI's properties in the registry, (7) the defaults. List settings
/// (<c>extraExcludePatterns</c>) combine every source. The server's policy always wins
/// for limits, exclusions and secret scanning; agent settings can only make the selection stricter.
/// </summary>
public static class AgentConfiguration
{
    /// <param name="paths">The configuration files.</param>
    /// <param name="options">Values from the command line, by setting name (<see cref="AgentSettingKey.Name"/>); lists separated by ';'.</param>
    /// <param name="environment">Reads environment variables (default: the process environment).</param>
    /// <param name="registry">The registry layers (default: read from the registry when <see cref="AgentPaths.ReadsRegistry"/>, else none).</param>
    /// <param name="managedPreferences">The macOS managed preferences (default: read when <see cref="AgentManagedPreferences.AppliesTo"/>).</param>
    public static EffectiveAgentSettings Load(AgentPaths paths, IReadOnlyDictionary<string, string>? options = null, Func<string, string?>? environment = null,
        AgentRegistryLayers? registry = null, IReadOnlyDictionary<string, string>? managedPreferences = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        environment ??= System.Environment.GetEnvironmentVariable;
        var problems = new List<string>();
        registry ??= paths.ReadsRegistry && OperatingSystem.IsWindows() ? AgentRegistrySettings.Read(problems) : AgentRegistryLayers.Empty;
        managedPreferences ??= AgentManagedPreferences.AppliesTo(paths)
            ? AgentManagedPreferences.Read(System.Environment.UserName, problems)
            : new Dictionary<string, string>();
        var machine = ReadFile(paths.MachineConfigFile, problems, out var locked);
        var user = ReadFile(paths.UserConfigFile, problems, out _);
        var variables = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var key in AgentSettingKey.All)
            if (environment(key.Variable) is { Length: > 0 } value) variables[key.Name] = value;
        // Lowest first; a later layer overrides an earlier one.
        var layers = new List<(string Source, IReadOnlyDictionary<string, string> Values)>
        {
            (AgentSettingSources.Installer, registry.Installer),
            // A locked machine configuration is policy only (below): listed here too, its list values would also count as "machine".
            (AgentSettingSources.Machine, locked ? new Dictionary<string, string>() : machine),
            (AgentSettingSources.User, user),
            (AgentSettingSources.Environment, variables),
            (AgentSettingSources.Option, options ?? new Dictionary<string, string>()),
        };
        if (locked) layers.Add((AgentSettingSources.Policy, machine));
        layers.Add((AgentSettingSources.Policy, managedPreferences));
        layers.Add((AgentSettingSources.Policy, registry.Policy));
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var sources = AgentSettingKey.All.ToDictionary(k => k.Name, _ => AgentSettingSources.Default, StringComparer.Ordinal);
        var lists = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (source, layer) in layers)
        {
            foreach (var key in AgentSettingKey.All)
            {
                if (!layer.TryGetValue(key.Name, out var value)) continue;
                if (key.IsList)
                {
                    var list = lists.TryGetValue(key.Name, out var existing) ? existing : lists[key.Name] = [];
                    foreach (var item in SplitList(value))
                        if (!list.Contains(item, StringComparer.Ordinal)) list.Add(item);
                    sources[key.Name] = sources[key.Name] == AgentSettingSources.Default ? source : sources[key.Name] + "+" + source;
                    continue;
                }
                values[key.Name] = value;
                sources[key.Name] = source;
            }
        }
        var settings = new AgentSettings
        {
            Server = Text(values, AgentSettingKey.Server, problems, ValidateUrl),
            DeviceName = Text(values, AgentSettingKey.DeviceName, problems, v => v.Length is > 0 and <= 64 ? null : "must have 1 to 64 characters"),
            Proxy = Text(values, AgentSettingKey.Proxy, problems, ValidateUrl),
            ExtraRootCertificate = Text(values, AgentSettingKey.ExtraRootCertificate, problems, null),
            DebounceSeconds = Number(values, AgentSettingKey.DebounceSeconds, 1, 3600, 10, problems),
            RescanMinutes = Number(values, AgentSettingKey.RescanMinutes, 5, 10080, 360, problems),
            HeartbeatMinutes = Number(values, AgentSettingKey.HeartbeatMinutes, 1, 1440, 15, problems),
            ExtraExcludePatterns = lists.TryGetValue(AgentSettingKey.ExtraExcludePatterns.Name, out var excludes) ? excludes : [],
        };
        return new EffectiveAgentSettings(settings, sources, problems);
    }

    private static string? Text(Dictionary<string, string> values, AgentSettingKey key, List<string> problems, Func<string, string?>? validate)
    {
        if (!values.TryGetValue(key.Name, out var value)) return null;
        value = value.Trim();
        if (validate?.Invoke(value) is { } problem)
        {
            problems.Add($"{key.Name}: {problem}; the value is ignored.");
            return null;
        }
        return value;
    }

    private static int Number(Dictionary<string, string> values, AgentSettingKey key, int min, int max, int fallback, List<string> problems)
    {
        if (!values.TryGetValue(key.Name, out var value)) return fallback;
        if (int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && number >= min && number <= max) return number;
        problems.Add($"{key.Name}: '{value}' is not a whole number from {min} to {max}; the default {fallback} is used.");
        return fallback;
    }

    private static string? ValidateUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && string.IsNullOrEmpty(uri.UserInfo)
            ? null
            : "must be an http or https address without credentials";

    /// <summary>Splits a list value of the environment or the command line (';' or new lines).</summary>
    public static IEnumerable<string> SplitList(string value) =>
        value.Split([';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The settings of a configuration file as name → text (lists joined with ';'); <paramref name="locked"/> from <c>"locked"</c>.</summary>
    public static IReadOnlyDictionary<string, string> ReadFile(string path, List<string> problems, out bool locked)
    {
        locked = false;
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        JsonObject? root;
        try
        {
            if (!File.Exists(path)) return values;
            root = JsonNode.Parse(File.ReadAllText(path), documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            problems.Add($"{path}: cannot be read ({ex.Message}); it is ignored.");
            return values;
        }
        if (root is null)
        {
            problems.Add($"{path}: is not a JSON object; it is ignored.");
            return values;
        }
        return ReadObject(root, path, problems, out locked);
    }

    /// <summary>The settings of a configuration object (<see cref="ReadFile"/>, <see cref="AgentManagedPreferences"/>); <paramref name="path"/> names it in problems.</summary>
    public static IReadOnlyDictionary<string, string> ReadObject(JsonObject root, string path, List<string> problems, out bool locked)
    {
        ArgumentNullException.ThrowIfNull(root);
        locked = false;
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, node) in Flatten(root, ""))
        {
            if (name == "locked")
            {
                locked = node is JsonValue v && v.TryGetValue<bool>(out var flag) && flag;
                continue;
            }
            var key = AgentSettingKey.All.FirstOrDefault(k => k.Name == name);
            if (key is null)
            {
                problems.Add($"{path}: unknown setting '{name}'.");
                continue;
            }
            switch (node)
            {
                case JsonArray array when key.IsList:
                    values[key.Name] = string.Join(';', array.Select(i => i?.ToString()).Where(i => !string.IsNullOrWhiteSpace(i)));
                    break;
                case JsonValue value when value.GetValueKind() is JsonValueKind.String or JsonValueKind.Number:
                    values[key.Name] = value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : value.ToJsonString();
                    break;
                case null:
                    break;
                default:
                    problems.Add($"{path}: '{name}' has the wrong type; it is ignored.");
                    break;
            }
        }
        return values;
    }

    private static IEnumerable<(string Name, JsonNode? Node)> Flatten(JsonObject node, string prefix)
    {
        foreach (var (name, child) in node)
        {
            var full = prefix.Length == 0 ? name : prefix + "." + name;
            if (child is JsonObject nested)
                foreach (var item in Flatten(nested, full)) yield return item;
            else yield return (full, child);
        }
    }

    /// <summary>
    /// Changes a configuration file: sets (<paramref name="set"/>; a list value replaces the list) and removes (<paramref name="unset"/>)
    /// settings and keeps everything else; <paramref name="locked"/> sets or clears <c>"locked"</c> (machine file only). Written atomically;
    /// the machine file needs an elevated prompt.
    /// </summary>
    public static void Update(string path, IReadOnlyDictionary<AgentSettingKey, string> set, IEnumerable<AgentSettingKey> unset, bool? locked = null)
    {
        JsonObject root;
        try
        {
            root = File.Exists(path)
                ? JsonNode.Parse(File.ReadAllText(path), documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject
                  ?? throw new AgentException($"{path} is not a JSON object; fix or delete it first.")
                : [];
        }
        catch (JsonException ex)
        {
            throw new AgentException($"{path} is not valid JSON ({ex.Message}); fix or delete it first.");
        }
        foreach (var key in unset) Remove(root, key.Name);
        if (locked == true) root["locked"] = true;
        else if (locked == false) root.Remove("locked");
        foreach (var (key, value) in set)
        {
            JsonNode node = key.IsList
                ? new JsonArray([.. SplitList(value).Select(v => (JsonNode)JsonValue.Create(v))])
                : key == AgentSettingKey.DebounceSeconds || key == AgentSettingKey.RescanMinutes || key == AgentSettingKey.HeartbeatMinutes
                    ? JsonValue.Create(int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture))
                    : JsonValue.Create(value);
            Put(root, key.Name, node);
        }
        try
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            Directory.CreateDirectory(directory);
            var temp = path + ".tmp";
            File.WriteAllText(temp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine);
            File.Move(temp, path, overwrite: true);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new AgentException($"Cannot write {path}: {ex.Message} The machine configuration needs an elevated prompt (administrator or root).",
                AgentExitCodes.Failed, ex);
        }
    }

    private static void Put(JsonObject root, string dotted, JsonNode value)
    {
        var parts = dotted.Split('.');
        var current = root;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (current[parts[i]] is not JsonObject child) current[parts[i]] = child = [];
            current = child;
        }
        current[parts[^1]] = value;
    }

    private static void Remove(JsonObject root, string dotted)
    {
        var parts = dotted.Split('.');
        var current = root;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (current[parts[i]] is not JsonObject child) return;
            current = child;
        }
        current.Remove(parts[^1]);
    }

    /// <summary>Checks a value given for a setting (configure, import): null when it is acceptable, else the problem.</summary>
    public static string? Validate(AgentSettingKey key, string value)
    {
        value = value.Trim();
        if (key == AgentSettingKey.Server || key == AgentSettingKey.Proxy) return ValidateUrl(value);
        if (key == AgentSettingKey.DeviceName) return value.Length is > 0 and <= 64 ? null : "must have 1 to 64 characters";
        if (key == AgentSettingKey.ExtraRootCertificate) return File.Exists(value) ? null : "the file does not exist";
        var (min, max) = key == AgentSettingKey.DebounceSeconds ? (1, 3600) : key == AgentSettingKey.RescanMinutes ? (5, 10080)
            : key == AgentSettingKey.HeartbeatMinutes ? (1, 1440) : (0, 0);
        if (max > 0)
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= min && n <= max ? null : $"must be a whole number from {min} to {max}";
        return null;
    }
}
