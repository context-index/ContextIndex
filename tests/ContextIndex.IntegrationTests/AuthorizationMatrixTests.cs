// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using ContextIndex.Web;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// Who may do what over the HTTP API: Maintainer vs Administrator vs Reader with manage grants (user, role and wildcard
/// grants), and administrator checks resolved from the database for every request and every UI administration action.
/// </summary>
public sealed class AuthorizationMatrixTests : IClassFixture<AuthorizationMatrixTests.Fixture>
{
    private readonly Fixture fixture;

    public AuthorizationMatrixTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public async ValueTask InitializeAsync()
        {
            await EnsureAdminAsync();
            await CreateIndexedProjectAsync("alpha", new Dictionary<string, string> { ["alpha.md"] = "# Alpha\n\nAlpha content.\n" });
            await CreateIndexedProjectAsync("beta", new Dictionary<string, string> { ["beta.md"] = "# Beta\n\nBeta content.\n" });
        }
    }

    private async Task<(string Id, HttpClient Client)> SignedInAsync(string role, params (string Project, AccessLevel Level)[] grants)
    {
        var name = role.ToLowerInvariant() + "-" + Guid.NewGuid().ToString("N")[..8];
        var id = await fixture.CreateUserAsync(name, role);
        foreach (var (project, level) in grants) await fixture.GrantAsync(project, PrincipalType.User, id, level);
        return (id, await fixture.LoginAsync(name, WebTestFactory.UserPassword));
    }

    private static async Task<HttpStatusCode> RenameAsync(HttpClient client, string projectId)
    {
        var projects = await client.GetFromJsonAsync<JsonElement>("/api/v1/manage/projects");
        var project = projects.EnumerateArray().FirstOrDefault(p => p.GetProperty("id").GetString() == projectId);
        if (project.ValueKind == JsonValueKind.Undefined)
        {
            // Not even visible: try to update with a minimal body (must not succeed either).
            return (await client.PutAsJsonAsync($"/api/v1/manage/projects/{projectId}", new { id = projectId, name = projectId + " renamed" })).StatusCode;
        }
        var body = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(project.GetRawText())!;
        body["name"] = JsonSerializer.SerializeToElement(projectId + " (renamed)");
        return (await client.PutAsJsonAsync($"/api/v1/manage/projects/{projectId}", body)).StatusCode;
    }

    private static async Task<HttpStatusCode> IndexAsync(HttpClient client, string projectId) =>
        (await client.PostAsync($"/api/v1/manage/projects/{projectId}/index", null)).StatusCode;

    [Fact]
    public async Task Maintainers_manage_only_projects_granted_with_manage_and_never_administer()
    {
        var (_, maintainer) = await SignedInAsync(Roles.Maintainer, ("alpha", AccessLevel.Manage), ("beta", AccessLevel.Read));
        Assert.Equal(HttpStatusCode.OK, await RenameAsync(maintainer, "alpha"));
        Assert.Equal(HttpStatusCode.Accepted, await IndexAsync(maintainer, "alpha"));
        Assert.Equal(HttpStatusCode.Forbidden, await RenameAsync(maintainer, "beta"));
        Assert.Equal(HttpStatusCode.Forbidden, await IndexAsync(maintainer, "beta"));

        // Administrator-only operations.
        Assert.Equal(HttpStatusCode.Forbidden, (await maintainer.PostAsJsonAsync("/api/v1/manage/projects", new { id = "gamma", name = "gamma" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await maintainer.DeleteAsync("/api/v1/manage/projects/alpha")).StatusCode);
        foreach (var path in new[] { "/api/v1/admin/settings", "/api/v1/admin/users", "/api/v1/admin/permissions", "/api/v1/admin/audit", "/api/v1/admin/oauth-clients" })
            Assert.Equal(HttpStatusCode.Forbidden, (await maintainer.GetAsync(path)).StatusCode);
    }

    private static async Task<HttpStatusCode> ChangeFolderAsync(HttpClient client, string projectId, Action<System.Text.Json.Nodes.JsonObject> change)
    {
        var projects = await client.GetFromJsonAsync<System.Text.Json.Nodes.JsonArray>("/api/v1/manage/projects");
        var project = projects!.OfType<System.Text.Json.Nodes.JsonObject>().Single(p => p["id"]!.GetValue<string>() == projectId);
        change(project["folders"]![0]!.AsObject());
        return (await client.PutAsJsonAsync($"/api/v1/manage/projects/{projectId}", project)).StatusCode;
    }

    [Fact]
    public async Task Maintainers_cannot_change_what_a_folder_reads_or_its_knowledge_scope()
    {
        var (_, maintainer) = await SignedInAsync(Roles.Maintainer, ("alpha", AccessLevel.Manage));
        Assert.Equal(HttpStatusCode.Forbidden, await ChangeFolderAsync(maintainer, "alpha", f => f["kind"] = "Code"));
        Assert.Equal(HttpStatusCode.Forbidden, await ChangeFolderAsync(maintainer, "alpha", f => f["scope"] = "Approved"));
        Assert.Equal(HttpStatusCode.Forbidden, await ChangeFolderAsync(maintainer, "alpha", f => f["respectGitIgnore"] = !f["respectGitIgnore"]!.GetValue<bool>()));
        Assert.Equal(HttpStatusCode.Forbidden, await ChangeFolderAsync(maintainer, "alpha", f => f["gitRef"] = "main"));
        // Exclusions stay a maintainer setting.
        Assert.Equal(HttpStatusCode.OK, await ChangeFolderAsync(maintainer, "alpha", f => f["excludePatterns"] = new System.Text.Json.Nodes.JsonArray("drafts/")));
    }

    [Fact]
    public async Task Readers_cannot_manage_even_with_a_manage_grant()
    {
        var (_, reader) = await SignedInAsync(Roles.Reader, ("alpha", AccessLevel.Manage));
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/v1/projects/alpha")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, await RenameAsync(reader, "alpha"));
        Assert.Equal(HttpStatusCode.Forbidden, await IndexAsync(reader, "alpha"));
        // Folder paths are only shown to callers who can manage.
        var projects = await reader.GetFromJsonAsync<JsonElement>("/api/v1/manage/projects");
        Assert.All(projects.EnumerateArray(), p => Assert.Equal("", p.GetProperty("folders")[0].GetProperty("path").GetString()));
    }

    [Fact]
    public async Task Role_and_wildcard_manage_grants_apply_to_maintainers()
    {
        var (userId, maintainer) = await SignedInAsync(Roles.Maintainer);
        Assert.Equal(HttpStatusCode.Forbidden, await IndexAsync(maintainer, "alpha"));

        var roleGrant = await fixture.GrantAsync("alpha", PrincipalType.Role, Roles.Maintainer, AccessLevel.Manage);
        Assert.Equal(HttpStatusCode.Accepted, await IndexAsync(maintainer, "alpha"));
        Assert.Equal(HttpStatusCode.Forbidden, await IndexAsync(maintainer, "beta"));
        await fixture.RevokeAsync(roleGrant);
        Assert.Equal(HttpStatusCode.Forbidden, await IndexAsync(maintainer, "alpha"));

        var wildcard = await fixture.GrantAsync(ProjectPermission.AllProjects, PrincipalType.User, userId, AccessLevel.Manage);
        Assert.Equal(HttpStatusCode.Accepted, await IndexAsync(maintainer, "beta"));
        await fixture.RevokeAsync(wildcard);
        Assert.Equal(HttpStatusCode.Forbidden, await IndexAsync(maintainer, "beta"));
    }

    [Fact]
    public async Task Run_history_and_diagnostics_are_limited_to_the_callers_projects()
    {
        var (_, maintainer) = await SignedInAsync(Roles.Maintainer, ("alpha", AccessLevel.Manage));
        var runs = await maintainer.GetFromJsonAsync<JsonElement>("/api/v1/manage/runs");
        Assert.NotEmpty(runs.EnumerateArray());
        Assert.All(runs.EnumerateArray(), r => Assert.Equal("alpha", r.GetProperty("projectId").GetString()));
        Assert.Empty((await maintainer.GetFromJsonAsync<JsonElement>("/api/v1/manage/runs?projectId=beta")).EnumerateArray());
        var diagnostics = await maintainer.GetAsync("/api/v1/manage/runs/diagnostics?projectId=beta");
        if (diagnostics.StatusCode == HttpStatusCode.OK)
            Assert.Equal(0, (await diagnostics.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("total").GetInt32());
        else
            Assert.True(diagnostics.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, diagnostics.StatusCode.ToString());
    }

    [Fact]
    public async Task Readers_get_indexing_errors_without_server_paths_and_no_management_run_history()
    {
        var project = "redact-" + Guid.NewGuid().ToString("N")[..6];
        await fixture.CreateIndexedProjectAsync(project, new Dictionary<string, string> { ["a.md"] = "# A\n" });
        var folder = Path.Combine(fixture.Root, "sources", project);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ContextIndex.Modules.Indexing.IIndexingDb>();
            db.IndexRuns.Add(new ContextIndex.Core.Indexing.IndexRun
            {
                ProjectId = project, Status = ContextIndex.Core.Indexing.IndexRunStatus.Failed, QueuedAt = DateTimeOffset.UtcNow.AddMinutes(1),
                FinishedAt = DateTimeOffset.UtcNow.AddMinutes(1), Error = $"Cannot read {folder}{Path.DirectorySeparatorChar}a.md: denied (see C:\\keys\\server.txt)",
                Summary = "Failed in /srv/private/checkout",
            });
            await db.SaveChangesAsync();
        }
        var (_, reader) = await SignedInAsync(Roles.Reader, (project, AccessLevel.Read));
        var status = await reader.GetFromJsonAsync<JsonElement>($"/api/v1/indexing/status?projectId={project}");
        var lastRun = status.GetProperty("projects")[0].GetProperty("lastRun");
        var error = lastRun.GetProperty("error").GetString()!;
        Assert.DoesNotContain(folder, error, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("keys", error, StringComparison.Ordinal);
        Assert.Contains($"<{project}/src>", error, StringComparison.Ordinal);
        Assert.DoesNotContain("/srv/private", lastRun.GetProperty("summary").GetString()!, StringComparison.Ordinal);
        Assert.All(status.GetProperty("recentRuns").EnumerateArray(),
            r => Assert.DoesNotContain("keys", r.TryGetProperty("error", out var runError) ? runError.ToString() : "", StringComparison.Ordinal));
        // The management run history and diagnostics are for managers only.
        Assert.Empty((await reader.GetFromJsonAsync<JsonElement>($"/api/v1/manage/runs?projectId={project}")).EnumerateArray());
        Assert.Equal(0, (await reader.GetFromJsonAsync<JsonElement>($"/api/v1/manage/runs/diagnostics?projectId={project}")).GetProperty("total").GetInt32());

        // Managers see the unredacted error.
        var (_, maintainer) = await SignedInAsync(Roles.Maintainer, (project, AccessLevel.Manage));
        var managed = await maintainer.GetFromJsonAsync<JsonElement>($"/api/v1/indexing/status?projectId={project}");
        Assert.Contains(folder, managed.GetProperty("projects")[0].GetProperty("lastRun").GetProperty("error").GetString()!, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty((await maintainer.GetFromJsonAsync<JsonElement>($"/api/v1/manage/runs?projectId={project}")).EnumerateArray());
    }

    [Fact]
    public async Task A_demoted_administrators_session_cannot_create_or_delete_projects()
    {
        var (id, admin) = await SignedInAsync(Roles.Administrator);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/admin/users")).StatusCode);
        using (var scope = fixture.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<UserService>().UpdateAsync(WebTestFactory.Admin, id, "demoted", null, true, Roles.Reader, CancellationToken.None);
        // The cookie still carries the Administrator role claim until the next security-stamp validation: the services
        // decide from the database.
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync("/api/v1/manage/projects", new { id = "gamma", name = "gamma" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.DeleteAsync("/api/v1/manage/projects/beta")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/v1/admin/oauth-clients")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, await RenameAsync(admin, "alpha"));
        Assert.Equal(HttpStatusCode.OK, (await fixture.CreateKeyClient(await fixture.CreateKeyAsync(await fixture.EnsureAdminAsync())).GetAsync("/api/v1/projects/beta")).StatusCode);
    }

    [Fact]
    public async Task Ui_administration_actions_recheck_the_administrator_role_in_the_database()
    {
        var name = "ui-admin-" + Guid.NewGuid().ToString("N")[..8];
        var id = await fixture.CreateUserAsync(name, Roles.Administrator);
        using var circuit = fixture.Services.CreateScope();
        var services = circuit.ServiceProvider;
        // The circuit's principal (from the cookie at connection time) says Administrator.
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, id), new Claim(ClaimTypes.Name, name), new Claim(ClaimTypes.Role, Roles.Administrator),
             new Claim(ContextIndexClaims.AuthMethod, "cookie")], "Identity.Application", ClaimTypes.Name, ClaimTypes.Role));
        ((IHostEnvironmentAuthenticationStateProvider)services.GetRequiredService<AuthenticationStateProvider>())
            .SetAuthenticationState(Task.FromResult(new AuthenticationState(principal)));
        var page = new AdminPageProbe(services.GetRequiredService<UiSession>(), services.GetRequiredService<IServiceScopeFactory>(),
            services.GetRequiredService<IStringLocalizer<SharedResource>>());

        Assert.True((await page.RequireAdministratorAsync()).IsAdministrator);
        Assert.True((await page.CachedScopeAsync()).IsAdministrator); // cached for the circuit

        using (var scope = fixture.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<UserService>().UpdateAsync(WebTestFactory.Admin, id, name, null, true, Roles.Maintainer, CancellationToken.None);
        // Administrative actions do not use the circuit's cached permissions.
        await Assert.ThrowsAsync<AccessDeniedException>(page.RequireAdministratorAsync);
        await Assert.ThrowsAsync<AccessDeniedException>(() => page.QueryAdminAsync((_, _, _) => Task.FromResult(1)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => page.ExecuteAdminAsync((_, _, _) => Task.CompletedTask));
        page.Dispose();
    }

    /// <summary>An administration page as the UI implements it (same base class), exposing the permission checks.</summary>
    private sealed class AdminPageProbe : AppComponentBase
    {
        public AdminPageProbe(UiSession session, IServiceScopeFactory scopes, IStringLocalizer<SharedResource> localizer)
        {
            Session = session;
            ScopeFactory = scopes;
            L = localizer;
        }

        public new Task<AccessScope> RequireAdministratorAsync() => base.RequireAdministratorAsync();
        public Task<AccessScope> CachedScopeAsync() => GetScopeAsync();
        public new Task<T> QueryAdminAsync<T>(Func<IServiceProvider, AccessScope, CancellationToken, Task<T>> action) => base.QueryAdminAsync(action);
        public new Task ExecuteAdminAsync(Func<IServiceProvider, AccessScope, CancellationToken, Task> action) => base.ExecuteAdminAsync(action);
    }
}
