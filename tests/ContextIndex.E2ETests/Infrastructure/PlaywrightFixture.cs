// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
[assembly: AssemblyFixture(typeof(ContextIndex.E2ETests.Infrastructure.PlaywrightFixture))]

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>One Playwright driver and headless Chromium for the whole test assembly.</summary>
public sealed class PlaywrightFixture : IAsyncLifetime
{
    private IPlaywright? playwright;
    private IBrowser? browser;

    public IBrowser Browser => browser ?? throw new InvalidOperationException(UnavailableReason ?? "Browser not started.");

    /// <summary>Set when Chromium could not be launched (browsers not installed); browser tests then fail with this message.</summary>
    public string? UnavailableReason { get; private set; }

    public async ValueTask InitializeAsync()
    {
        Assertions.SetDefaultExpectTimeout(15_000);
        playwright = await Playwright.CreateAsync();
        try
        {
            browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_HEADED") != "1",
            });
        }
        catch (PlaywrightException ex)
        {
            UnavailableReason = "Chromium for Playwright is not installed. Build the test project and run " +
                                "'pwsh tests/ContextIndex.E2ETests/bin/Debug/net11.0/playwright.ps1 install chromium'. Details: " + ex.Message;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (browser is not null) await browser.DisposeAsync();
        playwright?.Dispose();
    }
}
