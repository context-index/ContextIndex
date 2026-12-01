// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// A server with the shop-system example split into four linked projects (each in its own database): the database
/// schema, the backend, the mobile client and the documentation — the setup of the architecture and graph explorer tests.
/// </summary>
public sealed class GraphExplorerServerFixture : ServerFixture
{
    public static readonly string[] Projects = ["shop-db", "shop-backend", "shop-mobile", "shop-docs"];

    protected override async Task SeedAsync(AppServer app)
    {
        var root = app.CopyExample("shop-system");
        await app.CreateProjectAsync("shop-db", "Shop database", ("schema", Path.Combine(root, "database"), SourceKind.Code));
        await app.CreateProjectAsync("shop-backend", "Shop backend", ("src", Path.Combine(root, "backend"), SourceKind.Code));
        await app.CreateProjectAsync("shop-mobile", "Shop mobile", ("app", Path.Combine(root, "mobile"), SourceKind.Code));
        await app.CreateProjectAsync("shop-docs", "Shop documentation", ("docs", Path.Combine(root, "docs"), SourceKind.Documentation));
        await app.WithScopeAsync(async sp =>
        {
            var projects = sp.GetRequiredService<ProjectService>();
            foreach (var (project, linked) in new[] { ("shop-backend", "shop-db"), ("shop-mobile", "shop-backend"), ("shop-docs", "shop-db"), ("shop-docs", "shop-backend") })
            {
                var p = (await projects.GetAsync(AppServer.AdminScope, project))!;
                p.Links.Add(new ProjectLink { ProjectId = project, LinkedProjectId = linked, Kind = ProjectLinkKind.DependsOn });
                await projects.UpdateAsync(AppServer.AdminScope, p);
            }
        });
        foreach (var project in Projects)
        {
            var run = await app.IndexAndWaitAsync(project);
            Assert.True(run.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors, $"{project}: {run.Status} {run.Error}");
        }
    }
}
