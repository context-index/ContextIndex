// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Security.Claims;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Events;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>The two activity icons of the top bar: who sees what, the cap of the runs list and the live updates from the services' events.</summary>
public sealed class TopBarActivityUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ci-topbar-activity-" + Guid.NewGuid().ToString("N"));
    private readonly IndexProgressTracker tracker = new();
    private AccessScope scope = AccessScope.LocalAdministrator("ui");
    private int resolved;

    public TopBarActivityUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        Directory.CreateDirectory(directory);
        var connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "management.db"), Pooling = false }.ToString();
        using (var db = CreateDb(connectionString))
        {
            db.Database.Migrate();
            db.Projects.Add(new Project { Id = "alpha", Name = "Alpha project" });
            db.Projects.Add(new Project { Id = "beta", Name = "Beta project" });
            db.SaveChanges();
        }

        var statistics = new IndexingPageLoadingTests.BlockingStatistics();
        context.Services.AddLogging();
        context.Services.AddScoped<IProjectsDb>(_ => CreateDb(connectionString));
        context.Services.AddSingleton(IndexingPageLoadingTests.Stub<IKnowledgeIndexWriter>.Create(statistics));
        context.Services.AddSingleton(IndexingPageLoadingTests.Stub<IDomainEventPublisher>.Create(statistics));
        context.Services.AddSingleton(IndexingPageLoadingTests.Stub<IAuditLog>.Create(statistics));
        context.Services.AddScoped<ProjectService>();
        context.Services.AddSingleton<IIndexProgressTracker>(tracker);
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver(() => { Interlocked.Increment(ref resolved); return scope; })));
    }

    public async ValueTask DisposeAsync()
    {
        await context.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(directory, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void Indexing_lists_only_readable_projects_and_follows_the_tracker()
    {
        scope = scope with { IsAdministrator = false, CanManageAll = false, ReadableProjects = new HashSet<string> { "alpha" } };
        var run = Run("alpha", 40);
        tracker.Report(run);
        tracker.Report(Run("beta", 10));
        var cut = context.Render<IndexingActivityMenu>();
        cut.WaitForAssertion(() => Assert.Equal("1", One(cut, "[data-testid=topbar-indexing-count]").TextContent));

        cut.Find("[data-testid=topbar-indexing]").Click();
        // A click can wait for the dispatcher (a refresh is rendering): the open list is awaited.
        cut.WaitForAssertion(() => One(cut, "[data-testid=topbar-indexing-run]"));
        var item = One(cut, "[data-testid=topbar-indexing-run]");
        Assert.Equal($"/indexing/runs/{run.RunId}", item.GetAttribute("href"));
        Assert.Contains("Alpha project", item.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Beta", cut.Markup, StringComparison.Ordinal);
        Assert.Equal("/indexing", One(cut, "[data-ui-id='layout.top-bar.indexing.panel.open-page']").GetAttribute("href"));

        // Live: the end and the start of a run arrive without any action of the user.
        tracker.Complete("alpha");
        cut.WaitForAssertion(() =>
        {
            Assert.Empty(All(cut, "[data-testid=topbar-indexing-run]"));
            Assert.Empty(All(cut, "[data-testid=topbar-indexing-count]"));
        });
        tracker.Report(Run("alpha", 5));
        cut.WaitForAssertion(() => One(cut, "[data-testid=topbar-indexing-run]"));
    }

    [Fact]
    public void Indexing_lists_at_most_100_runs()
    {
        for (var i = 0; i < 101; i++) tracker.Report(Run($"project-{i:000}", i % 100));
        var cut = context.Render<IndexingActivityMenu>();
        cut.WaitForAssertion(() => Assert.Equal("99+", One(cut, "[data-testid=topbar-indexing-count]").TextContent));

        cut.Find("[data-testid=topbar-indexing]").Click();
        cut.WaitForAssertion(() =>
        {
            Assert.Equal(100, All(cut, "[data-testid=topbar-indexing-run]").Count);
            Assert.Contains("101", cut.Find(".ci-menu-list > .ci-activity-note").TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Model_downloads_are_for_administrators_and_follow_the_download_events()
    {
        var paths = new DataPaths(directory);
        Directory.CreateDirectory(paths.ModelsDirectory);
        var options = new ContextIndexOptions { Models = new ModelOptions { DownloadBaseUrl = "http://127.0.0.1:9" } };
        context.Services.AddHttpClient();
        context.Services.AddSingleton(sp => new ModelDownloadService(sp.GetRequiredService<IHttpClientFactory>(), paths, null!, options,
            NullLogger<ModelDownloadService>.Instance));
        // Only their lists and events are used here.
        context.Services.AddSingleton(new ChatModelDownloadService(null!, null!, new ChatModelStore(paths, options, NullLogger<ChatModelStore>.Instance), options,
            null!, null!, NullLogger<ChatModelDownloadService>.Instance));
        context.Services.AddSingleton(new HfEmbeddingDownloadService(null!, null!, null!, paths, options, null!, null!,
            NullLogger<HfEmbeddingDownloadService>.Instance));

        var administrator = scope;
        scope = scope with { IsAdministrator = false, CanManageAll = false };
        var reader = context.Render<ModelDownloadsMenu>();
        reader.WaitForAssertion(() => Assert.True(Volatile.Read(ref resolved) > 0));
        Assert.Empty(reader.Markup.Trim());

        await context.DisposeComponentsAsync();
        scope = administrator;
        context.Services.GetRequiredService<UiSession>().Invalidate();
        var cut = context.Render<ModelDownloadsMenu>();
        cut.WaitForAssertion(() => One(cut, "[data-testid=topbar-downloads]"));
        cut.Find("[data-testid=topbar-downloads]").Click();
        cut.WaitForAssertion(() => Assert.Contains("No running or recent downloads.", cut.Markup, StringComparison.Ordinal));

        var model = ModelCatalog.Find(ModelCatalog.Qwen3EmbeddingId)!;
        var downloads = context.Services.GetRequiredService<ModelDownloadService>();
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => downloads.DownloadAsync(model, Xunit.TestContext.Current.CancellationToken));
        cut.WaitForAssertion(() =>
        {
            var item = One(cut, "[data-testid=topbar-download]");
            Assert.Equal("/admin/models", item.GetAttribute("href"));
            Assert.Contains(model.DisplayName, item.TextContent, StringComparison.Ordinal);
            Assert.Contains("Failed", item.TextContent, StringComparison.Ordinal);
        });
    }

    private static IndexProgress Run(string project, double percent) => new()
    {
        ProjectId = project, RunId = Guid.NewGuid(), Phase = "read", FilesTotal = 100, FilesProcessed = (int)percent, StartedAt = DateTimeOffset.UtcNow,
    };

    private static ContextIndexDbContext CreateDb(string connectionString)
    {
        var builder = new DbContextOptionsBuilder<ContextIndexDbContext>();
        new SqliteProviderModule().ConfigureDbContext(builder, connectionString);
        builder.UseOpenIddict();
        builder.ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, ProviderAwareModelCacheKeyFactory>();
        return new ContextIndexDbContext(builder.Options);
    }

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver(Func<AccessScope> scope) : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(scope());
    }
}
