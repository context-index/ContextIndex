// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.TokenAnalytics;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.EntityFrameworkCore.Models;

namespace ContextIndex.IntegrationTests.TokenAnalytics;

/// <summary>
/// The plugin API 1.6 additions to the token analytics reader: display names of projects, users, API keys and OAuth clients limited to what
/// the viewer may see (never a secret), and pages of the daily totals with a cursor that stays valid when a day is rolled up in between.
/// </summary>
public sealed class TokenAnalyticsReaderAdditionsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Ids(string AdminId, string AliceId, string BobId, Guid AliceKey, Guid BobKey);

    private static async Task<Ids> SeedDirectoryAsync(TestEnvironment env) => await env.WithScopeAsync(async sp =>
    {
        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles.All)
            if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = new ApplicationUser { UserName = "ta-admin", DisplayName = "Ada Admin", Email = "ada@example.com" };
        var alice = new ApplicationUser { UserName = "alice", DisplayName = "Alice Reader", Email = "alice@example.com" };
        var bob = new ApplicationUser { UserName = "bob", DisplayName = "", Email = "bob@example.com" };
        foreach (var user in new[] { admin, alice, bob }) Assert.True((await users.CreateAsync(user, "Correct-Horse-Battery-9")).Succeeded);
        await users.AddToRoleAsync(admin, Roles.Administrator);
        await users.AddToRoleAsync(alice, Roles.Reader);
        await users.AddToRoleAsync(bob, Roles.Reader);
        var db = sp.GetRequiredService<ContextIndexDbContext>();
        db.Projects.Add(new Project { Id = "my-blog", Name = "My blog" });
        db.Projects.Add(new Project { Id = "advanced-calculator", Name = "Advanced calculator" });
        db.ProjectPermissions.Add(new ProjectPermission { ProjectId = "my-blog", PrincipalType = PrincipalType.User, PrincipalId = alice.Id, Level = AccessLevel.Read });
        var aliceKey = new ApiKey { Name = "Alice's agent", Prefix = "cix_alice123", Hash = "secret-hash-alice", OwnerUserId = alice.Id };
        var bobKey = new ApiKey { Name = "Bob's agent", Prefix = "cix_bob45678", Hash = "secret-hash-bob", OwnerUserId = bob.Id };
        db.ApiKeys.AddRange(aliceKey, bobKey);
        var claude = new OpenIddictEntityFrameworkCoreApplication { ClientId = "mcp-claude", DisplayName = "Claude Code", ClientSecret = "never-shown" };
        var cursor = new OpenIddictEntityFrameworkCoreApplication { ClientId = "mcp-cursor", DisplayName = "Cursor" };
        db.Set<OpenIddictEntityFrameworkCoreApplication>().AddRange(claude, cursor);
        db.Set<OpenIddictEntityFrameworkCoreAuthorization>().Add(new OpenIddictEntityFrameworkCoreAuthorization
        {
            Application = claude, Subject = alice.Id, Status = "valid", Type = "permanent", CreationDate = DateTime.UtcNow,
        });
        await db.SaveChangesAsync(Ct);
        return new Ids(admin.Id, alice.Id, bob.Id, aliceKey.Id, bobKey.Id);
    });

    [Fact]
    public async Task Display_names_are_limited_to_what_the_viewer_may_see_and_never_reveal_a_secret()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var ids = await SeedDirectoryAsync(env);
        var reader = env.Services.GetRequiredService<TokenAnalyticsService>().Reader;
        TokenNameQuery Query(string? viewer) => new(viewer)
        {
            ProjectIds = ["my-blog", "advanced-calculator", "deleted-project"], UserIds = [ids.AdminId, ids.AliceId, ids.BobId, "deleted-user"],
            ApiKeyIds = [ids.AliceKey.ToString("D"), ids.BobKey.ToString("D"), "not-a-guid"], OAuthClientIds = ["mcp-claude", "mcp-cursor", "mcp-unknown"],
        };

        var admin = await reader.ResolveNamesAsync(Query(ids.AdminId), Ct);
        Assert.Equal(new Dictionary<string, string> { ["my-blog"] = "My blog", ["advanced-calculator"] = "Advanced calculator" }, admin.Projects);
        // A user without a display name is named by the user name.
        Assert.Equal(new Dictionary<string, string> { [ids.AdminId] = "Ada Admin", [ids.AliceId] = "Alice Reader", [ids.BobId] = "bob" }, admin.Users);
        Assert.Equal(new Dictionary<string, string> { [ids.AliceKey.ToString("D")] = "Alice's agent", [ids.BobKey.ToString("D")] = "Bob's agent" }, admin.ApiKeys);
        Assert.Equal(new Dictionary<string, string> { ["mcp-claude"] = "Claude Code", ["mcp-cursor"] = "Cursor" }, admin.OAuthClients);

        // A reader: the projects she can read, her own name and keys, the OAuth clients she authorized.
        var alice = await reader.ResolveNamesAsync(Query(ids.AliceId), Ct);
        Assert.Equal(["my-blog"], alice.Projects.Keys);
        Assert.Equal([ids.AliceId], alice.Users.Keys);
        Assert.Equal([ids.AliceKey.ToString("D")], alice.ApiKeys.Keys);
        Assert.Equal(["mcp-claude"], alice.OAuthClients.Keys);
        var bob = await reader.ResolveNamesAsync(Query(ids.BobId), Ct);
        Assert.Empty(bob.Projects);
        Assert.Equal([ids.BobKey.ToString("D")], bob.ApiKeys.Keys);
        Assert.Empty(bob.OAuthClients);

        // Without a viewer, or with an unknown or disabled one, nothing is resolved.
        Assert.Same(TokenAnalyticsNames.Empty, await reader.ResolveNamesAsync(Query(null), Ct));
        var nobody = await reader.ResolveNamesAsync(Query("no-such-user"), Ct);
        Assert.Empty(nobody.Projects.Concat(nobody.Users).Concat(nobody.ApiKeys).Concat(nobody.OAuthClients));
        await env.WithScopeAsync(async sp =>
        {
            var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByIdAsync(ids.AliceId);
            user!.IsEnabled = false;
            await users.UpdateAsync(user);
            return 0;
        });
        var disabled = await reader.ResolveNamesAsync(Query(ids.AliceId), Ct);
        Assert.Empty(disabled.Projects.Concat(disabled.Users).Concat(disabled.ApiKeys).Concat(disabled.OAuthClients));

        // Names only: no key prefix, hash, client secret or e-mail address anywhere.
        var everything = string.Join("|", admin.Projects.Values.Concat(admin.Users.Values).Concat(admin.ApiKeys.Values).Concat(admin.OAuthClients.Values));
        foreach (var secret in new[] { "cix_", "secret-hash", "never-shown", "@example.com" }) Assert.DoesNotContain(secret, everything, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Daily_totals_are_paged_with_a_cursor_that_survives_a_rollup_between_two_pages(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            // Five combinations on each of three days: two days ago, yesterday and today.
            foreach (var daysAgo in new[] { 2, 1, 0 })
                foreach (var (operation, user) in new[] { ("search_knowledge", "u1"), ("search_knowledge", "u2"), ("get_document", "u1"), ("answer", "u3"), ("Search", "u1") })
                {
                    var day = today.AddDays(-daysAgo);
                    db.TokenUsage.Add(new TokenUsageRecord
                    {
                        Timestamp = new DateTimeOffset(day.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero), Day = day.DayNumber, Channel = "mcp", Operation = operation,
                        ProjectId = "my-blog", UserId = user, ClientKind = TokenClientKinds.ApiKey, ClientId = "key-1", ReturnedTokens = 10, NaiveTokens = 100,
                        EstimationMethod = TokenEstimationMethods.WholeFiles, EstimationVersion = 1, CountingMethod = TokenCountingMethods.Chars4, ResultCount = 1, DurationMs = 2,
                    });
                }
            await db.SaveChangesAsync(Ct);
            return 0;
        });
        var service = env.Services.GetRequiredService<TokenAnalyticsService>();
        var reader = service.Reader;
        var filter = new TokenAnalyticsFilter(today.AddDays(-30), today, Limit: 4);

        // All rows in one call: the order of the pages.
        var all = await reader.ReadDailyAsync(filter with { Limit = 100 }, Ct);
        Assert.Equal(15, all.Count);
        Assert.All(all, row => Assert.StartsWith("d1.", row.Cursor, StringComparison.Ordinal));
        Assert.Equal(all.OrderBy(r => r.Day).Select(r => r.Day), all.Select(r => r.Day));

        // Pages of four, before any rollup (all from the raw records).
        var paged = new List<TokenUsageDailyView>();
        string? cursor = null;
        do
        {
            var page = await reader.ReadDailyAsync(filter with { AfterCursor = cursor }, Ct);
            Assert.True(page.Count <= 4);
            paged.AddRange(page);
            cursor = page.Count == 0 ? null : page[^1].Cursor;
            if (page.Count < 4) break;
        } while (cursor is not null);
        Assert.Equal(all.Select(r => r.Cursor), paged.Select(r => r.Cursor));

        // A page ends inside yesterday; then yesterday and the day before are rolled up: the next page continues exactly after the last row.
        var first = await reader.ReadDailyAsync(filter with { Limit = 7 }, Ct);
        Assert.Equal(today.AddDays(-1), first[^1].Day);
        Assert.Equal(2, await service.RollupAsync(Ct));
        var rest = await reader.ReadDailyAsync(filter with { AfterCursor = first[^1].Cursor, Limit = 100 }, Ct);
        Assert.Equal(all.Skip(7).Select(r => (r.Day, r.Operation, r.UserId, r.Calls, r.ReturnedTokens)), rest.Select(r => (r.Day, r.Operation, r.UserId, r.Calls, r.ReturnedTokens)));
        Assert.Equal(15, first.Count + rest.Count);

        // A cursor that is not one of a row is refused; the records' paging is unchanged.
        await Assert.ThrowsAsync<ArgumentException>(() => reader.ReadDailyAsync(filter with { AfterCursor = "123" }, Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => reader.ReadDailyAsync(filter with { AfterCursor = "d1.!!!" }, Ct));
        var records = await reader.ReadRecordsAsync(filter with { Limit = 10 }, Ct);
        Assert.Equal(10, records.Count);
        Assert.Equal(5, (await reader.ReadRecordsAsync(filter with { Limit = 10, AfterId = records[^1].Id }, Ct)).Count);
    }
}
