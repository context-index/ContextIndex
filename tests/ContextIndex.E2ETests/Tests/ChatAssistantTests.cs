using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The seeded projects with the deterministic chat provider (a reasoning model activated), a fake Hugging Face Hub (search, repository, tree,
/// model card) and a fake SearXNG instance; the Reader may read <c>shop</c> only.
/// </summary>
public sealed class AssistantServerFixture : SeededServerFixture
{
    public FakeSearxng Searxng { get; private set; } = null!;

    protected override AppServerOptions Options => new()
    {
        ConfigureServices = services =>
        {
            services.AddSingleton<IChatBackend, FakeChatBackend>();
            services.AddHttpClient(HuggingFaceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new FakeHub());
            services.Configure<HttpClientFactoryOptions>(HuggingFaceClient.HttpClientName, o => o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = new FakeHub()));
        },
    };

    public override async ValueTask InitializeAsync()
    {
        Searxng = await FakeSearxng.StartAsync();
        await base.InitializeAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Searxng.DisposeAsync();
    }

    protected override async Task SeedAsync(AppServer app)
    {
        await base.SeedAsync(app);
        await app.WithScopeAsync(async sp =>
        {
            var users = sp.GetRequiredService<UserService>();
            var reader = (await users.ListAsync(AppServer.AdminScope, CancellationToken.None)).Single(u => u.UserName == ReaderUser);
            await users.GrantAsync(AppServer.AdminScope, ShopProject, PrincipalType.User, reader.Id, AccessLevel.Read, CancellationToken.None);
        });
        await app.Services.GetRequiredService<ChatSettingsStore>().SaveAsync(new ChatSettings
        {
            Enabled = true, DefaultModel = FakeChatBackend.Model, ActiveModels = [FakeChatBackend.Second, FakeChatBackend.Thinker],
        }, "e2e", null);
    }

    /// <summary>A minimal Hugging Face Hub: two search hits, one repository with two GGUF files and a model card.</summary>
    private sealed class FakeHub : HttpMessageHandler
    {
        private const string Commit = "0123456789abcdef0123456789abcdef01234567";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            string? json = null;
            string? text = null;
            if (path == "/api/models")
                json = """
                    [
                      {"id":"e2e/Qwen3-4B-GGUF","downloads":512000,"likes":321,"lastModified":"2026-05-01T10:00:00.000Z","pipeline_tag":"text-generation",
                       "tags":["gguf","conversational","license:apache-2.0","en","de"],"gguf":{"total":4022468096,"architecture":"qwen3","context_length":40960},
                       "cardData":{"license":"apache-2.0","language":["en","de"]},
                       "siblings":[{"rfilename":"Qwen3-4B-Q4_K_M.gguf"},{"rfilename":"Qwen3-4B-Q8_0.gguf"}]},
                      {"id":"e2e/Giant-70B-GGUF","downloads":9000,"likes":10,"pipeline_tag":"text-generation","tags":["gguf","conversational","license:llama3"],
                       "gguf":{"total":70000000000,"architecture":"llama"},"siblings":[{"rfilename":"Giant-70B-Q4_K_M.gguf"}]},
                      {"id":"e2e/Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-MTP-GGUF","downloads":800,"likes":5,"pipeline_tag":"image-text-to-text",
                       "tags":["gguf","conversational","license:apache-2.0"],"gguf":{"total":1863907840,"architecture":"qwen35","context_length":262144},
                       "siblings":[{"rfilename":"Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-FastMTP-32K.gguf"},{"rfilename":"Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-IQ2_M.gguf"},
                                   {"rfilename":"Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-original-full-precision-export-without-quantization-name.gguf"},
                                   {"rfilename":"mmproj-Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-BF16.gguf"}]}
                    ]
                    """;
            else if (path == "/api/models/e2e/Qwen3-4B-GGUF/revision/main")
                json = """{"id":"e2e/Qwen3-4B-GGUF","sha":"COMMIT","tags":["license:apache-2.0"],"downloads":512000,"likes":321,"gguf":{"total":4022468096,"architecture":"qwen3","context_length":40960}}"""
                    .Replace("COMMIT", Commit, StringComparison.Ordinal);
            else if (path == $"/api/models/e2e/Qwen3-4B-GGUF/tree/{Commit}")
                json = """
                    [{"type":"file","path":"Qwen3-4B-Q4_K_M.gguf","size":2497280256,"lfs":{"oid":"7485fe6f11af29433bc51cab58009521f205840f5b4ae3a32fa7f92e8534fdf5","size":2497280256}},
                     {"type":"file","path":"Qwen3-4B-Q8_0.gguf","size":4280405248,"lfs":{"oid":"aaaafe6f11af29433bc51cab58009521f205840f5b4ae3a32fa7f92e8534fdf5","size":4280405248}}]
                    """;
            else if (path == $"/e2e/Qwen3-4B-GGUF/resolve/{Commit}/README.md")
                text = "---\nlicense: apache-2.0\n---\n# Qwen3 4B GGUF\n\nA **compact** reasoning model. <script>alert(1)</script>\n";
            var response = json is not null ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") }
                : text is not null ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "text/markdown") }
                : new HttpResponseMessage(HttpStatusCode.NotFound);
            return Task.FromResult(response);
        }
    }
}

/// <summary>
/// The assistant in the browser: tool calls and the reasoning panel, the language switch that keeps the conversation, the options with their
/// effective values, the web search hint for administrators (hidden for readers), the SearXNG test, the chat analytics for administrators and
/// "My usage" for every user, and the Hugging Face filters.
/// </summary>
public sealed class ChatAssistantTests(AssistantServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<AssistantServerFixture>(fixture, playwright), IClassFixture<AssistantServerFixture>
{
    private ILocator Answer => Page.GetByTestId("chat-answer").Last;

    private static string? Screenshots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    private async Task AskAsync(string question)
    {
        await Page.GetByTestId("chat-input").FillAsync(question);
        await Expect(Page.GetByTestId("chat-send")).ToBeEnabledAsync();
        await Page.GetByTestId("chat-send").ClickAsync();
    }

    private async Task AnsweredAsync() => await Expect(Answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 30_000 });

    private async Task UseProjectsAsync()
    {
        var toggle = Page.GetByTestId("chat-toggle-projects");
        if (await toggle.GetAttributeAsync("aria-pressed") != "true") await toggle.ClickAsync();
        await Expect(toggle).ToHaveAttributeAsync("aria-pressed", "true");
    }

    private async Task ShootAsync(string name)
    {
        if (Screenshots is not { } directory) return;
        Directory.CreateDirectory(directory);
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(300);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory, $"{name}-{theme}.png") });
        }
    }

    [Fact]
    public async Task Project_data_lookups_and_the_reasoning_panel_are_shown_with_the_answer()
    {
        await Page.SetViewportSizeAsync(1440, 1000);
        await GotoAsync("/chat");
        await ChooseModelAsync(FakeChatBackend.Thinker);
        await UseProjectsAsync();
        var reasoning = Page.GetByTestId("chat-toggle-reasoning");
        await Expect(reasoning).ToHaveAttributeAsync("data-supported", "true");
        // Think is remembered per user: another test may have left it on.
        if (await reasoning.GetAttributeAsync("aria-pressed") == "true") await reasoning.ClickAsync();
        await Expect(reasoning).ToHaveAttributeAsync("aria-pressed", "false");
        await reasoning.ClickAsync();
        await Expect(reasoning).ToHaveAttributeAsync("aria-pressed", "true");
        // The model stays in the thinking phase until the test has seen it: the phase lasts about a second, and on a busy machine the page
        // can render the finished answer first.
        var backend = Server.Services.GetServices<IChatBackend>().OfType<FakeChatBackend>().Single();
        var thinking = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        backend.HoldThinking = thinking;
        try
        {
            await AskAsync("How many tables are in the Shop system project?");
            // While the model thinks, the panel is open and says so; afterwards it is collapsed with the duration.
            var panel = Answer.GetByTestId("chat-reasoning");
            await Expect(panel).ToHaveAttributeAsync("data-state", "thinking");
            await Expect(panel).ToHaveAttributeAsync("open", "");
            await Expect(panel.GetByTestId("chat-reasoning-text")).ToContainTextAsync("First I read the project data.");
        }
        finally
        {
            backend.HoldThinking = null;
            thinking.TrySetResult();
        }
        await AnsweredAsync();
        await Expect(Answer.GetByTestId("chat-reasoning")).Not.ToHaveAttributeAsync("open", "");
        await Expect(Answer.GetByTestId("chat-reasoning")).ToContainTextAsync("Thought for");
        await Expect(Answer.GetByTestId("chat-answer-body")).Not.ToContainTextAsync("Done thinking");
        // The statistics were looked up before the answer and are shown as a call; the answer is attributed to project data.
        var call = Answer.GetByTestId("chat-tool-call");
        await Expect(call).ToHaveCountAsync(1);
        await Expect(call).ToContainTextAsync("Looked up statistics for Shop system");
        await Expect(Answer.GetByTestId("chat-answer-body")).ToContainTextAsync("According to the project data: Project: Shop system (id: shop)");
        await Expect(Answer.GetByTestId("chat-origin-data")).ToBeVisibleAsync();
        await ShootAsync("assistant-thinking-tools");
        await call.ClickAsync();
        var sheet = Page.GetByTestId("chat-evidence");
        await Expect(sheet.GetByTestId("chat-source-group-data")).ToBeVisibleAsync();
        await Expect(sheet.GetByTestId("chat-evidence-text")).ToContainTextAsync("Entities by kind:");
        await Page.Keyboard.PressAsync("Escape");

        // The panel stays with the stored answer after a reload.
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Answer.GetByTestId("chat-reasoning")).ToContainTextAsync("Thought for");
        if (Screenshots is not null)
        {
            await Page.SetViewportSizeAsync(390, 844);
            await ShootAsync("assistant-thinking-tools-phone");
        }
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_composer_shows_Think_disabled_for_a_model_that_cannot_think_and_remembers_the_choice()
    {
        await Page.SetViewportSizeAsync(1280, 900);
        await GotoAsync("/chat");
        await ChooseModelAsync(FakeChatBackend.Model);
        var think = Page.GetByTestId("chat-toggle-reasoning");
        var chip = Page.GetByTestId("chat-model-chip");
        // A model that cannot think: Think is visible but disabled (still focusable); the chip and the picker show no lightbulb (icons, no
        // capability text) and screen readers hear "Doesn't think step by step"; a model that always thinks shows the filled lightbulb.
        await Expect(think).ToHaveAttributeAsync("data-supported", "false");
        await Expect(think).ToHaveAttributeAsync("aria-disabled", "true");
        await Expect(think).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(think).ToHaveAttributeAsync("title", "This model doesn't think step by step — choose a model that can think.");
        await Expect(chip).ToContainTextAsync("Deterministic test model");
        await Expect(chip).Not.ToContainTextAsync("No thinking");
        await Expect(chip.GetByTestId("model-capability-icons")).ToHaveAttributeAsync("data-think", "none");
        await Expect(chip.GetByTestId("model-capability-think")).ToHaveCountAsync(0);
        await Expect(chip.GetByTestId("model-capability-none")).ToHaveTextAsync("Doesn't think step by step");
        var picker = Page.GetByTestId("chat-model");
        await Expect(picker).ToHaveAccessibleNameAsync(new Regex("^Model: Deterministic test model\\s*Doesn't think step by step"));
        await picker.ClickAsync();
        var thinkerRow = Page.GetByTestId("chat-model-list").Locator($"[role=option][data-ref='{FakeChatBackend.Thinker}']");
        await Expect(thinkerRow.GetByTestId("model-capability-think")).ToHaveAttributeAsync("data-think", "always");
        await Expect(thinkerRow.GetByRole(AriaRole.Img, new() { Name = "Always thinks" })).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("chat-model-list").Locator($"[role=option][data-ref='{FakeChatBackend.Model}'] [data-testid=model-capability-think]")).ToHaveCountAsync(0);
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page.GetByTestId("chat-model-popover")).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("chat-think-hint")).ToHaveCountAsync(0);
        // The welcome shows the assistant's mark.
        await Expect(Page.GetByTestId("chat-welcome-mark").Locator("svg.ci-assistant-mark")).ToBeVisibleAsync();
        await think.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        var hint = Page.GetByTestId("chat-think-hint");
        await Expect(hint).ToContainTextAsync("This model doesn't think step by step");
        await Expect(think).ToHaveAttributeAsync("aria-pressed", "false");
        await ShootAsync("think-unsupported");
        if (Screenshots is not null)
        {
            await Page.SetViewportSizeAsync(390, 844);
            await ShootAsync("think-unsupported-phone");
            await Page.SetViewportSizeAsync(1280, 900);
        }

        // The hint offers an activated model that can think.
        await hint.GetByTestId("chat-think-use-model").ClickAsync();
        await Expect(Page.GetByTestId("chat-model")).ToHaveAttributeAsync("data-value", FakeChatBackend.Thinker);
        await Expect(hint).ToHaveCountAsync(0);
        await Expect(think).ToHaveAttributeAsync("data-supported", "true");
        await Expect(think).Not.ToHaveAttributeAsync("aria-disabled", "true");
        await Expect(chip.GetByTestId("model-capability-think")).ToHaveAttributeAsync("data-think", "always");
        await Expect(chip.GetByRole(AriaRole.Img, new() { Name = "Always thinks" })).ToBeVisibleAsync();
        if (await think.GetAttributeAsync("aria-pressed") == "true") await think.ClickAsync();
        await Expect(think).ToHaveAttributeAsync("aria-pressed", "false");
        await think.ClickAsync();
        await Expect(think).ToHaveAttributeAsync("aria-pressed", "true");
        await AskAsync("What is a monad?");
        await AnsweredAsync();
        await Expect(Answer.GetByTestId("chat-reasoning")).ToContainTextAsync("Thought for");
        await Expect(Answer.GetByTestId("chat-assistant-avatar").Locator("svg.ci-assistant-mark")).ToBeVisibleAsync();
        await ShootAsync("think-on");
        var conversation = new Uri(Page.Url).AbsolutePath;

        // The choice is remembered for the user's new conversations (also after a reload: it is stored on the server).
        await Page.GetByTestId("chat-new").ClickAsync();
        await Expect(think).ToHaveAttributeAsync("aria-pressed", "true");
        await GotoAsync("/chat");
        await ChooseModelAsync(FakeChatBackend.Thinker);
        await Expect(think).ToHaveAttributeAsync("aria-pressed", "true");
        if (Screenshots is not null)
        {
            await SwitchLanguageAsync("ar");
            await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
            await ShootAsync("think-on-arabic");
            await Page.SetViewportSizeAsync(390, 844);
            await ShootAsync("think-on-arabic-phone");
            await Page.SetViewportSizeAsync(1280, 900);
            await SwitchLanguageAsync("en");
        }

        // Switched off in a conversation: new conversations start without it again; the default model is restored for the other tests.
        await GotoAsync(conversation);
        await think.ClickAsync();
        await Expect(think).ToHaveAttributeAsync("aria-pressed", "false");
        await ChooseModelAsync("");
        await GotoAsync("/chat");
        await ChooseModelAsync(FakeChatBackend.Thinker);
        await Expect(think).ToHaveAttributeAsync("aria-pressed", "false");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Switching_the_language_keeps_the_conversation_and_an_unsent_question()
    {
        await GotoAsync("/chat");
        await AskAsync("What is a monad?");
        await AnsweredAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/chat/[0-9a-f-]{36}$"));
        var conversation = new Uri(Page.Url).AbsolutePath;
        await Page.GetByTestId("chat-input").FillAsync("A draft question");
        await Page.GetByTestId("language-picker-trigger").ClickAsync();
        await Page.GetByTestId("language-option-de").ClickAsync();
        // The URL stays the same: wait for the new page in the chosen language, not for the URL.
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", "de");
        await Page.WaitForURLAsync(new Regex(Regex.Escape(conversation) + "$"));
        await WaitForInteractiveAsync();
        Assert.Equal(conversation, new Uri(Page.Url).AbsolutePath);
        await Expect(Page.GetByTestId("chat-question")).ToHaveCountAsync(1);
        await Expect(Page.GetByTestId("chat-question")).ToContainTextAsync("What is a monad?");
        await Expect(Page.GetByTestId("chat-send")).ToHaveTextAsync(new Regex("Senden"));
        await Expect(Page.GetByTestId("chat-input")).ToHaveValueAsync("A draft question");
        await Page.GetByTestId("language-picker-trigger").ClickAsync();
        await Page.GetByTestId("language-option-en").ClickAsync();
        // The URL stays the same: wait for the new page in the chosen language, not for the URL.
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", "en");
        await Page.WaitForURLAsync(new Regex(Regex.Escape(conversation) + "$"));
        await WaitForInteractiveAsync();
        await Expect(Page.GetByTestId("chat-send")).ToHaveTextAsync(new Regex("Send"));
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_options_show_the_effective_values_with_defaults_and_limits()
    {
        await GotoAsync("/chat");
        await AskAsync("Explain dependency injection briefly.");
        await AnsweredAsync();
        await Page.GetByTestId("chat-options-toggle").ClickAsync();
        var sheet = Page.GetByTestId("chat-options");
        var output = sheet.GetByTestId("chat-option").And(Page.Locator("[data-option=max-output]"));
        await Expect(output).ToHaveAttributeAsync("data-state", "default");
        await Expect(output.GetByTestId("chat-option-value")).ToHaveTextAsync("1,024");
        await Expect(output.GetByTestId("chat-option-default-value")).ToHaveTextAsync("Default: 1,024 · limit: 4,096");
        await output.Locator("input").FillAsync("2048");
        await output.Locator("input").BlurAsync();
        await Expect(output).ToHaveAttributeAsync("data-state", "custom");
        await Expect(output.GetByTestId("chat-option-value")).ToHaveTextAsync("2,048");
        await ShootAsync("assistant-options");
        await sheet.GetByTestId("chat-options-save").ClickAsync();
        // Saving is a server round trip: reload only once it is confirmed (a reload before would drop the unsaved option).
        await ExpectSnackbarAsync("Options saved for this conversation.");
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Page.GetByTestId("chat-options-toggle").ClickAsync();
        output = Page.GetByTestId("chat-options").GetByTestId("chat-option").And(Page.Locator("[data-option=max-output]"));
        await Expect(output).ToHaveAttributeAsync("data-state", "custom");
        await output.GetByTestId("chat-option-reset").ClickAsync();
        await Expect(output).ToHaveAttributeAsync("data-state", "default");
        await Expect(output.GetByTestId("chat-option-value")).ToHaveTextAsync("1,024");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Administrators_see_how_to_set_up_web_search_and_readers_see_nothing()
    {
        await GotoAsync("/chat");
        await Expect(Page.GetByTestId("chat-toggle-web-disabled")).ToBeDisabledAsync();
        await Expect(Page.GetByTestId("chat-web-setup")).ToHaveAttributeAsync("href", "/admin/ai-models#web-search");
        await Expect(Page.GetByTestId("chat-web-setup-mode")).ToBeVisibleAsync();
        await Page.GetByTestId("chat-web-setup").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/admin/ai-models#web-search$"));
        var web = Page.GetByTestId("ai-web-search");
        await Expect(web.GetByTestId("ai-web-guide")).ToContainTextAsync("limiter: false");
        // The test reports clearly what is wrong (no settings are saved by it).
        await web.GetByTestId("ai-web-endpoint").FillAsync(Fixture.Searxng.BaseUrl);
        await web.GetByTestId("ai-web-endpoint").BlurAsync();
        await web.GetByTestId("ai-web-test").ClickAsync();
        await Expect(web.GetByTestId("ai-web-test-result")).ToHaveAttributeAsync("data-status", "ok");
        await Expect(web.GetByTestId("ai-web-test-result")).ToContainTextAsync("SearXNG answers in JSON format: 1 results");
        Fixture.Searxng.JsonDisabled = true;
        try
        {
            await web.GetByTestId("ai-web-test").ClickAsync();
            await Expect(web.GetByTestId("ai-web-test-result")).ToHaveAttributeAsync("data-status", "json-disabled");
            await Expect(web.GetByTestId("ai-web-test-result")).ToContainTextAsync("Most public instances block it");
            if (Screenshots is not null)
            {
                await web.ScrollIntoViewIfNeededAsync();
                await ShootAsync("assistant-web-setup");
            }
        }
        finally
        {
            Fixture.Searxng.JsonDisabled = false;
        }

        await SwitchUserAsync(SeededServerFixture.ReaderUser, SeededServerFixture.ReaderPassword);
        await GotoAsync("/chat");
        await Expect(Page.GetByTestId("chat-toggle-projects")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("chat-toggle-web-disabled")).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("chat-web-setup")).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("chat-toggle-web")).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Administrators_see_the_chat_analytics_of_all_users_and_users_their_own_usage()
    {
        await SwitchUserAsync(SeededServerFixture.ReaderUser, SeededServerFixture.ReaderPassword);
        await GotoAsync("/chat");
        await AskAsync("Reader question about async code");
        await AnsweredAsync();
        await Answer.GetByTestId("chat-feedback-up").ClickAsync();
        await GotoAsync("/account/usage");
        var usage = Page.GetByTestId("chat-usage");
        await Expect(usage.GetByTestId("chat-usage-questions")).ToContainTextAsync("1");
        await Expect(usage.GetByTestId("chat-usage-feedback")).ToContainTextAsync("1 / 0");
        await Expect(usage.GetByTestId("chat-usage-by-user")).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("my-usage-export")).ToHaveAttributeAsync("href", "/api/v1/chat/usage.csv?range=30d");
        await ShootAsync("assistant-my-usage");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "MCP" }).ClickAsync();
        await Expect(Page.GetByTestId("my-mcp-usage")).ToBeVisibleAsync();
        // The administrators' page is not for readers.
        await GotoAsync("/monitoring/chat");
        await Expect(Page.GetByTestId("chat-analytics-page")).ToHaveCountAsync(0);

        await SwitchUserAsync(AppServer.AdminUser, AppServer.AdminPassword);
        await GotoAsync("/chat");
        await AskAsync("Admin question about records");
        await AnsweredAsync();
        await GotoAsync("/monitoring/chat");
        var page = Page.GetByTestId("chat-analytics-page");
        await Expect(page.GetByTestId("chat-usage-by-user")).ToContainTextAsync(SeededServerFixture.ReaderUser);
        await Expect(page.GetByTestId("chat-usage-by-user")).ToContainTextAsync(AppServer.AdminUser);
        await Expect(page.GetByTestId("chat-analytics-export")).ToHaveAttributeAsync("href", new Regex("^/api/v1/admin/chat/analytics\\.csv\\?range=30d"));
        await ShootAsync("assistant-chat-analytics");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_hugging_face_search_filters_models_and_shows_professional_details()
    {
        await Page.SetViewportSizeAsync(1440, 1000);
        await GotoAsync("/admin/ai-models?tab=find");
        // The page keeps only the button; the search is one large dialog.
        await Expect(Page.GetByTestId("ai-huggingface").GetByTestId("ai-hf-query")).ToBeHiddenAsync();
        await Page.GetByTestId("ai-hf-open").ClickAsync();
        var hub = Page.GetByTestId("ai-hf-dialog");
        await Expect(hub).ToBeVisibleAsync();
        await hub.GetByTestId("ai-hf-query").FillAsync("qwen3");
        await hub.GetByTestId("ai-hf-search").ClickAsync();
        await Expect(hub.GetByTestId("ai-hf-hit")).ToHaveCountAsync(3);
        // A repository with an MTP helper model: the parameters are the model's (27B, not the helper's 1.9B), the helper and the projector are
        // not offered, and the IQ2_M estimate is about 9 GB.
        var mtp = hub.Locator("[data-testid=ai-hf-hit][data-repo='e2e/Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-MTP-GGUF']");
        await Expect(mtp.GetByTestId("ai-hf-params")).ToHaveTextAsync("27B");
        await Expect(mtp.GetByTestId("ai-hf-variant")).ToHaveCountAsync(2);
        await Expect(mtp.GetByTestId("ai-hf-variant").Filter(new() { HasText = "FastMTP" })).ToHaveCountAsync(0);
        await Expect(mtp.GetByTestId("ai-hf-download")).ToHaveTextAsync(new Regex("^Download IQ2_M · ≈ (8|9)\\.\\d GB$"));
        await hub.GetByTestId("ai-hf-filters").Locator("summary").ClickAsync();
        await hub.GetByTestId("ai-hf-max-params").FillAsync("8");
        await hub.GetByTestId("ai-hf-permissive").CheckAsync();
        await hub.GetByTestId("ai-hf-search").ClickAsync();
        var hit = hub.GetByTestId("ai-hf-hit");
        await Expect(hit).ToHaveCountAsync(1);
        await Expect(hit).ToHaveAttributeAsync("data-repo", "e2e/Qwen3-4B-GGUF");
        await Expect(hub.GetByTestId("ai-hf-count")).ToContainTextAsync("Of 3 results, 1 matches the filters");
        await Expect(hit.GetByTestId("ai-hf-params")).ToHaveTextAsync("4B");
        await Expect(hit.GetByTestId("ai-hf-estimate")).ToContainTextAsync("tokens/s");
        await Expect(hit).ToContainTextAsync("Q8_0");
        // The card carries the one-click download of the recommended file (an estimate until the files are known) and the reasoning badge.
        var download = hit.GetByTestId("ai-hf-download");
        await Expect(download).ToHaveTextAsync(new Regex("^Download Q4_K_M · ≈ "));
        await Expect(hit.Locator("[data-testid=model-capability][data-capability=switchable]")).ToContainTextAsync("Can think (switchable)");
        var pane = hub.GetByTestId("ai-hf-details-pane");
        await Expect(pane.GetByTestId("ai-hf-details-empty")).ToBeVisibleAsync();

        // Details: the selected repository fills the pane next to the results (no page scroll, no second dialog), focus moves there.
        await hit.GetByTestId("ai-hf-details").ClickAsync();
        await Expect(hit).ToHaveAttributeAsync("data-selected", "true");
        var repository = pane.GetByTestId("ai-hf-repository");
        await Expect(repository.GetByTestId("ai-hf-file")).ToHaveCountAsync(2);
        await Expect(Page.Locator("#ai-hf-pane-title")).ToBeFocusedAsync();
        // The real file size replaces the estimate on the card.
        await Expect(download).ToHaveTextAsync("Download Q4_K_M · 2.3 GB");
        var card = repository.GetByTestId("ai-hf-model-card");
        await card.Locator("summary").ClickAsync();
        await Expect(card).ToContainTextAsync("A compact reasoning model.");
        Assert.Equal(0, await card.Locator("script").CountAsync());
        await ShootAsync("hf-dialog-details");

        // Download on the card: the license step replaces the details in the same pane (never a dialog on the dialog).
        await download.ClickAsync();
        var step = pane.GetByTestId("ai-license-step");
        await Expect(step.GetByTestId("ai-license-sha")).ToHaveTextAsync("7485fe6f11af29433bc51cab58009521f205840f5b4ae3a32fa7f92e8534fdf5");
        await Expect(Page.GetByTestId("ai-license-dialog")).Not.ToBeVisibleAsync();
        var accept = step.GetByTestId("ai-license-download");
        await Expect(accept).ToBeDisabledAsync();
        await step.GetByTestId("ai-license-accept").CheckAsync();
        await Expect(accept).ToBeEnabledAsync();
        await ShootAsync("hf-dialog-license");
        await step.GetByTestId("ai-license-cancel").ClickAsync();
        await Expect(repository.GetByTestId("ai-hf-file")).ToHaveCountAsync(2);

        // Arrow keys move between the results (selection follows focus); Escape closes the dialog.
        await hub.GetByTestId("ai-hf-max-params").FillAsync("");
        await hub.GetByTestId("ai-hf-permissive").UncheckAsync();
        await hub.GetByTestId("ai-hf-search").ClickAsync();
        await Expect(hub.GetByTestId("ai-hf-hit")).ToHaveCountAsync(3);
        await hub.GetByTestId("ai-hf-select").First.FocusAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        await Expect(hub.GetByTestId("ai-hf-hit").Nth(1)).ToHaveAttributeAsync("data-selected", "true");
        await Expect(pane.Locator("#ai-hf-pane-title")).ToHaveTextAsync("e2e/Giant-70B-GGUF");
        // A repository that cannot be loaded says why in the pane (never silently), with Retry.
        await Expect(pane.GetByTestId("ai-hf-details-error")).ToContainTextAsync("was not found");
        await Expect(pane.GetByTestId("ai-hf-details-retry")).ToBeVisibleAsync();
        await Expect(hub.GetByTestId("ai-hf-select").Nth(1)).ToBeFocusedAsync();

        // Phone width: full screen, the details replace the list, "Back" returns to the selected result.
        await Page.SetViewportSizeAsync(390, 844);
        await Expect(hub.GetByTestId("ai-hf-hit").First).ToBeHiddenAsync();
        await pane.GetByTestId("ai-hf-back").ClickAsync();
        await Expect(hub.GetByTestId("ai-hf-browser")).ToHaveAttributeAsync("data-view", "list");
        await Expect(hub.GetByTestId("ai-hf-select").Nth(1)).ToBeFocusedAsync();
        await Expect(pane).ToBeHiddenAsync();
        await ShootAsync("hf-dialog-phone-list");
        // 320 px: nothing in a result card runs past its edge (long repository and file names wrap).
        await Page.SetViewportSizeAsync(320, 700);
        await mtp.ScrollIntoViewIfNeededAsync();
        Assert.Equal(0, await hub.GetByTestId("ai-hf-hit").EvaluateAllAsync<int>(OverflowingCards));
        await ShootAsync("hf-dialog-320");
        await Page.SetViewportSizeAsync(390, 844);
        await hub.GetByTestId("ai-hf-select").First.ClickAsync();
        await Expect(hub.GetByTestId("ai-hf-browser")).ToHaveAttributeAsync("data-view", "details");
        await Expect(hub.GetByTestId("ai-hf-hit").First).ToBeHiddenAsync();
        await Expect(pane.GetByTestId("ai-hf-repository")).ToBeVisibleAsync();
        await Expect(Page.Locator("#ai-hf-pane-title")).ToBeFocusedAsync();
        await ShootAsync("hf-dialog-phone-details");
        await Page.SetViewportSizeAsync(1440, 1000);
        await Page.Keyboard.PressAsync("Escape");
        await Expect(hub).Not.ToBeVisibleAsync();

        // Right-to-left: the results on the right, the details on the left; nothing overflows a card at 320 px either.
        await SwitchLanguageAsync("ar");
        await Page.GetByTestId("ai-hf-open").ClickAsync();
        await hub.GetByTestId("ai-hf-query").FillAsync("qwen3");
        await hub.GetByTestId("ai-hf-search").ClickAsync();
        await Expect(hub.GetByTestId("ai-hf-hit")).ToHaveCountAsync(3);
        await hub.GetByTestId("ai-hf-hit").First.GetByTestId("ai-hf-details").ClickAsync();
        await Expect(pane.GetByTestId("ai-hf-repository")).ToBeVisibleAsync();
        await ShootAsync("hf-dialog-arabic");
        await Page.SetViewportSizeAsync(320, 700);
        await pane.GetByTestId("ai-hf-back").ClickAsync();
        Assert.Equal(0, await hub.GetByTestId("ai-hf-hit").EvaluateAllAsync<int>(OverflowingCards));
        await ShootAsync("hf-dialog-arabic-320");
        await Page.SetViewportSizeAsync(1440, 1000);
        await Page.Keyboard.PressAsync("Escape");
        await SwitchLanguageAsync("en");
        await AssertHealthyAsync();
    }

    /// <summary>
    /// The chat-model search starts with suggested searches in the results pane (the details pane says to pick a result); a suggestion
    /// searches; a click on the dimmed page around the dialog closes it like Escape.
    /// </summary>
    [Fact]
    public async Task The_chat_model_search_starts_with_suggestions_and_closes_on_a_click_outside()
    {
        await Page.SetViewportSizeAsync(1440, 1000);
        await GotoAsync("/admin/ai-models?tab=find");
        await Page.GetByTestId("ai-hf-open").ClickAsync();
        var hub = Page.GetByTestId("ai-hf-dialog");
        var start = hub.GetByTestId("ai-hf-start");
        await Expect(start).ToBeVisibleAsync();
        await Expect(start).ToContainTextAsync("Search Hugging Face for chat models");
        await Expect(start.GetByTestId("ai-hf-start-suggestion")).ToHaveCountAsync(6);
        await Expect(hub.GetByTestId("ai-hf-details-empty")).ToBeVisibleAsync();
        await ShootAsync("hf-dialog-start");
        await Page.Mouse.ClickAsync(6, 6);
        await Expect(hub).Not.ToBeVisibleAsync();

        await Page.GetByTestId("ai-hf-open").ClickAsync();
        await start.Locator("[data-testid=ai-hf-start-suggestion][data-ui-key=Qwen3]").ClickAsync();
        await Expect(hub.GetByTestId("ai-hf-hit")).ToHaveCountAsync(3);
        await Expect(hub.GetByTestId("ai-hf-query")).ToHaveValueAsync("Qwen3");
        await Expect(hub.GetByTestId("ai-hf-start")).ToHaveCountAsync(0);
        await Page.Keyboard.PressAsync("Escape");
        await Expect(hub).Not.ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    /// <summary>Result cards with content outside their box (either side, so right-to-left pages are covered as well).</summary>
    private const string OverflowingCards = """
        cards => cards.filter(card => {
            const box = card.getBoundingClientRect();
            return card.scrollWidth > card.clientWidth + 1
                || [...card.querySelectorAll('*')].some(e => { const r = e.getBoundingClientRect(); return r.width > 0 && (r.right > box.right + 1 || r.left < box.left - 1); });
        }).length
        """;
}
