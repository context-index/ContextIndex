// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Infrastructure.Storage.EngineIndex;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.Storage.StorageTestSupport;

namespace ContextIndex.IntegrationTests.EngineIndex;

internal static class EngineIndexTestSupport
{
    public const string Setting = "ContextIndex:Storage:EngineIndex";

    public static Dictionary<string, string?> Enabled(params (string Key, string Value)[] more)
    {
        var settings = new Dictionary<string, string?> { [Setting] = "true" };
        foreach (var (key, value) in more) settings[key] = value;
        return settings;
    }

    public static EngineIndexes Indexes(TestEnvironment env) => env.Services.GetRequiredService<EngineIndexes>();

    public static Task<T> ServiceAsync<T>(TestEnvironment env, Func<EngineIndexService, Task<T>> action) =>
        env.WithScopeAsync(sp => action(sp.GetRequiredService<EngineIndexService>()));

    public static Task<EngineIndexView> ViewAsync(TestEnvironment env, string project) => ServiceAsync(env, s => s.GetAsync(Admin, project, CancellationToken.None));

    /// <summary>Queues the rebuild and runs the job, like the server's worker does.</summary>
    public static async Task<StorageJobView> RebuildAsync(TestEnvironment env, string project)
    {
        var job = await ServiceAsync(env, s => s.RebuildAsync(Admin, project, CancellationToken.None));
        await env.Services.GetRequiredService<StorageJobRunner>().RunAsync(job.Id, CancellationToken.None);
        return await env.WithScopeAsync(sp => sp.GetRequiredService<StorageJobService>().GetJobAsync(Admin, job.Id, CancellationToken.None));
    }

    public static async Task<EngineIndexView> ActivateAsync(TestEnvironment env, string project)
    {
        var job = await RebuildAsync(env, project);
        Assert.True(job.Status == StorageJobStatuses.Succeeded, $"{job.Status}: {job.Error}");
        return await ServiceAsync(env, s => s.ConfirmAsync(Admin, project, CancellationToken.None));
    }

    public static Task<SearchResponse> SearchAsync(TestEnvironment env, string query, string mode, params string[] projects) =>
        SearchAsync(env, query, mode, 10, projects);

    /// <summary>
    /// A term of four characters or more also matches as a prefix (German compounds, <see cref="Infrastructure.Storage.EngineIndex.EngineIndexQueries"/>),
    /// so a query against a large, numbered test set can tie with as many documents as there are digits; <paramref name="pageSize"/> must then
    /// be wide enough to keep the one a test looks for, whichever one the ordering of the tie puts last.
    /// </summary>
    public static Task<SearchResponse> SearchAsync(TestEnvironment env, string query, string mode, int pageSize, params string[] projects) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(Admin,
            new SearchRequest { Query = query, Mode = mode, Projects = projects, PageSize = pageSize }, CancellationToken.None));

    /// <summary>The searches the engine answered while <paramref name="action"/> ran.</summary>
    public static async Task<(T Result, long Engine)> CountAsync<T>(TestEnvironment env, Func<Task<T>> action)
    {
        var before = Indexes(env).Searches;
        var result = await action();
        return (result, Indexes(env).Searches - before);
    }

    public static async Task<ProjectDatabase> DatabaseAsync(TestEnvironment env, string project) => Assert.Single(await DatabasesAsync(env, project));

    public static IReadOnlyList<string> Files(TestEnvironment env, ProjectDatabase database) => EngineIndexFiles.Builds(SqliteFile(env, database));

    /// <summary>What must never change through a rebuild, a switch or the way back: the content of the project's own tables.</summary>
    public static async Task<string> FingerprintAsync(TestEnvironment env, ProjectDatabase database)
    {
        var file = SqliteFile(env, database);
        var values = new List<long>();
        foreach (var table in new[] { "kn_documents", "kn_chunks", "kn_embeddings", "kn_entities", "kn_relations", "kn_sections" })
        {
            values.Add(await ScalarAsync(file, $"SELECT COUNT(*) FROM {table}"));
            values.Add(await ScalarAsync(file, $"SELECT COALESCE(MAX(rowid), 0) FROM {table}"));
        }
        values.Add(await ScalarAsync(file, "SELECT COALESCE(SUM(LENGTH(text) + LENGTH(search_text)), 0) FROM kn_chunks"));
        values.Add(await ScalarAsync(file, "SELECT COALESCE((SELECT CAST(value AS INTEGER) FROM kn_meta WHERE key = 'generation'), 0)"));
        return string.Join(",", values);
    }
}
