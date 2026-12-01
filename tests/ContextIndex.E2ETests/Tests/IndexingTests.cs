// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Resources;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Projects;
using ContextIndex.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>Projects for the indexing tests (none indexed at start, except where a test needs it).</summary>
public sealed class IndexingServerFixture : ServerFixture
{
    public const int LargeCorpusFiles = 2500;

    protected override async Task SeedAsync(AppServer app)
    {
        await app.CreateProjectAsync("shop", "Shop system", ("code", app.CopyExample("shop-system"), SourceKind.Mixed));
        await app.CreateProjectAsync("rebuild", "Rebuild me", ("code", app.CopyExample("shop-system", "rebuild"), SourceKind.Mixed));

        // A corpus large enough that a run is observable (live progress, cancellation).
        var large = Path.Combine(app.Root, "sources", "large");
        for (var i = 0; i < LargeCorpusFiles; i++)
        {
            var directory = Path.Combine(large, $"area{i % 25:00}");
            Directory.CreateDirectory(directory);
            var text = new StringBuilder($"# {i}. Topic {i}\n\n");
            for (var section = 1; section <= 6; section++)
                text.Append($"## {i}.{section} Section {section}\n\nThe order service {i} writes invoices, shipments and customer records for chapter {section}.\nSee also topic {(i + 1) % LargeCorpusFiles}.\n\n");
            await File.WriteAllTextAsync(Path.Combine(directory, $"topic-{i:0000}.md"), text.ToString());
        }
        await app.CreateProjectAsync("large", "Large corpus", ("docs", large, SourceKind.Documentation));

        // Diagnostics: a binary file (info) and a project whose only folder is disabled (warning).
        var diag = app.CopyExample("legacy-docs", "diag");
        await File.WriteAllBytesAsync(Path.Combine(diag, "broken.md"), [0x00, 0x01, 0x02, 0xFF, 0x00, 0x7F, 0x00, 0x00]);
        await app.CreateProjectAsync("diag", "Diagnostics", ("docs", diag, SourceKind.Documentation));
        var disabled = app.CopyExample("legacy-docs", "disabled");
        await app.CreateProjectAsync("nofolders", "No enabled folders", ("docs", disabled, SourceKind.Documentation));
        await app.WithScopeAsync(async sp =>
        {
            var projects = sp.GetRequiredService<ProjectService>();
            var project = (await projects.GetAsync(AppServer.AdminScope, "nofolders"))!;
            project.Folders[0].Enabled = false;
            await projects.UpdateAsync(AppServer.AdminScope, project);
        });
        // A folder that disappears after configuration: the scan fails (error).
        var gone = app.CopyExample("legacy-docs", "gone");
        await app.CreateProjectAsync("gone", "Gone folder", ("docs", gone, SourceKind.Documentation));
        Directory.Delete(gone, recursive: true);
        await app.IndexAndWaitAsync("gone");
        await app.IndexAndWaitAsync("diag");
        await app.IndexAndWaitAsync("nofolders");

        // A folder whose limit (1 KB) skips its 3 KB file: listed with its reason and a one-click raise.
        var limits = Path.Combine(app.Root, "sources", "limits");
        Directory.CreateDirectory(limits);
        await File.WriteAllTextAsync(Path.Combine(limits, "small.md"), "# Small\n\nfits\n");
        await File.WriteAllTextAsync(Path.Combine(limits, "handbook.md"), "# Handbook\n\n" + new string('x', 3000) + "\n");
        await app.CreateProjectAsync("limits", "File limits", ("docs", limits, SourceKind.Documentation));
        await app.WithScopeAsync(async sp =>
        {
            var projects = sp.GetRequiredService<ProjectService>();
            var project = (await projects.GetAsync(AppServer.AdminScope, "limits"))!;
            await projects.SetFileSizeLimitAsync(AppServer.AdminScope, "limits", project.Folders[0].Id, 1);
        });
        LimitsRun = await app.IndexAndWaitAsync("limits");
    }

    /// <summary>The run of the "limits" project that skipped handbook.md for its size.</summary>
    public IndexRun? LimitsRun { get; private set; }
}

/// <summary>Indexing from the UI: live progress, run history, diagnostics, full rebuild and cancellation.</summary>
public sealed class IndexingTests(IndexingServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<IndexingServerFixture>(fixture, playwright), IClassFixture<IndexingServerFixture>
{
    [Fact]
    public async Task Index_now_runs_the_project_and_the_run_appears_in_the_history()
    {
        await GotoAsync("/projects/shop");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Index now" }).ClickAsync();
        await ExpectSnackbarAsync("Indexing of Shop system queued.");

        await OpenTabAsync("projects.id", "indexing");
        var runs = Page.GetByTestId("runs-table");
        await Expect(runs.Locator("tbody tr").First).ToContainTextAsync("Succeeded", new() { Timeout = 60_000 });
        await Expect(runs.Locator("tbody tr").First).ToContainTextAsync("Manual");
        await Expect(runs.Locator("tbody tr").First).ToContainTextAsync("Administrator");
        // Statistics refresh when the run completes (live update, no reload).
        await OpenTabAsync("projects.id", "overview");
        await Expect(Page.Locator(".ci-stat").Filter(new() { HasText = "Documents" }).First.Locator(".ci-stat-value")).Not.ToHaveTextAsync(new Regex("^\\s*0\\s*$"));

        await GotoAsync("/indexing?project=shop");
        var history = Page.GetByTestId("runs-table");
        var row = history.Locator("tbody tr").Filter(new() { HasText = "shop" }).First;
        await Expect(row).ToContainTextAsync("Succeeded");
        await Expect(Page.GetByTestId("project-status-table").Locator("tbody tr").Filter(new() { HasText = "shop" })).ToContainTextAsync("Succeeded");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Large_run_shows_live_progress_and_can_be_cancelled()
    {
        await GotoAsync("/indexing");
        await Expect(Page.GetByText("No indexing run is active.")).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Index large now" }).ClickAsync();
        // No toast assertion here: toasts expire after 6 s on the server, and on loaded CI runners the browser can render this one
        // too late to observe it. The state below (live progress, then "Cancelled" in the history) is what the test verifies;
        // toasts are covered by the other tests.

        // Live progress pushed from the server: phase, file counter and percentage change while the run is active.
        var progress = LiveProgress();
        await Expect(progress).ToBeVisibleAsync();
        await Expect(progress).ToContainTextAsync(new Regex($"[1-9][0-9,]* / {IndexingServerFixture.LargeCorpusFiles.ToString("N0", CultureInfo.GetCultureInfo("en"))} files"), new() { Timeout = 60_000 });
        // Every stage of the pipeline has its bar, in its order, while the run works (not only the stages working right now).
        await Expect(progress.Locator("li.ci-stage")).ToHaveCountAsync(IndexStages.All.Count);
        Assert.Equal(IndexStages.All, await progress.Locator("li.ci-stage").EvaluateAllAsync<string[]>("rows => rows.map(r => r.dataset.uiKey)"));
        var first = await progress.InnerTextAsync();
        await EventuallyAsync(() => progress.InnerTextAsync(), text => text != first, "progress to advance");

        await progress.GetByRole(AriaRole.Button, new() { Name = "Cancel run" }).ClickAsync();
        await Expect(Page.GetByText("No indexing run is active.")).ToBeVisibleAsync(new() { Timeout = 60_000 });
        var row = Page.GetByTestId("runs-table").Locator("tbody tr").Filter(new() { HasText = "large" }).First;
        await Expect(row).ToContainTextAsync("Cancelled", new() { Timeout = 30_000 });
        // The cancelled run keeps its view with every stage bar: the stages that were working are stopped, none is removed.
        var finished = await OpenFinishedRunAsync("[data-ui-key=large]");
        await Expect(finished).ToHaveAttributeAsync("data-outcome", "Cancelled");
        await Expect(finished.Locator("li.ci-stage")).ToHaveCountAsync(IndexStages.All.Count);
        await Expect(finished.Locator("li.ci-stage[data-state=running]")).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    /// <summary>The live view of the running run ("Indexing now" also keeps the views of runs that ended, below it).</summary>
    private ILocator LiveProgress() => Page.GetByTestId("indexing-now").Locator("[role=status] [data-testid=index-progress]");

    private static readonly ResourceManager Resources = new("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);

    private static string Arabic(string key, params object[] args) =>
        string.Format(UiLanguages.FormattingCulture("ar"), Resources.GetString(key, CultureInfo.GetCultureInfo("ar"))!, args);

    /// <summary>
    /// The indexer reports its progress on a worker thread with the server's culture. Every live re-render of the page (the progress, the
    /// sidebar's badge, the history after the run) keeps the user's Arabic texts and formats instead of switching to the worker's.
    /// </summary>
    [Fact]
    public async Task Live_progress_keeps_the_arabic_page_in_arabic()
    {
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Findexing");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", "ar");
        var heading = Page.GetByRole(AriaRole.Heading, new() { Name = Arabic("Indexing"), Level = 1 });
        await Expect(heading).ToBeVisibleAsync();
        await Expect(Page.GetByText(Arabic("NothingIndexing"))).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = Arabic("IndexNowFor", "large") }).ClickAsync();

        var progress = LiveProgress();
        var arabic = CultureInfo.GetCultureInfo("ar");
        // The total picks its plural form (FilesProgress is an ICU plural text); the done count stays a placeholder.
        var template = ContextIndex.Web.Localization.PluralFormat.Resolve(arabic, "ar", Resources.GetString("FilesProgress", arabic)!,
            [1, IndexingServerFixture.LargeCorpusFiles]);
        // The counts use the Arabic formatting culture's digit grouping (like the stage rows).
        var formatting = UiLanguages.FormattingCulture("ar");
        var files = new Regex(Regex.Escape(template).Replace(@"\{0}", "[1-9][0-9" + Regex.Escape(formatting.NumberFormat.NumberGroupSeparator) + "]*")
            .Replace(@"\{1}", Regex.Escape(IndexingServerFixture.LargeCorpusFiles.ToString("N0", formatting))));
        await Expect(progress).ToContainTextAsync(files, new() { Timeout = 60_000 });
        var first = await progress.InnerTextAsync();
        // Several pushed updates: each one renders Arabic (the English "files" would be the worker thread's culture).
        for (var i = 0; i < 3; i++)
        {
            var before = await progress.InnerTextAsync();
            await EventuallyAsync(() => progress.InnerTextAsync(), text => text != before, "progress to advance");
            await Expect(progress).ToContainTextAsync(files);
            await Expect(progress).Not.ToContainTextAsync("files");
            await Expect(heading).ToBeVisibleAsync();
            await Expect(Page.Locator("[data-ui-id='layout.sidebar'] a[href='/indexing'] [data-ui-id='layout.sidebar.badges'][data-ui-key='/indexing']")).ToHaveTextAsync(Arabic("RunningCount", 1));
        }
        Assert.NotEqual(first, await progress.InnerTextAsync());

        await progress.GetByRole(AriaRole.Button, new() { Name = Arabic("CancelRun") }).ClickAsync();
        await Expect(Page.GetByText(Arabic("NothingIndexing"))).ToBeVisibleAsync(new() { Timeout = 60_000 });
        // The history refreshed by the completion event: Arabic headings and 24-hour times, no "AM"/"PM".
        await Expect(heading).ToBeVisibleAsync();
        var history = Page.GetByTestId("runs-table");
        await Expect(history.Locator("tbody tr").First).ToBeVisibleAsync();
        await Expect(history).Not.ToContainTextAsync(new Regex(@"\b(AM|PM)\b"));
        await Expect(Page.GetByTestId("run-history")).ToContainTextAsync(Arabic("RunHistory"));
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_file_skipped_for_its_size_is_listed_and_one_click_raises_the_folder_limit()
    {
        var run = Assert.IsType<IndexRun>(Fixture.LimitsRun);
        await GotoAsync("/indexing/runs/" + run.Id);
        var panel = Page.Locator("[data-ui-id='indexing.runs.run-id.file-limits']");
        await Expect(panel).ToBeVisibleAsync();
        await Expect(panel.GetByTestId("file-limits-reason-size")).ToContainTextAsync("Too large");
        await Expect(panel.GetByTestId("file-limits-files")).ToContainTextAsync("docs/handbook.md");
        await Expect(panel.GetByTestId("file-limits-files")).ToContainTextAsync("is larger than the maximum file size of 1 KB (the folder limit)");
        await Expect(panel.GetByTestId("file-limits-folders")).ToContainTextAsync("Set for this folder");

        var raise = panel.Locator("[data-ui-id='indexing.runs.run-id.file-limits.raise'][data-ui-key='docs']");
        await Expect(raise).ToHaveTextAsync("Raise to 1 MB");
        await raise.ClickAsync();
        await Expect(Dialog.GetByText("Raise the maximum file size of folder 'docs' from 1 KB to 1 MB?", new() { Exact = false })).ToBeVisibleAsync();
        await ConfirmDialogAsync("Raise to 1 MB");
        await ExpectSnackbarAsync("The maximum file size of folder 'docs' was raised.");
        await Expect(panel.GetByTestId("file-limits-raised")).ToContainTextAsync("Folder 'docs' now indexes files up to 1 MB.");
        // The folder's limit is the new one; the raise is audited.
        await Expect(panel.GetByTestId("file-limits-folders")).ToContainTextAsync("1 MB");
        var audited = await Server.WithScopeAsync(sp => sp.GetRequiredService<ContextIndex.Modules.Identity.IIdentityDb>().AuditEvents
            .Where(a => a.Action == "project.file-size-limit-changed" && a.Target == "limits").Select(a => a.Details).ToListAsync());
        Assert.Contains("Maximum file size of the folder docs: 1 KB → 1 MB", audited);

        // The project's quality tab lists the same run.
        await GotoAsync("/projects/limits/statistics?tab=quality");
        await Expect(Page.Locator("[data-ui-id='projects.id.statistics.quality.file-limits']")).ToContainTextAsync("docs/handbook.md");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Full_rebuild_asks_for_confirmation_and_rebuilds()
    {
        await Server.IndexAndWaitAsync("rebuild");
        await GotoAsync("/projects/rebuild");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Full rebuild" }).ClickAsync();
        await Expect(Dialog.GetByText("Re-read, re-analyze and re-embed every file", new() { Exact = false })).ToBeVisibleAsync();
        await ConfirmDialogAsync("Cancel");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Full rebuild" }).ClickAsync();
        await ConfirmDialogAsync("Full rebuild");
        await ExpectSnackbarAsync("Indexing of Rebuild me queued.");

        await OpenTabAsync("projects.id", "indexing");
        var latest = Page.GetByTestId("runs-table").Locator("tbody tr").First;
        await Expect(latest).ToContainTextAsync("Full rebuild");
        await Expect(latest).ToContainTextAsync("Succeeded", new() { Timeout = 60_000 });
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Diagnostics_can_be_filtered_by_severity_project_and_run()
    {
        await GotoAsync("/indexing");
        var diagnostics = Page.GetByTestId("diagnostics-table");

        // Default: warnings and errors (errors were hidden before: severity is stored as text).
        await Expect(diagnostics).ToContainTextAsync("The project has no enabled source folders.");
        await Expect(diagnostics.Locator("tbody tr").Filter(new() { HasText = "gone" }).First).ToContainTextAsync("Error");
        await Expect(diagnostics.GetByText("Skipped binary file.")).ToHaveCountAsync(0);

        await SelectAsync("Minimum severity", "Info");
        await Expect(diagnostics.GetByText("Skipped binary file.")).ToBeVisibleAsync();
        await Expect(diagnostics.Locator("tbody tr").Filter(new() { HasText = "broken.md" })).ToContainTextAsync("diag");

        await SelectAsync("Minimum severity", "Error");
        await Expect(diagnostics.Locator("tbody tr").Filter(new() { HasText = "gone" }).First).ToBeVisibleAsync();
        await Expect(diagnostics.GetByText("The project has no enabled source folders.")).ToHaveCountAsync(0);
        await Expect(diagnostics.GetByText("Skipped binary file.")).ToHaveCountAsync(0);
        // The project status table counts errors as problems too.
        await Expect(Page.GetByTestId("project-status-table").Locator("tbody tr").Filter(new() { HasText = "gone" }).Locator("a").Last).Not.ToHaveTextAsync("0");

        await SelectAsync("Minimum severity", "Info");
        await SelectAsync("Project", "diag");
        await Expect(diagnostics.GetByText("Skipped binary file.")).ToBeVisibleAsync();
        await Expect(diagnostics.GetByText("The project has no enabled source folders.")).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("runs-table").Locator("tbody tr").Filter(new() { HasText = "nofolders" })).ToHaveCountAsync(0);

        // Selecting a run restricts the diagnostics to it; the chip clears the filter.
        await SelectAsync("Project", "nofolders");
        await Page.GetByTestId("runs-table").Locator("tbody tr").Filter(new() { HasText = "nofolders" }).First.GetByRole(AriaRole.Button, new() { Name = "Diagnostics" }).ClickAsync();
        var chip = Page.Locator(".ci-chip-applied").Filter(new() { HasTextRegex = new Regex("^\\s*Run [0-9a-f]{8}") });
        await Expect(chip).ToBeVisibleAsync();
        await Expect(diagnostics).ToContainTextAsync("The project has no enabled source folders.");
        await chip.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("^Remove filter Run") }).ClickAsync();
        await Expect(chip).ToHaveCountAsync(0);
        await Expect(Page.GetByText("Select a run above to show only its diagnostics.")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }
}
