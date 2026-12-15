// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using Microsoft.Playwright;

namespace ContextIndex.Showcase;

public static class Capture
{
    public const float Scale = 2;

    /// <summary>Extra Chromium arguments, separated by spaces (for example the GPU flags of an out-of-tree render mode).</summary>
    public const string BrowserArgsVariable = "CONTEXTINDEX_SHOWCASE_BROWSER_ARGS";

    /// <summary>Playwright browser channel (for example <c>chromium</c> for the full headless browser); empty = the default shell.</summary>
    public const string BrowserChannelVariable = "CONTEXTINDEX_SHOWCASE_BROWSER_CHANNEL";

    /// <summary><c>1</c> = stop when Chromium draws in software although a GPU was asked for.</summary>
    public const string RequireGpuVariable = "CONTEXTINDEX_SHOWCASE_REQUIRE_GPU";

    /// <summary>Launch options of every capture browser: headless; the defaults stay the deterministic software baseline.</summary>
    public static BrowserTypeLaunchOptions LaunchOptions()
    {
        var args = Environment.GetEnvironmentVariable(BrowserArgsVariable)?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var channel = Environment.GetEnvironmentVariable(BrowserChannelVariable);
        return new BrowserTypeLaunchOptions
        {
            Headless = true,
            Args = args is { Length: > 0 } ? args : null,
            Channel = string.IsNullOrWhiteSpace(channel) ? null : channel,
        };
    }

    /// <summary>
    /// Logs how Chromium renders (<c>chrome://gpu</c>: hardware or software). With <see cref="RequireGpuVariable"/> = 1 it throws
    /// when the browser fell back to software, so a GPU run never silently produces software images.
    /// </summary>
    public static async Task ReportRendererAsync(IBrowser browser, Action<string> log)
    {
        var args = Environment.GetEnvironmentVariable(BrowserArgsVariable);
        var require = Environment.GetEnvironmentVariable(RequireGpuVariable) == "1";
        if (string.IsNullOrWhiteSpace(args) && !require) return;
        await using var context = await browser.NewContextAsync();
        var page = await context.NewPageAsync();
        await page.GotoAsync("chrome://gpu");
        var text = await page.InnerTextAsync("body");
        var lines = text.Split('\n', StringSplitOptions.TrimEntries)
            .Where(l => l.StartsWith("Canvas:", StringComparison.Ordinal) || l.StartsWith("Rasterization:", StringComparison.Ordinal)
                || l.StartsWith("GL_RENDERER", StringComparison.Ordinal) || l.StartsWith("Compositing:", StringComparison.Ordinal)).ToArray();
        foreach (var line in lines) log("renderer: " + line);
        var software = text.Contains("SwiftShader", StringComparison.OrdinalIgnoreCase) || lines.Any(l => l.Contains("Software only", StringComparison.OrdinalIgnoreCase));
        log("renderer: " + (software ? "SOFTWARE" : "hardware"));
        if (require && software) throw new InvalidOperationException("The browser draws in software but " + RequireGpuVariable + "=1: check the GPU arguments and the driver.");
    }
}
