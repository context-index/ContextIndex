// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The figures a plugin adds to the top bar (extension point top-bar-indicators) with a fake contribution that behaves like the GPU plugin
/// (the default GPU, all, chosen ones, none) on the GPUs of every vendor of <see cref="MultiVendorGpuProbe"/>: next to CPU and RAM in the
/// indicator's style, replacing the built-in GPU figure, the memory on hover, the settings dialog on click (saved per user and audited),
/// the System monitor's button when nothing is shown, and the layout at 1280 and 390 px in English and Arabic, light and dark
/// (screenshots with <c>CONTEXTINDEX_E2E_SCREENSHOTS</c>).
/// </summary>
public sealed class TopBarIndicatorTests(TopBarIndicatorTests.TopBarServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<TopBarIndicatorTests.TopBarServerFixture>(fixture, playwright), IClassFixture<TopBarIndicatorTests.TopBarServerFixture>
{
    public const string Key = "e2e.top-bar/gpu";

    public sealed class TopBarServerFixture : SeededServerFixture
    {
        protected override AppServerOptions Options => new()
        {
            ConfigureServices = services =>
            {
                services.AddSingleton<IResourceProbe>(sp => new MultiVendorGpuProbe(new ResourceProbe(sp.GetRequiredService<MonitoringOptions>().SystemMonitor)));
                services.AddSingleton<IExtensionPointResolver>(sp => new WithTopBar(sp.GetRequiredService<ExtensionPointHost>()));
            },
        };
    }

    /// <summary>The host's resolver with the fake contribution selected and licensed for top-bar-indicators.</summary>
    private sealed class WithTopBar(ExtensionPointHost host) : IExtensionPointResolver
    {
        private static readonly FakeGpuTopBar Provider = new();

        public ActiveExtension<T>? Resolve<T>(string point, string? projectId = null) where T : class, IPluginExtension => host.Resolve<T>(point, projectId);

        public IReadOnlyList<ActiveExtension<T>> ResolveAll<T>(string point) where T : class, IPluginExtension =>
            point == PluginExtensionPoints.TopBarIndicators && Provider is T extension
                ? [new ActiveExtension<T>(Key, "e2e.top-bar", "E2E top bar", "1.0.0", extension)]
                : host.ResolveAll<T>(point);

        public void ReportFallback(string point, string key, string reason) => host.ReportFallback(point, key, reason);
    }

    /// <summary>Behaves like the GPU plugin: "show" default / all / selected / none, "devices" for selected; short names.</summary>
    private sealed class FakeGpuTopBar : ITopBarIndicatorProvider
    {
        public string Id => "gpu";
        public string DisplayName => "GPU usage in the top bar";

        private static string Short(string name) => name switch
        {
            "AMD Radeon(TM) 890M Graphics" => "Radeon 890M",
            "NVIDIA GeForce RTX 5080 Laptop GPU" => "RTX 5080",
            "NVIDIA RTX A4000" => "RTX A4000",
            _ => name,
        };

        public Task<TopBarIndicatorResult> GetFiguresAsync(TopBarIndicatorRequest request, CancellationToken cancellationToken)
        {
            var gpus = request.Devices.Where(d => d.Kind == "gpu").ToList();
            var show = request.Settings.GetValueOrDefault("show")?.FirstOrDefault() ?? "default";
            var chosen = request.Settings.GetValueOrDefault("devices") ?? [];
            var shown = show switch
            {
                "all" => gpus,
                "none" => [],
                "selected" => gpus.Where(g => chosen.Contains(g.Key)).ToList(),
                _ => gpus.Take(1).ToList(),
            };
            var seen = new Dictionary<string, int>();
            var labels = gpus.ToDictionary(g => g.Key, g =>
            {
                var label = Short(g.Name);
                seen[label] = seen.GetValueOrDefault(label) + 1;
                return seen[label] == 1 ? label : $"{label} #{seen[label]}";
            });
            return Task.FromResult(new TopBarIndicatorResult(shown.Select(g => new TopBarFigure(g.Key, labels[g.Key], g.UtilizationPercent, null,
                $"{g.Name}: {g.UtilizationPercent:0} % in use · {(g.SharedMemory ? "shared memory" : "memory")} {g.MemoryUsedBytes / 1073741824d:0.0} GB of {g.MemoryTotalBytes / 1073741824d:0.0} GB")).ToList(),
                [TopBarBuiltInFigures.Gpu]));
        }

        public Task<TopBarSettingsForm> GetSettingsAsync(TopBarIndicatorRequest request, CancellationToken cancellationToken)
        {
            var gpus = request.Devices.Where(d => d.Kind == "gpu").ToList();
            return Task.FromResult(new TopBarSettingsForm("GPU usage in the top bar", "Choose which GPUs the top bar shows next to CPU and RAM. Only you see your choice.",
            [
                new TopBarSettingField("show", "Show", TopBarSettingKinds.Choice,
                    [new("default", "The default GPU", "Now: " + gpus[0].Name), new("all", "All GPUs", $"{gpus.Count} GPUs now."), new("selected", "The GPUs I choose"), new("none", "None")],
                    request.Settings.GetValueOrDefault("show") ?? ["default"]),
                new TopBarSettingField("devices", "GPUs", TopBarSettingKinds.MultiSelect, gpus.Select(g => new TopBarSettingOption(g.Key, g.Name, g.DeviceType)).ToList(),
                    request.Settings.GetValueOrDefault("devices") ?? [gpus[0].Key], "Hover over a figure in the top bar for the memory in use.", "show", "selected"),
            ]));
        }
    }

    private Microsoft.Playwright.ILocator Chip => Page.GetByTestId("top-bar-contribution");
    private Microsoft.Playwright.ILocator Settings => Page.GetByTestId("top-bar-settings");

    private static string? Screenshots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    private async Task ChooseAsync(string option)
    {
        await Settings.GetByRole(Microsoft.Playwright.AriaRole.Radio, new() { Name = option }).CheckAsync();
    }

    private async Task SaveAsync()
    {
        await Page.GetByTestId("top-bar-settings-save").ClickAsync();
        await ExpectSnackbarAsync("Top bar settings saved.");
        await Expect(Page.Locator("dialog[open][data-testid=top-bar-settings], [data-testid=top-bar-settings][open]")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task The_plugins_gpu_figures_replace_the_built_in_one_and_each_user_chooses_them_in_the_settings()
    {
        await Page.SetViewportSizeAsync(1280, 900);
        await GotoAsync("/monitoring/system");
        await Expect(Chip).ToBeVisibleAsync();
        // The default GPU (the first one the monitor lists) with its short name and use, next to CPU and RAM; the built-in "GPU x %" is replaced.
        await Expect(Chip.GetByTestId("top-bar-figure")).ToHaveCountAsync(1);
        await Expect(Chip).ToContainTextAsync("Radeon 890M 6 %");
        await Expect(Page.GetByTestId("resource-indicator")).ToContainTextAsync("CPU");
        await Expect(Page.GetByTestId("resource-indicator")).Not.ToContainTextAsync("GPU");
        await Expect(Chip).ToHaveAttributeAsync("title", new System.Text.RegularExpressions.Regex("AMD Radeon\\(TM\\) 890M Graphics: 6 % in use · shared memory"));
        await Expect(Chip).ToHaveAttributeAsync("data-ui-id", "layout.top-bar.resource-indicator.contribution");
        var bar = await Page.Locator(".ci-topbar").BoundingBoxAsync();
        var chip = await Chip.BoundingBoxAsync();
        Assert.True(chip!.Y >= bar!.Y && chip.Y + chip.Height <= bar.Y + bar.Height, "The figure is inside the top bar.");
        await ShootAsync("top-bar-default");

        // All GPUs: four figures, identical cards numbered.
        await Chip.ClickAsync();
        await Expect(Settings).ToBeVisibleAsync();
        await Expect(Settings).ToContainTextAsync("Now: AMD Radeon(TM) 890M Graphics");
        await Expect(Settings.GetByTestId("top-bar-settings-option")).ToHaveCountAsync(0);
        await ShootAsync("top-bar-settings");
        await ChooseAsync("All GPUs");
        await SaveAsync();
        await Expect(Chip.GetByTestId("top-bar-figure")).ToHaveCountAsync(4);
        await Expect(Chip).ToContainTextAsync("RTX 5080 41 %");
        await Expect(Chip).ToContainTextAsync("RTX A4000 #2");
        // Below 1600 px the first figure and "+3" keep the top bar on screen (all of them in the tooltip); wider, every figure.
        await Expect(Chip.GetByTestId("top-bar-figures-more")).ToBeVisibleAsync();
        await Expect(Chip.GetByTestId("top-bar-figures-more")).ToHaveTextAsync("+3");
        await Expect(Chip.GetByTestId("top-bar-figure").Nth(1)).ToBeHiddenAsync();
        await Expect(Chip).ToHaveAttributeAsync("title", new System.Text.RegularExpressions.Regex("NVIDIA RTX A4000: 80 % in use"));
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= innerWidth"), "No horizontal scrolling with four figures.");
        await ShootAsync("top-bar-all");
        await Page.SetViewportSizeAsync(1920, 900);
        await Expect(Chip.GetByTestId("top-bar-figure").Nth(3)).ToBeVisibleAsync();
        await Expect(Chip.GetByTestId("top-bar-figures-more")).ToBeHiddenAsync();
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= innerWidth"), "No horizontal scrolling at 1920 px.");
        await ShootAsync("top-bar-all-1920");
        await Page.SetViewportSizeAsync(1280, 900);

        // The GPUs I choose: the check boxes appear for this choice only.
        await Chip.ClickAsync();
        await ChooseAsync("The GPUs I choose");
        var options = Settings.GetByTestId("top-bar-settings-option");
        await Expect(options).ToHaveCountAsync(4);
        await options.Nth(0).UncheckAsync();
        await options.Nth(1).CheckAsync();
        await ShootAsync("top-bar-settings-selected");
        await SaveAsync();
        await Expect(Chip.GetByTestId("top-bar-figure")).ToHaveCountAsync(1);
        await Expect(Chip).ToContainTextAsync("RTX 5080");

        // None: nothing in the top bar (not even the built-in GPU figure); the System monitor keeps the settings reachable.
        await Chip.ClickAsync();
        await ChooseAsync("None");
        await SaveAsync();
        await Expect(Chip).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("resource-indicator")).Not.ToContainTextAsync("GPU");
        var open = Page.GetByTestId("top-bar-settings-open");
        await Expect(open).ToHaveAttributeAsync("data-ui-key", Key);
        await open.ClickAsync();
        await ChooseAsync("The default GPU");
        await SaveAsync();
        await Expect(Chip).ToContainTextAsync("Radeon 890M");

        // Every change is audited with old → new, for this user only.
        using var scope = Server.Services.CreateScope();
        var audit = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == "top-bar.settings-changed").OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(4, audit.Count);
        Assert.All(audit, a => Assert.Equal((Key, "ui", true), (a.Target, a.Channel, a.ActorId is { Length: > 0 })));
        Assert.Contains("The default GPU (default) → All GPUs (all)", audit[0].Details);
        Assert.Contains("None (none) → The default GPU (default)", audit[3].Details);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_figure_fits_the_top_bar_at_desktop_and_phone_widths_in_english_and_arabic()
    {
        foreach (var language in new[] { "en", "ar" })
        {
            await Page.SetViewportSizeAsync(1280, 900);
            await GotoAsync("/");
            if (language != "en") await SwitchLanguageAsync(language);
            foreach (var (width, height) in new[] { (1280, 900), (390, 844) })
            {
                await Page.SetViewportSizeAsync(width, height);
                await GotoAsync("/monitoring/system");
                await Expect(Chip).ToBeVisibleAsync();
                var layout = await Page.EvaluateAsync<double[]>("""
                    () => {
                        const bar = document.querySelector('.ci-topbar').getBoundingClientRect();
                        const chip = document.querySelector('[data-testid=top-bar-contribution]').getBoundingClientRect();
                        return [document.documentElement.scrollWidth, innerWidth, chip.left, chip.right, bar.top, bar.bottom, chip.top, chip.bottom];
                    }
                    """);
                Assert.True(layout[0] <= layout[1], $"{language} {width}px: no horizontal scrolling ({layout[0]} > {layout[1]}).");
                Assert.True(layout[2] >= 0 && layout[3] <= layout[1], $"{language} {width}px: the figure is on screen.");
                Assert.True(layout[6] >= layout[4] - 1 && layout[7] <= layout[5] + 1, $"{language} {width}px: the figure is inside the top bar.");
                // Phones: the icon only (the figures are in the tooltip and the accessible name); desktops: the figures.
                if (width < 1280) await Expect(Chip.Locator(".ci-sysind-text")).ToBeHiddenAsync();
                else await Expect(Chip.Locator(".ci-sysind-text")).ToBeVisibleAsync();
                await ShootAsync($"top-bar-{language}-{width}");
                await Chip.ClickAsync();
                await Expect(Settings).ToBeVisibleAsync();
                await ShootAsync($"top-bar-settings-{language}-{width}");
                await Page.GetByTestId("top-bar-settings-cancel").ClickAsync();
                await Expect(Page.Locator("dialog[open]")).ToHaveCountAsync(0);
            }
        }
        await AssertHealthyAsync();
    }

    /// <summary>The page in light and dark (only with <c>CONTEXTINDEX_E2E_SCREENSHOTS</c>; never documentation screenshots).</summary>
    private async Task ShootAsync(string name)
    {
        if (Screenshots is not { } directory) return;
        Directory.CreateDirectory(directory);
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(300);
            await Page.ScreenshotAsync(new() { Path = Path.Combine(directory, $"{name}-{theme}.png") });
        }
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", "light");
    }
}
