// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The seeded example projects with the chat enabled on the deterministic provider (two activated models); the Reader may read <c>shop</c>
/// only. A fake SearXNG instance is available for the web search tests (web search itself stays off unless a test enables it).
/// </summary>
public sealed class ChatServerFixture : SeededServerFixture
{
    public FakeSearxng Searxng { get; private set; } = null!;

    protected override AppServerOptions Options => new()
    {
        ConfigureServices = services => services.AddSingleton<IChatBackend, FakeChatBackend>(),
    };

    public override async ValueTask InitializeAsync()
    {
        Searxng = await FakeSearxng.StartAsync();
        await base.InitializeAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Searxng.DisposeAsync();
    }

    protected override async Task SeedAsync(AppServer app)
    {
        await base.SeedAsync(app);
        await app.WithScopeAsync(async sp =>
        {
            var users = sp.GetRequiredService<UserService>();
            var reader = (await users.ListAsync(AppServer.AdminScope, CancellationToken.None)).Single(u => u.UserName == ReaderUser);
            await users.GrantAsync(AppServer.AdminScope, ShopProject, PrincipalType.User, reader.Id, AccessLevel.Read, CancellationToken.None);
        });
        await EnableAsync(app, true);
    }

    public static Task EnableAsync(AppServer app, bool enabled, Func<ChatSettings, ChatSettings>? change = null)
    {
        var settings = new ChatSettings { Enabled = enabled, DefaultModel = FakeChatBackend.Model, ActiveModels = [FakeChatBackend.Second] };
        return app.Services.GetRequiredService<ChatSettingsStore>().SaveAsync(change is null ? settings : change(settings), "e2e", null);
    }
}

/// <summary>
/// AI chat page: ChatGPT-like layout (collapsible conversation sidebar, centered conversation, sticky composer, sources in a side sheet),
/// streamed answers with per-paragraph origin labels, answer-source toggles (projects, web), models, memory, stop, regenerate, rename/delete,
/// phone layout and screenshots.
/// </summary>
public sealed class ChatTests(ChatServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ChatServerFixture>(fixture, playwright), IClassFixture<ChatServerFixture>
{
    private ILocator Answer => Page.GetByTestId("chat-answer").Last;

    private async Task AskAsync(string question)
    {
        await Page.GetByTestId("chat-input").FillAsync(question);
        await Expect(Page.GetByTestId("chat-send")).ToBeEnabledAsync();
        await Page.GetByTestId("chat-send").ClickAsync();
    }

    private async Task AnsweredAsync(string status = "complete") =>
        await Expect(Answer).ToHaveAttributeAsync("data-status", status, new() { Timeout = 30_000 });

    /// <summary>Switches the "My projects" mode on (new conversations start as a general chat).</summary>
    private async Task UseProjectsAsync()
    {
        var toggle = Page.GetByTestId("chat-toggle-projects");
        await Expect(toggle).ToHaveAttributeAsync("aria-pressed", "false");
        await toggle.ClickAsync();
        await Expect(toggle).ToHaveAttributeAsync("aria-pressed", "true");
    }

    /// <summary>Opens the compact source cards under the answer and a card's excerpt in the side sheet.</summary>
    private async Task OpenSourceCardAsync(string? source = null)
    {
        await Answer.GetByTestId("chat-sources-button").ClickAsync();
        await Expect(Answer.GetByTestId("chat-sources-button")).ToHaveAttributeAsync("aria-expanded", "true");
        var cards = Answer.GetByTestId("chat-source-card");
        await (source is null ? cards.First : cards.And(Page.Locator($"[data-source='{source}']"))).ClickAsync();
        await Expect(Page.GetByTestId("chat-evidence")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task A_question_streams_an_answer_with_paragraph_origins_and_the_sources_open_only_on_request()
    {
        await Page.SetViewportSizeAsync(1440, 900);
        await GotoAsync("/chat");
        await Expect(Page.GetByTestId("chat-welcome")).ToContainTextAsync("What can I help with?");
        await Expect(Page.GetByTestId("chat-suggestion").First).ToBeVisibleAsync();
        // The modes are obvious: cards on the welcome screen, toggles in the composer and a summary in the header and under the input.
        await Expect(Page.GetByTestId("chat-mode-card")).ToHaveCountAsync(2);
        await Expect(Page.GetByTestId("chat-mode-general")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(Page.GetByTestId("chat-mode-summary")).ToHaveTextAsync("Answering from: model knowledge");
        await Page.GetByTestId("chat-mode-card").And(Page.Locator("[data-mode=projects]")).ClickAsync();
        await Expect(Page.GetByTestId("chat-toggle-projects")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(Page.GetByTestId("chat-mode-general")).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(Page.GetByTestId("chat-mode-summary")).ToHaveTextAsync("Answering from: projects (All my projects) + model knowledge");
        await Expect(Page.GetByTestId("chat-composer-summary")).ToContainTextAsync("projects (All my projects)");
        await AskAsync("How is an order closed?");
        await Expect(Page).ToHaveURLAsync(new Regex("/chat/[0-9a-f-]{36}$"));
        await Expect(Page.GetByTestId("chat-question").Last).ToHaveTextAsync(new Regex("How is an order closed\\?"));
        await AnsweredAsync();
        await Expect(Page.GetByTestId("chat-title")).ToHaveTextAsync("How is an order closed?");

        // Safe Markdown with highlighted code; every paragraph is labelled with its origin (labels are not buttons or links).
        var body = Answer.GetByTestId("chat-answer-body");
        await Expect(body.Locator(".ci-md-code .tok-k").First).ToHaveTextAsync("SELECT");
        var origins = body.GetByTestId("chat-origin");
        await Expect(origins.First).ToBeVisibleAsync();
        var kinds = await origins.EvaluateAllAsync<string[]>("els => els.map(e => e.dataset.origin)");
        Assert.Contains("project", kinds);
        Assert.Contains("model", kinds);   // the code block is not introduced by a cited paragraph
        await Expect(origins.First).ToContainTextAsync("Shop");
        Assert.Equal(0, await body.Locator(".ci-origin button, .ci-origin a, button.ci-origin, a.ci-origin").CountAsync());
        await Expect(Answer.GetByTestId("chat-attribution-summary")).ToContainTextAsync("From:");
        await Expect(Answer.GetByTestId("chat-attribution-summary")).ToContainTextAsync("Model knowledge (not verified)");

        // The sources are hidden until a source is clicked; a citation opens the side sheet at its excerpt.
        var sheet = Page.GetByTestId("chat-evidence");
        await Expect(sheet).ToBeHiddenAsync();
        var citation = body.Locator("a.ci-cite").First;
        await Expect(citation).ToHaveTextAsync("P1");
        await citation.ClickAsync();
        await Expect(sheet).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/chat/[0-9a-f-]{36}$"));
        var excerpt = sheet.GetByTestId("chat-evidence-item").Filter(new() { Has = Page.GetByTestId("chat-evidence-text") });
        await Expect(excerpt).ToHaveAttributeAsync("data-source", "P1");
        await Expect(sheet.GetByTestId("chat-source-group-project")).ToContainTextAsync("shop");
        var open = excerpt.GetByRole(AriaRole.Link, new() { NameRegex = new Regex("^Open at line \\d+$") });
        await Expect(open).ToHaveAttributeAsync("href", new Regex("^/documents/\\d+\\?line=\\d+$"));
        await Page.Keyboard.PressAsync("Escape");
        await Expect(sheet).ToBeHiddenAsync();
        // ... and so does a compact source card behind "Sources (n)" (collapsed by default).
        await Expect(Answer.GetByTestId("chat-source-cards")).ToBeHiddenAsync();
        await OpenSourceCardAsync("P2");
        await Expect(sheet.GetByTestId("chat-evidence-item").And(Page.Locator("[data-source=P2]")).GetByTestId("chat-evidence-text")).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        // Answers can be rated.
        await Answer.GetByTestId("chat-feedback-up").ClickAsync();
        await Expect(Answer.GetByTestId("chat-feedback-up")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(Answer.GetByTestId("chat-metrics")).ToContainTextAsync("tokens");

        // The conversation is listed under its question.
        await Expect(Page.GetByTestId("chat-conversation").First).ToContainTextAsync("How is an order closed?");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_layout_keeps_the_composer_at_the_bottom_and_the_sidebar_collapses()
    {
        await Page.SetViewportSizeAsync(1440, 800);
        await GotoAsync("/chat");
        for (var i = 1; i <= 3; i++)
        {
            await AskAsync($"Question number {i}: how are orders stored?");
            await Expect(Page.GetByTestId("chat-answer")).ToHaveCountAsync(i, new() { Timeout = 30_000 });
            await AnsweredAsync();
        }
        // The page itself does not scroll: the log does, the composer stays at the bottom of the viewport.
        var tall = await Page.EvaluateAsync<string>("""
            () => document.documentElement.scrollHeight > window.innerHeight + 1
                ? `${document.documentElement.scrollHeight} > ${window.innerHeight}: ` + [...document.querySelectorAll('body *')]
                    .filter(e => e.getBoundingClientRect().bottom > window.innerHeight + 1 && !e.closest('.ci-shell-sidebar'))
                    .slice(0, 8).map(e => `${e.tagName}.${e.className}:${Math.round(e.getBoundingClientRect().bottom)}`).join(' | ')
                    + ` shell:${getComputedStyle(document.querySelector('.ci-shell')).height} has:${document.querySelector('.ci-shell').matches(':has(.ci-page-fullbleed)')}`
                    + ` inner:${getComputedStyle(document.querySelector('.ci-shell-sidebar-inner')).height}/${getComputedStyle(document.querySelector('.ci-shell-sidebar-inner')).overflowY}`
                    + ` css:${[...document.styleSheets].map(s => s.href).join(',')}`
                : ""
            """);
        Assert.True(tall.Length == 0, tall);
        var composer = await Page.GetByTestId("chat-composer").BoundingBoxAsync();
        Assert.NotNull(composer);
        Assert.InRange(composer!.Y + composer.Height, 800 - 40, 800 + 1);
        Assert.True(await Page.GetByTestId("chat-scroll").EvaluateAsync<bool>("e => e.scrollHeight > e.clientHeight"));
        // The conversation column is centered with a comfortable width.
        var log = await Page.GetByTestId("chat-log").BoundingBoxAsync();
        Assert.InRange(log!.Width, 600, 760);

        // Collapse and restore the sidebar; the choice is remembered.
        var sidebar = Page.GetByTestId("chat-conversations");
        await Expect(sidebar).ToBeVisibleAsync();
        await Page.GetByTestId("chat-sidebar-toggle").ClickAsync();
        await Expect(Page.GetByTestId("chat-page")).ToHaveAttributeAsync("data-sidebar", "collapsed");
        await Expect(sidebar).ToBeHiddenAsync();
        await Expect(Page.GetByTestId("chat-new-header")).ToBeVisibleAsync();
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Page.GetByTestId("chat-page")).ToHaveAttributeAsync("data-sidebar", "collapsed");
        await Page.GetByTestId("chat-sidebar-toggle").ClickAsync();
        await Expect(sidebar).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task New_chats_are_general_chats_and_my_projects_is_one_click_away()
    {
        await GotoAsync("/chat");
        var general = Page.GetByTestId("chat-mode-general");
        var projects = Page.GetByTestId("chat-toggle-projects");
        await Expect(general).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(projects).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(Page.GetByTestId("chat-scope-toggle")).ToHaveCountAsync(0);
        await AskAsync("Explain async and await in C#");
        await AnsweredAsync();
        // A single origin is said once by the summary line (no label on every paragraph); no sources.
        await Expect(Answer.GetByTestId("chat-origin")).ToHaveCountAsync(0);
        await Expect(Answer.GetByTestId("chat-attribution-summary")).ToContainTextAsync("Model knowledge (not verified)");
        await Expect(Answer.GetByTestId("chat-sources-button")).ToHaveCountAsync(0);
        // Persisted per conversation.
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Page.GetByTestId("chat-mode-general")).ToHaveAttributeAsync("aria-pressed", "true");

        // Switched to "My projects" in the same conversation: the next answer cites the projects; "General" switches back in one click.
        await UseProjectsAsync();
        await Expect(Page.GetByTestId("chat-scope-toggle")).ToBeVisibleAsync();
        await AskAsync("How is an order closed?");
        await Expect(Page.GetByTestId("chat-answer")).ToHaveCountAsync(2, new() { Timeout = 30_000 });
        await AnsweredAsync();
        await Expect(Answer.GetByTestId("chat-attribution-summary")).ToContainTextAsync("Shop");
        await Expect(Answer.GetByTestId("chat-sources-button")).ToBeVisibleAsync();
        await Page.GetByTestId("chat-mode-general").ClickAsync();
        await Expect(Page.GetByTestId("chat-toggle-projects")).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(Page.GetByTestId("chat-mode-summary")).ToHaveTextAsync("Answering from: model knowledge");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Web_search_is_offered_only_when_enabled_and_shows_where_the_question_goes()
    {
        await GotoAsync("/chat");
        await Expect(Page.GetByTestId("chat-composer")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("chat-toggle-web")).ToHaveCountAsync(0);

        await ChatServerFixture.EnableAsync(Server, true, s => s with
        {
            WebSearch = new WebSearchSettings { Enabled = true, Endpoint = Fixture.Searxng.BaseUrl, FetchPages = 0 },
        });
        try
        {
            await GotoAsync("/chat");
            var web = Page.GetByTestId("chat-toggle-web");
            await Expect(web).ToHaveAttributeAsync("aria-pressed", "false");
            await Expect(Page.GetByTestId("chat-web-notice")).ToHaveCountAsync(0);
            await web.ClickAsync();
            await Expect(web).ToHaveAttributeAsync("aria-pressed", "true");
            await Expect(Page.GetByTestId("chat-web-notice")).ToContainTextAsync("SearXNG");
            await Expect(Page.GetByTestId("chat-web-notice")).ToContainTextAsync("Project content is never sent");
            await Expect(Page.GetByTestId("chat-mode-summary")).ToHaveTextAsync("Answering from: web + model knowledge");
            // General (model knowledge) and Web together: Web is an addition to the source, not a third exclusive mode.
            await Expect(Page.GetByTestId("chat-mode-general")).ToHaveAttributeAsync("aria-pressed", "true");
            await Page.GetByTestId("chat-mode-general").ClickAsync();
            await Expect(web).ToHaveAttributeAsync("aria-pressed", "true");
            var before = Fixture.Searxng.Queries.Count;
            await AskAsync("How do async methods work? note");
            await AnsweredAsync();
            Assert.Equal("How do async methods work? note", Fixture.Searxng.Queries.Skip(before).Single());
            var kinds = await Answer.GetByTestId("chat-origin").EvaluateAllAsync<string[]>("els => els.map(e => e.dataset.origin)");
            Assert.Contains("web", kinds);
            Assert.Contains("model", kinds);
            await Expect(Answer.GetByTestId("chat-attribution-summary")).ToContainTextAsync("learn.example.test");
            await OpenSourceCardAsync("W1");
            var group = Page.GetByTestId("chat-evidence").GetByTestId("chat-source-group-web");
            await Expect(group).ToContainTextAsync("learn.example.test");
            await Expect(group).ToContainTextAsync("Snippet only");
            await Page.Keyboard.PressAsync("Escape");
        }
        finally
        {
            await ChatServerFixture.EnableAsync(Server, true);
        }
        await GotoAsync("/chat");
        await Expect(Page.GetByTestId("chat-composer")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("chat-toggle-web")).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Activated_models_are_offered_and_the_last_choice_is_preselected()
    {
        await GotoAsync("/chat");
        // One entry per activated model: the default model carries the "Default" badge (no separate "Default (…)" entry).
        var picker = Page.GetByTestId("chat-model");
        await Expect(picker).ToHaveAttributeAsync("aria-haspopup", "listbox");
        await picker.ClickAsync();
        var options = Page.GetByTestId("chat-model-list").GetByRole(AriaRole.Option);
        await Expect(options).ToHaveCountAsync(2);
        await Expect(options.First).ToHaveAttributeAsync("data-ref", FakeChatBackend.Model);
        await Expect(options.First.GetByTestId("chat-model-default-badge")).ToHaveTextAsync("Default");
        await Expect(Page.GetByTestId("chat-model-list").Locator("[role=option][aria-selected=true]")).ToHaveCountAsync(1);
        // Closing is a round trip: until the list is gone, a click on the button would close it instead of opening it.
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page.GetByTestId("chat-model-popover")).ToHaveCountAsync(0);
        await ChooseModelAsync(FakeChatBackend.Second);
        await AskAsync("Which model answers?");
        await AnsweredAsync();
        await Expect(Answer.GetByTestId("chat-answer-model")).ToHaveTextAsync("Second test model");
        await Expect(Answer.GetByTestId("chat-answer-model")).ToHaveAttributeAsync("title", FakeChatBackend.Second);
        await Page.GetByTestId("chat-new").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/chat$"));
        await Expect(Page.GetByTestId("chat-model")).ToHaveAttributeAsync("data-value", FakeChatBackend.Second);
        // Back to the default for the other tests.
        await ChooseModelAsync("");
        await AskAsync("Back to the default model");
        await AnsweredAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Memory_notes_are_proposed_accepted_edited_and_exported_by_the_user()
    {
        await GotoAsync("/chat");
        await AskAsync("Remember that I prefer answers with tables.");
        await AnsweredAsync();
        var proposal = Answer.GetByTestId("chat-memory-proposal");
        await Expect(proposal).ToContainTextAsync("I prefer answers with tables");
        await proposal.GetByTestId("chat-memory-accept").ClickAsync();
        await Expect(proposal).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("chat-memory-open")).ToContainTextAsync("Memory on");

        await Page.GetByTestId("chat-memory-open").ClickAsync();
        var sheet = Page.GetByTestId("chat-memory-drawer");
        var text = sheet.GetByTestId("chat-memory-text");
        await Expect(text).ToHaveValueAsync("- I prefer answers with tables");
        // Built at run time: no source line looks like a real token to secret scanners.
        await text.FillAsync("- I prefer answers with tables\n- Deploy key " + "ghp" + "_" + new string('a', 36));
        await sheet.GetByTestId("chat-memory-save").ClickAsync();
        await Expect(text).ToHaveValueAsync("- I prefer answers with tables\n- Deploy key [REDACTED]");
        await Expect(sheet.GetByTestId("chat-memory-export")).ToHaveAttributeAsync("href", new Regex("^/api/v1/chat/conversations/[0-9a-f-]{36}/memory\\.md$"));
        await Page.Keyboard.PressAsync("Escape");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_reader_only_gets_evidence_from_readable_projects()
    {
        await SwitchUserAsync(SeededServerFixture.ReaderUser, SeededServerFixture.ReaderPassword);
        await GotoAsync("/chat");
        await UseProjectsAsync();
        await AskAsync("What documentation exists about orders and invoices?");
        await AnsweredAsync();
        if (await Answer.GetByTestId("chat-sources-button").CountAsync() > 0)
        {
            await OpenSourceCardAsync();
            var items = Page.GetByTestId("chat-evidence").GetByTestId("chat-evidence-item");
            await Expect(items.First).ToBeVisibleAsync();
            foreach (var item in await items.AllAsync())
                await Expect(item).ToContainTextAsync("shop");
            await Expect(Page.GetByTestId("chat-evidence")).Not.ToContainTextAsync("legacy");
        }
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Citations_of_sources_that_were_not_retrieved_are_flagged()
    {
        await GotoAsync("/chat");
        await UseProjectsAsync();
        await AskAsync("Please fabricate how orders are closed");
        await AnsweredAsync();
        await Expect(Answer.GetByTestId("chat-invalid-citations")).ToContainTextAsync("P42");
        await Expect(Answer.Locator(".ci-cite-invalid")).ToHaveTextAsync("P42?");
        await Expect(Answer.Locator("a.ci-cite", new() { HasText = "P42" })).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Stop_ends_the_answer_keeps_the_partial_text_and_regenerate_replaces_it()
    {
        await GotoAsync("/chat");
        await AskAsync("slow: describe the order tables");
        await Expect(Page.GetByTestId("chat-stop")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("chat-answer-body").Last).ToContainTextAsync("step3", new() { Timeout = 30_000 });
        await Page.GetByTestId("chat-stop").ClickAsync();
        await AnsweredAsync("stopped");
        await Expect(Answer).ToContainTextAsync("Stopped");
        await Expect(Answer.GetByTestId("chat-answer-body")).ToContainTextAsync("step1");
        await Expect(Page.GetByTestId("chat-send")).ToBeVisibleAsync();

        await Answer.GetByTestId("chat-regenerate").ClickAsync();
        await Expect(Page.GetByTestId("chat-stop")).ToBeVisibleAsync();
        await Page.GetByTestId("chat-stop").ClickAsync();
        await AnsweredAsync("stopped");
        await Expect(Page.GetByTestId("chat-answer")).ToHaveCountAsync(1);
        await Expect(Page.GetByTestId("chat-question")).ToHaveCountAsync(1);

        // Every stop on the page is audited, once (the same service and event as the API's stop).
        var conversation = Regex.Match(Page.Url, "/chat/([0-9a-fA-F-]{36})").Groups[1].Value.ToLowerInvariant();
        Assert.NotEmpty(conversation);
        await EventuallyAsync(() => Server.WithScopeAsync(sp => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(
                sp.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>().AuditEvents
                    .Where(a => a.Action == "chat.answer-stopped" && a.Target == conversation))),
            count => count == 2, "one audit event per stop");
        await AssertHealthyAsync();
    }

    /// <summary>
    /// Regression: the Stop button shows as soon as Send or Regenerate is pressed, but the answer can only be stopped once the question is
    /// stored. Stop pressed before that was lost (the answer ran to its end; seen on two cores under load), or ended the start with an error.
    /// The start is held here, so the click lands in that moment: the answer is stopped as soon as it has started and stored as stopped.
    /// </summary>
    [Fact]
    public async Task Stop_pressed_while_the_answer_is_starting_stops_it()
    {
        await GotoAsync("/chat");
        await AskAsync("slow: which tables store orders?");
        await Expect(Page.GetByTestId("chat-stop")).ToBeVisibleAsync();
        await Page.GetByTestId("chat-stop").ClickAsync();
        await AnsweredAsync("stopped");

        var backend = Server.Services.GetServices<IChatBackend>().OfType<FakeChatBackend>().Single();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        backend.HoldStart = start;
        try
        {
            await Answer.GetByTestId("chat-regenerate").ClickAsync();
            await Expect(Page.GetByTestId("chat-stop")).ToBeVisibleAsync();
            await Page.GetByTestId("chat-stop").ClickAsync();
        }
        finally
        {
            backend.HoldStart = null;
            start.TrySetResult();
        }
        await AnsweredAsync("stopped");
        await Expect(Answer).ToContainTextAsync("Stopped");
        await Expect(Answer).Not.ToContainTextAsync("step60");
        await Expect(Page.GetByTestId("chat-answer")).ToHaveCountAsync(1);
        await Expect(Page.GetByTestId("chat-question")).ToHaveCountAsync(1);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Conversations_can_be_renamed_and_deleted()
    {
        await GotoAsync("/chat");
        await AskAsync("Which tables store orders?");
        await AnsweredAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Rename conversation", Exact = true }).ClickAsync();
        await Page.GetByTestId("chat-title-input").FillAsync("Order tables");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await Expect(Page.GetByTestId("chat-title")).ToHaveTextAsync("Order tables");
        // Exact title: HasText is a case-insensitive substring match and would also find other tests' conversations.
        var entry = Page.GetByTestId("chat-conversation")
            .Filter(new() { Has = Page.Locator(".ci-chat-conversation-title", new() { HasTextRegex = new Regex("^Order tables$") }) });
        await Expect(entry).ToHaveCountAsync(1);

        // Renaming from the sidebar.
        await entry.GetByTestId("chat-rename").ClickAsync();
        await Page.GetByTestId("chat-rename-input").FillAsync("Order storage");
        await Page.GetByTestId("chat-rename-input").PressAsync("Enter");
        var renamed = Page.GetByTestId("chat-conversation")
            .Filter(new() { Has = Page.Locator(".ci-chat-conversation-title", new() { HasTextRegex = new Regex("^Order storage$") }) });
        await Expect(renamed).ToHaveCountAsync(1);
        await Expect(Page.GetByTestId("chat-title")).ToHaveTextAsync("Order storage");

        await renamed.GetByTestId("chat-delete").ClickAsync();
        await ConfirmDialogAsync("Delete conversation");
        await Expect(renamed).ToHaveCountAsync(0);
        await Expect(Page).ToHaveURLAsync(new Regex("/chat$"));
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_disabled_chat_explains_itself_and_cannot_be_used()
    {
        await ChatServerFixture.EnableAsync(Server, false);
        try
        {
            await GotoAsync("/chat");
            await Expect(Page.GetByTestId("chat-status-warning")).ToContainTextAsync("The AI chat is disabled");
            await Expect(Page.GetByTestId("chat-input")).ToBeDisabledAsync();
            await Expect(Page.GetByTestId("chat-send")).ToBeDisabledAsync();
        }
        finally
        {
            await ChatServerFixture.EnableAsync(Server, true);
        }
    }

    /// <summary>
    /// The state of the empty composer: its value, whether the placeholder shows, a direction set on the element, its direction and the page's,
    /// and the elements that cover the field after the placeholder text (sampled with elementFromPoint along the first line).
    /// </summary>
    private const string EmptyComposerProbe = """
        () => {
          const ta = document.getElementById('chat-question');
          const cs = getComputedStyle(ta), ph = getComputedStyle(ta, '::placeholder');
          const ctx = document.createElement('canvas').getContext('2d');
          ctx.font = `${ph.fontStyle} ${ph.fontWeight} ${ph.fontSize} ${ph.fontFamily}`;
          const width = ctx.measureText(ta.placeholder).width;
          const r = ta.getBoundingClientRect();
          const rtl = cs.direction === 'rtl';
          const y = r.top + parseFloat(cs.paddingTop) + parseFloat(cs.lineHeight) / 2;
          const from = rtl ? r.right - parseFloat(cs.paddingRight) - width - 2 : r.left + parseFloat(cs.paddingLeft) + width + 2;
          const to = rtl ? r.left + 1 : r.right - 1;
          const covering = new Set();
          for (let i = 0; i <= 16; i++) {
            const top = document.elementFromPoint(from + (to - from) * i / 16, y);
            if (top !== ta) covering.add(top ? `${top.tagName.toLowerCase()}.${top.className}` : 'nothing');
          }
          return `value=${JSON.stringify(ta.value)} selection=${ta.selectionStart},${ta.selectionEnd} placeholder=${ta.matches(':placeholder-shown')} dir=${ta.getAttribute('dir') ?? ''} `
            + `direction=${cs.direction} page=${document.documentElement.dir || 'ltr'} covering=${[...covering].join(',')}`;
        }
        """;

    /// <summary>
    /// What the Windows text-direction shortcut (Ctrl+Shift with a right-to-left keyboard layout installed) does in Chromium browsers: the focused
    /// field gets a dir attribute and a plain input event (observed in Edge with real key presses).
    /// </summary>
    private Task ChooseDirectionAsync(string direction) =>
        Page.Locator("#chat-question").EvaluateAsync("(e, d) => { e.setAttribute('dir', d); e.dispatchEvent(new Event('input', { bubbles: true })); }", direction);

    private async Task ExpectEmptyComposerAsync(string state, string page = "ltr")
    {
        var expected = $"value=\"\" selection=0,0 placeholder=true dir= direction={page} page={page} covering=";
        await EventuallyAsync(() => Page.EvaluateAsync<string>(EmptyComposerProbe), s => s == expected, $"the empty composer ({state}); expected {expected}");
    }

    /// <summary>
    /// The pixels of the empty composer's first line (a screenshot of the field with its caret), analyzed in the page: columns with a vertical
    /// run of contrasting pixels at least half a line tall (a caret or any other bar) at the start of the line, and after the placeholder text.
    /// </summary>
    private const string ComposerMarks = """
        async png => {
          const ta = document.getElementById('chat-question');
          const cs = getComputedStyle(ta), ph = getComputedStyle(ta, '::placeholder');
          const ctx = document.createElement('canvas').getContext('2d');
          ctx.font = `${ph.fontStyle} ${ph.fontWeight} ${ph.fontSize} ${ph.fontFamily}`;
          const width = ctx.measureText(ta.placeholder).width;
          const image = new Image();
          await new Promise((resolve, reject) => { image.onload = resolve; image.onerror = reject; image.src = 'data:image/png;base64,' + png; });
          const canvas = document.createElement('canvas');
          canvas.width = image.width; canvas.height = image.height;
          const g = canvas.getContext('2d');
          g.drawImage(image, 0, 0);
          const scale = image.width / ta.getBoundingClientRect().width;
          const data = g.getImageData(0, 0, canvas.width, canvas.height).data;
          const at = (x, y) => { const i = (y * canvas.width + x) * 4; return [data[i], data[i + 1], data[i + 2]]; };
          const top = Math.round(parseFloat(cs.paddingTop) * scale), line = Math.round(parseFloat(cs.lineHeight) * scale);
          const background = at(canvas.width - 2, top + 1);
          const contrasting = (x, y) => { const p = at(x, y); return Math.abs(p[0] - background[0]) + Math.abs(p[1] - background[1]) + Math.abs(p[2] - background[2]) > 150; };
          const bar = x => { let run = 0, best = 0; for (let y = top; y < Math.min(top + line, canvas.height); y++) { run = contrasting(x, y) ? run + 1 : 0; best = Math.max(best, run); } return best >= line / 2; };
          const start = Math.round(parseFloat(cs.paddingLeft) * scale), end = Math.ceil((parseFloat(cs.paddingLeft) + width + 2) * scale);
          const columns = (from, to) => { const found = []; for (let x = from; x < to; x++) if (bar(x)) found.push(x); return found; };
          return { start: columns(Math.max(0, start - 2), start + Math.round(3 * scale)).length > 0, after: columns(end, canvas.width - 1) };
        }
        """;

    /// <summary>Nothing is drawn after the placeholder of the focused empty composer in frames across the caret's blink cycle.</summary>
    private async Task ExpectNothingAfterThePlaceholderAsync(string state)
    {
        var input = Page.GetByTestId("chat-input");
        await Expect(input).ToBeFocusedAsync();
        var caretSeen = false;
        for (var frame = 0; frame < 8; frame++)
        {
            var png = await input.ScreenshotAsync(new() { Caret = ScreenshotCaret.Initial, Animations = ScreenshotAnimations.Allow });
            var marks = await Page.EvaluateAsync<JsonElement>(ComposerMarks, Convert.ToBase64String(png));
            Assert.True(marks.GetProperty("after").GetArrayLength() == 0, $"A bar is drawn after the placeholder of the empty composer ({state}) at columns {marks.GetProperty("after")}.");
            caretSeen |= marks.GetProperty("start").GetBoolean();
            await Page.WaitForTimeoutAsync(150);
        }
        // The analysis sees the caret where it belongs (before the placeholder): it does find bars.
        Assert.True(caretSeen, $"The caret of the focused empty composer was not seen at the start of the line ({state}).");
    }

    [Fact]
    public async Task Nothing_is_drawn_after_the_placeholder_of_the_empty_composer()
    {
        await Page.SetViewportSizeAsync(1440, 900);
        await GotoAsync("/chat");
        var input = Page.GetByTestId("chat-input");
        await ExpectEmptyComposerAsync("after the page loaded");
        await input.FocusAsync();
        await ExpectEmptyComposerAsync("focused after the page loaded");

        // Sending empties the composer; while the answer streams and after it.
        await AskAsync("First question about orders");
        await AnsweredAsync();
        await ExpectEmptyComposerAsync("after the answer");
        await AskAsync("A slow question about orders");
        await Expect(Page.GetByTestId("chat-stop")).ToBeVisibleAsync();
        await ExpectEmptyComposerAsync("while the answer streams");
        await AnsweredAsync();
        await ExpectEmptyComposerAsync("after the stream ended");

        // Typed and sent with Enter, then a long answer streamed fast (like a local model on a GPU) while the composer keeps the focus: the
        // empty composer shows its placeholder with the caret before it, and nothing after it (also after the mouse moved away and a click).
        await input.ClickAsync();
        await Page.Keyboard.TypeAsync("long answer?");
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page.GetByTestId("chat-stop")).ToBeVisibleAsync();
        await ExpectEmptyComposerAsync("while a long answer streams fast");
        await ExpectNothingAfterThePlaceholderAsync("while a long answer streams fast");
        await AnsweredAsync();
        await Expect(Answer).ToContainTextAsync("word400.");
        await ExpectEmptyComposerAsync("after a long answer to a question sent with Enter");
        await ExpectNothingAfterThePlaceholderAsync("after a long answer to a question sent with Enter");
        await Page.Mouse.MoveAsync(10, 10);
        await input.ClickAsync();
        await Page.Keyboard.PressAsync("ArrowLeft");
        await ExpectNothingAfterThePlaceholderAsync("after a click into the composer and a key press");

        // Switching conversations.
        await Page.GetByTestId("chat-new").ClickAsync();
        await Expect(Page.GetByTestId("chat-welcome")).ToBeVisibleAsync();
        await ExpectEmptyComposerAsync("in a new conversation");
        await Page.GetByTestId("chat-conversation").First.Locator("a").ClickAsync();
        await Expect(Page.GetByTestId("chat-answer")).ToHaveCountAsync(3);
        await input.FocusAsync();
        await ExpectEmptyComposerAsync("after switching the conversation");

        // The cause: a text direction chosen with Ctrl+Shift stayed on the element after the question was sent, so the placeholder moved to the
        // other side and the caret blinked right after it. The choice applies while writing; the empty composer returns to the page's direction.
        await ChooseDirectionAsync("rtl");
        Assert.Equal("rtl", await input.GetAttributeAsync("dir"));
        await Page.Keyboard.TypeAsync("Hello there");
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page.GetByTestId("chat-question").Last).ToContainTextAsync("Hello there");
        await ExpectEmptyComposerAsync("after sending a question written right-to-left");
        await AnsweredAsync();
        await ChooseDirectionAsync("rtl");
        await input.BlurAsync();
        await ExpectEmptyComposerAsync("after leaving the empty composer with a chosen direction");

        // Ctrl+K opens the global search and Escape closes it.
        await input.FocusAsync();
        await Page.Keyboard.PressAsync("ControlOrMeta+K");
        await Expect(Page.GetByRole(AriaRole.Combobox, new() { Name = "Search everything" })).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Escape");
        await input.FocusAsync();
        await ExpectEmptyComposerAsync("after the global search");

        // Arabic (right-to-left page, dark theme): the language switch keeps a draft; cleared, the composer is empty again.
        await input.FillAsync("A draft question");
        await Page.GetByTestId("language-picker-trigger").ClickAsync();
        await Page.GetByTestId("language-option-ar").ClickAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await WaitForInteractiveAsync();
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", "dark");
        await Expect(input).ToHaveValueAsync("A draft question");
        await input.FocusAsync();
        await Page.Keyboard.PressAsync("ControlOrMeta+A");
        await Page.Keyboard.PressAsync("Backspace");
        await ExpectEmptyComposerAsync("after the language switch with a draft, cleared", "rtl");
        await ChooseDirectionAsync("ltr");
        await Page.Keyboard.TypeAsync("Hello again");
        await Page.Keyboard.PressAsync("Enter");
        await ExpectEmptyComposerAsync("after sending a question written left-to-right on the Arabic page", "rtl");
        await AnsweredAsync();
        await Page.GetByTestId("language-picker-trigger").ClickAsync();
        await Page.GetByTestId("language-option-en").ClickAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "ltr");
        await WaitForInteractiveAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_chat_fits_a_phone_screen_with_the_conversations_in_a_side_sheet()
    {
        await Page.SetViewportSizeAsync(390, 844);
        await GotoAsync("/chat");
        await Expect(Page.GetByTestId("chat-conversations")).ToBeHiddenAsync();
        await AskAsync("How is an order closed?");
        await AnsweredAsync();
        var overflow = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth + 1");
        Assert.False(overflow, "The chat page scrolls horizontally at 390 px.");
        var composer = await Page.GetByTestId("chat-composer").BoundingBoxAsync();
        Assert.InRange(composer!.Y + composer.Height, 844 - 40, 844 + 1);
        await Page.GetByTestId("chat-sidebar-toggle").ClickAsync();
        var sheet = Page.GetByTestId("chat-sidebar-drawer");
        await Expect(sheet).ToBeVisibleAsync();
        await Expect(sheet.GetByTestId("chat-conversation").First).ToContainTextAsync("How is an order closed?");
        await Page.Keyboard.PressAsync("Escape");
        await Expect(sheet).ToBeHiddenAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Screenshots_of_the_chat_in_light_and_dark_mode_on_desktop_and_phone()
    {
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        Assert.SkipWhen(string.IsNullOrEmpty(directory), "Set CONTEXTINDEX_E2E_SCREENSHOTS to a folder to capture screenshots.");
        Directory.CreateDirectory(directory!);
        foreach (var (width, height, suffix) in new[] { (1440, 900, ""), (390, 844, "-phone") })
        {
            await Page.SetViewportSizeAsync(width, height);
            await GotoAsync("/chat");
            await Expect(Page.GetByTestId("chat-welcome")).ToBeVisibleAsync();
            await ShootAsync(directory!, "chat-empty" + suffix);
            await AskAsync("Explain async and await in C#");
            await AnsweredAsync();
            await ShootAsync(directory!, "chat-general" + suffix);

            await Page.GetByTestId(width > 800 ? "chat-new" : "chat-new-header").ClickAsync();
            await UseProjectsAsync();
            await AskAsync("How is an order closed and which procedure does it? note");
            await AnsweredAsync();
            await Answer.GetByTestId("chat-sources-button").ClickAsync();
            await Expect(Answer.GetByTestId("chat-source-cards")).ToBeVisibleAsync();
            await ShootAsync(directory!, "chat-project" + suffix);
            await Answer.Locator("a.ci-cite").First.ClickAsync();
            await Expect(Page.GetByTestId("chat-evidence-text")).ToBeVisibleAsync();
            await ShootAsync(directory!, "chat-sources" + suffix);
            await Page.Keyboard.PressAsync("Escape");
        }

        await ChatServerFixture.EnableAsync(Server, true, s => s with
        {
            WebSearch = new WebSearchSettings { Enabled = true, Endpoint = Fixture.Searxng.BaseUrl, FetchPages = 0 },
        });
        try
        {
            foreach (var (width, height, suffix) in new[] { (1440, 900, ""), (390, 844, "-phone") })
            {
                await Page.SetViewportSizeAsync(width, height);
                await GotoAsync("/chat");
                await Page.GetByTestId("chat-toggle-web").ClickAsync();
                await Expect(Page.GetByTestId("chat-web-notice")).ToBeVisibleAsync();
                await ShootAsync(directory!, "chat-web-empty" + suffix);
                await AskAsync("How do async methods work? note");
                await AnsweredAsync();
                await Answer.GetByTestId("chat-sources-button").ClickAsync();
                await ShootAsync(directory!, "chat-web" + suffix);
            }
        }
        finally
        {
            await ChatServerFixture.EnableAsync(Server, true);
        }
    }

    private async Task ShootAsync(string directory, string name)
    {
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(400);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory, $"{name}-{theme}.png") });
        }
    }
}
