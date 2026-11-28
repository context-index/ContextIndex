using System.Security.Claims;
using ContextIndex.Core.Security;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The circuit's permission cache: a page with many sections (Administration → Plugins) resolves the scope on the thread pool while other
/// sections invalidate it on the dispatcher. The scope handed out is never null, however the two interleave (it was: a
/// NullReferenceException in AppComponentBase.RequireAdministratorAsync when PluginVectorSpacesSection loaded).
/// </summary>
public sealed class UiSessionTests
{
    private sealed class Admin : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public int Calls;

        public async Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            await Task.Yield();
            return AccessScope.LocalAdministrator("ui");
        }
    }

    [Fact]
    public async Task A_concurrent_invalidate_never_hands_out_a_null_scope()
    {
        var resolver = new Resolver();
        using var session = new UiSession(new Admin(), resolver);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var invalidating = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested) session.Invalidate();
        }, Xunit.TestContext.Current.CancellationToken);
        var readers = Enumerable.Range(0, Environment.ProcessorCount).Select(_ => Task.Run(async () =>
        {
            var nulls = 0;
            for (var i = 0; i < 2_000 && !stop.IsCancellationRequested; i++)
            {
                var scope = await session.GetScopeAsync(Xunit.TestContext.Current.CancellationToken);
                if (scope is null) nulls++;
                else Assert.True(scope.IsAdministrator);
            }
            return nulls;
        }, Xunit.TestContext.Current.CancellationToken)).ToList();
        var results = await Task.WhenAll(readers);
        await stop.CancelAsync();
        await invalidating;
        Assert.All(results, nulls => Assert.Equal(0, nulls));
        Assert.True(resolver.Calls > 0);
    }

    [Fact]
    public async Task The_scope_is_cached_until_it_is_invalidated()
    {
        var resolver = new Resolver();
        using var session = new UiSession(new Admin(), resolver);
        var first = await session.GetScopeAsync(Xunit.TestContext.Current.CancellationToken);
        var second = await session.GetScopeAsync(Xunit.TestContext.Current.CancellationToken);
        Assert.Same(first, second);
        Assert.Equal(1, resolver.Calls);
        session.Invalidate();
        Assert.Equal("ui", (await session.GetScopeAsync(Xunit.TestContext.Current.CancellationToken)).Channel);
        Assert.Equal(2, resolver.Calls);
    }
}
