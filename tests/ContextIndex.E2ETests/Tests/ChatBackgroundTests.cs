// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Answers continue in the background: while a long answer streams the user starts a new chat and asks there too (it waits for the model's
/// only chat slot), the conversation list shows "Answering…" and "Waiting for a free slot", then "New answer" for the answer that finished
/// elsewhere (with a polite announcement and a count on "AI chat"), and opening it clears the mark and shows the whole answer. Leaving the
/// chat for another page (and reloading the page, a new circuit) keeps the answer running; coming back attaches to it. Screenshots in light
/// and dark, in Arabic (right to left) and on a phone.
/// </summary>
public sealed class ChatBackgroundTests(ChatServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ChatServerFixture>(fixture, playwright), IClassFixture<ChatServerFixture>
{
    private static readonly LocatorAssertionsToHaveAttributeOptions Long = new() { Timeout = 60_000 };
    private static string? Screenshots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    private ILocator Answer => Page.GetByTestId("chat-answer").Last;

    private ILocator Item(Guid id) => Page.Locator($"[data-testid=chat-conversation][data-conversation-id='{id}']");

    private async Task AskAsync(string question)
    {
        await Page.GetByTestId("chat-input").FillAsync(question);
        await Expect(Page.GetByTestId("chat-send")).ToBeEnabledAsync();
        await Page.GetByTestId("chat-send").ClickAsync();
    }

    private async Task<Guid> CurrentConversationAsync()
    {
        await Expect(Page).ToHaveURLAsync(new Regex("/chat/[0-9a-f-]{36}$"));
        return Guid.Parse(Page.Url[^36..]);
    }

    private async Task ShootAsync(string name, params string[] themes)
    {
        if (Screenshots is not { } directory) return;
        Directory.CreateDirectory(directory);
        foreach (var theme in themes.Length == 0 ? ["light", "dark"] : themes)
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(350);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory, $"chat-background-{name}-{theme}.png") });
        }
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", "light");
    }

    [Fact]
    public async Task A_new_chat_while_an_answer_streams_keeps_it_running_and_the_list_shows_answering_waiting_and_new_answer()
    {
        await Page.SetViewportSizeAsync(1440, 900);
        await GotoAsync("/chat");
        await AskAsync("slow: tell me about rivers");
        var first = await CurrentConversationAsync();
        await Expect(Answer).ToHaveAttributeAsync("data-status", "streaming");
        await Expect(Answer).ToContainTextAsync("step2", new() { Timeout = 30_000 });
        await Expect(Item(first)).ToHaveAttributeAsync("data-state", "generating");
        var answering = Item(first).GetByTestId("chat-conversation-state");
        await Expect(answering).ToHaveAttributeAsync("title", "Answering…");
        await Expect(answering.GetByTestId("chat-conversation-state-text")).ToHaveTextAsync("Answering…");
        // Not cancelled by leaving: "New chat" is available while the answer streams.
        await Expect(Page.GetByTestId("chat-new")).ToBeEnabledAsync();
        await Page.GetByTestId("chat-new").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/chat$"));
        await Expect(Page.GetByTestId("chat-welcome")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("chat-send")).ToBeVisibleAsync();

        // Asking there too: the model has one chat slot, so this question waits for it - and the list says so.
        await AskAsync("What is a river delta?");
        var second = await CurrentConversationAsync();
        Assert.NotEqual(first, second);
        await Expect(Item(second)).ToHaveAttributeAsync("data-state", "queued");
        await Expect(Item(second).GetByTestId("chat-conversation-state")).ToHaveAttributeAsync("title", "Waiting for a free slot (position 1)");
        await Expect(Item(first)).ToHaveAttributeAsync("data-state", "generating");
        await ShootAsync("answering-and-waiting");

        // The first answer finishes while the user is elsewhere: "New answer", announced politely, counted on "AI chat".
        await Expect(Item(first)).ToHaveAttributeAsync("data-state", "unseen", Long);
        await Expect(Item(first).GetByTestId("chat-conversation-state")).ToHaveAttributeAsync("title", "New answer");
        await Expect(Page.GetByTestId("chat-activity-status")).ToContainTextAsync("Answer ready in slow: tell me about rivers");
        var badge = Page.Locator("a.ci-nav-link[href='/chat'] .ci-nav-badge");
        await Expect(badge).ToHaveTextAsync("1 new");
        // The second answer, waiting until now, streams here.
        await Expect(Answer).ToHaveAttributeAsync("data-status", "complete", Long);
        await Expect(Answer).ToContainTextAsync("river delta");
        await Expect(Item(second).GetByTestId("chat-conversation-state")).ToHaveCountAsync(0);
        await ShootAsync("new-answer");

        // Opening it clears the mark and shows the whole answer (written while nobody watched).
        await Item(first).Locator("a").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex($"/chat/{first}$"));
        await Expect(Answer).ToHaveAttributeAsync("data-status", "complete");
        await Expect(Answer).ToContainTextAsync("step60");
        await Expect(Answer).ToContainTextAsync("general answer from model knowledge about: slow: tell me about rivers");
        await Expect(Item(first).GetByTestId("chat-conversation-state")).ToHaveCountAsync(0);
        await Expect(badge).ToHaveCountAsync(0);
        // Also after a reload (stored on the server, not in the page).
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Item(first)).ToBeVisibleAsync();
        await Expect(Item(first).GetByTestId("chat-conversation-state")).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Leaving_the_chat_for_another_page_and_coming_back_keeps_the_answer_and_shows_it_live()
    {
        await Page.SetViewportSizeAsync(1440, 900);
        await GotoAsync("/chat");
        await AskAsync("slow: an answer that keeps going");
        var id = await CurrentConversationAsync();
        await Expect(Answer).ToContainTextAsync("step2", new() { Timeout = 30_000 });

        // Another page of the app (the page and its subscription are gone; the answer is not).
        await Page.Locator("a.ci-nav-link[href='/projects']").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/projects$"));
        await Page.WaitForTimeoutAsync(1200);
        await Page.Locator("a.ci-nav-link[href='/chat']").ClickAsync();
        await Expect(Item(id)).ToHaveAttributeAsync("data-state", "generating");
        await Item(id).Locator("a").ClickAsync();
        // Attached again: what was written so far at once, then the live tokens, and the composer offers Stop.
        await Expect(Answer).ToHaveAttributeAsync("data-status", "streaming");
        await Expect(Answer).ToContainTextAsync("step1 step2");
        await Expect(Page.GetByTestId("chat-stop")).ToBeVisibleAsync();

        // A reload is a new circuit (the old one goes away): the answer still runs, and the page attaches again.
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Answer).ToHaveAttributeAsync("data-status", "complete", Long);
        await Expect(Answer).ToContainTextAsync("step60");
        await Expect(Item(id).GetByTestId("chat-conversation-state")).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_states_work_right_to_left_in_arabic_and_in_the_sheet_on_a_phone()
    {
        await Page.SetViewportSizeAsync(1280, 900);
        await GotoAsync("/culture/set?culture=ar&returnUrl=%2Fchat");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await AskAsync("slow: سؤال طويل");
        var first = await CurrentConversationAsync();
        await Expect(Item(first)).ToHaveAttributeAsync("data-state", "generating");
        await Expect(Item(first).GetByTestId("chat-conversation-state")).ToHaveAttributeAsync("title", "يجيب…");
        await Page.GetByTestId("chat-new").ClickAsync();
        await AskAsync("ما هي الدلتا؟");
        var second = await CurrentConversationAsync();
        await Expect(Item(second)).ToHaveAttributeAsync("data-state", "queued");
        await Expect(Item(second).GetByTestId("chat-conversation-state")).ToHaveAttributeAsync("title", "بانتظار مكان شاغر (الترتيب 1)");
        // Right to left: the state sits at the end of the row (its left side), inside the row.
        var row = await Item(second).Locator("a").BoundingBoxAsync();
        var state = await Item(second).GetByTestId("chat-conversation-state").BoundingBoxAsync();
        var title = await Item(second).Locator(".ci-chat-conversation-title").BoundingBoxAsync();
        Assert.NotNull(row);
        Assert.NotNull(state);
        Assert.NotNull(title);
        Assert.True(state.X < title.X && state.X >= row.X, $"the state is not at the row's end in RTL: state {state.X}, title {title.X}, row {row.X}");
        await ShootAsync("arabic");

        // Phone: the list is a side sheet with the same states; no sideways scrolling.
        await Page.SetViewportSizeAsync(390, 844);
        await Page.GetByTestId("chat-sidebar-toggle").ClickAsync();
        var sheet = Page.GetByTestId("chat-sidebar-drawer");
        await Expect(sheet).ToBeVisibleAsync();
        await Expect(sheet.Locator($"[data-conversation-id='{first}']")).ToHaveAttributeAsync("data-state", new Regex("generating|unseen"), Long);
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), "the page scrolls sideways at 390 px");
        await ShootAsync("arabic-phone");
        await Expect(sheet.Locator($"[data-conversation-id='{first}']")).ToHaveAttributeAsync("data-state", "unseen", Long);
        await ShootAsync("arabic-phone-unseen", "light");
        await Page.Keyboard.PressAsync("Escape");

        // Wait for the second answer before leaving (the next test starts with free slots), and open the first (nothing stays unseen).
        await Expect(Answer).ToHaveAttributeAsync("data-status", "complete", Long);
        await Page.SetViewportSizeAsync(1280, 900);
        await GotoAsync($"/chat/{first}");
        await WaitForInteractiveAsync();
        await Expect(Item(first).GetByTestId("chat-conversation-state")).ToHaveCountAsync(0);
        await GotoAsync("/culture/set?culture=en&returnUrl=%2Fchat");
        await WaitForInteractiveAsync();
        await AssertHealthyAsync();
    }
}
