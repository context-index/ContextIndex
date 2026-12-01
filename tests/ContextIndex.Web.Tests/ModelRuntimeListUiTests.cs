// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Web.Components.Shared.Chat;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The per-model runtime settings for hundreds of models (one compact row per model with a summary, search, the Customized / Loaded / All
/// filter, pagination, the editor in a dialog with Cancel and Save), the model card's links that open that editor, the card's single banner
/// for a model that does not run where it is pinned, and the hints that suggest "Unload idle models to make room" when there was no room.
/// </summary>
public sealed class ModelRuntimeListUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private static readonly DateTimeOffset Now = new(2026, 11, 22, 10, 0, 0, TimeSpan.Zero);

    private static readonly GpuDevice Rtx = new()
    {
        Index = 0, Name = "NVIDIA GeForce RTX 5080 Laptop GPU", Kind = GpuDeviceKind.Discrete, MemoryBytes = 16L << 30, FreeMemoryBytes = 15L << 30, ApiVersion = "1.4.325",
        VendorId = 0x10DE, Uuid = "8f3a0c1e5b7d4e2f9a6b3c8d1e0f2a4b",
    };

    public ModelRuntimeListUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    /// <summary>222 installed models; model 7 has three chats on the RTX 5080 and a 10-minute idle timeout, model 150 never unloads.</summary>
    private static IReadOnlyList<(string Ref, string Label)> Many { get; } =
        Enumerable.Range(1, 222).Select(i => ($"local:model-{i:000}", $"Model {i:000}")).ToList();

    private static ChatSettings Customized => new()
    {
        Runtime = new ChatRuntimeSettings
        {
            Models = new Dictionary<string, ModelRuntimeOverride>(StringComparer.Ordinal)
            {
                ["local:model-007"] = new() { MaxParallelChats = 3, Device = ModelDevicePins.Gpu(Rtx), DeviceName = Rtx.Name, IdleUnloadMinutes = 10 },
                ["local:model-150"] = new() { NeverUnload = true },
            },
        },
    };

    private IRenderedComponent<RuntimeSettingsFields> List(ChatSettings settings, Action<ChatSettings>? changed = null, Func<Task<bool>>? save = null,
        IReadOnlyCollection<string>? loaded = null) =>
        context.Render<RuntimeSettingsFields>(p =>
        {
            p.Add(s => s.Settings, settings).Add(s => s.SettingsChanged, v => changed?.Invoke(v)).Add(s => s.Models, Many).Add(s => s.Devices, [Rtx])
                .Add(s => s.LoadedModels, loaded ?? ["local:model-042"]).Add(s => s.Estimate, (_, slots) => new ModelMemoryEstimate(3L << 30, 0, 600L << 20, slots));
            if (save is not null) p.Add(s => s.OnSave, save);
        });

    private static IReadOnlyList<string> Rows(IRenderedComponent<RuntimeSettingsFields> cut) =>
        All(cut, "[data-testid=ai-rt-model] td[data-model]").Select(r => r.GetAttribute("data-model")!).ToList();

    [Fact]
    public void Hundreds_of_models_are_a_compact_list_that_starts_with_the_customized_ones_and_is_searchable_filterable_and_paged()
    {
        var cut = List(Customized);
        // Many models with some customized: the list starts with the customized ones, each in one row with the summary of its own settings.
        Assert.Equal(["local:model-007", "local:model-150"], Rows(cut));
        Assert.Equal("2 of 222 models", One(cut, "[data-testid=ai-rt-model-count]").TextContent.Trim());
        Assert.Equal(["3 chats · RTX 5080 · 10 min", "never unloaded"], All(cut, "[data-testid=ai-rt-model-summary]").Select(s => s.TextContent.Trim()));
        Assert.Equal("true", One(cut, "[data-testid=ai-rt-model-filter] [aria-checked=true]").GetAttribute("aria-checked"));
        Assert.Equal("Customized", One(cut, "[data-testid=ai-rt-model-filter] [aria-checked=true]").TextContent.Trim());
        // No editor and no fields of 222 models on the page.
        Assert.Empty(All(cut, "[data-testid=ai-rt-model-editor]"));
        Assert.Empty(All(cut, "[data-testid=ai-rt-model-parallel]"));

        // All: ten rows per page, with a pager.
        All(cut, "[data-testid=ai-rt-model-filter] button").Single(b => b.TextContent.Trim() == "All").Click();
        Assert.Equal(10, Rows(cut).Count);
        Assert.Equal("222 of 222 models", One(cut, "[data-testid=ai-rt-model-count]").TextContent.Trim());
        Assert.NotEmpty(All(cut, ".ci-table-pager"));
        Assert.Equal("Defaults", All(cut, "[data-testid=ai-rt-model-summary]")[0].TextContent.Trim());

        // Search by name or reference.
        One(cut, "[data-testid=ai-rt-model-search]").Input("model 14");
        Assert.Equal(Enumerable.Range(140, 10).Select(i => $"local:model-{i}"), Rows(cut));
        One(cut, "[data-testid=ai-rt-model-search]").Input("model-199");
        Assert.Equal(["local:model-199"], Rows(cut));
        One(cut, "[data-testid=ai-rt-model-search]").Input("no such model");
        Assert.Equal("No model matches.", One(cut, "[data-testid=ai-rt-model-empty]").TextContent.Trim());

        // Loaded: the models in memory now.
        One(cut, "[data-testid=ai-rt-model-search]").Input("");
        All(cut, "[data-testid=ai-rt-model-filter] button").Single(b => b.TextContent.Trim() == "Loaded").Click();
        Assert.Equal(["local:model-042"], Rows(cut));

        // A few models, or none customized: all of them.
        Assert.Equal(10, Rows(List(new ChatSettings())).Count);
        Assert.Equal(222, Many.Count);
    }

    [Fact]
    public void Edit_opens_the_models_editor_in_a_dialog_cancel_restores_it_and_save_saves_the_settings()
    {
        var settings = Customized;
        var saves = 0;
        var result = false;
        var cut = List(settings, v => settings = v, () => { saves++; return Task.FromResult(result); });
        One(cut, "[data-testid=ai-rt-model-edit][data-model='local:model-007']").Click();
        var editor = One(cut, "[data-testid=ai-rt-model-dialog] [data-testid=ai-rt-model-editor]");
        Assert.Equal("local:model-007", editor.GetAttribute("data-model"));
        Assert.Contains("Settings for Model 007", One(cut, "[data-testid=ai-rt-model-dialog]").TextContent, StringComparison.Ordinal);
        Assert.Equal("3", One(cut, "#" + RuntimeSettingAnchors.ModelParallel("local:model-007")).GetAttribute("value"));

        // A change edits the draft; Cancel puts the model's own settings back as they were.
        One(cut, "[data-testid=ai-rt-model-parallel]").Change("5");
        Assert.Equal(5, settings.Runtime.For("local:model-007").MaxParallelChats);
        cut.Render(p => p.Add(s => s.Settings, settings));
        One(cut, "[data-testid=ai-rt-model-cancel]").Click();
        Assert.Equal(3, settings.Runtime.For("local:model-007").MaxParallelChats);
        Assert.Empty(All(cut, "[data-testid=ai-rt-model-editor]"));

        // Save: the page saves; the editor stays open while saving fails (validation errors are shown in it) and closes once saved.
        One(cut, "[data-testid=ai-rt-model-edit][data-model='local:model-150']").Click();
        One(cut, "[data-testid=ai-rt-model-never]").Change(false);
        cut.Render(p => p.Add(s => s.Settings, settings));
        One(cut, "[data-testid=ai-rt-model-save]").Click();
        Assert.Equal(1, saves);
        Assert.NotEmpty(All(cut, "[data-testid=ai-rt-model-editor]"));
        result = true;
        One(cut, "[data-testid=ai-rt-model-save]").Click();
        Assert.Equal(2, saves);
        Assert.Empty(All(cut, "[data-testid=ai-rt-model-editor]"));
        Assert.False(settings.Runtime.Models.ContainsKey("local:model-150"));
    }

    [Fact]
    public void The_page_opens_the_editor_with_the_linked_field_focused()
    {
        var cut = context.Render<RuntimeSettingsFields>(p => p.Add(s => s.Settings, Customized).Add(s => s.Models, Many)
            .Add(s => s.EditingModel, "local:model-007").Add(s => s.FocusField, RuntimeSettingAnchors.ModelIdle("local:model-007")));
        Assert.Equal("true", One(cut, "#" + RuntimeSettingAnchors.ModelIdle("local:model-007")).GetAttribute("data-dialog-initial"));
        Assert.Null(One(cut, "#" + RuntimeSettingAnchors.ModelParallel("local:model-007")).GetAttribute("data-dialog-initial"));
        // Links from other pages name the field: the page finds the model it belongs to.
        Assert.Equal("local:model-007", RuntimeSettingAnchors.ModelOf(RuntimeSettingAnchors.ModelDevice("local:model-007"), Many.Select(m => m.Ref)));
        Assert.Null(RuntimeSettingAnchors.ModelOf(RuntimeSettingAnchors.EnergySwitch, Many.Select(m => m.Ref)));
    }

    private static ModelRuntimeStatus Card(ModelPlacement placement, string? pin = null, string? pinName = null, DevicePinNotice? notice = null) => new()
    {
        Ref = "local:qwen3-4b", DisplayName = "Qwen3 4B", Provider = "local", Resident = true, State = ModelRuntimeStates.Ready, MaxParallel = 1, LoadedAt = Now.AddMinutes(-5),
        Placement = placement, DevicePin = pin, DevicePinName = pinName, PinNotice = notice,
        Instances = [new ModelInstanceStatus { Id = "0", State = ModelRuntimeStates.Ready, MaxParallel = 1, Placement = placement }],
    };

    private static ChatRuntimeStatus Status(ModelRuntimeStatus model, bool makeRoom = true) => new()
    {
        GeneratedAt = Now, TimeZoneId = "UTC", TimeZoneName = "UTC", MaxConcurrent = 4, MaxQueue = 8, LoadedModels = 1, MaxLoadedModels = 2, MemoryTotalBytes = 32L << 30,
        MemoryBudgetBytes = 24L << 30, AutoLoad = true, UnloadIdleForRoom = makeRoom, Models = [model],
    };

    [Fact]
    public void A_model_that_does_not_run_where_it_is_pinned_says_it_once_in_one_banner_and_the_rows_show_only_the_device()
    {
        // The owner's case: pinned to the RTX 5080, but the process runs the CPU build.
        var cpu = new ModelPlacement { Backend = GpuBackends.Cpu, Reason = GpuFallbackReasons.RestartRequired, ContextLength = 8192 };
        var model = Card(cpu, ModelDevicePins.Gpu(Rtx), Rtx.Name,
            new DevicePinNotice(GpuFallbackReasons.RestartRequired, Rtx.Name, Rtx.StableId, "The pinned GPU cannot be used: this process runs the CPU build."));
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(model))
            .Add<ModelDeviceSelect, ModelRuntimeStatus>(s => s.DeviceEditor, m => c => c.Add(x => x.Model, m.Ref).Add(x => x.Device, m.DevicePin)
                .Add(x => x.DeviceName, m.DevicePinName).Add(x => x.Settings, new ChatSettings()).Add(x => x.Devices, [Rtx]).Add(x => x.Status, m).Add(x => x.ShowMismatch, false)));
        var banner = One(cut, "[data-testid=runtime-pin-fallback]");
        Assert.Equal(GpuFallbackReasons.RestartRequired, banner.GetAttribute("data-reason"));
        Assert.Equal("Pinned to RTX 5080, running on CPU", One(cut, "[data-testid=runtime-pin-title]").TextContent.Trim());
        // A restart is what helps: the banner says so plainly.
        Assert.Contains("Restart ContextIndex to use the GPU.", One(cut, "[data-testid=runtime-pin-reason]").TextContent, StringComparison.Ordinal);
        Assert.NotNull(banner.QuerySelector("[data-testid=runtime-pin-link]"));

        // Said once: not under the device selector, not on the device row, not on the instance row.
        Assert.Empty(All(cut, "[data-testid=model-device-mismatch]"));
        var text = One(cut, "[data-testid=runtime-model]").TextContent;
        Assert.Equal(1, text.Split("Restart ContextIndex", StringSplitOptions.None).Length - 1);
        Assert.Equal("CPU", One(cut, "[data-testid=runtime-device]").TextContent.Trim());
        Assert.Equal("CPU", One(cut, "[data-testid=runtime-instance-device]").TextContent.Trim());
        // The rows carry the reason as a warning icon's tooltip and accessible name.
        var icon = One(cut, "[data-testid=runtime-device-warning]");
        Assert.Equal((GpuFallbackReasons.RestartRequired, "img"), (icon.GetAttribute("data-reason"), icon.GetAttribute("role")));
        Assert.Contains("Restart ContextIndex", icon.GetAttribute("title"), StringComparison.Ordinal);
        Assert.Equal(icon.GetAttribute("title"), icon.GetAttribute("aria-label"));
        Assert.NotNull(One(cut, "[data-testid=runtime-instance-warning]"));

        // Where it is pinned: no banner, no icon.
        var there = Card(new ModelPlacement { Backend = GpuBackends.Vulkan, DeviceName = Rtx.Name, DeviceId = Rtx.StableId, Pinned = true, LayersOffloaded = 37, TotalLayers = 37 },
            ModelDevicePins.Gpu(Rtx), Rtx.Name);
        var fine = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(there)));
        Assert.Empty(All(fine, "[data-testid=runtime-pin-fallback]"));
        Assert.Empty(All(fine, "[data-testid=runtime-device-warning]"));
    }

    [Fact]
    public void The_cards_links_to_a_models_own_settings_open_its_editor_on_the_page()
    {
        var model = Card(new ModelPlacement { Backend = GpuBackends.Cpu, Reason = GpuFallbackReasons.NoMemory, ContextLength = 8192 }, ModelDevicePins.Gpu(Rtx), Rtx.Name)
            with { IdleUnloadMinutes = 30 };
        (string Model, string Field)? opened = null;
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(model)).Add(s => s.OnEditModel, r => opened = r));
        // "Change for this model": a button that opens the editor with the idle timeout focused.
        var energy = One(cut, "[data-testid=runtime-energy-model-link]");
        Assert.Equal("BUTTON", energy.TagName);
        Assert.Equal("Change energy saving for Qwen3 4B", energy.GetAttribute("aria-label"));
        energy.Click();
        Assert.Equal(("local:qwen3-4b", RuntimeSettingAnchors.ModelIdle("local:qwen3-4b")), opened);
        One(cut, "[data-testid=runtime-pin-link]").Click();
        Assert.Equal(("local:qwen3-4b", RuntimeSettingAnchors.ModelDevice("local:qwen3-4b")), opened);
        // The settings for all models stay links (the energy switch).
        Assert.Equal("A", One(cut, "[data-testid=runtime-energy-link]").TagName);
    }

    [Fact]
    public void Without_room_and_with_making_room_off_the_card_and_the_chat_suggest_the_setting_with_a_link()
    {
        var refused = new ModelRuntimeEvent { At = Now, Kind = ModelRuntimeEventKinds.Refused, Reason = ModelRuntimeEventKinds.NoMemoryReason, Detail = "There is not enough memory" };
        var model = Card(new ModelPlacement()) with { State = ModelRuntimeStates.NotLoaded, Placement = null, Instances = [], Events = [refused] };
        var off = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(model, makeRoom: false)));
        var hint = One(off, "[data-testid=runtime-make-room-hint]");
        Assert.Contains("There was no room for this model", hint.TextContent, StringComparison.Ordinal);
        Assert.Equal(RuntimeSettingAnchors.InPage(RuntimeSettingAnchors.MakeRoom), One(off, "[data-testid=runtime-make-room-link]").GetAttribute("href"));
        // On: nothing to suggest; refused because automatic loading is off: neither.
        Assert.Empty(All(context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(model, makeRoom: true))), "[data-testid=runtime-make-room-hint]"));
        var notLoaded = model with { Events = [refused with { Reason = "not loaded, automatic loading is off" }] };
        Assert.Empty(All(context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(notLoaded, makeRoom: false))), "[data-testid=runtime-make-room-hint]"));

        // The chat's issue: administrators get the link to the setting.
        var issue = context.Render<ChatModelIssue>(p => p.Add(s => s.Code, "model-no-room").Add(s => s.IsAdministrator, true).Add(s => s.MakeRoomOff, true));
        Assert.Equal("/admin/ai-models#" + RuntimeSettingAnchors.MakeRoom, One(issue, "[data-testid=chat-issue-make-room-link]").GetAttribute("href"));
        Assert.Empty(All(context.Render<ChatModelIssue>(p => p.Add(s => s.Code, "model-no-room").Add(s => s.MakeRoomOff, true)), "[data-testid=chat-issue-make-room]"));
        Assert.Empty(All(context.Render<ChatModelIssue>(p => p.Add(s => s.Code, "model-no-room").Add(s => s.IsAdministrator, true)), "[data-testid=chat-issue-make-room]"));

        // The setting itself: off by default, explained, with the anchor the links go to.
        var fields = context.Render<RuntimeSettingsFields>(p => p.Add(s => s.Settings, new ChatSettings()));
        var input = One(fields, "#" + RuntimeSettingAnchors.MakeRoom);
        Assert.False(input.HasAttribute("checked"));
        Assert.Contains("when you switch between more models than fit in memory", fields.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void The_card_shows_the_latest_few_events_and_links_to_the_full_list_of_the_model()
    {
        var events = Enumerable.Range(0, 8).Select(i => new ModelRuntimeEvent
        {
            At = Now.AddMinutes(-i), Kind = i % 2 == 0 ? ModelRuntimeEventKinds.UnloadedIdle : ModelRuntimeEventKinds.AutoLoaded, Minutes = 30,
        }).ToList();
        var model = Card(new ModelPlacement { Backend = GpuBackends.Cpu, ContextLength = 8192 }) with { Events = events };
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(model)).Add(s => s.ShowAllEvents, true));
        Assert.Equal(ModelEventText.CardEvents, All(cut, "[data-testid=runtime-event]").Count);
        Assert.Equal("Recent events (5)", One(cut, "[data-testid=runtime-events] summary").TextContent.Trim());
        Assert.Equal("Unloaded after 30 min without use (energy saving)", All(cut, "[data-testid=runtime-event] .ci-rt-event-text")[0].TextContent.Trim());
        var link = One(cut, "[data-testid=runtime-all-events]");
        Assert.Equal("/admin/ai-models/events?model=local%3Aqwen3-4b", link.GetAttribute("href"));
        Assert.Equal("All events of this model", link.TextContent.Trim());
        // Without the page (readers' views): no link.
        Assert.Empty(All(context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(model))), "[data-testid=runtime-all-events]"));
        // The kinds have names for the filter of the full list.
        Assert.All(ModelRuntimeEventKinds.All, kind => Assert.NotEqual(kind, ModelEventText.KindName(context.Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>>(), kind)));
    }

    /// <summary>An embedding model released from the GPU before the chat model loaded is named in the chat model's events.</summary>
    [Fact]
    public void A_released_embedding_model_is_named_in_the_chat_models_events()
    {
        var localizer = context.Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>>();
        var entry = new ModelRuntimeEvent { At = DateTimeOffset.UtcNow, Kind = ModelRuntimeEventKinds.GpuShared, ForModel = "multilingual-e5-small-fp16" };
        Assert.Equal("Freed the GPU: the idle embedding model multilingual-e5-small-fp16 was unloaded", ModelEventText.Text(localizer, entry));
        Assert.Equal("Embedding model freed the GPU", ModelEventText.KindName(localizer, ModelRuntimeEventKinds.GpuShared));
        Assert.Equal("neutral", ModelEventText.Tone(ModelRuntimeEventKinds.GpuShared));
    }
}
