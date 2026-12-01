// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Tests;

/// <summary>Where the Integrations &amp; MCP page finds the CLI: next to the host, in its cli/ subfolder, or the release archive's cli/ folder.</summary>
public sealed class CliLocatorTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ci-cli-locator-" + Guid.NewGuid().ToString("N")[..8]);

    private string Create(params string[] parts)
    {
        var path = Path.Combine([root, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        return Path.GetFullPath(path);
    }

    private string Host => Directory.CreateDirectory(Path.Combine(root, "web")).FullName;

    [Theory]
    [InlineData(false, "contextindex")]
    [InlineData(true, "contextindex.exe")]
    public void The_release_archive_cli_folder_beside_the_web_host_is_found(bool windows, string name)
    {
        var host = Host;
        var cli = Create("cli", name);
        Assert.Equal(cli, CliLocator.FindBundled(host, windows));
        Assert.Equal(cli, CliLocator.Command(host, windows));
    }

    [Fact]
    public void A_cli_next_to_the_host_or_in_its_cli_subfolder_is_found_first()
    {
        var host = Host;
        Create("cli", "contextindex");
        var sub = Create("web", "cli", "contextindex");
        Assert.Equal(sub, CliLocator.FindBundled(host, windows: false));
        var next = Create("web", "contextindex");
        Assert.Equal(next, CliLocator.FindBundled(host, windows: false));
    }

    [Fact]
    public void Without_a_bundled_cli_the_command_is_contextindex_on_the_path()
    {
        var host = Host;
        // The other operating system's executable does not count.
        Create("cli", "contextindex.exe");
        Assert.Null(CliLocator.FindBundled(host, windows: false));
        Assert.Equal("contextindex", CliLocator.Command(host, windows: false));
        Assert.Equal("contextindex", CliLocator.PathCommand);
        Assert.Null(new CliInstallation(Path.Combine(root, "missing"), false).Bundled);
    }

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
