// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;

namespace ContextIndex.Modules.Projects;

/// <summary>What <see cref="SourceKindDetector"/> found in a folder.</summary>
/// <param name="Kind">The suggested kind.</param>
/// <param name="CodeFiles">Files with a code extension among the files looked at.</param>
/// <param name="DocumentationFiles">Files with a documentation extension among the files looked at.</param>
/// <param name="Reason">Why (one sentence).</param>
public sealed record SourceKindSuggestion(SourceKind Kind, int CodeFiles, int DocumentationFiles, string Reason);

/// <summary>
/// Suggests the kind of a source folder from the files it contains (the command-line tool's default when <c>kind=</c> is not given): mostly
/// code files → code, mostly documentation → documentation, a real share of both → mixed. It looks at up to 5,000 files, skipping hidden
/// folders and the usual build and dependency folders, and never reads file contents.
/// </summary>
public static class SourceKindDetector
{
    private const int MaxFiles = 5000;
    /// <summary>The share below which the smaller group does not make a folder mixed.</summary>
    private const double MixedShare = 0.2;

    private static readonly HashSet<string> SkippedFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", "bin", "obj", "dist", "build", "target", "out", "vendor", "packages", "__pycache__", ".venv", "venv",
    };

    public static SourceKindSuggestion Detect(string path, SystemSettings? settings = null)
    {
        settings ??= new SystemSettings();
        var docs = new HashSet<string>(settings.DocumentationExtensions, StringComparer.OrdinalIgnoreCase);
        // .sql counts as code here (documentation folders index it too, but a folder full of SQL is code).
        var code = new HashSet<string>(settings.CodeExtensions, StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException($"The folder '{path}' does not exist or cannot be read here.");
        int codeFiles = 0, docFiles = 0, seen = 0;
        var pending = new Stack<string>();
        pending.Push(path);
        while (pending.Count > 0 && seen < MaxFiles)
        {
            var directory = pending.Pop();
            try
            {
                foreach (var file in Directory.EnumerateFiles(directory))
                {
                    if (++seen > MaxFiles) break;
                    var extension = Path.GetExtension(file);
                    if (code.Contains(extension)) codeFiles++;
                    else if (docs.Contains(extension)) docFiles++;
                }
                foreach (var child in Directory.EnumerateDirectories(directory))
                {
                    var name = Path.GetFileName(child);
                    if (name.StartsWith('.') || SkippedFolders.Contains(name)) continue;
                    pending.Push(child);
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                // An unreadable subfolder does not decide the kind.
            }
        }
        return Suggest(codeFiles, docFiles);
    }

    /// <summary>
    /// Suggests the kind from relative file paths ('/'-separated, e.g. the manifest of a client agent's synced folder) instead of a folder
    /// on this machine: the same rules (up to 5,000 files, hidden and build or dependency folders skipped), applied to the paths in the
    /// order given.
    /// </summary>
    public static SourceKindSuggestion Detect(IEnumerable<string> relativePaths, SystemSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(relativePaths);
        settings ??= new SystemSettings();
        var docs = new HashSet<string>(settings.DocumentationExtensions, StringComparer.OrdinalIgnoreCase);
        var code = new HashSet<string>(settings.CodeExtensions, StringComparer.OrdinalIgnoreCase);
        int codeFiles = 0, docFiles = 0, seen = 0;
        foreach (var path in relativePaths)
        {
            if (string.IsNullOrEmpty(path) || IsInSkippedFolder(path)) continue;
            if (++seen > MaxFiles) break;
            var extension = Path.GetExtension(path);
            if (code.Contains(extension)) codeFiles++;
            else if (docs.Contains(extension)) docFiles++;
        }
        return Suggest(codeFiles, docFiles);
    }

    private static bool IsInSkippedFolder(string relativePath)
    {
        var segments = relativePath.Split('/');
        for (var i = 0; i < segments.Length - 1; i++)
            if (segments[i].StartsWith('.') || SkippedFolders.Contains(segments[i])) return true;
        return false;
    }

    private static SourceKindSuggestion Suggest(int codeFiles, int docFiles)
    {
        var total = codeFiles + docFiles;
        if (total == 0) return new SourceKindSuggestion(SourceKind.Mixed, 0, 0, "no code or documentation files found: mixed indexes both");
        var smaller = Math.Min(codeFiles, docFiles) / (double)total;
        if (smaller >= MixedShare)
            return new SourceKindSuggestion(SourceKind.Mixed, codeFiles, docFiles, $"{codeFiles} code and {docFiles} documentation files");
        return codeFiles > docFiles
            ? new SourceKindSuggestion(SourceKind.Code, codeFiles, docFiles, $"{codeFiles} code files, {docFiles} documentation files")
            : new SourceKindSuggestion(SourceKind.Documentation, codeFiles, docFiles, $"{docFiles} documentation files, {codeFiles} code files");
    }
}
