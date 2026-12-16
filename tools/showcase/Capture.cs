// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Media.Screenshots;
using Microsoft.Playwright;

namespace ContextIndex.Showcase;

public static class Capture
{
    public const float Scale = 2;

    /// <summary>Extra Chromium arguments, separated by spaces (for example the GPU flags of an out-of-tree render mode).</summary>
    public const string BrowserArgsVariable = RenderModes.BrowserArgsVariable;

    /// <summary>Playwright browser channel (for example <c>chromium</c> for the full headless browser); empty = the default shell.</summary>
    public const string BrowserChannelVariable = RenderModes.BrowserChannelVariable;

    /// <summary><c>1</c> = stop when Chromium draws in software although a GPU was asked for.</summary>
    public const string RequireGpuVariable = RenderModes.RequireGpuVariable;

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
    /// Logs how Chromium renders (CDP <c>SystemInfo.getInfo</c>, the data behind <c>chrome://gpu</c>: hardware or software). With
    /// <see cref="RequireGpuVariable"/> = 1 it throws when the browser fell back to software, so a GPU run never silently produces
    /// software images.
    /// </summary>
    public static async Task ReportRendererAsync(IBrowser browser, Action<string> log)
    {
        var args = Environment.GetEnvironmentVariable(BrowserArgsVariable);
        var require = Environment.GetEnvironmentVariable(RequireGpuVariable) == "1";
        if (string.IsNullOrWhiteSpace(args) && !require) return;
        var session = await browser.NewBrowserCDPSessionAsync();
        var gpu = (await session.SendAsync("SystemInfo.getInfo"))!.Value.GetProperty("gpu");
        await session.DetachAsync();
        var renderer = Text(gpu, "auxAttributes", "glRenderer");
        var rasterization = Text(gpu, "featureStatus", "rasterization");
        var software = RenderModes.IsSoftware(renderer, rasterization);
        log($"renderer: {(software ? "SOFTWARE" : "hardware")} ({renderer ?? "unknown"}; rasterization {rasterization ?? "unknown"}, "
            + $"canvas {Text(gpu, "featureStatus", "2d_canvas")}, compositing {Text(gpu, "featureStatus", "gpu_compositing")})");
        if (require && software) throw new InvalidOperationException("The browser draws in software but " + RequireGpuVariable + "=1: check the GPU arguments and the driver.");
    }

    private static string? Text(System.Text.Json.JsonElement gpu, string group, string name) =>
        gpu.TryGetProperty(group, out var values) && values.TryGetProperty(name, out var value) ? value.ToString() : null;
}
