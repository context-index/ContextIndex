// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Sqlite.Documentation;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Tools;
using ContextIndex.Web.Chat;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// The product documentation: which questions are about ContextIndex and its dashboard (nine languages; never questions about the user's
/// code), how the embedded pages are parsed, linked and searched.
/// </summary>
public sealed class DocumentationSourceTests : IDisposable
{
    private static readonly DashboardNames Names = new();
    private readonly ProductDocumentation documentation = new(new ContextIndexOptions());

    public void Dispose() => documentation.Dispose();

    [Theory]
    [InlineData("What is ContextIndex?", "en")]
    [InlineData("How do I add a project in the dashboard?", "en")]
    [InlineData("Where is the system monitor?", "en")]
    [InlineData("What does the Local AI models page do?", "en")]
    [InlineData("Wie ändere ich etwas auf der Seite Einstellungen?", "de")]
    [InlineData("Wo finde ich den Systemmonitor?", "de")]
    [InlineData("كيف أغيّر شيئًا في صفحة الإعدادات؟", "ar")]
    [InlineData("أين مراقب النظام؟", "ar")]
    [InlineData("Où est le moniteur système ?", "fr")]
    [InlineData("¿Cómo se cambia el idioma en el panel de control?", "es")]
    [InlineData("Come si aggiunge un progetto nella dashboard?", "it")]
    [InlineData("Como se adiciona um projeto no painel?", "pt")]
    [InlineData("Sistem izleyicisi nerede?", "tr")]
    [InlineData("Πού βρίσκω τον πίνακα ελέγχου;", "el")]
    public void Questions_about_the_dashboard_are_recognized(string question, string language) =>
        Assert.True(DocumentationTool.Asks(question, language, Names), question);

    [Theory]
    [InlineData("hello", "en")]
    [InlineData("How do I read a text file line by line in C#?", "en")]
    [InlineData("How do I build a dashboard in React?", "en")]
    [InlineData("How do I change the settings of my app?", "en")]
    [InlineData("Where is the search function?", "en")]
    [InlineData("Which classes are in the shop project?", "en")]
    [InlineData("How many files does my project have?", "en")]
    [InlineData("Where is the ChatService class in ContextIndex?", "en")]
    [InlineData("Fix the settings page in SettingsPage.razor", "en")]
    [InlineData("Wie baue ich eine Schaltfläche in meiner App?", "de")]
    [InlineData("ما هي مشاريعي؟", "ar")]
    public void Questions_about_the_users_code_and_other_things_are_not(string question, string language) =>
        Assert.False(DocumentationTool.Asks(question, language, Names), question);

    [Fact]
    public void Pages_are_parsed_into_sections_with_plain_text_and_anchors()
    {
        var chunks = ProductDocumentation.Parse("user-guide/sample",
            "---\r\ntitle: Sample page\r\ndescription: What it is.\r\n---\r\n{/* licence */}\r\nimport Screenshot from '@site/src/components/Screenshot';\r\n\r\n" +
            "Intro with <span class=\"ci-ui\" data-key=\"Settings\">Settings</span> and [a link](../other.md).\r\n\r\n" +
            "## First part {#first}\r\n\r\n<Screenshot id=\"x\"\r\n  alt=\"y\" />\r\n\r\n:::warning[Careful]\r\nUse `<PublicBaseUrl>`.\r\n:::\r\n\r\n```bash\r\n# not a heading\r\n```\r\n\r\n" +
            "## Ask a question, then stop!\r\nText.\r\n## Ask a question, then stop!\r\nMore.\r\n");
        Assert.Equal(new string?[] { null, "first", "ask-a-question-then-stop", "ask-a-question-then-stop-1" }, chunks.Select(c => c.Anchor));
        Assert.Equal("Sample page", chunks[0].Title);
        Assert.Contains("What it is.", chunks[0].Text, StringComparison.Ordinal);
        Assert.Contains("Intro with Settings and a link.", chunks[0].Text, StringComparison.Ordinal);
        Assert.Equal("Sample page › First part", chunks[1].Title);
        Assert.Contains("Careful", chunks[1].Text, StringComparison.Ordinal);
        Assert.Contains("`<PublicBaseUrl>`", chunks[1].Text, StringComparison.Ordinal);
        Assert.Contains("# not a heading", chunks[1].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Screenshot", chunks[1].Text, StringComparison.Ordinal);
        Assert.DoesNotContain(":::", chunks[1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Links_follow_the_documentation_sites_routes()
    {
        Assert.Equal("getting-started", ProductDocumentation.Route("getting-started/index.mdx"));
        Assert.Equal("user-guide/ai-chat", ProductDocumentation.Route("user-guide/ai-chat.mdx"));
        Assert.Equal("https://docs.contextindex.ch/docs/user-guide/ai-chat#answer-sources",
            ProductDocumentation.Url("https://docs.contextindex.ch/", "en", "user-guide/ai-chat", "answer-sources"));
        Assert.Equal("https://docs.contextindex.ch/de/docs/getting-started",
            ProductDocumentation.Url("https://docs.contextindex.ch", "de", "getting-started", null));
        Assert.Equal("", ProductDocumentation.Url("", "en", "getting-started", null));
        Assert.Contains(ProductDocumentation.Parse("user-guide/ai-chat", ProductDocumentation.ReadPages("en")["user-guide/ai-chat"]),
            c => c.Anchor == "answer-sources");
    }

    [Theory]
    [InlineData("en", "add a project", "https://docs.contextindex.ch/docs/")]
    [InlineData("de", "Wie füge ich ein Projekt hinzu?", "https://docs.contextindex.ch/de/docs/")]
    [InlineData("ar", "كيف أضيف مشروعًا؟", "https://docs.contextindex.ch/ar/docs/")]
    [InlineData("xx", "add a project", "https://docs.contextindex.ch/docs/")]
    public void The_pages_of_the_language_are_searched(string language, string query, string prefix)
    {
        var sections = documentation.Search(query, language, 3);
        Assert.NotEmpty(sections);
        Assert.All(sections, s =>
        {
            Assert.StartsWith(prefix, s.Url, StringComparison.Ordinal);
            Assert.NotEmpty(s.Title);
            Assert.NotEmpty(s.Text);
        });
        var result = DocumentationTool.Execute(documentation, query, language);
        Assert.Equal(ChatTools.Documentation, result.Tool);
        Assert.Equal(sections.Select(s => s.Url).Distinct(), DocumentationTool.Links(result.Text).Select(l => l.Url));
    }

    [Fact]
    public void What_the_documentation_does_not_cover_is_said()
    {
        Assert.Empty(documentation.Search("zzqxv", "de", 3));
        var result = DocumentationTool.Execute(documentation, "zzqxv", "en");
        Assert.Contains("no page about this question", result.Text, StringComparison.Ordinal);
        Assert.Equal(0, result.ResultCount);
    }
}

/// <summary>The chat answers a question about the dashboard from the documentation first, in every mode and without a project permission.</summary>
public sealed class DocumentationChatTests(AssistantFixture fixture) : IClassFixture<AssistantFixture>
{
    [Fact]
    public async Task A_general_chat_answers_from_the_documentation_with_page_links()
    {
        var user = await fixture.ScopeAsync(fixture.BobId);
        var conversation = (await fixture.CreateAsync(user, projectSearch: false, model: FakeChatBackend.Smart)).Conversation.Id;
        var events = await fixture.AskAsync(user, conversation, "How do I add a project in the dashboard?");
        var data = Assert.Single(events, e => e.Type == ChatStreamEventTypes.Tool).ProjectData!;
        Assert.Equal(ChatTools.Documentation, data.Tool);
        Assert.Equal("D1", data.Id);
        Assert.Equal(ChatToolTriggers.Question, data.Trigger);
        Assert.Empty(data.ProjectIds);
        Assert.NotEmpty(DocumentationTool.Links(data.Text));

        var prompt = fixture.Factory.Fake.Requests.Last().Messages;
        Assert.Contains("say that the ContextIndex documentation does not cover it", prompt[0].Content, StringComparison.Ordinal);
        Assert.Contains("<source id=\"D1\" type=\"documentation\" tool=\"search_documentation\">", prompt[^1].Content, StringComparison.Ordinal);

        var done = Assert.Single(events, e => e.IsTerminal).Message!;
        Assert.Equal(ChatMessageStatus.Complete, done.Status);
        Assert.Equal(ChatTools.Documentation, Assert.Single(done.ProjectData).Tool);
    }

    [Fact]
    public async Task With_project_search_the_documentation_comes_first_and_only_for_questions_about_the_product()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var conversation = (await fixture.CreateAsync(alice, projectSearch: true)).Conversation.Id;
        await fixture.AskAsync(alice, conversation, "Wie ändere ich etwas auf der Seite Einstellungen?", "de");
        var turn = fixture.Factory.Fake.Requests.Last().Messages[^1].Content;
        Assert.Contains("<source id=\"D1\" type=\"documentation\"", turn, StringComparison.Ordinal);
        Assert.Contains("https://docs.contextindex.ch/de/docs/", turn, StringComparison.Ordinal);
        var projectData = turn.IndexOf("Project data (looked up in the index", StringComparison.Ordinal);
        Assert.True(projectData < 0 || projectData > turn.IndexOf("type=\"documentation\"", StringComparison.Ordinal), turn);

        await fixture.AskAsync(alice, conversation, "How is a listing published?");
        Assert.DoesNotContain("type=\"documentation\"", fixture.Factory.Fake.Requests.Last().Messages[^1].Content, StringComparison.Ordinal);
    }
}
