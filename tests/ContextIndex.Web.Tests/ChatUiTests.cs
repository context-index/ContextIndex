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
    public void An_answer_shows_cited_and_uncited_sources_with_links_to_the_document_lines()
    {
        var cut = context.Render<ChatAnswer>(p => p.Add(a => a.Message, Answer("Orders close via the procedure [S1]. Unknown [S7].")).Add(a => a.BasePath, "/chat/abc"));
        var link = One(cut, "[data-testid=chat-answer-body] a.ci-cite");
        Assert.Equal("/chat/abc#src-5-S1", link.GetAttribute("href"));
        Assert.Contains("S7", One(cut, "[data-testid=chat-invalid-citations]").TextContent, StringComparison.Ordinal);
        var sources = All(cut, "[data-testid=chat-source]");
        Assert.Equal(["src-5-S1", "src-5-S2"], sources.Select(s => s.Id));
        Assert.Contains("is-cited", sources[0].ClassName, StringComparison.Ordinal);
        Assert.Contains("not cited", sources[1].TextContent, StringComparison.Ordinal);
        Assert.Equal("/documents/10?line=1", sources[0].QuerySelector("a")!.GetAttribute("href"));
        Assert.Contains("120 answer tokens", One(cut, "[data-testid=chat-metrics]").TextContent, StringComparison.Ordinal);
        Assert.Contains("60.0 tokens/s", One(cut, "[data-testid=chat-metrics]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Selecting_a_source_reports_it()
    {
        string? selected = null;
        var cut = context.Render<ChatAnswer>(p => p.Add(a => a.Message, Answer("Text [S1]")).Add(a => a.OnSelect, (string id) => selected = id));
        All(cut, "[data-testid=chat-source] button")[1].Click();
        Assert.Equal("S2", selected);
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
        Assert.Empty(All(streaming, "[data-testid=chat-sources]"));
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
