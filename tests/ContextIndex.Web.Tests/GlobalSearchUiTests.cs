// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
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
    /// <summary>Holds the resolution of the caller's permissions until completed (a slow database).</summary>
    private TaskCompletionSource? resolving;

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver(Func<AccessScope> scope, Func<TaskCompletionSource?> hold) : IAccessScopeResolver
    {
        public async Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
        {
            if (hold() is { } held) await held.Task.WaitAsync(cancellationToken);
            return scope();
        }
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
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver(() => scope, () => resolving)));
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

    /// <summary>
    /// Raises an event on the renderer's dispatcher (so that no render replaces its handler between finding the element and
    /// dispatching) and waits until the handler has finished, its renders included. The handlers await their own work: opening resolves
    /// the permissions and the recent searches, typing (no debounce here) queries every group and applies it, "show all" and Escape
    /// query again, so the rendered state afterwards is final.
    /// </summary>
    /// <remarks>
    /// The tests used to raise the events without waiting (bUnit's <c>Input()</c>, <c>Focus()</c>, an unawaited <c>InvokeAsync</c>) and
    /// then wait for "no longer searching". That is also the state before the handler ran: when the dispatcher was busy (the opening
    /// still resolving the permissions on a loaded machine) the event was queued, the wait passed at once on the old markup, and the test
    /// went on without results, a different test each run.
    /// </remarks>
    private static Task DispatchAsync(IRenderedComponent<GlobalSearch> cut, Func<IElement, Task> raise) =>
        cut.InvokeAsync(() => raise(Input(cut))).WaitAsync(Wait, Xunit.TestContext.Current.CancellationToken);

    /// <summary>Focuses the field: the listbox opens once the caller's permissions (and recent searches) are loaded.</summary>
    private static Task FocusAsync(IRenderedComponent<GlobalSearch> cut) => DispatchAsync(cut, input => input.FocusAsync(new FocusEventArgs()));

    /// <summary>Presses a key in the field and waits for what it does (opening, querying again, navigating).</summary>
    private static Task KeyAsync(IRenderedComponent<GlobalSearch> cut, string key, bool shift = false) =>
        DispatchAsync(cut, input => input.KeyDownAsync(new KeyboardEventArgs { Key = key, ShiftKey = shift }));

    /// <summary>Types a query and waits until every group of it has been queried and shown (the fake answers at once).</summary>
    private static async Task TypeAsync(IRenderedComponent<GlobalSearch> cut, string text)
    {
        await DispatchAsync(cut, input => input.InputAsync(new ChangeEventArgs { Value = text }));
        Assert.Empty(cut.FindAll("[data-testid=gs-searching]"));
    }

    /// <summary>Clicks an option and waits for what it does.</summary>
    private static Task ClickAsync(IRenderedComponent<GlobalSearch> cut, Func<IRenderedComponent<GlobalSearch>, IElement> option) =>
        cut.InvokeAsync(() => option(cut).ClickAsync(new MouseEventArgs())).WaitAsync(Wait, Xunit.TestContext.Current.CancellationToken);

    [Fact]
    public async Task The_field_is_a_combobox_whose_listbox_opens_on_focus()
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

        await FocusAsync(cut);
        Assert.Equal("true", Input(cut).GetAttribute("aria-expanded"));
        Assert.Equal("ci-gs-list", Input(cut).GetAttribute("aria-controls"));
        var listbox = One(cut, "#ci-gs-list");
        Assert.Equal("listbox", listbox.GetAttribute("role"));
        // Nothing typed and nothing recent yet: a hint instead of options.
        Assert.Single(cut.Nodes.QuerySelectorAll("[data-testid=gs-empty]"));
    }

    [Fact]
    public async Task Results_are_grouped_by_type_with_labelled_groups_and_show_all()
    {
        var cut = Render();
        await FocusAsync(cut);
        await TypeAsync(cut, "order");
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
        Assert.Matches("^\\d+ results$", One(cut, "[data-testid=gs-status]").TextContent.Trim());
    }

    [Fact]
    public async Task Arrow_keys_move_the_active_option_and_enter_opens_it()
    {
        var cut = Render();
        await FocusAsync(cut);
        await TypeAsync(cut, "shop");
        Assert.Null(Active(cut));

        await KeyAsync(cut, "ArrowDown");
        var first = Active(cut)!;
        Assert.Equal(Options(cut)[0].Id, first.Id);
        Assert.Equal(first.Id, Input(cut).GetAttribute("aria-activedescendant"));
        await KeyAsync(cut, "ArrowDown");
        Assert.Equal(Options(cut)[1].Id, Active(cut)!.Id);
        await KeyAsync(cut, "ArrowUp");
        Assert.Equal(Options(cut)[0].Id, Active(cut)!.Id);
        // Up from the first option wraps to the last.
        await KeyAsync(cut, "ArrowUp");
        Assert.Equal(Options(cut)[^1].Id, Active(cut)!.Id);
        await KeyAsync(cut, "ArrowDown");

        var navigation = context.Services.GetRequiredService<NavigationManager>();
        Assert.Contains("Shop system", Active(cut)!.TextContent, StringComparison.Ordinal);
        await KeyAsync(cut, "Enter");
        Assert.Equal("false", Input(cut).GetAttribute("aria-expanded"));
        Assert.Equal("http://localhost/projects/shop", navigation.Uri);
        // The field is emptied for the next search.
        Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.palette.setValue" && Equals(i.Arguments[1], ""));
    }

    [Fact]
    public async Task Tab_moves_between_groups_and_escape_closes()
    {
        var cut = Render();
        await FocusAsync(cut);
        await TypeAsync(cut, "order");
        Assert.Equal("true", One(cut, "[data-ci-gs]").GetAttribute("data-groups"));
        await KeyAsync(cut, "Tab");
        var firstGroup = Active(cut)!.Closest("[role=group]")!.GetAttribute("data-group");
        await KeyAsync(cut, "Tab");
        var secondGroup = Active(cut)!.Closest("[role=group]")!.GetAttribute("data-group");
        Assert.NotEqual(firstGroup, secondGroup);
        // The first option of the group is active.
        Assert.Equal(Active(cut)!.Id, Active(cut)!.Closest("[role=group]")!.QuerySelector("[role=option]")!.Id);
        await KeyAsync(cut, "Tab", shift: true);
        Assert.Equal(firstGroup, Active(cut)!.Closest("[role=group]")!.GetAttribute("data-group"));

        await KeyAsync(cut, "Escape");
        Assert.Equal("false", Input(cut).GetAttribute("aria-expanded"));
        Assert.Null(Input(cut).GetAttribute("aria-activedescendant"));
        Assert.Empty(cut.FindAll("[role=listbox]"));
    }

    [Fact]
    public async Task Show_all_lists_one_group_on_its_own_and_escape_returns_to_all_groups()
    {
        var cut = Render();
        await FocusAsync(cut);
        await TypeAsync(cut, "order");
        await ClickAsync(cut, c => Options(c).Single(o => o.TextContent.Contains("Show all in Code and docs", StringComparison.Ordinal)));
        Assert.Equal(6, All(cut, "[data-group=code] [role=option][data-kind=item]").Count);
        Assert.Equal([QuickSearchGroups.Code], All(cut, "[role=listbox] > [role=group][data-group]").Select(g => g.GetAttribute("data-group")).Where(g => g != "see-all"));
        Assert.Contains(source.Calls, c => c.Groups.SequenceEqual([QuickSearchGroups.Code]));

        await KeyAsync(cut, "Escape");
        Assert.True(All(cut, "[role=listbox] > [role=group]").Count > 2);
        Assert.Equal("true", Input(cut).GetAttribute("aria-expanded"));
    }

    [Fact]
    public async Task Enter_without_a_selection_opens_the_search_page_with_the_query()
    {
        var cut = Render();
        await FocusAsync(cut);
        await TypeAsync(cut, "zebra stripes");
        await KeyAsync(cut, "Enter");
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        Assert.Equal("http://localhost/search?q=zebra%20stripes", navigation.Uri);
        Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.palette.remember" && Equals(i.Arguments[1], "zebra stripes"));
    }

    [Fact]
    public async Task Each_keystroke_cancels_the_previous_query()
    {
        source.HoldCode = true;
        var cut = Render();
        await FocusAsync(cut);
        // Not awaited: the held code group keeps the handler running until the next keystroke cancels it. The action returns once the
        // handler waits for its queries.
        await cut.InvokeAsync(() => { _ = Input(cut).InputAsync(new ChangeEventArgs { Value = "o" }); }).WaitAsync(Wait, Xunit.TestContext.Current.CancellationToken);
        var first = source.WaitForCall(c => c.Query == "o" && c.Groups.Contains(QuickSearchGroups.Code));
        Assert.False(first.Token.IsCancellationRequested);

        await cut.InvokeAsync(() => { _ = Input(cut).InputAsync(new ChangeEventArgs { Value = "or" }); }).WaitAsync(Wait, Xunit.TestContext.Current.CancellationToken);
        cut.WaitForAssertion(() => Assert.True(first.Token.IsCancellationRequested), Wait);
        source.WaitForCall(c => c.Query == "or" && c.Groups.Contains(QuickSearchGroups.Code));
        // Every query of "o" was cancelled; the fast groups of "or" are shown while its code group is still running.
        Assert.All(source.Calls.Where(c => c.Query == "o"), c => Assert.True(c.Token.IsCancellationRequested));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-group=entities] [role=option]")), Wait);
        Assert.NotEmpty(cut.FindAll("[data-testid=gs-searching]"));
    }

    [Fact]
    public async Task The_first_keystroke_shows_searching_while_the_permissions_are_resolved()
    {
        resolving = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cut = Render();
        // Typed before the field opened (no focus): the handler resolves the caller's permissions first, and the panel renders meanwhile.
        Task typing = Task.CompletedTask;
        await cut.InvokeAsync(() => { typing = Input(cut).InputAsync(new ChangeEventArgs { Value = "order" }); }).WaitAsync(Wait, Xunit.TestContext.Current.CancellationToken);
        Assert.False(typing.IsCompleted);
        Assert.Equal("true", Input(cut).GetAttribute("aria-expanded"));
        Assert.NotEmpty(cut.FindAll("[data-testid=gs-searching]"));
        // Not a premature "No results" before anything was searched.
        Assert.Empty(cut.FindAll("[data-testid=gs-no-results]"));
        Assert.Empty(source.Calls);

        resolving.SetResult();
        await typing.WaitAsync(Wait, Xunit.TestContext.Current.CancellationToken);
        Assert.Empty(cut.FindAll("[data-testid=gs-searching]"));
        Assert.NotEmpty(cut.FindAll("[data-group=code] [role=option][data-kind=item]"));
        Assert.All(source.Calls, c => Assert.Equal("order", c.Query));
    }

    [Fact]
    public async Task A_setting_opens_its_page_and_focuses_its_field()
    {
        var cut = Render();
        await FocusAsync(cut);
        await TypeAsync(cut, "indexing cpu limit");
        var setting = Options(cut)[0];
        Assert.Contains("Indexing CPU limit", setting.TextContent, StringComparison.Ordinal);
        await KeyAsync(cut, "ArrowDown");
        await KeyAsync(cut, "Enter");
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        Assert.Equal("http://localhost/admin/settings", navigation.Uri);
        Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.palette.focusWhenReady" && Equals(i.Arguments[0], "indexing-max-cpu"));
        Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.palette.remember");
    }

    [Fact]
    public async Task Api_docs_is_found_under_developers_and_opens_with_a_full_page_load()
    {
        var cut = Render();
        await FocusAsync(cut);
        await TypeAsync(cut, "api docs");
        var index = Options(cut).ToList().FindIndex(o => o.TextContent.Contains("API docs", StringComparison.Ordinal));
        Assert.True(index >= 0, "API docs is not offered.");
        Assert.Contains("Developers", Options(cut)[index].TextContent, StringComparison.Ordinal);
        for (var i = 0; i <= index; i++) await KeyAsync(cut, "ArrowDown");
        await KeyAsync(cut, "Enter");
        var navigation = context.Services.GetRequiredService<Bunit.TestDoubles.BunitNavigationManager>();
        // The API reference is not a page of the Blazor router: the browser loads it.
        Assert.Equal("http://localhost/api/docs", navigation.Uri);
        Assert.True(navigation.History.First().Options.ForceLoad);
    }

    [Fact]
    public async Task Readers_get_no_administrator_pages_settings_or_groups()
    {
        scope = new AccessScope { IsAuthenticated = true, UserId = "reader-1", DisplayName = "reader", ReadableProjects = new HashSet<string> { "shop" } };
        var cut = Render();
        await FocusAsync(cut);
        foreach (var query in new[] { "cpu limit", "audit", "users", "settings" })
        {
            await TypeAsync(cut, query);
            Assert.DoesNotContain(All(cut, "[role=listbox] > [role=group]"), g => QuickSearchGroups.AdministratorOnly.Contains(g.GetAttribute("data-group") ?? ""));
            Assert.DoesNotContain(Options(cut), o => o.TextContent.Contains("Indexing CPU limit", StringComparison.Ordinal)
                                                     || o.TextContent.Contains("Security audit", StringComparison.Ordinal)
                                                     || o.TextContent.Contains("Users & Access", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Recent_searches_and_items_appear_when_the_field_is_empty()
    {
        context.JSInterop.Setup<GlobalSearch.RecentState?>("ci.palette.recent", _ => true).SetResult(new GlobalSearch.RecentState
        {
            Searches = ["orders"],
            Items = [new GlobalSearch.RecentItem("project:shop", QuickSearchGroups.Projects, "Shop system", null, "/projects/shop", null, Icons.Folder)],
        });
        var cut = Render();
        await FocusAsync(cut);
        Assert.Equal(2, Options(cut).Count);
        Assert.Equal("Recent searches", One(cut, "#gs-h-recent-searches").TextContent);
        Assert.Equal("Recently opened", One(cut, "#gs-h-recent-items").TextContent);

        // A recent search runs again.
        await ClickAsync(cut, c => Options(c)[0]);
        Assert.Contains(source.Calls, c => c.Query == "orders");
        Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.palette.setValue" && Equals(i.Arguments[1], "orders"));
        Assert.Empty(cut.FindAll("[data-testid=gs-searching]"));
    }

    [Fact]
    public async Task No_results_show_a_helpful_state()
    {
        var cut = Render();
        await FocusAsync(cut);
        await TypeAsync(cut, "qqqqzzzz");
        Assert.Contains("No results for “qqqqzzzz”", One(cut, "[data-testid=gs-no-results]").TextContent, StringComparison.Ordinal);
        Assert.Equal("No results for “qqqqzzzz”", One(cut, "[data-testid=gs-status]").TextContent.Trim());
        // The search page is still offered.
        Assert.Single(Options(cut));
    }
}
