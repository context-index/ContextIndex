// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;

namespace ContextIndex.Core.Knowledge;

/// <summary>
/// Builds normalized, provider-independent entity keys. Keys are lowercase, stable and unique per project:
/// <c>table:sales.orders</c>, <c>column:sales.orders.customerid</c>, <c>type:myapp.orders.orderservice</c>.
/// </summary>
public static class EntityKey
{
    public static string Normalize(string value) =>
        value.Trim().Trim('[', ']', '"', '`').Replace("].[", ".", StringComparison.Ordinal)
            .Replace("\".\"", ".", StringComparison.Ordinal).Replace("`.`", ".", StringComparison.Ordinal)
            .ToLowerInvariant();

    /// <summary>Normalizes a possibly bracketed/quoted multi-part SQL name such as <c>[dbo].[Orders]</c>.</summary>
    public static string SqlName(string name)
    {
        var parts = SplitSqlName(name);
        return string.Join('.', parts.Select(p => p.ToLowerInvariant()));
    }

    public static IReadOnlyList<string> SplitSqlName(string name)
    {
        var parts = new List<string>();
        var current = new StringBuilder();
        char? quote = null;
        foreach (var c in name.Trim())
        {
            if (quote is null && c is '[' or '"' or '`') { quote = c == '[' ? ']' : c; continue; }
            if (quote is not null && c == quote) { quote = null; continue; }
            if (quote is null && c == '.') { parts.Add(current.ToString().Trim()); current.Clear(); continue; }
            current.Append(c);
        }
        parts.Add(current.ToString().Trim());
        return parts.Where(p => p.Length > 0).ToArray();
    }

    public static string For(string kind, string qualifiedName)
    {
        var prefix = EntityKinds.TypeKinds.Contains(kind) ? "type" : kind;
        return prefix + ":" + Normalize(qualifiedName);
    }

    public static string Table(string qualifiedName) => "table:" + SqlName(qualifiedName);
    public static string View(string qualifiedName) => "view:" + SqlName(qualifiedName);
    public static string Column(string tableQualifiedName, string column) => "column:" + SqlName(tableQualifiedName) + "." + SqlName(column);
    public static string Trigger(string qualifiedName) => "trigger:" + SqlName(qualifiedName);
    public static string Index(string tableQualifiedName, string indexName) => "index:" + SqlName(tableQualifiedName) + "." + SqlName(indexName);
    public static string Procedure(string qualifiedName) => "procedure:" + SqlName(qualifiedName);
    public static string SqlFunction(string qualifiedName) => "sql_function:" + SqlName(qualifiedName);
    public static string Type(string qualifiedName) => "type:" + Normalize(qualifiedName);
    public static string Member(string kind, string qualifiedName) => kind + ":" + Normalize(qualifiedName);
    public static string Document(string sourceName, string relativePath) => "document:" + Normalize(sourceName + "/" + relativePath.Replace('\\', '/'));
    public static string Section(string documentKey, int line) => "section:" + DocumentBody(documentKey) + "#l" + line.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The part of a document key after "document:" (tolerates keys without the prefix).</summary>
    public static string DocumentBody(string documentKey) =>
        documentKey.StartsWith("document:", StringComparison.Ordinal) ? documentKey["document:".Length..] : documentKey;
    public static string Application(string projectId) => "application:" + Normalize(projectId);
    public static string Feature(string name) => "feature:" + Normalize(name);
    public static string Endpoint(string httpMethod, string route) => "endpoint:" + httpMethod.Trim().ToLowerInvariant() + " " + NormalizeRoute(route);
    /// <summary>A JSON value of a document by its JSON Pointer (kept exactly: pointers are case-sensitive).</summary>
    public static string JsonValue(string documentKey, string pointer) => "json_value:" + DocumentBody(documentKey) + "#" + pointer;
    /// <summary>An attachment (PDF, Office file, image) by its source folder and path: <c>attachment:docs/slides/roadmap.pptx</c>.</summary>
    public static string Attachment(string sourceName, string relativePath) => "attachment:" + Normalize(sourceName + "/" + relativePath.Replace('\\', '/'));
    /// <summary>A page, slide or sheet of an attachment: <c>attachment_part:docs/guide.pdf#page=3</c>.</summary>
    public static string AttachmentPart(string attachmentKey, string fragment) =>
        "attachment_part:" + (attachmentKey.StartsWith("attachment:", StringComparison.Ordinal) ? attachmentKey["attachment:".Length..] : attachmentKey) + "#" + fragment;
    public static string DiagramNode(string documentKey, string nodeId) => "diagram_node:" + DocumentBody(documentKey) + "#" + Normalize(nodeId);

    /// <summary>
    /// Lowercases a route and strips parameter constraints, defaults, optional and catch-all markers
    /// (<c>{id:int?}</c>, <c>{id=5}</c>, <c>{**path}</c> → <c>{id}</c>/<c>{path}</c>), so code and documentation agree.
    /// </summary>
    public static string NormalizeRoute(string route)
    {
        var r = route.Trim().ToLowerInvariant();
        var sb = new StringBuilder(r.Length);
        for (var i = 0; i < r.Length; i++)
        {
            if (r[i] != '{') { sb.Append(r[i]); continue; }
            var end = r.IndexOf('}', i);
            if (end < 0) { sb.Append(r, i, r.Length - i); break; }
            var name = r[(i + 1)..end].TrimStart('*');
            var cut = name.IndexOfAny([':', '=', '?']);
            if (cut >= 0) name = name[..cut];
            sb.Append('{').Append(name.Trim()).Append('}');
            i = end;
        }
        r = sb.ToString();
        if (!r.StartsWith('/')) r = "/" + r;
        return r.Length > 1 ? r.TrimEnd('/') : r;
    }

    /// <summary>The kind prefix of a key, e.g. "table" for "table:sales.orders".</summary>
    public static string KindPrefix(string key)
    {
        var idx = key.IndexOf(':', StringComparison.Ordinal);
        return idx < 0 ? "" : key[..idx];
    }

    /// <summary>The last name segment (lowercase) used for name-based resolution, e.g. "orders".</summary>
    public static string ShortName(string key)
    {
        var idx = key.IndexOf(':', StringComparison.Ordinal);
        var body = idx < 0 ? key : key[(idx + 1)..];
        var hash = body.IndexOf('#', StringComparison.Ordinal);
        if (hash >= 0) body = body[(hash + 1)..];
        var paren = body.IndexOf('(', StringComparison.Ordinal);
        if (paren >= 0) body = body[..paren];
        var dot = body.LastIndexOf('.');
        return dot < 0 ? body : body[(dot + 1)..];
    }
}
