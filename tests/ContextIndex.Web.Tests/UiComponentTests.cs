// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using static ContextIndex.Web.Tests.Dom;
using System.Globalization;
using ContextIndex.Web.Components.UI;
using AngleSharp.Dom;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>Behaviour and accessibility semantics of the UI component library (Components/UI).</summary>
public sealed class UiComponentTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public UiComponentTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private static readonly IReadOnlyList<UiOption<string>> Modes =
        [new("hybrid", "Hybrid"), new("keyword", "Keyword"), new("semantic", "Semantic", Disabled: true)];

    [Fact]
    public void SegmentedControl_is_a_radiogroup_with_a_single_tab_stop()
    {
        string? value = "hybrid";
        var cut = context.Render<SegmentedControl<string>>(p => p
            .Add(c => c.Label, "Mode")
            .Add(c => c.Options, Modes)
            .Add(c => c.Value, value)
            .Add(c => c.ValueChanged, v => value = v));

        var group = One(cut, "[role=radiogroup]");
        Assert.Equal("Mode", group.GetAttribute("aria-label"));
        Assert.Equal("horizontal", group.GetAttribute("data-ci-roving"));
        var radios = All(cut, "[role=radio]");
        Assert.Equal(3, radios.Count);
        Assert.Equal(["true", "false", "false"], radios.Select(r => r.GetAttribute("aria-checked")));
        // Roving tab index: only the selected option is in the tab order.
        Assert.Equal(["0", "-1", "-1"], radios.Select(r => r.GetAttribute("tabindex")));
        Assert.True(radios[2].HasAttribute("disabled"));

        radios[1].Click();
        Assert.Equal("keyword", value);
        radios = All(cut, "[role=radio]");
        Assert.Equal(["false", "true", "false"], radios.Select(r => r.GetAttribute("aria-checked")));
        Assert.Equal("0", radios[1].GetAttribute("tabindex"));
    }

    [Fact]
    public void Tabs_render_a_tablist_and_only_the_active_panel()
    {
        var cut = context.Render<Tabs>(p => p
            .Add(c => c.Label, "Views")
            .AddChildContent<TabPanel>(t => t.Add(x => x.Key, "a").Add(x => x.Title, "Alpha").Add(x => x.Count, 3)
                .AddChildContent("<p class='panel-a'>A</p>"))
            .AddChildContent<TabPanel>(t => t.Add(x => x.Key, "b").Add(x => x.Title, "Beta")
                .AddChildContent("<p class='panel-b'>B</p>")));

        var tabs = All(cut, "[role=tablist] [role=tab]");
        Assert.Equal(2, tabs.Count);
        Assert.Equal("true", tabs[0].GetAttribute("aria-selected"));
        Assert.Contains("3", tabs[0].TextContent, StringComparison.Ordinal);
        var panel = One(cut, "[role=tabpanel]");
        Assert.Equal(tabs[0].Id, panel.GetAttribute("aria-labelledby"));
        Assert.Equal(panel.Id, tabs[0].GetAttribute("aria-controls"));
        Assert.Single(All(cut, ".panel-a"));
        Assert.Empty(All(cut, ".panel-b"));

        tabs[1].Click();
        tabs = All(cut, "[role=tab]");
        Assert.Equal("true", tabs[1].GetAttribute("aria-selected"));
        Assert.Equal("-1", tabs[0].GetAttribute("tabindex"));
        Assert.Single(All(cut, ".panel-b"));
        Assert.Empty(All(cut, ".panel-a"));
    }

    private sealed record Row(string Name, int Size);

    private static readonly IReadOnlyList<Row> Rows = Enumerable.Range(1, 23).Select(i => new Row($"row-{i:00}", (i * 7) % 23)).ToList();

    private IRenderedComponent<DataTable<Row>> RenderTable() => context.Render<DataTable<Row>>(p => p
        .Add(c => c.Items, Rows)
        .Add(c => c.Caption, "Rows")
        .Add(c => c.HeaderContent, b =>
        {
            b.OpenComponent<SortHeader<Row>>(0);
            b.AddComponentParameter(1, nameof(SortHeader<Row>.Title), "Name");
            b.AddComponentParameter(2, nameof(SortHeader<Row>.SortBy), (Func<Row, object?>)(r => r.Name));
            b.CloseComponent();
            b.OpenComponent<SortHeader<Row>>(3);
            b.AddComponentParameter(4, nameof(SortHeader<Row>.Title), "Size");
            b.AddComponentParameter(5, nameof(SortHeader<Row>.SortBy), (Func<Row, object?>)(r => r.Size));
            b.AddComponentParameter(6, nameof(SortHeader<Row>.Numeric), true);
            b.CloseComponent();
        })
        .Add(c => c.RowTemplate, row => b =>
        {
            b.OpenElement(0, "td");
            b.AddContent(1, row.Name);
            b.CloseElement();
            b.OpenElement(2, "td");
            b.AddContent(3, row.Size);
            b.CloseElement();
        }));

    private static List<string> Names(IRenderedComponent<DataTable<Row>> cut) =>
        All(cut, "tbody tr td:first-child").Select(td => td.TextContent).ToList();

    [Fact]
    public void DataTable_pages_ten_rows_by_default_and_allows_at_most_fifty()
    {
        var cut = RenderTable();

        Assert.Equal("Rows", One(cut, "caption").TextContent);
        Assert.Equal(10, Names(cut).Count);
        Assert.Contains("1–10 of 23", One(cut, "[data-testid=pagination]").TextContent, StringComparison.Ordinal);
        Assert.Equal(["10", "25", "50"], All(cut, ".ci-pagination-size option").Select(o => o.TextContent));
        Assert.Equal("page", One(cut, ".ci-page-btn[aria-current]").GetAttribute("aria-current"));

        All(cut, ".ci-page-btn").Single(b => b.TextContent == "3").Click();
        Assert.Equal(["row-21", "row-22", "row-23"], Names(cut));

        One(cut, ".ci-pagination-size select").Change("25");
        Assert.Equal(23, Names(cut).Count);
    }

    [Fact]
    public void DataTable_sorts_by_header_and_reports_aria_sort()
    {
        var cut = RenderTable();
        var headers = All(cut, "th");
        Assert.All(headers, h => Assert.Equal("none", h.GetAttribute("aria-sort")));

        One(cut, "th:nth-child(2) button").Click();
        Assert.Equal("ascending", All(cut, "th")[1].GetAttribute("aria-sort"));
        var sizes = All(cut, "tbody tr td:nth-child(2)").Select(td => int.Parse(td.TextContent, CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(sizes.Order().ToList(), sizes);

        One(cut, "th:nth-child(2) button").Click();
        Assert.Equal("descending", All(cut, "th")[1].GetAttribute("aria-sort"));
        sizes = All(cut, "tbody tr td:nth-child(2)").Select(td => int.Parse(td.TextContent, CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(sizes.OrderDescending().ToList(), sizes);
        Assert.Equal("none", All(cut, "th")[0].GetAttribute("aria-sort"));
    }

    [Theory]
    [InlineData(PathState.Ok, "Accepted", false)]
    [InlineData(PathState.Nested, "Nested", false)]
    [InlineData(PathState.Duplicate, "Duplicate", true)]
    [InlineData(PathState.OutsideRoots, "Not allowed", true)]
    [InlineData(PathState.Unreadable, "Not readable", true)]
    [InlineData(PathState.Missing, "Not found", true)]
    public void PathInput_shows_state_reason_and_marks_errors_invalid(PathState state, string text, bool invalid)
    {
        var cut = context.Render<PathInput>(p => p
            .Add(c => c.Label, "Path")
            .Add(c => c.Value, "/srv/repos/x")
            .Add(c => c.State, state)
            .Add(c => c.Message, "Why and how to fix")
            .Add(c => c.Actions, b => b.AddMarkupContent(0, "<button class='fix'>Fix</button>")));

        Assert.Equal(state.ToString().ToLowerInvariant(), One(cut, "[data-testid=path-input]").GetAttribute("data-state"));
        Assert.Contains(text, One(cut, ".ci-path-state").TextContent, StringComparison.Ordinal);
        var input = One(cut, "input");
        Assert.Equal(invalid ? "true" : null, input.GetAttribute("aria-invalid"));
        // The state and the reason (with its fix action) are linked to the input.
        var describedBy = input.GetAttribute("aria-describedby")!.Split(' ');
        Assert.Contains(One(cut, ".ci-path-state").Id, describedBy);
        var message = One(cut, ".ci-path-message");
        Assert.Contains(message.Id, describedBy);
        Assert.Contains("Why and how to fix", message.TextContent, StringComparison.Ordinal);
        Assert.NotNull(message.QuerySelector("button.fix"));
    }

    [Fact]
    public void PathInput_reports_typed_values()
    {
        string? value = null;
        var cut = context.Render<PathInput>(p => p.Add(c => c.Label, "Path").Add(c => c.ValueChanged, v => value = v));
        One(cut, "input").Input("/srv/docs");
        Assert.Equal("/srv/docs", value);
    }

    [Fact]
    public void Dialog_opens_modally_is_labelled_and_closes_on_escape()
    {
        var open = context.JSInterop.SetupVoid("ci.dialog.open", _ => true);
        var closed = false;
        var cut = context.Render<Dialog>(p => p
            .Add(c => c.Title, "Delete project")
            .Add(c => c.Description, "This removes the index.")
            .Add(c => c.Open, true)
            .Add(c => c.OpenChanged, v => closed = !v)
            .AddChildContent("<input id='first' />"));

        var dialog = One(cut, "dialog");
        Assert.Equal(One(cut, ".ci-dialog-title").Id, dialog.GetAttribute("aria-labelledby"));
        Assert.Equal(One(cut, ".ci-dialog-desc").Id, dialog.GetAttribute("aria-describedby"));
        // showModal() makes the rest of the page inert, which keeps the focus inside the dialog.
        Assert.Single(open.Invocations);
        Assert.NotNull(cut.Nodes.QuerySelector("#first"));

        // Escape: the browser cancels and closes the dialog; the component syncs its state.
        dialog.TriggerEvent("onclose", EventArgs.Empty);
        Assert.True(closed);
    }

    [Fact]
    public async Task Confirmation_dialog_resolves_with_the_choice()
    {
        var confirm = context.Services.GetRequiredService<ConfirmService>();
        var cut = context.Render<ConfirmHost>();
        var task = confirm.AskAsync("Delete", "Really delete?", "Delete", "Cancel");
        cut.WaitForAssertion(() => Assert.Equal("alertdialog", One(cut, "dialog").GetAttribute("role")));
        Assert.Contains("Really delete?", One(cut, "dialog").TextContent, StringComparison.Ordinal);

        All(cut, "dialog button").Single(b => b.TextContent.Trim() == "Delete").Click();
        Assert.True(await task.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Toasts_use_a_polite_region_and_errors_an_assertive_one()
    {
        var toasts = context.Services.GetRequiredService<ToastService>();
        var cut = context.Render<ToastHost>();

        toasts.Success("Saved.");
        toasts.Error("Failed.");
        cut.WaitForAssertion(() => Assert.Equal(2, All(cut, ".ci-toast").Count));
        // The area is a named region landmark: a name on a <div> without a role is ignored by screen readers (audit finding A11Y-01).
        var region = One(cut, ".ci-toast-region");
        Assert.Equal("region", region.GetAttribute("role"));
        Assert.False(string.IsNullOrWhiteSpace(region.GetAttribute("aria-label")));
        Assert.Contains("Saved.", One(cut, "[role=status][aria-live=polite]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Failed.", One(cut, "[role=alert][aria-live=assertive]").TextContent, StringComparison.Ordinal);

        One(cut, "[role=alert] .ci-toast-close").Click();
        cut.WaitForAssertion(() => Assert.Single(All(cut, ".ci-toast")));
    }

    [Fact]
    public void A_toast_can_link_to_where_the_user_goes_next_on_this_site_only()
    {
        var toasts = context.Services.GetRequiredService<ToastService>();
        var cut = context.Render<ToastHost>();

        toasts.Add("Dark Mode is installed. Approve it under Plugin assemblies to use it.", ToastLevel.Success, "Show in Plugin assemblies",
            "/admin/plugins?installed=contextindex.dark-mode#plugin-row-contextindex-dark-mode");
        toasts.Add("Elsewhere.", ToastLevel.Info, "Phish", "https://example.org/");
        toasts.Add("Protocol-relative.", ToastLevel.Info, "Phish", "//example.org/");
        cut.WaitForAssertion(() => Assert.Equal(3, All(cut, ".ci-toast").Count));
        var link = One(cut, "[data-testid=toast-link]");
        Assert.Single(All(cut, "[data-testid=toast-link]"));
        Assert.Equal("Show in Plugin assemblies", link.TextContent.Trim());
        Assert.Equal("/admin/plugins?installed=contextindex.dark-mode#plugin-row-contextindex-dark-mode", link.GetAttribute("href"));
        Assert.Equal("layout.toasts.link", link.GetAttribute("data-ui-id"));
        Assert.NotNull(One(cut, "[data-ui-id='layout.toasts']"));
    }

    [Fact]
    public void Theme_switch_without_plugins_lists_the_light_theme_and_keeps_it()
    {
        context.Renderer.SetRendererInfo(new RendererInfo("Server", isInteractive: true));
        // An earlier dark choice without the Dark Mode plugin: the light theme applies (js/theme-init.js), the switch shows it.
        context.JSInterop.Setup<string>("ci.theme.get").SetResult("light");
        var cut = context.Render<ThemeToggle>();

        var trigger = One(cut, "[data-testid=theme-toggle]");
        Assert.Equal("Theme", trigger.GetAttribute("aria-label"));
        Assert.Equal("light", One(cut, "[data-testid=theme-switch]").GetAttribute("data-theme-current"));
        trigger.Click();
        var options = All(cut, "[data-testid=theme-option]");
        Assert.Single(options);
        Assert.Contains("Light theme", options[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("ci-menu-item-selected", options[0].ClassList);
        Assert.Single(All(cut, "[data-testid=theme-dark-mode]"));
        options[0].Click();
        cut.WaitForAssertion(() => Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.theme.setPlugin" && i.Arguments[0] is null));
        Assert.Equal("light", One(cut, "[data-testid=theme-switch]").GetAttribute("data-theme-current"));
    }

    [Fact]
    public void Icon_only_buttons_require_an_accessible_name()
    {
        Assert.ThrowsAny<InvalidOperationException>(() => context.Render<Button>(p => p.Add(c => c.IconOnly, true).Add(c => c.Icon, Icons.Copy)));
        var cut = context.Render<Button>(p => p.Add(c => c.IconOnly, true).Add(c => c.Icon, Icons.Copy).Add(c => c.AriaLabel, "Copy"));
        Assert.Equal("Copy", One(cut, "button").GetAttribute("aria-label"));
        Assert.Equal("true", One(cut, "svg").GetAttribute("aria-hidden"));
    }

    [Fact]
    public void Status_chip_never_relies_on_color_alone()
    {
        foreach (var kind in Enum.GetValues<StatusKind>())
        {
            var cut = context.Render<StatusChip>(p => p.Add(c => c.Kind, kind));
            var chip = One(cut, ".ci-status");
            Assert.False(string.IsNullOrWhiteSpace(chip.TextContent));
            Assert.True(chip.QuerySelector("svg") is not null || chip.QuerySelector(".ci-status-pulse") is not null);
        }
    }

    [Fact]
    public void Progress_bar_is_indeterminate_when_progress_cannot_be_measured()
    {
        var determinate = context.Render<ProgressBar>(p => p.Add(c => c.Value, 42.4).Add(c => c.Label, "Indexing"));
        var bar = One(determinate, "[role=progressbar]");
        Assert.Equal("42", bar.GetAttribute("aria-valuenow"));
        Assert.Equal("Indexing", bar.GetAttribute("aria-label"));

        var indeterminate = context.Render<ProgressBar>(p => p.Add(c => c.Label, "Indexing"));
        bar = One(indeterminate, "[role=progressbar]");
        Assert.Null(bar.GetAttribute("aria-valuenow"));
        Assert.Equal("In progress", bar.GetAttribute("aria-valuetext"));
    }

    [Fact]
    public void Select_binds_typed_values_through_native_options()
    {
        var value = DayOfWeek.Monday;
        var cut = context.Render<Select<DayOfWeek>>(p => p
            .Add(c => c.Label, "Day")
            .Add(c => c.Value, value)
            .Add(c => c.ValueChanged, v => value = v)
            .AddChildContent<SelectOption<DayOfWeek>>(o => o.Add(x => x.Value, DayOfWeek.Monday).AddChildContent("Monday"))
            .AddChildContent<SelectOption<DayOfWeek>>(o => o.Add(x => x.Value, DayOfWeek.Friday).AddChildContent("Friday")));

        Assert.Equal(One(cut, "select").Id, One(cut, "label").GetAttribute("for"));
        One(cut, "select").Change("Friday");
        Assert.Equal(DayOfWeek.Friday, value);
    }

    [Fact]
    public void RowActions_render_the_buttons_once_and_the_same_actions_in_a_menu_for_narrow_tables()
    {
        var opened = 0;
        var deleted = 0;
        var cut = context.Render<RowActions>(p => p
            .Add(c => c.LabelsFrom, "lg")
            .Add(c => c.MenuBelow, "md")
            .Add(c => c.MenuLabel, "Actions for shop")
            .AddChildContent<RowAction>(a => a.Add(x => x.Icon, Icons.FileText).Add(x => x.Label, "Run log").Add(x => x.AriaLabel, "Open run log of shop")
                .Add(x => x.OnClick, () => opened++).AddUnmatched("data-testid", "run-log-link"))
            .AddChildContent<RowAction>(a => a.Add(x => x.Icon, Icons.Trash).Add(x => x.Label, "Delete").Add(x => x.Danger, true)
                .Add(x => x.OnClick, () => deleted++)));

        var root = One(cut, ".ci-row-actions");
        Assert.Contains("ci-row-actions-labels-lg", root.ClassName, StringComparison.Ordinal);
        Assert.Contains("ci-row-actions-menu-md", root.ClassName, StringComparison.Ordinal);
        // The buttons in the row: label (visually hidden on narrow tables by css/tables.css) as tooltip, the accessible name kept.
        var buttons = All(cut, ".ci-row-actions-inline .ci-btn");
        Assert.Equal(2, buttons.Count);
        Assert.Equal("Run log", buttons[0].GetAttribute("title"));
        Assert.Equal("Open run log of shop", buttons[0].GetAttribute("aria-label"));
        Assert.Equal("Run log", One(cut, ".ci-row-actions-inline .ci-btn .ci-btn-label").TextContent);
        Assert.Single(All(cut, "[data-testid=run-log-link]"));
        // The menu holds its items only while it is open.
        var trigger = One(cut, ".ci-row-actions-menu [aria-haspopup=menu]");
        Assert.Equal("Actions for shop", trigger.GetAttribute("aria-label"));
        Assert.Empty(All(cut, "[role=menuitem]"));

        trigger.Click();
        var items = All(cut, "[role=menuitem]");
        Assert.Equal(["Run log", "Delete"], items.Select(i => i.TextContent.Trim()));
        Assert.Equal("Open run log of shop", items[0].GetAttribute("aria-label"));
        Assert.Contains("ci-menu-item-danger", items[1].ClassName, StringComparison.Ordinal);
        Assert.Single(All(cut, "[data-testid=run-log-link]"));
        items[1].Click();
        Assert.Equal(1, deleted);

        buttons = All(cut, ".ci-row-actions-inline .ci-btn");
        buttons[0].Click();
        Assert.Equal(1, opened);
    }

    [Fact]
    public void RowActions_without_labels_are_icon_buttons_named_by_their_label_and_without_a_menu()
    {
        var cut = context.Render<RowActions>(p => p
            .Add(c => c.Labels, false)
            .AddChildContent<RowAction>(a => a.Add(x => x.Icon, Icons.Edit).Add(x => x.Label, "Edit").Add(x => x.Href, "/projects/shop")));

        Assert.Contains("ci-row-actions-icons", One(cut, ".ci-row-actions").ClassName, StringComparison.Ordinal);
        var link = One(cut, "a.ci-btn");
        Assert.Equal("/projects/shop", link.GetAttribute("href"));
        Assert.Equal("Edit", link.GetAttribute("title"));
        Assert.Empty(All(cut, ".ci-row-actions-menu"));
    }

    [Fact]
    public void Truncated_keeps_the_full_text_as_tooltip_and_caps_the_width()
    {
        var cut = context.Render<Truncated>(p => p
            .Add(c => c.Text, "Visual Studio Code Insiders with a very long extension name")
            .Add(c => c.Mono, true)
            .Add(c => c.MaxWidth, "24ch"));

        var clip = One(cut, ".ci-clip");
        Assert.Equal("Visual Studio Code Insiders with a very long extension name", clip.GetAttribute("title"));
        Assert.Equal("--ci-clip-max:24ch;", clip.GetAttribute("style"));
        Assert.Equal("Visual Studio Code Insiders with a very long extension name", One(cut, ".ci-clip > .ci-mono").TextContent);
    }

    [Fact]
    public async Task A_switch_keeps_the_chosen_value_while_its_change_is_saved_and_shows_the_saved_value_afterwards()
    {
        // The page re-renders during the save (busy) with the value still saved: the switch must not turn back meanwhile (the "flip-back"
        // that Playwright reported as "clicking the checkbox did not change its state" on slow runners).
        var cut = context.Render<SavingSwitchHost>();
        var host = cut.Instance;
        Assert.False(Checked(cut));

        // The handler runs until the save completes: the event task is awaited after that.
        var turnOn = cut.Find("input").ChangeAsync(new ChangeEventArgs { Value = true });
        Assert.True(host.Busy);
        Assert.True(Checked(cut));
        Assert.True(cut.Find("input").HasAttribute("disabled"));

        await cut.InvokeAsync(() => host.Complete(saved: true));
        await turnOn;
        Assert.False(host.Busy);
        Assert.True(Checked(cut));

        // A save that fails (or a cancelled confirmation) shows the saved value again once the handler is done.
        var turnOff = cut.Find("input").ChangeAsync(new ChangeEventArgs { Value = false });
        Assert.False(Checked(cut));
        await cut.InvokeAsync(() => host.Complete(saved: false));
        await turnOff;
        Assert.False(host.Busy);
        Assert.True(Checked(cut));
        Assert.True(host.Saved);
    }

    [Fact]
    public async Task A_checkbox_without_a_handler_keeps_the_value_it_was_given_by_the_click()
    {
        var cut = context.Render<Checkbox>(p => p.Add(c => c.Label, "Remember"));
        await cut.Find("input").ChangeAsync(new ChangeEventArgs { Value = true });
        Assert.True(cut.Find("input").HasAttribute("checked"));
    }

    [Theory]
    [InlineData(ChoiceKind.Segmented)]
    [InlineData(ChoiceKind.RadioCards)]
    [InlineData(ChoiceKind.Select)]
    public async Task A_choice_keeps_the_chosen_option_while_its_change_is_saved_and_shows_the_saved_option_afterwards(ChoiceKind kind)
    {
        // The same flip-back as the switch: the page re-renders during the save (busy) with the option still saved.
        var cut = context.Render<SavingChoiceHost>(p => p.Add(c => c.Kind, kind));
        var host = cut.Instance;
        Assert.Equal("a", Shown(cut, kind));

        var choose = Choose(cut, kind, "b");
        Assert.True(host.Busy);
        Assert.Equal("b", Shown(cut, kind));
        await cut.InvokeAsync(() => host.Complete(saved: true));
        await choose;
        Assert.False(host.Busy);
        Assert.Equal("b", Shown(cut, kind));

        // A save that fails shows the saved option again once the handler is done.
        var failed = Choose(cut, kind, "c");
        Assert.Equal("c", Shown(cut, kind));
        await cut.InvokeAsync(() => host.Complete(saved: false));
        await failed;
        Assert.Equal("b", Shown(cut, kind));
        Assert.Equal("b", host.Saved);
    }

    public enum ChoiceKind
    {
        Segmented,
        RadioCards,
        Select,
    }

    private static Task Choose(IRenderedComponent<SavingChoiceHost> cut, ChoiceKind kind, string value) => kind switch
    {
        ChoiceKind.Segmented => cut.FindAll("button[role=radio]").Single(b => b.TextContent.Trim() == value.ToUpperInvariant()).ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs()),
        ChoiceKind.RadioCards => cut.FindAll("input[type=radio]").Single(i => i.Id!.EndsWith("-" + value, StringComparison.Ordinal)).ChangeAsync(new ChangeEventArgs { Value = "on" }),
        _ => cut.Find("select").ChangeAsync(new ChangeEventArgs { Value = value }),
    };

    private static string? Shown(IRenderedComponent<SavingChoiceHost> cut, ChoiceKind kind) => kind switch
    {
        ChoiceKind.Segmented => cut.Find("button[aria-checked=true]").TextContent.Trim().ToLowerInvariant(),
        ChoiceKind.RadioCards => cut.FindAll("input[type=radio]").Single(i => i.HasAttribute("checked")).Id![^1..],
        _ => cut.Find("select").GetAttribute("value"),
    };

    /// <summary>A settings page with a single choice that saves asynchronously and re-renders while it saves.</summary>
    private sealed class SavingChoiceHost : ComponentBase
    {
        private static readonly IReadOnlyList<UiOption<string>> Options = [new("a", "A"), new("b", "B"), new("c", "C")];
        private TaskCompletionSource<bool> save = new();

        [Parameter] public ChoiceKind Kind { get; set; }
        public string Saved { get; private set; } = "a";
        public bool Busy { get; private set; }

        public void Complete(bool saved) => save.SetResult(saved);

        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
        {
            var changed = EventCallback.Factory.Create<string?>(this, SetAsync);
            switch (Kind)
            {
                case ChoiceKind.Segmented:
                    builder.OpenComponent<SegmentedControl<string>>(0);
                    builder.AddAttribute(1, nameof(SegmentedControl<string>.Label), "Mode");
                    builder.AddAttribute(2, nameof(SegmentedControl<string>.Options), Options);
                    builder.AddAttribute(3, nameof(SegmentedControl<string>.Value), Saved);
                    builder.AddAttribute(4, nameof(SegmentedControl<string>.Disabled), Busy);
                    builder.AddAttribute(5, nameof(SegmentedControl<string>.ValueChanged), changed);
                    builder.CloseComponent();
                    break;
                case ChoiceKind.RadioCards:
                    builder.OpenComponent<RadioCards<string>>(0);
                    builder.AddAttribute(1, nameof(RadioCards<string>.Label), "Mode");
                    builder.AddAttribute(2, nameof(RadioCards<string>.Options), Options);
                    builder.AddAttribute(3, nameof(RadioCards<string>.Value), Saved);
                    builder.AddAttribute(4, nameof(RadioCards<string>.Disabled), Busy);
                    builder.AddAttribute(5, nameof(RadioCards<string>.ValueChanged), changed);
                    builder.CloseComponent();
                    break;
                default:
                    builder.OpenComponent<Select<string>>(0);
                    builder.AddAttribute(1, nameof(Select<string>.Label), "Mode");
                    builder.AddAttribute(3, nameof(Select<string>.Value), Saved);
                    builder.AddAttribute(4, nameof(Select<string>.Disabled), Busy);
                    builder.AddAttribute(5, nameof(Select<string>.ValueChanged), changed);
                    builder.AddAttribute(6, nameof(Select<string>.ChildContent), (RenderFragment)(options =>
                    {
                        foreach (var option in Options)
                        {
                            options.OpenComponent<SelectOption<string>>(7);
                            options.SetKey(option.Value);
                            options.AddAttribute(8, nameof(SelectOption<string>.Value), option.Value);
                            options.AddAttribute(9, nameof(SelectOption<string>.ChildContent), (RenderFragment)(t => t.AddContent(10, option.Label)));
                            options.CloseComponent();
                        }
                    }));
                    builder.CloseComponent();
                    break;
            }
        }

        private async Task SetAsync(string? value)
        {
            Busy = true;
            save = new TaskCompletionSource<bool>();
            if (await save.Task) Saved = value!;
            Busy = false;
        }
    }

    private static bool Checked(IRenderedComponent<SavingSwitchHost> cut) => cut.Find("input").HasAttribute("checked");

    /// <summary>A settings page with a switch that saves asynchronously and re-renders while it saves.</summary>
    private sealed class SavingSwitchHost : ComponentBase
    {
        private TaskCompletionSource<bool> save = new();

        public bool Saved { get; private set; }
        public bool Busy { get; private set; }

        public void Complete(bool saved) => save.SetResult(saved);

        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
        {
            builder.OpenComponent<Checkbox>(0);
            builder.AddAttribute(1, nameof(Checkbox.Switch), true);
            builder.AddAttribute(2, nameof(Checkbox.Label), "Enable");
            builder.AddAttribute(3, nameof(Checkbox.Value), Saved);
            builder.AddAttribute(4, nameof(Checkbox.Disabled), Busy);
            builder.AddAttribute(5, nameof(Checkbox.ValueChanged), EventCallback.Factory.Create<bool>(this, SetAsync));
            builder.CloseComponent();
        }

        private async Task SetAsync(bool value)
        {
            Busy = true;
            save = new TaskCompletionSource<bool>();
            if (await save.Task) Saved = value;
            Busy = false;
        }
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
