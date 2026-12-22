// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Security.Claims;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using ContextIndex.Web.Components.Pages.Projects;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Field-level validation display: the project wizard flags the exact folder row, its section and its step, lists the
/// problems in a summary whose links focus the fields, and offers to remove an empty folder; the shared components
/// (summary, section, stepper) carry the error state with text, not color alone.
/// </summary>
public sealed class FormValidationUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly string sources = Directory.CreateTempSubdirectory("ci-wizard-").FullName;

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    private sealed class NoCoordinator : IIndexingCoordinator
    {
        public Task<IndexRun> EnqueueAsync(string projectId, IndexTrigger trigger, bool fullRebuild, string? requestedBy, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task<bool> CancelAsync(Guid runId, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public bool IsRunning(string projectId) => false;
        public IReadOnlyCollection<Guid> RunningRuns => [];
    }

    public FormValidationUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.Services.AddSingleton(new ContextIndexOptions());
        context.Services.AddSingleton<IIndexingCoordinator>(new NoCoordinator());
        // The live path check (no database needed): any existing local folder is accepted.
        context.Services.AddSingleton(new SourcePolicyService(null!, null!, SourcePathPolicy.Unrestricted));
        context.JSInterop.Setup<bool>("ci.form.focusField", _ => true).SetResult(true);
    }

    public async ValueTask DisposeAsync()
    {
        await context.DisposeAsync();
        Directory.Delete(sources, recursive: true);
    }

    private IRenderedComponent<ProjectCreatePage> RenderWizard()
    {
        // The page loads its settings from services that are not registered here; that failure is reported as a toast and
        // the wizard starts with its defaults (one empty code and one empty documentation folder).
        var cut = context.Render<ProjectCreatePage>();
        // The loading runs on the thread pool and re-renders the page when it ends. Interacting before that raced with the re-render
        // under load (a button found before it and clicked after it carried a stale event handler, and the late re-render replaced the
        // markup the assertions read), so the tests wait for the end of the initialization, not only for the first render. How many
        // renders that takes is not fixed: when the failed load has already ended at the page's first await (a busy test thread), the
        // initialization completes synchronously and the page renders once; otherwise once while it loads and once at the end. Waiting
        // for a second render therefore waited forever in the first case. The toast is raised by the initialization on the renderer's
        // dispatcher, and the rest of the initialization and its render follow in the same dispatcher work item; an empty work item
        // dispatched once the toast is there runs after them, in both cases.
        var toasts = context.Services.GetRequiredService<ToastService>();
        cut.WaitForState(() => toasts.Items.Count > 0, TestHost.Wait);
        Assert.True(cut.InvokeAsync(() => { }).Wait(TestHost.Wait), "The renderer's dispatcher did not get to an empty work item.");
        cut.WaitForAssertion(() => Assert.Single(All(cut, "#project-name")), TestHost.Wait);
        return cut;
    }

    private static void Click<T>(IRenderedComponent<T> cut, string text) where T : Microsoft.AspNetCore.Components.IComponent =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text).Click();

    private IReadOnlyList<string> FocusRequests() =>
        context.JSInterop.Invocations.Where(i => i.Identifier == "ci.form.focusField").Select(i => (string)i.Arguments[0]!).ToList();

    [Fact]
    public void Next_with_an_empty_name_flags_the_field_the_section_and_the_step_and_focuses_the_field()
    {
        var cut = RenderWizard();
        Assert.Empty(All(cut, "[data-testid=validation-summary]"));
        // "Next" is never disabled: it explains what is missing instead.
        Assert.Null(cut.FindAll("button").Single(b => b.TextContent.Trim() == "Next").GetAttribute("disabled"));

        Click(cut, "Next");

        var summary = One(cut, "[data-testid=validation-summary]");
        Assert.Equal("alert", summary.QuerySelector(".ci-callout")!.GetAttribute("role"));
        Assert.Contains("2 problems need your attention", summary.TextContent, StringComparison.Ordinal);
        var links = summary.QuerySelectorAll("[data-testid=validation-link]");
        Assert.Equal(["project-name", "project-id"], links.Select(l => l.GetAttribute("data-target")));
        Assert.Contains("Name:", links[0].TextContent, StringComparison.Ordinal);

        var name = One(cut, "#project-name");
        Assert.Equal("true", name.GetAttribute("aria-invalid"));
        Assert.Equal("project-name-error", name.GetAttribute("aria-describedby"));
        Assert.Contains("A name of 1-120 characters is required.", One(cut, "#project-name-error").TextContent, StringComparison.Ordinal);

        var details = One(cut, "[data-testid=wizard-details]");
        Assert.Equal("true", details.GetAttribute("data-invalid"));
        Assert.Equal("2 problems", details.QuerySelector("[data-testid=section-problems]")!.TextContent.Trim());
        var stepOne = All(cut, ".ci-step")[0];
        Assert.Equal("true", stepOne.GetAttribute("data-invalid"));
        Assert.Contains("Needs attention", stepOne.TextContent, StringComparison.Ordinal);

        // The focus moves to the first invalid field once per failed attempt.
        Assert.Equal(["project-name"], FocusRequests());

        // Typing a name suggests the id and clears both problems.
        cut.FindAll("#project-name").Single().Input("Billing");
        Assert.Empty(All(cut, "[data-testid=validation-summary]"));
        Assert.Null(One(cut, "#project-name").GetAttribute("aria-invalid"));
        Assert.Null(All(cut, ".ci-step")[0].GetAttribute("data-invalid"));
    }

    [Fact]
    public void An_empty_documentation_folder_is_highlighted_at_its_row_section_and_step_and_can_be_removed()
    {
        var cut = RenderWizard();
        cut.FindAll("#project-name").Single().Input("Billing");
        Click(cut, "Next");
        cut.WaitForAssertion(() => Assert.Equal(2, All(cut, "[data-testid=source-folder-row]").Count));

        // A valid code folder; the documentation folder stays empty.
        var codePath = cut.FindAll("[data-testid=folders-code] input.ci-path-input").Single();
        codePath.Input(sources);
        codePath.Blur();
        cut.WaitForAssertion(() => Assert.Equal("ok", One(cut, "[data-testid=folders-code] [data-testid=path-input]").GetAttribute("data-state")));
        // Before the attempt nothing is flagged.
        Assert.Null(One(cut, "[data-testid=folders-documentation]").GetAttribute("data-invalid"));

        Click(cut, "Next");

        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-testid=validation-summary]")));
        var docs = One(cut, "[data-testid=folders-documentation]");
        var code = One(cut, "[data-testid=folders-code]");
        Assert.Equal("true", docs.GetAttribute("data-invalid"));
        Assert.Equal("1 problem", docs.QuerySelector("[data-testid=section-problems]")!.TextContent.Trim());
        Assert.Null(code.GetAttribute("data-invalid"));

        // The exact row and its path field.
        var row = docs.QuerySelector("[data-testid=source-folder-row]")!;
        Assert.Equal("true", row.GetAttribute("data-invalid"));
        var path = row.QuerySelector("input.ci-path-input")!;
        Assert.Equal("true", path.GetAttribute("aria-invalid"));
        var message = One(cut, "#" + path.Id + "-msg");
        Assert.Contains(path.Id + "-msg", path.GetAttribute("aria-describedby")!, StringComparison.Ordinal);
        Assert.Contains("Enter a path for this folder or remove it.", message.TextContent, StringComparison.Ordinal);
        Assert.Equal("invalid", row.QuerySelector("[data-testid=path-input]")!.GetAttribute("data-state"));

        // The step indicator marks the sources step; the summary links to the path field and focus moved there.
        Assert.Equal("true", All(cut, ".ci-step")[1].GetAttribute("data-invalid"));
        var link = One(cut, "[data-testid=validation-summary] [data-testid=validation-link]");
        Assert.Equal(path.Id, link.GetAttribute("data-target"));
        Assert.Contains("Documentation folder 1: server path:", link.TextContent, StringComparison.Ordinal);
        Assert.Equal([path.Id!], FocusRequests());
        cut.FindAll("[data-testid=validation-link]").Single().Click();
        Assert.Equal([path.Id!, path.Id!], FocusRequests());

        // "Remove empty folder" fixes it: no summary, no error state, and "Next" continues.
        cut.FindAll("[data-testid=remove-empty-folder]").Single().Click();
        Assert.Empty(All(cut, "[data-testid=validation-summary]"));
        Assert.Null(One(cut, "[data-testid=folders-documentation]").GetAttribute("data-invalid"));
        Assert.Null(All(cut, ".ci-step")[1].GetAttribute("data-invalid"));
        Click(cut, "Next");
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-testid=project-schedule]")));
    }

    [Fact]
    public void Every_step_asks_one_question_and_a_step_change_brings_the_new_step_into_view()
    {
        var module = context.JSInterop.SetupModule("./js/wizard.js");
        module.SetupVoid("showStep", "wizard-step").SetVoidResult();
        var cut = RenderWizard();
        string Step() => One(cut, "#wizard-step").GetAttribute("data-step")!;
        string Heading() => One(cut, "#wizard-step h2").TextContent.Trim();
        int Requests() => module.Invocations.Count(i => i.Identifier == "showStep");

        Assert.Equal(["Details", "Sources", "Schedule", "Database", "Embedding model", "Review"],
            All(cut, ".ci-step .ci-step-label").Select(l => l.TextContent.Trim()));
        Assert.Equal(["details", "sources", "schedule", "database", "embedding", "review"], All(cut, ".ci-step").Select(l => l.GetAttribute("data-ui-key")));

        // A failed "Next" keeps the step: the error summary moves the focus, the step is not scrolled.
        Click(cut, "Next");
        Assert.Equal("details", Step());
        Assert.Equal(0, Requests());

        cut.FindAll("#project-name").Single().Input("Billing");
        Click(cut, "Next");
        cut.WaitForAssertion(() => Assert.Equal("sources", Step()));
        cut.WaitForAssertion(() => Assert.Equal(1, Requests()));
        for (var rows = All(cut, "button[aria-label^='Remove folder']").Count; rows > 0; rows--)
            cut.FindAll("button[aria-label^='Remove folder']")[0].Click();
        Assert.Empty(All(cut, "[data-testid=source-folder-row]"));

        // One question per step; the summary card names the choices of the later steps from the start.
        Click(cut, "Next");
        cut.WaitForAssertion(() => Assert.Equal("schedule", Step()));
        Assert.Equal("When should this project be indexed?", Heading());
        Assert.Single(All(cut, "#wizard-step .ci-section"));
        Assert.Empty(All(cut, "[data-testid=project-storage]"));
        Assert.NotEmpty(All(cut, "[data-ui-id='projects.new.indexing.mode']"));
        var choices = One(cut, "[data-testid=wizard-summary-choices]");
        Assert.Equal("System default", choices.QuerySelector("[data-ui-key=schedule]")!.TextContent.Trim());
        Assert.Equal("SQLite", choices.QuerySelector("[data-ui-key=database]")!.TextContent.Trim());

        Click(cut, "Next");
        cut.WaitForAssertion(() => Assert.Equal("database", Step()));
        Assert.Equal("Where should the knowledge of this project be stored?", Heading());
        Assert.Single(All(cut, "#wizard-step .ci-section"));
        Assert.NotEmpty(All(cut, "[data-ui-id='projects.new.database.provider']"));

        Click(cut, "Next");
        cut.WaitForAssertion(() => Assert.Equal("embedding", Step()));
        Assert.Equal("Which embedding model should this project use?", Heading());
        Assert.Single(All(cut, "#wizard-step .ci-section"));
        Assert.NotEmpty(All(cut, "[data-testid=project-embedding]"));

        // Back and the stepper change the step too; every change asks once for the scroll and the focus.
        Click(cut, "Back");
        cut.WaitForAssertion(() => Assert.Equal("database", Step()));
        All(cut, ".ci-step button")[2].Click();
        cut.WaitForAssertion(() => Assert.Equal("schedule", Step()));
        All(cut, ".ci-step button")[5].Click();
        cut.WaitForAssertion(() => Assert.Equal("review", Step()));
        cut.WaitForAssertion(() => Assert.Equal(7, Requests()));
        Assert.All(module.Invocations.Where(i => i.Identifier == "showStep"), i => Assert.Equal("wizard-step", i.Arguments[0]));

        // The review lists the choices in the order of the steps.
        Assert.Equal(["Name", "Code folders", "Documentation folders", "Indexing mode", "Knowledge database", "Embedding model for this project"],
            All(cut, "[data-testid=wizard-review] dt").Select(d => d.TextContent.Trim()));
        Assert.Equal("System default", One(cut, "[data-testid=review-schedule]").TextContent.Trim());
    }

    [Fact]
    public void A_folder_added_after_a_failed_attempt_is_not_flagged_until_the_next_attempt()
    {
        var cut = RenderWizard();
        cut.FindAll("#project-name").Single().Input("Billing");
        Click(cut, "Next");
        cut.WaitForAssertion(() => Assert.Equal(2, All(cut, "[data-testid=source-folder-row]").Count));
        Click(cut, "Next");
        cut.WaitForAssertion(() => Assert.Equal(2, All(cut, "[data-testid=source-folder-row][data-invalid=true]").Count));
        Assert.Contains("2 problems", One(cut, "[data-testid=validation-summary]").TextContent, StringComparison.Ordinal);

        cut.FindAll("[data-testid=folders-code] button").First(b => b.TextContent.Contains("Add folder", StringComparison.Ordinal)).Click();
        Assert.Equal(3, All(cut, "[data-testid=source-folder-row]").Count);
        Assert.Equal(2, All(cut, "[data-testid=source-folder-row][data-invalid=true]").Count);
        Assert.Equal("1 problem", One(cut, "[data-testid=folders-code] [data-testid=section-problems]").TextContent.Trim());
        Assert.Null(All(cut, "[data-testid=folders-code] [data-testid=source-folder-row]")[1].GetAttribute("data-invalid"));

        // The next attempt flags it too.
        Click(cut, "Next");
        Assert.Equal(3, All(cut, "[data-testid=source-folder-row][data-invalid=true]").Count);
        Assert.Equal("2 problems", One(cut, "[data-testid=folders-code] [data-testid=section-problems]").TextContent.Trim());
    }

    [Fact]
    public void Error_summary_lists_linked_and_unlinked_problems_and_focuses_the_first_field_once_per_attempt()
    {
        IReadOnlyList<ValidationIssue> issues = [new("Too short.", "Name", "f-name"), new("The server refused the change.")];
        var cut = context.Render<ErrorSummary>(p => p.Add(c => c.Issues, issues).Add(c => c.Attempt, 0));
        Assert.Contains("2 problems need your attention", cut.Markup, StringComparison.Ordinal);
        Assert.Single(All(cut, "[data-testid=validation-link]"));
        Assert.Contains("The server refused the change.", One(cut, ".ci-validation-text").TextContent, StringComparison.Ordinal);
        // The first render after a page load does not steal the focus.
        Assert.Empty(FocusRequests());

        cut.Render(p => p.Add(c => c.Issues, issues).Add(c => c.Attempt, 1));
        Assert.Equal(["f-name"], FocusRequests());
        cut.Render(p => p.Add(c => c.Issues, issues).Add(c => c.Attempt, 1));
        Assert.Equal(["f-name"], FocusRequests());

        var none = context.Render<ErrorSummary>(p => p.Add(c => c.Issues, Array.Empty<ValidationIssue>()).Add(c => c.Attempt, 3));
        Assert.Empty(none.Markup.Trim());
    }

    [Fact]
    public void Section_and_stepper_show_problems_with_text_and_are_localized()
    {
        var section = context.Render<Section>(p => p.Add(c => c.Title, "Folders").Add(c => c.ErrorCount, 3));
        Assert.Equal("true", One(section, "section").GetAttribute("data-invalid"));
        Assert.Equal("3 problems", One(section, "h2 [data-testid=section-problems]").TextContent.Trim());
        var valid = context.Render<Section>(p => p.Add(c => c.Title, "Folders"));
        Assert.Empty(All(valid, "[data-testid=section-problems]"));
        Assert.Null(One(valid, "section").GetAttribute("data-invalid"));

        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var stepper = context.Render<Stepper>(p => p.Add(c => c.Label, "Steps").Add(c => c.Steps, ["A", "B"]).Add(c => c.Current, 1)
            .Add(c => c.Invalid, new HashSet<int> { 0 }));
        var first = All(stepper, ".ci-step")[0];
        Assert.Equal("true", first.GetAttribute("data-invalid"));
        Assert.Contains("يحتاج إلى مراجعة", first.TextContent, StringComparison.Ordinal);
        // A step with problems is not announced as completed.
        Assert.Empty(first.QuerySelectorAll(".visually-hidden"));
    }
}
