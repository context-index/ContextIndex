// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.E2ETests.Infrastructure;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The owner's flow: "give me list of my projects" in a General conversation is not answered with "I don't have access to your projects" -
/// the assistant asks for access with a card (what would be read, which projects, nothing is changed). Allow switches the conversation to
/// "My projects" and answers the same question with the project list; Allow once answers it with the project list without changing the
/// conversation (the next question asks again); Cancel (or Esc) answers from general knowledge. Also in Arabic (RTL) and on a phone. Screenshots (light and dark) when <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> is set.
/// </summary>
public sealed class ChatConsentTests(AssistantServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<AssistantServerFixture>(fixture, playwright), IClassFixture<AssistantServerFixture>
{
    private const string Question = "give me list of my projects";

    private ILocator Answer => Page.GetByTestId("chat-answer").Last;

    private ILocator Card => Page.GetByTestId("chat-consent").Last;

    private static string? Screenshots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    private async Task StartGeneralAsync()
    {
        await GotoAsync("/chat");
        await ChooseModelAsync(FakeChatBackend.Model);
        var general = Page.GetByTestId("chat-mode-general");
        if (await general.GetAttributeAsync("aria-pressed") != "true") await general.ClickAsync();
        await Expect(general).ToHaveAttributeAsync("aria-pressed", "true");
    }

    private async Task AskAsync(string question)
    {
        await Page.GetByTestId("chat-input").FillAsync(question);
        await Expect(Page.GetByTestId("chat-send")).ToBeEnabledAsync();
        await Page.GetByTestId("chat-send").ClickAsync();
    }

    private async Task ShootAsync(string name)
    {
        if (Screenshots is not { } directory) return;
        Directory.CreateDirectory(directory);
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(300);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory, $"{name}-{theme}.png") });
        }
    }

    [Fact]
    public async Task Allow_switches_to_my_projects_and_answers_the_same_question_with_the_project_list()
    {
        await Page.SetViewportSizeAsync(1280, 900);
        await StartGeneralAsync();
        await Expect(Page.GetByTestId("chat-mode-summary")).ToHaveTextAsync("Answering from: model knowledge");
        await AskAsync(Question);

        // The assistant asks instead of answering: its turn (assistant mark), a labelled group that takes the focus.
        await Expect(Card).ToHaveAttributeAsync("data-state", "pending");
        await Expect(Card.GetByTestId("chat-assistant-avatar").Locator("svg.ci-assistant-mark")).ToBeVisibleAsync();
        var group = Card.GetByTestId("chat-consent-card");
        await Expect(group).ToHaveAttributeAsync("role", "group");
        await Expect(group).ToBeFocusedAsync();
        await Expect(Card.GetByRole(AriaRole.Heading, new() { Name = "Allow access to your projects?" })).ToBeVisibleAsync();
        await Expect(Card.GetByTestId("chat-consent-access")).ToContainTextAsync("Search over the indexed files and documents");
        await Expect(Card.GetByTestId("chat-consent-projects")).ToContainTextAsync("Shop system");
        await Expect(Card.GetByTestId("chat-consent-projects")).ToContainTextAsync("Legacy docs");
        await Expect(Card.GetByTestId("chat-consent-safe")).ToHaveTextAsync("Nothing is changed. Secret files are never read.");
        await Expect(Page.GetByTestId("chat-answer")).ToHaveCountAsync(0);
        await ShootAsync("consent-request");

        await Card.GetByTestId("chat-consent-allow").ClickAsync();
        await Expect(Card).ToHaveAttributeAsync("data-state", "allowed");
        await Expect(Card.GetByTestId("chat-consent-outcome")).ToHaveTextAsync("Access allowed · My projects (2)");
        await Expect(Answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 30_000 });
        var body = Answer.GetByTestId("chat-answer-body");
        await Expect(body).ToContainTextAsync("Shop system");
        await Expect(body).ToContainTextAsync("Legacy docs");
        await Expect(Answer.GetByTestId("chat-tool-call")).ToContainTextAsync("Listed your projects (2)");
        // The question was not asked twice; the header says where answers come from now.
        await Expect(Page.GetByTestId("chat-question")).ToHaveCountAsync(1);
        await Expect(Page.GetByTestId("chat-mode-summary")).ToHaveTextAsync("Answering from: projects (All my projects) + model knowledge");
        await Expect(Page.GetByTestId("chat-toggle-projects")).ToHaveAttributeAsync("aria-pressed", "true");
        await ShootAsync("consent-allowed");

        // The decided request stays in the history.
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Card.GetByTestId("chat-consent-outcome")).ToHaveTextAsync("Access allowed · My projects (2)");
        await Expect(Answer.GetByTestId("chat-answer-body")).ToContainTextAsync("Shop system");
        if (Screenshots is not null)
        {
            await Page.SetViewportSizeAsync(390, 844);
            await ShootAsync("consent-allowed-phone");
        }
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Allow_once_answers_with_the_project_list_and_asks_again_next_time()
    {
        await Page.SetViewportSizeAsync(1280, 900);
        await StartGeneralAsync();
        await AskAsync(Question);
        await Expect(Card).ToHaveAttributeAsync("data-state", "pending");
        var once = Card.GetByTestId("chat-consent-allow-once");
        await Expect(once).ToHaveTextAsync("Allow once");
        await Expect(once).ToHaveAttributeAsync("title", "Only for this answer. The conversation stays as it is, and I'll ask again next time.");
        await once.ClickAsync();

        await Expect(Card).ToHaveAttributeAsync("data-state", "allowed-once");
        await Expect(Card.GetByTestId("chat-consent-outcome")).ToHaveTextAsync("Access allowed once · Projects (2)");
        await Expect(Answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 30_000 });
        await Expect(Answer.GetByTestId("chat-answer-body")).ToContainTextAsync("Shop system");
        await Expect(Answer.GetByTestId("chat-tool-call")).ToContainTextAsync("Listed your projects (2)");
        // Not remembered: the conversation is still a general chat ...
        await Expect(Page.GetByTestId("chat-mode-summary")).ToHaveTextAsync("Answering from: model knowledge");
        await Expect(Page.GetByTestId("chat-toggle-projects")).Not.ToHaveAttributeAsync("aria-pressed", "true");
        await ShootAsync("consent-allowed-once");

        // ... and the next question about the projects asks again.
        await AskAsync("show me my projects please");
        await Expect(Page.GetByTestId("chat-consent")).ToHaveCountAsync(2);
        await Expect(Card).ToHaveAttributeAsync("data-state", "pending");
        await Card.GetByTestId("chat-consent-cancel").ClickAsync();
        await Expect(Card).ToHaveAttributeAsync("data-state", "declined");

        // The decision stays in the history.
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Page.GetByTestId("chat-consent").First.GetByTestId("chat-consent-outcome")).ToHaveTextAsync("Access allowed once · Projects (2)");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Cancel_and_escape_answer_from_general_knowledge()
    {
        await Page.SetViewportSizeAsync(1280, 900);
        await StartGeneralAsync();
        await AskAsync(Question);
        await Expect(Card).ToHaveAttributeAsync("data-state", "pending");
        await Card.GetByTestId("chat-consent-cancel").ClickAsync();
        await Expect(Card).ToHaveAttributeAsync("data-state", "declined");
        await Expect(Card.GetByTestId("chat-consent-outcome")).ToHaveTextAsync("Access declined");
        await Expect(Answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 30_000 });
        await Expect(Answer.GetByTestId("chat-answer-body")).ToContainTextAsync("general answer from model knowledge");
        await Expect(Answer.GetByTestId("chat-answer-body")).Not.ToContainTextAsync("Shop system");
        await Expect(Answer.GetByTestId("chat-tool-call")).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("chat-mode-summary")).ToHaveTextAsync("Answering from: model knowledge");
        await ShootAsync("consent-declined");

        // Esc on the request is Cancel as well.
        await AskAsync("show me my projects please");
        await Expect(Card).ToHaveAttributeAsync("data-state", "pending");
        await Expect(Card.GetByTestId("chat-consent-card")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Card).ToHaveAttributeAsync("data-state", "declined");
        await Expect(Answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 30_000 });
        await Expect(Page.GetByTestId("chat-consent")).ToHaveCountAsync(2);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_request_works_in_arabic_right_to_left_and_on_a_phone()
    {
        await Page.SetViewportSizeAsync(1280, 900);
        await StartGeneralAsync();
        await SwitchLanguageAsync("ar");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await AskAsync("أعطني قائمة بمشاريعي");
        await Expect(Card).ToHaveAttributeAsync("data-state", "pending");
        await Expect(Card.GetByTestId("chat-consent-title")).ToHaveTextAsync("هل تسمح بالوصول إلى مشاريعك؟");
        await Expect(Card.GetByTestId("chat-consent-allow")).ToHaveTextAsync("السماح لهذه المحادثة");
        await ShootAsync("consent-request-arabic");
        await Page.SetViewportSizeAsync(390, 844);
        await Expect(Card.GetByTestId("chat-consent-allow")).ToBeVisibleAsync();
        // No horizontal scrolling on a phone.
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"));
        await ShootAsync("consent-request-arabic-phone");

        await Card.GetByTestId("chat-consent-allow").ClickAsync();
        await Expect(Card).ToHaveAttributeAsync("data-state", "allowed");
        await Expect(Answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 30_000 });
        await Expect(Answer.GetByTestId("chat-answer-body")).ToContainTextAsync("Shop system");
        await ShootAsync("consent-allowed-arabic-phone");
        await Page.SetViewportSizeAsync(1280, 900);
        await ShootAsync("consent-allowed-arabic");
        await AssertHealthyAsync();
    }

    /// <summary>
    /// Regression: a language switch reloads the page, and the prerendered composer was editable before the circuit took over. Text typed
    /// in that moment was discarded when the interactive page replaced the prerendered one, so the composer was empty and Send stayed
    /// disabled. The script that starts the circuit is held back here, so the prerendered page is reliably observable: the composer is
    /// read-only until the page is interactive, and the question typed then can be sent.
    /// </summary>
    [Fact]
    public async Task A_question_typed_right_after_a_language_switch_can_be_sent()
    {
        await Page.SetViewportSizeAsync(1280, 900);
        await StartGeneralAsync();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // Routing also turns off the HTTP cache, so the reload requests the script again.
        await Page.RouteAsync("**/_framework/blazor.web.js", async route =>
        {
            await release.Task;
            await route.ContinueAsync();
        });
        await Page.GetByTestId("language-picker-trigger").ClickAsync();
        await Page.GetByTestId("language-option-ar").ClickAsync();

        // The new page is prerendered (right to left) but not interactive yet: its composer does not take input that would be lost.
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await Expect(Page.Locator("#ci-interactive")).ToHaveAttributeAsync("data-interactive", "false");
        var input = Page.GetByTestId("chat-input");
        await Expect(input).Not.ToBeEditableAsync();

        // Typing starts while the page is still loading: the text goes into the interactive composer and Send is enabled.
        var typing = input.FillAsync("أعطني قائمة بمشاريعي");
        release.TrySetResult();
        await typing;
        await WaitForInteractiveAsync();
        await Expect(input).ToHaveValueAsync("أعطني قائمة بمشاريعي");
        await Expect(Page.GetByTestId("chat-send")).ToBeEnabledAsync();
        await Page.GetByTestId("chat-send").ClickAsync();
        await Expect(Card).ToHaveAttributeAsync("data-state", "pending");
        await Expect(Page.GetByTestId("chat-question")).ToHaveCountAsync(1);
        await Page.UnrouteAllAsync(new() { Behavior = UnrouteBehavior.Wait });
        await AssertHealthyAsync();
    }
}
