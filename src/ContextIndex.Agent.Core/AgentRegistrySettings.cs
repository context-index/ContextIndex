// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace ContextIndex.Agent;

/// <summary>The settings of the Windows registry, by setting name (<see cref="AgentSettingKey.Name"/>; lists joined with ';').</summary>
/// <param name="Policy">Group Policy or Intune (<see cref="AgentRegistrySettings.PolicyKey"/> of HKLM): locked, above everything else.</param>
/// <param name="Installer">Written by the MSI from its properties (<see cref="AgentRegistrySettings.InstallerKey"/>: HKLM for a per-machine,
/// HKCU for a per-user installation; HKCU wins): the lowest source above the defaults.</param>
public sealed record AgentRegistryLayers(IReadOnlyDictionary<string, string> Policy, IReadOnlyDictionary<string, string> Installer)
{
    public static AgentRegistryLayers Empty { get; } = new(new Dictionary<string, string>(), new Dictionary<string, string>());
}

/// <summary>
/// Reads the agent's settings from the Windows registry. Value names are the setting names of <c>agent.json</c> (<c>server</c>,
/// <c>proxy</c>, <c>tls.extraRootCertificate</c>, <c>debounceSeconds</c>, …); texts are REG_SZ or REG_EXPAND_SZ, numbers REG_DWORD or
/// REG_SZ, lists REG_MULTI_SZ, a REG_SZ separated by ';' or the values of a subkey of the setting's name (the list element of the ADMX
/// template, <c>contrib/policies/ContextIndexAgent.admx</c>).
/// </summary>
public static class AgentRegistrySettings
{
    /// <summary>Group Policy and Intune (ADMX ingestion or the settings catalog): <c>HKLM\SOFTWARE\Policies\ContextIndex\Agent</c>.</summary>
    public const string PolicyKey = @"SOFTWARE\Policies\ContextIndex\Agent";

    /// <summary>The MSI's properties (SERVER_URL, DEVICE_NAME): <c>SOFTWARE\ContextIndex\Agent</c> of HKLM or HKCU.</summary>
    public const string InstallerKey = @"SOFTWARE\ContextIndex\Agent";

    /// <summary>The registry layers of this computer and user; problems (unreadable values) are added to <paramref name="problems"/>.</summary>
    [SupportedOSPlatform("windows")]
    public static AgentRegistryLayers Read(List<string> problems)
    {
        var policy = ReadKey(RegistryHive.LocalMachine, PolicyKey, problems);
        var installer = ReadKey(RegistryHive.LocalMachine, InstallerKey, problems);
        foreach (var (name, value) in ReadKey(RegistryHive.CurrentUser, InstallerKey, problems)) installer[name] = value;
        return new AgentRegistryLayers(policy, installer);
    }

    [SupportedOSPlatform("windows")]
    private static Dictionary<string, string> ReadKey(RegistryHive hive, string path, List<string> problems)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            // The 64-bit view: the MSI and Group Policy write there; a 32-bit process would otherwise see WOW6432Node.
            using var root = RegistryKey.OpenBaseKey(hive, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            using var key = root.OpenSubKey(path);
            if (key is null) return values;
            foreach (var setting in AgentSettingKey.All)
            {
                if (Value(key.GetValue(setting.Name, null, RegistryValueOptions.None)) is { } value) values[setting.Name] = value;
                if (!setting.IsList) continue;
                using var list = key.OpenSubKey(setting.Name);
                if (list is null) continue;
                var items = list.GetValueNames().Select(n => Value(list.GetValue(n))).Where(v => !string.IsNullOrWhiteSpace(v)).ToList();
                if (items.Count > 0) values[setting.Name] = string.Join(';', values.TryGetValue(setting.Name, out var direct) ? items.Prepend(direct) : items);
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            problems.Add($@"{(hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU")}\{path}: cannot be read ({ex.Message}); it is ignored.");
        }
        return values;
    }

    private static string? Value(object? value) => value switch
    {
        string text when text.Trim().Length > 0 => text.Trim(),
        string[] lines => lines.Any(l => l.Trim().Length > 0) ? string.Join(';', lines.Select(l => l.Trim()).Where(l => l.Length > 0)) : null,
        int number => number.ToString(CultureInfo.InvariantCulture),
        long number => number.ToString(CultureInfo.InvariantCulture),
        _ => null,
    };
}
