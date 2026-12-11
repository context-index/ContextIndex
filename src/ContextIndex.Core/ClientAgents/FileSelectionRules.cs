// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;

namespace ContextIndex.Core.ClientAgents;

/// <summary>
/// The server-wide inputs of file selection, independent of a folder: the extensions per kind, the enabled attachment extensions and the
/// global exclusion patterns. The server builds it from its <see cref="SystemSettings"/> (<see cref="From"/>) and sends it to client agents,
/// so an agent selects exactly the files the server would index (<see cref="FileSelectionRules"/>).
/// </summary>
public sealed record FileSelectionSettings
{
    /// <summary>Extensions of documentation files (with or without the leading dot).</summary>
    public IReadOnlyList<string> DocumentationExtensions { get; init; } = [];

    /// <summary>Extensions of code files (with or without the leading dot).</summary>
    public IReadOnlyList<string> CodeExtensions { get; init; } = [];

    /// <summary>Extensions of the attachment types that are enabled (PDF, Office, images); empty when attachments are off.</summary>
    public IReadOnlyList<string> AttachmentExtensions { get; init; } = [];

    /// <summary>Whether code folders with the default extensions also take attachments.</summary>
    public bool AttachmentsInCodeFolders { get; init; }

    /// <summary>The server's gitignore-style exclusion patterns, applied before a folder's own patterns.</summary>
    public IReadOnlyList<string> GlobalExcludePatterns { get; init; } = [];

    /// <summary>The selection inputs of a server's settings.</summary>
    public static FileSelectionSettings From(SystemSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new FileSelectionSettings
        {
            DocumentationExtensions = [.. settings.DocumentationExtensions],
            CodeExtensions = [.. settings.CodeExtensions],
            AttachmentExtensions = [.. AttachmentFormats.EnabledExtensions(settings)],
            AttachmentsInCodeFolders = settings.AttachmentsInCodeFolders,
            GlobalExcludePatterns = [.. settings.GlobalExcludePatterns],
        };
    }
}

/// <summary>
/// Decides which files of a source folder are indexed: the per-kind extensions (or the folder's own list), well-known build files and
/// extensionless scripts, the exclusion patterns and <see cref="SensitiveFiles"/>. Shared by the server's indexing (<c>FileFilter</c>
/// delegates to it) and the client agent (fed by the server's <see cref="FileSelectionSettings"/>), so both select the same files.
/// </summary>
public sealed class FileSelectionRules
{
    private static readonly string[] ReadMeExtensions = [".md", ".markdown", ".txt"];
    private readonly HashSet<string> extensions;
    private readonly HashSet<string> documentationExtensions;
    private readonly IgnoreMatcher excludes;
    private readonly bool wellKnownFiles;

    private FileSelectionRules(HashSet<string> extensions, HashSet<string> documentationExtensions, IgnoreMatcher excludes, SourceKind kind, bool wellKnownFiles)
    {
        this.extensions = extensions;
        this.documentationExtensions = documentationExtensions;
        this.excludes = excludes;
        Kind = kind;
        this.wellKnownFiles = wellKnownFiles;
    }

    /// <summary>The kind the rules were built for.</summary>
    public SourceKind Kind { get; }

    /// <summary>The selected extensions (lower case, with the leading dot).</summary>
    public IReadOnlyCollection<string> Extensions => extensions;

    /// <summary>Configured exclusion patterns that are invalid and therefore ignored.</summary>
    public IReadOnlyList<string> PatternErrors => excludes.Errors;

    /// <summary>The rules of a server-side source folder.</summary>
    public static FileSelectionRules Create(SourceFolder folder, SystemSettings settings)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return Create(FileSelectionSettings.From(settings), folder.Kind, folder.IncludeExtensions, folder.ExcludePatterns);
    }

    /// <summary>
    /// The rules for a folder of <paramref name="kind"/>. <paramref name="includeExtensions"/> (when not empty) replaces the per-kind defaults
    /// and is taken literally; <paramref name="excludePatterns"/> are added after the global patterns (later patterns win, as in
    /// .gitignore). Patterns match case-insensitively on Windows unless <paramref name="ignoreCase"/> says otherwise.
    /// </summary>
    public static FileSelectionRules Create(
        FileSelectionSettings settings,
        SourceKind kind,
        IReadOnlyCollection<string>? includeExtensions = null,
        IEnumerable<string>? excludePatterns = null,
        bool? ignoreCase = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        includeExtensions ??= [];
        var docs = new HashSet<string>(settings.DocumentationExtensions.Select(NormalizeExtension), StringComparer.OrdinalIgnoreCase);
        var code = new HashSet<string>(settings.CodeExtensions.Select(NormalizeExtension), StringComparer.OrdinalIgnoreCase);
        HashSet<string> selected;
        if (includeExtensions.Count > 0)
        {
            selected = new HashSet<string>(includeExtensions.Select(NormalizeExtension), StringComparer.OrdinalIgnoreCase);
        }
        else
        {
            selected = kind switch
            {
                SourceKind.Documentation => [.. docs, ".sql"],
                SourceKind.Code => [.. code, .. ReadMeExtensions],
                _ => [.. docs, .. code],
            };
            selected = new HashSet<string>(selected, StringComparer.OrdinalIgnoreCase);
            // Attachments (PDF, Office, images) of the enabled types: in documentation and mixed folders, in code folders only when the
            // administrator turned that on (icons and assets of applications are rarely wanted). A folder's own extension list is taken literally.
            if (kind != SourceKind.Code || settings.AttachmentsInCodeFolders)
                selected.UnionWith(settings.AttachmentExtensions);
        }
        var matcher = new IgnoreMatcher(ignoreCase: ignoreCase ?? OperatingSystem.IsWindows());
        matcher.Add(settings.GlobalExcludePatterns);
        if (excludePatterns is not null) matcher.Add(excludePatterns);
        // Code and mixed folders with the default extensions also index well-known build files (Dockerfile, Makefile, ...) and
        // extensionless scripts in scripts/ directories; a folder's own extension list is taken literally.
        var wellKnown = includeExtensions.Count == 0 && kind is SourceKind.Code or SourceKind.Mixed;
        return new FileSelectionRules(selected, docs, matcher, kind, wellKnown);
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

    /// <summary>True when a directory (relative, '/'-separated) is excluded and need not be enumerated.</summary>
    public bool IsDirectoryExcluded(string relativeDirectory) => excludes.IsIgnored(relativeDirectory, isDirectory: true);

    /// <summary>
    /// Facts from documentation formats, or from any file in a documentation folder, are <see cref="Certainty.Documented"/>;
    /// facts parsed from real source artifacts in code folders are <see cref="Certainty.Verified"/>.
    /// </summary>
    public Certainty FactCertaintyFor(string relativePath)
    {
        if (Kind == SourceKind.Documentation) return Certainty.Documented;
        var ext = System.IO.Path.GetExtension(relativePath);
        return documentationExtensions.Contains(ext) ? Certainty.Documented : Certainty.Verified;
    }

    private static string NormalizeExtension(string ext)
    {
        var e = ext.Trim().ToLowerInvariant();
        return e.StartsWith('.') ? e : "." + e;
    }
}
