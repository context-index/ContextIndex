// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Modules.Projects;
using ContextIndex.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.Cloud.CloudServiceTests;

namespace ContextIndex.IntegrationTests.Cloud;

/// <summary>
/// The download manager against the fake cloud and its fake storage: a session per download (Idempotency-Key, ContextIndex-Version; charged
/// once), parts downloaded directly from storage and verified with their SHA-256, expired links renewed without a new charge, a dropped
/// connection resumed with HTTP Range by the next check, the quota with the credit packs, a used-up quota and a package of another version.
/// </summary>
public sealed class CloudDownloadTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(Setup Setup, byte[] Content)> WithArtifactAsync(int size = 2_500, int partSize = 1_000)
    {
        var setup = await CreateAsync();
        var content = RandomNumberGenerator.GetBytes(size);
        setup.Cloud.Artifacts.Add(new FakeCloud.Artifact("art_bundle", PluginId, "index-bundle", "2026.11", content, partSize));
        setup.Cloud.Artifacts.Add(new FakeCloud.Artifact("art_old_package", PluginId, "plugin-package", "0.0.1", RandomNumberGenerator.GetBytes(10), 10));
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        await LinkAsync(setup);
        return (setup, content);
    }

    private static async Task<CloudDownloadInfo> WaitAsync(Setup setup, string id)
    {
        var manager = setup.Env.Services.GetRequiredService<CloudDownloadManager>();
        for (var i = 0; i < 300; i++)
        {
            var info = (await setup.RunAsync(s => s.ListDownloadsAsync(TestEnvironment.Admin, Ct))).Single(d => d.Id == id);
            if (!manager.IsRunning(id) && info.Status != "running") return info;
            await Task.Delay(100, Ct);
        }
        throw new TimeoutException("The download did not finish.");
    }

    [Fact]
    public async Task A_downloaded_test_index_disappears_when_the_instance_unlinks()
    {
        await using var setup = await CreateAsync();
        setup.Cloud.Deployment = "staging";
        setup.Cloud.Tester = true;
        setup.Cloud.Artifacts.Add(new FakeCloud.Artifact("test-index", PluginId, "index-bundle", "1", [1, 2, 3], 3, "test"));
        await LinkAsync(setup);
        var download = await setup.RunAsync(s => s.StartDownloadAsync(TestEnvironment.Admin, new CloudDownloadRequest("test-index", PluginId), Ct));
        Assert.Equal("completed", (await WaitAsync(setup, download.Id)).Status);
        await setup.RunAsync(s => s.UnlinkAsync(TestEnvironment.Admin, Ct));
        Assert.Empty(await setup.RunAsync(s => s.ListDownloadsAsync(TestEnvironment.Admin, Ct)));
        await Assert.ThrowsAsync<ContextIndex.Modules.Projects.ValidationException>(() =>
            setup.RunAsync(s => s.InstallDownloadAsync(TestEnvironment.Admin, download.Id, Ct)));
    }

    private static string FileOf(Setup setup, CloudDownloadInfo info) =>
        Path.Combine(setup.Env.Services.GetRequiredService<IDataPaths>().DataDirectory, "downloads", "cloud", info.Id, info.FileName!);

    [Fact]
    public async Task A_download_is_charged_once_verifies_every_part_and_renews_expired_links()
    {
        var (setup, content) = await WithArtifactAsync();
        await using var _ = setup;
        // Plugin packages of another ContextIndex version are not listed; bundles of any version are.
        var artifacts = await setup.RunAsync(s => s.ListArtifactsAsync(TestEnvironment.Admin, PluginId, null, Ct));
        Assert.Equal(["art_bundle"], artifacts.Select(a => a.Id));
        Assert.Equal(("index-bundle", 2_500L), (artifacts[0].Kind, artifacts[0].SizeBytes));

        setup.Cloud.RefuseFirstLinkUse = true;
        var started = await setup.RunAsync(s => s.StartDownloadAsync(TestEnvironment.Admin, new CloudDownloadRequest("art_bundle", PluginId), Ct));
        var session = setup.Cloud.Calls.Single(c => c.Path == "/api/v1/downloads/sessions");
        Assert.Equal(started.Id, session.Headers["Idempotency-Key"]);
        Assert.Equal(CloudClient.HostVersion, session.Headers["ContextIndex-Version"]);
        var done = await WaitAsync(setup, started.Id);
        Assert.True(done.Status == "completed", done.Status + ": " + done.Error);
        Assert.Equal((3, 3, 2_500L), (done.Parts, done.PartsDone, done.ReceivedBytes));
        Assert.True(done.LinksRenewed >= 1);
        Assert.Equal(1, setup.Cloud.SessionsCreated);
        Assert.Equal(content, await File.ReadAllBytesAsync(FileOf(setup, done), Ct));
        Assert.DoesNotContain("storage.example.test", await setup.SettingAsync(CloudStateStore.DownloadsKey), StringComparison.Ordinal);
        Assert.Contains("charged 2500 bytes of the quota", Assert.Single(await setup.AuditAsync("cloud.download.started")).Details, StringComparison.Ordinal);
        var completed = await setup.AuditAsync("cloud.download.completed");
        Assert.True(Assert.Single(completed).Success);
        Assert.Contains("every part verified with its SHA-256", completed[0].Details, StringComparison.Ordinal);

        // The quota shows what was used; the credit packs can be bought in the browser.
        var quota = await setup.RunAsync(s => s.GetQuotaAsync(TestEnvironment.Admin, Ct));
        Assert.Equal(2_500, quota.Quotas[0].UsedBytes);
        Assert.Equal(FakeCloud.Origin + "/buy/topup_10gb", quota.TopUps[0].BuyUrl);
        Assert.Equal(550, quota.TopUps[0].Amounts["usd"]);

        // Removing the download deletes its files.
        await setup.RunAsync(s => s.CancelDownloadAsync(TestEnvironment.Admin, done.Id, Ct));
        Assert.False(File.Exists(FileOf(setup, done)));
        Assert.Single(await setup.AuditAsync("cloud.download.cancelled"));
    }

    [Fact]
    public async Task A_dropped_connection_is_resumed_with_http_range_by_the_next_check()
    {
        var (setup, content) = await WithArtifactAsync();
        await using var _ = setup;
        setup.Cloud.BreakNextPartAfter = 400;
        var started = await setup.RunAsync(s => s.StartDownloadAsync(TestEnvironment.Admin, new CloudDownloadRequest("art_bundle", PluginId), Ct));
        var interrupted = await WaitAsync(setup, started.Id);
        Assert.Equal("interrupted", interrupted.Status);
        Assert.Equal(400, interrupted.ReceivedBytes);

        await setup.RunAsync(s => s.RunMaintenanceAsync(Ct));
        var done = await WaitAsync(setup, started.Id);
        Assert.Equal("completed", done.Status);
        Assert.Contains("0:400-", setup.Cloud.RangeRequests);
        Assert.Equal(content, await File.ReadAllBytesAsync(FileOf(setup, done), Ct));
        Assert.Equal(1, setup.Cloud.SessionsCreated);
        Assert.Equal([false, true], (await setup.AuditAsync("cloud.download.completed")).Select(a => a.Success));
    }

    [Fact]
    public async Task A_used_up_quota_and_another_version_are_refused_with_clear_messages()
    {
        var (setup, _) = await WithArtifactAsync();
        await using var __ = setup;
        setup.Cloud.QuotaBytes = 1_000;
        var quota = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.StartDownloadAsync(TestEnvironment.Admin, new CloudDownloadRequest("art_bundle"), Ct)));
        Assert.Contains("Buy more download credit", quota.Errors["download"][0], StringComparison.Ordinal);
        Assert.Contains("2500 bytes are needed, 1000 bytes are left", quota.Errors["download"][0], StringComparison.Ordinal);
        setup.Cloud.CreditBytes = 5_000;
        var credit = await setup.RunAsync(s => s.StartDownloadAsync(TestEnvironment.Admin, new CloudDownloadRequest("art_bundle"), Ct));
        Assert.Equal((1_000L, 1_500L), (credit.ChargedCycleBytes, credit.ChargedCreditBytes));
        await WaitAsync(setup, credit.Id);

        var version = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s => s.StartDownloadAsync(TestEnvironment.Admin, new CloudDownloadRequest("art_old_package"), Ct)));
        Assert.Contains("for ContextIndex 0.0.1, not for this version", version.Errors["download"][0], StringComparison.Ordinal);
        var audits = await setup.AuditAsync("cloud.download.started");
        Assert.Equal((3, 1), (audits.Count, audits.Count(a => a.Success)));
    }
}
