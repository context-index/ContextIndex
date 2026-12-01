// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;

namespace ContextIndex.Core.Text;

/// <summary>
/// Removes absolute server paths from texts shown to callers who may not see them: the given roots (registered source folders, the data
/// directory, ...) become their replacement (<c>&lt;project/folder&gt;</c>), remaining absolute Windows, UNC and Unix paths <c>&lt;path&gt;</c>.
/// Paths relative to a source folder (document paths) stay visible. The monitoring <c>PathRedactor</c> and the indexing status use it.
/// </summary>
public static partial class ServerPathRedaction
{
    /// <summary>Replaces <paramref name="roots"/> (longest first is the caller's job) and every remaining absolute path.</summary>
    public static string Redact(string text, IReadOnlyList<(string Path, string Replacement)> roots)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        foreach (var (path, replacement) in roots)
        {
            if (path.Length < 3) continue;
            text = text.Replace(path, replacement, comparison);
            var alternate = path.Contains('\\') ? path.Replace('\\', '/') : path.Replace('/', '\\');
            if (alternate != path) text = text.Replace(alternate, replacement, comparison);
        }
        text = WindowsPath().Replace(text, "<path>");
        text = UncPath().Replace(text, "<path>");
        return UnixPath().Replace(text, m => m.Groups["prefix"].Value + "<path>");
    }

    /// <summary>
    /// The replacement list for <see cref="Redact"/>: source folder paths and remote URLs (<c>&lt;project/folder&gt;</c>), the data directory
    /// (when known), the temporary and the home directory; longest first, so nested folders are replaced before their parents.
    /// </summary>
    public static List<(string Path, string Replacement)> Roots(IEnumerable<(string ProjectId, string Name, string? Path, string? RemoteUrl)> folders,
        string? dataDirectory = null)
    {
        var list = new List<(string, string)>();
        foreach (var folder in folders)
        {
            if (!string.IsNullOrWhiteSpace(folder.Path)) list.Add((folder.Path.TrimEnd('/', '\\'), $"<{folder.ProjectId}/{folder.Name}>"));
            if (!string.IsNullOrWhiteSpace(folder.RemoteUrl)) list.Add((folder.RemoteUrl, $"<{folder.ProjectId}/{folder.Name} remote>"));
        }
        if (!string.IsNullOrWhiteSpace(dataDirectory)) list.Add((dataDirectory.TrimEnd('/', '\\'), "<data>"));
        list.Add((Path.GetTempPath().TrimEnd('/', '\\'), "<temp>"));
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home)) list.Add((home.TrimEnd('/', '\\'), "<home>"));
        return list.Where(r => r.Item1.Length >= 3).OrderByDescending(r => r.Item1.Length).ToList();
    }

    [GeneratedRegex(@"(?<![A-Za-z0-9])[A-Za-z]:[\\/][^\s'""<>|:*?]*")]
    private static partial Regex WindowsPath();

    [GeneratedRegex(@"\\\\[A-Za-z0-9._$-]+\\[^\s'""<>|:*?]*")]
    private static partial Regex UncPath();

    // Absolute Unix paths with at least two segments (avoids "/api" routes and fractions); not URLs (://).
    [GeneratedRegex(@"(?<prefix>^|[\s'""(=])/(?:home|Users|tmp|var|opt|srv|mnt|media|data|root|etc|usr|private|Volumes|workspace|app|src)(?:/[^\s'""<>|:*?]+)+")]
    private static partial Regex UnixPath();
}
