using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// A server with the indexed example corpora: project <c>shop</c> (examples/shop-system: SQL, C#, Dart, Markdown) and
/// project <c>legacy</c> (examples/legacy-docs), plus a Reader without project grants.
/// </summary>
public class SeededServerFixture : ServerFixture
{
    public const string ReaderUser = "reader";
    public const string ReaderPassword = "Reader-Password-123";
    public const string ShopProject = "shop";
    public const string LegacyProject = "legacy";

    public IndexRun ShopRun { get; private set; } = default!;

    protected override async Task SeedAsync(AppServer app)
    {
        await app.CreateUserAsync(ReaderUser, ReaderPassword, Roles.Reader);
        var shop = app.CopyExample("shop-system");
        var legacy = app.CopyExample("legacy-docs");
        await app.CreateProjectAsync(ShopProject, "Shop system", ("code", shop, SourceKind.Mixed));
        await app.CreateProjectAsync(LegacyProject, "Legacy docs", ("docs", legacy, SourceKind.Documentation));
        ShopRun = await app.IndexAndWaitAsync(ShopProject);
        Assert.Equal(IndexRunStatus.Succeeded, ShopRun.Status);
        var legacyRun = await app.IndexAndWaitAsync(LegacyProject);
        Assert.Equal(IndexRunStatus.Succeeded, legacyRun.Status);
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
