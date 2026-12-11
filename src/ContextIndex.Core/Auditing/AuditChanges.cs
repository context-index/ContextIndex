// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;

namespace ContextIndex.Core.Auditing;

/// <summary>
/// Describes changes for the audit log ("Name: old → new; …") and masks secrets. Every audited change uses these helpers, so the
/// format and the masking are the same everywhere: values of secret-like names (password, secret, token, API key, private key,
/// credentials) are never written, only whether they were set ("***" or "(none)"), and user info in URLs is removed.
/// </summary>
public static partial class AuditChanges
{
    public const string Masked = "***";
    private const int MaxListItems = 10;
    private const int MaxValueLength = 200;

    /// <summary>"Name: old → new; …" for every changed public read/write property, or null when nothing changed (initial values when <paramref name="before"/> is null).</summary>
    public static string? Describe<T>(T? before, T after, params string[] ignored) where T : class =>
        Describe(before, after, typeof(T), ignored);

    /// <summary>Like <see cref="Describe{T}(T,T,string[])"/> for an explicit type.</summary>
    public static string? Describe(object? before, object after, Type type, params string[] ignored)
    {
        var changes = new List<string>();
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .Where(p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0 && !ignored.Contains(p.Name)).OrderBy(p => p.MetadataToken))
        {
            var newValue = property.GetValue(after);
            if (before is null)
            {
                if (newValue is not null && !(newValue is IList { Count: 0 })) changes.Add($"{property.Name}: {Format(property.Name, newValue)}");
                continue;
            }
            if (Change(property.Name, property.GetValue(before), newValue) is { } change) changes.Add(change);
        }
        return changes.Count == 0 ? null : string.Join("; ", changes);
    }

    /// <summary>"Name: old → new; …" of the named values that differ, or null when none changed.</summary>
    public static string? Describe(params (string Name, object? Before, object? After)[] values)
    {
        var changes = values.Select(v => Change(v.Name, v.Before, v.After)).OfType<string>().ToList();
        return changes.Count == 0 ? null : string.Join("; ", changes);
    }

    /// <summary>"Name: value; …" of the given values (a created item); null values are left out.</summary>
    public static string? Values(params (string Name, object? Value)[] values)
    {
        var parts = values.Where(v => v.Value is not null && !(v.Value is IList { Count: 0 }))
            .Select(v => $"{v.Name}: {Format(v.Name, v.Value)}").ToList();
        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    /// <summary>
    /// "path.to.value: old → new; …" of two JSON documents (nested settings: every changed leaf, arrays as one value), or null when
    /// equal. <paramref name="beforeJson"/> null describes the initial values.
    /// </summary>
    public static string? DescribeJson(string? beforeJson, string afterJson, int maxChanges = 40)
    {
        var before = Flatten(beforeJson);
        var after = Flatten(afterJson);
        var changes = new List<string>();
        foreach (var key in before.Keys.Union(after.Keys, StringComparer.Ordinal))
        {
            var change = Change(key, before.GetValueOrDefault(key), after.GetValueOrDefault(key));
            if (change is not null) changes.Add(change);
        }
        if (changes.Count == 0) return null;
        return string.Join("; ", changes.Take(maxChanges)) + (changes.Count > maxChanges ? $"; (+{changes.Count - maxChanges} more)" : "");
    }

    private static Dictionary<string, string?> Flatten(string? json)
    {
        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(json)) return values;
        using var document = System.Text.Json.JsonDocument.Parse(json);
        Visit(document.RootElement, "");
        return values;

        void Visit(System.Text.Json.JsonElement element, string path)
        {
            switch (element.ValueKind)
            {
                case System.Text.Json.JsonValueKind.Object:
                    foreach (var property in element.EnumerateObject()) Visit(property.Value, path.Length == 0 ? property.Name : path + "." + property.Name);
                    break;
                case System.Text.Json.JsonValueKind.Array:
                    values[path] = "[" + string.Join(", ", element.EnumerateArray().Take(MaxListItems).Select(e =>
                        e.ValueKind == System.Text.Json.JsonValueKind.String ? e.GetString() : e.GetRawText())) + (element.GetArrayLength() > MaxListItems ? ", …" : "") + "]";
                    break;
                case System.Text.Json.JsonValueKind.Null or System.Text.Json.JsonValueKind.Undefined:
                    values[path] = null;
                    break;
                case System.Text.Json.JsonValueKind.String:
                    values[path] = element.GetString();
                    break;
                default:
                    values[path] = element.GetRawText();
                    break;
            }
        }
    }

    /// <summary>One "Name: old → new" (lists: "+added -removed"), or null when equal.</summary>
    public static string? Change(string name, object? before, object? after)
    {
        if (before is IList oldList && after is IList newList)
        {
            var removed = oldList.Cast<object?>().Select(Text).Except(newList.Cast<object?>().Select(Text), StringComparer.Ordinal).ToList();
            var added = newList.Cast<object?>().Select(Text).Except(oldList.Cast<object?>().Select(Text), StringComparer.Ordinal).ToList();
            if (added.Count + removed.Count == 0) return null;
            if (IsSecretName(name)) return $"{name}: changed";
            return $"{name}: {Items("+", added)}{(added.Count > 0 && removed.Count > 0 ? " " : "")}{Items("-", removed)}";
        }
        if (Equals(before, after) || Text(before) == Text(after) && before?.GetType() == after?.GetType()) return null;
        // A changed secret: whether it was set before and after, never the value.
        if (IsSecretName(name) && before is not null && after is not null) return $"{name}: {Masked} → {Masked} (changed)";
        return $"{name}: {Format(name, before)} → {Format(name, after)}";
    }

    /// <summary>The audit text of a value: secret names masked, URLs without user info, long texts shortened.</summary>
    public static string Format(string name, object? value)
    {
        if (value is null || value is string { Length: 0 }) return "(none)";
        if (IsSecretName(name)) return Masked;
        if (value is IList list) return "[" + string.Join(", ", list.Cast<object?>().Take(MaxListItems).Select(Text)) + (list.Count > MaxListItems ? ", …" : "") + "]";
        var text = RedactUrls(Text(value));
        return text.Length <= MaxValueLength ? text : text[..(MaxValueLength - 1)] + "…";
    }

    /// <summary>True for names whose values are secrets (password, secret, token, API key, private key, credentials, connection strings).</summary>
    public static bool IsSecretName(string name) => SecretName().IsMatch(name);

    /// <summary>
    /// The last line of defence before an entry is stored: masks the values of secret-like names in "Name: value" / "name=value" pairs
    /// and user info in URLs, whatever the writer passed.
    /// </summary>
    public static string? MaskDetails(string? details)
    {
        if (string.IsNullOrEmpty(details)) return details;
        var masked = SecretPair().Replace(details, m => m.Groups["name"].Value + m.Groups["sep"].Value + Masked);
        return RedactUrls(masked);
    }

    /// <summary>Removes user info (user:password@) from URLs.</summary>
    public static string RedactUrls(string value) => UserInfo().Replace(value, "://***@");

    private static string Items(string sign, List<string> items) => items.Count == 0 ? ""
        : string.Join(" ", items.Take(MaxListItems).Select(i => sign + i)) + (items.Count > MaxListItems ? $" (+{items.Count - MaxListItems} more)" : "");

    private static string Text(object? value) => value switch
    {
        null => "(none)",
        bool b => b ? "true" : "false",
        DateTimeOffset d => d.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    // Names ending in a secret word (BotToken, SmtpPassword, ClientSecret, ApiKey, PrivateKey, ConnectionString), not "MaxTokens".
    [GeneratedRegex(@"(password|passwd|passphrase|secret|token|api[-_]?key|private[-_]?key|credentials?|connection[-_]?string)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretName();

    [GeneratedRegex(@"(?<name>\b[\w-]*(password|passwd|passphrase|secret|token|api[-_]?key|private[-_]?key|credentials?|connection[-_]?string))(?<sep>\s*[:=]\s*)(?!\*\*\*|\(none\)|changed\b)(?<value>[^;,\s]+(\s*→\s*[^;,\s]+)?)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretPair();

    [GeneratedRegex(@"://[^/@\s]+@", RegexOptions.CultureInvariant)]
    private static partial Regex UserInfo();
}
