// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Projects;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Storage;

internal static class StorageTestSupport
{
    public static readonly AccessScope Admin = TestEnvironment.Admin;

    public static AccessScope Reader(params string[] projects) => new()
    {
        IsAuthenticated = true, DisplayName = "reader", UserId = "reader", ReadableProjects = projects.ToHashSet(), ManageableProjects = new HashSet<string>(),
    };

    /// <summary>Writes a small documentation folder whose words are unique to the project.</summary>
    public static string WriteDocs(TestEnvironment env, string projectId, int files = 3, string? sharedText = null)
    {
        var folder = Path.Combine(env.Root, "sources", projectId);
        Directory.CreateDirectory(folder);
        for (var i = 0; i < files; i++)
        {
            File.WriteAllText(Path.Combine(folder, $"page{i}.md"),
                $"# {projectId} page {i}\n\nThe {projectId}zeta{i} component stores orders in the warehouse ledger.\n\n## Details\n\n" +
                $"Shipping of {projectId} parcels uses the courier service number {i}.\n");
        }
        if (sharedText is not null) File.WriteAllText(Path.Combine(folder, "shared.md"), sharedText);
        return folder;
    }

    public static async Task<Project> CreateAsync(TestEnvironment env, string projectId, ProjectStorageRequest? storage, string? folder = null,
        params string[] links)
    {
        folder ??= WriteDocs(env, projectId);
        using var scope = env.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ProjectService>().CreateAsync(Admin, new Project
        {
            Id = projectId, Name = "Project " + projectId, IndexingMode = IndexingMode.Manual,
            Folders = [new SourceFolder { Name = "docs", Path = folder, Kind = SourceKind.Documentation, GitMode = GitMode.None }],
            Links = links.Select(l => new ProjectLink { LinkedProjectId = l, Kind = ProjectLinkKind.DependsOn }).ToList(),
        }, storage, CancellationToken.None);
    }

    public static async Task<Project> CreateAndIndexAsync(TestEnvironment env, string projectId, ProjectStorageRequest? storage, string? folder = null,
        params string[] links)
    {
        var project = await CreateAsync(env, projectId, storage, folder, links);
        var run = await env.IndexAsync(projectId);
        Assert.True(run.Status is IndexRunStatus.Succeeded, $"{run.Status}: {run.Summary} {run.Error}");
        return project;
    }

    public static Task<ProjectStorageInfo> StorageOf(TestEnvironment env, string projectId) =>
        env.Services.GetRequiredService<IProjectStorageDirectory>().GetAsync(projectId, CancellationToken.None);

    public static Task<List<ProjectDatabase>> DatabasesAsync(TestEnvironment env, string projectId) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().ProjectDatabases.AsNoTracking()
            .Where(d => d.ProjectId == projectId).OrderBy(d => d.CreatedAt).ToListAsync());

    public static string SqliteFile(TestEnvironment env, ProjectDatabase database) =>
        env.Services.GetRequiredService<ProjectDatabaseLocator>().SqliteFile(database);

    public static async Task<long> ScalarAsync(string file, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={file};Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    public static async Task ExecuteAsync(string file, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={file};Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    public static async Task<StorageJobView> ChangeAsync(TestEnvironment env, string projectId, string target, string method)
    {
        var name = "Project " + projectId;
        var job = await env.WithScopeAsync(sp => sp.GetRequiredService<StorageJobService>().StartAsync(Admin, projectId,
            new StorageChangeRequest { TargetProvider = target, Method = method, Confirmed = true, ConfirmProjectName = name }, CancellationToken.None));
        await env.Services.GetRequiredService<StorageJobRunner>().RunAsync(job.Id, CancellationToken.None);
        return await env.WithScopeAsync(sp => sp.GetRequiredService<StorageJobService>().GetJobAsync(Admin, job.Id, CancellationToken.None));
    }

    public static Task<List<string>> AuditActionsAsync(TestEnvironment env, string target) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Target == target).OrderBy(a => a.Id).Select(a => a.Action).ToListAsync());
}
