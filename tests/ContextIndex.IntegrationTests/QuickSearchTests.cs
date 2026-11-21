using System.Diagnostics;
using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Identity;
using ContextIndex.Web.QuickSearch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// The global search of the top bar (<see cref="QuickSearchService"/>, <see cref="QuickSearchCatalog"/>): every group is authorized like its
/// page. A reader sees only granted projects and their code and symbols, only their own conversations and API keys (names, never secrets),
/// and no administrator groups; results are capped per group, cancellation stops the query, and the ranking puts exact names first.
/// </summary>
public sealed class QuickSearchTests(QuickSearchTests.Fixture fixture) : IClassFixture<QuickSearchTests.Fixture>
{
    private static readonly IReadOnlyList<string> AllGroups = QuickSearchGroups.All;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string AdminId { get; private set; } = "";
        public string ReaderId { get; private set; } = "";
        public string OtherReaderId { get; private set; } = "";

        public async ValueTask InitializeAsync()
        {
            AdminId = await EnsureAdminAsync();
            var alphaFiles = new Dictionary<string, string>
            {
                ["guide.md"] = "# Alpha guide\n\nThe zanzibarword feature stores orders in AlphaOrders.\n",
                ["src/ZanzibarOrderService.cs"] = "namespace Alpha;\n\npublic class ZanzibarOrderService\n{\n    public void PlaceZanzibarOrder() { }\n}\n",
                ["schema.sql"] = "CREATE TABLE dbo.AlphaOrders (Id int NOT NULL PRIMARY KEY, Total decimal(10,2));\n",
            };
            for (var i = 1; i <= 8; i++) alphaFiles[$"notes/note-{i}.md"] = $"# Note {i}\n\nThe manyhitsword appears in note {i}.\n";
            await CreateIndexedProjectAsync("alpha", alphaFiles);
            await CreateIndexedProjectAsync("beta", new Dictionary<string, string>
            {
                ["secret.md"] = "# Beta secrets\n\nThe quixoticword payroll process reads BetaSalaries; zanzibarword is mentioned here too.\n",
                ["src/QuixoticPayroll.cs"] = "namespace Beta;\n\npublic class QuixoticPayroll\n{\n    public void PayZanzibar() { }\n}\n",
            });
            ReaderId = await CreateUserAsync("reader", Roles.Reader);
            OtherReaderId = await CreateUserAsync("other", Roles.Reader);
            await GrantAsync("alpha", PrincipalType.User, ReaderId, AccessLevel.Read);
            await GrantAsync("alpha", PrincipalType.User, OtherReaderId, AccessLevel.Read);

            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            AddConversation(db, ReaderId, "Zanzibar planning", "How does the release train work?");
            AddConversation(db, ReaderId, "Unrelated title", "Where is the zanzibarword feature configured?");
            AddConversation(db, OtherReaderId, "Zanzibar secrets of the other reader", "zanzibarword private question");
            await db.SaveChangesAsync();
            var keys = scope.ServiceProvider.GetRequiredService<ApiKeyService>();
            await keys.CreateAsync(await ScopeOfAsync(ReaderId), "reader zanzibar key", null, null, null, CancellationToken.None);
            await keys.CreateAsync(await ScopeOfAsync(AdminId), "admin zanzibar key", null, null, null, CancellationToken.None);
        }

        private static void AddConversation(ContextIndexDbContext db, string userId, string title, string question)
        {
            var conversation = new ChatConversation { UserId = userId, Title = title };
            conversation.Messages.Add(new ChatMessage { Role = ChatRoles.User, Content = question });
            conversation.Messages.Add(new ChatMessage { Role = ChatRoles.Assistant, Content = "The answer mentions answeronlyword." });
            db.ChatConversations.Add(conversation);
        }

        public async Task<AccessScope> ScopeOfAsync(string userId)
        {
            using var scope = Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IAccessScopeResolver>().ResolveAsync(
                new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test")), CancellationToken.None);
        }

        public async Task<IReadOnlyList<QuickSearchGroupResult>> SearchAsync(string userId, string query, IReadOnlyCollection<string>? groups = null, int limit = 5,
            CancellationToken cancellationToken = default)
        {
            var caller = await ScopeOfAsync(userId);
            using var scope = Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<QuickSearchService>().SearchAsync(caller, query, groups ?? AllGroups, limit, cancellationToken);
        }
    }

    private static QuickSearchGroupResult? Group(IReadOnlyList<QuickSearchGroupResult> results, string group) => results.FirstOrDefault(r => r.Group == group);

    private static IReadOnlyList<QuickSearchItem> Items(IReadOnlyList<QuickSearchGroupResult> results, string group) => Group(results, group)?.Items ?? [];

    [Fact]
    public async Task A_reader_finds_code_symbols_and_projects_only_in_granted_projects()
    {
        var results = await fixture.SearchAsync(fixture.ReaderId, "zanzibarword");
        var code = Items(results, QuickSearchGroups.Code);
        Assert.NotEmpty(code);
        Assert.All(code, i => Assert.Equal("alpha", i.Subtitle));
        Assert.All(code, i => Assert.StartsWith("/documents/", i.Href, StringComparison.Ordinal));
        Assert.Contains(code, i => i.Detail!.StartsWith("src/guide.md:", StringComparison.Ordinal) && i.Snippet!.Contains("zanzibarword", StringComparison.Ordinal));

        var symbols = Items(await fixture.SearchAsync(fixture.ReaderId, "Zanzibar", [QuickSearchGroups.Entities]), QuickSearchGroups.Entities);
        Assert.Contains(symbols, i => i.Title == "ZanzibarOrderService" && i.Badge == "class");
        Assert.DoesNotContain(symbols, i => i.Title.Contains("Pay", StringComparison.Ordinal) && i.Title.Contains("Zanzibar", StringComparison.Ordinal) && i.Subtitle!.Contains("beta", StringComparison.Ordinal));

        // Nothing of the unreadable project leaks: no code hit, no symbol, no project, no name anywhere in the results.
        var beta = await fixture.SearchAsync(fixture.ReaderId, "quixoticword");
        Assert.Empty(Items(beta, QuickSearchGroups.Code));
        var serialized = JsonSerializer.Serialize(await fixture.SearchAsync(fixture.ReaderId, "beta"))
                         + JsonSerializer.Serialize(await fixture.SearchAsync(fixture.ReaderId, "QuixoticPayroll"))
                         + JsonSerializer.Serialize(beta);
        Assert.DoesNotContain("beta", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Quixotic", serialized, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(["alpha"], Items(await fixture.SearchAsync(fixture.ReaderId, "alpha", [QuickSearchGroups.Projects]), QuickSearchGroups.Projects).Select(i => i.Detail));

        // The administrator reads every project.
        var admin = Items(await fixture.SearchAsync(fixture.AdminId, "quixoticword", [QuickSearchGroups.Code]), QuickSearchGroups.Code);
        Assert.Contains(admin, i => i.Subtitle == "beta");
    }

    [Fact]
    public async Task A_reader_gets_no_administrator_groups_pages_or_settings()
    {
        foreach (var query in new[] { "reader", "zanzibar", "admin", "audit", "plugin", "model", "settings", "cpu limit" })
        {
            var results = await fixture.SearchAsync(fixture.ReaderId, query);
            Assert.DoesNotContain(results, r => QuickSearchGroups.AdministratorOnly.Contains(r.Group));
            Assert.DoesNotContain(Items(results, QuickSearchGroups.Pages), i => i.Href is "/admin/settings" or "/admin/users" or "/admin/audit" or "/admin/monitoring");
            Assert.DoesNotContain(Items(results, QuickSearchGroups.Actions), i => i.Href is "/projects/new" or "/admin/settings");
        }
        Assert.False(QuickSearchService.MayView(await fixture.ScopeOfAsync(fixture.ReaderId), QuickSearchGroups.Users));

        // The administrator gets them.
        var users = Items(await fixture.SearchAsync(fixture.AdminId, "reader", [QuickSearchGroups.Users]), QuickSearchGroups.Users);
        Assert.Contains(users, u => u.Detail == "reader" && u.Subtitle == "Reader");
        var audit = await fixture.SearchAsync(fixture.AdminId, "api", [QuickSearchGroups.Audit]);
        Assert.NotNull(Group(audit, QuickSearchGroups.Audit));
        Assert.False(Group(audit, QuickSearchGroups.Audit)!.Failed);
        Assert.NotNull(Group(await fixture.SearchAsync(fixture.AdminId, "x", [QuickSearchGroups.Plugins, QuickSearchGroups.Models]), QuickSearchGroups.Plugins));
    }

    [Fact]
    public async Task Conversations_are_found_by_title_and_question_and_only_for_their_owner()
    {
        var mine = Items(await fixture.SearchAsync(fixture.ReaderId, "zanzibar", [QuickSearchGroups.Conversations]), QuickSearchGroups.Conversations);
        Assert.Equal(["Zanzibar planning", "Unrelated title"], mine.Select(i => i.Title));
        Assert.Contains("zanzibarword", mine[1].Subtitle, StringComparison.Ordinal);
        Assert.All(mine, i => Assert.StartsWith("/chat/", i.Href, StringComparison.Ordinal));
        Assert.DoesNotContain(mine, i => i.Title.Contains("other reader", StringComparison.Ordinal));

        // Answers are not searched (an answer may be based on projects its owner can no longer read).
        Assert.Empty(Items(await fixture.SearchAsync(fixture.ReaderId, "answeronlyword", [QuickSearchGroups.Conversations]), QuickSearchGroups.Conversations));
        // Administrators do not see other users' conversations either.
        Assert.Empty(Items(await fixture.SearchAsync(fixture.AdminId, "zanzibar", [QuickSearchGroups.Conversations]), QuickSearchGroups.Conversations));
    }

    [Fact]
    public async Task Api_keys_are_listed_by_name_only_and_readers_see_only_their_own()
    {
        var mine = Items(await fixture.SearchAsync(fixture.ReaderId, "zanzibar", [QuickSearchGroups.ApiKeys]), QuickSearchGroups.ApiKeys);
        Assert.Equal(["reader zanzibar key"], mine.Select(i => i.Title));
        using (var scope = fixture.Services.CreateScope())
        {
            var hashes = await scope.ServiceProvider.GetRequiredService<IIdentityDb>().ApiKeys.Select(k => k.Hash).ToListAsync();
            var text = JsonSerializer.Serialize(mine);
            Assert.All(hashes, h => Assert.DoesNotContain(h, text, StringComparison.Ordinal));
        }
        var all = Items(await fixture.SearchAsync(fixture.AdminId, "zanzibar", [QuickSearchGroups.ApiKeys]), QuickSearchGroups.ApiKeys);
        Assert.Equal(2, all.Count);
    }

    [Fact]
    public async Task Results_are_capped_per_group_and_report_more()
    {
        var results = await fixture.SearchAsync(fixture.ReaderId, "manyhitsword", [QuickSearchGroups.Code], limit: 3);
        var code = Group(results, QuickSearchGroups.Code)!;
        Assert.Equal(3, code.Items.Count);
        Assert.True(code.HasMore);
        var expanded = Group(await fixture.SearchAsync(fixture.ReaderId, "manyhitsword", [QuickSearchGroups.Code], limit: QuickSearchService.MaxLimit), QuickSearchGroups.Code)!;
        Assert.Equal(8, expanded.Items.Count);
        Assert.False(expanded.HasMore);
        // Limits are clamped.
        var clamped = Group(await fixture.SearchAsync(fixture.ReaderId, "manyhitsword", [QuickSearchGroups.Code], limit: 10_000), QuickSearchGroups.Code)!;
        Assert.True(clamped.Items.Count <= QuickSearchService.MaxLimit);
        Assert.Empty(await fixture.SearchAsync(fixture.ReaderId, "   "));
    }

    [Fact]
    public async Task A_cancelled_query_stops_at_once()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var stopwatch = Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.SearchAsync(fixture.ReaderId, "zanzibarword", cancellationToken: cancelled.Token));
        Assert.True(stopwatch.ElapsedMilliseconds < 2000, $"{stopwatch.ElapsedMilliseconds} ms");

        // Cancelled while the knowledge groups run.
        using var soon = new CancellationTokenSource(TimeSpan.FromMilliseconds(1));
        try
        {
            await fixture.SearchAsync(fixture.ReaderId, "zanzibarword", [QuickSearchGroups.Code, QuickSearchGroups.Entities], cancellationToken: soon.Token);
        }
        catch (OperationCanceledException)
        {
            // Expected unless the query finished within the millisecond.
        }
    }

    [Fact]
    public async Task Settings_match_their_label_in_the_ui_language_and_in_english_and_open_their_field()
    {
        var results = await fixture.SearchAsync(fixture.AdminId, "cpu limit", [QuickSearchGroups.Pages]);
        var first = Items(results, QuickSearchGroups.Pages)[0];
        Assert.Equal("Indexing CPU limit", first.Title);
        Assert.Equal("/admin/settings", first.Href);
        Assert.Equal("indexing-max-cpu", first.FocusId);

        var culture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
            var german = Items(await fixture.SearchAsync(fixture.AdminId, "cpu limit", [QuickSearchGroups.Pages]), QuickSearchGroups.Pages);
            Assert.Equal("indexing-max-cpu", german[0].FocusId);
            Assert.Equal("CPU-Limit für die Indexierung", german[0].Title);
            var byGerman = Items(await fixture.SearchAsync(fixture.AdminId, "indexierung cpu", [QuickSearchGroups.Pages]), QuickSearchGroups.Pages);
            Assert.Equal("indexing-max-cpu", byGerman[0].FocusId);
            // Pages by their English name in the German UI.
            Assert.Contains(Items(await fixture.SearchAsync(fixture.AdminId, "audit", [QuickSearchGroups.Pages]), QuickSearchGroups.Pages), i => i.Href == "/admin/audit");
        }
        finally
        {
            CultureInfo.CurrentUICulture = culture;
        }

        // Every user can open their own profile fields; administrator settings are not offered to readers.
        var password = Items(await fixture.SearchAsync(fixture.ReaderId, "password", [QuickSearchGroups.Pages]), QuickSearchGroups.Pages);
        Assert.Contains(password, i => i.FocusId == "pwd-current-password");
        Assert.Empty(Items(await fixture.SearchAsync(fixture.ReaderId, "cpu limit", [QuickSearchGroups.Pages]), QuickSearchGroups.Pages));
    }

    [Fact]
    public async Task Index_actions_are_offered_for_projects_the_caller_manages()
    {
        var admin = Items(await fixture.SearchAsync(fixture.AdminId, "index alpha", [QuickSearchGroups.Actions]), QuickSearchGroups.Actions);
        Assert.Contains(admin, i => i.Command == "index:alpha");
        Assert.DoesNotContain(admin, i => i.Command == "index:beta");
        Assert.DoesNotContain(Items(await fixture.SearchAsync(fixture.ReaderId, "index alpha", [QuickSearchGroups.Actions]), QuickSearchGroups.Actions),
            i => i.Command is not null);
        // Without the verb a project name alone does not offer the action.
        Assert.DoesNotContain(Items(await fixture.SearchAsync(fixture.AdminId, "alpha", [QuickSearchGroups.Actions]), QuickSearchGroups.Actions), i => i.Command is not null);
    }

    [Fact]
    public async Task Exact_names_rank_before_prefixes_and_word_matches()
    {
        var pages = Items(await fixture.SearchAsync(fixture.AdminId, "search", [QuickSearchGroups.Pages]), QuickSearchGroups.Pages);
        Assert.Equal("/search", pages[0].Href);
        var projects = Items(await fixture.SearchAsync(fixture.AdminId, "alp", [QuickSearchGroups.Projects]), QuickSearchGroups.Projects);
        Assert.Equal("alpha", projects[0].Detail);
        Assert.True(QuickMatch.Score("orders", ["Orders"]) > QuickMatch.Score("orders", ["Orders archive"]));
        Assert.True(QuickMatch.Score("orders", ["Orders archive"]) > QuickMatch.Score("orders", ["Archived orders"]));
        Assert.True(QuickMatch.Score("orders", ["Archived orders"]) > QuickMatch.Score("orders", ["Backorders"]));
        Assert.True(QuickMatch.Score("orders", ["Backorders"]) > QuickMatch.Score("orders", ["Archive"], ["about orders"]));
        Assert.Equal(0, QuickMatch.Score("orders xyz", ["Orders archive"]));
    }

    // Latency per group: QuickSearchPerformanceTests (non-parallel performance collection, larger corpus).
}
