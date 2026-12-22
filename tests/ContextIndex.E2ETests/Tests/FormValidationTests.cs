// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Field-level validation in the browser: the project wizard highlights the exact empty folder row, its section and its
/// step, the summary links move the focus to the field, "Remove empty folder" fixes the problem; the error state is drawn
/// with the error token in both themes and on the start edge in Arabic (right-to-left); server-side settings errors are
/// shown at the field they concern.
/// </summary>
public sealed class FormValidationTests(ServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ServerFixture>(fixture, playwright), IClassFixture<ServerFixture>
{
    private ILocator Next => Page.GetByRole(AriaRole.Button, new() { Name = "Next", Exact = true });

    /// <summary>Opens the wizard's sources step with a valid code folder and a valid documentation folder.</summary>
    private async Task OpenSourcesStepAsync(string name)
    {
        var code = Server.CopyExample("shop-system", $"{name}-code");
        var docs = Server.CopyExample("legacy-docs", $"{name}-docs");
        await GotoAsync("/projects/new");
        await Page.GetByLabel("Name", new() { Exact = true }).FillAsync(name);
        await Next.ClickAsync();
        await Expect(Page.GetByTestId("folders-code")).ToBeVisibleAsync();
        foreach (var (label, path) in new[] { ("Code folder 1: server path", code), ("Documentation folder 1: server path", docs) })
        {
            var field = Page.GetByLabel(label, new() { Exact = true });
            await field.FillAsync(path);
            await field.PressAsync("Tab");
        }
        await Expect(Page.Locator("[data-testid=path-input][data-state=ok]")).ToHaveCountAsync(2);
    }

    [Fact]
    public async Task An_empty_documentation_folder_is_highlighted_linked_focused_and_removed()
    {
        await OpenSourcesStepAsync("Validation Demo");
        var documentation = Page.GetByTestId("folders-documentation");
        await documentation.GetByRole(AriaRole.Button, new() { Name = "Add folder" }).ClickAsync();
        var emptyPath = Page.GetByLabel("Documentation folder 2: server path", new() { Exact = true });
        await Expect(emptyPath).ToBeVisibleAsync();
        // Nothing is flagged before the administrator tries to continue.
        await Expect(Page.GetByTestId("validation-summary")).ToHaveCountAsync(0);
        await Expect(documentation).Not.ToHaveAttributeAsync("data-invalid", "true");

        await Next.ClickAsync();

        // The summary names the problem; the exact row, its path field, its section and the step are highlighted.
        var summary = Page.GetByTestId("validation-summary");
        await Expect(summary).ToBeVisibleAsync();
        await Expect(summary.GetByRole(AriaRole.Alert)).ToContainTextAsync("1 problem needs your attention");
        await Expect(summary).ToContainTextAsync("Documentation folder 2: server path: Enter a path for this folder or remove it.");
        await Expect(documentation).ToHaveAttributeAsync("data-invalid", "true");
        await Expect(documentation.GetByTestId("section-problems")).ToHaveTextAsync("1 problem");
        await Expect(Page.GetByTestId("folders-code")).Not.ToHaveAttributeAsync("data-invalid", "true");
        var row = documentation.GetByTestId("source-folder-row").Nth(1);
        await Expect(row).ToHaveAttributeAsync("data-invalid", "true");
        await Expect(documentation.GetByTestId("source-folder-row").Nth(0)).Not.ToHaveAttributeAsync("data-invalid", "true");
        await Expect(row).ToBeInViewportAsync();
        await Expect(emptyPath).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(emptyPath).ToHaveAccessibleDescriptionAsync(new System.Text.RegularExpressions.Regex("Enter a path for this folder or remove it\\."));
        await Expect(Page.Locator(".ci-step").Nth(1)).ToHaveAttributeAsync("data-invalid", "true");
        await Expect(Page.Locator(".ci-step").Nth(1)).ToContainTextAsync("Needs attention");
        // The focus moved to the field.
        await Expect(emptyPath).ToBeFocusedAsync();
        await SaveScreenshotsAsync("wizard-empty-folder");

        // The summary link scrolls to the field and focuses it again.
        await Page.GetByLabel("Code folder 1: server path", new() { Exact = true }).FocusAsync();
        await Page.Mouse.WheelAsync(0, -2000);
        await summary.GetByTestId("validation-link").ClickAsync();
        await Expect(emptyPath).ToBeFocusedAsync();
        await Expect(emptyPath).ToBeInViewportAsync();

        // "Remove empty folder" fixes it.
        await row.GetByTestId("remove-empty-folder").ClickAsync();
        await Expect(documentation.GetByTestId("source-folder-row")).ToHaveCountAsync(1);
        await Expect(summary).ToHaveCountAsync(0);
        await Expect(documentation).Not.ToHaveAttributeAsync("data-invalid", "true");
        await Expect(Page.Locator(".ci-step").Nth(1)).Not.ToHaveAttributeAsync("data-invalid", "true");
        await Next.ClickAsync();
        await Expect(Page.GetByTestId("project-schedule")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_error_state_uses_the_error_token_in_both_themes_and_the_start_edge_in_arabic()
    {
        await OpenSourcesStepAsync("Theme Demo");
        await Page.GetByTestId("folders-documentation").GetByRole(AriaRole.Button, new() { Name = "Add folder" }).ClickAsync();
        await Next.ClickAsync();
        var section = Page.GetByTestId("folders-documentation");
        await Expect(section).ToHaveAttributeAsync("data-invalid", "true");
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            // The section border, the start-edge marker and the row's bar are drawn with --ci-error of the theme.
            var colors = await section.EvaluateAsync<string[]>("""
                s => {
                    const probe = document.createElement("span");
                    probe.style.color = "var(--ci-error)";
                    s.appendChild(probe);
                    const error = getComputedStyle(probe).color;
                    probe.remove();
                    const row = s.querySelector("[data-testid=source-folder-row][data-invalid=true]");
                    return [error, getComputedStyle(s).borderTopColor, getComputedStyle(s, "::after").backgroundColor, getComputedStyle(row).borderInlineStartColor];
                }
                """);
            Assert.Equal(colors[0], colors[1]);
            Assert.Equal(colors[0], colors[2]);
            Assert.Equal(colors[0], colors[3]);
        }

        // Arabic: the summary is translated and the marker sits on the start (right) edge.
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fprojects%2Fnew");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await Page.GetByRole(AriaRole.Button, new() { Name = "التالي", Exact = true }).ClickAsync();
        var summary = Page.GetByTestId("validation-summary");
        await Expect(summary).ToContainTextAsync("مشكلتان تحتاجان إلى انتباهك");
        var details = Page.GetByTestId("wizard-details");
        await Expect(details).ToHaveAttributeAsync("data-invalid", "true");
        var marker = await details.EvaluateAsync<double[]>("""
            s => { const r = s.getBoundingClientRect(); const a = getComputedStyle(s, "::after"); return [parseFloat(a.right), parseFloat(a.left), r.width]; }
            """);
        Assert.Equal(-1, marker[0]);
        await Expect(Page.Locator("#project-name")).ToBeFocusedAsync();
        await SaveScreenshotsAsync("wizard-arabic");
        await Page.SetViewportSizeAsync(390, 844);
        Assert.False(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth + 1"), "The page scrolls horizontally at 390 px.");
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await WaitForInteractiveAsync();
    }

    [Fact]
    public async Task Settings_errors_from_the_server_are_shown_at_the_field_they_concern()
    {
        await GotoAsync("/admin/settings?tab=indexing-search");
        var defaultSize = Page.GetByLabel("Default page size");
        await defaultSize.FillAsync("20");
        await Page.GetByLabel("Maximum page size").FillAsync("10");
        await Page.GetByLabel("Maximum page size").PressAsync("Tab");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();

        await Expect(defaultSize).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(defaultSize).ToBeFocusedAsync();
        await Expect(Page.GetByLabel("Maximum page size")).Not.ToHaveAttributeAsync("aria-invalid", "true");
        var summary = Page.GetByTestId("validation-summary");
        await Expect(summary.GetByTestId("validation-link")).ToHaveCountAsync(1);
        await Expect(summary.GetByTestId("validation-link")).ToContainTextAsync("Default page size:");
        await Expect(Page.Locator("section[data-invalid=true]")).ToHaveCountAsync(1);
        await SaveScreenshotsAsync("settings-field-error");

        await defaultSize.FillAsync("10");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await ExpectSnackbarAsync("Settings saved.");
        await Expect(summary).ToHaveCountAsync(0);
        await Expect(defaultSize).Not.ToHaveAttributeAsync("aria-invalid", "true");
    }

    /// <summary>Light and dark screenshots when CONTEXTINDEX_E2E_SCREENSHOTS names a folder.</summary>
    private async Task SaveScreenshotsAsync(string name)
    {
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        var current = await Page.EvaluateAsync<string>("() => window.ci.theme.get()");
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(300);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory, $"{name}-{theme}.png"), FullPage = true });
        }
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", current);
    }
}
