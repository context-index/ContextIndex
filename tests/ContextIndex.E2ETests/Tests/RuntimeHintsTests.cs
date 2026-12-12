// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The runtime hints in the browser: a model with one chat slot says so on its card and "Increase parallel chats" scrolls to and focuses the
/// exact field (the default, or the model's own value); the energy-saving hint's link focuses the switch; in the chat a waiting question shows
/// "Waiting for a free chat slot on … (position N)", moves up live, and its "Increase parallel chats" opens Local AI models with the field
/// focused; other users are told to ask their administrator. Screenshots (light, dark, Arabic, phone) when <c>CONTEXTINDEX_E2E_SCREENSHOTS</c>
/// is set.
/// </summary>
public sealed class RuntimeHintsTests(ModelRuntimeServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ModelRuntimeServerFixture>(fixture, playwright), IClassFixture<ModelRuntimeServerFixture>
{
    private static ILocator Card(IPage page, string model) => page.GetByTestId("runtime-model").And(page.Locator($"[data-model='{model}']"));

    private static async Task AskAsync(IPage page, string question)
    {
        await page.GetByTestId("chat-input").FillAsync(question);
        await Expect(page.GetByTestId("chat-send")).ToBeEnabledAsync();
        await page.GetByTestId("chat-send").ClickAsync();
    }

    private async Task<IPage> OpenAsync(string path)
    {
        var page = await Context.NewPageAsync();
        AttachListeners(page);
        await page.GotoAsync(path);
        await WaitForInteractiveAsync(page);
        return page;
    }

    /// <summary>Lets every "hold" answer finish, also those that start (and hold again) after a release, until nothing runs or waits.</summary>
    private async Task DrainAsync()
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (Fixture.Runtime.Load.Active + Fixture.Runtime.Load.Waiting > 0)
        {
            Assert.True(DateTime.UtcNow < deadline, "the answers did not finish");
            Fixture.Backend.Release();
            await Task.Delay(100);
        }
    }

    private async Task ResetAsync(Func<ChatRuntimeSettings, ChatRuntimeSettings>? runtime = null)
    {
        await DrainAsync();
        await Fixture.Runtime.UnloadAllAsync();
        await DrainAsync();
        await Fixture.ConfigureAsync(runtime);
    }

    private async Task LoadAsync(string model) =>
        await Fixture.Runtime.LoadAsync(ChatModelRef.Parse(model), await Fixture.SettingsAsync(), "admin", null, CancellationToken.None);

    [Fact]
    public async Task One_chat_slot_explains_the_queue_and_its_link_scrolls_to_and_focuses_the_exact_field()
    {
        await ResetAsync(r => r with
        {
            Models = new Dictionary<string, ModelRuntimeOverride> { [FakeResidentChatBackend.Beta] = new() { MaxParallelChats = 1 } },
        });
        await LoadAsync(FakeResidentChatBackend.Alpha);
        await LoadAsync(FakeResidentChatBackend.Beta);
        await GotoAsync("/admin/ai-models?tab=loaded");
        var alpha = Card(Page, FakeResidentChatBackend.Alpha);
        var hint = alpha.GetByTestId("runtime-one-slot");
        await Expect(hint).ToContainTextAsync("Only 1 chat at a time: further requests from you or other users wait in the queue.", new() { Timeout = 20_000 });
        await Expect(hint.GetByTestId("runtime-one-slot-cost")).ToContainTextAsync("one more parallel chat needs about 750.0 MB more memory");

        // Alpha uses the default for all models: its link focuses that field.
        await hint.GetByTestId("runtime-one-slot-link").ClickAsync();
        var defaultField = Page.Locator("#ai-rt-default-parallel-input");
        await Expect(defaultField).ToBeFocusedAsync();
        await Expect(defaultField).ToBeInViewportAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"/admin/ai-models\?tab=settings#ai-rt-default-parallel-input$"));

        // Beta has its own value: its link focuses beta's own field in the per-model settings.
        await Page.Locator("[data-ui-id='admin.ai-models.tab.loaded']").ClickAsync();
        await Card(Page, FakeResidentChatBackend.Beta).GetByTestId("runtime-one-slot-link").ClickAsync();
        var own = Page.GetByTestId("ai-rt-model-dialog").Locator("#ai-rt-model-parallel-mem-beta");
        await Expect(own).ToBeFocusedAsync();
        await Expect(own).ToBeInViewportAsync();
        await Expect(own).ToHaveValueAsync("1");
        await Page.GetByTestId("ai-rt-model-cancel").ClickAsync();
        await Expect(Page.GetByTestId("ai-rt-model-dialog")).Not.ToBeVisibleAsync();

        // From another page (the chat's "Increase parallel chats" of a model with its own value): the page opens the model's editor on that field.
        await GotoAsync("/chat");
        await GotoAsync("/admin/ai-models#ai-rt-model-parallel-mem-beta");
        var linked = Page.GetByTestId("ai-rt-model-dialog").Locator("#ai-rt-model-parallel-mem-beta");
        await Expect(linked).ToBeFocusedAsync(new() { Timeout = 20_000 });
        await Expect(linked).ToHaveValueAsync("1");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_energy_saving_hint_links_to_the_switch_and_the_rule_says_what_applies()
    {
        await ResetAsync(r => r with { EnergySaving = false });
        await LoadAsync(FakeResidentChatBackend.Alpha);
        await GotoAsync("/admin/ai-models?tab=loaded");
        var hint = Page.GetByTestId("runtime-energy-hint");
        await Expect(hint).ToContainTextAsync("Energy saving unloads models that nobody used for a while to free memory and power; they load again automatically when needed.",
            new() { Timeout = 20_000 });
        await Expect(Card(Page, FakeResidentChatBackend.Alpha).GetByTestId("runtime-energy-model-rule"))
            .ToHaveTextAsync("Inherits the default: energy saving is off, the model stays loaded");
        await hint.GetByTestId("runtime-energy-link").ClickAsync();
        var toggle = Page.Locator("#ai-rt-energy-input");
        await Expect(toggle).ToBeFocusedAsync();
        await Expect(toggle).ToBeInViewportAsync();
        await Expect(toggle).Not.ToBeCheckedAsync();

        // On, with a schedule: the current rule in plain words and "Edit"; the model's own timeout is named on its card.
        await ResetAsync(r => r with
        {
            IdleUnloadMinutes = 30,
            Schedules = [new EnergySchedule { Name = "Nightly", Days = Enum.GetValues<DayOfWeek>(), From = "20:00", To = "06:00" }],
            Models = new Dictionary<string, ModelRuntimeOverride> { [FakeResidentChatBackend.Alpha] = new() { IdleUnloadMinutes = 90 } },
        });
        await LoadAsync(FakeResidentChatBackend.Alpha);
        await GotoAsync("/admin/ai-models?tab=loaded");
        await Expect(Page.GetByTestId("runtime-energy-rule")).ToHaveTextAsync("On: idle models unload after 30 min; Nightly (20:00–06:00)", new() { Timeout = 20_000 });
        var card = Card(Page, FakeResidentChatBackend.Alpha);
        await Expect(card.GetByTestId("runtime-energy-model-rule")).ToHaveTextAsync("Own timeout: unloads after 90 min idle");
        // "Change for this model" opens the model's editor (the same as Edit in the settings' per-model list) on its idle timeout.
        await card.GetByTestId("runtime-energy-model-link").ClickAsync();
        await Expect(Page.GetByTestId("ai-rt-model-dialog")).ToBeVisibleAsync();
        await Expect(Page.Locator("#ai-rt-model-idle-mem-alpha")).ToBeFocusedAsync();
        await Expect(Page.Locator("#ai-rt-model-idle-mem-alpha")).ToHaveValueAsync("90");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_waiting_question_shows_its_slot_and_position_live_and_the_link_opens_the_field_on_the_settings_page()
    {
        await ResetAsync();
        await GotoAsync("/chat");
        await ChooseModelAsync(FakeResidentChatBackend.Alpha);
        await AskAsync(Page, "hold: the first question takes the only slot");
        await EventuallyAsync(() => Task.FromResult(Fixture.Runtime.Load.Active), active => active == 1, "the first answer runs");
        var second = await OpenAsync("/chat");
        await ChooseModelAsync(second, FakeResidentChatBackend.Alpha);
        await AskAsync(second, "hold: the second waits");
        var third = await OpenAsync("/chat");
        await ChooseModelAsync(third, FakeResidentChatBackend.Alpha);
        await AskAsync(third, "hold: the third waits behind it");

        await Expect(second.GetByTestId("chat-phase")).ToHaveTextAsync("Waiting for a free chat slot on Alpha 4B (position 1)", new() { Timeout = 20_000 });
        await Expect(third.GetByTestId("chat-phase")).ToHaveTextAsync("Waiting for a free chat slot on Alpha 4B (position 2)", new() { Timeout = 20_000 });
        var hint = third.GetByTestId("chat-queue-hint");
        await Expect(hint.GetByTestId("chat-queue-one")).ToHaveTextAsync("This model answers one chat at a time.");
        await Expect(hint.GetByTestId("chat-queue-increase")).ToHaveAttributeAsync("href", "/admin/ai-models#ai-rt-default-parallel-input");

        // The first answer ends: the second starts, the third moves up - without a reload.
        Fixture.Backend.Release();
        await Expect(Page.GetByTestId("chat-answer").Last).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 20_000 });
        await Expect(third.GetByTestId("chat-phase")).ToHaveTextAsync("Waiting for a free chat slot on Alpha 4B (position 1)", new() { Timeout = 20_000 });

        // The administrator follows the link: Local AI models opens with the field scrolled to and focused.
        await hint.GetByTestId("chat-queue-increase").ClickAsync();
        await Expect(third).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/admin/ai-models#ai-rt-default-parallel-input$"), new() { Timeout = 20_000 });
        var field = third.Locator("#ai-rt-default-parallel-input");
        await Expect(field).ToBeFocusedAsync(new() { Timeout = 20_000 });
        await Expect(field).ToBeInViewportAsync();

        await ResetAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Other_users_waiting_for_a_slot_are_told_to_ask_their_administrator()
    {
        await ResetAsync();
        // An administrator's question holds the only slot.
        var holding = Fixture.Runtime.GenerateAsync(new GenerationRequest
        {
            Model = ChatModelRef.Parse(FakeResidentChatBackend.Alpha), Settings = await Fixture.SettingsAsync(),
            Messages = [new ChatPromptMessage(ChatPromptMessage.User, "hold: another user's question")],
        }, new GenerationStats(), new GenerationProgress(), CancellationToken.None);
        var drain = Task.Run(async () => { await foreach (var _ in holding) { } });
        await EventuallyAsync(() => Task.FromResult(Fixture.Runtime.Load.Active), active => active == 1, "the other answer runs");

        await SwitchUserAsync(ModelRuntimeServerFixture.ReaderUser, ModelRuntimeServerFixture.ReaderPassword);
        await GotoAsync("/chat");
        await AskAsync(Page, "a question that has to wait");
        await Expect(Page.GetByTestId("chat-phase")).ToHaveTextAsync("Waiting for a free chat slot on Alpha 4B (position 1)", new() { Timeout = 20_000 });
        var hint = Page.GetByTestId("chat-queue-hint");
        await Expect(hint).ToContainTextAsync("This model answers one chat at a time.");
        await Expect(hint.GetByTestId("chat-queue-ask-admin")).ToHaveTextAsync("Ask your administrator to allow more parallel chats.");
        await Expect(hint.GetByTestId("chat-queue-increase")).ToHaveCountAsync(0);

        Fixture.Backend.Release();
        await drain.WaitAsync(TimeSpan.FromSeconds(20));
        await Expect(Page.GetByTestId("chat-answer").Last).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 20_000 });
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Screenshots_of_the_hints()
    {
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        Assert.SkipWhen(string.IsNullOrEmpty(directory), "Set CONTEXTINDEX_E2E_SCREENSHOTS to a folder to capture screenshots.");
        Directory.CreateDirectory(directory!);
        await ResetAsync(r => r with
        {
            Schedules = [new EnergySchedule { Name = "Nightly", Days = Enum.GetValues<DayOfWeek>(), From = "20:00", To = "06:00" }],
            Models = new Dictionary<string, ModelRuntimeOverride> { [FakeResidentChatBackend.Beta] = new() { IdleUnloadMinutes = 90 } },
        });
        await LoadAsync(FakeResidentChatBackend.Beta);
        await GotoAsync("/chat");
        await ChooseModelAsync(FakeResidentChatBackend.Alpha);
        await AskAsync(Page, "hold: explain the order service");
        var waiting = await OpenAsync("/chat");
        await ChooseModelAsync(waiting, FakeResidentChatBackend.Alpha);
        await AskAsync(waiting, "hold: and the refunds");
        await Expect(waiting.GetByTestId("chat-queue-hint")).ToBeVisibleAsync(new() { Timeout = 20_000 });

        var admin = await OpenAsync("/admin/ai-models");
        await Expect(Card(admin, FakeResidentChatBackend.Alpha)).ToHaveAttributeAsync("data-state", "generating", new() { Timeout = 20_000 });
        await admin.SetViewportSizeAsync(1440, 2600);
        foreach (var theme in new[] { "light", "dark" })
        {
            await admin.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await admin.WaitForTimeoutAsync(500);
            await admin.GetByTestId("runtime-panel").ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(directory!, $"hints-panel-{theme}.png") });
            await waiting.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await waiting.SetViewportSizeAsync(1280, 900);
            await waiting.WaitForTimeoutAsync(400);
            await waiting.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory!, $"hints-chat-queue-{theme}.png") });
        }

        await admin.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fadmin%2Fai-models");
        await WaitForInteractiveAsync(admin);
        await Expect(admin.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await admin.EvaluateAsync("t => window.ci.theme.set(t)", "light");
        await Expect(Card(admin, FakeResidentChatBackend.Alpha)).ToHaveAttributeAsync("data-state", "generating", new() { Timeout = 20_000 });
        await admin.WaitForTimeoutAsync(500);
        await admin.GetByTestId("runtime-panel").ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(directory!, "hints-panel-ar.png") });

        await admin.GotoAsync("/culture/set?culture=en&returnUrl=%2Fadmin%2Fai-models");
        await WaitForInteractiveAsync(admin);
        await admin.SetViewportSizeAsync(390, 2400);
        await admin.EvaluateAsync("t => window.ci.theme.set(t)", "dark");
        await Expect(Card(admin, FakeResidentChatBackend.Alpha)).ToHaveAttributeAsync("data-state", "generating", new() { Timeout = 20_000 });
        await admin.WaitForTimeoutAsync(500);
        Assert.True(await admin.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), "the page scrolls sideways at 390 px");
        await admin.GetByTestId("runtime-panel").ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(directory!, "hints-panel-phone.png") });

        // A queued question on a phone, in Arabic.
        await DrainAsync();
        await Page.GotoAsync("/chat");
        await WaitForInteractiveAsync(Page);
        await AskAsync(Page, "hold: one more");
        await EventuallyAsync(() => Task.FromResult(Fixture.Runtime.Load.Active), active => active == 1, "the answer runs");
        await waiting.SetViewportSizeAsync(390, 844);
        await waiting.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fchat");
        await WaitForInteractiveAsync(waiting);
        await ChooseModelAsync(waiting, FakeResidentChatBackend.Alpha);
        await AskAsync(waiting, "سؤال ينتظر");
        await Expect(waiting.GetByTestId("chat-queue-hint")).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await waiting.WaitForTimeoutAsync(400);
        Assert.True(await waiting.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), "the chat scrolls sideways at 390 px");
        await waiting.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory!, "hints-chat-queue-ar-phone.png") });
        await waiting.GotoAsync("/culture/set?culture=en&returnUrl=%2Fchat");
        await WaitForInteractiveAsync(waiting);

        // A question about this version is answered from the release notes (the tool call and the source say so).
        await DrainAsync();
        await waiting.SetViewportSizeAsync(1280, 900);
        await waiting.EvaluateAsync("t => window.ci.theme.set(t)", "light");
        await waiting.GotoAsync("/chat");
        await WaitForInteractiveAsync(waiting);
        await AskAsync(waiting, "What's new in this version?");
        var answer = waiting.GetByTestId("chat-answer").Last;
        await Expect(answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 20_000 });
        await Expect(answer.GetByTestId("chat-tool-call")).ToHaveTextAsync("Looked up the release notes");
        await waiting.WaitForTimeoutAsync(400);
        await answer.ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(directory!, "release-notes-answer-light.png") });
        await ResetAsync();
    }

    [Fact]
    public async Task The_per_model_list_fits_a_phone_in_arabic_in_both_themes_and_its_edit_opens_the_models_editor()
    {
        await ResetAsync(r => r with
        {
            Models = new Dictionary<string, ModelRuntimeOverride> { [FakeResidentChatBackend.Beta] = new() { MaxParallelChats = 3, IdleUnloadMinutes = 10 } },
        });
        await Page.SetViewportSizeAsync(390, 844);
        await GotoAsync("/culture/set?culture=ar&returnUrl=%2Fadmin%2Fai-models%3Ftab%3Dsettings");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        var list = Page.GetByTestId("ai-model-runtime");
        await list.ScrollIntoViewIfNeededAsync();
        var beta = Page.GetByTestId("ai-rt-model").Filter(new() { Has = Page.Locator($"td[data-model='{FakeResidentChatBackend.Beta}']") });
        await Expect(beta.GetByTestId("ai-rt-model-summary")).ToContainTextAsync("3", new() { Timeout = 20_000 });
        var shots = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            // No sideways scrolling of the page at phone width, in right-to-left Arabic.
            Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), $"the page scrolls sideways at 390 px ({theme})");
            var box = await list.BoundingBoxAsync();
            Assert.True(box is { Width: <= 390 }, $"the per-model list is {box?.Width} px wide");
            if (!string.IsNullOrEmpty(shots))
            {
                Directory.CreateDirectory(shots);
                await list.ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(shots, $"per-model-list-ar-phone-{theme}.png") });
            }
        }

        // Edit opens the model's editor in a dialog that fits the phone; Cancel closes it.
        await beta.GetByTestId("ai-rt-model-edit").ClickAsync();
        var dialog = Page.GetByTestId("ai-rt-model-dialog");
        await Expect(dialog).ToBeVisibleAsync();
        await Expect(dialog.Locator("#ai-rt-model-parallel-mem-beta")).ToHaveValueAsync("3");
        var dialogBox = await dialog.BoundingBoxAsync();
        Assert.True(dialogBox is { Width: <= 390 }, $"the editor is {dialogBox?.Width} px wide");
        if (!string.IsNullOrEmpty(shots)) await dialog.ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(shots, "per-model-editor-ar-phone-dark.png") });
        await dialog.GetByTestId("ai-rt-model-cancel").ClickAsync();
        await Expect(dialog).Not.ToBeVisibleAsync();
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", "light");
        await GotoAsync("/culture/set?culture=en&returnUrl=%2Fadmin%2Fai-models");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_cards_recent_events_link_to_the_stored_full_list_filtered_by_model_and_kind_with_the_retention_setting()
    {
        await ResetAsync();
        await LoadAsync(FakeResidentChatBackend.Alpha);
        await Fixture.Runtime.EjectAsync(ChatModelRef.Parse(FakeResidentChatBackend.Alpha), false, "admin", null);
        await LoadAsync(FakeResidentChatBackend.Alpha);
        await LoadAsync(FakeResidentChatBackend.Beta);
        await GotoAsync("/admin/ai-models?tab=loaded");
        var card = Card(Page, FakeResidentChatBackend.Alpha);
        await card.GetByTestId("runtime-events").Locator("summary").ClickAsync();
        await Expect(card.GetByTestId("runtime-event").First).ToBeVisibleAsync(new() { Timeout = 20_000 });

        // "Delete model events older than": Never by default (the full audit).
        await Page.Locator("[data-ui-id='admin.ai-models.tab.settings']").ClickAsync();
        var retention = Page.GetByTestId("ai-event-retention");
        await Expect(retention).ToHaveValueAsync("0");
        await Expect(retention.Locator("option:checked")).ToHaveTextAsync("Never");
        // "Delete inactive conversations after": Never by default (a conversation is kept until its user deletes it).
        var conversations = Page.GetByTestId("ai-retention");
        await Expect(conversations).ToHaveValueAsync("0");
        await Expect(conversations.Locator("option:checked")).ToHaveTextAsync("Never");

        // The full list: stored in the database, only this model's events, newest first.
        await Page.Locator("[data-ui-id='admin.ai-models.tab.loaded']").ClickAsync();
        await card.GetByTestId("runtime-events").Locator("summary").ClickAsync();
        await card.GetByTestId("runtime-all-events").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"/admin/ai-models/events\?model=mem%3Aalpha$"), new() { Timeout = 20_000 });
        await WaitForInteractiveAsync();
        var rows = Page.GetByTestId("model-event");
        await Expect(rows.First).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await Expect(Page.GetByTestId("model-events-model")).ToHaveValueAsync(FakeResidentChatBackend.Alpha);
        var models = await Page.Locator("[data-testid=model-event] td:nth-child(2)").AllTextContentsAsync();
        Assert.All(models, m => Assert.Equal(FakeResidentChatBackend.Alpha, m.Trim()));
        Assert.True(models.Count >= 3, $"{models.Count} events of alpha");
        await Expect(rows.First.Locator("[data-kind]")).ToHaveAttributeAsync("data-kind", ModelRuntimeEventKinds.Loaded);

        // Filter by kind.
        await Page.GetByTestId("model-events-kind").SelectOptionAsync(ModelRuntimeEventKinds.Ejected);
        // (The stored history also holds the unloads of this class's earlier tests: the events survive in the database.)
        await Expect(rows.Locator($"[data-kind]:not([data-kind={ModelRuntimeEventKinds.Ejected}])")).ToHaveCountAsync(0, new() { Timeout = 20_000 });
        await Expect(rows.First).ToContainTextAsync("Unloaded by admin");
        var total = await rows.CountAsync();
        // ICU plural: "1 event", "2 events" (how many ejects the stored history holds depends on which tests of the class ran before).
        await Expect(Page.GetByTestId("model-events-total")).ToHaveTextAsync(total == 1 ? "1 event" : $"{total} events");

        // All models.
        await Page.GetByTestId("model-events-kind").SelectOptionAsync("");
        await Page.GetByTestId("model-events-model").SelectOptionAsync("");
        await Expect(Page.Locator("[data-testid=model-event] td:nth-child(2)", new() { HasText = FakeResidentChatBackend.Beta }).First).ToBeVisibleAsync(new() { Timeout = 20_000 });
        // Fits a phone without sideways scrolling.
        await Page.SetViewportSizeAsync(390, 844);
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), "the events page scrolls sideways at 390 px");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Turning_on_the_automatic_deletion_of_conversations_asks_once_more_and_cancel_keeps_them()
    {
        await ResetAsync();
        try
        {
            await GotoAsync("/admin/ai-models?tab=settings");
            var retention = Page.GetByTestId("ai-retention");
            await Expect(retention).ToHaveValueAsync("0");
            await retention.SelectOptionAsync("90");
            await Page.GetByTestId("ai-settings-save").ClickAsync();
            var dialog = Page.GetByTestId("confirm-dialog");
            await Expect(dialog).ToContainTextAsync("Delete conversations automatically");
            await Expect(dialog).ToContainTextAsync("Conversations without activity for 90 days will be deleted permanently every day");
            // Cancel: nothing is saved, the conversations stay.
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
            Assert.Equal(0, (await Fixture.SettingsAsync()).RetentionDays);
            // Confirmed: saved.
            await Page.GetByTestId("ai-settings-save").ClickAsync();
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Delete conversations automatically" }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while ((await Fixture.SettingsAsync()).RetentionDays != 90 && DateTime.UtcNow < deadline) await Task.Delay(200);
            Assert.Equal(90, (await Fixture.SettingsAsync()).RetentionDays);
            await AssertHealthyAsync();
        }
        finally
        {
            await ResetAsync();
        }
    }
}
