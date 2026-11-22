using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ContextIndex.Modules.Projects;

/// <summary>Windows path API used by <see cref="SourcePathPolicy"/> to expand 8.3 short names.</summary>
[SupportedOSPlatform("windows")]
internal static partial class WindowsPaths
{
    /// <summary>The long form of an existing path; the required buffer size when it is too small, 0 on failure.</summary>
    [LibraryImport("kernel32.dll", EntryPoint = "GetLongPathNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint GetLongPathName(string shortPath, [Out] char[] longPath, uint bufferLength);
}
