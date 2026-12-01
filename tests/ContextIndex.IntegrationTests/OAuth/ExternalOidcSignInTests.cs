// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Identity;
using ContextIndex.TestIdentityProvider;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.OAuth;

/// <summary>
/// ContextIndex configured for company SSO against the simulated identity provider (a real Kestrel server on a loopback
/// port). The browser side of the redirect flow is driven step by step over HTTP.
/// </summary>
public sealed class OidcWebFactory : OAuthWebFactory
{
    public TestIdentityProvider.TestIdentityProvider Idp { get; private set; } = default!;

    public override async ValueTask InitializeAsync()
    {
        var options = new TestIdpOptions { RedirectUris = ["https://localhost/signin-oidc"] };
        options.Users.Add(new TestIdpUser("erin", "erin", "sub-erin", "Erin New", "erin@example.test", []));
        options.Users.Add(new TestIdpUser("frank", "frank", "sub-frank", "Frank Disabled", "frank@example.test", []));
        options.Users.Add(new TestIdpUser("gina", "gina", "sub-gina", "Gina Legacy", "gina@example.test", []));
        options.Users.Add(new TestIdpUser("hank", "hank", "sub-hank", "Hank Other Issuer", "hank@example.test", []));
        options.Users.Add(new TestIdpUser("ivan", "ivan", "sub-ivan", "Ivan Session", "ivan@example.test", []));
        // Both in a group with a Manage grant on beta; only the second one's role (from the maintainer group) allows managing.
        options.Users.Add(new TestIdpUser("olga", "olga", "sub-olga", "Olga Reader", "olga@example.test", ["team-ops"]));
        options.Users.Add(new TestIdpUser("mike", "mike", "sub-mike", "Mike Maintainer", "mike@example.test", ["team-ops", "contextindex-maintainers"]));
        // Same user name as the local administrator: must never be linked to that account.
        options.Users.Add(new TestIdpUser("admin", "admin", "sub-impostor", "Impostor", "admin@example.test", []));
        Idp = await TestIdentityProvider.TestIdentityProvider.StartAsync(options);
        await base.InitializeAsync();
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<UserService>().GrantAsync(AccessScope.LocalAdministrator("test"), "alpha", PrincipalType.Group,
            "team-alpha", AccessLevel.Read, CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<UserService>().GrantAsync(AccessScope.LocalAdministrator("test"), "beta", PrincipalType.Group,
            "team-ops", AccessLevel.Manage, CancellationToken.None);
    }

    protected override void ConfigureSettings(IWebHostBuilder builder)
    {
        builder.UseSetting("ContextIndex:Oidc:Enabled", "true");
        builder.UseSetting("ContextIndex:Oidc:DisplayName", "Company sign-in");
        builder.UseSetting("ContextIndex:Oidc:Authority", Idp.Issuer);
        builder.UseSetting("ContextIndex:Oidc:ClientId", Idp.Options.ClientId);
        builder.UseSetting("ContextIndex:Oidc:ClientSecret", Idp.Options.ClientSecret);
        builder.UseSetting("ContextIndex:Oidc:Scopes:0", "openid");
        builder.UseSetting("ContextIndex:Oidc:Scopes:1", "profile");
        builder.UseSetting("ContextIndex:Oidc:Scopes:2", "email");
        builder.UseSetting("ContextIndex:Oidc:Scopes:3", "groups");
        builder.UseSetting("ContextIndex:Oidc:AdministratorGroups:0", "contextindex-admins");
        builder.UseSetting("ContextIndex:Oidc:MaintainerGroups:0", "contextindex-maintainers");
        // Re-validate the cookie on every request so the tests also cover the security-stamp refresh of the principal.
        builder.ConfigureTestServices(services => services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero));
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (Idp is not null) await Idp.DisposeAsync();
    }
}

public sealed partial class ExternalOidcSignInTests(OidcWebFactory factory) : IClassFixture<OidcWebFactory>
{
    /// <summary>Runs ContextIndex → IdP authorize → IdP login → form_post callback → ContextIndex cookie. Returns the final redirect.</summary>
    private async Task<string> SignInAsync(Browser browser, string user, string password = "", bool cancel = false,
        Func<List<KeyValuePair<string, string>>, List<KeyValuePair<string, string>>>? tamper = null)
    {
        var start = await browser.GetAsync("/account/external?returnUrl=%2Fprojects");
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        var authorize = start.Headers.Location!;
        Assert.StartsWith(factory.Idp.Issuer + "/authorize", authorize.ToString(), StringComparison.Ordinal);
        var query = OAuthClient.Query(authorize);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.True(query.ContainsKey("nonce"));

        using var idp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        var loginPage = await idp.GetStringAsync(authorize);
        var requestId = Browser.HiddenInputs(loginPage).Single(i => i.Key == "request_id").Value;
        var login = await idp.PostAsync(factory.Idp.Issuer + "/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["request_id"] = requestId, ["username"] = user, ["password"] = password.Length > 0 ? password : user, ["action"] = cancel ? "cancel" : "login",
        }));
        var html = await login.Content.ReadAsStringAsync();
        var action = new Uri(WebUtility.HtmlDecode(FormAction().Match(html).Groups[1].Value));
        Assert.Equal("https://localhost/signin-oidc", action.ToString());
        var fields = Browser.HiddenInputs(html);
        if (tamper is not null) fields = tamper(fields);

        var callback = await browser.PostFormAsync(action.PathAndQuery, fields);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        var location = callback.Headers.Location!.OriginalString;
        if (!location.StartsWith("/account/external-callback", StringComparison.Ordinal)) return location;
        var completed = await browser.GetAsync(location);
        Assert.Equal(HttpStatusCode.Redirect, completed.StatusCode);
        return completed.Headers.Location!.OriginalString;
    }

    private async Task<ApplicationUser?> ExternalUserAsync(string subject)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().Users.AsNoTracking()
            .SingleOrDefaultAsync(u => u.ExternalProvider == ExternalLogin.ProviderKey(factory.Idp.Issuer) && u.ExternalSubject == subject);
    }

    private async Task<ApplicationUser> CreateLinkedUserAsync(string userName, string provider, string subject)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = userName, DisplayName = userName, ExternalProvider = provider, ExternalSubject = subject };
        Assert.True((await users.CreateAsync(user)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, Roles.Reader)).Succeeded);
        return user;
    }

    [Fact]
    public async Task Accounts_linked_before_issuers_were_recorded_are_bound_to_the_configured_issuer_on_their_next_sign_in()
    {
        var legacy = await CreateLinkedUserAsync("legacy-gina", "oidc", "sub-gina");
        using var browser = factory.NewBrowser("https://localhost");
        Assert.Equal("/projects", await SignInAsync(browser, "gina"));
        var bound = await ExternalUserAsync("sub-gina");
        Assert.NotNull(bound);
        Assert.Equal(legacy.Id, bound.Id);
        using var scope = factory.Services.CreateScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().Users.CountAsync(u => u.ExternalSubject == "sub-gina"));
    }

    [Fact]
    public async Task The_same_subject_from_another_issuer_is_a_different_account()
    {
        var other = await CreateLinkedUserAsync("other-hank", ExternalLogin.ProviderKey("https://other-idp.example"), "sub-hank");
        using var browser = factory.NewBrowser("https://localhost");
        await SignInAsync(browser, "hank");
        var provisioned = await ExternalUserAsync("sub-hank");
        Assert.NotNull(provisioned);
        Assert.NotEqual(other.Id, provisioned.Id);
    }

    [Fact]
    public async Task External_sessions_end_after_their_absolute_lifetime_even_while_in_use()
    {
        var options = factory.Services.GetRequiredService<ContextIndexOptions>();
        var original = options.Oidc.MaxSessionLifetime;
        options.Oidc.MaxSessionLifetime = TimeSpan.FromSeconds(3);
        try
        {
            using var browser = factory.NewBrowser("https://localhost");
            await SignInAsync(browser, "ivan");
            Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/v1/projects")).StatusCode);
            await Task.Delay(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/v1/projects")).StatusCode);
            // Local accounts are not affected by the external session lifetime.
            Assert.False(SessionSecurity.IsExpiredExternalSession(new System.Security.Claims.ClaimsPrincipal(), TimeSpan.Zero, DateTimeOffset.UtcNow));
        }
        finally
        {
            options.Oidc.MaxSessionLifetime = original;
        }
    }

    private async Task<IList<string>> RolesAsync(ApplicationUser user)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        return await users.GetRolesAsync((await users.FindByIdAsync(user.Id))!);
    }

    private static async Task<List<string?>> ProjectsAsync(Browser browser)
    {
        var projects = await browser.Http.GetFromJsonAsync<JsonElement>("/api/v1/projects");
        return projects.EnumerateArray().Select(p => p.GetProperty("id").GetString()).Order().ToList();
    }

    [Fact]
    public async Task Administrator_group_members_are_provisioned_as_administrators()
    {
        using var browser = factory.NewBrowser("https://localhost");
        Assert.Equal("/projects", await SignInAsync(browser, "alice"));

        var user = await ExternalUserAsync("sub-alice");
        Assert.NotNull(user);
        Assert.Equal("Alice Admin", user.DisplayName);
        Assert.Equal("alice@example.test", user.Email);
        Assert.Equal([Roles.Administrator], await RolesAsync(user));
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/v1/admin/settings")).StatusCode);
        Assert.Equal(["alpha", "beta"], await ProjectsAsync(browser));

        using var scope = factory.Services.CreateScope();
        var audit = scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.Where(a => a.ActorId == user.Id).Select(a => a.Action).ToList();
        Assert.Contains("user.provisioned-external", audit);
        Assert.Contains("login.external-succeeded", audit);
    }

    [Fact]
    public async Task Group_claims_grant_project_access_and_survive_the_security_stamp_refresh()
    {
        using var browser = factory.NewBrowser("https://localhost");
        await SignInAsync(browser, "bob");
        var user = await ExternalUserAsync("sub-bob");
        Assert.Equal([Roles.Reader], await RolesAsync(user!));
        // Every request re-validates the cookie (interval zero in this fixture); the group grant must persist.
        Assert.Equal(["alpha"], await ProjectsAsync(browser));
        Assert.Equal(["alpha"], await ProjectsAsync(browser));
        Assert.Equal(HttpStatusCode.Forbidden, (await browser.GetAsync("/api/v1/admin/settings")).StatusCode);

        // Signing in again links to the same local account (by issuer subject), never creating a duplicate.
        using var second = factory.NewBrowser("https://localhost");
        await SignInAsync(second, "bob");
        using var scope = factory.Services.CreateScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().Users.CountAsync(u => u.ExternalSubject == "sub-bob"));
    }

    /// <summary>
    /// A group's Manage grant is capped by each member's role: the Reader member reads the project, the member whose role is
    /// Maintainer (from the maintainer group) manages it, over the HTTP API with the real group claims of the sign-in.
    /// </summary>
    [Fact]
    public async Task A_group_manage_grant_manages_only_for_members_whose_role_allows_it()
    {
        using var reader = factory.NewBrowser("https://localhost");
        await SignInAsync(reader, "olga");
        Assert.Equal([Roles.Reader], await RolesAsync((await ExternalUserAsync("sub-olga"))!));
        Assert.Equal(["beta"], await ProjectsAsync(reader));
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.SendJsonAsync(HttpMethod.Post, "/api/v1/manage/projects/beta/index")).StatusCode);

        using var maintainer = factory.NewBrowser("https://localhost");
        await SignInAsync(maintainer, "mike");
        Assert.Equal([Roles.Maintainer], await RolesAsync((await ExternalUserAsync("sub-mike"))!));
        Assert.Equal(["beta"], await ProjectsAsync(maintainer));
        Assert.Equal(HttpStatusCode.Accepted, (await maintainer.SendJsonAsync(HttpMethod.Post, "/api/v1/manage/projects/beta/index")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await maintainer.SendJsonAsync(HttpMethod.Post, "/api/v1/manage/projects/alpha/index")).StatusCode);
    }

    [Fact]
    public async Task Groups_returned_only_by_userinfo_are_mapped()
    {
        using var browser = factory.NewBrowser("https://localhost");
        await SignInAsync(browser, "dave");
        Assert.Equal(["alpha"], await ProjectsAsync(browser));
    }

    [Fact]
    public async Task Users_without_groups_get_reader_access_without_projects()
    {
        using var browser = factory.NewBrowser("https://localhost");
        await SignInAsync(browser, "carol");
        Assert.Empty(await ProjectsAsync(browser));
        Assert.Equal([Roles.Reader], await RolesAsync((await ExternalUserAsync("sub-carol"))!));
    }

    [Fact]
    public async Task External_user_names_never_link_to_local_accounts()
    {
        using var browser = factory.NewBrowser("https://localhost");
        await SignInAsync(browser, "admin");
        var impostor = await ExternalUserAsync("sub-impostor");
        Assert.NotNull(impostor);
        Assert.NotEqual("admin", impostor.UserName);
        Assert.Equal([Roles.Reader], await RolesAsync(impostor));
        Assert.Equal(HttpStatusCode.Forbidden, (await browser.GetAsync("/api/v1/admin/settings")).StatusCode);
    }

    [Fact]
    public async Task Tampered_state_is_rejected()
    {
        using var browser = factory.NewBrowser("https://localhost");
        var result = await SignInAsync(browser, "bob", tamper: fields =>
            fields.Select(f => f.Key == "state" ? new KeyValuePair<string, string>("state", f.Value[..^4] + "AAAA") : f).ToList());
        Assert.Equal("/account/login?error=external", result);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/v1/projects")).StatusCode);
    }

    [Fact]
    public async Task Missing_correlation_cookie_is_rejected()
    {
        // The callback is replayed in another browser (no correlation/nonce cookies), as in a login CSRF attempt.
        using var victim = factory.NewBrowser("https://localhost");
        using var attacker = factory.NewBrowser("https://localhost");
        var stolen = new List<KeyValuePair<string, string>>();
        await SignInAsync(attacker, "carol", tamper: fields =>
        {
            stolen = fields;
            return [new("state", "x")];
        });
        Assert.NotEmpty(stolen);
        var callback = await victim.PostFormAsync("/signin-oidc", stolen);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Equal("/account/login?error=external", callback.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Wrong_nonce_in_the_id_token_is_rejected()
    {
        using var browser = factory.NewBrowser("https://localhost");
        Assert.Equal("/account/login?error=external", await SignInAsync(browser, "mallory"));
        Assert.Null(await ExternalUserAsync("sub-mallory"));
    }

    [Fact]
    public async Task Provider_errors_return_to_the_sign_in_page()
    {
        using var browser = factory.NewBrowser("https://localhost");
        Assert.Equal("/account/login?error=external", await SignInAsync(browser, "bob", cancel: true));
        using var scope = factory.Services.CreateScope();
        Assert.Contains(scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents, a => a.Action == "login.external-denied");
    }

    [Fact]
    public async Task Auto_provisioning_can_be_disabled_and_disabled_users_are_rejected()
    {
        var options = factory.Services.GetRequiredService<ContextIndexOptions>();
        options.Oidc.AutoProvisionUsers = false;
        try
        {
            using var browser = factory.NewBrowser("https://localhost");
            Assert.Equal("/account/login?error=external", await SignInAsync(browser, "erin"));
            Assert.Null(await ExternalUserAsync("sub-erin"));
        }
        finally
        {
            options.Oidc.AutoProvisionUsers = true;
        }

        using (var browser = factory.NewBrowser("https://localhost"))
        {
            await SignInAsync(browser, "frank");
            var frank = await ExternalUserAsync("sub-frank");
            using (var scope = factory.Services.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<UserService>().UpdateAsync(AccessScope.LocalAdministrator("test"), frank!.Id, "Frank", null,
                    enabled: false, Roles.Reader, CancellationToken.None);
            }
            // The existing session ends (security stamp changed) and a new external sign-in is refused.
            Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/v1/projects")).StatusCode);
        }
        using var again = factory.NewBrowser("https://localhost");
        Assert.Equal("/account/login?error=external", await SignInAsync(again, "frank"));
    }

    [Fact]
    public async Task Sign_in_page_offers_the_company_provider()
    {
        using var browser = factory.NewBrowser("https://localhost");
        var page = await browser.GetAsync("/account/login");
        Assert.Contains("Company sign-in", await page.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains(factory.Idp.Issuer, string.Join(";", page.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);
    }

    [GeneratedRegex("<form method=\"post\" action=\"([^\"]+)\"")]
    private static partial Regex FormAction();
}
