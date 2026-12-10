// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ContextIndex.Agent;

/// <summary>
/// macOS managed preferences of the domain <see cref="Domain"/>: the settings an MDM (Jamf Pro, Intune, Kandji, Mosyle ...) installs with a
/// configuration profile (<c>contrib/mdm/com.contextindex.agent.mobileconfig</c>). macOS writes them to
/// <c>/Library/Managed Preferences/com.contextindex.agent.plist</c> (device profiles) and <c>/Library/Managed Preferences/&lt;user&gt;/…</c>
/// (user profiles; they win over the device's). They use the names of <c>agent.json</c> and are enforced like a locked machine
/// configuration (<see cref="AgentSettingSources.Policy"/>). The files are binary or XML property lists; <c>/usr/bin/plutil</c> converts them
/// to JSON, so the agent needs no property-list parser.
/// </summary>
public static class AgentManagedPreferences
{
    /// <summary>The preference domain (the <c>PayloadType</c> of the profile's settings payload).</summary>
    public const string Domain = "com.contextindex.agent";

    /// <summary>The folder macOS writes managed preferences to.</summary>
    public const string Folder = "/Library/Managed Preferences";

    /// <summary>The files to read, lowest precedence first: the device's, then the user's.</summary>
    public static IReadOnlyList<string> Files(string? userName)
    {
        var files = new List<string> { Path.Combine(Folder, Domain + ".plist") };
        if (!string.IsNullOrEmpty(userName) && userName.IndexOfAny(['/', '\\']) < 0 && userName is not ("." or ".."))
            files.Add(Path.Combine(Folder, userName, Domain + ".plist"));
        return files;
    }

    /// <summary>Whether the managed preferences apply: on macOS with the real machine configuration (not with <see cref="AgentPaths.HomeVariable"/>).</summary>
    public static bool AppliesTo(AgentPaths paths) =>
        OperatingSystem.IsMacOS() && paths.MachineConfigFile.StartsWith("/Library/Application Support/", StringComparison.Ordinal);

    /// <summary>
    /// Reads the managed preferences of this OS user: the settings of every file in <see cref="Files"/> (the user's override the device's);
    /// <paramref name="toJson"/> converts a property list file to JSON text (default: <c>plutil -convert json</c>).
    /// </summary>
    public static IReadOnlyDictionary<string, string> Read(string? userName, List<string> problems, Func<string, string>? toJson = null)
    {
        toJson ??= PlutilToJson;
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Files(userName))
        {
            if (!File.Exists(file)) continue;
            string json;
            try
            {
                json = toJson(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                problems.Add($"{file}: cannot be read ({ex.Message}); it is ignored.");
                continue;
            }
            foreach (var (name, value) in Parse(json, file, problems)) values[name] = value;
        }
        return values;
    }

    /// <summary>The settings of the JSON form of a managed preferences file; the profile's own keys (<c>Payload…</c>) are skipped.</summary>
    public static IReadOnlyDictionary<string, string> Parse(string json, string origin, List<string> problems)
    {
        JsonObject? root;
        try
        {
            root = JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException ex)
        {
            problems.Add($"{origin}: cannot be read ({ex.Message}); it is ignored.");
            return new Dictionary<string, string>();
        }
        if (root is null)
        {
            problems.Add($"{origin}: is not a dictionary; it is ignored.");
            return new Dictionary<string, string>();
        }
        foreach (var name in root.Select(p => p.Key).Where(k => k.StartsWith("Payload", StringComparison.Ordinal) || k == "locked").ToList())
            root.Remove(name);
        // Managed preferences are enforced anyway: "locked" has no meaning here.
        return AgentConfiguration.ReadObject(root, origin, problems, out _);
    }

    private static string PlutilToJson(string file)
    {
        var start = new ProcessStartInfo("/usr/bin/plutil")
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
        };
        foreach (var argument in new[] { "-convert", "json", "-o", "-", "--", file }) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("plutil did not start.");
        var stderr = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(10_000))
        {
            process.Kill();
            throw new InvalidOperationException("plutil did not finish.");
        }
        return process.ExitCode == 0 ? output : throw new InvalidOperationException($"plutil: {stderr.Result.Trim()}");
    }
}
