// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Web.Components.Shared.Chat;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The motion catalogue (docs/design-system.md#motion, css/motion.css): one component per animation, each with its states, its accessible
/// semantics (a status region or progress bar with words, or hidden when decorative) and its forced reduced-motion version (is-reduced).
/// </summary>
public sealed class MotionComponentTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public MotionComponentTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private static void AssertReduced<T>(IRenderedComponent<T> cut, string selector, bool reduced) where T : IComponent =>
        Assert.Equal(reduced, One(cut, selector).ClassList.Contains("is-reduced"));

    [Theory]
    [InlineData(40, 3)]
    [InlineData(32, 1)]
    [InlineData(16, 1)]
    public void A1_index_scan_is_a_polite_status_with_words_and_draws_one_line_per_index_line(int size, int lines)
    {
        var cut = context.Render<IndexScan>(p => p.Add(c => c.Size, size));
        var root = One(cut, "[data-motion=index-scan]");
        Assert.Equal(("status", "polite", "loading"), (root.GetAttribute("role"), root.GetAttribute("aria-live"), root.GetAttribute("data-testid")));
        Assert.Equal("Loading…", root.TextContent.Trim());
        Assert.Equal("true", One(cut, "svg").GetAttribute("aria-hidden"));
        // At 32 px and below the simplified (favicon) geometry: one heavier index line.
        Assert.Equal(lines, All(cut, "path.k").Count);
        Assert.Contains("ci-motion", root.ClassName, StringComparison.Ordinal);
        AssertReduced(cut, "[data-motion=index-scan]", false);

        var block = context.Render<IndexScan>(p => p.Add(c => c.Block, true).Add(c => c.Label, "Loading the project").Add(c => c.ShowLabel, false).Add(c => c.Reduced, true));
        Assert.Contains("is-block", One(block, "[data-motion=index-scan]").ClassName, StringComparison.Ordinal);
        Assert.Equal("Loading the project", One(block, ".visually-hidden").TextContent);
        AssertReduced(block, "[data-motion=index-scan]", true);
    }

    [Fact]
    public void A2_frame_sweep_is_decorative_without_a_label_a_status_with_one_and_mono_in_buttons()
    {
        var bare = context.Render<FrameSweep>(p => p.Add(c => c.Size, 16).Add(c => c.Mono, true));
        var svg = One(bare, "svg[data-motion=frame-sweep]");
        Assert.Equal("true", svg.GetAttribute("aria-hidden"));
        Assert.Contains("is-mono", svg.ClassName, StringComparison.Ordinal);
        Assert.Empty(All(bare, "[role=status]"));

        var labelled = context.Render<FrameSweep>(p => p.Add(c => c.Label, "Testing the connection").Add(c => c.Reduced, true));
        var status = One(labelled, "[role=status]");
        Assert.Equal("Testing the connection", status.TextContent.Trim());
        Assert.Contains("is-reduced", One(labelled, "svg").ClassName, StringComparison.Ordinal);

        // A busy button: the sweep replaces the icon, the button is busy and disabled.
        var button = context.Render<Button>(p => p.Add(c => c.Loading, true).Add(c => c.Icon, Icons.Save).AddChildContent("Save"));
        var element = One(button, "button");
        Assert.Equal(("true", true), (element.GetAttribute("aria-busy"), element.HasAttribute("disabled")));
        Assert.NotNull(element.QuerySelector("[data-motion=frame-sweep].is-mono"));
        Assert.Empty(All(button, ".ci-icon"));
        Assert.Equal("Save", element.TextContent.Trim());
    }

    [Fact]
    public void A3_breathe_has_words_and_a_still_idle_state()
    {
        var cut = context.Render<Breathe>(p => p.Add(c => c.Label, "Watching for changes"));
        var root = One(cut, "[data-motion=breathe]");
        Assert.Equal(("live", "Watching for changes"), (root.GetAttribute("data-state"), root.TextContent.Trim()));
        Assert.NotNull(One(cut, "circle.rp"));
        cut.Render(p => p.Add(c => c.Active, false).Add(c => c.Reduced, true));
        root = One(cut, "[data-motion=breathe]");
        Assert.Equal("idle", root.GetAttribute("data-state"));
        Assert.Contains("is-idle", root.ClassName, StringComparison.Ordinal);
        AssertReduced(cut, "[data-motion=breathe]", true);
    }

    [Fact]
    public void A4_orbit_moves_the_dot_with_smil_and_keeps_a_still_dot_for_reduced_motion()
    {
        var cut = context.Render<Orbit>(p => p.Add(c => c.Label, "Indexing").Add(c => c.Size, 48));
        Assert.Equal(3, All(cut, "animateMotion").Count);
        Assert.Equal(MarkGeometry.OrbitPath, One(cut, "animateMotion").GetAttribute("path"));
        Assert.NotNull(One(cut, "circle.still"));
        Assert.Equal("Indexing", One(cut, "[data-motion=orbit]").TextContent.Trim());
        var small = context.Render<Orbit>(p => p.Add(c => c.Size, 14).Add(c => c.Reduced, true));
        Assert.Equal(MarkGeometry.OrbitPathSmall, One(small, "animateMotion").GetAttribute("path"));
        AssertReduced(small, "[data-motion=orbit]", true);
    }

    [Fact]
    public void A5_spark_morph_turns_the_dot_into_the_sparkle_once_then_pulses()
    {
        var cut = context.Render<SparkMorph>(p => p.Add(c => c.Size, 30));
        var svg = One(cut, "svg[data-motion=spark-morph]");
        Assert.Equal("true", svg.GetAttribute("aria-hidden"));
        Assert.Contains("is-pulse", svg.ClassName, StringComparison.Ordinal);
        var animate = One(cut, "animate");
        Assert.Equal(("d", "1", "freeze"), (animate.GetAttribute("attributeName"), animate.GetAttribute("repeatCount"), animate.GetAttribute("fill")));
        Assert.EndsWith(AssistantMark.FullSparkle, animate.GetAttribute("values"), StringComparison.Ordinal);
        Assert.StartsWith(MarkGeometry.DotAsCurves, animate.GetAttribute("values"), StringComparison.Ordinal);
        Assert.Equal(AssistantMark.FullSparkle, One(cut, "path.still").GetAttribute("d"));

        var loop = context.Render<SparkMorph>(p => p.Add(c => c.Size, 16).Add(c => c.Loop, true).Add(c => c.Label, "Assistant").Add(c => c.Reduced, true));
        Assert.Equal("indefinite", One(loop, "animate").GetAttribute("repeatCount"));
        Assert.Contains(AssistantMark.SimplifiedSparkle, One(loop, "animate").GetAttribute("values"), StringComparison.Ordinal);
        Assert.Equal(("img", "Assistant"), (One(loop, "svg").GetAttribute("role"), One(loop, "svg").GetAttribute("aria-label")));
        AssertReduced(loop, "svg", true);
    }

    [Fact]
    public void A6_assemble_is_a_status_that_says_the_app_starts()
    {
        var cut = context.Render<Assemble>();
        var root = One(cut, "[data-motion=assemble]");
        Assert.Equal(("status", "app-starting"), (root.GetAttribute("role"), root.GetAttribute("data-testid")));
        Assert.Equal("Starting ContextIndex…", root.TextContent.Trim());
        Assert.Equal("96", One(cut, "svg").GetAttribute("width"));
        Assert.Equal(3, All(cut, "path.ci-mo-l").Count);
        var reduced = context.Render<Assemble>(p => p.Add(c => c.Reduced, true).Add(c => c.Size, 24));
        Assert.Single(All(reduced, "path.ci-mo-l"));
        AssertReduced(reduced, "[data-motion=assemble]", true);
    }

    [Fact]
    public void B1_thinking_shimmer_is_real_text()
    {
        var cut = context.Render<ThinkingShimmer>(p => p.Add(c => c.Text, "Thinking"));
        Assert.Equal("Thinking", One(cut, ".ci-thinking").TextContent.Trim());
        var reduced = context.Render<ThinkingShimmer>(p => p.Add(c => c.Reduced, true).AddChildContent("Denke nach"));
        Assert.Equal("Denke nach", One(reduced, ".ci-thinking").TextContent.Trim());
        AssertReduced(reduced, ".ci-thinking", true);
    }

    [Fact]
    public void B2_sources_fly_in_once_per_source_under_a_status_line()
    {
        IReadOnlyList<MotionSource> sources =
            [.. Enumerable.Range(1, 8).Select(i => new MotionSource($"P{i}", $"File{i}.cs", $"{i}–{i + 4}")), new("W1", "Docs", "example.org", MotionSourceKind.Web)];
        var cut = context.Render<SourcesFlyIn>(p => p.Add(c => c.Status, "Reading 9 sources").Add(c => c.Sources, sources).Add(c => c.StatusTestId, "phase"));
        var status = One(cut, "[data-testid=phase]");
        Assert.Equal(("status", "Reading 9 sources"), (status.GetAttribute("role"), status.TextContent.Trim()));
        Assert.NotNull(status.QuerySelector("[data-motion=typing]"));
        var cards = All(cut, ".ci-sources-card");
        Assert.Equal(6, cards.Count);
        Assert.Equal(["P1", "P2", "P3", "P4", "P5", "P6"], cards.Select(c => c.GetAttribute("data-source")));
        // Staggered once (capped), never looped: the delay index is part of the card.
        Assert.Equal("--i:0", cards[0].GetAttribute("style"));
        Assert.Equal("--i:5", cards[5].GetAttribute("style"));
        Assert.Equal("+3 more", One(cut, ".ci-sources-more").TextContent.Trim());
        Assert.Equal("Sources", One(cut, "ul").GetAttribute("aria-label"));

        var empty = context.Render<SourcesFlyIn>(p => p.Add(c => c.Status, "Searching the indexed sources").Add(c => c.Reduced, true));
        Assert.Empty(All(empty, "ul"));
        AssertReduced(empty, "[data-motion=sources]", true);
    }

    [Fact]
    public void B3_constellation_is_a_status_with_an_illustrated_graph_whose_numbers_ignore_the_culture()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de");
        var cut = context.Render<Constellation>();
        var root = One(cut, "[data-motion=constellation]");
        Assert.Equal(("status", "Computing the graph…"), (root.GetAttribute("role"), root.TextContent.Trim()));
        Assert.Equal(9, All(cut, "path.e").Count);
        Assert.Equal(8, All(cut, "circle.n:not(.q)").Count);
        Assert.Equal("--d:.45", All(cut, "circle.n:not(.q)")[0].GetAttribute("style"));
        Assert.Equal("true", One(cut, "svg").GetAttribute("aria-hidden"));
        AssertReduced(context.Render<Constellation>(p => p.Add(c => c.Reduced, true)), "[data-motion=constellation]", true);
    }

    [Fact]
    public void B4_the_caret_is_decorative_and_only_new_plain_text_is_marked()
    {
        var cut = context.Render<StreamCaret>(p => p.Add(c => c.Reduced, true));
        Assert.Equal("true", One(cut, ".ci-caret").GetAttribute("aria-hidden"));
        AssertReduced(cut, ".ci-caret", true);
        Assert.Contains("ci-caret", StreamCaret.Html, StringComparison.Ordinal);

        Assert.Equal("<p>Renamed files <span class=\"ci-stream-new\">keep their history</span></p>",
            StreamText.MarkNew("<p>Renamed files keep their history</p>", "keep their history"));
        Assert.Equal("<ul><li>a</li><li>b &amp; <span class=\"ci-stream-new\">c &lt; d</span></li></ul>",
            StreamText.MarkNew("<ul><li>a</li><li>b &amp; c &lt; d</li></ul>", "c < d"));
        // Markdown syntax, citations and text inside entities are left alone: no fade, never broken markup.
        Assert.Equal("<p>see <a href=\"#s\">P1</a></p>", StreamText.MarkNew("<p>see <a href=\"#s\">P1</a></p>", "[P1]"));
        Assert.Equal("<p>x &copy;</p>", StreamText.MarkNew("<p>x &copy;</p>", "copy;"));
        Assert.Equal("<div><p>a <span class=\"ci-stream-new\">b</span></p>\n</div>", StreamText.MarkNew("<div><p>a b</p>\n</div>", "b"));
        Assert.Equal("<p>x</p>", StreamText.MarkNew("<p>x</p>", null));
        Assert.Equal("<p>x</p>", StreamText.MarkNew("<p>x</p>", "  "));
    }

    [Fact]
    public void B5_skeleton_is_a_status_with_placeholder_lines()
    {
        var cut = context.Render<Skeleton>(p => p.Add(c => c.Lines, 3));
        var root = One(cut, "[data-motion=skeleton]");
        Assert.Equal(("status", "polite", "loading"), (root.GetAttribute("role"), root.GetAttribute("aria-live"), root.GetAttribute("data-testid")));
        Assert.Equal("Loading…", One(cut, ".visually-hidden").TextContent);
        var lines = All(cut, ".ci-skeleton-line");
        Assert.Equal(3, lines.Count);
        Assert.All(lines, l => Assert.Equal("true", l.GetAttribute("aria-hidden")));
        Assert.Contains("width:62%", lines[2].GetAttribute("style"), StringComparison.Ordinal);
        AssertReduced(context.Render<Skeleton>(p => p.Add(c => c.Reduced, true)), "[data-motion=skeleton]", true);
    }

    [Fact]
    public void B6_typing_indicator_uses_the_index_lines_and_is_decorative_unless_labelled()
    {
        var cut = context.Render<TypingIndicator>(p => p.Add(c => c.Size, 26));
        Assert.Equal(3, All(cut, "path.ln").Count);
        Assert.NotNull(One(cut, "circle.dt"));
        Assert.Equal(("26", "20", "true"), (One(cut, "svg").GetAttribute("width"), One(cut, "svg").GetAttribute("height"), One(cut, "svg").GetAttribute("aria-hidden")));
        Assert.Empty(All(cut, ".visually-hidden"));
        var labelled = context.Render<TypingIndicator>(p => p.Add(c => c.Size, 14).Add(c => c.Label, "Answering…").Add(c => c.Bubble, true).Add(c => c.Reduced, true));
        Assert.Equal("Answering…", One(labelled, ".visually-hidden").TextContent);
        Assert.Contains("ci-typing-bubble", One(labelled, "[data-motion=typing]").ClassName, StringComparison.Ordinal);
        AssertReduced(labelled, "svg", true);
    }

    [Fact]
    public void B7_warm_up_meter_shows_real_layers_by_device_with_words()
    {
        var cut = context.Render<ModelWarmupMeter>(p => p.Add(c => c.TotalLayers, 36).Add(c => c.GpuLayers, 28).Add(c => c.Loaded, 0.5).Add(c => c.Percent, 47)
            .Add(c => c.Label, "Loading Qwen3 8B").Add(c => c.TestId, "m")
            .Add(c => c.Steps, [new WarmupStep("Load the layers onto the GPU", WarmupStepState.Done), new WarmupStep("Prepare the context", WarmupStepState.Current), new WarmupStep("Test the GPU", WarmupStepState.Pending)]));
        var meter = One(cut, "[role=progressbar]");
        Assert.Equal(("Loading Qwen3 8B", "47", "GPU · 28 layers, CPU · 8 layers"), (meter.GetAttribute("aria-label"), meter.GetAttribute("aria-valuenow"), meter.GetAttribute("aria-valuetext")));
        Assert.Equal(36, All(cut, ".ci-warmup-cell").Count);
        Assert.Equal(8, All(cut, ".ci-warmup-cell.is-cpu").Count);
        Assert.Equal(18, All(cut, ".ci-warmup-cell.is-done").Count);
        // 36 layers: two balanced rows of 18.
        Assert.Equal("--ci-warmup-cols:18", One(cut, ".ci-warmup-grid").GetAttribute("style"));
        var steps = All(cut, "[data-testid=m-steps] li");
        Assert.Equal(["Done: Load the layers onto the GPU", "In progress: Prepare the context", "Not started: Test the GPU"],
            steps.Select(s => string.Join(" ", s.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))));

        var compact = context.Render<ModelWarmupMeter>(p => p.Add(c => c.TotalLayers, 80).Add(c => c.GpuLayers, 80).Add(c => c.Label, "x").Add(c => c.Compact, true)
            .Add(c => c.Decorative, true).Add(c => c.Reduced, true));
        var root = One(compact, "[data-motion=warmup]");
        Assert.Equal(("true", null), (root.GetAttribute("aria-hidden"), root.GetAttribute("role")));
        Assert.Equal("--ci-warmup-cols:80", One(compact, ".ci-warmup-grid").GetAttribute("style"));
        Assert.Empty(All(compact, ".ci-warmup-legend"));
        AssertReduced(compact, "[data-motion=warmup]", true);
    }

    [Fact]
    public void B8_logo_progress_is_a_progressbar_whose_frame_fills_with_the_share_done()
    {
        var cut = context.Render<LogoProgress>(p => p.Add(c => c.Value, 42.7).Add(c => c.Title, "Downloading the embedding model").Add(c => c.Detail, "120 MB / 640 MB").Add(c => c.TestId, "dl"));
        var bar = One(cut, "[role=progressbar]");
        Assert.Equal(("0", "100", "42", "Downloading the embedding model", "42 %"),
            (bar.GetAttribute("aria-valuemin"), bar.GetAttribute("aria-valuemax"), bar.GetAttribute("aria-valuenow"), bar.GetAttribute("aria-label"), bar.GetAttribute("aria-valuetext")));
        Assert.Equal("--p:42", bar.GetAttribute("style"));
        Assert.Equal("42 %", One(cut, "[data-testid=dl-percent]").TextContent);
        Assert.Contains("120 MB / 640 MB", bar.TextContent, StringComparison.Ordinal);
        Assert.Equal(3, All(cut, "path.l1, path.l2, path.l3").Count);

        // Not measurable: no value, the index scan instead of the fill.
        var unknown = context.Render<LogoProgress>(p => p.Add(c => c.Value, null).Add(c => c.Label, "Uploading"));
        var none = One(unknown, "[role=progressbar]");
        Assert.Equal((null, "In progress"), (none.GetAttribute("aria-valuenow"), none.GetAttribute("aria-valuetext")));
        Assert.NotNull(One(unknown, "svg.ci-scan path.k"));

        var compact = context.Render<LogoProgress>(p => p.Add(c => c.Value, 100).Add(c => c.Compact, true).Add(c => c.Reduced, true).Add(c => c.Label, "Embeddings"));
        Assert.Equal("16", One(compact, "svg").GetAttribute("width"));
        Assert.Single(All(compact, "path.l2"));
        Assert.Contains("is-compact", One(compact, "[role=progressbar]").ClassName, StringComparison.Ordinal);
        AssertReduced(compact, "[role=progressbar]", true);
    }

    [Fact]
    public void B9_aura_is_a_plain_wrapper_until_active_and_keeps_its_content()
    {
        var cut = context.Render<AuraBorder>(p => p.Add(c => c.Active, false).AddChildContent("<p id='inner'>Comparing the projects</p>"));
        var root = One(cut, "[data-motion=aura]");
        Assert.Equal("idle", root.GetAttribute("data-state"));
        Assert.DoesNotContain("ci-motion", root.ClassName, StringComparison.Ordinal);
        Assert.Null(root.GetAttribute("style"));

        cut.Render(p => p.Add(c => c.Active, true).Add(c => c.Delay, 8.5));
        root = One(cut, "[data-motion=aura]");
        Assert.Equal("active", root.GetAttribute("data-state"));
        Assert.Contains("is-active", root.ClassName, StringComparison.Ordinal);
        Assert.Equal("--ci-aura-delay:8.5s", root.GetAttribute("style"));
        Assert.Equal("Comparing the projects", One(cut, "#inner").TextContent);
        cut.Render(p => p.Add(c => c.Reduced, true));
        AssertReduced(cut, "[data-motion=aura]", true);
    }

    [Fact]
    public void Every_animation_has_its_kit_meaning_in_every_language()
    {
        foreach (var code in new[] { "en", "ar", "de", "el", "es", "fr", "it", "pt", "tr" })
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
            var l = context.Services.GetService(typeof(Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>)) as Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>;
            Assert.NotNull(l);
            foreach (var key in new[] { "A1", "A2", "A3", "A4", "A5", "A6", "B1", "B2", "B3", "B4", "B5", "B6", "B7", "B8", "B9" }.Select(k => "KitMotion" + k)
                         .Concat(["MotionStarting", "MotionGraphComputing", "MotionStepDone", "MotionStepCurrent", "MotionStepPending", "WarmupStepGpu", "WarmupStepMemory",
                             "WarmupStepContext", "WarmupStepSelfTest", "WatchActive", "McpListening", "KitMotion", "KitMotionHint", "KitMotionReduced"]))
            {
                var text = l[key];
                Assert.False(text.ResourceNotFound, $"{code}: {key}");
                if (code != "en") Assert.True(text.Value != new Microsoft.Extensions.Localization.LocalizedString(key, key).Value, $"{code}: {key}");
            }
        }
    }
}

/// <summary>Each state of a streaming chat answer shows its animation, with the phase in words (docs/design-system.md#motion).</summary>
public sealed class ChatMotionUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public ChatMotionUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private static ChatMessageView Pending(IReadOnlyList<ChatEvidence>? evidence = null, IReadOnlyList<ChatProjectData>? data = null) => new()
    {
        Id = 0, Role = ChatRoles.Assistant, Content = "", Status = "streaming", Evidence = evidence ?? [], ProjectData = data ?? [],
    };

    private IRenderedComponent<ChatAnswer> Streaming(string state, string phase, ChatMessageView? message = null, string? text = null) =>
        context.Render<ChatAnswer>(p => p.Add(a => a.Message, message ?? Pending()).Add(a => a.Streaming, true).Add(a => a.StreamingState, state)
            .Add(a => a.StreamingPhase, phase).Add(a => a.StreamingText, text));

    [Fact]
    public void The_answer_starts_with_the_spark_morph_and_a_stored_answer_has_the_still_mark()
    {
        var cut = Streaming("generating", "Writing the answer");
        Assert.NotNull(One(cut, "[data-testid=chat-assistant-avatar] [data-motion=spark-morph]"));
        Assert.NotNull(One(cut, "[data-testid=chat-phase] [data-motion=typing]"));
        Assert.Equal("Writing the answer", One(cut, "[data-testid=chat-phase]").TextContent.Trim());

        var stored = context.Render<ChatAnswer>(p => p.Add(a => a.Message, Pending() with { Id = 3, Content = "Done.", Status = ChatMessageStatus.Complete }));
        Assert.Empty(All(stored, "[data-motion=spark-morph]"));
        Assert.NotNull(One(stored, "[data-testid=chat-assistant-avatar] .ci-assistant-mark"));
        Assert.Empty(All(stored, ".ci-caret"));
        Assert.Equal("idle", One(stored, "[data-motion=aura]").GetAttribute("data-state"));
    }

    [Fact]
    public void Thinking_shimmers_and_retrieval_lets_the_sources_fly_in()
    {
        var thinking = Streaming("thinking", "Thinking");
        Assert.Equal("Thinking", One(thinking, "[data-testid=chat-phase] .ci-thinking").TextContent.Trim());

        var searching = Streaming("retrieving", "Searching the indexed sources");
        Assert.Equal("Searching the indexed sources", One(searching, "[data-testid=chat-phase]").TextContent.Trim());
        Assert.Empty(All(searching, ".ci-sources-card"));

        IReadOnlyList<ChatEvidence> evidence =
        [
            new ChatEvidence { Id = "P1", ProjectId = "shop", DocumentId = 1, Source = "code", Path = "src/FileWatcher.cs", StartLine = 88, EndLine = 131, Text = "x", MatchedBy = "hybrid" },
            new ChatEvidence { Id = "P2", ProjectId = "shop", DocumentId = 2, Source = "code", Path = "docs/ARCHITECTURE.md", StartLine = 1, EndLine = 9, Text = "y", MatchedBy = "hybrid" },
        ];
        var reading = Streaming("reading", "Reading 2 sources", Pending(evidence));
        Assert.Equal("Reading 2 sources", One(reading, "[data-testid=chat-phase]").TextContent.Trim());
        var cards = All(reading, ".ci-sources-card");
        Assert.Equal(["P1", "P2"], cards.Select(c => c.GetAttribute("data-source")));
        Assert.Equal("FileWatcher.cs", cards[0].QuerySelector(".ci-sources-name")!.TextContent);
        Assert.Contains("shop · code/src/FileWatcher.cs", cards[0].GetAttribute("title"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("queued", "Waiting for the model (1 ahead)")]
    [InlineData("loading", "Loading the model …")]
    [InlineData("tools", "Looking up project data")]
    public void Short_waits_sweep_the_frame(string state, string phase)
    {
        var cut = Streaming(state, phase);
        Assert.NotNull(One(cut, "[data-testid=chat-phase] [data-motion=frame-sweep]"));
        Assert.Equal(phase, One(cut, "[data-testid=chat-phase]").TextContent.Trim());
    }

    [Fact]
    public void Streaming_text_has_the_glowing_caret_and_only_the_new_words_fade_in()
    {
        var cut = Streaming("generating", "Writing the answer", text: "Renamed files");
        Assert.NotNull(One(cut, "[data-testid=chat-answer-body] .ci-caret"));
        // The first text is not marked (it would all fade at once).
        Assert.Empty(All(cut, ".ci-stream-new"));
        cut.Render(p => p.Add(a => a.StreamingText, "Renamed files keep their history"));
        Assert.Equal("keep their history", One(cut, ".ci-stream-new").TextContent.Trim());
        cut.Render(p => p.Add(a => a.StreamingText, "Renamed files keep their history."));
        Assert.Equal(".", One(cut, ".ci-stream-new").TextContent);
        Assert.Single(All(cut, ".ci-stream-new"));
    }

    [Fact]
    public void An_answer_that_uses_project_tools_gets_the_long_task_aura_after_eight_seconds()
    {
        var plain = Streaming("generating", "Writing the answer");
        Assert.Equal("idle", One(plain, "[data-testid=chat-long-task]").GetAttribute("data-state"));
        var data = new ChatProjectData { Id = "D1", Tool = ChatTools.ProjectStatistics, Trigger = ChatToolTriggers.Model, ProjectId = "shop", Text = "x" };
        var agent = Streaming("tools", "Looking up project data", Pending(data: [data]));
        var aura = One(agent, "[data-testid=chat-long-task]");
        Assert.Equal(("active", "--ci-aura-delay:8s"), (aura.GetAttribute("data-state"), aura.GetAttribute("style")));
    }

    [Fact]
    public void The_conversation_list_and_the_model_chip_show_the_typing_indicator_while_an_answer_is_written()
    {
        var state = context.Render<ChatConversationState>(p => p.Add(c => c.Kind, ChatConversationStates.Generating));
        Assert.NotNull(One(state, "[data-motion=typing]"));
        Assert.Equal("Answering…", One(state, "[data-testid=chat-conversation-state-text]").TextContent);
        var model = new ChatModelOption { Ref = "local:qwen3-8b", DisplayName = "Qwen3 8B", Provider = "local" };
        var chip = context.Render<ChatModelChip>(p => p.Add(c => c.Model, model).Add(c => c.Busy, true));
        Assert.Equal("Answering…", One(chip, "[data-testid=chat-model-chip-typing] .visually-hidden").TextContent);
        chip.Render(p => p.Add(c => c.Busy, false));
        Assert.Empty(All(chip, "[data-testid=chat-model-chip-typing]"));
    }
}
