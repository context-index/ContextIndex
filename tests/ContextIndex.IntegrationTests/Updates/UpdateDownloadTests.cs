// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Text;
using ContextIndex.Infrastructure.Updates;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Updates;

/// <summary>
/// Verified release downloads: redirects only to allowed HTTPS hosts, size limits, SHA-256 against SHA256SUMS and GitHub's digest, atomic
/// completion, cancellation, and no file left behind on failure. Nothing is ever installed.
/// </summary>
public sealed class UpdateDownloadTests
{
    private static readonly byte[] Archive = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("contextindex release archive ", 4000)));
    private const string Version = "1.2.0";
    private static string AssetName => UpdateDownloadService.ArchiveName(Version, "linux-x64");
    private static string AssetUrl => $"https://github.com/acme/contextindex/releases/download/v{Version}/{AssetName}";
    private const string SumsUrl = "https://github.com/acme/contextindex/releases/download/v1.2.0/SHA256SUMS.txt";

    private static ReleaseAsset Asset(long? size = null, string? digest = null) => new(AssetName, size ?? Archive.Length, AssetUrl, digest);
    private static ReleaseAsset Sums => new(UpdateDownloadService.ChecksumsAssetName, 200, SumsUrl, null);
    private static ReleaseInfo Release(ReleaseAsset asset) => new("v" + Version, Version, "ContextIndex " + Version, false, null, null, "", [asset, Sums]);

    private static HttpResponseMessage Bytes(byte[] content) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };

    private static HttpResponseMessage Redirect(string location)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Found);
        response.Headers.Location = new Uri(location);
        return response;
    }

    /// <summary>GitHub's shape: the release URL redirects to the object store.</summary>
    private static Func<HttpRequestMessage, HttpResponseMessage> GitHubLike(byte[] archive, string? sums = null, string? objectStore = null) => request =>
    {
        var url = request.RequestUri!.ToString();
        if (url == SumsUrl) return Bytes(Encoding.UTF8.GetBytes(sums ?? $"{UpdateCheckTests.Sha256Hex(Archive)}  {AssetName}\nffff  other\n"));
        if (url == AssetUrl) return Redirect(objectStore ?? "https://release-assets.githubusercontent.com/github-production-release-asset/1?sig=x");
        if (request.RequestUri.Host == "release-assets.githubusercontent.com") return Bytes(archive);
        return new HttpResponseMessage(HttpStatusCode.NotFound);
    };

    private static async Task<(TestEnvironment Env, FakeGitHub GitHub, UpdateDownloadService Downloads)> CreateAsync()
    {
        var (env, github, _) = await UpdateCheckTests.CreateAsync();
        return (env, github, env.Services.GetRequiredService<UpdateDownloadService>());
    }

    private static string[] FilesIn(UpdateDownloadService downloads) =>
        Directory.Exists(downloads.DownloadRoot) ? Directory.GetFiles(downloads.DownloadRoot, "*", SearchOption.AllDirectories) : [];

    [Fact]
    public async Task A_verified_archive_is_moved_into_place_with_its_checksum()
    {
        var (env, github, downloads) = await CreateAsync();
        await using var _ = env;
        github.Respond = GitHubLike(Archive);
        await downloads.RunAsync(Release(Asset(digest: UpdateCheckTests.Sha256Hex(Archive))), Asset(digest: UpdateCheckTests.Sha256Hex(Archive)), Sums, "admin", null,
            CancellationToken.None);
        var progress = downloads.Progress;
        Assert.Equal(DownloadState.Verified, progress.State);
        Assert.Equal(UpdateCheckTests.Sha256Hex(Archive), progress.Sha256);
        Assert.Equal(Archive, await File.ReadAllBytesAsync(progress.Path!));
        Assert.Equal(2, FilesIn(downloads).Length); // archive + .sha256, no partial file
        Assert.Contains(github.Requests, r => r.RequestUri!.Host == "release-assets.githubusercontent.com");
    }

    [Fact]
    public async Task A_checksum_mismatch_discards_the_download()
    {
        var (env, github, downloads) = await CreateAsync();
        await using var _ = env;
        var tampered = (byte[])Archive.Clone();
        tampered[100] ^= 0xFF;
        github.Respond = GitHubLike(tampered);
        await downloads.RunAsync(Release(Asset()), Asset(), Sums, "admin", null, CancellationToken.None);
        Assert.Equal(DownloadState.Failed, downloads.Progress.State);
        Assert.Contains("Checksum mismatch", downloads.Progress.Error, StringComparison.Ordinal);
        Assert.Empty(FilesIn(downloads));
    }

    [Fact]
    public async Task Checksums_must_agree_with_githubs_digest_and_list_the_asset()
    {
        var (env, github, downloads) = await CreateAsync();
        await using var _ = env;
        github.Respond = GitHubLike(Archive);
        await downloads.RunAsync(Release(Asset()), Asset(digest: new string('0', 64)), Sums, "admin", null, CancellationToken.None);
        Assert.Contains("differs from the digest", downloads.Progress.Error, StringComparison.Ordinal);

        github.Respond = GitHubLike(Archive, sums: $"{new string('1', 64)}  some-other-file.zip\n");
        await downloads.RunAsync(Release(Asset()), Asset(), Sums, "admin", null, CancellationToken.None);
        Assert.Contains("no entry", downloads.Progress.Error, StringComparison.Ordinal);
        Assert.Empty(FilesIn(downloads));
        // Only the checksum file was fetched: the archive is never downloaded without an expected hash.
        Assert.DoesNotContain(github.Requests, r => r.RequestUri!.ToString() == AssetUrl);
    }

    [Theory]
    [InlineData("https://evil.example/archive.tar.gz")]
    [InlineData("http://release-assets.githubusercontent.com/archive.tar.gz")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    public async Task Redirects_to_other_hosts_or_plain_http_are_refused(string target)
    {
        var (env, github, downloads) = await CreateAsync();
        await using var _ = env;
        github.Respond = GitHubLike(Archive, objectStore: target);
        await downloads.RunAsync(Release(Asset()), Asset(), Sums, "admin", null, CancellationToken.None);
        Assert.Equal(DownloadState.Failed, downloads.Progress.State);
        Assert.Contains("Refusing to download", downloads.Progress.Error, StringComparison.Ordinal);
        Assert.DoesNotContain(github.Requests, r => r.RequestUri!.ToString() == target);
        Assert.Empty(FilesIn(downloads));
    }

    [Fact]
    public async Task Size_limits_are_enforced()
    {
        var (env, github, downloads) = await CreateAsync();
        await using var _ = env;
        github.Respond = GitHubLike(Archive.Concat(new byte[10]).ToArray());
        await downloads.RunAsync(Release(Asset()), Asset(), Sums, "admin", null, CancellationToken.None);
        Assert.Equal(DownloadState.Failed, downloads.Progress.State);
        Assert.Matches("announced|larger", downloads.Progress.Error!);

        await downloads.RunAsync(Release(Asset(size: 2L * 1024 * 1024 * 1024)), Asset(size: 2L * 1024 * 1024 * 1024), Sums, "admin", null, CancellationToken.None);
        Assert.Contains("at most", downloads.Progress.Error, StringComparison.Ordinal);
        Assert.Empty(FilesIn(downloads));
    }

    [Fact]
    public async Task A_cancelled_download_leaves_nothing_behind()
    {
        var (env, github, downloads) = await CreateAsync();
        await using var _ = env;
        using var cts = new CancellationTokenSource();
        github.Respond = request =>
        {
            if (request.RequestUri!.Host == "release-assets.githubusercontent.com") cts.Cancel();
            return GitHubLike(Archive)(request);
        };
        await downloads.RunAsync(Release(Asset()), Asset(), Sums, "admin", null, cts.Token);
        Assert.Equal(DownloadState.Cancelled, downloads.Progress.State);
        Assert.Empty(FilesIn(downloads));
    }

    [Fact]
    public async Task Only_checked_releases_with_a_platform_archive_and_checksums_can_be_downloaded()
    {
        var (env, github, downloads) = await CreateAsync();
        await using var _ = env;
        await Assert.ThrowsAsync<ArgumentException>(() => downloads.StartAsync("9.9.9", "admin", null, CancellationToken.None));
        github.Respond = _ => FakeGitHub.Json(UpdateCheckTests.ReleasesJson(("v1.2.0", false, false, "")));
        await env.Services.GetRequiredService<UpdateService>().CheckNowAsync("admin", null, CancellationToken.None);
        // The release has no assets: neither an archive for this platform nor SHA256SUMS.
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => downloads.StartAsync("1.2.0", "admin", null, CancellationToken.None));
        Assert.Contains("no archive for this platform", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Checksum_files_are_parsed_strictly()
    {
        var hash = new string('a', 64);
        var parsed = UpdateDownloadService.ParseChecksums($"{hash}  a.zip\r\n{hash.ToUpperInvariant()} *b.tar.gz\nnot a line\n{hash}  ../c.zip\n{hash[..60]}  d.zip\n");
        Assert.Equal(["a.zip", "b.tar.gz"], parsed.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(hash, parsed["b.tar.gz"]);
        Assert.Equal("contextindex-1.2.3-win-x64.zip", UpdateDownloadService.ArchiveName("1.2.3", "win-x64"));
        Assert.Equal("contextindex-1.2.3-rc.1-osx-arm64.tar.gz", UpdateDownloadService.ArchiveName("1.2.3-rc.1", "osx-arm64"));
    }
}
