// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;

namespace ContextIndex.Core.ClientAgents;

/// <summary>Why a client path is not valid (<see cref="ClientPath.Validate"/>).</summary>
public enum ClientPathError
{
    None = 0,
    /// <summary>Null, empty or only white space.</summary>
    Empty,
    /// <summary>Starts with '/' or '\', or is a UNC or device path.</summary>
    Rooted,
    /// <summary>Starts with a drive letter (<c>C:</c>).</summary>
    DriveLetter,
    /// <summary>Contains a backslash; client paths are '/'-separated.</summary>
    Backslash,
    /// <summary>Contains a colon (drive letters, NTFS alternate data streams).</summary>
    Colon,
    /// <summary>Contains an empty segment (<c>a//b</c>, a trailing '/').</summary>
    EmptySegment,
    /// <summary>Contains a <c>.</c> or <c>..</c> segment.</summary>
    DotSegment,
    /// <summary>Contains a control character (U+0000–U+001F, U+007F–U+009F).</summary>
    ControlCharacter,
    /// <summary>Contains a lone surrogate or a non-character (not valid UTF-8 when encoded), or is not in Unicode NFC.</summary>
    InvalidUnicode,
    /// <summary>Contains a bidirectional override or isolate (U+202A–U+202E, U+2066–U+2069) that makes a name display differently.</summary>
    BidiControl,
    /// <summary>Longer than <see cref="ClientPath.MaxPathBytes"/> UTF-8 bytes.</summary>
    PathTooLong,
    /// <summary>A segment is longer than <see cref="ClientPath.MaxSegmentBytes"/> UTF-8 bytes.</summary>
    SegmentTooLong,
}

/// <summary>
/// The relative file paths a client agent reports in its manifests, and the rules the server enforces on them: relative,
/// '/'-separated, NFC-normalized, without <c>.</c>/<c>..</c>/empty segments, control characters, a leading '/', drive letters,
/// backslashes or colons, at most <see cref="MaxPathBytes"/> UTF-8 bytes per path and <see cref="MaxSegmentBytes"/> per segment.
/// The server never uses these paths for file IO (the content is addressed by hash); the rules keep the paths unambiguous and safe to
/// show, store and compare. Names that Windows reserves (<c>CON</c>, <c>aux.c</c>, a trailing dot) are valid (they are ordinary files on
/// Linux and macOS); <see cref="IsPortable"/> tells them apart for callers that need to write files on Windows.
/// </summary>
public static class ClientPath
{
    /// <summary>Maximum UTF-8 length of a whole path.</summary>
    public const int MaxPathBytes = 1024;

    /// <summary>Maximum UTF-8 length of one segment (file or directory name).</summary>
    public const int MaxSegmentBytes = 255;

    private static readonly HashSet<string> WindowsReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM\u00B9", "COM\u00B2", "COM\u00B3",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT\u00B9", "LPT\u00B2", "LPT\u00B3",
    };

    /// <summary>
    /// Normalizes a path as reported by a client: backslashes (Windows separators) become '/', the text becomes Unicode NFC. Nothing
    /// else is changed (no trimming, no case folding), so <see cref="Validate"/> still sees everything that is wrong with it. Returns null
    /// for null and for text that cannot be normalized (lone surrogates).
    /// </summary>
    public static string? Normalize(string? path, bool backslashIsSeparator = false)
    {
        if (path is null) return null;
        if (backslashIsSeparator) path = path.Replace('\\', '/');
        try
        {
            return path.IsNormalized(NormalizationForm.FormC) ? path : path.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Checks a path against the rules. The path must already be normalized: a path that is not NFC is reported as
    /// <see cref="ClientPathError.InvalidUnicode"/>, so the server never stores two spellings of one name.
    /// </summary>
    public static ClientPathError Validate(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return ClientPathError.Empty;
        if (path[0] is '/' or '\\') return ClientPathError.Rooted;
        if (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':') return ClientPathError.DriveLetter;
        foreach (var c in path)
        {
            if (c == '\\') return ClientPathError.Backslash;
            if (c == ':') return ClientPathError.Colon;
            if (char.IsControl(c)) return ClientPathError.ControlCharacter;
            if (c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069') return ClientPathError.BidiControl;
        }
        if (!IsWellFormedUnicode(path)) return ClientPathError.InvalidUnicode;
        if (!path.IsNormalized(NormalizationForm.FormC)) return ClientPathError.InvalidUnicode;
        if (Encoding.UTF8.GetByteCount(path) > MaxPathBytes) return ClientPathError.PathTooLong;
        foreach (var segment in path.Split('/'))
        {
            if (segment.Length == 0) return ClientPathError.EmptySegment;
            if (segment is "." or "..") return ClientPathError.DotSegment;
            if (Encoding.UTF8.GetByteCount(segment) > MaxSegmentBytes) return ClientPathError.SegmentTooLong;
        }
        return ClientPathError.None;
    }

    /// <summary>True when <see cref="Validate"/> accepts the path.</summary>
    public static bool IsValid(string? path) => Validate(path) == ClientPathError.None;

    /// <summary>
    /// Normalizes (<see cref="Normalize"/>) and validates a path in one step. On success <paramref name="normalized"/> is the path to store;
    /// otherwise it is null and <paramref name="error"/> says why.
    /// </summary>
    public static bool TryNormalize(string? path, out string? normalized, out ClientPathError error, bool backslashIsSeparator = false)
    {
        var candidate = Normalize(path, backslashIsSeparator);
        error = candidate is null ? (path is null ? ClientPathError.Empty : ClientPathError.InvalidUnicode) : Validate(candidate);
        normalized = error == ClientPathError.None ? candidate : null;
        return normalized is not null;
    }


    /// <summary>
    /// True when every segment of a valid path can be created on Windows as well: no reserved device name (<c>CON</c>, <c>nul.txt</c>,
    /// <c>COM1</c>, …, also with an extension), no trailing dot or space, none of <c>&lt; &gt; " | ? *</c>.
    /// </summary>
    public static bool IsPortable(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        foreach (var segment in path.Split('/'))
        {
            if (IsWindowsReservedName(segment)) return false;
            if (segment.EndsWith('.') || segment.EndsWith(' ')) return false;
            if (segment.AsSpan().IndexOfAny("<>\"|?*") >= 0) return false;
        }
        return true;
    }

    /// <summary>
    /// True when Windows treats the name as a device: <c>CON</c>, <c>PRN</c>, <c>AUX</c>, <c>NUL</c>, <c>COM0</c>–<c>COM9</c>,
    /// <c>LPT0</c>–<c>LPT9</c> (also with the superscript digits ¹²³), <c>CONIN$</c>, <c>CONOUT$</c>, in any case, alone or followed by an
    /// extension or trailing dots and spaces (<c>aux.c</c>, <c>nul.tar.gz</c>, <c>CON </c>).
    /// </summary>
    public static bool IsWindowsReservedName(string segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        var dot = segment.IndexOf('.', StringComparison.Ordinal);
        var stem = (dot < 0 ? segment : segment[..dot]).TrimEnd(' ');
        return WindowsReservedNames.Contains(stem);
    }

    /// <summary>
    /// The key under which two paths collide on a case-insensitive file system (Windows, default macOS): ordinal upper case, invariant.
    /// Manifest keys themselves stay case-sensitive (ordinal); this key finds <see cref="ClientRejectionReasons.CaseConflict"/>s.
    /// </summary>
    public static string CaseFoldKey(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.ToUpperInvariant();
    }

    /// <summary>
    /// Finds the conflicts among the paths of one manifest, in the order given: a path whose NFC form equals an earlier path's NFC form
    /// although the spelling differs is a <see cref="ClientRejectionReasons.UnicodeConflict"/>, an exact repeat is a
    /// <see cref="ClientRejectionReasons.Duplicate"/>, and, when <paramref name="caseSensitive"/> is false, a path that differs from an
    /// earlier one only in case is a <see cref="ClientRejectionReasons.CaseConflict"/>. The first path of each group is kept. Invalid paths
    /// are not checked here (see <see cref="Validate"/>).
    /// </summary>
    public static IReadOnlyList<ClientPathConflict> FindConflicts(IEnumerable<string> paths, bool caseSensitive = true)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var conflicts = new List<ClientPathConflict>();
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        var folded = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            if (path is null) continue;
            var nfc = Normalize(path);
            if (nfc is null) continue;
            if (seen.TryGetValue(nfc, out var first))
            {
                conflicts.Add(new ClientPathConflict(path, first,
                    string.Equals(first, path, StringComparison.Ordinal) ? ClientRejectionReasons.Duplicate : ClientRejectionReasons.UnicodeConflict));
                continue;
            }
            if (!caseSensitive)
            {
                var key = CaseFoldKey(nfc);
                if (folded.TryGetValue(key, out var sameCase))
                {
                    conflicts.Add(new ClientPathConflict(path, sameCase, ClientRejectionReasons.CaseConflict));
                    continue;
                }
                folded[key] = path;
            }
            seen[nfc] = path;
        }
        return conflicts;
    }

    /// <summary>The leaf (file name) of a client path.</summary>
    public static string FileName(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var slash = path.LastIndexOf('/');
        return slash < 0 ? path : path[(slash + 1)..];
    }

    private static bool IsWellFormedUnicode(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1])) return false;
                var code = char.ConvertToUtf32(c, text[i + 1]);
                if (IsNonCharacter(code)) return false;
                i++;
                continue;
            }
            if (char.IsLowSurrogate(c)) return false;
            if (IsNonCharacter(c)) return false;
        }
        return true;
    }

    private static bool IsNonCharacter(int code) => code is >= 0xFDD0 and <= 0xFDEF || (code & 0xFFFE) == 0xFFFE;
}

/// <summary>A path of a manifest that conflicts with an earlier one (<see cref="ClientPath.FindConflicts"/>).</summary>
/// <param name="Path">The rejected path, as given.</param>
/// <param name="ConflictsWith">The earlier path that is kept.</param>
/// <param name="Reason">One of <see cref="ClientRejectionReasons"/>.</param>
public sealed record ClientPathConflict(string Path, string ConflictsWith, string Reason);
