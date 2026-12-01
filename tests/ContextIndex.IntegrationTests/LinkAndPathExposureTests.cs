// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>Folder paths are only shown to managers; links do not reveal unreadable linked projects.</summary>
public sealed class LinkAndPathExposureTests : IClassFixture<LinkAndPathExposureTests.Fixture>
{
    private readonly Fixture fixture;

    public LinkAndPathExposureTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string ReaderName { get; } = "app-reader";

        public async ValueTask InitializeAsync()
        {
            await EnsureAdminAsync();
            await CreateIndexedProjectAsync("payroll", new Dictionary<string, string>
            {
                ["schema.sql"] = "CREATE TABLE dbo.Salaries (Id int NOT NULL PRIMARY KEY, Amount decimal(10,2));\n",
            });
            await CreateIndexedProjectAsync("app", new Dictionary<string, string>
            {
                ["report.sql"] = "CREATE VIEW dbo.SalaryReport AS SELECT Id, Amount FROM dbo.Salaries;\n",
            });
            using (var scope = Services.CreateScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<ProjectService>();
                var app = (await service.GetAsync(Admin, "app"))!;
                app.Links.Add(new ProjectLink { ProjectId = "app", LinkedProjectId = "payroll", Kind = ProjectLinkKind.SharesDatabase });
                await service.UpdateAsync(Admin, app);
            }
            await IndexAsync("app");
            var reader = await CreateUserAsync(ReaderName, Roles.Reader);
            await GrantAsync("app", PrincipalType.User, reader, AccessLevel.Read);
        }
    }

    [Fact]
    public async Task Readers_do_not_see_folder_paths_and_managers_do()
    {
        var reader = await fixture.LoginAsync(fixture.ReaderName, WebTestFactory.UserPassword);
        var projects = await reader.GetFromJsonAsync<JsonElement>("/api/v1/manage/projects");
        var app = Assert.Single(projects.EnumerateArray());
        var folder = app.GetProperty("folders").EnumerateArray().Single();
        Assert.Equal("", folder.GetProperty("path").GetString());
        Assert.Empty(app.GetProperty("links").EnumerateArray());
        Assert.DoesNotContain(fixture.Root, projects.GetRawText().Replace("\\\\", "\\", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);

        var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var all = await admin.GetFromJsonAsync<JsonElement>("/api/v1/manage/projects");
        Assert.All(all.EnumerateArray(), p => Assert.NotEqual("", p.GetProperty("folders")[0].GetProperty("path").GetString()));
    }

    [Fact]
    public async Task Relations_resolved_into_unreadable_linked_projects_are_redacted()
    {
        var adminKey = fixture.CreateKeyClient(await fixture.CreateKeyAsync(await fixture.EnsureAdminAsync()));
        var adminView = await adminKey.GetFromJsonAsync<JsonElement>("/api/v1/entities/details?key=view:dbo.salaryreport");
        var adminEdge = adminView.GetProperty("outgoing").EnumerateArray().First(r => r.GetProperty("otherKey").GetString()!.Contains("salaries", StringComparison.Ordinal));
        Assert.True(adminEdge.GetProperty("crossProject").GetBoolean());

        var readerUser = await fixture.CreateUserAsync(fixture.ReaderName, Roles.Reader);
        var reader = fixture.CreateKeyClient(await fixture.CreateKeyAsync(readerUser));
        var view = await reader.GetFromJsonAsync<JsonElement>("/api/v1/entities/details?key=view:dbo.salaryreport");
        var edges = view.GetProperty("outgoing").EnumerateArray().Where(r => r.GetProperty("otherKey").GetString()!.Contains("salaries", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(edges);
        Assert.All(edges, e =>
        {
            Assert.False(e.GetProperty("crossProject").GetBoolean());
            Assert.Equal("unresolved", e.GetProperty("resolution").GetString());
        });
        var trace = await reader.GetFromJsonAsync<JsonElement>("/api/v1/graph/trace?key=view:dbo.salaryreport&includeUnresolved=true");
        Assert.DoesNotContain("payroll", trace.GetRawText(), StringComparison.Ordinal);
    }
}
