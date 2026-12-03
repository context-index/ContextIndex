// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json.Nodes;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Analytics;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Chat.Tools;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>Three readable projects (one large) and one unreadable project for the assistant tests.</summary>
public sealed class AssistantFixture : IAsyncLifetime
{
    public ChatTestFactory Factory { get; } = new();
    public string AliceId { get; private set; } = "";
    public string BobId { get; private set; } = "";
    public string AdminId { get; private set; } = "";
    public string AdvancedCalculatorFolder => Path.Combine(Factory.Root, "sources", "advanced-calculator");

    public async ValueTask InitializeAsync()
    {
        AdminId = await Factory.EnsureAdminAsync();
        await Factory.UseHashEmbeddingsAsync();
        await Factory.CreateIndexedProjectAsync("advanced-calculator", new Dictionary<string, string>
        {
            ["src/Listing.cs"] = "namespace AdvancedCalculator;\n\npublic sealed class Listing\n{\n    public string Title { get; set; } = \"\";\n    public void Publish() { }\n}\n\npublic sealed class ListingImage { }\n",
            ["src/Seller.cs"] = "namespace AdvancedCalculator;\n\npublic class Seller\n{\n    public void Verify() { }\n}\n\npublic interface ISellerRepository { }\n",
            ["src/Invoice.cs"] = "namespace AdvancedCalculator;\n\n/// <summary>Invoice export for sellers.</summary>\npublic sealed class InvoiceExporter\n{\n    public void Export() { }\n}\n",
            ["docs/readme.md"] = "# Advanced Calculator\n\nA marketplace. The invoice export runs nightly.\n",
            ["appsettings.json"] = "{ \"Payments\": { \"ApiKey\": \"sk-live-abcdefghijklmnopqrstuvwxyz123456\" } }\n",
        });
        // Files on disk that are not indexed: build output, an image, a secret.
        Directory.CreateDirectory(Path.Combine(AdvancedCalculatorFolder, "bin", "Debug"));
        await File.WriteAllBytesAsync(Path.Combine(AdvancedCalculatorFolder, "bin", "Debug", "AdvancedCalculator.dll"), [0x4D, 0x5A, 0, 0, 1]);
        await File.WriteAllBytesAsync(Path.Combine(AdvancedCalculatorFolder, "logo.ico"), [0, 0, 1, 0, 0]);
        await File.WriteAllTextAsync(Path.Combine(AdvancedCalculatorFolder, ".env"), "DB_PASSWORD=very-secret-value-123\n");
        await File.WriteAllTextAsync(Path.Combine(AdvancedCalculatorFolder, "notes.unindexed"), "line one\nline two\n");
        // Indexed types written after the index run: the disk fallback reads them (an index run would include them).
        await File.WriteAllTextAsync(Path.Combine(AdvancedCalculatorFolder, "docs", "later.md"), "line one\nline two\n");
        await File.WriteAllBytesAsync(Path.Combine(AdvancedCalculatorFolder, "docs", "blob.md"), [0x23, 0x20, 0, 0, 1]);
        await File.WriteAllTextAsync(Path.Combine(Factory.Root, "sources", "outside.txt"), "OUTSIDE-CANARY\n");

        await Factory.CreateIndexedProjectAsync("shop", new Dictionary<string, string>
        {
            ["docs/billing.md"] = "# Billing\n\nThe shop creates an invoice for every paid order and mails it to the customer.\n",
        });
        // A large project whose passages would fill the whole ranking.
        var huge = Enumerable.Range(1, 40).ToDictionary(i => $"docs/invoice-{i:00}.md",
            i => $"# Invoice export {i}\n\nInvoice export step {i}: the invoice export writes invoice rows, invoice totals and invoice numbers for the invoice archive.\n");
        await Factory.CreateIndexedProjectAsync("huge", huge);
        await Factory.CreateIndexedProjectAsync("secret", new Dictionary<string, string> { ["docs/plan.md"] = "# Secret plan\n\nInvoice SECRET-CANARY-991.\n" });

        AliceId = await Factory.CreateUserAsync("alice-assistant", Roles.Reader);
        BobId = await Factory.CreateUserAsync("bob-assistant", Roles.Reader);
        foreach (var project in new[] { "advanced-calculator", "shop", "huge" })
        {
            await Factory.GrantAsync(project, PrincipalType.User, AliceId, AccessLevel.Read);
            await Factory.GrantAsync(project, PrincipalType.User, BobId, AccessLevel.Read);
        }
        await Factory.ConfigureChatAsync(s => s with { ActiveModels = [FakeChatBackend.Second, FakeChatBackend.Smart] });
    }

    public Task<AccessScope> ScopeAsync(string userId) => new ChatFixtureScopes(Factory).ScopeAsync(userId);

    public async Task<List<ChatStreamEvent>> AskAsync(AccessScope user, Guid conversation, string question, string? uiLanguage = "en")
    {
        using var scope = Factory.Services.CreateScope();
        var events = new List<ChatStreamEvent>();
        await foreach (var item in scope.ServiceProvider.GetRequiredService<ChatService>()
                           .AskAsync(user, conversation, new AskRequest { Question = question, UiLanguage = uiLanguage }, CancellationToken.None))
            events.Add(item);
        return events;
    }

    public async Task<ChatConversationDetails> CreateAsync(AccessScope user, bool projectSearch = true, string? model = null, bool? showReasoning = null)
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ChatService>().CreateAsync(user, new CreateConversationRequest
        {
            // Explicit (off unless asked): the user's remembered Think choice must not leak from one test into another.
            ProjectSearch = projectSearch, Model = model, ShowReasoning = showReasoning ?? false,
        }, CancellationToken.None);
    }

    public async ValueTask DisposeAsync() => await Factory.DisposeAsync();
}

/// <summary>
/// The assistant end to end with real indexes: project tools (authorization, path policy, redaction, disk counts), function calling, visible
/// reasoning, the language rule, balanced retrieval over several projects and the chat analytics (aggregation and per-user isolation).
/// </summary>
public sealed class ChatAssistantPipelineTests(AssistantFixture fixture) : IClassFixture<AssistantFixture>
{
    private ChatTestFactory Factory => fixture.Factory;

    private static ChatStreamEvent Final(List<ChatStreamEvent> events) => Assert.Single(events, e => e.IsTerminal);

    private async Task<T> WithAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = Factory.Services.CreateScope();
        return await action(scope.ServiceProvider);
    }

    [Fact]
    public async Task A_counting_question_looks_up_exact_statistics_before_the_answer()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var conversation = await fixture.CreateAsync(alice);
        var events = await fixture.AskAsync(alice, conversation.Conversation.Id,
            "how many classes i have in advanced-calculator project? and how many files in general (all types of files)");
        var tool = Assert.Single(events, e => e.Type == ChatStreamEventTypes.Tool);
        Assert.True(events.IndexOf(tool) < events.FindIndex(e => e.Type == ChatStreamEventTypes.Evidence));
        var data = tool.ProjectData!;
        Assert.Equal(ChatTools.ProjectStatistics, data.Tool);
        Assert.Equal(ChatToolTriggers.Question, data.Trigger);
        Assert.Equal("advanced-calculator", data.ProjectId);
        Assert.Contains("Summary: classes: 4; interfaces: 1", data.Text, StringComparison.Ordinal);
        Assert.Contains("files of all types in the source folders on disk: ", data.Text, StringComparison.Ordinal);
        Assert.Contains("class 4", data.Text, StringComparison.Ordinal);
        Assert.Contains("interface 1", data.Text, StringComparison.Ordinal);
        Assert.Contains("Indexed files by type:", data.Text, StringComparison.Ordinal);
        Assert.Contains(".cs 3", data.Text, StringComparison.Ordinal);
        // The disk is counted too (all types, build folders separately); a reader sees no server paths.
        Assert.Contains("Files on disk in the source folders (all types", data.Text, StringComparison.Ordinal);
        Assert.Contains(".ico 1", data.Text, StringComparison.Ordinal);
        Assert.Contains("build or dependency folders", data.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(fixture.AdvancedCalculatorFolder, data.Text, StringComparison.OrdinalIgnoreCase);

        var prompt = Factory.Fake.Requests.Last().Messages;
        Assert.Contains("Project data (ids D1, D2, ...)", prompt[0].Content, StringComparison.Ordinal);
        Assert.Contains($"<source id=\"{data.Id}\" type=\"project-data\" tool=\"get_project_statistics\" project=\"advanced-calculator\">", prompt[^1].Content, StringComparison.Ordinal);
        // The projects in scope are always given (not shown as a tool call): every readable project, never the unreadable one.
        Assert.Contains("<source id=\"D1\" type=\"project-data\" tool=\"list_projects\">", prompt[^1].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", prompt[^1].Content, StringComparison.OrdinalIgnoreCase);
        var answer = Final(events).Message!;
        Assert.Equal(2, answer.ProjectData.Count);
        Assert.Equal(ChatToolTriggers.Context, answer.ProjectData[0].Trigger);
    }

    [Fact]
    public async Task Asking_which_projects_exist_lists_the_authorized_projects_with_their_statistics()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var conversation = await fixture.CreateAsync(alice);
        var events = await fixture.AskAsync(alice, conversation.Conversation.Id, "hello, can you see my projects?");
        var tool = Assert.Single(events, e => e.Type == ChatStreamEventTypes.Tool).ProjectData!;
        Assert.Equal(ChatTools.ListProjects, tool.Tool);
        Assert.Equal(3, tool.ResultCount);
        Assert.Equal(["advanced-calculator", "huge", "shop"], tool.ProjectIds.Order());
        Assert.Contains("- advanced-calculator (id: advanced-calculator): 5 indexed files", tool.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", tool.Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Tools_refuse_projects_outside_the_scope_paths_outside_the_folders_and_secret_files()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var outcome = await WithAsync(async sp =>
        {
            var tools = sp.GetRequiredService<ProjectKnowledgeTools>();
            var inScope = await tools.DescribeScopeAsync(alice, ["advanced-calculator", "shop", "huge", "secret"], CancellationToken.None);
            Assert.DoesNotContain(inScope, p => p.Id == "secret");
            async Task<ToolResult> Run(string tool, string json) =>
                await tools.ExecuteAsync(alice, inScope, tool, JsonNode.Parse(json)!.AsObject(), readDisk: true, CancellationToken.None);
            return new[]
            {
                await Run(ChatTools.ProjectStatistics, """{"project":"secret"}"""),
                await Run(ChatTools.ReadFile, """{"project":"advanced-calculator","path":"../outside.txt"}"""),
                await Run(ChatTools.ReadFile, """{"project":"advanced-calculator","path":".env"}"""),
                await Run(ChatTools.ReadFile, """{"project":"advanced-calculator","path":"appsettings.json"}"""),
                await Run(ChatTools.ReadFile, """{"project":"advanced-calculator","path":"docs/later.md"}"""),
                await Run(ChatTools.ReadFile, """{"project":"advanced-calculator","path":"docs/blob.md"}"""),
                await Run(ChatTools.FindEntities, """{"project":"advanced-calculator","kind":"classes"}"""),
                await Run(ChatTools.FindFiles, """{"pattern":"*.cs"}"""),
                await Run("delete_everything", "{}"),
                await Run(ChatTools.ReadFile, """{"project":"advanced-calculator","path":"notes.unindexed"}"""),
                await Run(ChatTools.ReadFile, """{"project":"advanced-calculator","path":"logo.ico"}"""),
            };
        });
        Assert.Contains("not in this conversation's scope", outcome[0].Error, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET-CANARY", outcome[0].Text, StringComparison.Ordinal);
        Assert.Contains("relative paths inside the project's source folders", outcome[1].Error, StringComparison.Ordinal);
        Assert.Contains("looks like a secret", outcome[2].Error, StringComparison.Ordinal);
        Assert.DoesNotContain("very-secret-value", outcome[2].Text, StringComparison.Ordinal);
        Assert.Null(outcome[3].Error);
        Assert.DoesNotContain("sk-live-abcdefghij", outcome[3].Text, StringComparison.Ordinal);
        Assert.Contains("[REDACTED]", outcome[3].Text, StringComparison.Ordinal);
        Assert.Contains("from the source folder on disk (not indexed)", outcome[4].Text, StringComparison.Ordinal);
        Assert.Contains("2: line two", outcome[4].Text, StringComparison.Ordinal);
        Assert.Contains("binary file", outcome[5].Error, StringComparison.Ordinal);
        Assert.Contains("advanced-calculator (id: advanced-calculator): 4 class entities", outcome[6].Text, StringComparison.Ordinal);
        Assert.Contains("ListingImage", outcome[6].Text, StringComparison.Ordinal);
        Assert.Contains("advanced-calculator (id: advanced-calculator): 3 indexed files match", outcome[7].Text, StringComparison.Ordinal);
        Assert.Contains("Unknown tool", outcome[8].Error, StringComparison.Ordinal);
        // Types the folder does not index are not read from disk either.
        Assert.Contains("excluded from indexing", outcome[9].Error, StringComparison.Ordinal);
        Assert.Contains("excluded from indexing", outcome[10].Error, StringComparison.Ordinal);
        // The disk is read only: nothing was written into the source folder.
        Assert.False(File.Exists(Path.Combine(fixture.AdvancedCalculatorFolder, "delete_everything")));
    }

    [Fact]
    public async Task A_model_that_calls_tools_gets_their_results_and_cites_them_as_project_data()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var conversation = await fixture.CreateAsync(alice, model: FakeChatBackend.Smart);
        var events = await fixture.AskAsync(alice, conversation.Conversation.Id, "Tell me about toolcall:get_project_statistics shop");
        var tool = Assert.Single(events, e => e.Type == ChatStreamEventTypes.Tool).ProjectData!;
        Assert.Equal(ChatToolTriggers.Model, tool.Trigger);
        Assert.Equal("shop", tool.ProjectId);
        var answer = Final(events).Message!;
        Assert.Equal(ChatMessageStatus.Complete, answer.Status);
        Assert.Contains($"[{tool.Id}]", answer.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("tool_call", answer.Content, StringComparison.Ordinal);
        Assert.True(answer.Attribution!.ProjectData);
        // Round 2 got the call and its result back; the system prompt offered the tools.
        var second = Factory.Fake.Requests.Last();
        Assert.Contains("<tools>", second.Messages[0].Content, StringComparison.Ordinal);
        Assert.Contains("<tool_call>", second.Messages[^2].Content, StringComparison.Ordinal);
        Assert.StartsWith("<tool_response>", second.Messages[^1].Content, StringComparison.Ordinal);
        // A tool call into a project outside the scope is refused and reported to the model.
        var refused = await fixture.AskAsync(alice, conversation.Conversation.Id, "toolcall:get_project_statistics secret");
        Assert.Contains("not in this conversation's scope", Assert.Single(refused, e => e.Type == ChatStreamEventTypes.Tool).ProjectData!.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET-CANARY", Final(refused).Message!.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reasoning_is_streamed_separately_only_when_the_conversation_shows_it()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var shown = await fixture.CreateAsync(alice, projectSearch: false, model: FakeChatBackend.Smart, showReasoning: true);
        Assert.True(shown.Conversation.ShowReasoning);
        var events = await fixture.AskAsync(alice, shown.Conversation.Id, "Why is the sky blue?");
        var reasoning = events.Where(e => e.Type == ChatStreamEventTypes.Reasoning).ToList();
        Assert.NotEmpty(reasoning);
        Assert.Equal("The user asks something; I check the sources.", string.Concat(reasoning.Select(r => r.Text)));
        Assert.True(Factory.Fake.Requests.Last().Thinking);
        var answer = Final(events).Message!;
        Assert.Equal("The user asks something; I check the sources.", answer.Reasoning);
        Assert.DoesNotContain("think", answer.Content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("check the sources", answer.Content, StringComparison.Ordinal);
        // Never a source and never given to the model again.
        Assert.Empty(answer.Citations);
        await fixture.AskAsync(alice, shown.Conversation.Id, "And at sunset?");
        Assert.DoesNotContain(Factory.Fake.Requests.Last().Messages, m => m.Content.Contains("check the sources", StringComparison.Ordinal));

        var hidden = await fixture.CreateAsync(alice, projectSearch: false, model: FakeChatBackend.Smart, showReasoning: false);
        var quiet = await fixture.AskAsync(alice, hidden.Conversation.Id, "Why is the sky blue?");
        Assert.False(Factory.Fake.Requests.Last().Thinking);
        Assert.DoesNotContain(quiet, e => e.Type == ChatStreamEventTypes.Reasoning);
        Assert.Null(Final(quiet).Message!.Reasoning);
        // Toggling is stored per conversation.
        var updated = await WithAsync(sp => sp.GetRequiredService<ChatService>().UpdateAsync(alice, hidden.Conversation.Id,
            new UpdateConversationRequest { ShowReasoning = true }, CancellationToken.None));
        Assert.True(updated.Conversation.ShowReasoning);
    }

    [Fact]
    public async Task Think_is_remembered_per_user_for_new_conversations_and_the_default_stays_off()
    {
        var carolId = await Factory.CreateUserAsync("carol-think", Roles.Reader);
        var daveId = await Factory.CreateUserAsync("dave-think", Roles.Reader);
        var carol = await fixture.ScopeAsync(carolId);
        var dave = await fixture.ScopeAsync(daveId);
        Task<ChatStatus> StatusAsync(AccessScope user) => WithAsync(sp => sp.GetRequiredService<ChatService>().GetStatusAsync(user, CancellationToken.None));
        Task<ChatConversationDetails> NewAsync(AccessScope user, bool? think = null) => WithAsync(sp => sp.GetRequiredService<ChatService>()
            .CreateAsync(user, new CreateConversationRequest { ProjectSearch = false, Model = FakeChatBackend.Smart, ShowReasoning = think }, CancellationToken.None));

        // Nothing chosen yet: the administrator's default (off).
        var initial = await StatusAsync(carol);
        Assert.False(initial.DefaultShowReasoning);
        Assert.False(initial.PreferredShowReasoning);
        var first = await NewAsync(carol);
        Assert.False(first.Conversation.ShowReasoning);

        // Switching Think on in a conversation is remembered: new conversations of this user start with it, other users keep the default.
        await WithAsync(sp => sp.GetRequiredService<ChatService>().UpdateAsync(carol, first.Conversation.Id, new UpdateConversationRequest { ShowReasoning = true }, CancellationToken.None));
        Assert.True((await StatusAsync(carol)).PreferredShowReasoning);
        Assert.True((await NewAsync(carol)).Conversation.ShowReasoning);
        Assert.False((await StatusAsync(dave)).PreferredShowReasoning);
        Assert.False((await NewAsync(dave)).Conversation.ShowReasoning);

        // Switching it off before the first question (a new conversation created with Think off) is remembered as well.
        var off = await NewAsync(carol, think: false);
        Assert.False(off.Conversation.ShowReasoning);
        Assert.False((await StatusAsync(carol)).PreferredShowReasoning);
        Assert.False((await NewAsync(carol)).Conversation.ShowReasoning);
    }

    [Theory]
    [InlineData("hi", "en", "Answer in English")]
    [InlineData("hi", "de", "Answer in German")]
    [InlineData("مرحبا", "en", "Answer in Arabic")]
    [InlineData("hello, how are you today?", "de", "Answer in English")]
    public async Task The_answer_language_follows_the_question_or_the_ui_language(string question, string ui, string rule)
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var conversation = await fixture.CreateAsync(alice, projectSearch: false);
        await fixture.AskAsync(alice, conversation.Conversation.Id, question, ui);
        Assert.Contains(rule, Factory.Fake.Requests.Last().Messages[0].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_requested_language_is_kept_for_the_rest_of_the_conversation()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var conversation = await fixture.CreateAsync(alice, projectSearch: false);
        await fixture.AskAsync(alice, conversation.Conversation.Id, "antworte bitte auf Englisch", "de");
        Assert.Contains("Answer in English", Factory.Fake.Requests.Last().Messages[0].Content, StringComparison.Ordinal);
        await fixture.AskAsync(alice, conversation.Conversation.Id, "Wie viele Tage hat eine Woche?", "de");
        Assert.Contains("Answer in English", Factory.Fake.Requests.Last().Messages[0].Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("can you answer in Arabic", "en", "Arabic")]
    [InlineData("هل يمكنك الإجابة بالإنجليزية؟", "ar", "English")]
    [InlineData("kannst du auf Französisch antworten?", "de", "French")]
    public async Task A_message_that_only_asks_for_a_language_searches_nothing_and_is_confirmed_in_it(string request, string ui, string language)
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var conversation = await fixture.CreateAsync(alice);
        var events = await fixture.AskAsync(alice, conversation.Conversation.Id, request, ui);

        Assert.DoesNotContain(events, e => e.Type is ChatStreamEventTypes.Tool or ChatStreamEventTypes.Web or ChatStreamEventTypes.ConsentRequired);
        Assert.Empty(Assert.Single(events, e => e.Type == ChatStreamEventTypes.Evidence).Evidence!);
        var prompt = Factory.Fake.Requests.Last().Messages;
        Assert.Contains($"Answer in {language}", prompt[0].Content, StringComparison.Ordinal);
        Assert.Contains($"only asks you to change the reply language. Confirm in one short sentence, written in {language}", prompt[0].Content, StringComparison.Ordinal);
        // The message alone: no sources, no project data, no "nothing found".
        Assert.Equal(request, prompt[^1].Content);
        var answer = Final(events).Message!;
        Assert.Empty(answer.Evidence);
        Assert.Empty(answer.ProjectData);
        Assert.Empty(answer.Warnings);

        // The next question searches the projects again, and its answer follows the request.
        var next = await fixture.AskAsync(alice, conversation.Conversation.Id, "How does the invoice export work?", ui);
        Assert.NotEmpty(Assert.Single(next, e => e.Type == ChatStreamEventTypes.Evidence).Evidence!);
        var following = Factory.Fake.Requests.Last().Messages;
        Assert.Contains($"Answer in {language}", following[0].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("only asks you to change the reply language", following[0].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Several_projects_are_balanced_so_a_large_one_cannot_crowd_out_the_small_ones()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var conversation = await fixture.CreateAsync(alice);
        var events = await fixture.AskAsync(alice, conversation.Conversation.Id, "Where is the invoice export described?");
        var evidence = Assert.Single(events, e => e.Type == ChatStreamEventTypes.Evidence).Evidence!;
        var projects = evidence.Select(e => e.ProjectId).Distinct().ToList();
        Assert.Contains("huge", projects);
        Assert.Contains("shop", projects);
        Assert.Contains("advanced-calculator", projects);
        Assert.DoesNotContain("secret", projects);
        Assert.True(evidence.Count(e => e.ProjectId == "huge") >= 2, "the large project still contributes most passages");
    }

    [Fact]
    public async Task Chat_analytics_count_each_users_answers_and_keep_users_apart()
    {
        var bob = await fixture.ScopeAsync(fixture.BobId);
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var admin = await fixture.ScopeAsync(fixture.AdminId);
        var conversation = await fixture.CreateAsync(bob, projectSearch: false);
        var first = Final(await fixture.AskAsync(bob, conversation.Conversation.Id, "What is a monad?")).Message!;
        await fixture.AskAsync(bob, conversation.Conversation.Id, "And a functor?");
        await WithAsync(sp => sp.GetRequiredService<ChatService>().SetFeedbackAsync(bob, conversation.Conversation.Id, first.Id,
            new ChatFeedbackRequest { Feedback = ChatFeedback.Up }, CancellationToken.None));
        var own = await WithAsync(sp => sp.GetRequiredService<ChatAnalyticsService>().GetAsync(bob, new ChatUsageQuery { OwnOnly = true }, CancellationToken.None));
        Assert.True(own.OwnOnly);
        Assert.Empty(own.ByUser);
        Assert.Equal(2, own.Totals.Questions);
        Assert.Equal(1, own.Totals.Conversations);
        Assert.Equal(1, own.Totals.FeedbackUp);
        Assert.True(own.Totals.CompletionTokens > 0);
        Assert.Equal(FakeChatBackend.Model, Assert.Single(own.ByModel).Key);
        // Another user cannot read Bob's numbers, not even with a user filter.
        var aliceView = await WithAsync(sp => sp.GetRequiredService<ChatAnalyticsService>().GetAsync(alice, new ChatUsageQuery { UserId = fixture.BobId }, CancellationToken.None));
        Assert.True(aliceView.OwnOnly);
        Assert.DoesNotContain(await WithAsync(sp => sp.GetRequiredService<ChatAnalyticsService>().ExportAsync(alice, new ChatUsageQuery { UserId = fixture.BobId }, CancellationToken.None)),
            r => r.UserId == fixture.BobId);
        // Administrators see every user.
        var all = await WithAsync(sp => sp.GetRequiredService<ChatAnalyticsService>().GetAsync(admin, new ChatUsageQuery(), CancellationToken.None));
        Assert.False(all.OwnOnly);
        Assert.Contains(all.ByUser, g => g.Key == fixture.BobId && g.Totals.Questions == 2);
        var bobOnly = await WithAsync(sp => sp.GetRequiredService<ChatAnalyticsService>().GetAsync(admin, new ChatUsageQuery { UserId = fixture.BobId }, CancellationToken.None));
        Assert.Equal(2, bobOnly.Totals.Questions);
        // The records survive the deletion of the conversation (no text in them).
        await WithAsync(async sp => { await sp.GetRequiredService<ChatService>().DeleteAsync(bob, conversation.Conversation.Id, CancellationToken.None); return 0; });
        Assert.Equal(2, (await WithAsync(sp => sp.GetRequiredService<ChatAnalyticsService>().GetAsync(bob, new ChatUsageQuery { OwnOnly = true }, CancellationToken.None))).Totals.Questions);
    }

    [Fact]
    public async Task The_status_tells_administrators_that_web_search_can_be_set_up()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var status = await WithAsync(sp => sp.GetRequiredService<ChatService>().GetStatusAsync(alice, CancellationToken.None));
        Assert.False(status.WebSearchAvailable);
        Assert.True(status.WebSearchCanBeEnabled);
        Assert.True(status.ProjectTools);
        Assert.Contains(status.Models, m => m.Ref == FakeChatBackend.Smart && m.Reasoning && m.Tools);
    }
}
