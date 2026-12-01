// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;

namespace ContextIndex.Modules.Indexing.FileSelection;

/// <summary>Decides which files of a source folder are indexed and how certain their facts are.</summary>
public sealed class FileFilter
{
    private static readonly string[] ReadMeExtensions = [".md", ".markdown", ".txt"];
    private readonly HashSet<string> extensions;
    private readonly HashSet<string> documentationExtensions;
    private readonly IgnoreMatcher excludes;
    private readonly SourceKind kind;
    private readonly bool wellKnownFiles;

    private FileFilter(HashSet<string> extensions, HashSet<string> documentationExtensions, IgnoreMatcher excludes, SourceKind kind, bool wellKnownFiles)
    {
        this.extensions = extensions;
        this.documentationExtensions = documentationExtensions;
        this.excludes = excludes;
        this.kind = kind;
        this.wellKnownFiles = wellKnownFiles;
    }

    public IReadOnlyCollection<string> Extensions => extensions;

    /// <summary>Configured exclusion patterns that are invalid and therefore ignored.</summary>
    public IReadOnlyList<string> PatternErrors => excludes.Errors;

    public static FileFilter Create(SourceFolder folder, SystemSettings settings)
    {
        var docs = new HashSet<string>(settings.DocumentationExtensions.Select(Normalize), StringComparer.OrdinalIgnoreCase);
        var code = new HashSet<string>(settings.CodeExtensions.Select(Normalize), StringComparer.OrdinalIgnoreCase);
        HashSet<string> selected;
        if (folder.IncludeExtensions.Count > 0)
        {
            selected = new HashSet<string>(folder.IncludeExtensions.Select(Normalize), StringComparer.OrdinalIgnoreCase);
        }
        else
        {
            selected = folder.Kind switch
            {
                SourceKind.Documentation => [.. docs, ".sql"],
                SourceKind.Code => [.. code, .. ReadMeExtensions],
                _ => [.. docs, .. code],
            };
            selected = new HashSet<string>(selected, StringComparer.OrdinalIgnoreCase);
            // Attachments (PDF, Office, images) of the enabled types: in documentation and mixed folders, in code folders only when the
            // administrator turned that on (icons and assets of applications are rarely wanted). A folder's own extension list is taken literally.
            if (folder.Kind != SourceKind.Code || settings.AttachmentsInCodeFolders)
                selected.UnionWith(ContextIndex.Core.Indexing.AttachmentFormats.EnabledExtensions(settings));
        }
        var matcher = new IgnoreMatcher(ignoreCase: OperatingSystem.IsWindows());
        matcher.Add(settings.GlobalExcludePatterns);
        matcher.Add(folder.ExcludePatterns);
        // Code and mixed folders with the default extensions also index well-known build files (Dockerfile, Makefile, ...) and
        // extensionless scripts in scripts/ directories; a folder's own extension list is taken literally.
        var wellKnown = folder.IncludeExtensions.Count == 0 && folder.Kind is SourceKind.Code or SourceKind.Mixed;
        return new FileFilter(selected, docs, matcher, folder.Kind, wellKnown);
    }

    /// <summary>
    /// True when the file is indexed: its extension is selected (or it is a well-known build file or script, see
    /// <see cref="SourceLanguages"/>), it is not excluded and it is not a file that typically holds secrets
    /// (<see cref="SensitiveFiles"/>; never indexed, whatever the configuration).
    /// </summary>
    public bool IsIncluded(string relativePath)
    {
        if (SensitiveFiles.IsSensitive(relativePath)) return false;
        var ext = System.IO.Path.GetExtension(relativePath);
        var selected = !string.IsNullOrEmpty(ext) && extensions.Contains(ext);
        if (!selected && wellKnownFiles)
            selected = SourceLanguages.IsWellKnownFileName(relativePath) || SourceLanguages.IsExtensionlessScript(relativePath);
        if (!selected) return false;
        return !excludes.IsIgnored(relativePath);
    }

    public bool IsDirectoryExcluded(string relativeDirectory) => excludes.IsIgnored(relativeDirectory, isDirectory: true);

    /// <summary>
    /// Facts from documentation formats, or from any file in a documentation folder, are <see cref="Certainty.Documented"/>;
    /// facts parsed from real source artifacts in code folders are <see cref="Certainty.Verified"/>.
    /// </summary>
    public Certainty FactCertaintyFor(string relativePath)
    {
        if (kind == SourceKind.Documentation) return Certainty.Documented;
        var ext = System.IO.Path.GetExtension(relativePath);
        return documentationExtensions.Contains(ext) ? Certainty.Documented : Certainty.Verified;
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
        var first = (end < 0 ? content : content[..end]).TrimStart('\uFEFF').TrimEnd('\r');
        return SourceLanguages.ForShebang(first)?.Id ?? kind;
    }

    private static string Normalize(string ext)
    {
        var e = ext.Trim().ToLowerInvariant();
        return e.StartsWith('.') ? e : "." + e;
    }
}
