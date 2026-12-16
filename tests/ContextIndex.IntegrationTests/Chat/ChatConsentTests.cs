// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Net.Http.Json;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Rag;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Chat.Tools;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// Access requests ("Allow access to your projects?"): a question about the user's own projects in a conversation without project search is
/// not given to the model; the user allows (the scope switches and the same question is answered with the project data), allows once (the same
/// answer, but the conversation keeps its scope and the next question asks again) or declines (a general answer that says the projects are not
/// visible). Every decision is stored with the request. Only readable projects are listed; a user without projects gets the "no projects
/// yet" request; ambiguous questions still go to the model; an answer that says "I have no access to your projects" offers access afterwards.
/// </summary>
public sealed class ChatConsentTests(AssistantFixture fixture) : IClassFixture<AssistantFixture>
{
    private ChatTestFactory Factory => fixture.Factory;

    private static ChatStreamEvent Final(List<ChatStreamEvent> events) => Assert.Single(events, e => e.IsTerminal);

    private async Task<T> ChatAsync<T>(Func<ChatService, Task<T>> action)
    {
        using var scope = Factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<ChatService>());
    }

    private async Task<List<ChatStreamEvent>> AnswerAgainAsync(AccessScope user, Guid conversation, long consentMessageId)
    {
        using var scope = Factory.Services.CreateScope();
        var events = new List<ChatStreamEvent>();
        await foreach (var item in scope.ServiceProvider.GetRequiredService<ChatService>()
                           .AskAsync(user, conversation, new AskRequest { ConsentMessageId = consentMessageId, UiLanguage = "en" }, CancellationToken.None))
            events.Add(item);
        return events;
    }

    private Task<ChatConversationDetails> DecideAsync(AccessScope user, Guid conversation, long messageId, bool allow, IReadOnlyList<string>? projects = null,
        bool once = false) =>
        ChatAsync(c => c.ResolveConsentAsync(user, conversation, messageId, new ChatConsentRequest { Allow = allow, ProjectIds = projects, Once = once },
            CancellationToken.None));

    /// <summary>Asks in a new general conversation and returns the access request (asserting that the model was not called).</summary>
    private async Task<(Guid Conversation, ChatMessageView Request)> RequestAsync(AccessScope user, string question, string ui = "en")
    {
        var conversation = (await fixture.CreateAsync(user, projectSearch: false)).Conversation.Id;
        var calls = Factory.Fake.Calls;
        var events = await fixture.AskAsync(user, conversation, question, ui);
        Assert.Equal(calls, Factory.Fake.Calls);
        Assert.Equal([ChatStreamEventTypes.Started, ChatStreamEventTypes.ConsentRequired, ChatStreamEventTypes.Done], events.Select(e => e.Type));
        var request = Final(events).Message!;
        Assert.Equal(ChatMessageStatus.Consent, request.Status);
        Assert.Equal(request, events[1].Message);
        Assert.Equal(request.Consent, events[1].Consent);
        return (conversation, request);
    }

    [Fact]
    public async Task A_project_question_in_general_mode_asks_for_access_instead_of_calling_the_model()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var (conversation, request) = await RequestAsync(alice, "give me list of my projects");
        var consent = request.Consent!;
        Assert.Equal(ChatConsentStates.Pending, consent.State);
        Assert.Equal(ChatConsentReasons.Question, consent.Reason);
        // Every readable project (names and ids, sorted by name), never the unreadable one; read-only access kinds only.
        Assert.Equal(["advanced-calculator", "huge", "shop"], consent.Projects.Select(p => p.Id));
        Assert.Equal(["advanced-calculator", "huge", "shop"], consent.Projects.Select(p => p.Name));
        Assert.DoesNotContain(consent.Projects, p => p.Id == "secret");
        Assert.Equal(ChatConsentAccess.All, consent.Access);
        Assert.Equal("", request.Content);

        // Stored as the assistant's turn of the history; the conversation still does not search projects.
        var details = await ChatAsync(c => c.GetAsync(alice, conversation, CancellationToken.None));
        Assert.False(details.Conversation.ProjectSearch);
        Assert.Equal([ChatRoles.User, ChatRoles.Assistant], details.Messages.Select(m => m.Role));
        Assert.Equal(ChatConsentStates.Pending, details.Messages[1].Consent!.State);
        Assert.Null(details.Messages[0].Consent);
    }

    [Fact]
    public async Task Allowing_switches_the_scope_and_answers_the_same_question_with_the_projects()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var (conversation, request) = await RequestAsync(alice, "give me list of my projects");

        var decided = await DecideAsync(alice, conversation, request.Id, allow: true);
        Assert.True(decided.Conversation.ProjectSearch);
        Assert.Equal(ChatScopeModes.All, decided.Conversation.ScopeMode);
        var card = decided.Messages.Single(m => m.Id == request.Id).Consent!;
        Assert.Equal(ChatConsentStates.Allowed, card.State);
        Assert.True(card.AllProjects);
        Assert.Equal(["advanced-calculator", "huge", "shop"], card.AllowedProjectIds.Order());
        // A request is decided once.
        await Assert.ThrowsAsync<NotFoundException>(() => DecideAsync(alice, conversation, request.Id, allow: false));

        var calls = Factory.Fake.Calls;
        var events = await AnswerAgainAsync(alice, conversation, request.Id);
        Assert.Equal(calls + 1, Factory.Fake.Calls);
        // No new question: the stored question is answered again, with the project list looked up before the answer.
        Assert.Equal(decided.Messages[0].Id, events[0].Message!.Id);
        var listed = Assert.Single(events, e => e.Type == ChatStreamEventTypes.Tool).ProjectData!;
        Assert.Equal(ChatTools.ListProjects, listed.Tool);
        Assert.Equal(3, listed.ResultCount);
        foreach (var name in new[] { "advanced-calculator", "huge", "shop" }) Assert.Contains($"- {name} (id: {name})", listed.Text, StringComparison.Ordinal);
        var answer = Final(events).Message!;
        Assert.Equal(ChatMessageStatus.Complete, answer.Status);
        Assert.Contains(answer.ProjectData, d => d.Tool == ChatTools.ListProjects);
        var prompt = Factory.Fake.Requests.Last().Messages;
        Assert.Contains("- shop (id: shop)", prompt[^1].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", prompt[^1].Content, StringComparison.OrdinalIgnoreCase);

        // History: question, the decided request ("Access allowed"), the answer.
        var details = await ChatAsync(c => c.GetAsync(alice, conversation, CancellationToken.None));
        Assert.Equal([ChatRoles.User, ChatRoles.Assistant, ChatRoles.Assistant], details.Messages.Select(m => m.Role));
        Assert.Equal(ChatConsentStates.Allowed, details.Messages[1].Consent!.State);
        Assert.Null(details.Messages[2].Consent);
        // The request has been answered: it cannot be answered again.
        await Assert.ThrowsAsync<InvalidOperationException>(() => AnswerAgainAsync(alice, conversation, request.Id));

        // A later question gets the answered turn as history (the request is not a turn), and searches the projects.
        await fixture.AskAsync(alice, conversation, "and which one is the largest?");
        var next = Factory.Fake.Requests.Last().Messages;
        Assert.Equal("give me list of my projects", next[1].Content);
        Assert.Equal(ChatPromptMessage.Assistant, next[2].Role);
        Assert.Contains("Project data", next[0].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Allowing_once_answers_this_question_with_the_projects_and_remembers_nothing()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var (conversation, request) = await RequestAsync(alice, "give me list of my projects");

        var decided = await DecideAsync(alice, conversation, request.Id, allow: true, once: true);
        // The conversation keeps its scope: still a general chat.
        Assert.False(decided.Conversation.ProjectSearch);
        Assert.Equal(ChatScopeModes.All, decided.Conversation.ScopeMode);
        // The decision is stored with the request like the other choices: state, projects and time.
        var card = decided.Messages.Single(m => m.Id == request.Id).Consent!;
        Assert.Equal(ChatConsentStates.AllowedOnce, card.State);
        Assert.True(card.AllProjects);
        Assert.Equal(["advanced-calculator", "huge", "shop"], card.AllowedProjectIds.Order());
        Assert.NotNull(card.DecidedAt);
        await Assert.ThrowsAsync<NotFoundException>(() => DecideAsync(alice, conversation, request.Id, allow: true));

        // This answer reads the projects (the project list is looked up before the answer) ...
        var events = await AnswerAgainAsync(alice, conversation, request.Id);
        Assert.Equal(decided.Messages[0].Id, events[0].Message!.Id);
        var listed = Assert.Single(events, e => e.Type == ChatStreamEventTypes.Tool).ProjectData!;
        Assert.Equal(ChatTools.ListProjects, listed.Tool);
        Assert.Equal(3, listed.ResultCount);
        Assert.Equal(["advanced-calculator", "huge", "shop"], events[0].ProjectIds!.Order());
        var answer = Final(events).Message!;
        Assert.Equal(ChatMessageStatus.Complete, answer.Status);
        Assert.Contains(answer.ProjectData, d => d.Tool == ChatTools.ListProjects);
        Assert.Contains("- shop (id: shop)", Factory.Fake.Requests.Last().Messages[^1].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", Factory.Fake.Requests.Last().Messages[^1].Content, StringComparison.OrdinalIgnoreCase);
        await Assert.ThrowsAsync<InvalidOperationException>(() => AnswerAgainAsync(alice, conversation, request.Id));

        // ... and only this one: the conversation is unchanged, and the next question about the projects asks again (the model is not called).
        var details = await ChatAsync(c => c.GetAsync(alice, conversation, CancellationToken.None));
        Assert.False(details.Conversation.ProjectSearch);
        Assert.Equal(ChatConsentStates.AllowedOnce, details.Messages[1].Consent!.State);
        var calls = Factory.Fake.Calls;
        var next = await fixture.AskAsync(alice, conversation, "how many projects do I have?");
        Assert.Equal(calls, Factory.Fake.Calls);
        Assert.Equal([ChatStreamEventTypes.Started, ChatStreamEventTypes.ConsentRequired, ChatStreamEventTypes.Done], next.Select(e => e.Type));
        Assert.Equal(ChatConsentStates.Pending, next[1].Consent!.State);
    }

    [Fact]
    public async Task Allowing_once_some_projects_reads_only_those_and_checks_the_permissions_again()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var (conversation, request) = await RequestAsync(alice, "how many projects do I have?");
        // A project the user cannot read is not found (and the request stays open).
        await Assert.ThrowsAsync<NotFoundException>(() => DecideAsync(alice, conversation, request.Id, allow: true, ["shop", "secret"], once: true));
        Assert.Equal(ChatConsentStates.Pending, (await ChatAsync(c => c.GetAsync(alice, conversation, CancellationToken.None))).Messages[1].Consent!.State);

        var decided = await DecideAsync(alice, conversation, request.Id, allow: true, ["Shop"], once: true);
        Assert.False(decided.Conversation.ProjectSearch);
        Assert.Equal([], decided.Conversation.ProjectIds);
        Assert.Equal(["shop"], decided.Messages[1].Consent!.AllowedProjectIds);
        Assert.False(decided.Messages[1].Consent!.AllProjects);
        var events = await AnswerAgainAsync(alice, conversation, request.Id);
        Assert.Equal(["shop"], events[0].ProjectIds!);
        var listed = Assert.Single(events, e => e.Type == ChatStreamEventTypes.Tool).ProjectData!;
        Assert.Equal(["shop"], listed.ProjectIds);
        Assert.DoesNotContain("advanced-calculator", Factory.Fake.Requests.Last().Messages[^1].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Allowing_some_projects_limits_the_scope_and_unreadable_projects_are_not_found()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var (conversation, request) = await RequestAsync(alice, "how many projects do I have?");
        // A project the user cannot read is not found (and the request stays open).
        await Assert.ThrowsAsync<NotFoundException>(() => DecideAsync(alice, conversation, request.Id, allow: true, ["shop", "secret"]));
        var open = await ChatAsync(c => c.GetAsync(alice, conversation, CancellationToken.None));
        Assert.Equal(ChatConsentStates.Pending, open.Messages[1].Consent!.State);
        Assert.False(open.Conversation.ProjectSearch);

        var decided = await DecideAsync(alice, conversation, request.Id, allow: true, ["Shop"]);
        Assert.Equal(ChatScopeModes.Project, decided.Conversation.ScopeMode);
        Assert.Equal(["shop"], decided.Conversation.ProjectIds);
        Assert.Equal(["shop"], decided.Messages[1].Consent!.AllowedProjectIds);
        Assert.False(decided.Messages[1].Consent!.AllProjects);
        var events = await AnswerAgainAsync(alice, conversation, request.Id);
        var listed = Assert.Single(events, e => e.Type == ChatStreamEventTypes.Tool).ProjectData!;
        Assert.Equal(["shop"], listed.ProjectIds);
        Assert.DoesNotContain("advanced-calculator", Factory.Fake.Requests.Last().Messages[^1].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancel_answers_from_general_knowledge_and_says_that_the_projects_are_not_visible()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var (conversation, request) = await RequestAsync(alice, "give me list of my projects");
        var decided = await DecideAsync(alice, conversation, request.Id, allow: false);
        Assert.False(decided.Conversation.ProjectSearch);
        Assert.Equal(ChatConsentStates.Declined, decided.Messages[1].Consent!.State);

        var events = await AnswerAgainAsync(alice, conversation, request.Id);
        Assert.DoesNotContain(events, e => e.Type is ChatStreamEventTypes.Tool or ChatStreamEventTypes.ConsentRequired);
        var answer = Final(events).Message!;
        Assert.Equal(ChatMessageStatus.Complete, answer.Status);
        Assert.Equal("Model answer: give me list of my projects", answer.Content);
        Assert.Empty(answer.ProjectData);
        var prompt = Factory.Fake.Requests.Last().Messages;
        Assert.Contains("did not give you access to their indexed projects", prompt[0].Content, StringComparison.Ordinal);
        // Nothing about the projects reached the model.
        foreach (var name in new[] { "advanced-calculator", "huge", "shop" })
            Assert.DoesNotContain(prompt, m => m.Content.Contains(name, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_user_without_projects_gets_the_no_projects_request_without_an_allow()
    {
        var carolId = await Factory.CreateUserAsync("carol-consent", Roles.Reader);
        var carol = await fixture.ScopeAsync(carolId);
        var (conversation, request) = await RequestAsync(carol, "list my projects");
        Assert.Equal(ChatConsentStates.NoProjects, request.Consent!.State);
        Assert.Empty(request.Consent.Projects);
        // There is nothing to allow.
        await Assert.ThrowsAsync<NotFoundException>(() => DecideAsync(carol, conversation, request.Id, allow: true));
        // "Answer without projects": a general answer that says the projects are not visible.
        var events = await AnswerAgainAsync(carol, conversation, request.Id);
        Assert.Equal(ChatMessageStatus.Complete, Final(events).Message!.Status);
        Assert.Contains("did not give you access", Factory.Fake.Requests.Last().Messages[0].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Projects_the_user_can_no_longer_read_disappear_from_a_stored_request()
    {
        var daveId = await Factory.CreateUserAsync("dave-consent", Roles.Reader);
        await Factory.GrantAsync("shop", PrincipalType.User, daveId, AccessLevel.Read);
        var huge = await Factory.GrantAsync("huge", PrincipalType.User, daveId, AccessLevel.Read);
        var dave = await fixture.ScopeAsync(daveId);
        var (conversation, request) = await RequestAsync(dave, "show me my projects");
        Assert.Equal(["huge", "shop"], request.Consent!.Projects.Select(p => p.Id));

        // Dave loses "huge": the request shows "shop" only, and allowing all projects means the readable ones now.
        var admin = await fixture.ScopeAsync(fixture.AdminId);
        using (var scope = Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<UserService>().RevokePermissionAsync(admin, huge, CancellationToken.None);
        var reduced = await fixture.ScopeAsync(daveId);
        var stored = await ChatAsync(c => c.GetAsync(reduced, conversation, CancellationToken.None));
        Assert.Equal(["shop"], stored.Messages[1].Consent!.Projects.Select(p => p.Id));
        var decided = await DecideAsync(reduced, conversation, request.Id, allow: true);
        Assert.Equal(["shop"], decided.Messages[1].Consent!.AllowedProjectIds);
    }

    [Theory]
    [InlineData("what are the best project management tools?")]
    [InlineData("how do I structure my project in .NET?")]
    [InlineData("list some Python projects for beginners")]
    [InlineData("where does Visual Studio store my projects?")]
    [InlineData("Was ist ein gutes Projekt für Anfänger?")]
    [InlineData("ما هو أفضل مشروع للمبتدئين؟")]
    public async Task Ambiguous_questions_go_to_the_model(string question)
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var conversation = await fixture.CreateAsync(alice, projectSearch: false);
        var calls = Factory.Fake.Calls;
        var events = await fixture.AskAsync(alice, conversation.Conversation.Id, question);
        Assert.Equal(calls + 1, Factory.Fake.Calls);
        Assert.DoesNotContain(events, e => e.Type == ChatStreamEventTypes.ConsentRequired);
        Assert.Null(Final(events).Message!.Consent);
    }

    [Theory]
    [InlineData("give me list of my projects", "en")]
    [InlineData("Zeig mir bitte meine Projekte", "de")]
    [InlineData("Wie viele Klassen hat mein Projekt?", "de")]
    [InlineData("أعطني قائمة بمشاريعي", "ar")]
    [InlineData("ما هي مشاريعي؟", "ar")]
    public async Task Project_questions_are_recognized_in_english_german_and_arabic(string question, string ui)
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var (_, request) = await RequestAsync(alice, question, ui);
        Assert.Equal(ChatConsentStates.Pending, request.Consent!.State);
    }

    [Fact]
    public async Task A_conversation_with_project_search_never_asks()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var searching = await fixture.CreateAsync(alice, projectSearch: true);
        var events = await fixture.AskAsync(alice, searching.Conversation.Id, "give me list of my projects");
        Assert.DoesNotContain(events, e => e.Type == ChatStreamEventTypes.ConsentRequired);
        Assert.Equal(ChatMessageStatus.Complete, Final(events).Message!.Status);
    }

    [Fact]
    public async Task An_answer_that_says_it_cannot_see_the_projects_offers_access_afterwards()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var conversation = (await fixture.CreateAsync(alice, projectSearch: false)).Conversation.Id;
        // The deterministic model repeats the question: its answer says "I can't see your project files".
        var events = await fixture.AskAsync(alice, conversation, "Can you see the project files? Answer: I can't see your project files.");
        var offer = Assert.Single(events, e => e.Type == ChatStreamEventTypes.ConsentRequired);
        Assert.True(events.IndexOf(offer) > events.FindLastIndex(e => e.Type == ChatStreamEventTypes.Token));
        Assert.Equal(ChatConsentReasons.ModelNoAccess, offer.Consent!.Reason);
        var answer = Final(events).Message!;
        Assert.Null(answer.Consent);
        Assert.True(offer.Message!.Id > answer.Id);
        var details = await ChatAsync(c => c.GetAsync(alice, conversation, CancellationToken.None));
        Assert.Equal([null, null, ChatConsentStates.Pending], details.Messages.Select(m => m.Consent?.State));

        // Asking something else instead leaves the request unanswered.
        await fixture.AskAsync(alice, conversation, "What is a monad?");
        details = await ChatAsync(c => c.GetAsync(alice, conversation, CancellationToken.None));
        Assert.Equal(ChatConsentStates.Skipped, details.Messages[2].Consent!.State);
        await Assert.ThrowsAsync<NotFoundException>(() => DecideAsync(alice, conversation, offer.Message.Id, allow: true));
    }

    [Theory]
    [InlineData("I currently don't have access to your personal projects or documents. To help you, please share the specific details.", true)]
    [InlineData("Ich habe keinen Zugriff auf deine Projekte.", true)]
    [InlineData("Leider kann ich deine Projekte nicht sehen.", true)]
    [InlineData("لا يمكنني الوصول إلى مشاريعك الشخصية.", true)]
    [InlineData("Je n'ai pas accès à vos projets.", true)]
    [InlineData("No tengo acceso a tus proyectos.", true)]
    [InlineData("I don't have access to the internet, but here is how async works.", false)]
    [InlineData("You can access your files through the API.", false)]
    [InlineData("Projects are a good way to learn. Here are five ideas.", false)]
    public void The_no_access_check_recognizes_refusals_only(string answer, bool expected) =>
        Assert.Equal(expected, ProjectQuestionRouter.SaysNoProjectAccess(answer));

    [Theory]
    [InlineData("give me list of my projects", true)]
    [InlineData("which projects do I have?", true)]
    [InlineData("How many classes are in my project?", true)]
    [InlineData("welche Projekte habe ich?", true)]
    [InlineData("liste meine Projekte auf", true)]
    [InlineData("مشاريعي", true)]
    [InlineData("quels projets ai-je ?", true)]
    [InlineData("muéstrame mis proyectos", true)]
    [InlineData("elenca i miei progetti", true)]
    [InlineData("mostra os meus projetos", true)]
    [InlineData("projelerimi listele", true)]
    [InlineData("δείξε τα έργα μου", true)]
    // The consent question of the documentation screenshots in every language (tools/showcase/Docs/DocsWorkspace.cs): the access request must appear.
    [InlineData("ما هي مشاريعي؟", true)]
    [InlineData("¿Cuáles son mis proyectos?", true)]
    [InlineData("Quali sono i miei progetti?", true)]
    [InlineData("Quais são os meus projetos?", true)]
    [InlineData("Projelerim neler?", true)]
    [InlineData("Ποια είναι τα έργα μου;", true)]
    [InlineData("how do I add tests to my project?", false)]
    [InlineData("what is a project file?", false)]
    [InlineData("show my projects in Jira", false)]
    [InlineData("best projects to learn Rust", false)]
    [InlineData("Wie strukturiere ich mein Projekt?", false)]
    public void Own_project_questions_are_recognized_strictly(string question, bool expected) =>
        Assert.Equal(expected, ProjectQuestionRouter.AsksAboutOwnProjects(question));

    [Fact]
    public async Task The_http_api_streams_the_request_and_decides_it()
    {
        using var client = await Factory.LoginAsync("alice-assistant", WebTestFactory.UserPassword);
        var conversation = await ChatTestFactory.CreateConversationAsync(client, new { scopeMode = "all", projectSearch = false, showReasoning = false });
        var id = conversation.Conversation.Id;
        var response = await client.PostAsJsonAsync($"/api/v1/chat/conversations/{id}/messages", new { question = "give me list of my projects" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = await ChatTestFactory.ReadEventsAsync(response);
        Assert.Equal([ChatStreamEventTypes.Started, ChatStreamEventTypes.ConsentRequired, ChatStreamEventTypes.Done], events.Select(e => e.Type));
        var request = events[1].Message!;
        Assert.Contains(request.Consent!.Projects, p => p.Id == "shop");

        var decided = await client.PostAsJsonAsync($"/api/v1/chat/conversations/{id}/messages/{request.Id}/consent", new { allow = true });
        Assert.Equal(HttpStatusCode.OK, decided.StatusCode);
        Assert.True((await decided.Content.ReadFromJsonAsync<ChatConversationDetails>(ChatTestFactory.JsonOptions))!.Conversation.ProjectSearch);
        var again = await client.PostAsJsonAsync($"/api/v1/chat/conversations/{id}/messages", new { consentMessageId = request.Id });
        var answered = await ChatTestFactory.ReadEventsAsync(again);
        Assert.Contains(answered, e => e.Type == ChatStreamEventTypes.Tool && e.ProjectData!.Tool == ChatTools.ListProjects);
        Assert.Equal(ChatStreamEventTypes.Done, answered[^1].Type);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PostAsJsonAsync($"/api/v1/chat/conversations/{id}/messages/{request.Id}/consent", new { allow = false })).StatusCode);

        // Allow once over HTTP: the conversation keeps its scope.
        var general = (await ChatTestFactory.CreateConversationAsync(client, new { scopeMode = "all", projectSearch = false, showReasoning = false })).Conversation.Id;
        var asked = await ChatTestFactory.ReadEventsAsync(await client.PostAsJsonAsync($"/api/v1/chat/conversations/{general}/messages",
            new { question = "give me list of my projects" }));
        var onceRequest = asked[1].Message!;
        var once = await client.PostAsJsonAsync($"/api/v1/chat/conversations/{general}/messages/{onceRequest.Id}/consent", new { allow = true, once = true });
        Assert.Equal(HttpStatusCode.OK, once.StatusCode);
        var onceDetails = (await once.Content.ReadFromJsonAsync<ChatConversationDetails>(ChatTestFactory.JsonOptions))!;
        Assert.False(onceDetails.Conversation.ProjectSearch);
        Assert.Equal(ChatConsentStates.AllowedOnce, onceDetails.Messages.Single(m => m.Id == onceRequest.Id).Consent!.State);
        var onceAnswer = await ChatTestFactory.ReadEventsAsync(await client.PostAsJsonAsync($"/api/v1/chat/conversations/{general}/messages",
            new { consentMessageId = onceRequest.Id }));
        Assert.Contains(onceAnswer, e => e.Type == ChatStreamEventTypes.Tool && e.ProjectData!.Tool == ChatTools.ListProjects);
        Assert.Equal(ChatStreamEventTypes.Done, onceAnswer[^1].Type);
    }

    [Fact]
    public void The_declined_rule_is_only_in_prompts_after_a_decline() =>
        Assert.DoesNotContain("did not give you access", PromptBuilder.SystemPrompt("en", projectSearch: false), StringComparison.Ordinal);
}
