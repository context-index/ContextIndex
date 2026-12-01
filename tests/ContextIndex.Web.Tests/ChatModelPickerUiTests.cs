// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using AngleSharp.Dom;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Web.Components.Shared.Chat;
using Microsoft.AspNetCore.Components.Web;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The chat composer's model picker (<see cref="ChatModelPicker"/>): the ARIA listbox pattern (button with aria-haspopup/aria-expanded, a
/// focusable listbox with aria-activedescendant, options with aria-selected and aria-disabled), the keyboard (arrows, Home/End, type-ahead,
/// Enter, Escape), one entry per model with a "Default" badge instead of a second "Default (…)" entry and the follows-default case, the
/// state dot, the live chat slots and the capability icons with their tooltips and accessible texts, and the "Free now" suggestion when the
/// selected model is full.
/// </summary>
public sealed class ChatModelPickerUiTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TestHost.Wait;
    private readonly BunitContext context = TestHost.Create();

    public ChatModelPickerUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private const string Qwen = "local:qwen3-4b";
    private const string Gemma = "local:gemma-3-4b";
    private const string Llama = "ollama:llama3.2";
    private const string Missing = "local:missing";

    private static readonly IReadOnlyList<ChatModelOption> Models =
    [
        new() { Ref = Qwen, DisplayName = "Qwen3 4B", Provider = "local", Available = true, Reasoning = true, ReasoningSwitch = true, Tools = true },
        new() { Ref = Gemma, DisplayName = "Gemma 3 4B", Provider = "local", Available = true },
        new() { Ref = Llama, DisplayName = "Llama 3.2", Provider = "ollama", Available = true },
        new() { Ref = Missing, DisplayName = "Mistral 7B", Provider = "local", Available = false, Message = "Not installed on this server" },
    ];

    private static ModelLoadState Loaded(int running = 0, int queued = 0, int parallel = 3) =>
        new(ModelRuntimeStates.Ready, running, queued, parallel) { Device = "NVIDIA RTX 5080", MemoryBytes = 3_543_348_019, AutoLoad = true, ServerRunning = running, ServerMaxConcurrent = 8 };

    private static ModelLoadState NotLoaded(bool autoLoad = true, int? lastLoadMs = null, int parallel = 2) =>
        new(ModelRuntimeStates.NotLoaded, 0, 0, parallel) { AutoLoad = autoLoad, LastLoadMs = lastLoadMs, MemoryBytes = 2_684_354_560, ServerMaxConcurrent = 8 };

    private static Dictionary<string, ModelLoadState> States(ModelLoadState qwen, ModelLoadState? gemma = null) => new()
    {
        [Qwen] = qwen,
        [Gemma] = gemma ?? NotLoaded(),
        [Llama] = new ModelLoadState(ModelRuntimeStates.External, 0, 0, 1) { ServerMaxConcurrent = 8 },
    };

    private IRenderedComponent<ChatModelPicker> Render(string value = "", IReadOnlyDictionary<string, ModelLoadState>? states = null, Action<string>? changed = null,
        bool thinkOn = false) =>
        context.Render<ChatModelPicker>(p => p
            .Add(c => c.Models, Models)
            .Add(c => c.DefaultModel, Qwen)
            .Add(c => c.Value, value)
            .Add(c => c.States, states ?? States(Loaded(running: 1)))
            .Add(c => c.ThinkOn, thinkOn)
            .Add(c => c.ValueChanged, changed ?? (_ => { })));

    private static IElement Trigger(IRenderedComponent<ChatModelPicker> cut) => One(cut, "[data-testid=chat-model]");

    private static IReadOnlyList<IElement> Options(IRenderedComponent<ChatModelPicker> cut) => All(cut, "[role=option]");

    private static IElement Option(IRenderedComponent<ChatModelPicker> cut, string reference) => One(cut, $"[role=option][data-ref='{reference}']");

    private static void Open(IRenderedComponent<ChatModelPicker> cut) => cut.InvokeAsync(() => Trigger(cut).Click()).Wait(Wait);

    /// <summary>Runs a DOM event on the renderer's dispatcher, so that no render replaces the handler in between.</summary>
    private static void Do(IRenderedComponent<ChatModelPicker> cut, Action action) => cut.InvokeAsync(action).Wait(Wait);

    private static void Key(IRenderedComponent<ChatModelPicker> cut, string key) =>
        cut.InvokeAsync(() => One(cut, "[role=listbox]").KeyDown(new KeyboardEventArgs { Key = key })).Wait(Wait);

    private static string? Active(IRenderedComponent<ChatModelPicker> cut)
    {
        var id = One(cut, "[role=listbox]").GetAttribute("aria-activedescendant");
        return id is null ? null : One(cut, $"#{id}").GetAttribute("data-ref");
    }

    private static string Detail(IRenderedComponent<ChatModelPicker> cut, string reference)
    {
        var option = Option(cut, reference);
        return One(cut, $"#{option.GetAttribute("aria-describedby")}").TextContent.Trim();
    }

    private static string Tooltip(IRenderedComponent<ChatModelPicker> cut, IElement element) => ChatThinkUiTests.TooltipOf(cut, element);

    /// <summary>The text a sighted user sees: without tooltips (shown on hover/focus) and visually hidden texts, whitespace collapsed.</summary>
    private static string VisibleText(IElement element)
    {
        var copy = (IElement)element.Clone(true);
        foreach (var hidden in copy.QuerySelectorAll("[role=tooltip], .visually-hidden").ToList()) hidden.Remove();
        return string.Join(' ', copy.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void The_button_and_the_listbox_follow_the_aria_listbox_pattern_with_one_entry_per_model()
    {
        var cut = Render();
        var trigger = Trigger(cut);
        Assert.Equal("button", trigger.TagName.ToLowerInvariant());
        Assert.Equal("listbox", trigger.GetAttribute("aria-haspopup"));
        Assert.Equal("false", trigger.GetAttribute("aria-expanded"));
        Assert.Null(trigger.GetAttribute("aria-controls"));
        Assert.Empty(All(cut, "[role=listbox]"));
        // The button: "Model:" for screen readers, the name and icons; no capability text.
        Assert.Contains("Model:", trigger.TextContent, StringComparison.Ordinal);
        Assert.Contains("Qwen3 4B", trigger.TextContent, StringComparison.Ordinal);
        Assert.Equal("Qwen3 4B 2/3", VisibleText(trigger));
        Assert.Equal("Can think step by step — Think is off", trigger.QuerySelector("[data-testid=model-capability-think]")!.GetAttribute("aria-label"));
        Assert.Equal("Can use project data", trigger.QuerySelector("[data-testid=model-capability-tools]")!.GetAttribute("aria-label"));
        var description = One(cut, $"#{trigger.GetAttribute("aria-describedby")}").TextContent;
        Assert.Contains("Follows the default model", description, StringComparison.Ordinal);
        Assert.Contains("Loaded on NVIDIA RTX 5080 · 3.3 GB", description, StringComparison.Ordinal);
        Assert.Contains("2 of 3 chats free — answers start immediately", description, StringComparison.Ordinal);

        Open(cut);
        trigger = Trigger(cut);
        Assert.Equal("true", trigger.GetAttribute("aria-expanded"));
        var list = One(cut, "[role=listbox]");
        Assert.Equal(list.Id, trigger.GetAttribute("aria-controls"));
        Assert.Equal("0", list.GetAttribute("tabindex"));
        Assert.Equal("Choose a model", One(cut, $"#{list.GetAttribute("aria-labelledby")}").TextContent.Trim());
        // One option per model, in the administrator's order: no "Default (Qwen3 4B)" entry next to Qwen3 4B.
        var options = Options(cut);
        Assert.Equal(new[] { Qwen, Gemma, Llama, Missing }, options.Select(o => o.GetAttribute("data-ref") ?? ""));
        Assert.DoesNotContain(options, o => o.TextContent.Contains("Default (", StringComparison.Ordinal));
        Assert.Single(All(cut, "[data-testid=chat-model-default-badge]"));
        var qwen = Option(cut, Qwen);
        Assert.Equal("true", qwen.GetAttribute("data-default"));
        Assert.Equal("Qwen3 4B Default", string.Join(' ', qwen.GetAttribute("aria-labelledby")!.Split(' ').Select(id => One(cut, $"#{id}").TextContent.Trim())));
        // Following the default selects the default model, with the hint; the selected option is the active one.
        Assert.Equal("true", qwen.GetAttribute("aria-selected"));
        Assert.All(options.Where(o => o != qwen), o => Assert.Equal("false", o.GetAttribute("aria-selected")));
        Assert.Equal(Qwen, Active(cut));
        Assert.Contains("Follows the default model", Detail(cut, Qwen), StringComparison.Ordinal);
        // Not installed: disabled with the reason.
        var missing = Option(cut, Missing);
        Assert.Equal("true", missing.GetAttribute("aria-disabled"));
        Assert.Equal("unavailable", missing.GetAttribute("data-slots"));
        Assert.Contains("Not installed on this server", missing.TextContent, StringComparison.Ordinal);
        Assert.Null(qwen.GetAttribute("aria-disabled"));
    }

    [Fact]
    public void A_conversation_pinned_to_another_model_selects_it_and_choosing_the_default_follows_the_default_again()
    {
        string? chosen = null;
        var cut = Render(Gemma, changed: v => chosen = v);
        Assert.Equal(Gemma, Trigger(cut).GetAttribute("data-value"));
        Assert.Contains("Gemma 3 4B", Trigger(cut).TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Follows the default model", One(cut, $"#{Trigger(cut).GetAttribute("aria-describedby")}").TextContent, StringComparison.Ordinal);
        Open(cut);
        Assert.Equal("true", Option(cut, Gemma).GetAttribute("aria-selected"));
        Assert.Equal("false", Option(cut, Qwen).GetAttribute("aria-selected"));
        Assert.DoesNotContain("Follows the default model", Detail(cut, Qwen), StringComparison.Ordinal);
        // The default model's option sets "" (follow the default), as the former "Default (…)" entry did.
        Do(cut, () => Option(cut, Qwen).Click());
        Assert.Equal("", chosen);
        Assert.Empty(All(cut, "[role=listbox]"));
        Assert.Equal("false", Trigger(cut).GetAttribute("aria-expanded"));
    }

    [Fact]
    public void The_keyboard_moves_the_active_option_types_ahead_chooses_with_enter_and_closes_with_escape()
    {
        string? chosen = null;
        var cut = Render(changed: v => chosen = v);
        // ↓ on the closed button opens the list at the selected model.
        Do(cut, () => Trigger(cut).KeyDown(new KeyboardEventArgs { Key = "ArrowDown" }));
        Assert.NotEmpty(All(cut, "[role=listbox]"));
        Assert.Equal(Qwen, Active(cut));
        Key(cut, "ArrowDown");
        Assert.Equal(Gemma, Active(cut));
        Assert.Contains("is-active", Option(cut, Gemma).ClassList);
        Key(cut, "End");
        Assert.Equal(Missing, Active(cut));
        Key(cut, "ArrowDown");
        Assert.Equal(Missing, Active(cut));
        Key(cut, "Home");
        Assert.Equal(Qwen, Active(cut));
        Key(cut, "ArrowUp");
        Assert.Equal(Qwen, Active(cut));
        // Type-ahead: "l" jumps to Llama 3.2; after a move, "g" to Gemma, and "ge" keeps it.
        Key(cut, "l");
        Assert.Equal(Llama, Active(cut));
        Key(cut, "Home");
        Key(cut, "g");
        Assert.Equal(Gemma, Active(cut));
        Key(cut, "e");
        Assert.Equal(Gemma, Active(cut));
        // A disabled model cannot be chosen.
        Key(cut, "End");
        Key(cut, "Enter");
        Assert.Null(chosen);
        Assert.NotEmpty(All(cut, "[role=listbox]"));
        // Escape closes without a change.
        Key(cut, "Escape");
        Assert.Empty(All(cut, "[role=listbox]"));
        Assert.Null(chosen);
        // Enter chooses the active model and closes.
        Open(cut);
        Key(cut, "ArrowDown");
        Key(cut, "Enter");
        Assert.Equal(Gemma, chosen);
        Assert.Empty(All(cut, "[role=listbox]"));
    }

    /// <summary>
    /// Regression: the focus moves into the list only after the open list has been rendered. Escape pressed before that reached the button,
    /// which ignored it while the list was open: the list stayed open, and the next click on the button closed it instead of opening it.
    /// </summary>
    [Fact]
    public void Escape_pressed_on_the_button_while_the_list_is_open_closes_it()
    {
        string? chosen = null;
        var cut = Render(changed: v => chosen = v);
        Open(cut);
        Assert.NotEmpty(All(cut, "[role=listbox]"));
        Do(cut, () => Trigger(cut).KeyDown(new KeyboardEventArgs { Key = "Escape" }));
        Assert.Empty(All(cut, "[role=listbox]"));
        Assert.Equal("false", Trigger(cut).GetAttribute("aria-expanded"));
        Assert.Null(chosen);
        // The next click opens the list again.
        Open(cut);
        Assert.NotEmpty(All(cut, "[role=listbox]"));
    }

    [Theory]
    [InlineData(0, 0, 3, "free", "3/3", "3 of 3 chats free — answers start immediately")]
    [InlineData(1, 0, 3, "free", "2/3", "2 of 3 chats free — answers start immediately")]
    [InlineData(2, 0, 3, "last", "1/3", "1 of 3 chats free — the last one, answers start immediately")]
    [InlineData(2, 0, 2, "full", "0/2", "All 2 chats busy — you would wait (position 1)")]
    [InlineData(2, 3, 2, "full", "0/2", "All 2 chats busy — you would wait (3 in queue, position 4)")]
    [InlineData(0, 0, 1, "free", "1/1", "Free — answers start immediately (1 chat at a time)")]
    [InlineData(1, 0, 1, "full", "0/1", "Busy (1 chat at a time) — you would wait (position 1)")]
    [InlineData(1, 2, 1, "full", "0/1", "Busy (1 chat at a time) — you would wait (2 in queue, position 3)")]
    public void The_live_slots_say_whether_an_answer_starts_now_or_waits_and_at_which_position(int running, int queued, int parallel, string slots, string count, string text)
    {
        var cut = Render(states: States(Loaded(running, queued, parallel)));
        var trigger = Trigger(cut);
        Assert.Equal(slots, trigger.GetAttribute("data-slots"));
        Assert.Contains(text, One(cut, $"#{trigger.GetAttribute("aria-describedby")}").TextContent, StringComparison.Ordinal);
        Open(cut);
        var option = Option(cut, Qwen);
        Assert.Equal(slots, option.GetAttribute("data-slots"));
        var meter = option.QuerySelector("[data-testid=chat-model-slots]")!;
        Assert.Contains(count, meter.TextContent, StringComparison.Ordinal);
        if (queued > 0) Assert.Contains($"+{queued}", meter.TextContent, StringComparison.Ordinal);
        Assert.Equal(text, Tooltip(cut, meter));
        Assert.Contains(text, Detail(cut, Qwen), StringComparison.Ordinal);
        // Busy chats are filled pips, free ones hollow (shape, not only color).
        Assert.Equal(Math.Min(parallel, 4), meter.QuerySelectorAll(".ci-mp-pip").Length);
        Assert.Equal(queued > 0 ? parallel : running, meter.QuerySelectorAll(".ci-mp-pip.is-busy").Length);
    }

    [Fact]
    public void The_server_wide_limit_is_named_apart_from_the_models_own_slots()
    {
        var cut = Render(states: States(Loaded(0, 0, 3) with { ServerRunning = 4, ServerMaxConcurrent = 4 }));
        Assert.Equal("server-full", Trigger(cut).GetAttribute("data-slots"));
        Open(cut);
        var meter = Option(cut, Qwen).QuerySelector("[data-testid=chat-model-slots]")!;
        Assert.Equal("The server's limit of 4 answer(s) at a time is reached — you would wait", Tooltip(cut, meter));
        Assert.NotNull(meter.QuerySelector("svg"));
    }

    [Fact]
    public void Each_state_has_its_dot_with_a_tooltip_and_the_same_words_for_screen_readers()
    {
        var states = new Dictionary<string, ModelLoadState>
        {
            [Qwen] = Loaded(),
            [Gemma] = NotLoaded(lastLoadMs: 1_400),
            [Llama] = new(ModelRuntimeStates.External, 0, 0, 1) { ServerMaxConcurrent = 8 },
        };
        var cut = Render(states: states);
        Open(cut);
        string Dot(string reference) => Option(cut, reference).QuerySelector("[data-testid=chat-model-dot]")!.GetAttribute("data-dot")!;
        string DotTip(string reference) => Tooltip(cut, Option(cut, reference).QuerySelector("[data-testid=chat-model-dot]")!);

        Assert.Equal("loaded", Dot(Qwen));
        Assert.Equal("Loaded on NVIDIA RTX 5080 · 3.3 GB", DotTip(Qwen));
        Assert.Equal("NVIDIA RTX 5080 · 3.3 GB", Option(cut, Qwen).QuerySelector("[data-testid=chat-model-secondary]")!.TextContent.Replace("Follows the default model · ", "", StringComparison.Ordinal).Trim());
        Assert.Equal("not-loaded", Dot(Gemma));
        Assert.Equal("Not loaded — loads automatically when you send", DotTip(Gemma));
        Assert.Equal("Loads first (about 2 s), then answers · 2 chats at a time once loaded", Tooltip(cut, Option(cut, Gemma).QuerySelector("[data-testid=chat-model-slots]")!));
        Assert.Equal("loads-first", Option(cut, Gemma).GetAttribute("data-slots"));
        Assert.Equal("about 2.5 GB", Option(cut, Gemma).QuerySelector("[data-testid=chat-model-secondary]")!.TextContent.Trim());
        Assert.Equal("endpoint", Dot(Llama));
        Assert.Equal("Runs on an external endpoint (ollama)", DotTip(Llama));
        // The row's description carries all of it (nothing by color or icon alone).
        Assert.Equal("Not loaded — loads automatically when you send. Loads first (about 2 s), then answers · 2 chats at a time once loaded. about 2.5 GB", Detail(cut, Gemma));
        Assert.Equal("Follows the default model. Loaded on NVIDIA RTX 5080 · 3.3 GB. 3 of 3 chats free — answers start immediately. Can think step by step — Think is off. Can use project data",
            Detail(cut, Qwen));

        cut.Render(p => p.Add(c => c.States, new Dictionary<string, ModelLoadState>
        {
            [Qwen] = new(ModelRuntimeStates.Loading, 0, 1, 2) { AutoLoad = true },
            [Gemma] = NotLoaded(autoLoad: false, parallel: 1),
            [Llama] = new(ModelRuntimeStates.Failed, 0, 0, 1) { Error = "The file is damaged" },
        }));
        Assert.Equal("loading", Dot(Qwen));
        Assert.Equal("Loading…", DotTip(Qwen));
        Assert.Contains("Answers start once it has loaded · 2 chats at a time once loaded", Detail(cut, Qwen), StringComparison.Ordinal);
        Assert.Equal("Not loaded — automatic loading is off", DotTip(Gemma));
        Assert.Equal("manual", Option(cut, Gemma).GetAttribute("data-slots"));
        Assert.Contains("An administrator has to load it first · 1 chat at a time", Detail(cut, Gemma), StringComparison.Ordinal);
        Assert.Equal("failed", Dot(Llama));
        Assert.Equal("Failed: The file is damaged", DotTip(Llama));
        // The button follows the live state (no polling of its own: the page passes the refreshed states).
        Assert.Equal("loading", Trigger(cut).GetAttribute("data-state"));
    }

    [Fact]
    public void The_thinking_icon_is_filled_while_think_is_on_and_outline_while_it_is_off_in_rows_and_button()
    {
        var cut = Render(thinkOn: true);
        Assert.Equal("on", Trigger(cut).QuerySelector("[data-testid=model-capability-think]")!.GetAttribute("data-think"));
        Open(cut);
        var think = Option(cut, Qwen).QuerySelector("[data-testid=model-capability-think]")!;
        Assert.Equal("on", think.GetAttribute("data-think"));
        Assert.Equal("Thinks step by step — Think is on", Tooltip(cut, think));
        Assert.NotNull(Option(cut, Qwen).QuerySelector("[data-testid=model-capability-tools]"));
        // Models that cannot think and have no tools show no icons (and say nothing visible about it).
        Assert.Null(Option(cut, Gemma).QuerySelector("[data-testid=model-capability-think]"));
        Assert.Null(Option(cut, Gemma).QuerySelector("[data-testid=model-capability-tools]"));
        Assert.Null(Option(cut, Gemma).QuerySelector("[data-testid=model-capability-none]"));
        Assert.DoesNotContain("No thinking", Option(cut, Gemma).TextContent, StringComparison.Ordinal);

        cut.Render(p => p.Add(c => c.ThinkOn, false));
        Assert.Equal("off", Option(cut, Qwen).QuerySelector("[data-testid=model-capability-think]")!.GetAttribute("data-think"));
    }

    [Fact]
    public void A_full_model_offers_a_model_that_is_free_now()
    {
        string? chosen = null;
        var states = States(Loaded(2, 1, 2), Loaded(0, 0, 2));
        var cut = Render(states: states, changed: v => chosen = v);
        Open(cut);
        var suggestion = One(cut, "[data-testid=chat-model-suggestion]");
        Assert.Equal("Free now: Gemma 3 4B", suggestion.TextContent.Trim());
        Assert.Equal(Gemma, suggestion.GetAttribute("data-ref"));
        Do(cut, () => suggestion.Click());
        Assert.Equal(Gemma, chosen);

        // Not full: no suggestion.
        var free = Render(states: States(Loaded(1, 0, 2), Loaded(0, 0, 2)));
        Open(free);
        Assert.Empty(All(free, "[data-testid=chat-model-suggestion]"));
    }

    [Fact]
    public void Without_a_listed_default_model_the_follow_the_default_entry_stays()
    {
        var cut = context.Render<ChatModelPicker>(p => p.Add(c => c.Models, Models.Skip(1).ToList()).Add(c => c.DefaultModel, Qwen).Add(c => c.Value, ""));
        Open(cut);
        var first = Options(cut)[0];
        Assert.Equal("true", first.GetAttribute("data-default"));
        Assert.Equal("", first.GetAttribute("data-value"));
        Assert.Contains("Default (local:qwen3-4b)", first.TextContent, StringComparison.Ordinal);
        Assert.Equal("true", first.GetAttribute("aria-selected"));
    }

    [Fact]
    public void Arabic_says_the_slots_and_states_in_arabic()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var cut = Render(states: States(Loaded(2, 1, 2)));
        Open(cut);
        var meter = Option(cut, Qwen).QuerySelector("[data-testid=chat-model-slots]")!;
        Assert.Equal("كل المحادثات الـ2 مشغولة — ستنتظر (1 في قائمة الانتظار، الترتيب 2)", Tooltip(cut, meter));
        Assert.Equal("اختر نموذجًا", One(cut, $"#{One(cut, "[role=listbox]").GetAttribute("aria-labelledby")}").TextContent.Trim());
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
