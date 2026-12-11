// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Sql;

/// <summary>A multi-part SQL object name as written in the script: unquoted parts in their original casing.</summary>
internal sealed class SqlObjectName
{
    public SqlObjectName(IReadOnlyList<string> parts)
    {
        if (parts.Count == 0) throw new ArgumentException("A SQL name needs at least one part.", nameof(parts));
        Parts = parts;
    }

    public IReadOnlyList<string> Parts { get; }

    /// <summary>The object's own name (last part), e.g. <c>Orders</c>.</summary>
    public string BaseName => Parts[^1];

    /// <summary>The schema part when present (never invented), e.g. <c>sales</c>.</summary>
    public string? Schema => Parts.Count >= 2 ? Parts[^2] : null;

    /// <summary>The database part of a three-part name, when present.</summary>
    public string? Database => Parts.Count >= 3 ? Parts[^3] : null;

    /// <summary>Display name without quotes, e.g. <c>sales.Orders</c>.</summary>
    public string Display => string.Join('.', Parts);

    /// <summary>Text for the <see cref="EntityKey"/> helpers: parts that contain a dot are bracket-quoted.</summary>
    public string KeyText => string.Join('.', Parts.Select(QuotePart));

    /// <summary>Lowercase normalized name, e.g. <c>sales.orders</c>.</summary>
    public string Normalized => EntityKey.SqlName(KeyText);

    /// <summary>True for T-SQL temporary tables (<c>#t</c>, <c>##t</c>).</summary>
    public bool IsTemporary => BaseName.StartsWith('#');

    /// <summary>True for table variables (<c>@t</c>).</summary>
    public bool IsVariable => BaseName.StartsWith('@');

    public static SqlObjectName? Create(IEnumerable<string?> parts)
    {
        var list = parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()).ToArray();
        return list.Length == 0 ? null : new SqlObjectName(list);
    }

    public static SqlObjectName Single(string name) => new([name]);

    /// <summary>Quotes a single name part for use inside key text.</summary>
    public static string QuotePart(string part) => part.Contains('.', StringComparison.Ordinal) ? "[" + part + "]" : part;

    public override string ToString() => Display;
}
