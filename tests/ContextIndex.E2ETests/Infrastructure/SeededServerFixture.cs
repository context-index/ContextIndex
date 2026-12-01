// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// A server with the indexed example corpora: project <c>shop</c> (examples/shop-system: SQL, C#, Dart, Markdown) and
/// project <c>legacy</c> (examples/legacy-docs), plus a Reader without project grants. The server starts on a copy of the
/// <see cref="SeededTemplate"/> (the examples are indexed once per test run) when its options allow it; otherwise it is seeded itself.
/// </summary>
public class SeededServerFixture : ServerFixture
{
    public const string ReaderUser = "reader";
    public const string ReaderPassword = "Reader-Password-123";
    public const string ShopProject = "shop";
    public const string LegacyProject = "legacy";

    private SeededTemplate? template;

    public IndexRun ShopRun { get; private set; } = default!;

    /// <summary>Start on a copy of the <see cref="SeededTemplate"/> (false: seed this server itself, e.g. for services that change indexing).</summary>
    protected virtual bool UseSeededTemplate => true;

    protected override async Task<AppServer> StartServerAsync(AppServerOptions options)
    {
        template = UseSeededTemplate && SeededTemplate.Fits(options) ? await SeededTemplate.GetAsync() : null;
        return template is null ? await base.StartServerAsync(options) : await AppServer.StartAsync(options, template.CopyTo);
    }

    protected override async Task SeedAsync(AppServer app)
    {
        if (template is null)
        {
            ShopRun = await SeedExamplesAsync(app);
            return;
        }
        var runId = template.ShopRunId;
        ShopRun = await app.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().FirstAsync(r => r.Id == runId));
    }

    /// <summary>Creates the Reader and the projects <c>shop</c> and <c>legacy</c>, indexes both and returns the run of <c>shop</c>.</summary>
    internal static async Task<IndexRun> SeedExamplesAsync(AppServer app)
    {
        await app.CreateUserAsync(ReaderUser, ReaderPassword, Roles.Reader);
        var shop = app.CopyExample("shop-system");
        var legacy = app.CopyExample("legacy-docs");
        await app.CreateProjectAsync(ShopProject, "Shop system", ("code", shop, SourceKind.Mixed));
        await app.CreateProjectAsync(LegacyProject, "Legacy docs", ("docs", legacy, SourceKind.Documentation));
        var shopRun = await app.IndexAndWaitAsync(ShopProject);
        Assert.Equal(IndexRunStatus.Succeeded, shopRun.Status);
        var legacyRun = await app.IndexAndWaitAsync(LegacyProject);
        Assert.Equal(IndexRunStatus.Succeeded, legacyRun.Status);
        return shopRun;
    }

    /// <summary>First search hit (document id and line) for a keyword query.</summary>
    public Task<SearchResultItem> FirstHitAsync(string query, string? project = null) => Server.WithScopeAsync(async sp =>
    {
        var response = await sp.GetRequiredService<SearchService>().SearchAsync(AppServer.AdminScope, new SearchRequest
        {
            Query = query, Mode = SearchModes.Keyword, Projects = project is null ? null : [project],
        }, CancellationToken.None);
        return response.Results.First();
    });

    /// <summary>Entities matching a name exactly.</summary>
    public Task<IReadOnlyList<EntitySummary>> FindEntitiesAsync(string name, string? kind = null) => Server.WithScopeAsync(async sp =>
    {
        var (items, _) = await sp.GetRequiredService<GraphService>().FindEntitiesAsync(AppServer.AdminScope, new EntitySearchRequest
        {
            Name = name, Exact = true, Kinds = kind is null ? null : [kind],
        }, CancellationToken.None);
        return items;
    });
}
