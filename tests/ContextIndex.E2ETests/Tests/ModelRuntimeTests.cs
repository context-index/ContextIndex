// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Core.Security;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>The chat enabled on two models that occupy memory (<c>mem:alpha</c> is the default, <c>mem:beta</c> activated) and a Reader.</summary>
public sealed class ModelRuntimeServerFixture : ServerFixture
{
    public const string ReaderUser = "reader";
    public const string ReaderPassword = "Reader-Password-123";

    public FakeResidentChatBackend Backend => Server.Services.GetRequiredService<FakeResidentChatBackend>();
    public ChatModelRuntime Runtime => Server.Services.GetRequiredService<ChatModelRuntime>();

    protected override AppServerOptions Options => new()
    {
        ConfigureServices = services =>
        {
            services.AddSingleton<FakeResidentChatBackend>();
            services.AddSingleton<IChatBackend>(sp => sp.GetRequiredService<FakeResidentChatBackend>());
        },
    };

    protected override async Task SeedAsync(AppServer app)
    {
        await app.CreateUserAsync(ReaderUser, ReaderPassword, Roles.Reader);
        await ConfigureAsync();
    }

    public Task ConfigureAsync(Func<ChatRuntimeSettings, ChatRuntimeSettings>? runtime = null) =>
        Server.Services.GetRequiredService<ChatSettingsStore>().SaveAsync(new ChatSettings
        {
            Enabled = true, DefaultModel = FakeResidentChatBackend.Alpha, ActiveModels = [FakeResidentChatBackend.Beta],
            Runtime = runtime is null ? new ChatRuntimeSettings() : runtime(new ChatRuntimeSettings()),
        }, "e2e", null);

    public async Task<ChatSettings> SettingsAsync() => await Server.Services.GetRequiredService<IChatSettingsStore>().GetAsync();
}

/// <summary>
/// The per-model runtime in the browser: two chats on two different models appear as two loaded models with their own running answers in
/// the live "Loaded models" panel (no reload), Eject unloads one, and a model that is not loaded while automatic loading is off shows the
/// message with the models to switch to. Screenshots of the panel (light, dark, Arabic, phone) when <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> is set.
/// </summary>
public sealed class ModelRuntimeTests(ModelRuntimeServerFixture fixture, PlaywrightFixture playwright)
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

    private async Task ResetAsync(Func<ChatRuntimeSettings, ChatRuntimeSettings>? runtime = null)
    {
        Fixture.Backend.Release();
        await Fixture.Runtime.UnloadAllAsync();
        await EventuallyAsync(() => Task.FromResult(Fixture.Runtime.Load.Active), active => active == 0, "no running answers");
        await Fixture.ConfigureAsync(runtime);
    }

    [Fact]
    public async Task Two_chats_on_two_models_show_two_loaded_models_with_their_own_running_answers_and_eject_unloads_one()
    {
        await ResetAsync();
        await GotoAsync("/chat");
        await ChooseModelAsync(FakeResidentChatBackend.Alpha);
        await AskAsync(Page, "hold: first question on the default model");
        var second = await OpenAsync("/chat");
        await ChooseModelAsync(second, FakeResidentChatBackend.Beta);
        await AskAsync(second, "hold: second question on the other model");

        var admin = await OpenAsync("/admin/ai-models");
        var alpha = Card(admin, FakeResidentChatBackend.Alpha);
        var beta = Card(admin, FakeResidentChatBackend.Beta);
        // Live: the panel follows the runtime without a reload.
        await Expect(alpha).ToHaveAttributeAsync("data-state", "generating", new() { Timeout = 20_000 });
        await Expect(beta).ToHaveAttributeAsync("data-state", "generating", new() { Timeout = 20_000 });
        await Expect(alpha.GetByTestId("runtime-chats")).ToHaveTextAsync("1 of 1 running · 0 waiting");
        await Expect(beta.GetByTestId("runtime-chats")).ToHaveTextAsync("1 of 1 running · 0 waiting");
        await Expect(admin.GetByTestId("runtime-running")).ToHaveTextAsync("2 of 4");
        await Expect(admin.GetByTestId("runtime-loaded")).ToHaveTextAsync("2 of 2");
        await Expect(alpha.GetByTestId("runtime-device")).ToContainTextAsync("Test GPU 8 GB");
        await Expect(alpha.GetByTestId("runtime-default-badge")).ToBeVisibleAsync();
        // The default model is loaded: no "Load default model".
        await Expect(admin.GetByTestId("ai-load")).ToHaveCountAsync(0);
        // The catalog and the chat show the same state.
        await Expect(second.GetByTestId("chat-composer").GetByTestId("model-state-chip")).ToHaveAttributeAsync("data-state", "generating", new() { Timeout = 15_000 });

        Fixture.Backend.Release();
        await Expect(Page.GetByTestId("chat-answer").Last).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 20_000 });
        await Expect(second.GetByTestId("chat-answer").Last).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 20_000 });
        await Expect(alpha).ToHaveAttributeAsync("data-state", "ready", new() { Timeout = 20_000 });
        await Expect(beta).ToHaveAttributeAsync("data-state", "ready");
        await Expect(alpha.GetByTestId("model-state-chip")).ToContainTextAsync("idle");

        await alpha.GetByTestId("runtime-eject").ClickAsync();
        await Expect(alpha).ToHaveAttributeAsync("data-state", "not-loaded", new() { Timeout = 20_000 });
        await Expect(beta).ToHaveAttributeAsync("data-state", "ready");
        await Expect(admin.GetByTestId("runtime-loaded")).ToHaveTextAsync("1 of 2");
        await alpha.GetByTestId("runtime-events").Locator("summary").ClickAsync();
        await Expect(alpha.GetByTestId("runtime-event").First).ToHaveAttributeAsync("data-kind", "ejected");
        await Expect(alpha.GetByTestId("runtime-event").First).ToContainTextAsync("Unloaded by");
        // The default is not loaded any more: "Load default model" is back; the chat shows "Not loaded".
        await Expect(admin.GetByTestId("ai-load")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("chat-composer").GetByTestId("model-state-chip")).ToHaveAttributeAsync("data-state", "not-loaded", new() { Timeout = 15_000 });
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_model_that_is_not_loaded_without_automatic_loading_explains_it_and_offers_the_loaded_model()
    {
        await ResetAsync(r => r with
        {
            Models = new Dictionary<string, ModelRuntimeOverride> { [FakeResidentChatBackend.Alpha] = new() { AutoLoad = false } },
        });
        await Fixture.Runtime.LoadAsync(ChatModelRef.Parse(FakeResidentChatBackend.Beta), await Fixture.SettingsAsync(), "admin", null, CancellationToken.None);
        await SwitchUserAsync(ModelRuntimeServerFixture.ReaderUser, ModelRuntimeServerFixture.ReaderPassword);
        await GotoAsync("/chat");
        await AskAsync(Page, "hello");
        var answer = Page.GetByTestId("chat-answer").Last;
        await Expect(answer).ToHaveAttributeAsync("data-status", "error", new() { Timeout = 20_000 });
        await Expect(answer).ToContainTextAsync("The model 'mem:alpha' is not loaded and automatic loading is off. Please contact your administrator.");
        var issue = Page.GetByTestId("chat-model-issue");
        await Expect(issue).ToHaveAttributeAsync("data-code", "model-not-loaded");
        await Expect(issue).ToContainTextAsync("This model is not loaded");
        await Expect(issue.GetByTestId("chat-issue-admin")).ToHaveCountAsync(0);
        var option = issue.GetByTestId("chat-model-alternative").And(Page.Locator($"[data-model='{FakeResidentChatBackend.Beta}']"));
        await Expect(option.GetByTestId("model-state-chip")).ToHaveAttributeAsync("data-state", "ready");
        await option.GetByTestId("chat-use-model").ClickAsync();
        await Expect(Page.GetByTestId("chat-answer").Last).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 20_000 });
        await Expect(Page.GetByTestId("chat-answer").Last).ToContainTextAsync("an answer from beta");
        await Expect(Page.GetByTestId("chat-model")).ToHaveAttributeAsync("data-value", FakeResidentChatBackend.Beta);
        await Expect(Page.GetByTestId("chat-model-issue")).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_model_pinned_to_cpu_only_in_the_settings_runs_on_the_cpu_and_its_card_says_so()
    {
        await ResetAsync();
        await Fixture.Runtime.LoadAsync(ChatModelRef.Parse(FakeResidentChatBackend.Alpha), await Fixture.SettingsAsync(), "admin", null, CancellationToken.None);
        var admin = await OpenAsync("/admin/ai-models");
        var alpha = Card(admin, FakeResidentChatBackend.Alpha);
        await Expect(alpha.GetByTestId("runtime-device")).ToContainTextAsync("Test GPU 8 GB", new() { Timeout = 20_000 });
        await Expect(alpha.GetByTestId("runtime-pinned")).ToHaveCountAsync(0);

        // The model's own device: "CPU only", saved with the settings (validated and audited).
        await admin.Locator("[data-ui-id='admin.ai-models.tab.settings']").ClickAsync();
        var row = admin.GetByTestId("ai-rt-model").Filter(new() { Has = admin.Locator($"td[data-model='{FakeResidentChatBackend.Alpha}']") });
        await row.GetByTestId("ai-rt-model-edit").ClickAsync();
        var dialog = admin.GetByTestId("ai-rt-model-dialog");
        await Expect(dialog).ToBeVisibleAsync();
        var device = dialog.Locator("select[data-testid=ai-rt-model-device]");
        await Expect(device.Locator("option[value=cpu]")).ToHaveTextAsync("CPU only");
        await device.SelectOptionAsync(ModelDevicePins.Cpu);
        await Expect(dialog).ToContainTextAsync("always runs on the CPU");
        await dialog.GetByTestId("ai-rt-model-save").ClickAsync();
        await Expect(dialog).Not.ToBeVisibleAsync(new() { Timeout = 20_000 });
        await Expect(row.GetByTestId("ai-rt-model-summary")).ToHaveTextAsync("CPU");
        await EventuallyAsync(async () => (await Fixture.SettingsAsync()).Runtime.For(FakeResidentChatBackend.Alpha).Device, pin => pin == ModelDevicePins.Cpu,
            "the CPU pin is saved");

        await admin.Locator("[data-ui-id='admin.ai-models.tab.loaded']").ClickAsync();
        // Loaded with other settings: it reloads on the CPU, and the card shows the CPU and the pin.
        await Expect(alpha.GetByTestId("runtime-reload")).ToBeEnabledAsync(new() { Timeout = 20_000 });
        await alpha.GetByTestId("runtime-reload").ClickAsync();
        await Expect(alpha.GetByTestId("runtime-device")).ToHaveTextAsync("CPU · pinned", new() { Timeout = 20_000 });
        await Expect(alpha.GetByTestId("runtime-pinned")).ToHaveTextAsync("Pinned: CPU");
        await Expect(alpha.GetByTestId("runtime-instance")).ToHaveCountAsync(1);
        await Expect(alpha.GetByTestId("runtime-instance-device")).ToContainTextAsync("CPU");
        var shots = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        if (!string.IsNullOrEmpty(shots))
        {
            Directory.CreateDirectory(shots);
            await alpha.ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(shots, "pinned-cpu-card.png") });
            await row.ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(shots, "pinned-cpu-settings.png") });
        }
        await ResetAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Screenshots_of_the_loaded_models_panel()
    {
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        Assert.SkipWhen(string.IsNullOrEmpty(directory), "Set CONTEXTINDEX_E2E_SCREENSHOTS to a folder to capture screenshots.");
        Directory.CreateDirectory(directory!);
        await ResetAsync(r => r with
        {
            DefaultParallelChats = 2,
            Schedules = [new EnergySchedule { Name = "Nightly", Days = Enum.GetValues<DayOfWeek>(), From = "20:00", To = "06:00" }],
            Models = new Dictionary<string, ModelRuntimeOverride> { [FakeResidentChatBackend.Beta] = new() { MaxParallelChats = 1, IdleUnloadMinutes = 90 } },
        });
        await GotoAsync("/chat");
        await ChooseModelAsync(FakeResidentChatBackend.Alpha);
        await AskAsync(Page, "hold: explain the order service");
        var second = await OpenAsync("/chat");
        await ChooseModelAsync(second, FakeResidentChatBackend.Alpha);
        await AskAsync(second, "hold: and the refunds");
        var third = await OpenAsync("/chat");
        await ChooseModelAsync(third, FakeResidentChatBackend.Beta);
        await AskAsync(third, "short question");
        await Expect(third.GetByTestId("chat-answer").Last).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 20_000 });

        var admin = await OpenAsync("/admin/ai-models");
        await Expect(Card(admin, FakeResidentChatBackend.Alpha)).ToHaveAttributeAsync("data-state", "generating", new() { Timeout = 20_000 });
        await Card(admin, FakeResidentChatBackend.Beta).GetByTestId("runtime-events").Locator("summary").ClickAsync();
        var panel = admin.GetByTestId("ai-status");
        await admin.SetViewportSizeAsync(1440, 2600);
        foreach (var theme in new[] { "light", "dark" })
        {
            await admin.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await admin.WaitForTimeoutAsync(500);
            await panel.ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(directory!, $"runtime-panel-{theme}.png") });
        }
        await admin.Locator("[data-ui-id='admin.ai-models.tab.settings']").ClickAsync();
        await admin.Locator("[data-testid=ai-runtime-settings]").ScrollIntoViewIfNeededAsync();
        await admin.WaitForTimeoutAsync(300);
        await admin.GetByTestId("ai-energy-settings").ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(directory!, "runtime-energy-dark.png") });
        await admin.GetByTestId("ai-model-runtime").ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(directory!, "runtime-per-model-dark.png") });

        await admin.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fadmin%2Fai-models");
        await WaitForInteractiveAsync(admin);
        await Expect(admin.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await admin.EvaluateAsync("t => window.ci.theme.set(t)", "light");
        await Expect(Card(admin, FakeResidentChatBackend.Alpha)).ToHaveAttributeAsync("data-state", "generating", new() { Timeout = 20_000 });
        await admin.WaitForTimeoutAsync(500);
        await admin.GetByTestId("ai-status").ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(directory!, "runtime-panel-ar.png") });

        await admin.GotoAsync("/culture/set?culture=en&returnUrl=%2Fadmin%2Fai-models");
        await WaitForInteractiveAsync(admin);
        await admin.SetViewportSizeAsync(390, 2400);
        await admin.EvaluateAsync("t => window.ci.theme.set(t)", "dark");
        await Expect(Card(admin, FakeResidentChatBackend.Alpha)).ToHaveAttributeAsync("data-state", "generating", new() { Timeout = 20_000 });
        await admin.WaitForTimeoutAsync(500);
        // No horizontal scrolling on a phone.
        Assert.True(await admin.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), "the page scrolls sideways at 390 px");
        await admin.GetByTestId("ai-status").ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(directory!, "runtime-panel-phone.png") });

        // The chat's card for a model that is not loaded.
        Fixture.Backend.Release();
        await EventuallyAsync(() => Task.FromResult(Fixture.Runtime.Load.Active), active => active == 0, "answers done");
        await Fixture.Runtime.EjectAsync(ChatModelRef.Parse(FakeResidentChatBackend.Alpha), false, "admin", null);
        await Fixture.ConfigureAsync(r => r with { AutoLoad = false });
        await Fixture.Runtime.LoadAsync(ChatModelRef.Parse(FakeResidentChatBackend.Beta), await Fixture.SettingsAsync(), "admin", null, CancellationToken.None);
        await Page.SetViewportSizeAsync(1280, 900);
        await GotoAsync("/chat");
        await ChooseModelAsync(FakeResidentChatBackend.Alpha);
        await AskAsync(Page, "hello");
        await Expect(Page.GetByTestId("chat-model-issue")).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await Page.WaitForTimeoutAsync(400);
        await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory!, "runtime-chat-not-loaded.png") });
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", "light");
        await Page.WaitForTimeoutAsync(400);
        await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory!, "runtime-chat-not-loaded-light.png") });
    }
}
