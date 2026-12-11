// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Rag;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>Per-paragraph source attribution: Markdown blocks, origins from validated citation markers, inheritance and the summary.</summary>
public sealed class ChatAttributionTests
{
    private static ChatEvidence Project(string id, string project, string? name = null) => new()
    {
        Id = id, ProjectId = project, ProjectName = name, DocumentId = 1, Source = "code", Path = "docs/a.md", StartLine = 1, EndLine = 4, Text = "x", MatchedBy = "hybrid",
    };

    private static ChatWebSource Web(string id, string domain) => new()
    {
        Id = id, Url = $"https://{domain}/page", Domain = domain, Text = "y",
    };

    private static readonly IReadOnlyList<ChatEvidence> Evidence = [Project("P1", "shop-backend", "Shop backend"), Project("P2", "billing")];
    private static readonly IReadOnlyList<ChatWebSource> WebSources = [Web("W1", "learn.microsoft.com"), Web("W2", "example.org")];

    [Fact]
    public void Every_paragraph_is_attributed_to_projects_web_model_or_mixed()
    {
        const string answer = "Orders are closed by usp_CloseOrder [P1].\n\nThe .NET documentation recommends async streams [W1].\n\n" +
                              "Both agree on the 14 day window [P2][W2].\n\nIn general, retries should be idempotent.";
        var attribution = AnswerAttribution.Analyze(answer, Evidence, WebSources, projectSearch: true, webSearch: true);

        Assert.Equal([ChatOrigins.Project, ChatOrigins.Web, ChatOrigins.Mixed, ChatOrigins.Model], attribution.Paragraphs.Select(p => p.Origin));
        Assert.Equal(["shop-backend"], attribution.Paragraphs[0].Projects);
        Assert.Equal(["learn.microsoft.com"], attribution.Paragraphs[1].Domains);
        Assert.Equal(["P2", "W2"], attribution.Paragraphs[2].Citations);
        Assert.Equal(ChatOrigins.Mixed, attribution.Origin);
        Assert.True(attribution.ModelKnowledge);
        // Summary: "From: Shop backend, billing, learn.microsoft.com, example.org, model".
        Assert.Equal([new ChatOriginProject("shop-backend", "Shop backend"), new ChatOriginProject("billing", "billing")], attribution.Projects);
        Assert.Equal(["learn.microsoft.com", "example.org"], attribution.Domains);
        // Offsets point at the paragraphs in the answer.
        var last = attribution.Paragraphs[^1];
        Assert.Equal("In general, retries should be idempotent.", answer.Substring(last.Start, last.Length));
    }

    [Fact]
    public void Citations_that_were_not_retrieved_are_flagged_and_never_count_as_a_source()
    {
        var attribution = AnswerAttribution.Analyze("The cache is shared [P7].\n\nIt expires after an hour [P1][W9].", Evidence, WebSources);
        Assert.Equal(ChatOrigins.Model, attribution.Paragraphs[0].Origin);
        Assert.Equal(["P7"], attribution.Paragraphs[0].InvalidCitations);
        Assert.Empty(attribution.Paragraphs[0].Citations);
        Assert.Equal(ChatOrigins.Project, attribution.Paragraphs[1].Origin);
        Assert.Equal(["W9"], attribution.Paragraphs[1].InvalidCitations);
        Assert.Empty(attribution.Domains);
    }

    [Fact]
    public void A_general_answer_without_sources_is_model_knowledge()
    {
        var attribution = AnswerAttribution.Analyze("Hello! How can I help you today?", [], [], projectSearch: false);
        var paragraph = Assert.Single(attribution.Paragraphs);
        Assert.Equal(ChatOrigins.Model, paragraph.Origin);
        Assert.Equal(ChatOrigins.Model, attribution.Origin);
        Assert.False(attribution.ProjectSearch);
        Assert.Empty(attribution.Projects);
    }

    [Fact]
    public void Memory_notes_are_an_origin_of_their_own()
    {
        IReadOnlyList<ChatMemorySource> memory = [new ChatMemorySource { Id = "M1", Scope = ChatMemoryScopes.Conversation, Text = "- Prefers C#" }];
        var attribution = AnswerAttribution.Analyze("You prefer C# [M1].\n\nThe shop uses it as well [P1][M1].", Evidence, [], memory: memory);
        Assert.Equal([ChatOrigins.Memory, ChatOrigins.Mixed], attribution.Paragraphs.Select(p => p.Origin));
        Assert.True(attribution.Memory);
        Assert.True(attribution.Paragraphs[0].Memory);
    }

    [Fact]
    public void Code_blocks_and_lead_ins_inherit_the_origin_of_the_cited_paragraph_they_belong_to()
    {
        const string answer = "## Closing an order\n\nThe procedure closes the order [P1]:\n\n```sql\nEXEC usp_CloseOrder @id;\n```\n\n" +
                              "Steps:\n\n1. Validate the order [P2].\n2. Close it [P1].\n\n```js\nconsole.log('generated example');\n```";
        var attribution = AnswerAttribution.Analyze(answer, Evidence, []);
        var kinds = attribution.Paragraphs.Select(p => (p.Kind, p.Origin, p.Inherited)).ToList();
        Assert.Equal(
        [
            (AnswerAttribution.KindHeading, ChatOrigins.None, false),
            (AnswerAttribution.KindText, ChatOrigins.Project, false),
            (AnswerAttribution.KindCode, ChatOrigins.Project, true),   // introduced by "... [P1]:"
            (AnswerAttribution.KindText, ChatOrigins.Project, true),   // "Steps:" introduces cited list items
            (AnswerAttribution.KindList, ChatOrigins.Project, false),
            (AnswerAttribution.KindList, ChatOrigins.Project, false),
            (AnswerAttribution.KindCode, ChatOrigins.Model, false),    // not introduced by a cited paragraph
        ], kinds);
        Assert.Equal(["billing"], attribution.Paragraphs[4].Projects);
        // Markers inside code never count.
        var code = AnswerAttribution.Analyze("```\nvar x = items[P1];\n```", Evidence, []);
        Assert.Equal(ChatOrigins.Model, Assert.Single(code.Paragraphs).Origin);
    }

    [Fact]
    public void Blocks_follow_markdown_structure()
    {
        const string answer = "Intro line\ncontinues here.\n\n- item one\n  nested detail\n- item two\n\n   continued after a blank line\n\n" +
                              "| a | b |\n|---|---|\n| 1 | 2 |\n\n> quoted\n\nTitle\n---\n\n```\nfenced\n\nwith a blank line\n```\nafter the fence";
        var blocks = AnswerAttribution.Split(answer);
        Assert.Equal(
        [
            AnswerAttribution.KindText, AnswerAttribution.KindList, AnswerAttribution.KindList, AnswerAttribution.KindTable,
            AnswerAttribution.KindQuote, AnswerAttribution.KindHeading, AnswerAttribution.KindCode, AnswerAttribution.KindText,
        ], blocks.Select(b => b.Kind));
        Assert.Equal("Intro line\ncontinues here.", blocks[0].Text);
        Assert.Equal("- item two\n\n   continued after a blank line", blocks[2].Text);
        Assert.Equal("```\nfenced\n\nwith a blank line\n```", blocks[6].Text);
        Assert.All(blocks, b => Assert.Equal(b.Text, answer.Substring(b.Start, b.Length)));
    }

    [Fact]
    public void Answers_stored_before_project_and_web_prefixes_still_attribute_their_s_markers()
    {
        var attribution = AnswerAttribution.Analyze("Old answer [S1].", [Project("S1", "legacy")], []);
        Assert.Equal(ChatOrigins.Project, attribution.Origin);
        Assert.Equal(["legacy"], attribution.Paragraphs[0].Projects);
    }

    [Fact]
    public void Validation_counts_web_and_memory_ids_as_known_and_ignores_urls_as_file_names()
    {
        var check = CitationValidator.Validate("See [P1] and [W1] and [M1] but not [W5]; https://example.org/guide.html explains docs/other.md.",
            Evidence, WebSources, [new ChatMemorySource { Id = "M1", Scope = ChatMemoryScopes.Conversation, Text = "x" }]);
        Assert.Equal(["P1"], check.Valid.Select(c => c.Id));
        Assert.Equal(["W1", "M1"], check.WebCited);
        Assert.Equal(["W5"], check.Invalid);
        Assert.Equal(["docs/other.md"], check.UnknownFiles);
        // Without project evidence, file names are not checked (general answers may name any file).
        Assert.Empty(CitationValidator.Validate("Use Program.cs.", [], []).UnknownFiles);
    }

    [Fact]
    public void The_prompt_matches_the_switched_on_modes()
    {
        var general = PromptBuilder.Build("Explain async in C#", "en", new PromptSources([], [], ProjectSearch: false, WebSearch: false), [new HistoryTurn("hi", "Hello!")]);
        Assert.Contains("general knowledge", general[0].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("[P1]", general[0].Content, StringComparison.Ordinal);
        Assert.Equal("Explain async in C#", general[^1].Content);
        Assert.Equal(4, general.Count);

        var both = PromptBuilder.Build("What changed?", "de", new PromptSources([Project("P1", "shop")], [Web("W1", "learn.microsoft.com")], true, true), [], nonce: "00ff");
        Assert.Contains("[P1] or [W2][P3]", both[0].Content, StringComparison.Ordinal);
        Assert.Contains("Answer in German", both[0].Content, StringComparison.Ordinal);
        var turn = both[^1].Content;
        Assert.Contains("<source id=\"P1\" project=\"shop\"", turn, StringComparison.Ordinal);
        Assert.Contains("<source id=\"W1\" site=\"learn.microsoft.com\" url=\"https://learn.microsoft.com/page\"", turn, StringComparison.Ordinal);
        Assert.Equal(2, turn.Split("</source-00ff>").Length - 1);

        var nothing = PromptBuilder.CurrentTurn("q", new PromptSources([], [], true, true), "1");
        Assert.Contains("The search in the user's projects found nothing", nothing, StringComparison.Ordinal);
        Assert.Contains("The web search returned no usable results", nothing, StringComparison.Ordinal);

        var memory = PromptBuilder.Build("q", "en", new PromptSources([], [], false, false)
            { Memory = [new ChatMemorySource { Id = "M1", Scope = ChatMemoryScopes.Conversation, Text = "- likes tables" }] }, []);
        Assert.Contains("memory notes (ids M1, M2)", memory[0].Content, StringComparison.Ordinal);
        Assert.Contains("<source id=\"M1\" type=\"memory\"", memory[^1].Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Remember that I prefer short answers.", "I prefer short answers")]
    [InlineData("please remember: the staging server is ci-stage-02", "The staging server is ci-stage-02")]
    [InlineData("Merke dir, dass wir PostgreSQL 17 nutzen", "Wir PostgreSQL 17 nutzen")]
    [InlineData("How do I remember things?", null)]
    [InlineData("Remember that the password=Pa55word-for-tests-only is used", "The password=[REDACTED] is used")]
    public void Explicit_remember_requests_become_redacted_proposals(string question, string? expected) =>
        Assert.Equal(expected, MemoryNotes.DetectProposal(question));

    [Fact]
    public void Memory_is_sanitized_and_cut_to_its_budget_keeping_the_latest_notes()
    {
        var text = MemoryNotes.Sanitize($"- token {FakeSecrets.GitHubToken}\r\n- ok\u0007", out var redacted);
        Assert.True(redacted);
        Assert.Equal("- token [REDACTED]\n- ok", text);

        var long_ = string.Join('\n', Enumerable.Range(1, 400).Select(i => $"- note number {i}"));
        var notes = MemoryNotes.ForPrompt(long_, "- global note", 200);
        Assert.Equal("M1", notes[0].Id);
        Assert.True(notes[0].Truncated);
        Assert.EndsWith("- note number 400", notes[0].Text, StringComparison.Ordinal);
        Assert.True(notes.Sum(n => n.EstimatedTokens) <= 200);
    }
}
