// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Modules.Chat;
using ContextIndex.Web.Components.Shared.Chat;
using ContextIndex.Web.Components.UI;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Reasoning made visible: the capability badges of a model, the composer's Think toggle (enabled only for models that can think, aria-pressed,
/// disabled with an explanation otherwise), the hint with the way to a thinking model, the model chip and the assistant's mark.
/// </summary>
public sealed class ChatThinkUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public ChatThinkUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private static readonly ChatModelOption Qwen3 = new()
    {
        Ref = "local:qwen3-4b-q4km", DisplayName = "Qwen3 4B (Q4_K_M)", Provider = "local", Available = true, Reasoning = true, ReasoningSwitch = true, Tools = true,
    };

    private static readonly ChatModelOption DeepSeek = new()
    {
        Ref = "ollama:deepseek-r1", DisplayName = "deepseek-r1 (Ollama)", Provider = "ollama", Available = true, Reasoning = true,
    };

    private static readonly ChatModelOption Gemma = new()
    {
        Ref = "local:gemma-3-4b-it-q4km", DisplayName = "Gemma 3 4B IT (Q4_K_M)", Provider = "local", Available = true,
    };

    [Fact]
    public void Capability_badges_say_whether_a_model_thinks_and_uses_the_project_tools()
    {
        var switchable = context.Render<ModelCapabilityBadges>(p => p.Add(b => b.Reasoning, true).Add(b => b.ReasoningSwitch, true).Add(b => b.Tools, true));
        Assert.Equal(["switchable", "tools"], All(switchable, "[data-testid=model-capability]").Select(b => b.GetAttribute("data-capability")));
        var thinking = One(switchable, "[data-capability=switchable]");
        Assert.StartsWith("Can think (switchable)", thinking.TextContent.Trim(), StringComparison.Ordinal);
        // Tooltip and the same explanation for screen readers; information only (no button, no tab stop).
        Assert.Contains("when Think is on", thinking.GetAttribute("title"), StringComparison.Ordinal);
        Assert.Contains("when Think is on", One(switchable, "[data-capability=switchable] .visually-hidden").TextContent, StringComparison.Ordinal);
        Assert.Contains("Uses project tools", One(switchable, "[data-capability=tools]").TextContent, StringComparison.Ordinal);
        Assert.Empty(All(switchable, "button, a, [tabindex]"));
        Assert.Equal("list", One(switchable, "[data-testid=model-capabilities]").GetAttribute("role"));

        var always = context.Render<ModelCapabilityBadges>(p => p.Add(b => b.Reasoning, true));
        Assert.StartsWith("Thinks", One(always, "[data-capability=thinks]").TextContent.Trim(), StringComparison.Ordinal);

        var none = context.Render<ModelCapabilityBadges>(p => p.Add(b => b.Tools, true).Add(b => b.HideTools, true));
        var badge = Assert.Single(All(none, "[data-testid=model-capability]"));
        Assert.Equal("none", badge.GetAttribute("data-capability"));
        Assert.StartsWith("No thinking", badge.TextContent.Trim(), StringComparison.Ordinal);
    }

    [Fact]
    public void Think_is_a_pressed_toggle_for_models_that_can_think()
    {
        bool? toggled = null;
        var explained = false;
        var cut = context.Render<ChatThinkToggle>(p => p.Add(t => t.Model, Qwen3).Add(t => t.On, false)
            .Add(t => t.OnToggle, (bool value) => toggled = value).Add(t => t.OnExplain, () => explained = true));
        var button = One(cut, "[data-testid=chat-toggle-reasoning]");
        Assert.Equal("Think", button.TextContent.Trim());
        Assert.Equal("false", button.GetAttribute("aria-pressed"));
        Assert.Null(button.GetAttribute("aria-disabled"));
        Assert.Equal("true", button.GetAttribute("data-supported"));
        Assert.Contains("slower", button.GetAttribute("title"), StringComparison.Ordinal);
        // The description is reachable for screen readers.
        Assert.Contains("slower", One(cut, $"#{button.GetAttribute("aria-describedby")}").TextContent, StringComparison.Ordinal);
        button.Click();
        Assert.True(toggled);
        Assert.False(explained);

        cut.Render(p => p.Add(t => t.On, true));
        button = One(cut, "[data-testid=chat-toggle-reasoning]");
        Assert.Equal("true", button.GetAttribute("aria-pressed"));
        button.Click();
        Assert.False(toggled);

        // A model that always thinks: Think shows its thinking.
        cut.Render(p => p.Add(t => t.Model, DeepSeek));
        Assert.Contains("always thinks first", One(cut, "[data-testid=chat-toggle-reasoning]").GetAttribute("title"), StringComparison.Ordinal);
    }

    [Fact]
    public void Think_is_disabled_with_an_explanation_for_a_model_that_cannot_think()
    {
        bool? toggled = null;
        var explained = 0;
        // The stored choice is on (the user's last choice), but this model cannot think: never shown pressed, never switched.
        var cut = context.Render<ChatThinkToggle>(p => p.Add(t => t.Model, Gemma).Add(t => t.On, true)
            .Add(t => t.OnToggle, (bool value) => toggled = value).Add(t => t.OnExplain, () => explained++));
        var button = One(cut, "[data-testid=chat-toggle-reasoning]");
        Assert.Equal("false", button.GetAttribute("aria-pressed"));
        Assert.Equal("true", button.GetAttribute("aria-disabled"));
        Assert.Equal("false", button.GetAttribute("data-supported"));
        Assert.Contains("is-unsupported", button.ClassList);
        // Still focusable (not the disabled attribute) so the reason can be read and pressed.
        Assert.False(button.HasAttribute("disabled"));
        Assert.Equal("This model doesn't think step by step — choose a model that can think.", button.GetAttribute("title"));
        button.Click();
        Assert.Null(toggled);
        Assert.Equal(1, explained);

        // No model at all behaves the same; while an answer is written the toggle is disabled.
        cut.Render(p => p.Add(t => t.Model, (ChatModelOption?)null).Add(t => t.Disabled, true));
        Assert.True(One(cut, "[data-testid=chat-toggle-reasoning]").HasAttribute("disabled"));
    }

    [Fact]
    public void The_hint_leads_to_a_model_that_can_think()
    {
        string? used = null;
        var withModel = context.Render<ChatThinkHint>(p => p.Add(h => h.ThinkingModel, Qwen3).Add(h => h.OnUseModel, (string model) => used = model));
        Assert.Contains("choose a model that can think", One(withModel, "[data-testid=chat-think-hint]").TextContent, StringComparison.Ordinal);
        var use = One(withModel, "[data-testid=chat-think-use-model]");
        Assert.Equal("Use Qwen3 4B (Q4_K_M)", use.TextContent.Trim());
        use.Click();
        Assert.Equal(Qwen3.Ref, used);

        var administrator = context.Render<ChatThinkHint>(p => p.Add(h => h.IsAdministrator, true));
        var link = One(administrator, "[data-testid=chat-think-get-model]");
        Assert.Equal("/admin/ai-models#ai-catalog", link.GetAttribute("href"));
        Assert.Contains("Qwen3", link.TextContent, StringComparison.Ordinal);

        var user = context.Render<ChatThinkHint>();
        Assert.Empty(All(user, "a, button"));
        Assert.Contains("Ask an administrator", user.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void The_model_chip_shows_the_capabilities_as_icons_and_says_when_answers_take_longer()
    {
        var cut = context.Render<ChatModelChip>(p => p.Add(c => c.Model, Qwen3).Add(c => c.ThinkOn, false));
        var chip = One(cut, "[data-testid=chat-model-chip]");
        Assert.Contains("Qwen3 4B (Q4_K_M)", chip.TextContent, StringComparison.Ordinal);
        // Icons, no capability text: the outline lightbulb (Think off) and the wrench, each with its words as aria-label and tooltip.
        Assert.DoesNotContain("Can think (switchable)", chip.TextContent, StringComparison.Ordinal);
        Assert.Empty(All(cut, "[data-testid=model-capability]"));
        var think = One(cut, "[data-testid=model-capability-think]");
        Assert.Equal("off", think.GetAttribute("data-think"));
        Assert.Equal("img", think.GetAttribute("role"));
        Assert.Equal("Can think step by step — Think is off", think.GetAttribute("aria-label"));
        Assert.Equal("Can think step by step — Think is off", TooltipOf(cut, think));
        Assert.Equal("Can use project data", One(cut, "[data-testid=model-capability-tools]").GetAttribute("aria-label"));
        Assert.Empty(All(cut, "[data-testid=chat-think-slower]"));
        Assert.NotNull(One(cut, ".ci-assistant-mark[data-variant=simplified]"));

        // Think on: the filled lightbulb.
        cut.Render(p => p.Add(c => c.ThinkOn, true));
        Assert.Equal("on", One(cut, "[data-testid=model-capability-think]").GetAttribute("data-think"));
        Assert.Equal("Thinks step by step — Think is on", One(cut, "[data-testid=model-capability-think]").GetAttribute("aria-label"));
        Assert.Contains("answers take longer", One(cut, "[data-testid=chat-think-slower]").TextContent, StringComparison.Ordinal);

        // A model that always thinks: filled, whatever Think says.
        cut.Render(p => p.Add(c => c.Model, DeepSeek).Add(c => c.ThinkOn, false));
        Assert.Equal("always", One(cut, "[data-testid=model-capability-think]").GetAttribute("data-think"));
        Assert.Equal("Always thinks", One(cut, "[data-testid=model-capability-think]").GetAttribute("aria-label"));

        // A model that cannot think: no lightbulb, screen readers hear it; no "slower" note, no wrench.
        cut.Render(p => p.Add(c => c.Model, Gemma).Add(c => c.ThinkOn, true));
        Assert.Empty(All(cut, "[data-testid=model-capability-think]"));
        Assert.Empty(All(cut, "[data-testid=model-capability-tools]"));
        Assert.Equal("Doesn't think step by step", One(cut, "[data-testid=model-capability-none]").TextContent.Trim());
        Assert.Contains("visually-hidden", One(cut, "[data-testid=model-capability-none]").ClassList);
        Assert.Empty(All(cut, "[data-testid=chat-think-slower]"));
    }

    /// <summary>The text of the tooltip that describes an element (the Tooltip component: anchor with aria-describedby, role=tooltip bubble).</summary>
    internal static string TooltipOf<T>(IRenderedComponent<T> cut, AngleSharp.Dom.IElement element) where T : Microsoft.AspNetCore.Components.IComponent
    {
        var anchor = element.Closest(".ci-tooltip-anchor") ?? throw new InvalidOperationException("No tooltip around the element.");
        var bubble = One(cut, $"#{anchor.GetAttribute("aria-describedby")}");
        Assert.Equal("tooltip", bubble.GetAttribute("role"));
        return bubble.TextContent.Trim();
    }

    [Fact]
    public void The_assistant_mark_replaces_the_dot_with_a_pulsing_sparkle()
    {
        var cut = context.Render<AssistantMark>(p => p.Add(m => m.Size, 30).Add(m => m.Active, true));
        var svg = One(cut, "svg");
        Assert.Equal("true", svg.GetAttribute("aria-hidden"));
        Assert.Contains("is-active", svg.ClassList);
        Assert.Equal(AssistantMark.FullSparkle, One(cut, "path.ci-assistant-sparkle").GetAttribute("d"));
        Assert.Empty(All(cut, "circle"));
        // The same frame and index lines as the brand mark.
        var brand = context.Render<BrandMark>();
        Assert.Equal(One(brand, "path.ci-brand-frame").GetAttribute("d"), One(cut, "path.ci-brand-frame").GetAttribute("d"));
        Assert.Equal(One(brand, "path.ci-brand-lines").GetAttribute("d"), One(cut, "path.ci-brand-lines").GetAttribute("d"));

        var labelled = context.Render<AssistantMark>(p => p.Add(m => m.Label, "Assistant").Add(m => m.Theme, BrandTheme.Light));
        Assert.Equal("img", One(labelled, "svg").GetAttribute("role"));
        Assert.Equal("#6D4FD8", One(labelled, "path.ci-assistant-sparkle").GetAttribute("fill"));
        Assert.DoesNotContain("is-active", One(labelled, "svg").ClassList);
    }

    [Fact]
    public void The_brand_files_of_the_assistant_match_the_component()
    {
        var brand = Path.Combine(TestHost.RepositoryRoot(), "docs", "brand");
        foreach (var (file, color) in new[] { ("contextindex-assistant-dark.svg", "#A78BFA"), ("contextindex-assistant-light.svg", "#6D4FD8"), ("contextindex-assistant-mono.svg", "currentColor") })
        {
            var svg = File.ReadAllText(Path.Combine(brand, file));
            Assert.Contains($"<path d=\"{AssistantMark.FullSparkle}\" fill=\"{color}\"/>", svg, StringComparison.Ordinal);
        }
        Assert.Contains(AssistantMark.SimplifiedSparkle, File.ReadAllText(Path.Combine(brand, "contextindex-assistant-small.svg")), StringComparison.Ordinal);
        Assert.Contains("contextindex-assistant-dark.svg", File.ReadAllText(Path.Combine(brand, "README.md")), StringComparison.Ordinal);
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
