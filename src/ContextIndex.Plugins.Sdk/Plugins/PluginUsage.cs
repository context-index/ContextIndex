// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;

namespace ContextIndex.Core.Plugins;

/// <summary>
/// The usage channel of a plugin (<see cref="IPluginHost.Usage"/>, plugin API 1.6): the plugin's own meters for ContextIndex's anonymous usage
/// statistics. The host records them only while the administrator has usage statistics and their feature usage on, and only for names the
/// manifest declares (<see cref="PluginManifest.UsageMeters"/>); anything else is dropped silently. A meter is a fixed name chosen by the
/// publisher (what the plugin decided or showed, a setting in use), never a value from user data: no paths, names, ids, queries or texts.
/// <para>
/// First-party plugins (ids <c>contextindex.*</c>) appear in the report as <c>feature:plugin.&lt;id without contextindex.&gt;.&lt;name&gt;</c>, for
/// names on ContextIndex's allow-list. Other plugins never appear by name: their meters only add to the totals <c>feature:plugin.third-party.*</c>.
/// Calls never throw and cost a dictionary update; call them from any thread.
/// </para>
/// </summary>
public interface IPluginUsage
{
    /// <summary>
    /// True while the host records meters (usage statistics and their feature usage are on). A plugin may skip work that only prepares a meter
    /// while it is false; it never has to check before <see cref="Count"/> or <see cref="Set"/>.
    /// </summary>
    bool IsEnabled { get; }

    /// <summary>
    /// Adds <paramref name="by"/> (1 to <see cref="PluginUsageMeters.MaxCountPerCall"/>) uses of the declared meter <paramref name="name"/>
    /// (<see cref="PluginUsageMeters.IsValidName"/>). Undeclared or malformed names and other amounts are dropped.
    /// </summary>
    void Count(string name, long by = 1);

    /// <summary>
    /// A daily state: the meter <c>&lt;name&gt;.&lt;classValue&gt;</c> (for example <c>Set("mode", "selected")</c> → <c>mode.selected</c>) is counted once per
    /// UTC day while it is the plugin's current state, so the report's count is the number of days. A new class replaces the current one (both
    /// are counted for the day of the change). The combined name must be declared, for example as <c>mode.*</c>.
    /// </summary>
    void Set(string name, string classValue);
}

/// <summary>The rules of plugin usage meters (plugin API 1.6): name grammar, manifest declarations with wildcards, and the limits.</summary>
public static partial class PluginUsageMeters
{
    /// <summary>The longest meter name (with its class of <see cref="IPluginUsage.Set"/>).</summary>
    public const int MaxNameLength = 64;

    /// <summary>The longest class value of <see cref="IPluginUsage.Set"/>.</summary>
    public const int MaxClassLength = 32;

    /// <summary>The most entries (names and patterns) a manifest's <c>usageMeters</c> may declare.</summary>
    public const int MaxDeclared = 128;

    /// <summary>The most distinct names one plugin records per process (patterns could otherwise produce any number): the per-plugin cap.</summary>
    public const int MaxNamesPerPlugin = 256;

    /// <summary>The largest amount of one <see cref="IPluginUsage.Count"/> call.</summary>
    public const long MaxCountPerCall = 1_000_000;

    /// <summary>The suffix of a pattern: <c>workers.*</c> matches <c>workers.</c> followed by one or more segments (<c>workers.gpu.3-4</c>).</summary>
    public const string WildcardSuffix = ".*";

    /// <summary>A usage channel that records nothing (hosts before plugin API 1.6, tests).</summary>
    public static IPluginUsage Disabled { get; } = new DisabledUsage();

    /// <summary>
    /// A meter name: lower-case letters and digits in segments separated by <c>.</c> or <c>-</c> (<c>licence.valid</c>, <c>workers.gpu.3-4</c>),
    /// at most <see cref="MaxNameLength"/> characters. Nothing else - no upper case, spaces, <c>+</c>, <c>_</c> or <c>/</c> - so a name can never
    /// carry a path, an address or a free text.
    /// </summary>
    public static bool IsValidName(string? name) => name is { Length: > 0 and <= MaxNameLength } && NamePattern().IsMatch(name);

    /// <summary>A class value of <see cref="IPluginUsage.Set"/>: the name grammar, at most <see cref="MaxClassLength"/> characters.</summary>
    public static bool IsValidClass(string? value) => value is { Length: > 0 and <= MaxClassLength } && NamePattern().IsMatch(value);

    /// <summary>A manifest entry: a name, or a name followed by <see cref="WildcardSuffix"/>.</summary>
    public static bool IsValidDeclaration(string? entry) =>
        entry is not null && (entry.EndsWith(WildcardSuffix, StringComparison.Ordinal)
            ? IsValidName(entry[..^WildcardSuffix.Length]) && entry.Length - WildcardSuffix.Length < MaxNameLength - 1
            : IsValidName(entry));

    /// <summary>Whether <paramref name="name"/> is declared: listed exactly, or below a pattern (<c>mode.*</c> declares <c>mode.selected</c>, not <c>mode</c>).</summary>
    public static bool IsDeclared(IReadOnlyList<string>? declarations, string name)
    {
        if (declarations is null || !IsValidName(name)) return false;
        foreach (var entry in declarations)
        {
            if (entry.EndsWith(WildcardSuffix, StringComparison.Ordinal))
            {
                var prefix = entry.AsSpan(0, entry.Length - 1); // "mode."
                if (name.Length > prefix.Length && name.AsSpan().StartsWith(prefix, StringComparison.Ordinal)) return true;
            }
            else if (string.Equals(entry, name, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    /// <summary>The problems of a manifest's <c>usageMeters</c>; empty when valid.</summary>
    public static IReadOnlyList<string> Validate(IReadOnlyList<string> declarations)
    {
        var errors = new List<string>();
        if (declarations.Count > MaxDeclared) errors.Add($"usageMeters declares more than {MaxDeclared} entries.");
        foreach (var entry in declarations.Where(e => !IsValidDeclaration(e)).Take(10))
            errors.Add($"usageMeters entry '{Clip(entry)}' must be a meter name (lower-case letters and digits separated by '.' or '-', at most {MaxNameLength} characters) or a name followed by '.*'.");
        foreach (var duplicate in declarations.Where(IsValidDeclaration).GroupBy(e => e, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).Take(10))
            errors.Add($"usageMeters lists '{duplicate}' more than once.");
        return errors;
    }

    private static string Clip(string? value) => value is null ? "null" : value.Length > 70 ? value[..70] : value;

    [GeneratedRegex("^[a-z0-9]+([.-][a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    private sealed class DisabledUsage : IPluginUsage
    {
        public bool IsEnabled => false;
        public void Count(string name, long by = 1) { }
        public void Set(string name, string classValue) { }
    }
}
