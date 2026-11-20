using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>The seeded example projects with the chat enabled on the deterministic provider; the Reader may read <c>shop</c> only.</summary>
public sealed class ChatServerFixture : SeededServerFixture
{
    protected override AppServerOptions Options => new()
    {
        ConfigureServices = services => services.AddSingleton<IChatBackend, FakeChatBackend>(),
    };

    protected override async Task SeedAsync(AppServer app)
    {
        await base.SeedAsync(app);
        await app.WithScopeAsync(async sp =>
        {
            var users = sp.GetRequiredService<UserService>();
            var reader = (await users.ListAsync(AppServer.AdminScope, CancellationToken.None)).Single(u => u.UserName == ReaderUser);
            await users.GrantAsync(AppServer.AdminScope, ShopProject, PrincipalType.User, reader.Id, AccessLevel.Read, CancellationToken.None);
        });
        await EnableAsync(app, true);
    }

    public static Task EnableAsync(AppServer app, bool enabled) =>
        app.Services.GetRequiredService<ChatSettingsStore>().SaveAsync(new ChatSettings { Enabled = enabled, DefaultModel = FakeChatBackend.Model }, "e2e", null);
}

/// <summary>AI chat page: streamed answers with citations and evidence, scope, stop, flagged citations, delete, responsive layout.</summary>
public sealed class ChatTests(ChatServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ChatServerFixture>(fixture, playwright), IClassFixture<ChatServerFixture>
{
    private ILocator Answer => Page.GetByTestId("chat-answer").Last;

    private async Task AskAsync(string question)
    {
        await Page.GetByTestId("chat-input").FillAsync(question);
        await Expect(Page.GetByTestId("chat-send")).ToBeEnabledAsync();
        await Page.GetByTestId("chat-send").ClickAsync();
    }

    [Fact]
    public async Task A_question_streams_an_answer_with_citations_and_evidence()
    {
        await GotoAsync("/chat");
        await Expect(Page.GetByText("Ask about your code and documentation")).ToBeVisibleAsync();
        await AskAsync("How is an order closed?");
        await Expect(Page).ToHaveURLAsync(new Regex("/chat/[0-9a-f-]{36}$"));
        await Expect(Page.GetByTestId("chat-question").Last).ToHaveTextAsync(new Regex("How is an order closed\\?"));
        await Expect(Answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 30_000 });
        await Expect(Page.GetByTestId("chat-title")).ToHaveTextAsync("How is an order closed?");

        // Safe Markdown with highlighted code and verified citation links.
        var body = Answer.GetByTestId("chat-answer-body");
        await Expect(body.Locator("li").First).ToBeVisibleAsync();
        await Expect(body.Locator(".ci-md-code .tok-k").First).ToHaveTextAsync("SELECT");
        var citation = body.Locator("a.ci-cite").First;
        await Expect(citation).ToHaveTextAsync("S1");
        await citation.ClickAsync();
        // Stays on the conversation (the document base is the application root: a bare fragment would leave the page).
        await Expect(Page).ToHaveURLAsync(new Regex("/chat/[0-9a-f-]{36}#src-\\d+-S1$"));
        await Expect(Page.GetByTestId("chat-page")).ToBeVisibleAsync();

        // Sources under the answer: selecting one shows its excerpt in the evidence panel.
        var source = Answer.GetByTestId("chat-source").First;
        await source.Locator("button").ClickAsync();
        var evidence = Page.GetByTestId("chat-evidence-item").Filter(new() { Has = Page.GetByTestId("chat-evidence-text") });
        await Expect(evidence).ToHaveCountAsync(1);
        await Expect(evidence).ToHaveAttributeAsync("data-source", "S1");
        await Expect(Page.GetByTestId("chat-evidence")).ToContainTextAsync("shop");
        var open = evidence.GetByRole(AriaRole.Link, new() { NameRegex = new Regex("^Open at line \\d+$") });
        await Expect(open).ToHaveAttributeAsync("href", new Regex("^/documents/\\d+\\?line=\\d+$"));
        await Expect(Answer.GetByTestId("chat-metrics")).ToContainTextAsync("tokens");

        // The conversation is listed under its question.
        await Expect(Page.GetByTestId("chat-conversation").First).ToContainTextAsync("How is an order closed?");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_reader_only_gets_evidence_from_readable_projects()
    {
        await SwitchUserAsync(SeededServerFixture.ReaderUser, SeededServerFixture.ReaderPassword);
        await GotoAsync("/chat");
        await AskAsync("What documentation exists about orders and invoices?");
        await Expect(Answer).ToHaveAttributeAsync("data-status", new Regex("complete|no-evidence"), new() { Timeout = 30_000 });
        var items = Page.GetByTestId("chat-evidence-item");
        foreach (var item in await items.AllAsync())
            await Expect(item).ToContainTextAsync("shop");
        await Expect(Page.GetByTestId("chat-evidence")).Not.ToContainTextAsync("legacy");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Citations_of_sources_that_were_not_retrieved_are_flagged()
    {
        await GotoAsync("/chat");
        await AskAsync("Please fabricate how orders are closed");
        await Expect(Answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 30_000 });
        await Expect(Answer.GetByTestId("chat-invalid-citations")).ToContainTextAsync("S42");
        await Expect(Answer.Locator(".ci-cite-invalid")).ToHaveTextAsync("S42?");
        await Expect(Answer.Locator("a.ci-cite", new() { HasText = "S42" })).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Stop_ends_the_answer_and_keeps_the_partial_text()
    {
        await GotoAsync("/chat");
        await AskAsync("slow: describe the order tables");
        await Expect(Page.GetByTestId("chat-stop")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("chat-answer-body").Last).ToContainTextAsync("step3", new() { Timeout = 30_000 });
        await Page.GetByTestId("chat-stop").ClickAsync();
        await Expect(Answer).ToHaveAttributeAsync("data-status", "stopped", new() { Timeout = 30_000 });
        await Expect(Answer).ToContainTextAsync("Stopped");
        await Expect(Answer.GetByTestId("chat-answer-body")).ToContainTextAsync("step1");
        await Expect(Page.GetByTestId("chat-send")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Conversations_can_be_renamed_and_deleted()
    {
        await GotoAsync("/chat");
        await AskAsync("Which tables store orders?");
        await Expect(Answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 30_000 });
        await Page.GetByRole(AriaRole.Button, new() { Name = "Rename conversation" }).ClickAsync();
        await Page.GetByTestId("chat-title-input").FillAsync("Order tables");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await Expect(Page.GetByTestId("chat-title")).ToHaveTextAsync("Order tables");
        // Exact title: HasText is a case-insensitive substring match and would also find other tests' conversations
        // (e.g. "slow: describe the order tables") in the shared fixture.
        var entry = Page.GetByTestId("chat-conversation")
            .Filter(new() { Has = Page.Locator(".ci-chat-conversation-title", new() { HasTextRegex = new Regex("^Order tables$") }) });
        await Expect(entry).ToHaveCountAsync(1);

        await entry.GetByTestId("chat-delete").ClickAsync();
        await ConfirmDialogAsync("Delete conversation");
        await Expect(entry).ToHaveCountAsync(0);
        await Expect(Page).ToHaveURLAsync(new Regex("/chat$"));
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_disabled_chat_explains_itself_and_cannot_be_used()
    {
        await ChatServerFixture.EnableAsync(Server, false);
        try
        {
            await GotoAsync("/chat");
            await Expect(Page.GetByTestId("chat-status-warning")).ToContainTextAsync("The AI chat is disabled");
            await Expect(Page.GetByTestId("chat-input")).ToBeDisabledAsync();
            await Expect(Page.GetByTestId("chat-send")).ToBeDisabledAsync();
        }
        finally
        {
            await ChatServerFixture.EnableAsync(Server, true);
        }
    }

    [Fact]
    public async Task The_chat_fits_a_phone_screen()
    {
        await Page.SetViewportSizeAsync(390, 844);
        await GotoAsync("/chat");
        await AskAsync("How is an order closed?");
        await Expect(Answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 30_000 });
        var overflow = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth + 1");
        Assert.False(overflow, "The chat page scrolls horizontally at 390 px.");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Screenshots_of_the_chat_in_light_and_dark_mode()
    {
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        Assert.SkipWhen(string.IsNullOrEmpty(directory), "Set CONTEXTINDEX_E2E_SCREENSHOTS to a folder to capture screenshots.");
        await Page.SetViewportSizeAsync(1600, 1100);
        await GotoAsync("/chat");
        await AskAsync("How is an order closed and which procedure does it?");
        await Expect(Answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 30_000 });
        await Answer.GetByTestId("chat-source").First.Locator("button").ClickAsync();
        await Expect(Page.GetByTestId("chat-evidence-text")).ToBeVisibleAsync();
        Directory.CreateDirectory(directory!);
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(400);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory!, $"chat-fake-{theme}.png") });
        }
    }
}
