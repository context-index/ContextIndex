// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Analyzers.Dart;

/// <summary>
/// Library identity in "library-id space": the path below the last <c>lib/</c> segment (or the whole relative path
/// for files outside <c>lib/</c>), without <c>.dart</c>, lowercase, with forward slashes. This makes
/// <c>package:app/src/a.dart</c>, <c>lib/src/a.dart</c> and a relative <c>../src/a.dart</c> resolve to the same id.
/// </summary>
public static class DartLibraryIds
{
    public const string KeyPrefix = "library:dart:";

    /// <summary>Library id of a file given its path relative to the source folder root.</summary>
    public static string ForPath(string? relativePath)
    {
        var segments = Normalize(relativePath);
        var libIndex = -1;
        for (var i = segments.Count - 2; i >= 0; i--)
        {
            if (string.Equals(segments[i], "lib", StringComparison.OrdinalIgnoreCase))
            {
                libIndex = i;
                break;
            }
        }
        var id = string.Join('/', libIndex >= 0 ? segments.Skip(libIndex + 1) : segments);
        return StripDartExtension(id).ToLowerInvariant();
    }

    public static string KeyFor(string libraryId) => KeyPrefix + libraryId;

    /// <summary>
    /// Resolves an import/export/part URI to a library id. <c>package:pkg/path.dart</c> → <c>path</c>,
    /// <c>dart:async</c> → <c>sdk/async</c>, relative URIs are resolved against the importing library's directory.
    /// Returns null for empty URIs and unsupported schemes.
    /// </summary>
    public static string? ResolveUri(string? uri, string currentLibraryId)
    {
        var u = (uri ?? "").Trim();
        if (u.Length == 0) return null;
        if (u.StartsWith("dart:", StringComparison.Ordinal))
        {
            var lib = StripDartExtension(u[5..].Trim().Trim('/'));
            return lib.Length == 0 ? null : "sdk/" + lib.ToLowerInvariant();
        }
        if (u.StartsWith("package:", StringComparison.Ordinal))
        {
            var rest = u[8..];
            var slash = rest.IndexOf('/', StringComparison.Ordinal);
            if (slash < 0 || slash == rest.Length - 1) return null;
            var path = string.Join('/', Normalize(rest[(slash + 1)..]));
            return path.Length == 0 ? null : StripDartExtension(path).ToLowerInvariant();
        }
        var colon = u.IndexOf(':', StringComparison.Ordinal);
        var firstSlash = u.IndexOf('/', StringComparison.Ordinal);
        if (colon > 1 && (firstSlash < 0 || colon < firstSlash)) return null; // other schemes (http:, file:, ...)
        var directory = currentLibraryId.Contains('/', StringComparison.Ordinal)
            ? currentLibraryId[..currentLibraryId.LastIndexOf('/')]
            : "";
        var combined = u.StartsWith('/') || directory.Length == 0 ? u.TrimStart('/') : directory + "/" + u;
        var resolved = ForPath(string.Join('/', Normalize(combined)));
        return resolved.Length == 0 ? null : resolved;
    }

    private static List<string> Normalize(string? path)
    {
        var result = new List<string>();
        foreach (var segment in (path ?? "").Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var s = segment.Trim();
            if (s.Length == 0 || s == ".") continue;
            if (s == "..")
            {
                if (result.Count > 0) result.RemoveAt(result.Count - 1);
                continue;
            }
            result.Add(s);
        }
        return result;
    }

    private static string StripDartExtension(string path) =>
        path.EndsWith(".dart", StringComparison.OrdinalIgnoreCase) ? path[..^5] : path;
}
