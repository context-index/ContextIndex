// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Infrastructure.Chat;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>A corpus whose indexing stays observable (slowed passage calls) and two chat models that occupy memory (the fake resident backend).</summary>
public sealed class ModelLiveUsageServerFixture : ServerFixture
{
    public FakeResidentChatBackend Backend => Server.Services.GetRequiredService<FakeResidentChatBackend>();
    public ChatModelRuntime Runtime => Server.Services.GetRequiredService<ChatModelRuntime>();
    public HashEmbeddingProviderFactory Embeddings => Server.Services.GetServices<IEmbeddingProviderFactory>().OfType<HashEmbeddingProviderFactory>().Single();

    protected override AppServerOptions Options => new()
    {
        ConfigureServices = services =>
        {
            services.AddSingleton<FakeResidentChatBackend>();
            services.AddSingleton<IChatBackend>(sp => sp.GetRequiredService<FakeResidentChatBackend>());
        },
    };

    protected override async Task SeedAsync(AppServer app)
    {
        var corpus = Path.Combine(app.Root, "sources", "live");
        for (var i = 0; i < 300; i++)
        {
            var directory = Path.Combine(corpus, $"area{i % 10:00}");
            Directory.CreateDirectory(directory);
            var text = new StringBuilder($"# Topic {i}\n\n");
            for (var section = 1; section <= 4; section++) text.Append($"## Section {section}\n\nThe order service {i} writes invoices and shipments for chapter {section}.\n\n");
            await File.WriteAllTextAsync(Path.Combine(directory, $"topic-{i:000}.md"), text.ToString());
        }
        await app.CreateProjectAsync("live", "Live corpus", ("docs", corpus, SourceKind.Documentation));
        await app.Services.GetRequiredService<ChatSettingsStore>().SaveAsync(new ChatSettings
        {
            Enabled = true, DefaultModel = FakeResidentChatBackend.Alpha, ActiveModels = [FakeResidentChatBackend.Beta],
        }, "e2e", null);
    }
}

/// <summary>
/// The live model cards in the browser: on Administration › Embedding models (Hardware tab) a profile shows "indexing" with the project and
/// the combined progress while a run is underway, and "idle" again afterwards; on AI models a loaded chat model's card shows "answering"
/// while it answers, its device, and "not available on this system" for figures that cannot be attributed to its GPU. No horizontal scroll at
/// 390 px. Screenshots when <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> is set.
/// </summary>
public sealed class ModelLiveUsageTests(ModelLiveUsageServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ModelLiveUsageServerFixture>(fixture, playwright), IClassFixture<ModelLiveUsageServerFixture>
{
    private static readonly string? Shots = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");

    private async Task ShootAsync(string name, ILocator locator)
    {
        if (string.IsNullOrEmpty(Shots)) return;
        Directory.CreateDirectory(Shots);
        await locator.ScrollIntoViewIfNeededAsync();
        await locator.ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(Shots, name + ".png") });
    }

    private Task<int> OverflowAsync() => Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");

    [Fact]
    public async Task An_embedding_profile_shows_live_that_it_indexes_with_its_project_and_progress_and_idles_afterwards()
    {
        var profileId = await Fixture.Server.WithScopeAsync(async sp => (await sp.GetRequiredService<IEmbeddingProfileStore>().GetDefaultAsync())!.Id);
        await GotoAsync("/admin/models?tab=hardware");
        var section = Page.GetByTestId("embedding-live-usage");
        var card = section.GetByTestId("live-usage").And(Page.Locator($"[data-profile='{profileId}']"));
        // Idle: one summary row, closed; the profile is one line (no rows of dashes, "No indexing right now" once, in the summary).
        await Expect(card).ToHaveAttributeAsync("data-state", "idle", new() { Timeout = 20_000 });
        await Expect(card).ToHaveAttributeAsync("data-compact", "true");
        await Expect(section.GetByTestId("embedding-live-summary")).ToContainTextAsync("No indexing right now");
        await Expect(section.GetByTestId("embedding-live-details")).Not.ToHaveAttributeAsync("open", "");
        await Expect(section.GetByTestId("live-indexing-overall")).ToHaveCountAsync(0);
        await Expect(card.GetByTestId("live-usage-projects")).ToHaveCountAsync(0);

        // A run starts: the card wakes up without a reload (the live clock was idle) and shows the project and the combined progress.
        Fixture.Embeddings.PassageDelay = TimeSpan.FromMilliseconds(400);
        try
        {
            var run = await Fixture.Server.Services.GetRequiredService<IIndexingCoordinator>().EnqueueAsync("live", IndexTrigger.Manual, true, "e2e");
            await Expect(card).ToHaveAttributeAsync("data-state", "indexing", new() { Timeout = 30_000 });
            // In use: the section opens by itself and the profile shows the full block.
            await Expect(section).ToHaveAttributeAsync("data-active", "true");
            await Expect(section.GetByTestId("embedding-live-details")).ToHaveAttributeAsync("open", "");
            await Expect(card.Locator("[data-motion=orbit]")).ToBeVisibleAsync();
            await Expect(card.GetByTestId("live-usage-projects")).ToHaveAttributeAsync("data-count", "1");
            await Expect(card.GetByTestId("live-usage-projects")).ToContainTextAsync("live");
            await Expect(card.GetByTestId("live-usage-progress")).ToHaveAttributeAsync("data-running", "true");
            await Expect(card.GetByTestId("live-usage-progress-text")).ToContainTextAsync("Runs: 1 ·");
            await Expect(section.GetByTestId("live-indexing-overall")).ToHaveAttributeAsync("data-running", "true");
            await ShootAsync("model-live-usage-embedding", section);

            // The indexing page shows the same combined progress.
            await GotoAsync("/indexing");
            await Expect(Page.GetByTestId("indexing-overall")).ToHaveAttributeAsync("data-runs", "1", new() { Timeout = 20_000 });
            await Expect(Page.GetByTestId("indexing-overall-text")).ToContainTextAsync("Runs: 1 ·");

            // Phone width: no horizontal scroll with a live card.
            await GotoAsync("/admin/models?tab=hardware");
            await Page.SetViewportSizeAsync(390, 844);
            await Expect(card).ToHaveAttributeAsync("data-state", "indexing", new() { Timeout = 20_000 });
            await card.ScrollIntoViewIfNeededAsync();
            Assert.True(await OverflowAsync() <= 0, "no horizontal scroll at 390 px");
            await ShootAsync("model-live-usage-embedding-phone", card);
            await Page.SetViewportSizeAsync(1440, 1000);

            Fixture.Embeddings.PassageDelay = TimeSpan.Zero;
            await Fixture.Server.WaitForRunAsync(run.Id, TimeSpan.FromMinutes(3));
        }
        finally
        {
            Fixture.Embeddings.PassageDelay = TimeSpan.Zero;
        }
        // Done: idle again (the clock shows the idle state once and stops).
        await Expect(card).ToHaveAttributeAsync("data-state", "idle", new() { Timeout = 30_000 });
        await Expect(card).ToHaveAttributeAsync("data-compact", "true");
        await Expect(section).ToHaveAttributeAsync("data-active", "false");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_loaded_chat_model_shows_live_that_it_answers_where_it_runs_and_what_is_not_available()
    {
        Fixture.Backend.Release();
        await Fixture.Runtime.UnloadAllAsync();
        await Fixture.Runtime.LoadAsync(ChatModelRef.Parse(FakeResidentChatBackend.Alpha),
            await Fixture.Server.Services.GetRequiredService<IChatSettingsStore>().GetAsync(), "admin", null, CancellationToken.None);

        var admin = await Context.NewPageAsync();
        AttachListeners(admin);
        await admin.GotoAsync("/admin/ai-models");
        await WaitForInteractiveAsync(admin);
        var card = admin.GetByTestId("runtime-model").And(admin.Locator($"[data-model='{FakeResidentChatBackend.Alpha}']"));
        var live = card.GetByTestId("chat-live-usage");
        await Expect(live).ToHaveAttributeAsync("data-state", "ready", new() { Timeout = 20_000 });
        await Expect(live.GetByTestId("live-device")).ToHaveAttributeAsync("data-kind", "gpu");
        await Expect(live.GetByTestId("live-device")).ToContainTextAsync("Test GPU 8 GB");
        // The fake GPU is not one of this machine's GPUs: its load is not attributable - said in words, never 0 %.
        await Expect(live.GetByTestId("live-usage-gpu")).ToHaveAttributeAsync("data-available", "false");
        await Expect(live.GetByTestId("live-usage-gpu")).Not.ToContainTextAsync("0 %");
        await Expect(live.GetByTestId("live-usage-memory")).ToContainTextAsync("(estimate)");

        // A held answer: the card breathes "Answering chats" without a reload.
        await GotoAsync("/chat");
        await ChooseModelAsync(FakeResidentChatBackend.Alpha);
        await Page.GetByTestId("chat-input").FillAsync("hold: a question for the live card");
        await Expect(Page.GetByTestId("chat-send")).ToBeEnabledAsync();
        await Page.GetByTestId("chat-send").ClickAsync();
        try
        {
            await Expect(live).ToHaveAttributeAsync("data-state", "answering", new() { Timeout = 20_000 });
            await Expect(live.GetByTestId("chat-live-activity")).ToContainTextAsync("Answering chats");
            await ShootAsync("model-live-usage-chat", card);
            await admin.SetViewportSizeAsync(390, 844);
            await live.ScrollIntoViewIfNeededAsync();
            Assert.True(await admin.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth") <= 0,
                "no horizontal scroll at 390 px");
            await ShootAsync("model-live-usage-chat-phone", card);
        }
        finally
        {
            Fixture.Backend.Release();
        }
        await Expect(Page.GetByTestId("chat-answer").Last).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 20_000 });
        await Expect(live).ToHaveAttributeAsync("data-state", "ready", new() { Timeout = 20_000 });
        await AssertHealthyAsync();
    }
}
