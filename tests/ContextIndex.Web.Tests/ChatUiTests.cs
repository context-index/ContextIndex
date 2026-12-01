// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.Shared.Chat;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>Model answers are untrusted: safe Markdown, escaped highlighting, verified citation links, flagged citations, hidden answers, downloads.</summary>
public sealed class ChatUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private static readonly ChatMarkdownLabels Labels = new("Copy", "Copied", "Copy code", "Source", "Unverified citation");

    public ChatUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private static readonly Dictionary<string, string> Sources = new(StringComparer.OrdinalIgnoreCase) { ["S1"] = "shop/code/a.md:1-5", ["S2"] = "shop/code/b.cs:3-9" };

    private const string Hostile = """
        ## Result <script>alert(1)</script>
        Click [here](javascript:alert(1)) or [docs](https://evil.example/?leak=secret) ![x](https://tracker.example/p.gif) <https://example.org>
        <img src=x onerror=alert(1)> Valid [S1], several [S1, S2], unknown [S7].
        ```html
        <script>steal()</script> "[S1]" 'x' -- not a comment
        ```
        Inline `[S2]` stays code.
        """;

    [Fact]
    public void Answers_render_without_html_links_images_or_scripts()
    {
        var html = ChatMarkdown.ToHtml(Hostile, "/chat/1#src-5-", Sources, Labels);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("javascript:", html.Replace("javascript:alert(1))", "", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href=\"javascript", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href=\"https://evil", html, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"https://example.org", html, StringComparison.Ordinal);
        // The link target is shown as text (visible, not clickable).
        Assert.Contains("docs (https://evil.example/?leak=secret)", html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", html, StringComparison.Ordinal);

        var parser = new AngleSharp.Html.Parser.HtmlParser();
        var document = parser.ParseDocument("<body>" + html + "</body>");
        string[] allowed = ["P", "A", "H4", "UL", "OL", "LI", "CODE", "PRE", "EM", "STRONG", "SPAN", "DIV", "BUTTON", "BR"];
        foreach (var element in document.Body!.QuerySelectorAll("*"))
        {
            Assert.Contains(element.TagName, allowed);
            foreach (var attribute in element.Attributes) Assert.False(attribute.Name.StartsWith("on", StringComparison.OrdinalIgnoreCase), attribute.Name);
            if (element.TagName == "A") Assert.StartsWith("/chat/1#src-5-S", element.GetAttribute("href"), StringComparison.Ordinal);
        }
        // Verified citations link to the sources; unknown ids are flagged; markers inside code stay text.
        var links = document.QuerySelectorAll("a.ci-cite").Select(a => a.TextContent).ToList();
        Assert.Equal(["S1", "S1", "S2"], links);
        Assert.Equal("S7?", document.QuerySelector(".ci-cite-invalid")!.TextContent);
        Assert.Contains("[S2]", document.QuerySelector("p code")!.TextContent, StringComparison.Ordinal);
        Assert.Contains("\"[S1]\"", document.QuerySelector("pre code")!.TextContent, StringComparison.Ordinal);
        Assert.NotNull(document.QuerySelector(".ci-md-code [data-ci-copy-code]"));
    }

    [Theory]
    [InlineData("csharp", "public sealed class A { // note\n string s = \"<b>\"; int n = 42; }", "tok-k", "tok-c", "tok-s", "tok-n")]
    [InlineData("sql", "SELECT id FROM orders -- open ones\nWHERE status = 'open'", "tok-k", "tok-c", "tok-s")]
    [InlineData("sql", "UPDATE orders SET status = 'closed' WHERE id = @OrderId", "tok-k", "tok-s")]
    [InlineData("csharp", "var p = @\"C:\temp\"; var e = @event; // @", "tok-k", "tok-s", "tok-c")]
    [InlineData("python", "def f(x):\n    return \"y\"  # z", "tok-k", "tok-s", "tok-c")]
    [InlineData("html", "<div class=\"a\"><!-- c --></div>", "tok-k", "tok-s", "tok-c", "tok-a")]
    [InlineData("json", "{\"a\": true, \"b\": 1}", "tok-s", "tok-k", "tok-n")]
    public void Code_is_highlighted_and_always_escaped(string language, string code, params string[] tokens)
    {
        var html = CodeHighlighter.Highlight(code, language);
        foreach (var token in tokens) Assert.Contains($"<span class=\"{token}\">", html, StringComparison.Ordinal);
        var document = new AngleSharp.Html.Parser.HtmlParser().ParseDocument("<pre><code>" + html + "</code></pre>");
        Assert.Equal(code, document.QuerySelector("code")!.TextContent);
        Assert.All(document.QuerySelectorAll("code *"), e => Assert.Equal("SPAN", e.TagName));
        Assert.Equal("&lt;x&gt;&amp;", CodeHighlighter.Highlight("<x>&", "unknown-language"));
    }

    private static ChatMessageView Answer(string content, string status = ChatMessageStatus.Complete, bool hidden = false) => new()
    {
        Id = 5, Role = ChatRoles.Assistant, Content = content, Status = status, Model = "local:qwen3-4b-q4km", EvidenceHidden = hidden,
        Evidence =
        [
            new ChatEvidence { Id = "S1", ProjectId = "shop", DocumentId = 10, Source = "code", Path = "docs/a.md", StartLine = 1, EndLine = 5, Text = "a", MatchedBy = "hybrid" },
            new ChatEvidence { Id = "S2", ProjectId = "shop", DocumentId = 11, Source = "code", Path = "src/b.cs", StartLine = 3, EndLine = 9, Text = "b", MatchedBy = "relationship" },
        ],
        Citations = [new ChatCitation("S1", "shop", 10, "code", "docs/a.md", 1, 5, 1)],
        InvalidCitations = content.Contains("[S7]", StringComparison.Ordinal) ? ["S7"] : [],
        PromptTokens = 900, CompletionTokens = 120, DurationMs = 3000, FirstTokenMs = 1000,
    };

    [Fact]
    public void An_answer_links_valid_citations_flags_invalid_ones_and_offers_its_sources_as_a_button()
    {
        string? opened = "none";
        var cut = context.Render<ChatAnswer>(p => p.Add(a => a.Message, Answer("Orders close via the procedure [S1]. Unknown [S7]."))
            .Add(a => a.BasePath, "/chat/abc").Add(a => a.OnOpenSources, (string? id) => opened = id));
        var link = One(cut, "[data-testid=chat-answer-body] a.ci-cite");
        Assert.Equal("/chat/abc#src-5-S1", link.GetAttribute("href"));
        Assert.Equal("S1", link.GetAttribute("data-source"));
        Assert.Equal("5", One(cut, "[data-testid=chat-answer]").GetAttribute("data-message-id"));
        Assert.Contains("S7", One(cut, "[data-testid=chat-invalid-citations]").TextContent, StringComparison.Ordinal);
        // The sources are compact cards behind a "Sources (n)" disclosure (collapsed by default); a card opens its excerpt in the side sheet.
        Assert.Empty(All(cut, "[data-testid=chat-evidence-item]"));
        Assert.True(One(cut, "[data-testid=chat-source-cards]").HasAttribute("hidden"));
        var sources = One(cut, "[data-testid=chat-sources-button]");
        Assert.Equal("BUTTON", sources.TagName);
        Assert.Equal("false", sources.GetAttribute("aria-expanded"));
        Assert.Equal(One(cut, "[data-testid=chat-source-cards]").Id, sources.GetAttribute("aria-controls"));
        Assert.Contains("Sources (2)", sources.TextContent, StringComparison.Ordinal);
        sources.Click();
        Assert.Equal("true", One(cut, "[data-testid=chat-sources-button]").GetAttribute("aria-expanded"));
        Assert.False(One(cut, "[data-testid=chat-source-cards]").HasAttribute("hidden"));
        var cards = All(cut, "[data-testid=chat-source-card]");
        Assert.Equal(["S1", "S2"], cards.Select(c => c.GetAttribute("data-source")));
        Assert.All(cards, c => Assert.Equal("BUTTON", c.TagName));
        // Long paths are shortened to the file name; the full location is the tooltip.
        Assert.Contains("/", cards[0].GetAttribute("title"), StringComparison.Ordinal);
        Assert.Equal("none", opened);
        cards[1].Click();
        Assert.Equal("S2", opened);
        Assert.Contains("120 answer tokens", One(cut, "[data-testid=chat-metrics]").TextContent, StringComparison.Ordinal);
        Assert.Contains("60.0 tokens/s", One(cut, "[data-testid=chat-metrics]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_paragraph_shows_a_non_interactive_origin_and_the_answer_a_summary()
    {
        var message = Answer("") with
        {
            Content = "## Closing\n\nThe procedure closes the order [P1].\n\nThe docs recommend retries [W1].\n\nBoth agree [P1][W1].\n\nIn general, be careful.",
            Evidence = [new ChatEvidence { Id = "P1", ProjectId = "shop", ProjectName = "Shop backend", DocumentId = 10, Source = "code", Path = "a.md", StartLine = 1, EndLine = 2, Text = "a", MatchedBy = "hybrid" }],
            WebSources = [new ChatWebSource { Id = "W1", Url = "https://learn.microsoft.com/x", Domain = "learn.microsoft.com", Text = "w" }],
            Citations = [], InvalidCitations = [],
        };
        var cut = context.Render<ChatAnswer>(p => p.Add(a => a.Message, message));
        var chips = All(cut, "[data-testid=chat-origin]");
        Assert.Equal(["project", "web", "mixed", "model"], chips.Select(c => c.GetAttribute("data-origin")));
        Assert.Equal("Source: Shop backend", chips[0].TextContent.Trim());
        Assert.Equal("Source: learn.microsoft.com", chips[1].TextContent.Trim());
        Assert.Equal("Source: Shop backend · learn.microsoft.com", chips[2].TextContent.Trim());
        Assert.Equal("Source: Model", chips[3].TextContent.Trim());
        // Labels are information, never actions: no buttons, links or tab stops.
        Assert.All(chips, c => Assert.Equal("SPAN", c.TagName));
        Assert.All(chips, c => Assert.Null(c.GetAttribute("tabindex")));
        Assert.Empty(All(cut, ".ci-origin a, .ci-origin button"));
        // The chip sits inside the paragraph it labels; the heading has none.
        Assert.NotNull(chips[0].Closest("p"));
        Assert.Equal(5, All(cut, ".ci-chat-block").Count);
        var summary = One(cut, "[data-testid=chat-attribution-summary]").TextContent;
        Assert.Contains("From:", summary, StringComparison.Ordinal);
        Assert.Contains("Shop backend", summary, StringComparison.Ordinal);
        Assert.Contains("learn.microsoft.com", summary, StringComparison.Ordinal);
        Assert.Contains("Model knowledge (not verified)", summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Answers_without_relevant_project_sources_say_so_and_offer_regenerate_and_memory_proposals()
    {
        long? accepted = null;
        var regenerated = false;
        var message = Answer("") with
        {
            Content = "Async methods return tasks.", Evidence = [], Citations = [], MemoryProposal = "I prefer short answers",
            Attribution = new ChatAttribution
            {
                Origin = ChatOrigins.Model, ModelKnowledge = true, ProjectSearch = true, NoProjectEvidence = true,
                Paragraphs = [new ChatParagraphAttribution { Index = 0, Start = 0, Length = 27, Kind = "text", Origin = ChatOrigins.Model }],
            },
        };
        var cut = context.Render<ChatAnswer>(p => p.Add(a => a.Message, message).Add(a => a.CanRegenerate, true)
            .Add(a => a.OnRegenerate, () => regenerated = true).Add(a => a.OnAcceptMemory, (long id) => accepted = id));
        Assert.Contains("Nothing relevant was found", One(cut, "[data-testid=chat-no-project-evidence]").TextContent, StringComparison.Ordinal);
        // A single origin is said once by the summary line instead of a label on every paragraph.
        Assert.Empty(All(cut, "[data-testid=chat-origin]"));
        Assert.Contains("Model knowledge (not verified)", One(cut, "[data-testid=chat-attribution-summary]").TextContent, StringComparison.Ordinal);
        Assert.Empty(All(cut, "[data-testid=chat-sources-button]"));
        One(cut, "[data-testid=chat-regenerate]").Click();
        Assert.True(regenerated);
        Assert.Contains("I prefer short answers", One(cut, "[data-testid=chat-memory-proposal]").TextContent, StringComparison.Ordinal);
        One(cut, "[data-testid=chat-memory-accept]").Click();
        Assert.Equal(5, accepted);
    }

    [Fact]
    public void Answers_can_be_rated_and_streaming_answers_show_a_cursor()
    {
        string? rated = "none";
        var cut = context.Render<ChatAnswer>(p => p.Add(a => a.Message, Answer("Fine.") with { Feedback = "up" })
            .Add(a => a.OnFeedback, (string? value) => rated = value));
        var up = One(cut, "[data-testid=chat-feedback-up]");
        Assert.Equal("true", up.GetAttribute("aria-pressed"));
        Assert.Equal("Helpful", up.GetAttribute("aria-label"));
        Assert.Equal("false", One(cut, "[data-testid=chat-feedback-down]").GetAttribute("aria-pressed"));
        up.Click();
        Assert.Null(rated);
        One(cut, "[data-testid=chat-feedback-down]").Click();
        Assert.Equal("down", rated);
        // The model's display name is shown, its reference is the tooltip; the time of the answer is in the header.
        var named = context.Render<ChatAnswer>(p => p.Add(a => a.Message, Answer("Fine.") with { Model = "local:qwen3-4b-q4km", CreatedAt = DateTimeOffset.UtcNow }).Add(a => a.ModelName, "Qwen3 4B"));
        Assert.Equal("Qwen3 4B", One(named, "[data-testid=chat-answer-model]").TextContent);
        Assert.Equal("local:qwen3-4b-q4km", One(named, "[data-testid=chat-answer-model]").GetAttribute("title"));
        Assert.NotNull(One(named, "time.ci-chat-time"));
        var streaming = context.Render<ChatAnswer>(p => p.Add(a => a.Message, Answer("") with { Id = 0, Status = "streaming" })
            .Add(a => a.Streaming, true).Add(a => a.StreamingText, "Partial answer"));
        Assert.NotNull(One(streaming, "[data-testid=chat-answer-body] .ci-chat-cursor"));
        Assert.Empty(All(streaming, "[data-testid=chat-feedback-up]"));
    }

    [Fact]
    public void The_sources_sheet_groups_project_web_and_memory_sources_and_shows_the_selected_excerpt()
    {
        string? selected = null;
        var message = Answer("x") with
        {
            WebSources = [new ChatWebSource { Id = "W1", Url = "https://example.org/a", Domain = "example.org", Title = "Example", Text = "web text", Fetched = false, FetchError = "Timed out." }],
            Memory = [new ChatMemorySource { Id = "M1", Scope = ChatMemoryScopes.Conversation, Text = "- note" }],
        };
        var cut = context.Render<ChatSources>(p => p.Add(s => s.Message, message).Add(s => s.Selected, "S2").Add(s => s.OnSelect, (string id) => selected = id));
        Assert.Equal(["S1", "S2"], All(cut, "[data-testid=chat-source-group-project] [data-testid=chat-evidence-item]").Select(i => i.GetAttribute("data-source")));
        Assert.Contains("not cited", All(cut, "[data-testid=chat-evidence-item]")[1].TextContent, StringComparison.Ordinal);
        Assert.Equal("S2", One(cut, "[data-testid=chat-evidence-text]").Closest("[data-testid=chat-evidence-item]")!.GetAttribute("data-source"));
        var web = One(cut, "[data-testid=chat-source-group-web]");
        Assert.Contains("Snippet only", web.TextContent, StringComparison.Ordinal);
        var external = web.QuerySelector("a.ci-chat-web-title")!;
        Assert.Equal("https://example.org/a", external.GetAttribute("href"));
        Assert.Contains("noopener", external.GetAttribute("rel"), StringComparison.Ordinal);
        Assert.NotNull(One(cut, "[data-testid=chat-source-group-memory]"));
        All(cut, "[data-testid=chat-source-group-project] [data-testid=chat-evidence-item]")[0].QuerySelectorAll("button").First(b => b.TextContent.Contains("Show excerpt", StringComparison.Ordinal)).Click();
        Assert.Equal("S1", selected);
        Assert.Equal("/documents/10?line=1", All(cut, "[data-testid=chat-evidence-item]")[0].QuerySelector("a")!.GetAttribute("href"));
    }

    [Fact]
    public void The_memory_editor_saves_toggles_clears_and_exports()
    {
        string? saved = null;
        bool? toggled = null;
        var memory = new ChatMemoryView { Scope = ChatMemoryScopes.Conversation, Allowed = true, Enabled = false, Memory = "- one" };
        var cut = context.Render<ChatMemoryEditor>(p => p.Add(m => m.Memory, memory).Add(m => m.ExportHref, "/api/v1/chat/conversations/x/memory.md")
            .Add(m => m.OnSave, (string text) => saved = text).Add(m => m.OnToggle, (bool on) => toggled = on));
        Assert.Equal("- one", One(cut, "[data-testid=chat-memory-text]").GetAttribute("value") ?? One(cut, "[data-testid=chat-memory-text]").TextContent);
        Assert.True(One(cut, "[data-testid=chat-memory-save]").HasAttribute("disabled"));
        One(cut, "[data-testid=chat-memory-text]").Input("- one\n- two");
        One(cut, "[data-testid=chat-memory-save]").Click();
        Assert.Equal("- one\n- two", saved);
        One(cut, "[data-testid=chat-memory-enabled]").Change(true);
        Assert.True(toggled);
        Assert.Equal("/api/v1/chat/conversations/x/memory.md", One(cut, "[data-testid=chat-memory-export]").GetAttribute("href"));

        var notAllowed = context.Render<ChatMemoryEditor>(p => p.Add(m => m.Memory, memory with { Allowed = false }));
        Assert.True(One(notAllowed, "[data-testid=chat-memory-text]").HasAttribute("disabled"));
        Assert.Contains("not enabled by an administrator", notAllowed.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Filter_chips_are_toggles_or_applied_filters_never_actions()
    {
        var toggle = context.Render<ContextIndex.Web.Components.UI.FilterChip>(p => p.Add(c => c.Label, "kind").Add(c => c.Pressed, true).Add(c => c.OnClick, () => { }));
        Assert.Equal("true", One(toggle, "button").GetAttribute("aria-pressed"));
        Assert.NotNull(One(toggle, "svg"));
        Assert.Throws<InvalidOperationException>(() => context.Render<ContextIndex.Web.Components.UI.FilterChip>(p => p.Add(c => c.Label, "Open").Add(c => c.OnClick, () => { })));
    }

    [Fact]
    public void Hidden_stopped_and_streaming_answers_are_explained()
    {
        var hidden = context.Render<ChatAnswer>(p => p.Add(a => a.Message, Answer("secret [S1]", hidden: true) with { Evidence = [], Citations = [], Content = "" }));
        Assert.NotNull(One(hidden, "[data-testid=chat-answer-hidden]"));
        Assert.Empty(All(hidden, "[data-testid=chat-answer-body]"));

        var stopped = context.Render<ChatAnswer>(p => p.Add(a => a.Message, Answer("Partial", ChatMessageStatus.Stopped)));
        Assert.Contains("Stopped", stopped.Markup, StringComparison.Ordinal);

        var streaming = context.Render<ChatAnswer>(p => p.Add(a => a.Message, Answer("") with { Status = "streaming" }).Add(a => a.Streaming, true)
            .Add(a => a.StreamingPhase, "Searching the indexed sources"));
        Assert.Contains("Searching the indexed sources", One(streaming, ".ci-chat-typing").TextContent, StringComparison.Ordinal);
        Assert.Empty(All(streaming, "[data-testid=chat-sources-button]"));
        Assert.Equal("true", One(streaming, "[data-testid=chat-answer]").GetAttribute("aria-busy"));
    }

    [Fact]
    public void Download_progress_offers_the_actions_of_its_state()
    {
        var running = new ChatDownloadProgress
        {
            ModelId = "m", DisplayName = "Model", State = ChatDownloadStates.Downloading, BytesReceived = 512L * 1024 * 1024, TotalBytes = 2048L * 1024 * 1024,
        };
        var cut = context.Render<DownloadRow>(p => p.Add(d => d.Download, running));
        Assert.Contains("512.0 MB of 2.0 GB (25 %)", cut.Markup, StringComparison.Ordinal);
        Assert.NotNull(One(cut, "[data-testid=ai-download-cancel]"));

        var paused = context.Render<DownloadRow>(p => p.Add(d => d.Download, running with { State = ChatDownloadStates.Paused, Resumable = true })
            .Add(d => d.OnResume, () => { }));
        Assert.NotNull(One(paused, "[data-testid=ai-download-resume]"));
        Assert.NotNull(One(paused, "[data-testid=ai-download-discard]"));

        var failed = context.Render<DownloadRow>(p => p.Add(d => d.Download, running with { State = ChatDownloadStates.Failed, Error = "Checksum mismatch" }));
        Assert.Contains("Checksum mismatch", One(failed, "[data-testid=ai-download-error]").TextContent, StringComparison.Ordinal);
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
