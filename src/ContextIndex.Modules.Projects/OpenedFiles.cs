// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.Win32.SafeHandles;

namespace ContextIndex.Modules.Projects;

/// <summary>
/// The real location of an opened file. Source connectors check it after opening a file they scanned: replacing the file (or a folder
/// on its path) by a link between the scan and the read then cannot make them read a file outside the source folder.
/// </summary>
public static class OpenedFiles
{
    /// <summary>
    /// The full path of the file <paramref name="handle"/> refers to, with every link resolved (Windows: the final path of the handle;
    /// Linux: <c>/proc/self/fd</c>; macOS: <c>fcntl(F_GETPATH)</c>); null where the platform offers no such query (other systems).
    /// </summary>
    public static string? FinalPath(SafeFileHandle handle)
    {
        try
        {
            if (OperatingSystem.IsWindows()) return WindowsFinalPath(handle);
            if (OperatingSystem.IsLinux())
            {
                var descriptor = handle.DangerousGetHandle().ToInt64();
                return new FileInfo("/proc/self/fd/" + descriptor.ToString(System.Globalization.CultureInfo.InvariantCulture)).LinkTarget;
            }
            if (OperatingSystem.IsMacOS()) return MacPaths.FinalPath(handle);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OverflowException)
        {
        }
        return null;
    }

    /// <summary>
    /// The real path of a directory, comparable with <see cref="FinalPath"/> (Windows: the final path of a directory handle, which also
    /// resolves junctions, subst and mapped drives; Linux: the path with every link resolved; macOS: <c>F_GETPATH</c> of a descriptor
    /// of the directory, so both sides come from the same query); null elsewhere.
    /// </summary>
    public static string? FinalDirectoryPath(string directory)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                const uint readAttributes = 0x80, shareAll = 0x7, openExisting = 3, backupSemantics = 0x02000000;
                using var handle = WindowsPaths.CreateFile(directory, readAttributes, shareAll, IntPtr.Zero, openExisting, backupSemantics, IntPtr.Zero);
                return handle.IsInvalid ? null : WindowsFinalPath(handle);
            }
            if (OperatingSystem.IsLinux()) return SourcePathPolicy.Canonical(directory);
            if (OperatingSystem.IsMacOS()) return MacPaths.FinalDirectoryPath(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OverflowException)
        {
        }
        return null;
    }

    /// <summary>
    /// True when <paramref name="openedPath"/> (the <see cref="FinalPath"/> of an opened file) is exactly the file
    /// <paramref name="relativePath"/> ('/'-separated) inside the folder whose real path is <paramref name="realRoot"/>
    /// (<see cref="FinalDirectoryPath"/>), compared the way this platform's file system compares names.
    /// </summary>
    public static bool IsExpectedFile(string openedPath, string realRoot, string relativePath) =>
        IsExpectedFile(openedPath, realRoot, relativePath, Path.DirectorySeparatorChar,
            ignoreCase: OperatingSystem.IsWindows() || OperatingSystem.IsMacOS(), normalizeUnicode: OperatingSystem.IsMacOS());

    /// <summary>
    /// <see cref="IsExpectedFile(string, string, string)"/> with explicit rules: the path separator, case-insensitive names (Windows,
    /// macOS) and Unicode normalization (macOS file systems store and report names in either form, so both sides are compared in
    /// form C). Any other difference - another folder, a link target outside the folder, an extra or missing segment - is a mismatch.
    /// </summary>
    public static bool IsExpectedFile(string openedPath, string realRoot, string relativePath, char separator, bool ignoreCase, bool normalizeUnicode)
    {
        if (string.IsNullOrEmpty(openedPath) || string.IsNullOrEmpty(realRoot) || string.IsNullOrEmpty(relativePath)) return false;
        var relative = relativePath.Replace('/', separator);
        if (relative.Length == 0) return false;
        var expected = realRoot.TrimEnd(separator) + separator + relative;
        var opened = openedPath;
        if (normalizeUnicode)
        {
            expected = expected.Normalize(System.Text.NormalizationForm.FormC);
            opened = opened.Normalize(System.Text.NormalizationForm.FormC);
        }
        return string.Equals(opened, expected, ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    /// <summary>The path in a buffer filled by a C API: UTF-8 up to the first NUL byte (the whole buffer without one); null when empty.</summary>
    public static string? PathFromBuffer(ReadOnlySpan<byte> buffer)
    {
        var end = buffer.IndexOf((byte)0);
        var path = System.Text.Encoding.UTF8.GetString(end < 0 ? buffer : buffer[..end]);
        return path.Length == 0 ? null : path;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static string? WindowsFinalPath(SafeFileHandle handle)
    {
        var buffer = new char[1024];
        var length = WindowsPaths.GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Length, 0);
        if (length > buffer.Length)
        {
            buffer = new char[length];
            length = WindowsPaths.GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Length, 0);
        }
        if (length == 0 || length > buffer.Length) return null;
        var path = new string(buffer, 0, (int)length).TrimEnd('\\');
        if (path.EndsWith(':')) path += "\\";
        if (path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal)) return @"\\" + path[8..];
        return path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] : path;
    }
}
