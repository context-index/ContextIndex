// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The per-project embedding API: the projects overview, previews and (bulk) changes are administrator-only with a browser
/// session (CSRF header; API keys, readers and maintainers are denied); creating and updating projects accept a catalog model.
/// </summary>
public sealed class ProjectEmbeddingApiTests(ProjectEmbeddingApiTests.Fixture fixture) : IClassFixture<ProjectEmbeddingApiTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string AdminKey { get; private set; } = "";

        public async ValueTask InitializeAsync()
        {
            var admin = await EnsureAdminAsync();
            await CreateIndexedProjectAsync("pe-alpha", new Dictionary<string, string> { ["guide.md"] = "# Alpha\n\nThe alpha guide explains orders.\n" });
            await CreateIndexedProjectAsync("pe-beta", new Dictionary<string, string> { ["guide.md"] = "# Beta\n\nThe beta guide explains invoices.\n" });
            var maintainer = await CreateUserAsync("pe-maintainer", Roles.Maintainer);
            await GrantAsync("pe-alpha", PrincipalType.User, maintainer, AccessLevel.Manage);
            var reader = await CreateUserAsync("pe-reader", Roles.Reader);
            await GrantAsync("pe-alpha", PrincipalType.User, reader, AccessLevel.Read);
            AdminKey = await CreateKeyAsync(admin);
            InstallFake(ModelCatalog.ArcticEmbedId);
            InstallFake(ModelCatalog.BgeM3Id);
            InstallFake(ModelCatalog.Fp16ModelId);
        }

        /// <summary>Marks a catalog model as installed (files exist; nothing is indexed with them in these tests).</summary>
        private void InstallFake(string modelId)
        {
            using var scope = Services.CreateScope();
            var model = ModelCatalog.Find(modelId)!;
            var directory = Path.Combine(scope.ServiceProvider.GetRequiredService<IDataPaths>().ModelsDirectory, ModelCatalog.SafeDirectoryName(model.Id));
            Directory.CreateDirectory(directory);
            foreach (var file in model.Files) File.WriteAllText(Path.Combine(directory, file.LocalName), "x");
        }

        public Task<HttpClient> AdminAsync() => LoginAsync("admin", AdminPassword);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Overview = "/api/v1/admin/project-embeddings";
    private const string Preview = "/api/v1/admin/project-embeddings/preview";
    private const string Change = "/api/v1/admin/project-embeddings/change";

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement;
    }

    [Fact]
    public async Task Overview_preview_and_change_need_an_administrator_browser_session()
    {
        var anonymous = fixture.CreateClient(new() { AllowAutoRedirect = false });
        var key = fixture.CreateKeyClient(fixture.AdminKey);
        var reader = await fixture.LoginAsync("pe-reader", WebTestFactory.UserPassword);
        var maintainer = await fixture.LoginAsync("pe-maintainer", WebTestFactory.UserPassword);
        var body = new { profileId = "default", projectIds = new[] { "pe-alpha" }, reembed = false };

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Overview, Ct)).StatusCode);
        Assert.True((await key.GetAsync(Overview, Ct)).StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(Overview, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await maintainer.GetAsync(Overview, Ct)).StatusCode);
        foreach (var path in new[] { Preview, Change })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(path, body, Ct)).StatusCode);
            Assert.True((await key.PostAsJsonAsync(path, body, Ct)).StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, path);
            Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(path, body, Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await maintainer.PostAsJsonAsync(path, body, Ct)).StatusCode);
        }

        // A browser session without the CSRF header cannot change anything.
        var noCsrf = await fixture.AdminAsync();
        noCsrf.DefaultRequestHeaders.Remove("X-Requested-With");
        var rejected = await noCsrf.PostAsJsonAsync(Change, body, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, rejected.StatusCode);
        Assert.Contains("CSRF", await rejected.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        var admin = await fixture.AdminAsync();
        var overview = await JsonAsync(await admin.GetAsync(Overview + "?search=pe-", Ct));
        var projects = overview.GetProperty("projects").EnumerateArray().Select(p => p.GetProperty("projectId").GetString()).ToList();
        Assert.Contains("pe-alpha", projects);
        Assert.Contains("pe-beta", projects);
        var alpha = overview.GetProperty("projects").EnumerateArray().First(p => p.GetProperty("projectId").GetString() == "pe-alpha");
        Assert.True(alpha.GetProperty("chunks").GetInt64() > 0);
        Assert.True(alpha.GetProperty("dimensions").GetInt32() > 0);
        Assert.False(string.IsNullOrEmpty(alpha.GetProperty("effectiveProfileId").GetString()));
        var choices = overview.GetProperty("choices").EnumerateArray().ToList();
        Assert.Equal("default", choices[0].GetProperty("key").GetString());
        Assert.Equal("Default", choices[0].GetProperty("kind").GetString());
        // bge-m3 is offered as an installed catalog model - or, when another test of this class already switched a project to it
        // (shared fixture, test order varies), as the profile created from its preset.
        Assert.Contains(choices, c => c.GetProperty("key").GetString() is var key
            && (key == "model:" + ModelCatalog.BgeM3Id || key == "profile:" + ModelCatalog.BgeM3Id) && c.GetProperty("selectable").GetBoolean());
        Assert.Contains(choices, c => c.GetProperty("key").GetString() == "model:" + ModelCatalog.EmbeddingGemmaId && !c.GetProperty("selectable").GetBoolean());
    }

    [Fact]
    public async Task Administrators_preview_and_change_selected_and_all_projects()
    {
        var admin = await fixture.AdminAsync();
        var preview = await JsonAsync(await admin.PostAsJsonAsync(Preview,
            new { embeddingModel = ModelCatalog.BgeM3Id, projectIds = new[] { "pe-beta" } }, Ct));
        Assert.Equal(["pe-beta"], preview.GetProperty("projectIds").EnumerateArray().Select(p => p.GetString()));
        Assert.True(preview.GetProperty("profileWillBeCreated").GetBoolean());
        Assert.True(preview.GetProperty("pendingChunks").GetInt64() > 0);
        Assert.True(preview.GetProperty("estimatedSeconds").GetDouble() > 0);
        Assert.Equal(preview.GetProperty("pendingChunks").GetInt64() * 1024 * 4, preview.GetProperty("estimatedVectorBytes").GetInt64());

        var changed = await JsonAsync(await admin.PostAsJsonAsync(Change,
            new { embeddingModel = ModelCatalog.BgeM3Id, projectIds = new[] { "pe-beta" }, reembed = false }, Ct));
        Assert.Equal("bge-m3", changed.GetProperty("profileId").GetString());
        Assert.True(changed.GetProperty("profileCreated").GetBoolean());
        Assert.Equal(0, changed.GetProperty("queuedRuns").GetInt32());

        // All projects: the confirmation phrase is required.
        var missing = await admin.PostAsJsonAsync(Change, new { useDefault = true, allProjects = true, reembed = false }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Contains("CHANGE ALL", await missing.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        var all = await JsonAsync(await admin.PostAsJsonAsync(Change,
            new { useDefault = true, allProjects = true, keepOwnProfiles = false, reembed = false, confirmation = "CHANGE ALL" }, Ct));
        Assert.Contains("pe-beta", all.GetProperty("changedProjectIds").EnumerateArray().Select(p => p.GetString()));

        var audit = await JsonAsync(await admin.GetAsync("/api/v1/admin/audit?limit=50", Ct));
        Assert.Contains(audit.EnumerateArray(), a => a.GetProperty("action").GetString() == "project.embedding-bulk-changed");
        Assert.Contains(audit.EnumerateArray(), a => a.GetProperty("action").GetString() == "project.embedding-changed" && a.GetProperty("target").GetString() == "pe-beta");
    }

    [Fact]
    public async Task Projects_are_created_and_updated_with_a_catalog_model()
    {
        var admin = await fixture.AdminAsync();
        var created = await admin.PostAsJsonAsync("/api/v1/manage/projects?embeddingModel=" + ModelCatalog.ArcticEmbedId, new { id = "pe-new", name = "New" }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("snowflake-arctic-embed-l-v2.0", (await JsonAsync(created)).GetProperty("embeddingProfileId").GetString());

        var notInstalled = await admin.PostAsJsonAsync("/api/v1/manage/projects?embeddingModel=" + ModelCatalog.EmbeddingGemmaId, new { id = "pe-gemma", name = "Gemma" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, notInstalled.StatusCode);
        Assert.Contains("is not installed", await notInstalled.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        var unknownProfile = await admin.PostAsJsonAsync("/api/v1/manage/projects", new { id = "pe-unknown", name = "Unknown", embeddingProfileId = "nope" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, unknownProfile.StatusCode);

        // Maintainers may pick a model that already has a profile, but cannot create one.
        var maintainer = await fixture.LoginAsync("pe-maintainer", WebTestFactory.UserPassword);
        var projects = await JsonAsync(await maintainer.GetAsync("/api/v1/manage/projects", Ct));
        var alpha = JsonNode.Parse(projects.EnumerateArray().First(p => p.GetProperty("id").GetString() == "pe-alpha").GetRawText())!;
        var denied = await maintainer.PutAsJsonAsync("/api/v1/manage/projects/pe-alpha?embeddingModel=" + ModelCatalog.Fp16ModelId, alpha, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Contains("Only administrators can add a catalog model", await denied.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        var updated = await JsonAsync(await maintainer.PutAsJsonAsync("/api/v1/manage/projects/pe-alpha?embeddingModel=" + ModelCatalog.ArcticEmbedId, alpha, Ct));
        Assert.Equal("snowflake-arctic-embed-l-v2.0", updated.GetProperty("embeddingProfileId").GetString());
        Assert.Single(updated.GetProperty("folders").EnumerateArray());
    }
}
