// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Tests.Shared;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The project compositions section on a host of its own (fresh data directory <c>data-admin-compositions</c>, local mode, one project
/// without sources).
/// </summary>
public sealed partial class DocsPartC
{
    public async Task CaptureCompositionsAsync(IBrowser browser)
    {
        var data = Path.Combine(options.WorkDirectory, "data-admin-compositions");
        if (Directory.Exists(data)) DemoSeeder.DeleteDirectory(data);
        log("Project compositions (fresh data directory data-admin-compositions)");
        await using var target = await DemoHost.StartAsync(Path.Combine(options.RepositoryRoot, "src", "ContextIndex.Web"), data, DocsResourceProbe.Register,
            new Dictionary<string, string> { ["ContextIndex:Monitoring:InstanceName"] = InstanceName });
        await target.EnsureAdministratorAsync(DocsScenario.AdminUserName, DocsScenario.AdminDisplayName, "admin@example.org");
        // Among the example clones, outside the data directory (which is never indexed); shown as E:\src\my-blog.
        var blog = Path.Combine(reposRoot ?? Path.Combine(options.WorkDirectory, "repos"), "my-blog");
        Directory.CreateDirectory(blog);
        await target.CreateProjectAsync(new ContextIndex.Core.Projects.Project
        {
            Id = "my-blog", Name = "My blog", IndexingMode = ContextIndex.Core.Projects.IndexingMode.Manual,
            Folders = [new ContextIndex.Core.Projects.SourceFolder { Name = "docs", Path = blog, Kind = ContextIndex.Core.Projects.SourceKind.Documentation }],
        });
        var state = await AdminCentralSignInAsync(browser, target);

        foreach (var variant in DocsVariant.All)
        {
            await SignInTryAsync("Project compositions", variant, async () =>
            {
                await using var context = await AdminCentralContextAsync(browser, target, variant, state);
                var page = await context.NewPageAsync();
                await GotoAsync(page, "/projects/my-blog#compositions");
                await DetailAsync(page, variant, "projects/compositions", "[data-ui-id='projects.id.compositions']");
            });
            shots.Save();
        }
    }
}
