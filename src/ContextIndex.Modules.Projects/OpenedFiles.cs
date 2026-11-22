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
    /// Linux: <c>/proc/self/fd</c>); null where the platform offers no such query (macOS, other systems).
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
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
        }
        return null;
    }

    /// <summary>
    /// The real path of a directory, comparable with <see cref="FinalPath"/> (Windows: the final path of a directory handle, which also
    /// resolves junctions, subst and mapped drives; Linux: the path with every link resolved); null elsewhere.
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
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
        }
        return null;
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
