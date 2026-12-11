// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>The shared runtime with the deterministic provider: bounded concurrency, queue, busy rejection, several users at once.</summary>
public sealed class ChatConcurrencyTests(ChatFixture fixture) : IClassFixture<ChatFixture>
{
    [Fact]
    public async Task One_shared_runtime_queues_and_rejects_beyond_its_limits()
    {
        await fixture.Factory.ConfigureChatAsync(s => s with { MaxConcurrentGenerations = 1, MaxQueueLength = 1 });
        fixture.Factory.Fake.SlowDelay = TimeSpan.FromMilliseconds(60);
        try
        {
            var users = new List<(AccessScope Scope, Guid Conversation)>();
            foreach (var name in new[] { "q1", "q2", "q3" })
            {
                var id = await fixture.Factory.CreateUserAsync(name, Roles.Reader);
                await fixture.Factory.GrantAsync("orders", PrincipalType.User, id, AccessLevel.Read);
                var scope = await fixture.ScopeAsync(id);
                users.Add((scope, (await fixture.CreateAsync(scope, ChatScopeModes.Project, "orders")).Conversation.Id));
            }
            var tasks = users.Select(async (u, i) =>
            {
                await Task.Delay(i * 150);
                return await fixture.AskAsync(u.Scope, u.Conversation, "slow: how are orders cancelled?");
            }).ToList();
            var results = await Task.WhenAll(tasks);
            var finals = results.Select(r => Assert.Single(r, e => e.IsTerminal)).ToList();
            Assert.Equal(2, finals.Count(f => f.Type == ChatStreamEventTypes.Done));
            var busy = Assert.Single(finals, f => f.Type == ChatStreamEventTypes.Error);
            Assert.Equal("busy", busy.Code);
            Assert.Contains("busy", busy.Error, StringComparison.Ordinal);
            Assert.Contains(results, r => r.Any(e => e.Type == ChatStreamEventTypes.Queued && e.QueuePosition == 1));
            Assert.Equal(0, fixture.Factory.Services.GetRequiredService<ChatModelRuntime>().Load.Active);
        }
        finally
        {
            fixture.Factory.Fake.SlowDelay = TimeSpan.FromMilliseconds(150);
            await fixture.Factory.ConfigureChatAsync();
        }
    }

    [Fact]
    public async Task A_conversation_runs_one_answer_at_a_time()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var conversation = await fixture.CreateAsync(alice, ChatScopeModes.Project, "orders");
        var first = fixture.AskAsync(alice, conversation.Conversation.Id, "slow: how are orders cancelled?");
        await Task.Delay(300);
        var second = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.AskAsync(alice, conversation.Conversation.Id, "And refunds?"));
        Assert.Contains("already being generated", second.Message, StringComparison.Ordinal);
        Assert.Equal(ChatStreamEventTypes.Done, Assert.Single(await first, e => e.IsTerminal).Type);
    }

    [Fact]
    public async Task Startup_and_status_never_load_the_native_runtime()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var admin = await fixture.ScopeAsync(fixture.AdminId);
        await fixture.WithChatAsync(c => c.GetStatusAsync(alice, CancellationToken.None));
        using (var scope = fixture.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<Infrastructure.Chat.ChatAdministrationService>().GetOverviewAsync(admin, CancellationToken.None);
        var local = fixture.Factory.Services.GetRequiredService<LlamaCppChatBackend>();
        Assert.False(local.NativeRuntimeTouched);
        Assert.False(local.GetStatus().NativeRuntimeLoaded);
        Assert.Null(local.GetStatus().LoadedModel);
    }
}

/// <summary>
/// Opt-in: real local generation on the CPU with llama.cpp. <c>CONTEXTINDEX_TEST_CHAT_MODEL</c> points to a GGUF file in its own folder (the
/// folder name is the model id); the shop-system example is indexed and asked about in English and German, with streaming, stop and a second
/// user waiting in the queue. Throughput and latency are written to the test output.
/// </summary>
public sealed class RealModelChatTests : IAsyncLifetime
{
    private static readonly string? ModelFile = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_CHAT_MODEL") is { Length: > 0 } path && File.Exists(path) ? path : null;
    private RealModelFactory? factory;
    private string modelRef = "";

    private sealed class RealModelFactory(string modelsDirectory) : ChatTestFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { ["ContextIndex:Chat:ModelsDirectory"] = modelsDirectory };
    }

    public async ValueTask InitializeAsync()
    {
        if (ModelFile is null) return;
        var folder = Path.GetDirectoryName(Path.GetFullPath(ModelFile))!;
        modelRef = "local:" + Path.GetFileName(folder);
        factory = new RealModelFactory(Path.GetDirectoryName(folder)!);
        await factory.EnsureAdminAsync();
        await factory.UseHashEmbeddingsAsync();
        var shop = Path.Combine(AppContext.BaseDirectory, "examples", "shop-system");
        var files = Directory.EnumerateFiles(shop, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(shop, f).Replace('\\', '/'), File.ReadAllText);
        await factory.CreateIndexedProjectAsync("shop", files);
        await factory.ConfigureChatAsync(s => s with { DefaultModel = modelRef, ContextLength = 4096, ContextBudgetTokens = 2000, MaxOutputTokens = 320, MaxEvidence = 5, Temperature = 0.1 });
    }

    public async ValueTask DisposeAsync()
    {
        if (factory is not null) await factory.DisposeAsync();
    }

    private async Task<(List<ChatStreamEvent> Events, long FirstTokenMs, long TotalMs)> AskAsync(AccessScope scope, Guid conversation, string question,
        Func<int, Task>? onToken = null)
    {
        using var services = factory!.Services.CreateScope();
        var chat = services.ServiceProvider.GetRequiredService<ChatService>();
        var events = new List<ChatStreamEvent>();
        var watch = Stopwatch.StartNew();
        long first = 0;
        await foreach (var item in chat.AskAsync(scope, conversation, new AskRequest { Question = question }, CancellationToken.None))
        {
            events.Add(item);
            if (item.Type == ChatStreamEventTypes.Token)
            {
                if (first == 0) first = watch.ElapsedMilliseconds;
                if (onToken is not null) await onToken(events.Count(e => e.Type == ChatStreamEventTypes.Token));
            }
        }
        return (events, first, watch.ElapsedMilliseconds);
    }

    private async Task<Guid> NewConversationAsync(AccessScope scope, bool projectSearch = true)
    {
        using var services = factory!.Services.CreateScope();
        return (await services.ServiceProvider.GetRequiredService<ChatService>().CreateAsync(scope,
            new CreateConversationRequest { ScopeMode = ChatScopeModes.All, ProjectSearch = projectSearch }, CancellationToken.None)).Conversation.Id;
    }

    /// <summary>Refusal phrases of the old "only indexed sources" behavior; a general chat must never answer like this.</summary>
    private static readonly string[] Refusals =
    [
        "i can only answer", "only answer questions about", "i cannot answer", "i can't answer", "i don't have access", "i do not have access",
        "no access to", "search projects", "indexed source", "kann nur fragen", "keinen zugriff",
    ];

    [Fact]
    public async Task A_real_model_chats_naturally_in_general_mode_and_still_helps_when_the_projects_have_nothing()
    {
        Assert.SkipWhen(ModelFile is null, "Set CONTEXTINDEX_TEST_CHAT_MODEL to a GGUF file to run real local generation.");
        var admin = await AdminScopeAsync();
        var transcript = new System.Text.StringBuilder();
        async Task<ChatMessageView> Ask(string mode, string question)
        {
            var id = await NewConversationAsync(admin, projectSearch: mode == "projects");
            var (events, first, total) = await AskAsync(admin, id, question);
            var done = Assert.Single(events, e => e.IsTerminal);
            Assert.Equal(ChatStreamEventTypes.Done, done.Type);
            var answer = done.Message!;
            transcript.Append("### [").Append(mode).Append("] ").Append(question).Append($"  ({first} ms first token, {total} ms total)\n\n").Append(answer.Content).Append("\n\n");
            Assert.False(string.IsNullOrWhiteSpace(answer.Content));
            return answer;
        }

        var answers = new List<ChatMessageView>();
        foreach (var greeting in new[] { "hi", "hallo", "مرحبا" })
        {
            var answer = await Ask("general", greeting);
            answers.Add(answer);
            Assert.Empty(answer.Evidence);
        }
        var csharp = await Ask("general", "How do I read a text file line by line in C#?");
        var project = await Ask("projects", "How is an order closed in the shop system?");
        var outside = await Ask("projects", "What is the difference between a struct and a class in C#?");
        TestContext.Current.SendDiagnosticMessage(transcript.ToString());
        Console.WriteLine("[real-model] transcript\n" + transcript);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_CHAT_TRANSCRIPT") is { Length: > 0 } file)
            await File.WriteAllTextAsync(file, transcript.ToString());

        // Natural answers: no refusal in the general chat or when the projects have nothing; the user's language; code for a code question.
        foreach (var answer in answers.Append(csharp).Append(outside))
            Assert.DoesNotContain(Refusals, r => answer.Content.Contains(r, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(answers[2].Content, c => c is >= '؀' and <= 'ۿ');
        Assert.Contains("```", csharp.Content, StringComparison.Ordinal);
        Assert.NotEmpty(project.Evidence);
    }

    private async Task<AccessScope> AdminScopeAsync()
    {
        var id = await factory!.EnsureAdminAsync();
        using var services = factory.Services.CreateScope();
        return await services.ServiceProvider.GetRequiredService<IAccessScopeResolver>().ResolveAsync(new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, id)], "test")), CancellationToken.None);
    }

    [Fact]
    public async Task A_real_model_answers_english_and_german_questions_from_the_evidence()
    {
        Assert.SkipWhen(ModelFile is null, "Set CONTEXTINDEX_TEST_CHAT_MODEL to a GGUF file to run real local generation.");
        var admin = await AdminScopeAsync();
        var conversation = await NewConversationAsync(admin);
        var (events, first, total) = await AskAsync(admin, conversation, "Which stored procedure closes an order and what does it change? Cite your sources.");
        var done = Assert.Single(events, e => e.IsTerminal);
        Assert.Equal(ChatStreamEventTypes.Done, done.Type);
        var answer = done.Message!;
        Assert.Equal(ChatMessageStatus.Complete, answer.Status);
        Assert.False(string.IsNullOrWhiteSpace(answer.Content));
        Assert.True(answer.CompletionTokens > 0);
        Assert.NotEmpty(answer.Evidence);
        Assert.All(answer.Citations, c => Assert.Contains(answer.Evidence, e => e.Id == c.Id));
        var backend = factory!.Services.GetRequiredService<LlamaCppChatBackend>().GetStatus();
        TestContext.Current.SendDiagnosticMessage($"EN: {backend.NativeLibrary}; load {backend.LastLoadMs} ms; first token {first} ms; total {total} ms; " +
                                                  $"{answer.PromptTokens} prompt / {answer.CompletionTokens} answer tokens; {backend.LastTokensPerSecond} tokens/s; " +
                                                  $"citations {string.Join(",", answer.Citations.Select(c => c.Id))}; invalid {string.Join(",", answer.InvalidCitations)}\n{answer.Content}");
        Console.WriteLine($"[real-model] EN first token {first} ms, total {total} ms, {backend.LastTokensPerSecond} tok/s, prompt {answer.PromptTokens}, answer {answer.CompletionTokens}, " +
                          $"load {backend.LastLoadMs} ms, citations [{string.Join(",", answer.Citations.Select(c => c.Id))}] invalid [{string.Join(",", answer.InvalidCitations)}]\n{answer.Content}\n");

        var german = await AskAsync(admin, await NewConversationAsync(admin), "Welche gespeicherte Prozedur schließt eine Bestellung? Antworte auf Deutsch.");
        var germanDone = Assert.Single(german.Events, e => e.IsTerminal);
        Assert.Equal(ChatStreamEventTypes.Done, germanDone.Type);
        Assert.False(string.IsNullOrWhiteSpace(germanDone.Message!.Content));
        Console.WriteLine($"[real-model] DE first token {german.FirstTokenMs} ms, total {german.TotalMs} ms, " +
                          $"{factory.Services.GetRequiredService<LlamaCppChatBackend>().GetStatus().LastTokensPerSecond} tok/s\n{germanDone.Message.Content}\n");
    }

    [Fact]
    public async Task A_real_generation_stops_promptly_and_a_second_user_waits_in_the_queue()
    {
        Assert.SkipWhen(ModelFile is null, "Set CONTEXTINDEX_TEST_CHAT_MODEL to a GGUF file to run real local generation.");
        var admin = await AdminScopeAsync();
        var conversation = await NewConversationAsync(admin);
        var stopWatch = new Stopwatch();
        var (events, _, _) = await AskAsync(admin, conversation, "Describe every table of the shop database in detail, column by column.", async count =>
        {
            // Early: small models may give short answers.
            if (count != 2) return;
            stopWatch.Start();
            using var services = factory!.Services.CreateScope();
            await services.ServiceProvider.GetRequiredService<ChatService>().StopAsync(admin, conversation, CancellationToken.None);
        });
        stopWatch.Stop();
        var done = Assert.Single(events, e => e.IsTerminal);
        Assert.Equal(ChatMessageStatus.Stopped, done.Message!.Status);
        Assert.InRange(events.Count(e => e.Type == ChatStreamEventTypes.Token), 2, 40);
        Assert.True(stopWatch.ElapsedMilliseconds < 5000, $"Stopping took {stopWatch.ElapsedMilliseconds} ms.");
        Console.WriteLine($"[real-model] stop took effect after {stopWatch.ElapsedMilliseconds} ms");

        // Two users at once on one runtime with one slot: the second waits in the queue, both get an answer.
        var other = await factory!.CreateUserAsync("other", Roles.Reader);
        await factory.GrantAsync("shop", PrincipalType.User, other, AccessLevel.Read);
        using (var resolve = factory.Services.CreateScope())
        {
            var otherScope = await resolve.ServiceProvider.GetRequiredService<IAccessScopeResolver>().ResolveAsync(new System.Security.Claims.ClaimsPrincipal(
                new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, other)], "test")), CancellationToken.None);
            var a = AskAsync(admin, await NewConversationAsync(admin), "Which tables store orders?");
            await Task.Delay(200);
            var b = AskAsync(otherScope, await NewConversationAsync(otherScope), "Which table stores customers?");
            var results = await Task.WhenAll(a, b);
            Assert.All(results, r => Assert.Equal(ChatStreamEventTypes.Done, Assert.Single(r.Events, e => e.IsTerminal).Type));
            Assert.Contains(results, r => r.Events.Any(e => e.Type == ChatStreamEventTypes.Queued));
            Console.WriteLine($"[real-model] concurrent: {results[0].TotalMs} ms and {results[1].TotalMs} ms (second queued)");
        }
    }
}
