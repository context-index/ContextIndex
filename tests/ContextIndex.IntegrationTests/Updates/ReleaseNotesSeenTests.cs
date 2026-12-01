// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.ReleaseNotes;
using ContextIndex.IntegrationTests.PostgreSql;
using ContextIndex.Web.ReleaseNotes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Updates;

/// <summary>
/// The per-user "What's new" state of the release notes page: stored in the management database (<c>ci_settings</c>), per user, across
/// DI scopes and concurrent first visits, and read by the page's evaluation. No network is involved.
/// </summary>
public sealed class ReleaseNotesSeenTests(ReleaseNotesSeenTests.Fixture fixture) : IClassFixture<ReleaseNotesSeenTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public async ValueTask InitializeAsync() => await EnsureAdminAsync();
    }

    private async Task<T> WithStoreAsync<T>(Func<IReleaseNotesSeenStore, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IReleaseNotesSeenStore>());
    }

    [Fact]
    public async Task The_seen_version_is_stored_per_user_and_survives_new_scopes()
    {
        var ct = TestContext.Current.CancellationToken;
        var alice = await fixture.CreateUserAsync("rn-alice-" + Guid.NewGuid().ToString("N")[..6], Roles.Reader);
        var bob = await fixture.CreateUserAsync("rn-bob-" + Guid.NewGuid().ToString("N")[..6], Roles.Maintainer);

        Assert.Null(await WithStoreAsync(s => s.GetAsync(alice, ct)));
        await WithStoreAsync(s => s.MarkSeenAsync(alice, "0.8.0", ct));
        await WithStoreAsync(s => s.MarkSeenAsync(bob, "0.9.0-beta.1", ct));
        await WithStoreAsync(s => s.DismissNoticeAsync(alice, "0.9.0-beta.1", ct));

        var aliceState = await WithStoreAsync(s => s.GetAsync(alice, ct));
        var bobState = await WithStoreAsync(s => s.GetAsync(bob, ct));
        Assert.Equal("0.8.0", aliceState!.SeenVersion);
        Assert.Equal("0.9.0-beta.1", aliceState.NoticeDismissedVersion);
        Assert.Equal("0.9.0-beta.1", bobState!.SeenVersion);
        Assert.Null(bobState.NoticeDismissedVersion);

        // Opening the page later raises alice's seen version and keeps the dismissal.
        await WithStoreAsync(s => s.MarkSeenAsync(alice, "0.9.0-beta.1", ct));
        aliceState = await WithStoreAsync(s => s.GetAsync(alice, ct));
        Assert.Equal("0.9.0-beta.1", aliceState!.SeenVersion);
        Assert.Equal("0.9.0-beta.1", aliceState.NoticeDismissedVersion);

        // One small row per user in ci_settings: the version strings and a time stamp, nothing else.
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var row = await db.Settings.AsNoTracking().SingleAsync(s => s.Key == ReleaseNotesSeenStore.KeyPrefix + alice, ct);
        using var json = JsonDocument.Parse(row.Value);
        Assert.Equal(["seenVersion", "noticeDismissedVersion", "updatedAt"], json.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(1, await db.Settings.CountAsync(s => s.Key == ReleaseNotesSeenStore.KeyPrefix + bob, ct));
    }

    [Fact]
    public async Task Stored_state_drives_the_indicator_of_the_installed_build()
    {
        var ct = TestContext.Current.CancellationToken;
        var user = await fixture.CreateUserAsync("rn-carol-" + Guid.NewGuid().ToString("N")[..6], Roles.Reader);
        var installed = ProductInfo.Parse("0.9.0-beta.2", ReleaseChannels.Prerelease, "2027-01-10T00:00:00Z", null, null);
        var catalog = new ReleaseNotesCatalog("## [0.9.0-beta.2] - 2027-01-10\n### Fixed\n- fix\n## [0.9.0-beta.1] - 2026-12-01\n### Added\n- first\n", installed);

        // First visit: nothing stored, nothing shown, the installed version recorded.
        var first = catalog.Evaluate(await WithStoreAsync(s => s.GetAsync(user, ct)));
        Assert.Equal(new WhatsNewEvaluation(false, false, RecordBaseline: true), first);
        await WithStoreAsync(s => s.MarkSeenAsync(user, "0.9.0-beta.1", ct));

        // After the upgrade to beta.2: badge and notice; dismissed: badge only; opened: nothing.
        Assert.Equal(new WhatsNewEvaluation(true, true, false), catalog.Evaluate(await WithStoreAsync(s => s.GetAsync(user, ct))));
        await WithStoreAsync(s => s.DismissNoticeAsync(user, catalog.InstalledKey, ct));
        Assert.Equal(new WhatsNewEvaluation(true, false, false), catalog.Evaluate(await WithStoreAsync(s => s.GetAsync(user, ct))));
        await WithStoreAsync(s => s.MarkSeenAsync(user, catalog.InstalledKey, ct));
        Assert.Equal(new WhatsNewEvaluation(false, false, false), catalog.Evaluate(await WithStoreAsync(s => s.GetAsync(user, ct))));
    }

    [Fact]
    public async Task Concurrent_first_visits_of_one_user_keep_a_single_row()
    {
        var ct = TestContext.Current.CancellationToken;
        var user = await fixture.CreateUserAsync("rn-dave-" + Guid.NewGuid().ToString("N")[..6], Roles.Reader);

        // Several tabs at once: first visits and dismissals neither collide on inserting the row nor overwrite each other.
        await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() => WithStoreAsync(s => i % 2 == 0
            ? s.MarkSeenAsync(user, "0.9.0-beta.1", ct)
            : s.DismissNoticeAsync(user, "0.9.0-beta.1", ct)), ct)));

        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        Assert.Equal(1, await db.Settings.CountAsync(s => s.Key == ReleaseNotesSeenStore.KeyPrefix + user, ct));
        var state = await WithStoreAsync(s => s.GetAsync(user, ct));
        Assert.Equal("0.9.0-beta.1", state!.SeenVersion);
        Assert.Equal("0.9.0-beta.1", state.NoticeDismissedVersion);
    }

    [Fact]
    public async Task Long_user_ids_and_unreadable_rows_are_handled()
    {
        var ct = TestContext.Current.CancellationToken;
        var longId = new string('u', 200);
        Assert.True(ReleaseNotesSeenStore.KeyFor(longId).Length <= 128);
        await WithStoreAsync(s => s.MarkSeenAsync(longId, "1.0.0", ct));
        Assert.Equal("1.0.0", (await WithStoreAsync(s => s.GetAsync(longId, ct)))!.SeenVersion);

        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            db.Settings.Add(new Core.Settings.SettingEntry { Key = ReleaseNotesSeenStore.KeyFor("broken-user"), Value = "{not json" });
            await db.SaveChangesAsync(ct);
        }
        Assert.Null(await WithStoreAsync(s => s.GetAsync("broken-user", ct)));
        // Writing repairs it.
        await WithStoreAsync(s => s.MarkSeenAsync("broken-user", "1.0.0", ct));
        Assert.Equal("1.0.0", (await WithStoreAsync(s => s.GetAsync("broken-user", ct)))!.SeenVersion);
    }

    [Fact]
    public async Task The_page_is_served_to_signed_in_users_only()
    {
        var name = "rn-erin-" + Guid.NewGuid().ToString("N")[..6];
        await fixture.CreateUserAsync(name, Roles.Reader);
        using var anonymous = fixture.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var denied = await anonymous.GetAsync("/release-notes", TestContext.Current.CancellationToken);
        Assert.True(denied.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Found or HttpStatusCode.Unauthorized, denied.StatusCode.ToString());

        using var reader = await fixture.LoginAsync(name, WebTestFactory.UserPassword);
        var page = await reader.GetAsync("/release-notes", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("data-testid=\"release-notes-page\"", html, StringComparison.Ordinal);
        Assert.Contains("data-testid=\"rn-installed-badge\"", html, StringComparison.Ordinal);
        Assert.Contains("In development", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>window", html, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task The_seen_version_is_stored_on_postgresql()
    {
        await using var database = new PostgresTestDatabase();
        await database.InitializeAsync();
        var ct = TestContext.Current.CancellationToken;

        await using (var db = database.CreateDbContext())
        {
            var store = new ReleaseNotesSeenStore(db);
            Assert.Null(await store.GetAsync("pg-user", ct));
            await store.MarkSeenAsync("pg-user", "0.9.0-beta.1", ct);
            await store.DismissNoticeAsync("pg-user", "0.9.0-beta.1", ct);
            await store.MarkSeenAsync("pg-other", "0.8.0", ct);
        }
        await using (var db = database.CreateDbContext())
        {
            var store = new ReleaseNotesSeenStore(db);
            var state = await store.GetAsync("pg-user", ct);
            Assert.Equal("0.9.0-beta.1", state!.SeenVersion);
            Assert.Equal("0.9.0-beta.1", state.NoticeDismissedVersion);
            Assert.Equal("0.8.0", (await store.GetAsync("pg-other", ct))!.SeenVersion);
            Assert.Equal(2, await db.Settings.CountAsync(s => s.Key.StartsWith(ReleaseNotesSeenStore.KeyPrefix), ct));
        }
    }
}
