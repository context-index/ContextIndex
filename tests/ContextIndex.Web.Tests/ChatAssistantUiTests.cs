// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Analytics;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Web.Components.Shared.Chat;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The assistant's UI pieces: tool calls and the reasoning panel of an answer, project data as sources and origin, the actionable web search
/// warning, the conversation options with effective values, the usage view and the language picker that keeps the current address.
/// </summary>
public sealed class ChatAssistantUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public ChatAssistantUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private static readonly ChatProjectData Scope = new()
    {
        Id = "D1", Tool = ChatTools.ListProjects, Trigger = ChatToolTriggers.Context, ProjectIds = ["advanced-calculator", "shop"], Text = "Projects ...", ResultCount = 2,
    };

    private static readonly ChatProjectData Statistics = new()
    {
        Id = "D2", Tool = ChatTools.ProjectStatistics, Trigger = ChatToolTriggers.Question, ProjectId = "advanced-calculator", ProjectName = "Advanced Calculator", ProjectIds = ["advanced-calculator"],
        Text = "Entities by kind: class 45\nIndexed files: 132", DurationMs = 40,
    };

    private static ChatMessageView Answer(string content) => new()
    {
        Id = 7, Role = ChatRoles.Assistant, Content = content, Status = ChatMessageStatus.Complete, Model = "local:qwen3-4b-q4km",
        ProjectData = [Scope, Statistics], Reasoning = "The user wants counts; the statistics have them.", ReasoningMs = 4200,
        Attribution = Modules.Chat.Rag.AnswerAttribution.Analyze(content, [], [], projectData: [Scope, Statistics]),
    };

    [Fact]
    public void Tool_calls_reasoning_and_project_data_are_shown_apart_from_the_answer()
    {
        string? opened = null;
        var cut = context.Render<ChatAnswer>(p => p.Add(a => a.Message, Answer("Advanced Calculator has 45 classes [D2]."))
            .Add(a => a.OnOpenSources, (string? id) => opened = id));
        // Only real lookups are listed (the projects-in-scope context is a source, not a call).
        var call = Assert.Single(All(cut, "[data-testid=chat-tool-call]"));
        Assert.Equal("Looked up statistics for Advanced Calculator", call.TextContent.Trim());
        Assert.Equal(ChatTools.ProjectStatistics, call.GetAttribute("data-tool"));
        call.Click();
        Assert.Equal("D2", opened);
        // The reasoning panel is collapsed after the answer, with its duration; it is plain text, never part of the answer.
        var panel = One(cut, "[data-testid=chat-reasoning]");
        Assert.Null(panel.GetAttribute("open"));
        Assert.Equal("done", panel.GetAttribute("data-state"));
        Assert.Contains("Thought for 4.2s", panel.TextContent, StringComparison.Ordinal);
        Assert.Equal("The user wants counts; the statistics have them.", One(cut, "[data-testid=chat-reasoning-text]").TextContent);
        Assert.DoesNotContain("statistics have them", One(cut, "[data-testid=chat-answer-body]").TextContent, StringComparison.Ordinal);
        // Project data is an origin and a source.
        Assert.Contains("Project data", One(cut, "[data-testid=chat-attribution-summary]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Sources (1)", One(cut, "[data-testid=chat-sources-button]").TextContent, StringComparison.Ordinal);
        Assert.Equal("D2", One(cut, "a.ci-cite").TextContent);
    }

    [Fact]
    public void A_streaming_answer_shows_the_open_thinking_panel_and_the_phase()
    {
        var cut = context.Render<ChatAnswer>(p => p.Add(a => a.Message, new ChatMessageView { Id = 0, Role = ChatRoles.Assistant, Content = "", Status = "streaming", ProjectData = [Statistics] })
            .Add(a => a.Streaming, true).Add(a => a.StreamingReasoning, "Counting the classes").Add(a => a.ReasoningActive, true).Add(a => a.StreamingPhase, "Thinking"));
        var panel = One(cut, "[data-testid=chat-reasoning]");
        Assert.NotNull(panel.GetAttribute("open"));
        Assert.Equal("thinking", panel.GetAttribute("data-state"));
        Assert.Contains("Thinking…", panel.TextContent, StringComparison.Ordinal);
        Assert.Equal("Thinking", One(cut, "[data-testid=chat-phase]").TextContent.Trim());
        Assert.Single(All(cut, "[data-testid=chat-tool-call]"));
    }

    [Fact]
    public void A_json_disabled_web_search_explains_what_to_do_and_links_administrators_to_the_setup()
    {
        var message = Answer("Answer.") with
        {
            Warnings = [Core.Text.ServiceMessages.Format(Core.Text.ServiceMessages.ChatWebSearchFailed, Core.Text.ServiceMessages.ChatWebSearchJsonDisabled)],
        };
        var admin = context.Render<ChatAnswer>(p => p.Add(a => a.Message, message).Add(a => a.IsAdministrator, true));
        var callout = One(admin, "[data-testid=chat-web-json-disabled]");
        Assert.Contains("Most public instances block it", callout.TextContent, StringComparison.Ordinal);
        Assert.Equal("/admin/ai-models#web-search", One(admin, "[data-testid=chat-web-setup-link]").GetAttribute("href"));
        var reader = context.Render<ChatAnswer>(p => p.Add(a => a.Message, message));
        Assert.Empty(All(reader, "[data-testid=chat-web-setup-link]"));
        Assert.Contains("Ask an administrator", One(reader, "[data-testid=chat-web-json-disabled]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_sources_sheet_shows_project_data_with_its_trigger()
    {
        var cut = context.Render<ChatSources>(p => p.Add(s => s.Message, Answer("x")).Add(s => s.Selected, "D2"));
        var items = All(cut, "[data-testid=chat-source-group-data] [data-testid=chat-evidence-item]");
        Assert.Equal(["D1", "D2"], items.Select(i => i.GetAttribute("data-source")));
        Assert.Contains("Projects in scope", items[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Looked up for your question", items[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("class 45", One(cut, "[data-testid=chat-evidence-text]").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ChatTools.ListProjects, null, null, "Listed your projects (3)")]
    [InlineData(ChatTools.FindEntities, "shop", "class", "Looked up class in Shop")]
    [InlineData(ChatTools.FindEntities, null, "table", "Looked up table in all projects")]
    [InlineData(ChatTools.FindFiles, "shop", "*.cs", "Searched files “*.cs” in Shop")]
    [InlineData(ChatTools.ReadFile, "shop", "docs/a.md", "Read docs/a.md in Shop")]
    public void Tool_calls_have_readable_labels(string tool, string? project, string? subject, string expected)
    {
        var localizer = context.Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>>();
        var call = new ChatProjectData { Id = "D1", Tool = tool, ProjectId = project, Subject = subject, Text = "", ResultCount = 3 };
        Assert.Equal(expected, ChatToolText.Label(localizer, call, "Shop"));
    }

    [Fact]
    public void An_option_row_shows_its_state_default_and_limit()
    {
        var reset = false;
        var custom = context.Render<ChatOptionRow>(p => p.Add(r => r.Key, "max-output").Add(r => r.Label, "Maximum answer length").Add(r => r.Custom, true)
            .Add(r => r.Current, "2,048").Add(r => r.DefaultValue, "1,024").Add(r => r.Limit, "4,096").Add(r => r.OnReset, () => reset = true));
        Assert.Equal("custom", One(custom, "[data-testid=chat-option]").GetAttribute("data-state"));
        Assert.Equal("Custom", One(custom, "[data-testid=chat-option-custom]").TextContent.Trim());
        Assert.Equal("2,048", One(custom, "[data-testid=chat-option-value]").TextContent);
        Assert.Equal("Default: 1,024 · limit: 4,096", One(custom, "[data-testid=chat-option-default-value]").TextContent);
        One(custom, "[data-testid=chat-option-reset]").Click();
        Assert.True(reset);
        var standard = context.Render<ChatOptionRow>(p => p.Add(r => r.Key, "temperature").Add(r => r.Label, "Temperature").Add(r => r.Current, "0.2").Add(r => r.DefaultValue, "0.2"));
        Assert.Equal("Default", One(standard, "[data-testid=chat-option-default]").TextContent.Trim());
        Assert.Empty(All(standard, "[data-testid=chat-option-reset]"));
    }

    [Fact]
    public void The_usage_view_shows_totals_and_only_shows_users_to_administrators()
    {
        var totals = new ChatUsageTotals { Conversations = 3, Questions = 12, PromptTokens = 9000, CompletionTokens = 2400, TokensPerSecond = 14.5, FeedbackUp = 4, FeedbackDown = 1, Users = 2 };
        var report = new ChatUsageReport
        {
            Range = "30d", From = DateTimeOffset.UtcNow.AddDays(-30), To = DateTimeOffset.UtcNow, Totals = totals,
            ByModel = [new ChatUsageGroup("local:qwen3-4b-q4km", totals)], ByUser = [new ChatUsageGroup("u1", totals)],
            ByDay = [new ChatUsageDay(DateTimeOffset.UtcNow.Date, 12, 9000, 2400, 0)],
        };
        var own = context.Render<ChatUsageView>(p => p.Add(v => v.Report, report));
        Assert.Contains("12", One(own, "[data-testid=chat-usage-questions]").TextContent, StringComparison.Ordinal);
        Assert.Contains("11,400", One(own, "[data-testid=chat-usage-tokens]").TextContent, StringComparison.Ordinal);
        Assert.Contains("4 / 1", One(own, "[data-testid=chat-usage-feedback]").TextContent, StringComparison.Ordinal);
        Assert.Empty(All(own, "[data-testid=chat-usage-by-user]"));
        Assert.NotNull(One(own, "[data-testid=chat-usage-by-model]"));
        var admin = context.Render<ChatUsageView>(p => p.Add(v => v.Report, report).Add(v => v.ShowUsers, true).Add(v => v.UserLabel, (Func<string, string>)(id => "Alice")));
        Assert.Contains("Alice", One(admin, "[data-testid=chat-usage-by-user]").TextContent, StringComparison.Ordinal);
        var empty = context.Render<ChatUsageView>(p => p.Add(v => v.Report, report with { Totals = new ChatUsageTotals(), ByModel = [], ByDay = [] }));
        Assert.NotNull(One(empty, "[data-testid=chat-usage-empty]"));

        // A period with more answers than the report reads says that the figures are incomplete.
        Assert.Empty(All(own, "[data-testid=chat-usage-truncated]"));
        var truncated = context.Render<ChatUsageView>(p => p.Add(v => v.Report, report with { Truncated = true }));
        Assert.Equal("This period has more than 200,000 answers: the figures cover the first 200,000. Choose a shorter period for complete figures.",
            One(truncated, "[data-testid=chat-usage-truncated]").TextContent.Trim());
    }

    [Fact]
    public void The_language_picker_returns_to_the_current_address_after_the_page_changed_it()
    {
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/chat");
        var cut = context.Render<LanguageSwitch>();
        Assert.Contains("returnUrl=%2Fchat", All(cut, "a[data-ci-langpick-item]")[0].GetAttribute("href"), StringComparison.Ordinal);
        // A new conversation replaces /chat with /chat/{id}: the links follow without a new render of the shell.
        var id = Guid.NewGuid();
        navigation.NavigateTo($"/chat/{id}", new NavigationOptions { ReplaceHistoryEntry = true });
        cut.WaitForAssertion(() => Assert.Contains($"returnUrl=%2Fchat%2F{id}", All(cut, "a[data-ci-langpick-item]")[0].GetAttribute("href"), StringComparison.Ordinal));
        var script = File.ReadAllText(Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "wwwroot", "js", "ci.js"));
        Assert.Contains("url.searchParams.set(\"returnUrl\"", script, StringComparison.Ordinal);
        Assert.Contains("ci-chat-draft", script, StringComparison.Ordinal);
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
