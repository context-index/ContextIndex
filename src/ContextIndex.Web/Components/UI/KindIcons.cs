// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Web.Components.UI;

/// <summary>Icons of document and entity kinds.</summary>
public static class KindIcons
{
    public static string For(string? kind) => kind?.ToLowerInvariant() switch
    {
        { } language when ContextIndex.Core.Text.SourceLanguages.CodeKinds.Contains(language) && language != "sql" => Icons.Brackets,
        { } config when ContextIndex.Core.Text.SourceLanguages.ConfigurationKinds.Contains(config) => Icons.FileText,
        "markdown" or "text" or "document" or "section" or "feature" => Icons.FileText,
        "csharp" or "dart" or "class" or "interface" or "record" or "struct" or "enum" or "method" or "function" or "property"
            or "widget" or "service" or "module" or "endpoint" or "constructor" or "typedef" or "mixin" or "library" or "namespace" => Icons.Brackets,
        "sql" or "table" or "view" or "column" or "trigger" or "procedure" or "sql_function" or "index" => Icons.Database,
        "html" or "svg" or "mermaid" or "diagram" or "diagram_node" => Icons.Graph,
        "application" => Icons.Layers,
        _ => Icons.File,
    };
}
