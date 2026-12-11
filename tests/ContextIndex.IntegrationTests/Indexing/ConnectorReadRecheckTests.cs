// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Infrastructure.Connectors;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// The file-system connectors re-check a file when they open it for reading: a folder replaced by a link (junction on Windows) after the
/// scan, or a file that grew beyond the folder's size limit, is refused instead of read.
/// </summary>
public sealed class ConnectorReadRecheckTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ci-recheck-" + Guid.NewGuid().ToString("N")[..8]);

    private string Source => Path.Combine(root, "source");
    private string Outside => Path.Combine(root, "outside");

    public ConnectorReadRecheckTests()
    {
        Directory.CreateDirectory(Path.Combine(Source, "docs"));
        Directory.CreateDirectory(Outside);
        File.WriteAllText(Path.Combine(Source, "docs", "guide.md"), "# Guide\n");
        File.WriteAllText(Path.Combine(Outside, "guide.md"), "OUTSIDE-CANARY\n");
    }

    private SourceFolder Folder => new() { Name = "src", Path = Source, GitMode = GitMode.None, MaxFileSizeKb = 1 };

    private async Task<SourceEntry> ScanAsync()
    {
        var snapshot = await new FileSystemConnector().ScanAsync(Folder, new SourceScanOptions
        {
            IsIncluded = p => p.EndsWith(".md", StringComparison.Ordinal), IsDirectoryExcluded = _ => false, MaxFileSizeBytes = 1024, WorkDirectory = Source,
        }, TestContext.Current.CancellationToken);
        return Assert.Single(snapshot.Entries);
    }

    /// <summary>Replaces a directory with a link to another one (a junction on Windows: no privilege needed).</summary>
    private static void ReplaceWithLink(string directory, string target)
    {
        Directory.Delete(directory, recursive: true);
        if (OperatingSystem.IsWindows())
        {
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{directory}\" \"{target}\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            })!;
            process.WaitForExit(10_000);
            Assert.Equal(0, process.ExitCode);
        }
        else
        {
            Directory.CreateSymbolicLink(directory, target);
        }
    }

    [Fact]
    public async Task A_folder_replaced_by_a_link_after_the_scan_is_not_read()
    {
        var entry = await ScanAsync();
        Assert.Equal("# Guide\n", System.Text.Encoding.UTF8.GetString(await new FileSystemConnector().ReadAsync(Folder, entry, TestContext.Current.CancellationToken)));
        ReplaceWithLink(Path.Combine(Source, "docs"), Outside);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => new FileSystemConnector().ReadAsync(Folder, entry, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_file_that_grew_beyond_the_size_limit_after_the_scan_is_not_read()
    {
        var entry = await ScanAsync();
        await File.WriteAllTextAsync(Path.Combine(Source, "docs", "guide.md"), new string('x', 4096), TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<IOException>(() => new FileSystemConnector().ReadAsync(Folder, entry, TestContext.Current.CancellationToken));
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
