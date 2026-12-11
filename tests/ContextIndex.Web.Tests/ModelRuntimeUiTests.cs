// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Web.Components.Shared.Chat;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The model runtime in the UI: the "Loaded models" panel (totals, energy saving with the server time zone, one card per model with state,
/// device, memory, chats, speed, idle time, events and actions), the state chips of the model lists, the chat's card for a model that cannot
/// answer now, and the runtime settings (parallel chats with their memory cost, schedules, per-model overrides).
/// </summary>
public sealed class ModelRuntimeUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 14, 0, 0, TimeSpan.Zero);

    public ModelRuntimeUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private static ModelRuntimeStatus Model(string reference, string state, int running = 0, int queued = 0, int parallel = 1) => new()
    {
        Ref = reference, DisplayName = reference.Split(':')[1], Provider = reference.Split(':')[0], Resident = true, State = state, Running = running, Queued = queued,
        MaxParallel = parallel, LoadedAt = Now.AddMinutes(-12), LastUsedAt = Now.AddMinutes(-3), UptimeSeconds = 720, IdleSeconds = running == 0 ? 180 : null,
        TokensPerSecondNow = running > 0 ? 41.5 : null, LastTokensPerSecond = 23.4, IdleUnloadMinutes = 30, UnloadAt = running == 0 ? Now.AddMinutes(27) : null,
        Memory = new ModelMemoryEstimate(3L << 30, 0, 600L << 20, parallel),
        Placement = new ModelPlacement { Backend = GpuBackends.Vulkan, DeviceName = "Test RTX", LayersOffloaded = 37, TotalLayers = 37, VramBytes = 3L << 30, VramMeasured = true, ContextLength = 8192, Slots = parallel },
        AutoLoad = true,
    };

    private static ChatRuntimeStatus Status(params ModelRuntimeStatus[] models) => new()
    {
        GeneratedAt = Now, TimeZoneId = "Europe/Zurich", TimeZoneName = "Central European Standard Time", UtcOffsetMinutes = 60, Running = models.Sum(m => m.Running),
        Queued = models.Sum(m => m.Queued), MaxConcurrent = 4, MaxQueue = 8, LoadedModels = models.Count(m => m.State is ModelRuntimeStates.Ready or ModelRuntimeStates.Generating),
        MaxLoadedModels = 2, MemoryTotalBytes = 32L << 30, MemoryBudgetBytes = 24L << 30, MemoryReservedBytes = 6L << 30, AutoLoad = true, EnergySaving = true,
        IdleUnloadMinutes = 30, NextSchedule = "Nightly (20:00–06:00)", NextScheduleAt = new DateTimeOffset(2026, 11, 21, 20, 0, 0, TimeSpan.FromHours(1)),
        System = new RuntimeSystemLoad { ProcessCpuPercent = 38, SystemCpuPercent = 52, GpuPercent = 71 },
        Models = models,
    };

    [Fact]
    public void The_panel_shows_two_models_with_their_own_state_chats_device_memory_speed_and_idle_time()
    {
        var qwen = Model("local:qwen3-4b", ModelRuntimeStates.Generating, running: 1, queued: 1, parallel: 1) with { IsDefault = true };
        var gemma = Model("local:gemma-3-4b", ModelRuntimeStates.Ready, parallel: 2) with
        {
            Events =
            [
                new ModelRuntimeEvent { At = Now.AddMinutes(-12), Kind = ModelRuntimeEventKinds.AutoLoaded, Detail = "GPU Test RTX, 37/37 layers, 2 parallel; load 900 ms" },
                new ModelRuntimeEvent { At = Now.AddHours(-2), Kind = ModelRuntimeEventKinds.UnloadedIdle, Minutes = 30, Reason = "idle 30 min" },
            ],
        };
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(qwen, gemma)));
        Assert.Equal("1 of 4", One(cut, "[data-testid=runtime-running]").TextContent.Trim());
        Assert.Equal("1 waiting", One(cut, "[data-testid=runtime-queued]").TextContent.Trim());
        Assert.Equal("2 of 2", One(cut, "[data-testid=runtime-loaded]").TextContent.Trim());
        Assert.Contains("6.0 GB reserved of 24.0 GB", One(cut, "[data-testid=runtime-memory]").TextContent, StringComparison.Ordinal);
        Assert.Contains("idle models unload after 30 min", One(cut, "[data-testid=runtime-energy]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Nightly (20:00–06:00)", One(cut, "[data-testid=runtime-schedule-next]").TextContent, StringComparison.Ordinal);
        Assert.Equal("Server time zone: Central European Standard Time (UTC+01:00)", One(cut, "[data-testid=runtime-timezone]").TextContent.Trim());
        var system = One(cut, "[data-testid=runtime-system]").TextContent;
        Assert.Contains("ContextIndex CPU 38 %", system, StringComparison.Ordinal);
        Assert.Contains("GPU 71 %", system, StringComparison.Ordinal);
        Assert.Contains("cannot be attributed to one model", system, StringComparison.Ordinal);

        var cards = All(cut, "[data-testid=runtime-model]");
        Assert.Equal(2, cards.Count);
        var first = cards.Single(c => c.GetAttribute("data-model") == "local:qwen3-4b");
        Assert.Equal("generating", first.GetAttribute("data-state"));
        Assert.Contains("Generating · busy: 1 chat · 1 waiting", first.QuerySelector("[data-testid=model-state-chip]")!.TextContent, StringComparison.Ordinal);
        Assert.NotNull(first.QuerySelector("[data-testid=runtime-default-badge]"));
        Assert.Equal("1 of 1 running · 1 waiting", first.QuerySelector("[data-testid=runtime-chats]")!.TextContent.Trim());
        Assert.Equal("Test RTX · 37/37 layers", first.QuerySelector("[data-testid=runtime-device]")!.TextContent.Trim());
        Assert.Contains("VRAM 3.0 GB (measured)", first.QuerySelector("[data-testid=runtime-memory-model]")!.TextContent, StringComparison.Ordinal);
        Assert.Equal("now 41.5 · last 23.4", first.QuerySelector("[data-testid=runtime-speed]")!.TextContent.Trim());
        // While it answers: "Eject when done" and "Stop and eject".
        Assert.NotNull(first.QuerySelector("[data-testid=runtime-eject]"));
        Assert.NotNull(first.QuerySelector("[data-testid=runtime-eject-force]"));
        Assert.Null(first.QuerySelector("[data-testid=runtime-set-default]"));

        var second = cards.Single(c => c.GetAttribute("data-model") == "local:gemma-3-4b");
        Assert.Equal("ready", second.GetAttribute("data-state"));
        Assert.Contains("Loaded · idle", second.QuerySelector("[data-testid=model-state-chip]")!.TextContent, StringComparison.Ordinal);
        Assert.Equal(2, second.QuerySelectorAll(".ci-rt-slot").Length);
        Assert.Contains("≈ 600.0 MB at 8192 tokens", second.QuerySelector("[data-testid=runtime-per-chat]")!.TextContent, StringComparison.Ordinal);
        Assert.Contains("idle 3m 00s", second.QuerySelector("[data-testid=runtime-uptime]")!.TextContent, StringComparison.Ordinal);
        Assert.Contains("Unloads in 27m 00s if idle (after 30 min)", second.QuerySelector("[data-testid=runtime-unload]")!.TextContent, StringComparison.Ordinal);
        var events = second.QuerySelectorAll("[data-testid=runtime-event]");
        Assert.Equal(["auto-loaded", "unloaded-idle"], events.Select(e => e.GetAttribute("data-kind")!).ToArray());
        Assert.Contains("Loaded automatically for a question", events[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Unloaded after 30 min without use (energy saving)", events[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("Recent events (2)", second.QuerySelector("[data-testid=runtime-events] summary")!.TextContent, StringComparison.Ordinal);
        Assert.NotNull(second.QuerySelector("[data-testid=runtime-set-default]"));
        Assert.Null(second.QuerySelector("[data-testid=runtime-eject-force]"));
    }

    [Fact]
    public void The_actions_report_the_model_and_whether_to_stop_its_answers()
    {
        var ejects = new List<(string, bool)>();
        var reloads = new List<string>();
        var defaults = new List<string>();
        var cut = context.Render<ModelRuntimePanel>(p => p
            .Add(s => s.Status, Status(Model("local:a", ModelRuntimeStates.Generating, running: 1), Model("local:b", ModelRuntimeStates.Ready)))
            .Add(s => s.OnEject, e => ejects.Add(e))
            .Add(s => s.OnReload, r => reloads.Add(r))
            .Add(s => s.OnSetDefault, d => defaults.Add(d)));
        Card(cut, "local:a").QuerySelector("[data-testid=runtime-eject-force]")!.Click();
        Card(cut, "local:a").QuerySelector("[data-testid=runtime-eject]")!.Click();
        Card(cut, "local:b").QuerySelector("[data-testid=runtime-eject]")!.Click();
        Card(cut, "local:b").QuerySelector("[data-testid=runtime-reload]")!.Click();
        Card(cut, "local:b").QuerySelector("[data-testid=runtime-set-default]")!.Click();
        Assert.Equal([("local:a", true), ("local:a", false), ("local:b", false)], ejects);
        Assert.Equal(["local:b"], reloads);
        Assert.Equal(["local:b"], defaults);
        // A busy model's buttons are disabled.
        cut.Render(p => p.Add(s => s.BusyModel, "local:b"));
        Assert.True(Card(cut, "local:b").QuerySelector("[data-testid=runtime-eject]")!.HasAttribute("disabled"));
    }

    private static AngleSharp.Dom.IElement Card(IRenderedComponent<ModelRuntimePanel> cut, string model) =>
        All(cut, "[data-testid=runtime-model]").Single(c => c.GetAttribute("data-model") == model);

    [Fact]
    public void An_ejecting_or_failed_model_and_an_empty_runtime_say_so()
    {
        var unloading = Model("local:a", ModelRuntimeStates.Unloading, running: 2, parallel: 2) with { EjectPending = true };
        var failed = Model("local:b", ModelRuntimeStates.Failed) with
        {
            LastError = "The model 'local:b' could not be loaded: out of memory", Placement = null, UptimeSeconds = null, UnloadAt = null,
        };
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(unloading, failed)));
        Assert.Contains("Unloads after 2 running answers", Card(cut, "local:a").QuerySelector("[data-testid=runtime-eject-pending]")!.TextContent, StringComparison.Ordinal);
        Assert.Null(Card(cut, "local:a").QuerySelector("[data-testid=runtime-eject]"));
        Assert.NotNull(Card(cut, "local:a").QuerySelector("[data-testid=runtime-eject-force]"));
        Assert.Contains("could not be loaded: out of memory", Card(cut, "local:b").QuerySelector("[data-testid=runtime-error]")!.TextContent, StringComparison.Ordinal);
        Assert.Equal("Load", Card(cut, "local:b").QuerySelector("[data-testid=runtime-reload]")!.TextContent.Trim());

        var empty = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status() with { System = null, EnergySaving = false }));
        Assert.Contains("loads automatically", One(empty, "[data-testid=runtime-empty]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Off: models stay loaded", One(empty, "[data-testid=runtime-energy]").TextContent, StringComparison.Ordinal);
        Assert.Empty(All(empty, "[data-testid=runtime-system]"));
    }

    private static List<string?> MetricRows(IRenderedComponent<ModelRuntimePanel> cut) =>
        All(cut, ".ci-rt-metrics > div").Select(d => d.QuerySelector("dd")!.GetAttribute("data-testid")).ToList();

    [Fact]
    public void The_card_renders_the_same_rows_in_every_state_so_that_the_layout_does_not_move()
    {
        var idle = Model("local:a", ModelRuntimeStates.NotLoaded) with { Placement = null, UptimeSeconds = null, IdleSeconds = null, UnloadAt = null, LastTokensPerSecond = null };
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(idle)));
        var rows = MetricRows(cut);
        // Not loaded: every row is there, "–" until known; the slots fill the activity row.
        Assert.Equal("–", One(cut, "[data-testid=runtime-uptime]").TextContent.Trim());
        Assert.Equal("–", One(cut, "[data-testid=runtime-device]").TextContent.Trim());
        Assert.NotNull(One(cut, "[data-testid=runtime-activity]").QuerySelector("[data-testid=runtime-slots]"));

        // Loading: the same rows; the load takes the slots' place in the same row.
        var loading = idle with { State = ModelRuntimeStates.Loading, LoadProgress = new ModelLoadProgress { Phase = ModelLoadPhases.Offloading, Percent = 42 } };
        cut.Render(p => p.Add(s => s.Status, Status(loading)));
        Assert.Equal(rows, MetricRows(cut));
        var activity = One(cut, "[data-testid=runtime-activity]");
        Assert.NotNull(activity.QuerySelector("[data-testid=runtime-load-progress]"));
        Assert.Null(activity.QuerySelector("[data-testid=runtime-slots]"));

        // Loaded: the same rows with values; an instance shows its speed ("–" until it answered).
        var ready = Model("local:a", ModelRuntimeStates.Ready) with
        {
            Instances = [new ModelInstanceStatus { Id = "0", State = ModelRuntimeStates.Ready, MaxParallel = 1 }],
        };
        cut.Render(p => p.Add(s => s.Status, Status(ready)));
        Assert.Equal(rows, MetricRows(cut));
        Assert.Contains("idle 3m 00s", One(cut, "[data-testid=runtime-uptime]").TextContent, StringComparison.Ordinal);
        Assert.Equal("– tokens/s", One(cut, "[data-testid=runtime-instance-speed]").TextContent.Trim());
    }

    /// <summary>The values of every row of a card (metrics and instances) as shown.</summary>
    private static string CardText(IRenderedComponent<ModelRuntimePanel> cut) => One(cut, "[data-testid=runtime-model]").TextContent;

    [Fact]
    public void A_loading_model_shows_the_planned_context_or_a_dash_and_never_a_zero_value()
    {
        // Loading: no placement yet (no device, no uptime, no measured context) - the memory is the estimate for the settings' context.
        var loading = Model("local:a", ModelRuntimeStates.Loading, parallel: 2) with
        {
            Placement = null, LoadedAt = null, UptimeSeconds = null, IdleSeconds = null, UnloadAt = null, LastTokensPerSecond = null,
            Instances = [new ModelInstanceStatus { Id = "0", State = ModelRuntimeStates.Loading, MaxParallel = 2 }],
        };
        var status = Status(loading) with { ContextLength = 16384 };
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, status));
        var rows = MetricRows(cut);
        // Every phase of the load (also queued at 0 %) shows the same rows and values: the planned context, "–" for what is not known yet.
        foreach (var phase in ModelLoadPhases.All.Where(p => p != ModelLoadPhases.Ready))
        {
            var current = loading with { LoadProgress = new ModelLoadProgress { Phase = phase, Percent = phase == ModelLoadPhases.Queued ? 0 : 40 } };
            cut.Render(p => p.Add(s => s.Status, status with { Models = [current] }));
            Assert.Equal(rows, MetricRows(cut));
            Assert.Equal("≈ 600.0 MB at 16384 tokens", One(cut, "[data-testid=runtime-per-chat]").TextContent.Trim());
            Assert.Equal("RAM ≈ 3.0 GB", One(cut, "[data-testid=runtime-memory-model]").TextContent.Trim());
            Assert.Equal("–", One(cut, "[data-testid=runtime-uptime]").TextContent.Trim());
            Assert.Equal("–", One(cut, "[data-testid=runtime-device]").TextContent.Trim());
            Assert.Equal("now – · last –", One(cut, "[data-testid=runtime-speed]").TextContent.Trim());
            Assert.Equal("0 of 2 running · 0 waiting", One(cut, "[data-testid=runtime-chats]").TextContent.Trim());
            Assert.Equal("Unloads after 30 min idle", One(cut, "[data-testid=runtime-unload]").TextContent.Trim());
            Assert.Equal("– tokens/s", One(cut, "[data-testid=runtime-instance-speed]").TextContent.Trim());
            Assert.Equal("–", One(cut, "[data-testid=runtime-instance-device]").TextContent.Trim());
            Assert.DoesNotMatch(@"\b0 tokens|\b0 B\b|0\.0s", CardText(cut));
        }

        // A status without the settings' context: the memory alone, never "at 0 tokens".
        cut.Render(p => p.Add(s => s.Status, status with { ContextLength = 0 }));
        Assert.Equal("≈ 600.0 MB", One(cut, "[data-testid=runtime-per-chat]").TextContent.Trim());
        Assert.DoesNotContain("0 tokens", CardText(cut), StringComparison.Ordinal);

        // Before the runtime has an estimate (its empty placeholder): "–" instead of "≈ 0 B" and "RAM ≈ 0 B".
        cut.Render(p => p.Add(s => s.Status, status with { Models = [loading with { Memory = new ModelMemoryEstimate(0, 0, 0, 2) }] }));
        Assert.Equal(rows, MetricRows(cut));
        Assert.Equal("–", One(cut, "[data-testid=runtime-per-chat]").TextContent.Trim());
        Assert.Equal("–", One(cut, "[data-testid=runtime-memory-model]").TextContent.Trim());
        Assert.DoesNotMatch(@"\b0 B\b", CardText(cut));

        // Loaded: the context the model was loaded with wins over the settings (it is loaded again with the new one later).
        cut.Render(p => p.Add(s => s.Status, status with { Models = [Model("local:a", ModelRuntimeStates.Ready, parallel: 2) with { ReloadPending = true }] }));
        Assert.Equal(rows, MetricRows(cut));
        Assert.Equal("≈ 600.0 MB at 8192 tokens", One(cut, "[data-testid=runtime-per-chat]").TextContent.Trim());
        Assert.Contains("12m 00s", One(cut, "[data-testid=runtime-uptime]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_machine_load_keeps_the_gpu_figure_once_shown()
    {
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status()));
        Assert.Contains("GPU 71 %", One(cut, "[data-testid=runtime-system]").TextContent, StringComparison.Ordinal);
        // A sample without the GPU (the sampler missed it for a moment): "–" instead of a tile that shrinks and grows again.
        cut.Render(p => p.Add(s => s.Status, Status() with { System = new RuntimeSystemLoad { ProcessCpuPercent = 38, SystemCpuPercent = 52 } }));
        Assert.Contains("GPU –", One(cut, "[data-testid=runtime-system]").TextContent, StringComparison.Ordinal);
        // A machine without a GPU never shows it.
        var other = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status() with { System = new RuntimeSystemLoad { ProcessCpuPercent = 1, SystemCpuPercent = 2 } }));
        Assert.Equal(2, other.FindAll("[data-testid=runtime-system] .ci-rt-system > span").Count);
    }

    [Theory]
    [InlineData(null, 0, 0, "not-loaded", "Not loaded")]
    [InlineData(ModelRuntimeStates.Loading, 0, 0, "loading", "Loading")]
    [InlineData(ModelRuntimeStates.Ready, 0, 0, "ready", "Loaded · idle")]
    [InlineData(ModelRuntimeStates.Generating, 3, 2, "generating", "Generating · busy: 3 chats · 2 waiting")]
    [InlineData(ModelRuntimeStates.Unloading, 1, 0, "unloading", "Unloading · busy: 1 chat")]
    [InlineData(ModelRuntimeStates.Failed, 0, 0, "failed", "Load failed")]
    [InlineData(ModelRuntimeStates.External, 0, 0, "external", "External endpoint")]
    public void The_state_chip_names_the_state_and_the_load(string? state, int running, int queued, string expectedState, string text)
    {
        var cut = context.Render<ModelStateChip>(p => p.Add(s => s.State, state).Add(s => s.Running, running).Add(s => s.Queued, queued).Add(s => s.MaxParallel, 4));
        var chip = One(cut, "[data-testid=model-state-chip]");
        Assert.Equal(expectedState, chip.GetAttribute("data-state"));
        Assert.Equal(text, chip.TextContent.Trim());
        // Never color alone: an icon or the pulse is there, and the tooltip repeats the numbers.
        Assert.True(chip.QuerySelector("svg, .ci-status-pulse") is not null);
        Assert.Contains($"{running} of 4 parallel chats running, {queued} waiting", chip.GetAttribute("title"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_state_chip_is_translated()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        var cut = context.Render<ModelStateChip>(p => p.Add(s => s.State, ModelRuntimeStates.Generating).Add(s => s.Running, 2));
        Assert.Equal("Antwortet · belegt: 2 Chats", One(cut, "[data-testid=model-state-chip]").TextContent.Trim());
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var arabic = context.Render<ModelStateChip>(p => p.Add(s => s.State, ModelRuntimeStates.NotLoaded));
        Assert.Equal("غير محمَّل", One(arabic, "[data-testid=model-state-chip]").TextContent.Trim());
    }

    [Fact]
    public void The_chat_explains_a_model_that_is_not_loaded_and_offers_the_models_that_can_answer()
    {
        var used = new List<string>();
        var alternatives = new List<ChatModelAlternative>
        {
            new() { Ref = "local:gemma", DisplayName = "Gemma 3 4B", State = ModelRuntimeStates.Ready },
            new() { Ref = "local:qwen", DisplayName = "Qwen3 4B", State = ModelRuntimeStates.Generating, Running = 2 },
        };
        var cut = context.Render<ChatModelIssue>(p => p.Add(s => s.Code, "model-not-loaded").Add(s => s.Alternatives, alternatives).Add(s => s.OnUseModel, m => used.Add(m)));
        var card = One(cut, "[data-testid=chat-model-issue]");
        Assert.Equal("model-not-loaded", card.GetAttribute("data-code"));
        Assert.Contains("This model is not loaded", card.TextContent, StringComparison.Ordinal);
        Assert.Contains("Please contact your administrator", card.TextContent, StringComparison.Ordinal);
        var options = All(cut, "[data-testid=chat-model-alternative]");
        Assert.Equal(["local:gemma", "local:qwen"], options.Select(o => o.GetAttribute("data-model")!).ToArray());
        Assert.Contains("Generating · busy: 2 chats", options[1].TextContent, StringComparison.Ordinal);
        Assert.Equal("Use Gemma 3 4B", options[0].QuerySelector("[data-testid=chat-use-model]")!.TextContent.Trim());
        options[0].QuerySelector("[data-testid=chat-use-model]")!.Click();
        Assert.Equal(["local:gemma"], used);
        Assert.Empty(All(cut, "[data-testid=chat-issue-admin]"));

        // Administrators get the way to the models; without alternatives the card says so.
        var admin = context.Render<ChatModelIssue>(p => p.Add(s => s.Code, "model-no-room").Add(s => s.IsAdministrator, true));
        Assert.Contains("Not enough memory for this model", One(admin, "[data-testid=chat-model-issue]").TextContent, StringComparison.Ordinal);
        Assert.NotNull(One(admin, "[data-testid=chat-model-no-alternative]"));
        Assert.Equal("/admin/ai-models#runtime", One(admin, "[data-testid=chat-issue-admin]").GetAttribute("href"));
        var failed = context.Render<ChatModelIssue>(p => p.Add(s => s.Code, "model-load-failed"));
        Assert.Contains("The model could not be loaded", One(failed, "[data-testid=chat-model-issue]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_runtime_settings_show_the_memory_cost_and_edit_schedules_and_per_model_overrides()
    {
        var settings = new ChatSettings { DefaultModel = "local:qwen", ContextLength = 8192 };
        ChatSettings? changed = null;
        var cut = context.Render<RuntimeSettingsFields>(p => p
            .Add(s => s.Settings, settings)
            .Add(s => s.SettingsChanged, v => changed = v)
            .Add(s => s.Models, [("local:qwen", "Qwen3 4B"), ("local:gemma", "Gemma 3 4B")])
            .Add(s => s.Estimate, (model, slots) => new ModelMemoryEstimate((2L << 30) + slots * (600L << 20), 0, 600L << 20, slots))
            .Add(s => s.MemoryTotalBytes, 32L << 30)
            .Add(s => s.TimeZoneLabel, "Central European Standard Time (UTC+01:00)"));
        Assert.Contains("Each further parallel chat needs about 600.0 MB more memory at 8,192 tokens", One(cut, "[data-testid=ai-runtime-settings]").TextContent, StringComparison.Ordinal);
        Assert.Contains("24.0 GB of 32.0 GB", One(cut, "[data-testid=ai-runtime-settings]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Central European Standard Time (UTC+01:00)", One(cut, "[data-testid=ai-energy-settings]").TextContent, StringComparison.Ordinal);
        // One compact row per model with its memory; the editor (with the cost per chat) opens from Edit.
        Assert.Equal(["2.6 GB", "2.6 GB"], All(cut, "[data-testid=ai-rt-model-memory]").Select(m => m.TextContent.Trim()));
        Assert.Equal(["Defaults", "Defaults"], All(cut, "[data-testid=ai-rt-model-summary]").Select(m => m.TextContent.Trim()));
        Assert.Empty(All(cut, "[data-testid=ai-rt-model-cost]"));
        All(cut, "[data-testid=ai-rt-model-edit]")[0].Click();
        Assert.Contains("with 1 parallel chat, 600.0 MB per chat", One(cut, "[data-testid=ai-rt-model-cost]").TextContent, StringComparison.Ordinal);
        One(cut, "[data-testid=ai-rt-model-done]").Click();
        Assert.Empty(All(cut, "[data-testid=ai-rt-model-editor]"));

        One(cut, "[data-testid=ai-rt-add-nightly]").Click();
        var nightly = Assert.Single(changed!.Runtime.Schedules);
        Assert.Equal(("20:00", "06:00", 7), (nightly.From, nightly.To, nightly.Days.Count));
        Assert.True(nightly.IsValid);

        cut.Render(p => p.Add(s => s.Settings, changed));
        Assert.Single(All(cut, "[data-testid=ai-rt-schedule]"));
        Assert.Contains("idle models are unloaded after 5 min", One(cut, "[data-testid=ai-rt-schedule]").TextContent, StringComparison.Ordinal);

        // Per model: never unload, and its own automatic loading.
        One(cut, "[data-testid=ai-rt-model-edit][data-model='local:gemma']").Click();
        One(cut, "[data-testid=ai-rt-model-editor][data-model='local:gemma'] [data-testid=ai-rt-model-never]").Change(true);
        Assert.True(changed!.Runtime.For("local:gemma").NeverUnload);
        cut.Render(p => p.Add(s => s.Settings, changed));
        One(cut, "[data-testid=ai-rt-model-editor] [data-testid=ai-rt-model-auto-load]").Change("off");
        Assert.Equal(false, changed!.Runtime.For("local:gemma").AutoLoad);
        Assert.True(changed.Runtime.For("local:gemma").NeverUnload);
        Assert.False(changed.Runtime.AutoLoadAllowed("local:gemma"));
        Assert.True(changed.Runtime.AutoLoadAllowed("local:qwen"));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
