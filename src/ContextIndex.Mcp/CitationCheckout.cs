// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Knowledge;
using ContextIndex.Infrastructure.Connectors;
using ContextIndex.Core.Projects;

namespace ContextIndex.Mcp;

internal static class CitationCheckout
{
    // Git worktree indirections can point outside the declared root. Only regular in-root files are eligible.
    private static string? CheckedPath(Uri root, string relative)
    {
        if (!CitationFormatter.IsRelativePath(relative) || !Path.IsPathFullyQualified(root.LocalPath)) return null;
        var path = Path.GetFullPath(root.LocalPath);
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) return null;
        foreach (var part in relative.Split('/'))
        {
            if (OperatingSystem.IsWindows() && (part.EndsWith('.') || part.EndsWith(' ') || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)) return null;
            path = Path.Combine(path, part);
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) return null;
        }
        return path;
    }

    private static string? SmallText(Uri root, string path)
    {
        try
        {
            var file = CheckedPath(root, path);
            if (file is null) return null;
            using var stream = FileSystemConnector.OpenChecked(new SourceFolder { Path = root.LocalPath }, path, 65536);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    internal static string? Origin(Uri root)
    {
        var inOrigin = false;
        foreach (var raw in (SmallText(root, ".git/config") ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('[')) inOrigin = line.Equals("[remote \"origin\"]", StringComparison.OrdinalIgnoreCase);
            else if (inOrigin && line.Split('=', 2) is [var key, var value] && key.Trim().Equals("url", StringComparison.OrdinalIgnoreCase))
                return ContextIndex.Infrastructure.Git.IndexedRepository.Origin(value);
        }
        return null;
    }

    internal static async Task<(string? Uri, string State)> InspectAsync(Uri root, string relative, SourceCitation cite,
        Func<Task<string>> indexedText, CancellationToken ct)
    {
        var link = CitationRoots.FileUri(root, relative);
        try
        {
            var file = CheckedPath(root, relative);
            if (file is null) return (null, "unverified");
            var head = SmallText(root, ".git/HEAD")?.Trim();
            if (head?.StartsWith("ref: ", StringComparison.Ordinal) == true)
                head = SmallText(root, ".git/" + head[5..])?.Trim();
            if (head is null || cite.Commit is null) return (link, "unverified");
            if (head.Equals(cite.Commit, StringComparison.OrdinalIgnoreCase)) return (link, "current");
            if (new FileInfo(file).Length > 8 * 1024 * 1024 || cite.EndLine - cite.StartLine >= 2000) return (link, "unverified");
            using var stream = FileSystemConnector.OpenChecked(new SourceFolder { Path = root.LocalPath }, relative, 8 * 1024 * 1024);
            using var reader = new StreamReader(stream);
            var selected = new List<string>();
            for (int line = 1; line <= cite.EndLine; line++)
            {
                if (await reader.ReadLineAsync(ct) is not { } text) return (link, "changedSinceIndexing");
                if (line >= cite.StartLine) selected.Add(text);
            }
            var passage = string.Join('\n', selected);
            return (link, passage == await indexedText() ? "current" : "changedSinceIndexing");
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return (null, "deletedLocally"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return (null, "unverified"); }
    }
}
