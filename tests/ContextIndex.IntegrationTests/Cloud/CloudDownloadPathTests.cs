// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Cryptography;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Signing;
using ContextIndex.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.Cloud.CloudServiceTests;

namespace ContextIndex.IntegrationTests.Cloud;

/// <summary>
/// The files of a cloud download stay in its own folder under <c>downloads/cloud</c>: only ids the server made (<c>dl_</c> and 24 lowercase
/// hex digits) and file names it gave (letters, digits, <c>-</c>, <c>_</c>, then <c>.cipkg</c> or <c>.bin</c>) become paths, rebuilt from
/// those characters; links are refused (CodeQL cs/path-injection, alerts 95, 96, 100, 101).
/// </summary>
public sealed class CloudDownloadPathTests : IDisposable
{
    private const string Id = "dl_0123456789abcdef01234567";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string root = Path.Join(Path.GetTempPath(), "ci-download-paths-" + Guid.NewGuid().ToString("N"), "downloads", "cloud");
    private readonly string outside = Path.Join(Path.GetTempPath(), "ci-download-outside-" + Guid.NewGuid().ToString("N"));

    public CloudDownloadPathTests()
    {
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);
    }

    public void Dispose()
    {
        foreach (var folder in new[] { Path.GetDirectoryName(Path.GetDirectoryName(root))!, outside })
        {
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
                // A link left behind by a skipped test; the temp folder is cleaned later.
            }
        }
    }

    [Fact]
    public void An_id_the_server_made_is_a_folder_directly_in_the_downloads_folder()
    {
        var folder = CloudService.DownloadFolderOf(root, Id);
        Assert.Equal(Path.Join(Path.GetFullPath(root), Id), folder);
        Assert.Equal(Path.GetFullPath(root), Path.GetDirectoryName(folder));
        // A new id is accepted too.
        Assert.NotNull(CloudService.DownloadFolderOf(root, "dl_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12))));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../dl_0123456789abcdef01234567")]
    [InlineData("dl_0123456789abcdef0123456/")]
    [InlineData("dl_0123456789abcdef012345\\.")]
    [InlineData("dl_0123456789ABCDEF01234567")]
    [InlineData("dl_0123456789abcdef0123456")]
    [InlineData("dl_0123456789abcdef012345678")]
    [InlineData("DL_0123456789abcdef01234567")]
    [InlineData("xx_0123456789abcdef01234567")]
    [InlineData("dl_0123456789abcdef0123456g")]
    [InlineData("dl_0123456789abcdef012345\u0000a")]
    [InlineData("dl_0123456789abcdef01234\uff15\uff16")]
    [InlineData("C:\\Windows\\System32\\drivers")]
    [InlineData("/etc/passwd/xxxxxxxxxxxxxxx")]
    [InlineData("\\\\server\\share\\0123456789ab")]
    public void Any_other_id_is_refused(string? id) => Assert.Null(CloudService.DownloadFolderOf(root, id));

    [Theory]
    [InlineData("art_bundle.bin")]
    [InlineData("art-package_2.cipkg")]
    [InlineData("license.bin")]
    public void A_file_name_the_server_gives_is_a_file_directly_in_the_download_folder(string name)
    {
        var folder = CloudService.DownloadFolderOf(root, Id)!;
        Assert.Equal(Path.Join(folder, name), CloudService.DownloadFileOf(folder, name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(".bin")]
    [InlineData(".cipkg")]
    [InlineData("../art.bin")]
    [InlineData("..\\art.cipkg")]
    [InlineData("a/b.bin")]
    [InlineData("C:\\temp\\art.cipkg")]
    [InlineData("/tmp/art.cipkg")]
    [InlineData("art.bin:stream")]
    [InlineData("art.exe")]
    [InlineData("art.BIN")]
    [InlineData("art.bin.exe")]
    [InlineData("art bundle.bin")]
    [InlineData("art.x.bin")]
    [InlineData("art\u0000.bin")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.bin")]
    public void Any_other_file_name_is_refused(string? name) => Assert.Null(CloudService.DownloadFileOf(CloudService.DownloadFolderOf(root, Id)!, name));

    [Fact]
    public void A_download_folder_that_is_a_link_is_refused()
    {
        SourcePolicyReportTests.CreateDirectoryLinkOrSkip(Path.Join(root, Id), outside);
        Assert.Null(CloudService.DownloadFolderOf(root, Id));
    }

    [Fact]
    public void A_download_file_that_is_a_link_is_refused()
    {
        var folder = CloudService.DownloadFolderOf(root, Id)!;
        Directory.CreateDirectory(folder);
        var target = Path.Join(outside, "target.cipkg");
        File.WriteAllBytes(target, [1, 2, 3]);
        try
        {
            File.CreateSymbolicLink(Path.Join(folder, "art.cipkg"), target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Assert.Skip("Creating symbolic links is not permitted here: " + ex.Message);
        }
        Assert.Null(CloudService.DownloadFileOf(folder, "art.cipkg"));
    }

    [Fact]
    public async Task A_stored_file_name_that_leaves_the_download_folder_is_not_installed()
    {
        var setup = await CreateAsync();
        await using var _ = setup;
        setup.Cloud.Artifacts.Add(new FakeCloud.Artifact("art_bundle", PluginId, "index-bundle", "2026.11", RandomNumberGenerator.GetBytes(1_500), 1_000));
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        await LinkAsync(setup);
        var started = await setup.RunAsync(s => s.StartDownloadAsync(TestEnvironment.Admin, new CloudDownloadRequest("art_bundle", PluginId), Ct));
        var manager = setup.Env.Services.GetRequiredService<CloudDownloadManager>();
        await manager.Run(started.Id).WaitAsync(Ct);

        // A package placed next to the downloads folder, and a stored state that names it (as a changed database could).
        var dataDirectory = setup.Env.Services.GetRequiredService<IDataPaths>().DataDirectory;
        var planted = Path.Join(dataDirectory, "downloads", "planted" + PluginPackageArchive.FileExtension);
        await File.WriteAllBytesAsync(planted, [1, 2, 3], Ct);
        await using (var scope = setup.Env.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<CloudStateStore>().UpdateDownloadAsync(scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>(),
                started.Id, d => d! with { Status = "completed", Kind = "plugin-package", FileName = Path.Join("..", "..", "planted" + PluginPackageArchive.FileExtension) }, Ct);
        }

        var refused = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.InstallDownloadAsync(TestEnvironment.Admin, started.Id, Ct)));
        Assert.Equal(ServiceMessages.CloudDownloadNotFinished, Assert.Single(refused.Errors["download"]));
        Assert.Empty(await setup.AuditAsync("plugin.package.installed"));
        Assert.True(File.Exists(planted));

        // An id that is no download id is unknown, and removing it deletes nothing.
        var unknown = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.CancelDownloadAsync(TestEnvironment.Admin, "../planted", Ct)));
        Assert.Contains("download", unknown.Errors.Keys);
        Assert.True(File.Exists(planted));
    }
}
