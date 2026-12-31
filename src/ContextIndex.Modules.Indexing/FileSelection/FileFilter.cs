// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;

namespace ContextIndex.Modules.Indexing.FileSelection;

/// <summary>
/// Decides which files of a source folder are indexed and how certain their facts are. The selection itself is
/// <see cref="FileSelectionRules"/> (shared with the client agent, so both select the same files); this type adds the document kinds.
/// </summary>
public sealed class FileFilter
{
    private readonly FileSelectionRules rules;

    private FileFilter(FileSelectionRules rules) => this.rules = rules;

    /// <summary>The shared selection rules this filter applies.</summary>
    public FileSelectionRules Rules => rules;

    public IReadOnlyCollection<string> Extensions => rules.Extensions;

    /// <summary>Configured exclusion patterns that are invalid and therefore ignored.</summary>
    public IReadOnlyList<string> PatternErrors => rules.PatternErrors;

    public static FileFilter Create(SourceFolder folder, SystemSettings settings) => new(FileSelectionRules.Create(folder, settings));

    /// <inheritdoc cref="FileSelectionRules.IsIncluded"/>
    public bool IsIncluded(string relativePath) => rules.IsIncluded(relativePath);

    public bool IsDirectoryExcluded(string relativeDirectory) => rules.IsDirectoryExcluded(relativeDirectory);

    /// <inheritdoc cref="FileSelectionRules.FactCertaintyFor"/>
    public Certainty FactCertaintyFor(string relativePath) => rules.FactCertaintyFor(relativePath);

    /// <summary>
    /// Excludes the subtree of another enabled folder of the project whose <see cref="SourceFolder.Kind"/> differs from
    /// <paramref name="folder"/>'s and whose path lies strictly inside it: the nested folder is the more specific match for its files, so
    /// this (outer) folder's scan skips it instead of indexing it a second time under the wrong kind. A disabled nested folder is not
    /// skipped (it is not indexed on its own, so its files would otherwise disappear from the index entirely).
    /// </summary>
    public static Func<string, bool> NestedOtherKindExclusion(SourceFolder folder, IEnumerable<SourceFolder> projectFolders)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(projectFolders);
        if (string.IsNullOrEmpty(folder.Path)) return static _ => false;
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var root = System.IO.Path.GetFullPath(folder.Path).TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
        var nested = new List<string>();
        foreach (var other in projectFolders)
        {
            if (other.Id == folder.Id || !other.Enabled || other.Kind == folder.Kind || string.IsNullOrEmpty(other.Path)) continue;
            var otherRoot = System.IO.Path.GetFullPath(other.Path).TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
            if (otherRoot.Length <= root.Length || !otherRoot.StartsWith(root + System.IO.Path.DirectorySeparatorChar, comparison)) continue;
            nested.Add(otherRoot[(root.Length + 1)..].Replace(System.IO.Path.DirectorySeparatorChar, '/'));
        }
        return nested.Count == 0 ? static _ => false : relativeDirectory => nested.Any(n => string.Equals(relativeDirectory, n, comparison));
    }

    /// <summary>
    /// Document kind of a path: the documentation formats, then the language of <see cref="SourceLanguages"/> (file name or
    /// extension, e.g. <c>typescript</c>, <c>dockerfile</c>), then the extension itself, then <c>file</c>.
    /// </summary>
    public static string DocumentKindFor(string relativePath)
    {
        if (string.Equals(System.IO.Path.GetFileName(relativePath), "CMakeLists.txt", StringComparison.OrdinalIgnoreCase)) return "cmake";
        return System.IO.Path.GetExtension(relativePath).ToLowerInvariant() switch
        {
            ".md" or ".markdown" => "markdown",
            ".txt" or ".text" => "text",
            ".cs" => "csharp",
            ".sql" => "sql",
            ".dart" => "dart",
            ".html" or ".htm" => "html",
            ".svg" => "svg",
            ".mmd" or ".mermaid" => "mermaid",
            var attachment when ContextIndex.Core.Indexing.AttachmentFormats.ForPath(attachment) is { } format => format.DocumentKind,
            var other => SourceLanguages.ForPath(relativePath)?.Id ?? (other.TrimStart('.') is { Length: > 0 } e ? e : "file"),
        };
    }

    /// <summary>
    /// Document kind with the content at hand: an extensionless script is classified by its shebang
    /// (<c>#!/usr/bin/env python3</c> → <c>python</c>).
    /// </summary>
    public static string DocumentKindFor(string relativePath, string content)
    {
        var kind = DocumentKindFor(relativePath);
        if (kind != "file") return kind;
        var end = content.IndexOf('\n', StringComparison.Ordinal);
        var first = (end < 0 ? content : content[..end]).TrimStart('﻿').TrimEnd('\r');
        return SourceLanguages.ForShebang(first)?.Id ?? kind;
    }
}
