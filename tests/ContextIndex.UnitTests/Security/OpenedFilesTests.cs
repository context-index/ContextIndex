// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using ContextIndex.Modules.Projects;

namespace ContextIndex.UnitTests.Security;

/// <summary>
/// The open-time re-check of the source connectors (<see cref="OpenedFiles"/>): the real path of an opened file is compared with the
/// folder's real path. The comparison rules are tested for every platform's conventions; the platform queries themselves
/// (GetFinalPathNameByHandle, /proc/self/fd, fcntl F_GETPATH) on the platform that has them.
/// </summary>
public sealed class OpenedFilesTests : IDisposable
{
    private const string MacOnly =
        "fcntl(F_GETPATH) exists only on macOS; Windows (GetFinalPathNameByHandle) and Linux (/proc/self/fd) are covered by " +
        nameof(The_real_path_of_an_opened_file_is_inside_the_real_path_of_its_folder) + ".";

    private readonly string root = Path.Combine(Path.GetTempPath(), "ci-opened-" + Guid.NewGuid().ToString("N")[..8]);

    public OpenedFilesTests()
    {
        Directory.CreateDirectory(Path.Combine(root, "source", "docs"));
        Directory.CreateDirectory(Path.Combine(root, "outside"));
        File.WriteAllText(Path.Combine(root, "source", "docs", "guide.md"), "# Guide\n");
        File.WriteAllText(Path.Combine(root, "outside", "guide.md"), "OUTSIDE\n");
    }

    private string Source => Path.Combine(root, "source");

    [Theory]
    // Unix rules (Linux): exact, case-sensitive.
    [InlineData("/srv/repo/docs/guide.md", "/srv/repo", "docs/guide.md", '/', false, false, true)]
    [InlineData("/srv/repo/docs/guide.md", "/srv/repo/", "docs/guide.md", '/', false, false, true)]
    [InlineData("/srv/repo/Docs/guide.md", "/srv/repo", "docs/guide.md", '/', false, false, false)]
    [InlineData("/srv/outside/guide.md", "/srv/repo", "docs/guide.md", '/', false, false, false)]
    [InlineData("/srv/repo/docs/other.md", "/srv/repo", "docs/guide.md", '/', false, false, false)]
    [InlineData("/srv/repo/docs/guide.md", "/srv/repo/docs", "guide.md", '/', false, false, true)]
    [InlineData("/srv/repo-other/docs/guide.md", "/srv/repo", "-other/docs/guide.md", '/', false, false, false)]
    [InlineData("/guide.md", "/", "guide.md", '/', false, false, true)]
    // macOS rules: case-insensitive, links resolved (/var is /private/var), names in either Unicode form.
    [InlineData("/private/var/folders/x/source/docs/guide.md", "/private/var/folders/x/source", "docs/guide.md", '/', true, true, true)]
    [InlineData("/private/var/folders/x/source/DOCS/Guide.md", "/private/var/folders/x/source", "docs/guide.md", '/', true, true, true)]
    [InlineData("/private/var/folders/x/outside/guide.md", "/private/var/folders/x/source", "docs/guide.md", '/', true, true, false)]
    [InlineData("/private/var/folders/x/source/guide.md", "/private/var/folders/x/source", "docs/guide.md", '/', true, true, false)]
    // Windows rules: case-insensitive, backslashes, drive roots.
    [InlineData(@"C:\src\docs\guide.md", @"C:\src", "docs/guide.md", '\\', true, false, true)]
    [InlineData(@"c:\SRC\docs\GUIDE.md", @"C:\src", "docs/guide.md", '\\', true, false, true)]
    [InlineData(@"C:\guide.md", @"C:\", "guide.md", '\\', true, false, true)]
    [InlineData(@"E:\elsewhere\guide.md", @"C:\src", "docs/guide.md", '\\', true, false, false)]
    [InlineData(@"\\server\share\docs\guide.md", @"\\server\share", "docs/guide.md", '\\', true, false, true)]
    public void The_opened_file_must_be_the_scanned_file_inside_the_folder(string opened, string realRoot, string relative, char separator,
        bool ignoreCase, bool normalizeUnicode, bool expected) =>
        Assert.Equal(expected, OpenedFiles.IsExpectedFile(opened, realRoot, relative, separator, ignoreCase, normalizeUnicode));

    [Fact]
    public void Names_in_another_Unicode_form_match_only_where_the_file_system_mixes_forms()
    {
        var composed = "/Volumes/Data/source/docs/" + "Caf\u00e9.md";     // NFC
        var decomposed = "docs/" + "Cafe\u0301.md";                         // NFD, as HFS+ reports names
        Assert.True(OpenedFiles.IsExpectedFile(composed, "/Volumes/Data/source", decomposed, '/', ignoreCase: true, normalizeUnicode: true));
        Assert.False(OpenedFiles.IsExpectedFile(composed, "/Volumes/Data/source", decomposed, '/', ignoreCase: false, normalizeUnicode: false));
    }

    [Fact]
    public void Empty_values_never_match()
    {
        Assert.False(OpenedFiles.IsExpectedFile("", "/srv/repo", "docs/guide.md", '/', false, false));
        Assert.False(OpenedFiles.IsExpectedFile("/srv/repo/docs/guide.md", "", "docs/guide.md", '/', false, false));
        Assert.False(OpenedFiles.IsExpectedFile("/srv/repo", "/srv/repo", "", '/', false, false));
    }

    [Fact]
    public void A_C_path_buffer_ends_at_the_first_NUL_byte()
    {
        var buffer = new byte[1024];
        var path = "/private/var/folders/x/Caf\u00e9/guide.md";
        var length = Encoding.UTF8.GetBytes(path, buffer);
        buffer[length + 1] = (byte)'x';     // garbage after the terminator is ignored
        Assert.Equal(path, OpenedFiles.PathFromBuffer(buffer));
        Assert.Null(OpenedFiles.PathFromBuffer(new byte[16]));
        Assert.Equal("abc", OpenedFiles.PathFromBuffer("abc"u8));
    }

    /// <summary>Windows, Linux and macOS: the handle's real path is the folder's real path plus the relative path.</summary>
    [Fact]
    public void The_real_path_of_an_opened_file_is_inside_the_real_path_of_its_folder()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS(),
            "Only Windows, Linux and macOS can query the path of an open file.");
        using var handle = File.OpenHandle(Path.Combine(Source, "docs", "guide.md"));
        var opened = OpenedFiles.FinalPath(handle);
        var realRoot = OpenedFiles.FinalDirectoryPath(Source);
        Assert.NotNull(opened);
        Assert.NotNull(realRoot);
        Assert.True(OpenedFiles.IsExpectedFile(opened, realRoot, "docs/guide.md"), $"{opened} is not docs/guide.md in {realRoot}");
        Assert.False(OpenedFiles.IsExpectedFile(opened, realRoot, "docs/other.md"));
    }

    [Fact]
    public void On_macOS_F_GETPATH_reports_the_real_path_of_the_opened_file_with_links_resolved()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), MacOnly);
        using (var handle = File.OpenHandle(Path.Combine(Source, "docs", "guide.md")))
        {
            var opened = OpenedFiles.FinalPath(handle);
            var realRoot = OpenedFiles.FinalDirectoryPath(Source);
            Assert.NotNull(opened);
            Assert.NotNull(realRoot);
            // The temp folder lies below /var -> /private/var: F_GETPATH reports the resolved form for the folder and the file alike.
            Assert.Equal(Path.Combine(realRoot, "docs", "guide.md"), opened, ignoreCase: true);
            Assert.False(realRoot.StartsWith("/var/", StringComparison.Ordinal), realRoot);
        }

        // A folder replaced by a link: the path still reads "source/docs/guide.md", the handle is the file outside.
        Directory.Delete(Path.Combine(Source, "docs"), recursive: true);
        Directory.CreateSymbolicLink(Path.Combine(Source, "docs"), Path.Combine(root, "outside"));
        using (var handle = File.OpenHandle(Path.Combine(Source, "docs", "guide.md")))
        {
            var opened = OpenedFiles.FinalPath(handle);
            var realRoot = OpenedFiles.FinalDirectoryPath(Source);
            Assert.NotNull(opened);
            Assert.NotNull(realRoot);
            Assert.EndsWith("/outside/guide.md", opened, StringComparison.OrdinalIgnoreCase);
            Assert.False(OpenedFiles.IsExpectedFile(opened, realRoot, "docs/guide.md"));
        }
    }

    [Fact]
    public void On_macOS_a_directory_that_does_not_exist_has_no_real_path()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), MacOnly);
        Assert.Null(OpenedFiles.FinalDirectoryPath(Path.Combine(root, "missing")));
        // A file is not a directory (open with O_DIRECTORY fails).
        Assert.Null(OpenedFiles.FinalDirectoryPath(Path.Combine(Source, "docs", "guide.md")));
    }

    public void Dispose()
    {
        try
        {
            var docs = new DirectoryInfo(Path.Combine(Source, "docs"));
            if (docs.Exists && docs.LinkTarget is not null) docs.Delete();
            Directory.Delete(root, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
