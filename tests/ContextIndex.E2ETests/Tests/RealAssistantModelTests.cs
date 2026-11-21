using System.Text.RegularExpressions;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Opt-in: <c>CONTEXTINDEX_TEST_REASONING_MODELS_DIR</c> points to a chat models folder that contains <c>&lt;model id&gt;/</c> with the catalog GGUF
/// file (e.g. a hard link of an installed model); <c>CONTEXTINDEX_TEST_REASONING_MODEL</c> chooses the catalog model (default <c>qwen3-4b-q4km</c>;
/// also <c>qwen3-1.7b-q8</c>, <c>qwen3-8b-q4km</c>). The seeded projects plus a small test corpus "Advanced Calculator" (C# classes, docs, build output and an
/// image on disk) are answered by the real model on the CPU.
/// </summary>
public sealed class RealAssistantFixture : SeededServerFixture
{
    public static string ModelId => Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_REASONING_MODEL") is { Length: > 0 } id ? id : "qwen3-4b-q4km";
    public static string? ModelsDirectory => Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_REASONING_MODELS_DIR") is { Length: > 0 } path
                                             && ContextIndex.Modules.Chat.Models.ChatModelCatalog.Find(ModelId) is { } model
                                             && File.Exists(Path.Combine(path, ModelId, model.FileName)) ? path : null;

    protected override AppServerOptions Options => new()
    {
        Settings = new Dictionary<string, string?> { ["ContextIndex:Chat:ModelsDirectory"] = ModelsDirectory ?? Path.Combine(Path.GetTempPath(), "ci-no-models") },
    };

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
    }

    protected override async Task SeedAsync(AppServer app)
    {
        await base.SeedAsync(app);
        var root = Path.Combine(app.Root, "sources", "advanced-calculator");
        void Write(string relative, string content)
        {
            var path = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }
        Write("src/Models/Listing.cs", "namespace AdvancedCalculator.Models;\n\n/// <summary>A marketplace listing.</summary>\npublic sealed class Listing\n{\n    public Guid Id { get; init; }\n    public string Title { get; set; } = \"\";\n    public decimal Price { get; set; }\n    public ListingStatus Status { get; set; }\n}\n\npublic enum ListingStatus { Draft, Published, Sold }\n");
        Write("src/Models/Seller.cs", "namespace AdvancedCalculator.Models;\n\npublic sealed class Seller\n{\n    public Guid Id { get; init; }\n    public string Name { get; set; } = \"\";\n}\n\npublic sealed record SellerRating(Guid SellerId, int Stars);\n");
        Write("src/Services/ListingService.cs", "namespace AdvancedCalculator.Services;\n\npublic interface IListingService\n{\n    Task PublishAsync(Guid id);\n}\n\npublic sealed class ListingService : IListingService\n{\n    public Task PublishAsync(Guid id) => Task.CompletedTask;\n}\n");
        Write("src/Services/PaymentService.cs", "namespace AdvancedCalculator.Services;\n\n/// <summary>Charges buyers through the payment provider.</summary>\npublic sealed class PaymentService\n{\n    public Task ChargeAsync(Guid listingId, decimal amount) => Task.CompletedTask;\n}\n");
        Write("src/Controllers/ListingsController.cs", "namespace AdvancedCalculator.Controllers;\n\npublic sealed class ListingsController(AdvancedCalculator.Services.IListingService listings)\n{\n    public Task Publish(Guid id) => listings.PublishAsync(id);\n}\n");
        Write("docs/README.md", "# Advanced Calculator\n\nAdvanced Calculator is a second-hand marketplace: sellers publish listings, buyers pay through the PaymentService.\n");
        Write("appsettings.json", "{ \"Payments\": { \"Provider\": \"stripe\" } }\n");
        Directory.CreateDirectory(Path.Combine(root, "bin", "Debug"));
        File.WriteAllBytes(Path.Combine(root, "bin", "Debug", "AdvancedCalculator.dll"), [0x4D, 0x5A, 0, 0]);
        Directory.CreateDirectory(Path.Combine(root, "wwwroot"));
        File.WriteAllBytes(Path.Combine(root, "wwwroot", "logo.png"), [0x89, 0x50, 0x4E, 0x47, 0]);
        await app.CreateProjectAsync("advanced-calculator", "Advanced Calculator", ("app", root, SourceKind.Mixed));
        Assert.Equal(IndexRunStatus.Succeeded, (await app.IndexAndWaitAsync("advanced-calculator")).Status);
        await app.Services.GetRequiredService<ChatSettingsStore>().SaveAsync(new ChatSettings
        {
            Enabled = true, DefaultModel = "local:" + ModelId, GenerationTimeoutSeconds = 900, ContextLength = 8192,
        }, "e2e", null);
    }
}

public sealed class RealAssistantModelTests(RealAssistantFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<RealAssistantFixture>(fixture, playwright), IClassFixture<RealAssistantFixture>
{
    private ILocator Answer => Page.GetByTestId("chat-answer").Last;

    private static string? Screenshots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    private async Task<string> AskAsync(string question, string label)
    {
        var before = await Page.GetByTestId("chat-answer").CountAsync();
        await Page.GetByTestId("chat-input").FillAsync(question);
        await Page.GetByTestId("chat-send").ClickAsync();
        await Expect(Page.GetByTestId("chat-answer")).ToHaveCountAsync(before + 1, new() { Timeout = 900_000 });
        await Expect(Answer).ToHaveAttributeAsync("data-status", new Regex("complete|error|stopped"), new() { Timeout = 900_000 });
        var text = await Answer.GetByTestId("chat-answer-body").InnerTextAsync();
        var metrics = await Answer.GetByTestId("chat-metrics").InnerTextAsync();
        var tools = await Answer.GetByTestId("chat-tool-call").AllInnerTextsAsync();
        var from = await Answer.GetByTestId("chat-attribution-summary").CountAsync() > 0 ? await Answer.GetByTestId("chat-attribution-summary").InnerTextAsync() : "";
        var reasoning = await Answer.GetByTestId("chat-reasoning-text").CountAsync() > 0 ? await Answer.GetByTestId("chat-reasoning-text").TextContentAsync() : null;
        Console.WriteLine($"===== {label}\nQ: {question}\nTools: {string.Join(" | ", tools.Select(t => t.Trim()))}\n" +
                          (reasoning is null ? "" : $"Reasoning ({reasoning.Length} chars): {reasoning[..Math.Min(600, reasoning.Length)]}\n") +
                          $"A: {text}\n{from.Replace('\n', ' ')}\n{metrics}\n");
        return text;
    }

    private async Task NewChatAsync(bool projects)
    {
        await GotoAsync("/chat");
        await Page.GetByTestId("chat-new").ClickAsync();
        var toggle = Page.GetByTestId("chat-toggle-projects");
        if ((await toggle.GetAttributeAsync("aria-pressed") == "true") != projects) await toggle.ClickAsync();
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
    public async Task Qwen3_answers_the_users_questions_about_projects_counts_reasoning_and_languages()
    {
        Assert.SkipWhen(RealAssistantFixture.ModelsDirectory is null, "Set CONTEXTINDEX_TEST_REASONING_MODELS_DIR to a chat models folder with qwen3-4b-q4km.");
        Page.SetDefaultTimeout(900_000);
        await Page.SetViewportSizeAsync(1440, 1100);
        var stats = await Server.WithScopeAsync(async sp => (await sp.GetRequiredService<IKnowledgeIndexReader>().GetStatisticsAsync(["advanced-calculator"], CancellationToken.None)).Single());
        var classes = stats.EntitiesByKind.FirstOrDefault(k => k.Key == "class")?.Count ?? 0;
        Console.WriteLine($"Index: advanced-calculator has {classes} classes and {stats.Documents} indexed files; entities by kind: {string.Join(", ", stats.EntitiesByKind.Select(k => $"{k.Key} {k.Count}"))}");

        // 1. "My projects" with all projects: the user's first question.
        await NewChatAsync(projects: true);
        await AskAsync("hello, can you see my projects?", "projects");
        await ShootAsync("real-projects");

        // 2. Counting classes and files: the project data is looked up first (statistics of the index and the files on disk).
        var counts = await AskAsync("how many classes i have in advanced-calculator project? and how many files in general (all types of files)", "counts");
        await Expect(Answer.GetByTestId("chat-tool-call")).ToContainTextAsync("Looked up statistics for Advanced Calculator");
        await Answer.GetByTestId("chat-tool-call").ClickAsync();
        Console.WriteLine("Project data given to the model:\n" + await Page.GetByTestId("chat-evidence").GetByTestId("chat-evidence-text").TextContentAsync());
        await Page.Keyboard.PressAsync("Escape");
        Assert.Contains(classes.ToString(System.Globalization.CultureInfo.InvariantCulture), counts, StringComparison.Ordinal);
        await ShootAsync("real-counts");

        // 3. Visible reasoning (Qwen3 thinking mode) in its own panel.
        await NewChatAsync(projects: true);
        if (await Page.GetByTestId("chat-toggle-reasoning").GetAttributeAsync("aria-pressed") != "true") await Page.GetByTestId("chat-toggle-reasoning").ClickAsync();
        await Expect(Page.GetByTestId("chat-toggle-reasoning")).ToHaveAttributeAsync("aria-pressed", "true");
        await AskAsync("Which of my projects has the most indexed files, and how many?", "reasoning");
        await Expect(Answer.GetByTestId("chat-reasoning")).ToBeVisibleAsync();
        await ShootAsync("real-reasoning");

        // 4. A question the model may answer by calling a tool itself (function calling).
        await NewChatAsync(projects: true);
        await AskAsync("What does ListingService.cs in the advanced-calculator project contain? Read the file.", "read-file");

        // 5. The language rule: short greetings follow the UI language, a clear language wins, Arabic is recognized.
        await NewChatAsync(projects: false);
        var english = await AskAsync("hi", "hi (English UI)");
        await NewChatAsync(projects: false);
        var arabic = await AskAsync("مرحبا", "مرحبا (English UI)");
        await Page.GetByTestId("language-picker-trigger").ClickAsync();
        await Page.GetByTestId("language-option-de").ClickAsync();
        await WaitForInteractiveAsync();
        await NewChatAsync(projects: false);
        var german = await AskAsync("hi", "hi (German UI)");
        await ShootAsync("real-language-de");
        Assert.Matches(new Regex("[A-Za-z]"), english);
        Assert.Matches(new Regex("[\\u0600-\\u06FF]"), arabic);
        Assert.Matches(new Regex("(?i)\\b(hallo|ich|dir|du|kann|helfen|wie)\\b"), german);
        await Page.GetByTestId("language-picker-trigger").ClickAsync();
        await Page.GetByTestId("language-option-en").ClickAsync();
        await WaitForInteractiveAsync();
    }

    /// <summary>
    /// Think off and on with the same question: off, the answer comes directly and no thinking panel appears; on, the panel fills with the
    /// model's thinking and the answer stays clean (no think tags). Prints the timings and tokens per second of both.
    /// </summary>
    [Fact]
    public async Task Qwen3_lists_the_projects_after_the_user_allows_access_and_says_it_cannot_see_them_after_cancel()
    {
        Assert.SkipWhen(RealAssistantFixture.ModelsDirectory is null, "Set CONTEXTINDEX_TEST_REASONING_MODELS_DIR (and optionally CONTEXTINDEX_TEST_REASONING_MODEL).");
        Page.SetDefaultTimeout(900_000);
        await Page.SetViewportSizeAsync(1280, 1000);
        foreach (var allow in new[] { true, false })
        {
            await NewChatAsync(projects: false);
            await Page.GetByTestId("chat-input").FillAsync("give me list of my projects");
            await Page.GetByTestId("chat-send").ClickAsync();
            var card = Page.GetByTestId("chat-consent").Last;
            await Expect(card).ToHaveAttributeAsync("data-state", "pending");
            await card.GetByTestId(allow ? "chat-consent-allow" : "chat-consent-cancel").ClickAsync();
            await Expect(card).ToHaveAttributeAsync("data-state", allow ? "allowed" : "declined");
            await Expect(Page.GetByTestId("chat-answer")).ToHaveCountAsync(1, new() { Timeout = 900_000 });
            await Expect(Answer).ToHaveAttributeAsync("data-status", new Regex("complete|error|stopped"), new() { Timeout = 900_000 });
            var text = await Answer.GetByTestId("chat-answer-body").InnerTextAsync();
            Console.WriteLine($"===== consent {(allow ? "allowed" : "declined")}\nA: {text}\n{await Answer.GetByTestId("chat-metrics").InnerTextAsync()}\n");
            await ShootAsync(allow ? "real-consent-allowed" : "real-consent-declined");
            if (allow)
                foreach (var name in new[] { "Advanced Calculator", "Shop system", "Legacy docs" }) Assert.Contains(name, text, StringComparison.OrdinalIgnoreCase);
            else
                Assert.DoesNotContain("Advanced Calculator", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Think_shows_the_models_thinking_in_its_panel_and_keeps_the_answer_clean()
    {
        Assert.SkipWhen(RealAssistantFixture.ModelsDirectory is null, "Set CONTEXTINDEX_TEST_REASONING_MODELS_DIR (and optionally CONTEXTINDEX_TEST_REASONING_MODEL).");
        Page.SetDefaultTimeout(900_000);
        await Page.SetViewportSizeAsync(1440, 1100);
        const string question = "A train leaves at 9:40 and arrives at 11:05. How many minutes does the trip take? Answer in one sentence.";
        var think = Page.GetByTestId("chat-toggle-reasoning");
        foreach (var on in new[] { false, true })
        {
            await NewChatAsync(projects: false);
            await Expect(think).ToHaveAttributeAsync("data-supported", "true");
            if ((await think.GetAttributeAsync("aria-pressed") == "true") != on) await think.ClickAsync();
            await Expect(think).ToHaveAttributeAsync("aria-pressed", on ? "true" : "false");
            if (on) await Expect(Page.GetByTestId("chat-think-slower")).ToBeVisibleAsync();
            var answer = await AskAsync(question, $"{RealAssistantFixture.ModelId} think {(on ? "on" : "off")}");
            Assert.DoesNotContain("<think", answer, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("</think", answer, StringComparison.OrdinalIgnoreCase);
            Assert.False(string.IsNullOrWhiteSpace(answer));
            if (on)
            {
                var panel = Answer.GetByTestId("chat-reasoning");
                await Expect(panel).ToBeVisibleAsync();
                await Expect(panel).ToContainTextAsync("Thought for");
                var thinking = await Answer.GetByTestId("chat-reasoning-text").TextContentAsync() ?? "";
                Assert.True(thinking.Trim().Length > 20, thinking);
                Assert.DoesNotContain(thinking.Trim()[..Math.Min(40, thinking.Trim().Length)], answer, StringComparison.Ordinal);
            }
            else await Expect(Answer.GetByTestId("chat-reasoning")).ToHaveCountAsync(0);
            Console.WriteLine($"{(on ? "think on" : "think off")}: correct (85 minutes) = {answer.Contains("85", StringComparison.Ordinal)}");
            await ShootAsync($"real-think-{(on ? "on" : "off")}");
        }
        // Leave Think off for the other tests of this user.
        await think.ClickAsync();
        await Expect(think).ToHaveAttributeAsync("aria-pressed", "false");
    }
}
