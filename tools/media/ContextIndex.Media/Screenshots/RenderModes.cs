// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Media.Screenshots;

/// <summary>
/// <c>media regenerate --render-mode software|gpu</c>: how the generator's Chromium draws. Software (the default) is the deterministic
/// baseline. The mode reaches tools/showcase through environment variables; the registry records it per published image
/// (<see cref="VariantEntry.Renderer"/>, absent means software) and the run journal per run.
/// </summary>
public static class RenderModes
{
    public const string Software = "software";
    public const string Gpu = "gpu";

    /// <summary>Extra Chromium arguments, separated by spaces (read by tools/showcase).</summary>
    public const string BrowserArgsVariable = "CONTEXTINDEX_SHOWCASE_BROWSER_ARGS";
    /// <summary>Playwright browser channel (read by tools/showcase).</summary>
    public const string BrowserChannelVariable = "CONTEXTINDEX_SHOWCASE_BROWSER_CHANNEL";
    /// <summary><c>1</c>: the generator stops when Chromium draws in software (read by tools/showcase).</summary>
    public const string RequireGpuVariable = "CONTEXTINDEX_SHOWCASE_REQUIRE_GPU";

    public static string Parse(string? value) => value switch
    {
        null or Software => Software,
        Gpu => Gpu,
        _ => throw new ArgumentException($"--render-mode '{value}': use {Software} or {Gpu}"),
    };

    /// <summary>The form the registry and the journal store: null for software, so existing entries stay as they are.</summary>
    public static string? Recorded(string mode) => mode == Software ? null : mode;

    /// <summary>
    /// The variables of the generator's process; a null value removes the variable. Software removes all three, so a variable left in
    /// the shell cannot produce GPU images that the registry records as software.
    /// </summary>
    public static IReadOnlyDictionary<string, string?> GeneratorEnvironment(string mode, bool windows, bool linux)
    {
        string? args = null;
        if (mode == Gpu)
        {
            // ANGLE backend per platform: Direct3D 11 on Windows; Vulkan without a window surface on Linux (headless).
            var angle = windows ? "--use-angle=d3d11"
                : linux ? "--use-angle=vulkan --enable-features=Vulkan --disable-vulkan-surface"
                : throw new InvalidOperationException("--render-mode gpu supports Windows and Linux only");
            args = angle + " --enable-gpu-rasterization --ignore-gpu-blocklist";
        }
        return new Dictionary<string, string?>
        {
            [BrowserArgsVariable] = args,
            // The full headless browser: the default headless shell has no GPU process.
            [BrowserChannelVariable] = args is null ? null : "chromium",
            [RequireGpuVariable] = args is null ? null : "1",
        };
    }

    /// <summary>
    /// Whether Chromium's GPU report means software drawing: no GPU rasterization, a software GL implementation (SwiftShader, the
    /// Windows WARP driver, Mesa llvmpipe), or a report without these values (unknown counts as software).
    /// </summary>
    public static bool IsSoftware(string? glRenderer, string? rasterization) =>
        string.IsNullOrWhiteSpace(glRenderer)
        || rasterization?.StartsWith("enabled", StringComparison.Ordinal) != true
        || new[] { "SwiftShader", "Microsoft Basic Render", "llvmpipe", "softpipe" }.Any(name => glRenderer.Contains(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The published images of one screenshot per renderer; more than one entry means its set mixes renderers.</summary>
    public static IReadOnlyDictionary<string, int> Count(IEnumerable<VariantEntry> variants) =>
        variants.Where(v => v.Sha256 is not null).GroupBy(v => v.Renderer ?? Software, StringComparer.Ordinal)
            .OrderBy(g => g.Key == Software ? 0 : 1).ThenBy(g => g.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
}
