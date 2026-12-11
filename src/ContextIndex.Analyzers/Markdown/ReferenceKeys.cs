// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Reflection;
using System.Text.RegularExpressions;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Markdown;

/// <summary>
/// Builds target keys for documented references. A value written as <c>kind:name</c> (e.g. <c>table:sales.Orders</c>,
/// <c>service:Billing</c>) becomes a typed key; a bare name becomes a name-only <c>any:</c> reference that the central
/// linker resolves across kinds.
/// </summary>
internal static partial class ReferenceKeys
{
    private static readonly HashSet<string> KnownKinds = BuildKnownKinds();

    private static readonly HashSet<string> HttpMethods = new(StringComparer.OrdinalIgnoreCase)
    { "GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS" };

    [GeneratedRegex(@"^(?<kind>[A-Za-z][A-Za-z_]*)\s*:\s*(?<name>\S.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex KindPrefixRegex();

    [GeneratedRegex(@"^(?<name>.*?\S)\s+\([^()]*\)$", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingAnnotationRegex();

    /// <summary>Name-only reference resolved later by the central linker.</summary>
    public static string Any(string name) => "any:" + EntityKey.Normalize(name);

    /// <summary>Parses a documented reference value. Returns null for empty values.</summary>
    public static string? Parse(string? raw)
    {
        var value = Clean(raw);
        if (value.Length == 0) return null;
        if (TrySplitKind(value, out var kind, out var name)) return ForKind(kind, name);
        var annotation = TrailingAnnotationRegex().Match(value);
        return Any(annotation.Success ? annotation.Groups["name"].Value : value);
    }

    /// <summary>Splits <c>kind:name</c>. Accepts well-known entity kinds (any case) and lowercase plugin kinds.</summary>
    public static bool TrySplitKind(string value, out string kind, out string name)
    {
        kind = "";
        name = "";
        var match = KindPrefixRegex().Match(value);
        if (!match.Success) return false;
        var rawKind = match.Groups["kind"].Value;
        var candidateName = Clean(match.Groups["name"].Value);
        if (candidateName.Length == 0 || candidateName.StartsWith("//", StringComparison.Ordinal)) return false;
        var lower = rawKind.ToLowerInvariant();
        var isPluginKind = rawKind.Length >= 2 && string.Equals(rawKind, lower, StringComparison.Ordinal);
        if (!KnownKinds.Contains(lower) && !isPluginKind) return false;
        kind = lower;
        name = candidateName;
        return true;
    }

    /// <summary>Key for a known kind and name; SQL objects use SQL name normalization.</summary>
    public static string ForKind(string kind, string name)
    {
        switch (kind)
        {
            case "any": return Any(name);
            case EntityKinds.Table: return EntityKey.Table(name);
            case EntityKinds.View: return EntityKey.View(name);
            case EntityKinds.Column: return ColumnKey(name);
            case EntityKinds.Trigger: return EntityKey.Trigger(name);
            case EntityKinds.Procedure or "proc" or "stored_procedure": return EntityKey.Procedure(name);
            case EntityKinds.SqlFunction: return EntityKey.SqlFunction(name);
            case EntityKinds.Application or "app": return EntityKey.Application(name);
            case EntityKinds.Feature: return EntityKey.Feature(name);
            case "component": return EntityKey.For(EntityKinds.Module, name);
            case "type": return EntityKey.Type(name);
            case EntityKinds.Endpoint:
                var parts = name.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                return parts.Length == 2 && HttpMethods.Contains(parts[0]) ? EntityKey.Endpoint(parts[0], parts[1]) : EntityKey.For(kind, name);
            default: return EntityKey.For(kind, name);
        }
    }

    /// <summary>Column key from <c>schema.table.column</c> or <c>table.column</c>.</summary>
    public static string ColumnKey(string qualifiedName)
    {
        var parts = EntityKey.SplitSqlName(qualifiedName);
        return parts.Count >= 2
            ? EntityKey.Column(string.Join('.', parts.Take(parts.Count - 1)), parts[^1])
            : "column:" + EntityKey.SqlName(qualifiedName);
    }

    /// <summary>Trims whitespace, emphasis markers and surrounding quotes/backticks.</summary>
    public static string Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var v = value.Trim().Trim('*', '_').Trim();
        while (v.Length >= 2 && IsQuotePair(v[0], v[^1])) v = v[1..^1].Trim();
        return v;
    }

    private static bool IsQuotePair(char open, char close) => (open, close) switch
    {
        ('`', '`') or ('"', '"') or ('\'', '\'') or ('„', '“') or ('„', '”') or ('“', '”') or ('‚', '‘') or ('«', '»') or ('»', '«') => true,
        _ => false,
    };

    private static HashSet<string> BuildKnownKinds()
    {
        var kinds = typeof(EntityKinds)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToHashSet(StringComparer.Ordinal);
        kinds.UnionWith(["any", "type", "component", "app", "proc", "stored_procedure"]);
        return kinds;
    }
}
