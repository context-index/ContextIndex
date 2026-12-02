// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Extensions;

public sealed class UiProjectStateTests
{
    private const string Page = "test.plugin/project-state/projects";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Availability_and_page_content_use_the_viewers_live_project_state(TestDatabase database)
    {
        var resolver = new FakeExtensionResolver();
        await using var env = await TestEnvironment.CreateAsync(database: database,
            configureServices: services => services.AddSingleton<IExtensionPointResolver>(resolver));
        var plugin = new ProjectStateUiProvider();
        resolver.Add(PluginExtensionPoints.UiContributions, plugin);
        var service = env.Services.GetRequiredService<IUiContributions>();
        var sources = Directory.CreateDirectory(Path.Combine(env.Root, "documents")).FullName;
        await File.WriteAllTextAsync(Path.Combine(sources, "first.md"), "# First document\n\nIndex this document.", Ct);
        await env.CreateProjectAsync("visible", ("docs", sources, SourceKind.Documentation));
        await env.CreateProjectAsync("private");

        var viewer = new AccessScope { IsAuthenticated = true, UserId = "reader", ReadableProjects = new HashSet<string> { "visible" } };
        Assert.Equal(["visible", "visible", "True", "Manual", "never", "Idle", "0"], await RowAsync(service, viewer));
        Assert.Equal("visible", Assert.Single(plugin.AvailabilityProjects).Id);

        // A key for the same user can have different project grants within the availability cache lifetime.
        var otherKey = viewer with
        {
            Channel = "api", ApiKeyId = "scoped-key", ApiKeyScopes = [ApiKeyScopes.Read], ReadableProjects = new HashSet<string> { "private" },
        };
        Assert.Equal("private", (await RowAsync(service, otherKey))[0]);
        Assert.Equal("private", Assert.Single(plugin.AvailabilityProjects).Id);
        Assert.Empty(await service.VisibleAsync(viewer with { ReadableProjects = new HashSet<string>() }, UiContributionKinds.Page, null, null, Ct));
        Assert.Empty(plugin.AvailabilityProjects);
        await service.ThemesAsync(Ct);
        Assert.Empty(plugin.AvailabilityProjects);

        await env.WithScopeAsync(async services =>
        {
            var db = services.GetRequiredService<IProjectsDb>();
            var project = await db.Projects.SingleAsync(p => p.Id == "visible", Ct);
            project.Name = "Renamed project";
            project.IndexingMode = IndexingMode.Watch;
            return await db.SaveChangesAsync(Ct);
        });
        var run = await env.IndexAsync("visible");
        var lastSuccessful = run.FinishedAt!.Value.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        await env.WithScopeAsync(async services =>
        {
            var db = services.GetRequiredService<IIndexingDb>();
            db.IndexRuns.Add(new IndexRun { ProjectId = "visible", Status = IndexRunStatus.Failed, FinishedAt = run.FinishedAt.Value.AddMinutes(5) });
            db.IndexRuns.Add(new IndexRun { ProjectId = "visible", Status = IndexRunStatus.Queued });
            var projects = services.GetRequiredService<IProjectsDb>();
            (await projects.Projects.SingleAsync(p => p.Id == "visible", Ct)).Enabled = false;
            return await db.SaveChangesAsync(Ct);
        });

        Assert.Equal(["visible", "Renamed project", "False", "Watch", lastSuccessful, "Queued", "1"], await RowAsync(service, viewer));
        Assert.Equal(1, Assert.Single(plugin.AvailabilityProjects).DocumentCount);
        Assert.Empty(await plugin.LastRenderRequest!.GetProjectsAsync(Ct));
        Assert.Empty(await plugin.LastAvailabilityRequest!.GetProjectsAsync(Ct));

        var adminContent = await service.RenderAsync(TestEnvironment.Admin, Page, null, Ct);
        Assert.Equal(["private", "visible"], Assert.IsType<UiTable>(Assert.Single(adminContent.Content.Blocks)).Rows.Select(row => row[0]));

        var section = await service.RenderAsync(viewer, "test.plugin/project-state/section", null, Ct);
        Assert.Empty(Assert.IsType<UiTable>(Assert.Single(section.Content.Blocks)).Rows);

        plugin.BeforeAvailabilityRead = () => resolver.Clear(PluginExtensionPoints.UiContributions);
        Assert.Empty(await service.VisibleAsync(viewer, UiContributionKinds.Page, null, null, Ct));
        Assert.Empty(plugin.AvailabilityProjects);
        var lastRequest = plugin.LastAvailabilityRequest;
        Assert.Empty(await service.VisibleAsync(viewer, UiContributionKinds.Page, null, null, Ct));
        await Assert.ThrowsAsync<NotFoundException>(() => service.RenderAsync(viewer, Page, null, Ct));
        Assert.Same(lastRequest, plugin.LastAvailabilityRequest);
        Assert.Empty(await plugin.LastRenderRequest!.GetProjectsAsync(Ct));
    }

    private static async Task<IReadOnlyList<string>> RowAsync(IUiContributions service, AccessScope viewer)
    {
        var rendered = await service.RenderAsync(viewer, Page, null, Ct);
        Assert.False(rendered.Failed);
        return Assert.Single(Assert.IsType<UiTable>(Assert.Single(rendered.Content.Blocks)).Rows);
    }
}
