// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Claims;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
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
        public ClaimsPrincipal User { get; set; } = new();
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(this.User));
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
    public async Task Concurrent_section_and_shell_loads_can_resolve_permissions_on_one_circuit()
    {
        var ct = Xunit.TestContext.Current.CancellationToken;
        var pause = new PausedPermissionQuery();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(ct);
        var options = new DbContextOptionsBuilder<ContextIndexDbContext>().UseSqlite(connection).AddInterceptors(pause);
        options.UseOpenIddict();
        await using var db = new ContextIndexDbContext(options.Options);
        // Synchronous setup leaves the interceptor's first async query for the permission lookup.
        db.Database.EnsureCreated();
        var reader = new ApplicationUser { UserName = "reader", DisplayName = "Reader" };
        db.Users.Add(reader);
        db.SaveChanges();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var auth = new Admin { User = Principal(reader.Id) };
        using var session = new UiSession(auth, new AccessScopeResolver(db, cache, new ContextIndex.Core.Security.StaticPersonalProjectDirectory()));

        var section = session.GetScopeAsync(ct);
        await pause.Started.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
        auth.User = Principal("unknown-user");
        session.Invalidate();
        var shell = session.GetScopeAsync(ct);
        pause.Resume.SetResult();
        var scopes = await Task.WhenAll(section, shell);
        Assert.Equal(reader.Id, scopes[0].UserId);
        Assert.False(scopes[1].IsAuthenticated);

        static ClaimsPrincipal Principal(string id) =>
            new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "cookie"));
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
