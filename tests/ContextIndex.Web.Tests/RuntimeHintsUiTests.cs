// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Web.Components.Shared.Chat;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The runtime hints and their links: one chat slot per model (with the memory cost of one more and the link to the exact field: the model's own
/// value or the default), energy saving off (what it does) and on (the current rule, "Edit"), the effective rule per model, the chat's queue
/// hint for administrators and other users, and the release notes as an answer's origin.
/// </summary>
public sealed class RuntimeHintsUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 14, 0, 0, TimeSpan.Zero);

    public RuntimeHintsUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private static ModelRuntimeStatus Model(string reference, int parallel = 1) => new()
    {
        Ref = reference, DisplayName = reference.Split(':')[1], Provider = "local", Resident = true, State = ModelRuntimeStates.Ready, MaxParallel = parallel,
        LoadedAt = Now.AddMinutes(-12), LastUsedAt = Now.AddMinutes(-3), IdleUnloadMinutes = 30, Memory = new ModelMemoryEstimate(3L << 30, 0, 600L << 20, parallel),
        Placement = new ModelPlacement { ContextLength = 8192, Slots = parallel },
    };

    private static ChatRuntimeStatus Status(bool energy, params ModelRuntimeStatus[] models) => new()
    {
        GeneratedAt = Now, TimeZoneId = "UTC", TimeZoneName = "UTC", MaxConcurrent = 4, MaxQueue = 8, MaxLoadedModels = 2, MemoryTotalBytes = 32L << 30,
        MemoryBudgetBytes = 24L << 30, AutoLoad = true, EnergySaving = energy, IdleUnloadMinutes = 30,
        Schedules = energy ? ["Nightly (20:00–06:00)"] : [], Models = models,
    };

    private static AngleSharp.Dom.IElement Card(IRenderedComponent<ModelRuntimePanel> cut, string model) =>
        All(cut, "[data-testid=runtime-model]").Single(c => c.GetAttribute("data-model") == model);

    [Fact]
    public void A_model_with_one_chat_slot_explains_the_queue_and_links_to_the_field_that_sets_it()
    {
        var single = Model("local:qwen3-4b");
        var own = Model("local:gemma-3-4b") with { OwnParallelChats = true };
        var two = Model("local:phi-4", parallel: 2);
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(true, single, own, two)));

        var hint = Card(cut, "local:qwen3-4b").QuerySelector("[data-testid=runtime-one-slot]")!;
        Assert.Contains("Only 1 chat at a time: further requests from you or other users wait in the queue.", hint.TextContent, StringComparison.Ordinal);
        Assert.Contains("one more parallel chat needs about 600.0 MB more memory", hint.TextContent, StringComparison.Ordinal);
        var link = hint.QuerySelector("[data-testid=runtime-one-slot-link]")!;
        Assert.Equal("Increase parallel chats", link.TextContent.Trim());
        // The default for all models (an in-page fragment: it works with <base href="/">).
        Assert.Equal("#ai-rt-default-parallel-input", link.GetAttribute("href"));
        // A model with its own value links to its own field.
        Assert.Equal("#ai-rt-model-parallel-local-gemma-3-4b",
            Card(cut, "local:gemma-3-4b").QuerySelector("[data-testid=runtime-one-slot-link]")!.GetAttribute("href"));
        // Two slots: no hint.
        Assert.Null(Card(cut, "local:phi-4").QuerySelector("[data-testid=runtime-one-slot]"));

        // A model that is not in the settings list links to the default; from another page the links open the settings page.
        cut.Render(p => p.Add(s => s.ConfigurableModels, ["local:qwen3-4b"]).Add(s => s.SettingsOnPage, false));
        Assert.Equal("/admin/ai-models#ai-rt-default-parallel-input",
            Card(cut, "local:gemma-3-4b").QuerySelector("[data-testid=runtime-one-slot-link]")!.GetAttribute("href"));
    }

    [Fact]
    public void Energy_saving_off_explains_what_it_does_and_on_shows_the_current_rule_with_edit()
    {
        var off = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(false)));
        var hint = One(off, "[data-testid=runtime-energy-hint]");
        Assert.Contains("Energy saving unloads models that nobody used for a while to free memory and power; they load again automatically when needed.",
            hint.TextContent, StringComparison.Ordinal);
        var settings = One(off, "[data-testid=runtime-energy-link]");
        Assert.Equal("Energy-saving settings", settings.TextContent.Trim());
        Assert.Equal("#ai-rt-energy-input", settings.GetAttribute("href"));

        var on = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(true)));
        Assert.Equal("On: idle models unload after 30 min; Nightly (20:00–06:00)", One(on, "[data-testid=runtime-energy-rule]").TextContent.Trim());
        var edit = One(on, "[data-testid=runtime-energy-link]");
        Assert.Equal("Edit", edit.TextContent.Trim());
        Assert.Equal("#ai-rt-energy-input", edit.GetAttribute("href"));
        Assert.Empty(All(on, "[data-testid=runtime-energy-hint]"));
    }

    [Fact]
    public void Each_model_shows_its_effective_energy_rule_with_a_link_to_its_own_setting()
    {
        var inherits = Model("local:a");
        var ownTimeout = Model("local:b") with { OwnIdleUnload = true, IdleUnloadMinutes = 10 };
        var never = Model("local:c") with { NeverUnload = true, IdleUnloadMinutes = null };
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(true, inherits, ownTimeout, never)));
        string Rule(string model) => Card(cut, model).QuerySelector("[data-testid=runtime-energy-model-rule]")!.TextContent.Trim();
        string Link(string model) => Card(cut, model).QuerySelector("[data-testid=runtime-energy-model-link]")!.GetAttribute("href")!;
        Assert.Equal("Inherits the default: unloads after 30 min idle and in the schedules", Rule("local:a"));
        Assert.Equal("#ai-rt-model-idle-local-a", Link("local:a"));
        Assert.Equal("Own timeout: unloads after 10 min idle", Rule("local:b"));
        Assert.Equal("#ai-rt-model-idle-local-b", Link("local:b"));
        // "Never unload" disables the idle field: the link goes to the checkbox.
        Assert.Equal("Never unloaded (own setting)", Rule("local:c"));
        Assert.Equal("#ai-rt-model-never-local-c", Link("local:c"));
        Assert.Equal("Change energy saving for a", Card(cut, "local:a").QuerySelector("[data-testid=runtime-energy-model-link]")!.GetAttribute("aria-label"));

        var off = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(false, Model("local:a") with { IdleUnloadMinutes = null })));
        Assert.Equal("Inherits the default: energy saving is off, the model stays loaded",
            One(off, "[data-testid=runtime-energy-model-rule]").TextContent.Trim());
    }

    [Fact]
    public void The_settings_fields_carry_the_ids_the_hints_link_to()
    {
        var settings = new ChatSettings { DefaultModel = "local:qwen3-4b", Runtime = new ChatRuntimeSettings { EnergySaving = true } };
        var cut = context.Render<RuntimeSettingsFields>(p => p.Add(s => s.Settings, settings).Add(s => s.Models, [("local:qwen3-4b", "Qwen3 4B")])
            .Add(s => s.EditingModel, "local:qwen3-4b"));
        Assert.Equal("number", One(cut, "#" + RuntimeSettingAnchors.DefaultParallel).GetAttribute("type"));
        Assert.Equal("checkbox", One(cut, "#" + RuntimeSettingAnchors.EnergySwitch).GetAttribute("type"));
        Assert.Equal("number", One(cut, "#" + RuntimeSettingAnchors.IdleMinutes).GetAttribute("type"));
        Assert.Equal("number", One(cut, "#" + RuntimeSettingAnchors.ModelParallel("local:qwen3-4b")).GetAttribute("type"));
        Assert.Equal("number", One(cut, "#" + RuntimeSettingAnchors.ModelIdle("local:qwen3-4b")).GetAttribute("type"));
        Assert.Equal("checkbox", One(cut, "#" + RuntimeSettingAnchors.ModelNever("local:qwen3-4b")).GetAttribute("type"));
        // Every field label still points at its input.
        Assert.NotNull(One(cut, $"label[for='{RuntimeSettingAnchors.DefaultParallel}']"));
    }

    [Fact]
    public void The_chat_queue_hint_tells_administrators_where_to_increase_and_other_users_whom_to_ask()
    {
        var admin = context.Render<ChatQueueHint>(p => p.Add(s => s.Model, "local:qwen3-4b").Add(s => s.ParallelChats, 1).Add(s => s.IsAdministrator, true));
        Assert.Equal("This model answers one chat at a time.", One(admin, "[data-testid=chat-queue-one]").TextContent.Trim());
        var link = One(admin, "[data-testid=chat-queue-increase]");
        Assert.Equal("Increase parallel chats", link.TextContent.Trim());
        Assert.Equal("/admin/ai-models#ai-rt-default-parallel-input", link.GetAttribute("href"));
        Assert.Empty(All(admin, "[data-testid=chat-queue-ask-admin]"));

        var own = context.Render<ChatQueueHint>(p => p.Add(s => s.Model, "local:qwen3-4b").Add(s => s.ParallelChats, 3).Add(s => s.OwnParallelChats, true).Add(s => s.IsAdministrator, true));
        Assert.Empty(All(own, "[data-testid=chat-queue-one]"));
        Assert.Equal("/admin/ai-models#ai-rt-model-parallel-local-qwen3-4b", One(own, "[data-testid=chat-queue-increase]").GetAttribute("href"));

        var user = context.Render<ChatQueueHint>(p => p.Add(s => s.Model, "local:qwen3-4b").Add(s => s.ParallelChats, 1));
        Assert.Equal("Ask your administrator to allow more parallel chats.", One(user, "[data-testid=chat-queue-ask-admin]").TextContent.Trim());
        Assert.Empty(All(user, "[data-testid=chat-queue-increase]"));

        // The server's limit of all generations is the reason: more parallel chats for this model would not help.
        var server = context.Render<ChatQueueHint>(p => p.Add(s => s.Model, "local:qwen3-4b").Add(s => s.ParallelChats, 2).Add(s => s.ServerLimit, true).Add(s => s.IsAdministrator, true));
        Assert.Empty(All(server, "[data-testid=chat-queue-increase]"));
    }

    [Fact]
    public void The_hints_are_translated()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        var de = context.Render<ChatQueueHint>(p => p.Add(s => s.Model, "local:qwen3-4b").Add(s => s.ParallelChats, 1));
        Assert.Equal("Dieses Modell beantwortet jeweils nur einen Chat.", One(de, "[data-testid=chat-queue-one]").TextContent.Trim());
        Assert.DoesNotContain("ß", de.Markup, StringComparison.Ordinal);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var ar = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, Status(false, Model("local:qwen3-4b"))));
        Assert.Equal("زيادة المحادثات المتوازية", One(ar, "[data-testid=runtime-one-slot-link]").TextContent.Trim());
        Assert.Equal("إعدادات توفير الطاقة", One(ar, "[data-testid=runtime-energy-link]").TextContent.Trim());
    }

    [Fact]
    public void The_streaming_answer_shows_the_queue_detail_under_its_phase()
    {
        var message = new ChatMessageView { Id = 0, Role = ChatRoles.Assistant, Content = "", Status = "streaming" };
        var cut = context.Render<ChatAnswer>(p => p.Add(a => a.Message, message).Add(a => a.Streaming, true)
            .Add(a => a.StreamingPhase, "Waiting for a free chat slot on Qwen3 4B (position 2)")
            .Add(a => a.StreamingDetail, (Microsoft.AspNetCore.Components.RenderFragment)(b =>
            {
                b.OpenComponent<ChatQueueHint>(0);
                b.AddAttribute(1, nameof(ChatQueueHint.Model), "local:qwen3-4b");
                b.AddAttribute(2, nameof(ChatQueueHint.ParallelChats), 1);
                b.CloseComponent();
            })));
        Assert.Equal("Waiting for a free chat slot on Qwen3 4B (position 2)", One(cut, "[data-testid=chat-phase]").TextContent.Trim());
        Assert.Contains("This model answers one chat at a time.", One(cut, "[data-testid=chat-queue-hint]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void An_answer_from_the_release_notes_is_attributed_to_the_release_notes()
    {
        var notes = new ChatProjectData { Id = "D1", Tool = ChatTools.ReleaseNotes, Subject = "0.9.0", Text = "## 0.9.0: Highlights\n- GPU support", ResultCount = 1 };
        var message = new ChatMessageView
        {
            Id = 5, Role = ChatRoles.Assistant, Content = "Version 0.9.0 brings GPU support [D1].", Status = ChatMessageStatus.Complete, ProjectData = [notes],
        };
        var cut = context.Render<ChatAnswer>(p => p.Add(a => a.Message, message));
        Assert.Equal("Release notes", One(cut, "[data-testid=chat-origin-data]").TextContent.Trim());
        Assert.Equal("Looked up the release notes: 0.9.0", One(cut, "[data-testid=chat-tool-call]").TextContent.Trim());
        var sources = context.Render<ChatSources>(p => p.Add(s => s.Message, message));
        Assert.Contains("Release notes (1)", One(sources, "[data-testid=chat-source-group-data]").TextContent, StringComparison.Ordinal);
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
