// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Web.Components.Shared.Chat;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The model load progress in the UI (<see cref="ModelLoadProgressBar"/>): percent, phase, "estimated", the remaining time, the design
/// system's progress bar with aria-valuenow and aria-valuetext, the polite announcements at 25/50/75/100 % only, right to left in Arabic; the
/// "Loaded models" panel's card and instance rows, and the chat model picker's amber dot with the percent in the row and on the button.
/// </summary>
public sealed class ModelLoadProgressUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public ModelLoadProgressUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private static ModelLoadProgress Progress(int percent, string phase = ModelLoadPhases.Reading, bool estimated = false, double? remaining = 3.2) => new()
    {
        Phase = phase, Percent = percent, Fraction = percent / 100.0, Estimated = estimated, ElapsedSeconds = 2, RemainingSeconds = remaining, InstanceId = ModelInstances.Default,
    };

    private IRenderedComponent<ModelLoadProgressBar> Bar(ModelLoadProgress progress, string? name = "Qwen3 1.7B") =>
        context.Render<ModelLoadProgressBar>(p => p.Add(c => c.Progress, progress).Add(c => c.ModelName, name).Add(c => c.TestId, "load"));

    [Fact]
    public void The_bar_shows_percent_phase_and_remaining_time_with_an_accessible_progressbar()
    {
        var cut = Bar(Progress(42, ModelLoadPhases.Offloading));
        Assert.Equal("42 %", One(cut, "[data-testid=load-percent]").TextContent.Trim());
        Assert.Equal("Loading the weights onto the GPU", One(cut, "[data-testid=load-phase]").TextContent.Trim());
        Assert.Equal("about 4 s left", One(cut, "[data-testid=load-remaining]").TextContent.Trim());
        Assert.Empty(All(cut, "[data-testid=load-estimated]"));
        var bar = One(cut, "[role=progressbar]");
        Assert.Equal(("0", "100", "42"), (bar.GetAttribute("aria-valuemin"), bar.GetAttribute("aria-valuemax"), bar.GetAttribute("aria-valuenow")));
        Assert.Equal("Loading Qwen3 1.7B", bar.GetAttribute("aria-label"));
        Assert.Equal("42 %, Loading the weights onto the GPU, about 4 s left", bar.GetAttribute("aria-valuetext"));
        // Without the placement: the logo progress (B8) fills the frame to the share done.
        Assert.Equal("logo-progress", bar.GetAttribute("data-motion"));
        Assert.Contains("--p:42", bar.GetAttribute("style"), StringComparison.Ordinal);
        var root = One(cut, "[data-testid=load]");
        Assert.Equal(("offloading", "42", "false"), (root.GetAttribute("data-phase"), root.GetAttribute("data-percent"), root.GetAttribute("data-estimated")));

        cut.Render(p => p.Add(c => c.Progress, Progress(70, ModelLoadPhases.Reading, remaining: 150)));
        Assert.Equal("about 3 min left", One(cut, "[data-testid=load-remaining]").TextContent.Trim());
        Assert.Equal("Reading the model file", One(cut, "[data-testid=load-phase]").TextContent.Trim());
    }

    [Fact]
    public void An_estimate_is_marked_as_such_and_a_waiting_load_has_no_remaining_time()
    {
        var cut = Bar(Progress(30, estimated: true), name: null);
        Assert.Equal("estimated", One(cut, "[data-testid=load-estimated]").TextContent.Trim());
        Assert.Equal("Loading the model", One(cut, "[role=progressbar]").GetAttribute("aria-label"));
        Assert.Contains("estimated", One(cut, "[role=progressbar]").GetAttribute("aria-valuetext"), StringComparison.Ordinal);

        cut.Render(p => p.Add(c => c.Progress, Progress(0, ModelLoadPhases.Queued, remaining: null)));
        Assert.Equal("Waiting to load", One(cut, "[data-testid=load-phase]").TextContent.Trim());
        Assert.Empty(All(cut, "[data-testid=load-remaining]"));
        cut.Render(p => p.Add(c => c.Progress, Progress(97, ModelLoadPhases.SelfTest) with { SelfTest = true }));
        Assert.Equal("Testing the GPU (first load only)", One(cut, "[data-testid=load-phase]").TextContent.Trim());
    }

    [Fact]
    public void A_load_with_a_known_placement_shows_one_cell_per_layer_cpu_layers_first_and_its_steps()
    {
        var cut = Bar(Progress(38, ModelLoadPhases.Offloading) with { TotalLayers = 28, GpuLayers = 24, Fraction = 0.38 });
        var meter = One(cut, "[role=progressbar]");
        Assert.Equal(("warmup", "28", "24"), (meter.GetAttribute("data-motion"), meter.GetAttribute("data-layers"), meter.GetAttribute("data-gpu-layers")));
        Assert.Equal("38", meter.GetAttribute("aria-valuenow"));
        Assert.EndsWith("GPU · 24 layers, CPU · 4 layers", meter.GetAttribute("aria-valuetext"), StringComparison.Ordinal);
        var cells = All(cut, ".ci-warmup-cell");
        Assert.Equal(28, cells.Count);
        // llama.cpp keeps the first layers on the CPU: 4 violet (hatched) cells, then 24 on the GPU.
        Assert.Equal(4, cells.Count(c => c.ClassList.Contains("is-cpu")));
        Assert.True(cells.Take(4).All(c => c.ClassList.Contains("is-cpu")));
        // 38 % of the weights' band (0-95 %) is 40 % of the layers: 11 of 28 loaded, the newest one marked.
        Assert.Equal(11, cells.Count(c => c.ClassList.Contains("is-done")));
        Assert.Equal(10, cells.ToList().FindIndex(c => c.ClassList.Contains("is-new")));
        Assert.Equal("GPU · 24 layers", One(cut, "[data-testid=load-bar-gpu]").TextContent.Trim());
        Assert.Equal("CPU · 4 layers", One(cut, "[data-testid=load-bar-cpu]").TextContent.Trim());
        var steps = All(cut, "[data-testid=load-bar-steps] li");
        Assert.Equal(["current", "pending"], steps.Select(s => s.GetAttribute("data-state")));
        Assert.Contains("In progress: Load the layers onto the GPU", steps[0].TextContent, StringComparison.Ordinal);
        Assert.NotNull(steps[0].QuerySelector(".ci-thinking"));

        cut.Render(p => p.Add(c => c.Progress, Progress(97, ModelLoadPhases.SelfTest) with { SelfTest = true, TotalLayers = 28, GpuLayers = 24 }));
        Assert.Equal(28, All(cut, ".ci-warmup-cell.is-done").Count);
        Assert.Equal(["done", "done", "current"], All(cut, "[data-testid=load-bar-steps] li").Select(s => s.GetAttribute("data-state")));

        // All on the CPU: violet cells only, the weights go into memory.
        cut.Render(p => p.Add(c => c.Progress, Progress(20, ModelLoadPhases.Reading) with { TotalLayers = 28, GpuLayers = 0 }));
        Assert.Equal(28, All(cut, ".ci-warmup-cell.is-cpu").Count);
        Assert.Empty(All(cut, "[data-testid=load-bar-gpu]"));
        Assert.Contains("Load the layers into memory", One(cut, "[data-testid=load-bar-steps] li").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_row_keeps_one_progressbar_and_a_thin_layer_row_of_the_same_size_with_or_without_the_placement()
    {
        var cut = context.Render<ModelLoadProgressBar>(p => p.Add(c => c.Progress, Progress(40, ModelLoadPhases.Offloading)).Add(c => c.Row, true).Add(c => c.TestId, "row"));
        Assert.Single(All(cut, "[role=progressbar]"));
        Assert.Equal("logo-progress", One(cut, "[role=progressbar]").GetAttribute("data-motion"));
        Assert.Empty(One(cut, ".ci-load-layers").Children);
        cut.Render(p => p.Add(c => c.Progress, Progress(40, ModelLoadPhases.Offloading) with { TotalLayers = 28, GpuLayers = 28 }));
        Assert.Single(All(cut, "[role=progressbar]"));
        var layers = One(cut, "[data-testid=row-layers]");
        Assert.Equal("true", layers.GetAttribute("aria-hidden"));
        Assert.Contains("is-compact", layers.ClassName, StringComparison.Ordinal);
        Assert.Empty(All(cut, ".ci-warmup-steps"));
        Assert.Contains("GPU · 28 layers", One(cut, "[role=progressbar]").GetAttribute("aria-valuetext"), StringComparison.Ordinal);
    }

    [Fact]
    public void Screen_readers_hear_the_load_at_25_50_75_and_100_percent_only()
    {
        var cut = Bar(Progress(10));
        var live = One(cut, "[data-testid=load-announce]");
        Assert.Equal(("status", "polite", "true"), (live.GetAttribute("role"), live.GetAttribute("aria-live"), live.GetAttribute("aria-atomic")));
        Assert.Equal("", live.TextContent.Trim());
        var heard = new List<string>();
        foreach (var percent in new[] { 12, 24, 26, 31, 49, 51, 60, 74, 76, 98 })
        {
            cut.Render(p => p.Add(c => c.Progress, Progress(percent)));
            var text = One(cut, "[data-testid=load-announce]").TextContent.Trim();
            if (heard.Count == 0 || heard[^1] != text) heard.Add(text);
        }
        cut.Render(p => p.Add(c => c.Progress, Progress(100, ModelLoadPhases.Ready, remaining: 0)));
        heard.Add(One(cut, "[data-testid=load-announce]").TextContent.Trim());
        Assert.Equal(["", "Loading the model: 25 %", "Loading the model: 50 %", "Loading the model: 75 %", "The model is loaded."], heard.Distinct());
        // The bar itself still follows every update.
        Assert.Equal("100", One(cut, "[role=progressbar]").GetAttribute("aria-valuenow"));
    }

    [Fact]
    public void Arabic_keeps_the_numbers_isolated_and_translates_the_phase()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var cut = Bar(Progress(42));
        Assert.Equal("42 %", One(cut, "[data-testid=load-percent] bdi").TextContent.Trim());
        Assert.Equal("قراءة ملف النموذج", One(cut, "[data-testid=load-phase]").TextContent.Trim());
        Assert.Equal("يتبقى نحو 4 ث", One(cut, "[data-testid=load-remaining]").TextContent.Trim());
    }

    [Fact]
    public void The_panel_shows_the_load_on_the_model_card_and_per_instance_when_there_are_several()
    {
        var loading = new ModelRuntimeStatus
        {
            Ref = "local:qwen3-1.7b", DisplayName = "Qwen3 1.7B", Provider = "local", Resident = true, State = ModelRuntimeStates.Loading, MaxParallel = 1, AutoLoad = true,
            LoadProgress = Progress(40, ModelLoadPhases.Offloading),
            Instances =
            [
                new ModelInstanceStatus { Id = "0", State = ModelRuntimeStates.Loading, MaxParallel = 1, LoadProgress = Progress(80, ModelLoadPhases.Offloading) },
                new ModelInstanceStatus { Id = "1", State = ModelRuntimeStates.Loading, MaxParallel = 1, LoadProgress = Progress(0, ModelLoadPhases.Queued, remaining: null) with { InstanceId = "1" } },
            ],
        };
        var status = new ChatRuntimeStatus
        {
            GeneratedAt = DateTimeOffset.UtcNow, TimeZoneId = "UTC", TimeZoneName = "UTC", MaxConcurrent = 4, MaxQueue = 8, MaxLoadedModels = 2, Models = [loading],
        };
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, status));
        var card = One(cut, "[data-testid=runtime-load-progress]");
        Assert.Equal("40", card.GetAttribute("data-percent"));
        Assert.Equal("Loading Qwen3 1.7B", One(cut, "[data-testid=runtime-load-progress] [role=progressbar]").GetAttribute("aria-label"));
        var rows = All(cut, "[data-testid=runtime-instance-load-progress]");
        Assert.Equal(["80", "0"], rows.Select(r => r.GetAttribute("data-percent")));
        // Instance rows are compact and silent (the card announces).
        Assert.Empty(All(cut, "[data-testid=runtime-instance-load-progress-announce]"));

        // One instance: the card's bar only; a loaded model: none.
        cut.Render(p => p.Add(s => s.Status, status with { Models = [loading with { Instances = [loading.Instances[0]] }] }));
        Assert.Single(All(cut, "[data-testid=runtime-load-progress]"));
        Assert.Empty(All(cut, "[data-testid=runtime-instance-load-progress]"));
        cut.Render(p => p.Add(s => s.Status, status with { Models = [loading with { State = ModelRuntimeStates.Ready, LoadProgress = null, Instances = [] }] }));
        Assert.Empty(All(cut, "[data-testid=runtime-load-progress]"));
    }

    [Fact]
    public void A_loading_card_offers_cancel_loading_instead_of_eject_and_shows_cancelling_until_the_load_has_stopped()
    {
        var loading = new ModelRuntimeStatus
        {
            Ref = "local:gemma-3-4b", DisplayName = "Gemma 3 4B", Provider = "local", Resident = true, State = ModelRuntimeStates.Loading, MaxParallel = 1, AutoLoad = true,
            LoadProgress = Progress(21, ModelLoadPhases.Offloading),
        };
        var status = new ChatRuntimeStatus
        {
            GeneratedAt = DateTimeOffset.UtcNow, TimeZoneId = "UTC", TimeZoneName = "UTC", MaxConcurrent = 4, MaxQueue = 8, MaxLoadedModels = 2, Models = [loading],
        };
        var cancelled = new List<string>();
        // A busy card (this page started the load) still offers the cancel: its other buttons wait.
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, status).Add(s => s.BusyModel, loading.Ref)
            .Add(s => s.OnCancelLoad, (string reference) => cancelled.Add(reference)));
        var button = One(cut, "[data-testid=runtime-cancel-load]");
        Assert.Equal("Cancel loading", button.TextContent.Trim());
        Assert.Equal("admin.ai-models.loaded-card.cancel-load", button.GetAttribute("data-ui-id"));
        Assert.Equal("Cancel loading Gemma 3 4B", button.GetAttribute("aria-label"));
        Assert.False(button.HasAttribute("disabled"));
        Assert.Empty(All(cut, "[data-testid=runtime-eject]"));
        button.Click();
        Assert.Equal([loading.Ref], cancelled);

        // Asked for on this page, then reported by the runtime: "Cancelling…", disabled.
        cut.Render(p => p.Add(s => s.Cancelling, new HashSet<string> { loading.Ref }));
        Assert.Equal("Cancelling…", One(cut, "[data-testid=runtime-cancel-load]").TextContent.Trim());
        Assert.True(One(cut, "[data-testid=runtime-cancel-load]").HasAttribute("disabled"));
        cut.Render(p => p.Add(s => s.Cancelling, new HashSet<string>()).Add(s => s.Status, status with { Models = [loading with { LoadCancelling = true }] }));
        Assert.Equal("true", One(cut, "[data-testid=runtime-cancel-load]").GetAttribute("data-cancelling"));

        // Stopped: not loaded, no cancel; without the callback (readers) no cancel either.
        cut.Render(p => p.Add(s => s.Status, status with { Models = [loading with { State = ModelRuntimeStates.NotLoaded, LoadProgress = null }] }));
        Assert.Empty(All(cut, "[data-testid=runtime-cancel-load]"));
        var reader = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, status));
        Assert.Empty(All(reader, "[data-testid=runtime-cancel-load]"));
    }

    [Fact]
    public void The_event_of_a_cancelled_load_names_who_cancelled_it()
    {
        var localizer = context.Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>>();
        var entry = new ModelRuntimeEvent { At = DateTimeOffset.UtcNow, Kind = ModelRuntimeEventKinds.LoadCancelled, Actor = "Admin" };
        Assert.Equal("Loading cancelled by Admin", ModelEventText.Text(localizer, entry));
        Assert.Equal("Loading cancelled", ModelEventText.KindName(localizer, ModelRuntimeEventKinds.LoadCancelled));
        Assert.Equal("warning", ModelEventText.Tone(ModelRuntimeEventKinds.LoadCancelled));
    }

    private static readonly IReadOnlyList<ChatModelOption> Models =
    [
        new() { Ref = "local:qwen3-1.7b", DisplayName = "Qwen3 1.7B", Provider = "local", Available = true },
        new() { Ref = "local:gemma-3-4b", DisplayName = "Gemma 3 4B", Provider = "local", Available = true },
    ];

    [Fact]
    public async Task The_picker_shows_the_amber_dot_with_the_percent_in_the_row_and_on_the_button()
    {
        var states = new Dictionary<string, ModelLoadState>
        {
            ["local:qwen3-1.7b"] = new(ModelRuntimeStates.Loading, 0, 0, 1) { AutoLoad = true, LoadProgress = Progress(42) },
            // Waiting for room: still "not loaded" in the runtime, but its load has started.
            ["local:gemma-3-4b"] = new(ModelRuntimeStates.NotLoaded, 0, 0, 1) { AutoLoad = true, LoadProgress = Progress(0, ModelLoadPhases.Queued, remaining: null) },
        };
        var cut = context.Render<ChatModelPicker>(p => p.Add(c => c.Models, Models).Add(c => c.DefaultModel, "local:qwen3-1.7b").Add(c => c.Value, "")
            .Add(c => c.States, states).Add(c => c.ValueChanged, _ => { }));
        Assert.Equal("loading", One(cut, "[data-testid=chat-model-trigger-dot]").GetAttribute("data-dot"));
        Assert.Equal("42 %", One(cut, "[data-testid=chat-model] [data-testid=chat-model-load-percent]").TextContent.Trim());
        Assert.Contains("Loading… 42 %", One(cut, "[data-testid=chat-model-description]").TextContent, StringComparison.Ordinal);
        await cut.InvokeAsync(() => One(cut, "[data-testid=chat-model]").Click());
        var qwen = One(cut, "[role=option][data-ref='local:qwen3-1.7b']");
        Assert.Equal("42", qwen.QuerySelector("[data-testid=chat-model-load-percent]")!.GetAttribute("data-percent"));
        var gemma = One(cut, "[role=option][data-ref='local:gemma-3-4b']");
        Assert.Equal("loading", gemma.QuerySelector("[data-testid=chat-model-dot]")!.GetAttribute("data-dot"));
        Assert.Equal("0 %", gemma.QuerySelector("[data-testid=chat-model-load-percent]")!.TextContent.Trim());
        Assert.Contains("Waiting to load", gemma.QuerySelector("[data-testid=chat-model-detail]")!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_live_progress_from_the_answer_updates_the_picker_states_and_a_finished_load_clears_it()
    {
        IReadOnlyDictionary<string, ModelLoadState> states = new Dictionary<string, ModelLoadState>
        {
            ["local:qwen3-1.7b"] = new(ModelRuntimeStates.NotLoaded, 0, 0, 1) { AutoLoad = true },
        };
        var loading = ModelPickerInfo.WithProgress(states, Models, "local:qwen3-1.7b", Progress(55))!;
        Assert.Equal((ModelRuntimeStates.Loading, 55), (loading["local:qwen3-1.7b"].State, loading["local:qwen3-1.7b"].LoadProgress!.Percent));
        var ready = ModelPickerInfo.WithProgress(loading, Models, "local:qwen3-1.7b", ModelLoadProgress.Done(Progress(99), 3))!;
        Assert.Null(ready["local:qwen3-1.7b"].LoadProgress);
        // Unknown models are left alone.
        Assert.Same(states, ModelPickerInfo.WithProgress(states, Models, "local:other", Progress(5)));
        // Before the page's first refresh: the options' own states are the base.
        var options = Models.Select(m => m with { Load = new ModelLoadState(ModelRuntimeStates.NotLoaded, 0, 0, 1) { AutoLoad = true } }).ToList();
        var first = ModelPickerInfo.WithProgress(null, options, "local:gemma-3-4b", Progress(12))!;
        Assert.Equal((12, ModelRuntimeStates.NotLoaded), (first["local:gemma-3-4b"].LoadProgress!.Percent, first["local:qwen3-1.7b"].State));
        Assert.Null(ModelPickerInfo.WithProgress(null, Models, "local:gemma-3-4b", Progress(12)));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
