// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using AngleSharp.Dom;
using ContextIndex.Core.Usage;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Web.Components.Shared.Chat;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// "Reads images": the badge of the AI models page (with the source in its tooltip, "Projector missing" for a catalog vision model without
/// its projector, nothing when unknown), the image icon of the chat's model picker and its "Reads images" filter (offered only when a model
/// accepts images; the selected model stays on the button; the empty list says so; the usage meters), in English and right-to-left Arabic.
/// </summary>
public sealed class ModelVisionUiTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TestHost.Wait;
    private readonly BunitContext context = TestHost.Create();
    private readonly FeatureUsageCounters counters = new();

    public ModelVisionUiTests()
    {
        Culture("en");
        context.Services.AddSingleton(counters);
    }

    private static void Culture(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(code);
    }

    private const string Qwen = "local:qwen3-4b";
    private const string Gemma = "local:gemma-3-4b";
    private const string Llava = "ollama:llava:7b";

    private static readonly IReadOnlyList<ChatModelOption> Models =
    [
        new() { Ref = Qwen, DisplayName = "Qwen3 4B", Provider = "local", Available = true, Reasoning = true, ReasoningSwitch = true, Tools = true, Vision = false, VisionSource = VisionSources.Projector },
        new() { Ref = Gemma, DisplayName = "Gemma 3 4B", Provider = "local", Available = true, Vision = true, VisionSource = VisionSources.Projector },
        new() { Ref = Llava, DisplayName = "LLaVA 7B", Provider = "ollama", Available = true, Vision = true, VisionSource = VisionSources.Ollama },
    ];

    private static Dictionary<string, ModelLoadState> States => new()
    {
        [Qwen] = new(ModelRuntimeStates.Ready, 0, 0, 2) { AutoLoad = true, ServerMaxConcurrent = 8 },
        [Gemma] = new(ModelRuntimeStates.NotLoaded, 0, 0, 1) { AutoLoad = true, ServerMaxConcurrent = 8 },
        [Llava] = new(ModelRuntimeStates.External, 0, 0, 1) { ServerMaxConcurrent = 8 },
    };

    private IRenderedComponent<ChatModelPicker> Picker(IReadOnlyList<ChatModelOption>? models = null, string value = "", Action<string>? changed = null) =>
        context.Render<ChatModelPicker>(p => p
            .Add(c => c.Models, models ?? Models)
            .Add(c => c.DefaultModel, Qwen)
            .Add(c => c.Value, value)
            .Add(c => c.States, States)
            .Add(c => c.ValueChanged, changed ?? (_ => { })));

    private static void Do(IRenderedComponent<ChatModelPicker> cut, Action action) => cut.InvokeAsync(action).Wait(Wait);

    private static void Open(IRenderedComponent<ChatModelPicker> cut) => Do(cut, () => One(cut, "[data-testid=chat-model]").Click());

    private static IReadOnlyList<string?> Refs(IRenderedComponent<ChatModelPicker> cut) => All(cut, "[role=option]").Select(o => o.GetAttribute("data-ref")).ToList();

    // ------------------------------------------------------------------ badges (AI models page)

    [Theory]
    [InlineData(VisionSources.Projector, "Accepts images: its multimodal projector file (mmproj) is next to the model file.")]
    [InlineData(VisionSources.Catalog, "Accepts images according to the model catalog, once its multimodal projector file (mmproj) is next to the model file.")]
    [InlineData(VisionSources.HuggingFace, "Accepts images according to Hugging Face (pipeline tag, model configuration or a projector file in the repository).")]
    [InlineData(VisionSources.Ollama, "Accepts images according to Ollama (the model’s capabilities).")]
    [InlineData(VisionSources.Endpoint, "Accepts images according to the endpoint’s model information.")]
    public void The_badge_names_its_source_in_the_tooltip_and_for_screen_readers(string source, string hint)
    {
        var cut = context.Render<ModelCapabilityBadges>(p => p.Add(c => c.Vision, true).Add(c => c.VisionSource, source).Add(c => c.ModelKey, "gemma"));
        var badge = One(cut, "[data-capability=vision]");
        Assert.Equal(hint, badge.GetAttribute("title"));
        Assert.Equal(source, badge.GetAttribute("data-vision-source"));
        Assert.Equal("admin.ai-models.capabilities.vision", badge.GetAttribute("data-ui-id"));
        Assert.Equal("gemma", badge.GetAttribute("data-ui-key"));
        Assert.Contains("Reads images", badge.TextContent, StringComparison.Ordinal);
        Assert.Equal(": " + hint, badge.QuerySelector(".visually-hidden")!.TextContent);
        // A list item of the capability list, like the other badges.
        Assert.Equal("listitem", badge.ParentElement!.GetAttribute("role"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public void No_badge_when_the_model_does_not_or_nobody_says(bool? vision)
    {
        var cut = context.Render<ModelCapabilityBadges>(p => p.Add(c => c.Vision, vision).Add(c => c.VisionSource, vision is null ? null : VisionSources.Catalog));
        Assert.Empty(All(cut, "[data-capability^=vision]"));
        Assert.DoesNotContain("images", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_catalog_vision_model_without_its_projector_says_the_projector_is_missing()
    {
        var cut = context.Render<ModelCapabilityBadges>(p => p.Add(c => c.Vision, false).Add(c => c.VisionSource, VisionSources.Projector).Add(c => c.VisionNeedsProjector, true));
        var badge = One(cut, "[data-capability=vision-needs-projector]");
        Assert.Contains("Projector missing", badge.TextContent, StringComparison.Ordinal);
        Assert.StartsWith("This model reads images only with its multimodal projector file (mmproj)", badge.GetAttribute("title"), StringComparison.Ordinal);
        Assert.Empty(All(cut, "[data-capability=vision]"));
    }

    // ------------------------------------------------------------------ the picker

    [Fact]
    public void The_picker_shows_the_image_icon_with_its_source_on_the_button_and_the_rows()
    {
        var cut = Picker(value: Gemma);
        var icon = One(cut, "[data-testid=chat-model] [data-testid=model-capability-vision]");
        Assert.Equal("Accepts images: its multimodal projector file (mmproj) is next to the model file.", icon.GetAttribute("aria-label"));
        Assert.Equal("img", icon.GetAttribute("role"));
        Assert.Equal("admin.ai-models.capabilities.icons.vision", icon.GetAttribute("data-ui-id"));

        Open(cut);
        var llava = One(cut, $"[role=option][data-ref='{Llava}']");
        Assert.Equal("Accepts images according to Ollama (the model’s capabilities).", llava.QuerySelector("[data-testid=model-capability-vision]")!.GetAttribute("aria-label"));
        Assert.Contains("Reads images", One(cut, $"#{llava.GetAttribute("aria-describedby")}").TextContent, StringComparison.Ordinal);
        var qwen = One(cut, $"[role=option][data-ref='{Qwen}']");
        Assert.Null(qwen.QuerySelector("[data-testid=model-capability-vision]"));
        Assert.DoesNotContain("Reads images", One(cut, $"#{qwen.GetAttribute("aria-describedby")}").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_filter_lists_only_models_that_read_images_and_keeps_the_selected_model_on_the_button()
    {
        var cut = Picker();
        Open(cut);
        Assert.Equal(new[] { Qwen, Gemma, Llava }, Refs(cut));
        var filter = One(cut, "[data-testid=chat-model-filter-vision]");
        Assert.Equal("false", filter.GetAttribute("aria-pressed"));
        Assert.Equal("chat.composer.model-picker.filter-reads-images", filter.GetAttribute("data-ui-id"));

        Do(cut, () => One(cut, "[data-testid=chat-model-filter-vision]").Click());
        Assert.Equal("true", One(cut, "[data-testid=chat-model-filter-vision]").GetAttribute("aria-pressed"));
        Assert.Equal(new[] { Gemma, Llava }, Refs(cut));
        // The selected (default) model is hidden from the list, not from the button.
        Assert.Contains("Qwen3 4B", One(cut, "[data-testid=chat-model]").TextContent, StringComparison.Ordinal);
        // The active option is one that is shown.
        var active = One(cut, "[role=listbox]").GetAttribute("aria-activedescendant");
        Assert.Contains(active, All(cut, "[role=option]").Select(o => o.Id));
        Assert.Equal(1, counters.Snapshot().GetValueOrDefault("feature:chat.model-picker.filter-vision"));

        Do(cut, () => One(cut, "[data-testid=chat-model-filter-vision]").Click());
        Assert.Equal(new[] { Qwen, Gemma, Llava }, Refs(cut));
        // Only turning it on is counted.
        Assert.Equal(1, counters.Snapshot().GetValueOrDefault("feature:chat.model-picker.filter-vision"));
    }

    [Fact]
    public void Choosing_a_model_that_reads_images_is_counted()
    {
        string? chosen = null;
        var cut = Picker(changed: v => chosen = v);
        Open(cut);
        Do(cut, () => One(cut, $"[role=option][data-ref='{Llava}']").Click());
        Assert.Equal(Llava, chosen);
        Assert.Equal(1, counters.Snapshot().GetValueOrDefault("feature:chat.model-picker.vision-model-chosen"));
        Assert.All(counters.Snapshot().Keys, key => Assert.True(FeatureUsageKeys.IsAllowed(key), key));
    }

    [Fact]
    public void Without_a_model_that_reads_images_there_is_no_filter_and_no_icon()
    {
        var models = Models.Select(m => m with { Vision = m.Ref == Qwen ? false : null, VisionSource = m.Ref == Qwen ? VisionSources.Projector : null }).ToList();
        var cut = Picker(models);
        Open(cut);
        Assert.Empty(All(cut, "[data-testid=chat-model-filter-vision]"));
        Assert.Empty(All(cut, "[data-testid=model-capability-vision]"));
    }

    [Fact]
    public void The_filter_goes_away_with_the_last_model_that_reads_images()
    {
        var cut = Picker();
        Open(cut);
        Do(cut, () => One(cut, "[data-testid=chat-model-filter-vision]").Click());
        // The page's refresh brings models of which none reads images: the filter is no longer offered and the full list is back.
        cut.Render(p => p.Add(c => c.Models, Models.Select(m => m with { Vision = false }).ToList()));
        Assert.Empty(All(cut, "[data-testid=chat-model-filter-vision]"));
        Assert.Equal(3, All(cut, "[role=option]").Count);
    }

    [Fact]
    public void Arabic_right_to_left_the_badge_icon_and_filter_are_translated()
    {
        Culture("ar");
        var badges = context.Render<ModelCapabilityBadges>(p => p.Add(c => c.Vision, true).Add(c => c.VisionSource, VisionSources.Ollama));
        var badge = One(badges, "[data-capability=vision]");
        Assert.Contains("يقرأ الصور", badge.TextContent, StringComparison.Ordinal);
        Assert.Equal("يقبل الصور وفقًا لـ Ollama (قدرات النموذج).", badge.GetAttribute("title"));

        var cut = Picker();
        Open(cut);
        var filter = One(cut, "[data-testid=chat-model-filter-vision]");
        Assert.Contains("يقرأ الصور", filter.TextContent, StringComparison.Ordinal);
        Do(cut, () => One(cut, "[data-testid=chat-model-filter-vision]").Click());
        Assert.Equal(new[] { Gemma, Llava }, Refs(cut));
        Assert.Equal("يقبل الصور: ملف الإسقاط متعدد الوسائط (mmproj) موجود بجوار ملف النموذج.",
            One(cut, $"[role=option][data-ref='{Gemma}'] [data-testid=model-capability-vision]").GetAttribute("aria-label"));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
