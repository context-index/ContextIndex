// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// The <c>examples/shop-system</c> corpus as four linked projects (database, backend, mobile app, documentation),
/// indexed in-process. Used by the cross-project, MCP and relevance tests.
/// </summary>
internal static class ShopSystemCorpus
{
    public static readonly string[] Projects = ["shop-db", "shop-backend", "shop-mobile", "shop-docs"];

    /// <summary>Copies the example corpus to <paramref name="target"/>, creates the projects with links and indexes them.</summary>
    /// <param name="storage">Database of each project (null: the default dedicated database).</param>
    /// <param name="gitMode">Use None when the test requires a plain folder regardless of the parent temp directory.</param>
    public static async Task<IReadOnlyList<IndexRun>> CreateAndIndexAsync(IServiceProvider services, string target,
        Func<string, ContextIndex.Core.Storage.ProjectStorageRequest?>? storage = null, GitMode gitMode = GitMode.Auto)
    {
        var root = TestPaths.CopyExamples("shop-system", target);
        var admin = AccessScope.LocalAdministrator("test");
        var folders = new (string Project, string Folder, string Path, SourceKind Kind)[]
        {
            ("shop-db", "schema", Path.Combine(root, "database"), SourceKind.Code),
            ("shop-backend", "src", Path.Combine(root, "backend"), SourceKind.Code),
            ("shop-mobile", "app", Path.Combine(root, "mobile"), SourceKind.Code),
            ("shop-docs", "docs", Path.Combine(root, "docs"), SourceKind.Documentation),
        };
        using (var scope = services.CreateScope())
        {
            var projects = scope.ServiceProvider.GetRequiredService<ProjectService>();
            foreach (var (project, folder, path, kind) in folders)
            {
                await projects.CreateAsync(admin, new Project
                {
                    Id = project, Name = project, IndexingMode = IndexingMode.Manual,
                    Folders = [new SourceFolder { Name = folder, Path = path, Kind = kind, GitMode = gitMode }],
                }, storage?.Invoke(project), CancellationToken.None);
            }
            foreach (var (project, linked) in new[] { ("shop-backend", "shop-db"), ("shop-mobile", "shop-backend"), ("shop-docs", "shop-db"), ("shop-docs", "shop-backend") })
            {
                var p = (await projects.GetAsync(admin, project))!;
                p.Links.Add(new ProjectLink { ProjectId = project, LinkedProjectId = linked, Kind = ProjectLinkKind.DependsOn });
                await projects.UpdateAsync(admin, p);
            }
        }
        var runs = new List<IndexRun>();
        foreach (var project in Projects)
        {
            var run = await TestEnvironment.IndexAsync(services, project);
            Assert.True(run.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors, $"{project}: {run.Status} {run.Error} {run.Summary}");
            runs.Add(run);
        }
        return runs;
    }
}
