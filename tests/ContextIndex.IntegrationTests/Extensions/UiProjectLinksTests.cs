// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Extensions;

public sealed class UiProjectLinksTests
{
    private const string Section = "test.plugin/project-links/section";
    private const string Page = "test.plugin/project-links/links";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_plugin_reads_the_links_of_the_current_project_only_and_only_those_the_viewer_may_read(TestDatabase database)
    {
        var resolver = new FakeExtensionResolver();
        await using var env = await TestEnvironment.CreateAsync(database: database,
            configureServices: services => services.AddSingleton<IExtensionPointResolver>(resolver));
        var plugin = new ProjectLinksUiProvider();
        resolver.Add(PluginExtensionPoints.UiContributions, plugin);
        var service = env.Services.GetRequiredService<IUiContributions>();
        await env.CreateProjectAsync("pl-up");
        await env.CreateProjectAsync("pl-secret");
        await env.CreateProjectAsync("pl-main");
        await env.CreateProjectAsync("pl-down");
        await env.CreateProjectAsync("pl-other");
        // The links: main depends on up and shares a database with secret; down is related to main; other links to up and secret (not main's).
        await LinkAsync(env, "pl-main", ("pl-up", ProjectLinkKind.DependsOn), ("pl-secret", ProjectLinkKind.SharesDatabase));
        await LinkAsync(env, "pl-down", ("pl-main", ProjectLinkKind.Related));
        await LinkAsync(env, "pl-other", ("pl-up", ProjectLinkKind.DependsOn), ("pl-secret", ProjectLinkKind.DependsOn));

        var viewer = new AccessScope { IsAuthenticated = true, UserId = "reader", ReadableProjects = new HashSet<string> { "pl-main", "pl-up", "pl-down" } };
        // Never the links of another project, and not a project the viewer cannot read.
        Assert.Equal([("pl-down", "Related", "Incoming"), ("pl-up", "DependsOn", "Outgoing")], await RowsAsync(service, viewer, "pl-main"));
        Assert.Equal(
            [("pl-down", PluginProjectLinkKind.Related, PluginProjectLinkDirection.Incoming), ("pl-up", PluginProjectLinkKind.DependsOn, PluginProjectLinkDirection.Outgoing)],
            plugin.AvailabilityLinks.Select(l => (l.ProjectId, l.Kind, l.Direction)));
        Assert.Equal(
            [("pl-down", "Related", "Incoming"), ("pl-secret", "SharesDatabase", "Outgoing"), ("pl-up", "DependsOn", "Outgoing")],
            await RowsAsync(service, TestEnvironment.Admin, "pl-main"));
        // The links of another project are never reachable: the viewer cannot read it, and the administrator gets that project's own links.
        Assert.Empty(await service.VisibleAsync(viewer, UiContributionKinds.Section, UiSlots.Project, "pl-other", Ct));
        await Assert.ThrowsAsync<NotFoundException>(() => service.RenderAsync(viewer, Section, "pl-other", Ct));
        Assert.Equal([("pl-secret", "DependsOn", "Outgoing"), ("pl-up", "DependsOn", "Outgoing")], await RowsAsync(service, TestEnvironment.Admin, "pl-other"));

        // Outside a project (a page) there is no current project; after the callback the reader is closed.
        var page = await service.RenderAsync(viewer, Page, null, Ct);
        Assert.Empty(Assert.IsType<UiTable>(Assert.Single(page.Content.Blocks)).Rows);
        Assert.Empty(await plugin.LastRenderRequest!.GetProjectLinksAsync(Ct));
        Assert.Empty(await plugin.LastAvailabilityRequest!.GetProjectLinksAsync(Ct));
        // An anonymous caller reads nothing.
        Assert.Empty(await service.VisibleAsync(new AccessScope(), UiContributionKinds.Section, UiSlots.Project, "pl-main", Ct));
    }

    private static async Task<IReadOnlyList<(string, string, string)>> RowsAsync(IUiContributions service, AccessScope viewer, string project)
    {
        // The availability check of the same request (the host runs it before it shows the section).
        var visible = await service.VisibleAsync(viewer, UiContributionKinds.Section, UiSlots.Project, project, Ct);
        Assert.Single(visible);
        var rendered = await service.RenderAsync(viewer, Section, project, Ct);
        Assert.False(rendered.Failed);
        return Assert.IsType<UiTable>(Assert.Single(rendered.Content.Blocks)).Rows.Select(r => (r[0], r[1], r[2])).ToList();
    }

    private static Task LinkAsync(TestEnvironment env, string project, params (string Linked, ProjectLinkKind Kind)[] links) => env.WithScopeAsync(async sp =>
    {
        var service = sp.GetRequiredService<ProjectService>();
        var existing = await service.GetAsync(TestEnvironment.Admin, project, Ct) ?? throw new InvalidOperationException(project);
        existing.Links = links.Select(l => new ProjectLink { LinkedProjectId = l.Linked, Kind = l.Kind }).ToList();
        return await service.UpdateAsync(TestEnvironment.Admin, existing, Ct);
    });
}
