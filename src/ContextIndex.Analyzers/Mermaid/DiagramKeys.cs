// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Mermaid;

/// <summary>
/// Key helpers for diagram-related entities. They mirror <see cref="EntityKey"/> but tolerate document keys that lack
/// the <c>document:</c> prefix, so a malformed context never makes a parser throw.
/// </summary>
internal static class DiagramKeys
{
    private const string DocumentPrefix = "document:";

    /// <summary>The document key without its <c>document:</c> prefix.</summary>
    public static string DocumentBody(string documentKey) =>
        documentKey.StartsWith(DocumentPrefix, StringComparison.Ordinal) ? documentKey[DocumentPrefix.Length..] : documentKey;

    /// <summary><c>diagram:{documentBody}#l{line}</c>.</summary>
    public static string Diagram(string documentKey, int line) =>
        "diagram:" + DocumentBody(documentKey) + "#l" + line.ToString(CultureInfo.InvariantCulture);

    /// <summary>Same as <see cref="EntityKey.DiagramNode"/>.</summary>
    public static string Node(string documentKey, string nodeId) =>
        documentKey.StartsWith(DocumentPrefix, StringComparison.Ordinal)
            ? EntityKey.DiagramNode(documentKey, nodeId)
            : "diagram_node:" + documentKey + "#" + EntityKey.Normalize(nodeId);

    /// <summary>Same as <see cref="EntityKey.Section"/>.</summary>
    public static string Section(string documentKey, int line) =>
        documentKey.StartsWith(DocumentPrefix, StringComparison.Ordinal)
            ? EntityKey.Section(documentKey, line)
            : "section:" + documentKey + "#l" + line.ToString(CultureInfo.InvariantCulture);

    /// <summary>Name-only reference resolved later by the central linker: <c>any:{normalized name}</c>.</summary>
    public static string AnyName(string name) => "any:" + EntityKey.Normalize(name);
}
