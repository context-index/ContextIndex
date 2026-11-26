using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Claims;
using AngleSharp.Dom;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.QuickSearch;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The global search of the top bar (<see cref="GlobalSearch"/>): the ARIA combobox and listbox pattern (expanded state, active
/// descendant, grouped options, live result count) and the keyboard model (arrow keys, Enter, Tab between groups, Escape), the
/// typeahead cancelling the previous query, the full search page for Enter without a selection, settings that open with their field
/// focused, recent searches, and no administrator pages for readers.
/// </summary>
public sealed class GlobalSearchUiTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TestHost.Wait;
    private readonly BunitContext context = TestHost.Create();
    private readonly FakeSource source = new();
    private readonly InteractiveOperationLimiter limiter = new(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4));
    private AccessScope scope = AccessScope.LocalAdministrator("ui");

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver(Func<AccessScope> scope) : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(scope());
    }

    /// <summary>Canned database groups; the code group can be held until the query is cancelled.</summary>
    private sealed class FakeSource : IQuickSearchSource
    {
        private readonly object signal = new();

        public ConcurrentQueue<(string Query, string[] Groups, CancellationToken Token)> Calls { get; } = new();
        public volatile bool HoldCode;

        /// <summary>
        /// The first call that matches, waiting until it is made. The queries run on the thread pool, and a call that renders nothing (a held
        /// code group) does not make a bUnit wait check again: a bUnit wait for it checked once, before the call, and then waited for a render
        /// that never came.
        /// </summary>
        public (string Query, string[] Groups, CancellationToken Token) WaitForCall(Func<(string Query, string[] Groups, CancellationToken Token), bool> match)
        {
            var deadline = DateTime.UtcNow + Wait;
            lock (signal)
            {
                while (true)
                {
                    foreach (var call in Calls)
                        if (match(call)) return call;
                    var left = deadline - DateTime.UtcNow;
                    if (left <= TimeSpan.Zero || !Monitor.Wait(signal, left))
                        Assert.Fail($"No matching search call within {Wait}; calls: {string.Join(", ", Calls.Select(c => $"'{c.Query}' [{string.Join(",", c.Groups)}]"))}");
                }
            }
        }

        public async Task<IReadOnlyList<QuickSearchGroupResult>> SearchAsync(AccessScope scope, string? query, IReadOnlyCollection<string> groups, int limit,
            CancellationToken cancellationToken)
        {
            lock (signal)
            {
                Calls.Enqueue((query ?? "", groups.ToArray(), cancellationToken));
                Monitor.PulseAll(signal);
            }
            if (HoldCode && groups.Contains(QuickSearchGroups.Code)) await Task.Delay(Timeout.Infinite, cancellationToken);
            return groups.Where(g => QuickSearchService.MayView(scope, g)).Select(g => Matching(Result(g, limit), query ?? "")).ToList();
        }

        /// <summary>Only the canned items whose title or subtitle contains a query word.</summary>
        private static QuickSearchGroupResult Matching(QuickSearchGroupResult result, string query)
        {
            var items = result.Items.Where(i => QuickMatch.Ranges(i.Title + " " + i.Subtitle, query).Count > 0).ToList();
            return result with { Items = items, HasMore = result.HasMore && items.Count > 0 };
        }

        private static QuickSearchGroupResult Result(string group, int limit) => group switch
        {
            QuickSearchGroups.Projects => new()
            {
                Group = group,
                Items = [new QuickSearchItem { Id = "project:shop", Group = group, Title = "Shop system", Detail = "shop", Icon = Icons.Folder, Href = "/projects/shop" }],
            },
            QuickSearchGroups.Code => new()
            {
                Group = group, HasMore = limit < QuickSearchService.MaxLimit,
                Items = Enumerable.Range(1, limit < QuickSearchService.MaxLimit ? 2 : 6).Select(i => new QuickSearchItem
                {
                    Id = "doc:" + i, Group = group, Title = $"OrderService{i}.cs", Subtitle = "Shop system", Detail = $"code/OrderService{i}.cs:12",
                    Snippet = "public class OrderService", Icon = Icons.Brackets, Href = $"/documents/{i}?line=12",
                }).ToList(),
            },
            QuickSearchGroups.Entities => new()
            {
                Group = group,
                Items = [new QuickSearchItem { Id = "entity:type:shop.orderservice", Group = group, Title = "OrderService", Badge = "class", Icon = Icons.Brackets, Href = "/explore/entity?key=type%3Ashop.orderservice" }],
            },
            _ => new() { Group = group },
        };
    }

    public GlobalSearchUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddLogging();
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver(() => scope)));
        context.Services.AddSingleton(limiter);
        context.Services.AddSingleton(new ContextIndexOptions());
        context.Services.AddSingleton<QuickSearchCatalog>();
        context.Services.AddSingleton<IQuickSearchSource>(source);
        context.Renderer.SetRendererInfo(new RendererInfo("Server", isInteractive: true));
    }

    public async ValueTask DisposeAsync()
    {
        await context.DisposeAsync();
        limiter.Dispose();
    }

    private IRenderedComponent<GlobalSearch> Render() => context.Render<GlobalSearch>(p => p.Add(c => c.DebounceMs, 0));

    private static IElement Input(IRenderedComponent<GlobalSearch> cut) => One(cut, "input[role=combobox]");

    private static IReadOnlyList<IElement> Options(IRenderedComponent<GlobalSearch> cut) => All(cut, "[role=option]");

    private static IElement? Active(IRenderedComponent<GlobalSearch> cut) => Options(cut).SingleOrDefault(o => o.GetAttribute("aria-selected") == "true");

    /// <summary>Presses a key in the field; on the renderer's dispatcher, so that no render replaces the handler in between.</summary>
    private static void Key(IRenderedComponent<GlobalSearch> cut, string key, bool shift = false) =>
        cut.InvokeAsync(() => Input(cut).KeyDown(new KeyboardEventArgs { Key = key, ShiftKey = shift })).Wait(Wait);

    private static void Type(IRenderedComponent<GlobalSearch> cut, string text)
    {
        Input(cut).Input(text);
        // Results of the database groups have arrived (the fake answers at once).
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=gs-searching]")), Wait);
    }

    [Fact]
    public void The_field_is_a_combobox_whose_listbox_opens_on_focus()
    {
        var cut = Render();
        var input = Input(cut);
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        // The listbox exists only while expanded; so does the reference to it.
        Assert.Null(input.GetAttribute("aria-controls"));
        Assert.Equal("list", input.GetAttribute("aria-autocomplete"));
        Assert.Equal("Search everything", input.GetAttribute("aria-label"));
        Assert.Null(input.GetAttribute("aria-activedescendant"));
        Assert.Empty(cut.FindAll("[role=listbox]"));

        input.Focus();
        cut.WaitForAssertion(() => Assert.Equal("true", Input(cut).GetAttribute("aria-expanded")), Wait);
        Assert.Equal("ci-gs-list", Input(cut).GetAttribute("aria-controls"));
        var listbox = One(cut, "#ci-gs-list");
        Assert.Equal("listbox", listbox.GetAttribute("role"));
        // Nothing typed and nothing recent yet: a hint instead of options.
        Assert.Single(cut.Nodes.QuerySelectorAll("[data-testid=gs-empty]"));
    }

    [Fact]
    public void Results_are_grouped_by_type_with_labelled_groups_and_show_all()
    {
        var cut = Render();
        Input(cut).Focus();
        Type(cut, "order");
        var groups = All(cut, "[role=listbox] > [role=group]");
        Assert.Contains(groups, g => g.GetAttribute("data-group") == QuickSearchGroups.Code);
        foreach (var group in groups.Where(g => g.GetAttribute("data-group") != "see-all" && g.GetAttribute("aria-labelledby") is not null))
        {
            var label = One(cut, "#" + group.GetAttribute("aria-labelledby"));
            Assert.False(string.IsNullOrWhiteSpace(label.TextContent));
        }
        var code = groups.Single(g => g.GetAttribute("data-group") == QuickSearchGroups.Code);
        Assert.Equal("Code and docs", One(cut, "#" + code.GetAttribute("aria-labelledby")).TextContent.Trim());
        Assert.Contains(code.QuerySelectorAll("[role=option]"), o => o.TextContent.Contains("Show all in Code and docs", StringComparison.Ordinal));
        // The match is highlighted.
        Assert.Contains(code.QuerySelectorAll("mark"), m => m.TextContent == "Order");
        // The last option opens the search page with the query.
        Assert.Contains("See all results for “order”", Options(cut)[^1].TextContent, StringComparison.Ordinal);
        cut.WaitForAssertion(() => Assert.Matches("^\\d+ results$", One(cut, "[data-testid=gs-status]").TextContent.Trim()), Wait);
    }

    [Fact]
    public void Arrow_keys_move_the_active_option_and_enter_opens_it()
    {
        var cut = Render();
        Input(cut).Focus();
        Type(cut, "shop");
        Assert.Null(Active(cut));

        Key(cut, "ArrowDown");
        var first = Active(cut)!;
        Assert.Equal(Options(cut)[0].Id, first.Id);
        Assert.Equal(first.Id, Input(cut).GetAttribute("aria-activedescendant"));
        Key(cut, "ArrowDown");
        Assert.Equal(Options(cut)[1].Id, Active(cut)!.Id);
        Key(cut, "ArrowUp");
        Assert.Equal(Options(cut)[0].Id, Active(cut)!.Id);
        // Up from the first option wraps to the last.
        Key(cut, "ArrowUp");
        Assert.Equal(Options(cut)[^1].Id, Active(cut)!.Id);
        Key(cut, "ArrowDown");

        var navigation = context.Services.GetRequiredService<NavigationManager>();
        Assert.Contains("Shop system", Active(cut)!.TextContent, StringComparison.Ordinal);
        Key(cut, "Enter");
        cut.WaitForAssertion(() => Assert.Equal("false", Input(cut).GetAttribute("aria-expanded")), Wait);
        Assert.Equal("http://localhost/projects/shop", navigation.Uri);
        // The field is emptied for the next search.
        Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.palette.setValue" && Equals(i.Arguments[1], ""));
    }

    [Fact]
    public void Tab_moves_between_groups_and_escape_closes()
    {
        var cut = Render();
        Input(cut).Focus();
        Type(cut, "order");
        Assert.Equal("true", One(cut, "[data-ci-gs]").GetAttribute("data-groups"));
        Key(cut, "Tab");
        var firstGroup = Active(cut)!.Closest("[role=group]")!.GetAttribute("data-group");
        Key(cut, "Tab");
        var secondGroup = Active(cut)!.Closest("[role=group]")!.GetAttribute("data-group");
        Assert.NotEqual(firstGroup, secondGroup);
        // The first option of the group is active.
        Assert.Equal(Active(cut)!.Id, Active(cut)!.Closest("[role=group]")!.QuerySelector("[role=option]")!.Id);
        Key(cut, "Tab", shift: true);
        Assert.Equal(firstGroup, Active(cut)!.Closest("[role=group]")!.GetAttribute("data-group"));

        Key(cut, "Escape");
        cut.WaitForAssertion(() => Assert.Equal("false", Input(cut).GetAttribute("aria-expanded")), Wait);
        Assert.Null(Input(cut).GetAttribute("aria-activedescendant"));
        Assert.Empty(cut.FindAll("[role=listbox]"));
    }

    [Fact]
    public void Show_all_lists_one_group_on_its_own_and_escape_returns_to_all_groups()
    {
        var cut = Render();
        Input(cut).Focus();
        Type(cut, "order");
        cut.InvokeAsync(() => Options(cut).Single(o => o.TextContent.Contains("Show all in Code and docs", StringComparison.Ordinal)).Click());
        cut.WaitForAssertion(() => Assert.Equal(6, All(cut, "[data-group=code] [role=option][data-kind=item]").Count), Wait);
        Assert.Equal([QuickSearchGroups.Code], All(cut, "[role=listbox] > [role=group][data-group]").Select(g => g.GetAttribute("data-group")).Where(g => g != "see-all"));
        Assert.Contains(source.Calls, c => c.Groups.SequenceEqual([QuickSearchGroups.Code]));

        Key(cut, "Escape");
        cut.WaitForAssertion(() => Assert.True(All(cut, "[role=listbox] > [role=group]").Count > 2), Wait);
        Assert.Equal("true", Input(cut).GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Enter_without_a_selection_opens_the_search_page_with_the_query()
    {
        var cut = Render();
        Input(cut).Focus();
        Type(cut, "zebra stripes");
        Key(cut, "Enter");
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        cut.WaitForAssertion(() => Assert.Equal("http://localhost/search?q=zebra%20stripes", navigation.Uri), Wait);
        Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.palette.remember" && Equals(i.Arguments[1], "zebra stripes"));
    }

    [Fact]
    public void Each_keystroke_cancels_the_previous_query()
    {
        source.HoldCode = true;
        var cut = Render();
        Input(cut).Focus();
        Input(cut).Input("o");
        var first = source.WaitForCall(c => c.Query == "o" && c.Groups.Contains(QuickSearchGroups.Code));
        Assert.False(first.Token.IsCancellationRequested);

        Input(cut).Input("or");
        cut.WaitForAssertion(() => Assert.True(first.Token.IsCancellationRequested), Wait);
        source.WaitForCall(c => c.Query == "or" && c.Groups.Contains(QuickSearchGroups.Code));
        // Every query of "o" was cancelled; the fast groups of "or" are shown while its code group is still running.
        Assert.All(source.Calls.Where(c => c.Query == "o"), c => Assert.True(c.Token.IsCancellationRequested));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-group=entities] [role=option]")), Wait);
        Assert.NotEmpty(cut.FindAll("[data-testid=gs-searching]"));
    }

    [Fact]
    public void A_setting_opens_its_page_and_focuses_its_field()
    {
        var cut = Render();
        Input(cut).Focus();
        Type(cut, "indexing cpu limit");
        var setting = Options(cut)[0];
        Assert.Contains("Indexing CPU limit", setting.TextContent, StringComparison.Ordinal);
        Key(cut, "ArrowDown");
        Key(cut, "Enter");
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        cut.WaitForAssertion(() => Assert.Equal("http://localhost/admin/settings", navigation.Uri), Wait);
        Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.palette.focusWhenReady" && Equals(i.Arguments[0], "indexing-max-cpu"));
        Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.palette.remember");
    }

    [Fact]
    public void Api_docs_is_found_under_developers_and_opens_with_a_full_page_load()
    {
        var cut = Render();
        Input(cut).Focus();
        Type(cut, "api docs");
        var index = Options(cut).ToList().FindIndex(o => o.TextContent.Contains("API docs", StringComparison.Ordinal));
        Assert.True(index >= 0, "API docs is not offered.");
        Assert.Contains("Developers", Options(cut)[index].TextContent, StringComparison.Ordinal);
        for (var i = 0; i <= index; i++) Key(cut, "ArrowDown");
        Key(cut, "Enter");
        var navigation = context.Services.GetRequiredService<Bunit.TestDoubles.BunitNavigationManager>();
        // The API reference is not a page of the Blazor router: the browser loads it.
        cut.WaitForAssertion(() => Assert.Equal("http://localhost/api/docs", navigation.Uri), Wait);
        Assert.True(navigation.History.First().Options.ForceLoad);
    }

    [Fact]
    public void Readers_get_no_administrator_pages_settings_or_groups()
    {
        scope = new AccessScope { IsAuthenticated = true, UserId = "reader-1", DisplayName = "reader", ReadableProjects = new HashSet<string> { "shop" } };
        var cut = Render();
        Input(cut).Focus();
        foreach (var query in new[] { "cpu limit", "audit", "users", "settings" })
        {
            Type(cut, query);
            Assert.DoesNotContain(All(cut, "[role=listbox] > [role=group]"), g => QuickSearchGroups.AdministratorOnly.Contains(g.GetAttribute("data-group") ?? ""));
            Assert.DoesNotContain(Options(cut), o => o.TextContent.Contains("Indexing CPU limit", StringComparison.Ordinal)
                                                     || o.TextContent.Contains("Security audit", StringComparison.Ordinal)
                                                     || o.TextContent.Contains("Users & Access", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Recent_searches_and_items_appear_when_the_field_is_empty()
    {
        context.JSInterop.Setup<GlobalSearch.RecentState?>("ci.palette.recent", _ => true).SetResult(new GlobalSearch.RecentState
        {
            Searches = ["orders"],
            Items = [new GlobalSearch.RecentItem("project:shop", QuickSearchGroups.Projects, "Shop system", null, "/projects/shop", null, Icons.Folder)],
        });
        var cut = Render();
        Input(cut).Focus();
        cut.WaitForAssertion(() => Assert.Equal(2, Options(cut).Count), Wait);
        Assert.Equal("Recent searches", One(cut, "#gs-h-recent-searches").TextContent);
        Assert.Equal("Recently opened", One(cut, "#gs-h-recent-items").TextContent);

        // A recent search runs again.
        cut.InvokeAsync(() => Options(cut)[0].Click());
        cut.WaitForAssertion(() => Assert.Contains(source.Calls, c => c.Query == "orders"), Wait);
        Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.palette.setValue" && Equals(i.Arguments[1], "orders"));
    }

    [Fact]
    public void No_results_show_a_helpful_state()
    {
        var cut = Render();
        Input(cut).Focus();
        Type(cut, "qqqqzzzz");
        Assert.Contains("No results for “qqqqzzzz”", One(cut, "[data-testid=gs-no-results]").TextContent, StringComparison.Ordinal);
        cut.WaitForAssertion(() => Assert.Equal("No results for “qqqqzzzz”", One(cut, "[data-testid=gs-status]").TextContent.Trim()), Wait);
        // The search page is still offered.
        Assert.Single(Options(cut));
    }
}
