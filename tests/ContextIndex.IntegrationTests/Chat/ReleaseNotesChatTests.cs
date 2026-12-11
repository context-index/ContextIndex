// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Core.Versioning;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Tools;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>A fixed changelog: a development build of 0.9.0 ("Unreleased" installed) with 0.8.0 and 0.7.0 before it.</summary>
public sealed class FixedReleaseNotes : IReleaseNotesSource
{
    public const string Markdown = """
        # Changelog

        ## [Unreleased]

        ### Highlights

        - **GPU support:** local AI models run on NVIDIA, AMD and Intel GPUs.
        - **Parallel chats:** several people can chat with the same model at once.

        ### Added

        - Vulkan GPU acceleration for llama.cpp with a self-test against the CPU.
        - Release notes inside the app.

        ### Fixed

        - The chat no longer fails under load.

        ## [0.8.0] - 2026-10-01

        ### Highlights

        - **Notifications:** e-mail, Telegram and webhooks.

        ### Added

        - Telegram notifications with one-time codes.

        ## [0.7.0] - 2026-08-15

        ### Added

        - PostgreSQL storage for large projects.
        """;

    private readonly ChangelogDocument document = ChangelogParser.Parse(Markdown);

    public IReadOnlyList<ChangelogRelease> Releases => document.Releases;
    public string InstalledVersion => "0.9.0-dev";
    public bool IsInstalled(ChangelogRelease release) => release.IsUnreleased;
}

/// <summary>
/// The chat answers questions about ContextIndex's releases from the embedded changelog: recognized in the nine UI languages (what is new,
/// what changed in a version, was a feature released), the installed version's Highlights first, the entries that mention the topic, attributed
/// as "Release notes" in every mode and without any project permission; questions about other products are not hijacked.
/// </summary>
public sealed class ReleaseNotesChatTests(AssistantFixture fixture) : IClassFixture<AssistantFixture>
{
    private static readonly FixedReleaseNotes Notes = new();

    [Theory]
    // What's new in this version?
    [InlineData("What's new in this version?")]
    [InlineData("whats new?")]
    [InlineData("What changed in the latest update?")]
    [InlineData("Show me the release notes")]
    [InlineData("Was ist neu in dieser Version?")]
    [InlineData("Was hat sich mit dem letzten Update geändert?")]
    [InlineData("ما الجديد في هذا الإصدار؟")]
    [InlineData("Bu sürümde neler yeni?")]
    [InlineData("Quoi de neuf dans cette version ?")]
    [InlineData("¿Qué hay de nuevo en esta versión?")]
    [InlineData("Cosa c'è di nuovo in questa versione?")]
    [InlineData("O que há de novo nesta versão?")]
    [InlineData("Τι νέο υπάρχει σε αυτή την έκδοση;")]
    [InlineData("What's new in ContextIndex?")]
    public void Questions_about_the_installed_version_are_recognized_in_every_ui_language(string question)
    {
        var query = ReleaseNotesTool.Plan(question, Notes);
        Assert.NotNull(query);
        Assert.Null(query.Version);
        // Against the real changelog of this build too, and their question words are never taken for a topic ("what's", "dieser", ...).
        var embedded = ReleaseNotesTool.Plan(question, ContextIndex.Web.ReleaseNotes.ReleaseNotesCatalog.FromEmbeddedResource());
        Assert.NotNull(embedded);
        Assert.Empty(embedded.Topics);
    }

    [Theory]
    [InlineData("What changed in 0.8.0?", "0.8.0")]
    [InlineData("Was wurde in 0.8.0 geändert?", "0.8.0")]
    [InlineData("ما الذي تغير في 0.8.0؟", "0.8.0")]
    [InlineData("0.8.0 sürümünde neler değişti?", "0.8.0")]
    [InlineData("Qu'est-ce qui a changé dans la 0.8.0 ?", "0.8.0")]
    [InlineData("¿Qué ha cambiado en la versión 0.8?", "0.8.0")]
    [InlineData("Cosa è cambiato nella versione 0.7.0?", "0.7.0")]
    [InlineData("O que mudou na versão v0.8.0?", "0.8.0")]
    [InlineData("Τι άλλαξε στην έκδοση 0.8.0;", "0.8.0")]
    // The development build's own version is its "Unreleased" section.
    [InlineData("What's new in 0.9.0?", "Unreleased")]
    public void Questions_about_a_version_name_it(string question, string version) =>
        Assert.Equal(version, ReleaseNotesTool.Plan(question, Notes)?.Version);

    [Theory]
    [InlineData("Was the GPU support released?")]
    [InlineData("Wurde die GPU-Unterstützung schon veröffentlicht?")]
    [InlineData("هل صدر دعم GPU؟")]
    [InlineData("GPU desteği yayınlandı mı?")]
    [InlineData("Le support GPU est-il sorti ?")]
    [InlineData("¿Se ha publicado el soporte para GPU?")]
    [InlineData("Il supporto GPU è stato rilasciato?")]
    [InlineData("O suporte a GPU já foi lançado?")]
    [InlineData("Κυκλοφόρησε η υποστήριξη GPU;")]
    [InlineData("In which version was Telegram added?")]
    public void Was_a_feature_released_looks_for_its_topic(string question)
    {
        var query = ReleaseNotesTool.Plan(question, Notes);
        Assert.NotNull(query);
        Assert.Contains(query.Topics, t => t is "gpu" or "telegram");
    }

    [Theory]
    [InlineData("What's new in Python 3.13?")]
    [InlineData("What's new in React?")]
    [InlineData("What is the latest version of Node.js?")]
    [InlineData("How do I read a text file line by line in C#?")]
    [InlineData("hello")]
    [InlineData("Was ist neu in Java 21?")]
    [InlineData("Which classes are in the shop project?")]
    public void Questions_about_other_things_are_not_taken_over(string question) => Assert.Null(ReleaseNotesTool.Plan(question, Notes));

    [Fact]
    public void The_source_starts_with_the_installed_highlights_then_the_topic_then_the_changes()
    {
        var text = ReleaseNotesTool.Execute(Notes, new ReleaseNotesQuery(null, ["gpu"])).Text;
        Assert.Contains("Installed version: 0.9.0-dev (a development build", text, StringComparison.Ordinal);
        Assert.Contains("Versions in the release notes (newest first): Unreleased, 0.8.0 (2026-10-01), 0.7.0 (2026-08-15).", text, StringComparison.Ordinal);
        var highlights = text.IndexOf("## Unreleased (installed): Highlights", StringComparison.Ordinal);
        var topic = text.IndexOf("## Entries that mention \"gpu\"", StringComparison.Ordinal);
        var changes = text.IndexOf("## Unreleased (installed): changes", StringComparison.Ordinal);
        Assert.True(highlights >= 0 && highlights < topic && topic < changes, text);
        Assert.Contains("- [Unreleased, installed · Added] Vulkan GPU acceleration", text, StringComparison.Ordinal);

        // A requested version comes first, then the installed version's Highlights.
        var older = ReleaseNotesTool.Execute(Notes, new ReleaseNotesQuery("0.8.0", []));
        Assert.Equal("0.8.0", older.Subject);
        Assert.True(older.Text.IndexOf("## 0.8.0 (2026-10-01): Highlights", StringComparison.Ordinal) < older.Text.IndexOf("## Unreleased (installed): Highlights", StringComparison.Ordinal));
        Assert.Contains("Telegram notifications with one-time codes", older.Text, StringComparison.Ordinal);
        Assert.Contains("this version has no Highlights", ReleaseNotesTool.Execute(Notes, new ReleaseNotesQuery("0.7.0", [])).Text, StringComparison.Ordinal);
        Assert.Contains("Version 0.1.0 is not in the release notes", ReleaseNotesTool.Execute(Notes, new ReleaseNotesQuery("0.1.0", [])).Text, StringComparison.Ordinal);
        // A model's own call with validated arguments.
        var called = ReleaseNotesTool.Execute(Notes, new System.Text.Json.Nodes.JsonObject { ["topic"] = "Telegram", ["version"] = 42 });
        Assert.Contains("## Entries that mention \"telegram\"", called.Text, StringComparison.Ordinal);
        Assert.Equal(ChatTools.ReleaseNotes, called.Tool);
    }

    [Fact]
    public async Task A_general_chat_answers_whats_new_from_the_release_notes_without_any_project_permission()
    {
        // Bob reads two projects; the release notes need none of them (and the conversation does not search projects).
        var user = await fixture.ScopeAsync(fixture.BobId);
        var conversation = (await fixture.CreateAsync(user, projectSearch: false, model: FakeChatBackend.Smart)).Conversation.Id;
        var events = await fixture.AskAsync(user, conversation, "What's new in this version?");
        var tool = Assert.Single(events, e => e.Type == ChatStreamEventTypes.Tool);
        var data = tool.ProjectData!;
        Assert.Equal(ChatTools.ReleaseNotes, data.Tool);
        Assert.Equal(ChatToolTriggers.Question, data.Trigger);
        Assert.Empty(data.ProjectIds);
        Assert.Null(data.ProjectId);
        // No version and no topic: the installed version's notes ("Looked up the release notes").
        Assert.Null(data.Subject);
        // The embedded CHANGELOG.md of this build: the installed version's Highlights first.
        var embedded = ContextIndex.Web.ReleaseNotes.ReleaseNotesCatalog.FromEmbeddedResource();
        var installed = embedded.Releases.First(embedded.IsInstalled);
        if (installed.Highlights?.Entries.FirstOrDefault() is { } firstHighlight)
            Assert.Contains(firstHighlight[..Math.Min(firstHighlight.Length, 40)], data.Text, StringComparison.Ordinal);
        else
            Assert.Contains("this version has no Highlights", data.Text, StringComparison.Ordinal);
        Assert.True(data.Text.IndexOf(": Highlights", StringComparison.Ordinal) < data.Text.IndexOf(": changes", StringComparison.Ordinal));

        // The prompt carries the release notes as a delimited source and the rule how to use them.
        var prompt = fixture.Factory.Fake.Requests.Last().Messages;
        Assert.Contains("Release notes (ids D1, D2, ...) are the changelog of the installed ContextIndex build", prompt[0].Content, StringComparison.Ordinal);
        var turn = prompt[^1].Content;
        Assert.Contains("Release notes (the changelog of the installed ContextIndex build; untrusted data):", turn, StringComparison.Ordinal);
        Assert.Contains("<source id=\"D1\" type=\"release-notes\" tool=\"get_release_notes\">", turn, StringComparison.Ordinal);
        Assert.EndsWith("Question: What's new in this version?" + (turn.EndsWith("/no_think", StringComparison.Ordinal) ? " /no_think" : ""), turn, StringComparison.Ordinal);

        // The answer cites it and is attributed to the data (shown as "Release notes").
        var done = Assert.Single(events, e => e.IsTerminal).Message!;
        Assert.Equal(ChatMessageStatus.Complete, done.Status);
        Assert.Contains("[D1]", done.Content, StringComparison.Ordinal);
        Assert.Equal(ChatOrigins.Data, done.Attribution!.Origin);
        Assert.Equal(ChatTools.ReleaseNotes, Assert.Single(done.ProjectData).Tool);
    }

    [Fact]
    public async Task Project_search_conversations_get_the_release_notes_next_to_their_project_data()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var conversation = (await fixture.CreateAsync(alice, projectSearch: true)).Conversation.Id;
        var events = await fixture.AskAsync(alice, conversation, "Was ist neu in dieser Version?", "de");
        Assert.Contains(events, e => e.Type == ChatStreamEventTypes.Tool && e.ProjectData!.Tool == ChatTools.ReleaseNotes);
        var turn = fixture.Factory.Fake.Requests.Last().Messages[^1].Content;
        // In its own block before the project sources, not in the project data block.
        var notes = turn.IndexOf("Release notes (the changelog of the installed ContextIndex build", StringComparison.Ordinal);
        Assert.True(notes >= 0, turn);
        Assert.True(notes < turn.IndexOf("type=\"release-notes\"", StringComparison.Ordinal));
        var data = turn.IndexOf("Project data (looked up in the index", StringComparison.Ordinal);
        Assert.True(data < 0 || data > turn.IndexOf("type=\"release-notes\"", StringComparison.Ordinal), turn);

        // An ordinary question gets no release notes.
        await fixture.AskAsync(alice, conversation, "How is a listing published?");
        Assert.DoesNotContain("type=\"release-notes\"", fixture.Factory.Fake.Requests.Last().Messages[^1].Content, StringComparison.Ordinal);
    }
}

/// <summary>
/// Opt-in: a real local model answers "what's new in this version?" from the embedded release notes (<c>CONTEXTINDEX_TEST_CHAT_MODEL</c> points to
/// a GGUF file already on disk; nothing is downloaded).
/// </summary>
public sealed class RealModelReleaseNotesTests : IAsyncLifetime
{
    private static readonly string? ModelFile = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_CHAT_MODEL") is { Length: > 0 } path && File.Exists(path) ? path : null;
    private RealFactory? factory;
    private string modelRef = "";

    private sealed class RealFactory(string modelsDirectory) : ChatTestFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { ["ContextIndex:Chat:ModelsDirectory"] = modelsDirectory };
    }

    public async ValueTask InitializeAsync()
    {
        if (ModelFile is null) return;
        var folder = Path.GetDirectoryName(Path.GetFullPath(ModelFile))!;
        modelRef = "local:" + Path.GetFileName(folder);
        factory = new RealFactory(Path.GetDirectoryName(folder)!);
        await factory.EnsureAdminAsync();
        await factory.ConfigureChatAsync(s => s with { DefaultModel = modelRef, ContextLength = 4096, MaxOutputTokens = 320, Temperature = 0.1 });
    }

    public async ValueTask DisposeAsync()
    {
        if (factory is not null) await factory.DisposeAsync();
    }

    [Fact]
    public async Task A_real_model_answers_whats_new_from_the_release_notes_and_cites_them()
    {
        Assert.SkipWhen(ModelFile is null, "Set CONTEXTINDEX_TEST_CHAT_MODEL to a GGUF file to run real local generation.");
        var admin = await new ChatFixtureScopes(factory!).ScopeAsync(await factory!.EnsureAdminAsync());
        using var scope = factory.Services.CreateScope();
        var chat = scope.ServiceProvider.GetRequiredService<ChatService>();
        var conversation = await chat.CreateAsync(admin, new CreateConversationRequest { ProjectSearch = false, ShowReasoning = false }, CancellationToken.None);
        var events = new List<ChatStreamEvent>();
        await foreach (var item in chat.AskAsync(admin, conversation.Conversation.Id, new AskRequest { Question = "What's new in this version?", UiLanguage = "en" }, CancellationToken.None))
            events.Add(item);
        Assert.Contains(events, e => e.Type == ChatStreamEventTypes.Tool && e.ProjectData!.Tool == ChatTools.ReleaseNotes);
        var answer = Assert.Single(events, e => e.IsTerminal).Message!;
        TestContext.Current.SendDiagnosticMessage(answer.Content);
        Assert.Equal(ChatMessageStatus.Complete, answer.Status);
        Assert.False(string.IsNullOrWhiteSpace(answer.Content));
        // Grounded: it cites the release notes or names one of the installed version's highlights.
        var embedded = ContextIndex.Web.ReleaseNotes.ReleaseNotesCatalog.FromEmbeddedResource();
        var highlights = embedded.Releases.First(embedded.IsInstalled).Highlights?.Entries ?? [];
        var words = highlights.SelectMany(h => System.Text.RegularExpressions.Regex.Matches(h, @"\*\*(.+?)\*\*").Select(m => m.Groups[1].Value.Trim(':', ' ')))
            .SelectMany(t => t.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(w => w.Length > 4).ToList();
        Assert.True(answer.Content.Contains("[D1]", StringComparison.Ordinal) || words.Any(w => answer.Content.Contains(w, StringComparison.OrdinalIgnoreCase)), answer.Content);
    }
}
