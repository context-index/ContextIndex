// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>A cloud with a plugin that has an index bundle to download.</summary>
public sealed class CloudDownloadServerFixture : CloudServerFixtureBase
{
    protected override void Configure(FakeCloud cloud)
    {
        cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.npu-acceleration", "NPU acceleration", Personal: true, TrialDays: 3));
        cloud.Artifacts.Add(new FakeCloud.Artifact("art_bundle", "contextindex.npu-acceleration", "index-bundle", "2026.11",
            System.Security.Cryptography.RandomNumberGenerator.GetBytes(3_000), 1_000));
    }
}

/// <summary>
/// The download manager in the browser: after linking, the store offers no list of a plugin's package files; a download started through the
/// service (as the CLI and the API do) runs in the background (parts verified) and the list shows it as completed; the quota with the download-credit packs; the section renders right to left (Arabic) without sideways scrolling.
/// </summary>
public sealed class CloudDownloadUiTests(CloudDownloadServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<CloudDownloadServerFixture>(fixture, playwright), IClassFixture<CloudDownloadServerFixture>
{
    [Fact]
    public async Task An_administrator_downloads_an_index_bundle_and_sees_the_quota()
    {
        await GotoAsync("/admin/plugins/store");
        var cloud = Page.Locator("[data-ui-id='admin.plugins.cloud']");
        await cloud.Locator("[data-ui-id='admin.plugins.cloud.link']").ClickAsync();
        await Expect(cloud.GetByTestId("plugin-cloud-user-code")).ToHaveTextAsync("BCDF-GHJK");
        Fixture.Cloud.ApproveLink();
        await Expect(cloud.GetByTestId("plugin-cloud-link-state")).ToContainTextAsync("Linked to", new() { Timeout = 15_000 });
        await cloud.Locator("[data-ui-id='admin.plugins.cloud.store.refresh']").ClickAsync();

        // No button of a store plugin lists or fetches its package files. The bundle is started like the CLI and the API start it.
        await Expect(cloud.Locator("[data-ui-id='admin.plugins.cloud.store.entry'][data-ui-key='contextindex.npu-acceleration']")).ToBeVisibleAsync();
        await Expect(cloud.Locator("[data-ui-id='admin.plugins.cloud.store.downloads']")).ToHaveCountAsync(0);
        await using (var scope = Fixture.Server.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<CloudService>().StartDownloadAsync(AppServer.AdminScope,
                new CloudDownloadRequest("art_bundle", "contextindex.npu-acceleration"), TestContext.Current.CancellationToken);
        await GotoAsync("/admin/plugins/store");

        // The download runs in the background and ends completed; the quota shows what was used and the credit packs.
        var entry = cloud.Locator("[data-ui-id='admin.plugins.cloud.downloads.entry']").First;
        await Expect(entry.GetByTestId("plugin-cloud-download-status")).ToHaveTextAsync("Completed", new() { Timeout = 20_000 });
        await Expect(entry).ToContainTextAsync("part 3 of 3");
        await cloud.Locator("[data-ui-id='admin.plugins.cloud.downloads.quota']").ClickAsync();
        await Expect(cloud.GetByTestId("plugin-cloud-quota")).ToContainTextAsync("Download quota:");
        await Expect(cloud.GetByTestId("plugin-cloud-topup")).ToContainTextAsync("CHF 5.00 · USD 5.50");
        Assert.Equal(1, Fixture.Cloud.SessionsCreated);

        // Right to left: no sideways scrolling, the entry is still there.
        await SwitchLanguageAsync("ar");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await Expect(cloud.Locator("[data-ui-id='admin.plugins.cloud.downloads.entry']")).ToHaveCountAsync(1);
        var overflow = await Page.EvaluateAsync<double>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(overflow <= 1, $"The page scrolls sideways by {overflow} px in Arabic.");
        await SwitchLanguageAsync("en");

        // Removing the finished download.
        await entry.Locator("[data-ui-id='admin.plugins.cloud.downloads.remove']").ClickAsync();
        await Expect(cloud.Locator("[data-ui-id='admin.plugins.cloud.downloads.entry']")).ToHaveCountAsync(0);
    }
}
