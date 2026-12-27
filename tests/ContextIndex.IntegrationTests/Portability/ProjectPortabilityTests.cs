// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Portability;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.IntegrationTests.PostgreSql;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Portability;

/// <summary>Project bundles between two installations: export, check, import, without embedding the documents again.</summary>
public sealed class ProjectPortabilityTests
{
    private const string Project = "port-orders";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Server(string? postgres = null) : WebTestFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings => postgres is null ? base.Settings : new Dictionary<string, string?>
        {
            ["ContextIndex:Database:Provider"] = "PostgreSql",
            ["ContextIndex:Database:ConnectionString"] = postgres,
        };

        protected override void ConfigureTestServices(IServiceCollection services) =>
            services.AddSingleton<IEmbeddingProviderFactory, HashEmbeddingProviderFactory>();

        public async Task AddHashProfileAsync(bool isDefault)
        {
            await EnsureAdminAsync();
            using var scope = Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>().SaveAsync(new EmbeddingProfile
            {
                Id = "hash", DisplayName = "Hash", Provider = HashEmbeddingProviderFactory.Id, Model = "hash", Dimensions = 64, IsDefault = isDefault, Enabled = true,
            }, Ct);
        }

        public async Task<T> UseAsync<T>(Func<IServiceProvider, Task<T>> action)
        {
            using var scope = Services.CreateScope();
            return await action(scope.ServiceProvider);
        }

        public Task<ProjectImportPlan> InspectAsync(string bundle, ProjectImportOptions? options = null) =>
            UseAsync(sp => sp.GetRequiredService<ProjectPortabilityService>().InspectAsync(Admin, bundle, options ?? new(), Ct));

        public Task<ProjectImportResult> ImportAsync(string bundle, ProjectImportOptions? options = null) =>
            UseAsync(sp => sp.GetRequiredService<ProjectPortabilityService>().ImportAsync(Admin, bundle, options ?? new(), Ct));

        public Task<KnowledgeCounts> CountAsync(string project) =>
            UseAsync(async sp =>
            {
                var route = await sp.GetRequiredService<StorageCatalog>().RouteAsync(project, Ct);
                using var lease = await sp.GetRequiredService<KnowledgeStorePool>().AcquireAsync(route.Database!, Ct);
                return await lease.Store.CountProjectAsync(project, Ct);
            });
    }

    private static async Task<(Server Source, string Bundle)> ExportAsync(string? postgres = null)
    {
        var source = new Server(postgres);
        await source.AddHashProfileAsync(isDefault: true);
        await source.CreateIndexedProjectAsync(Project, new Dictionary<string, string>
        {
            ["docs/orders.md"] = "# Orders\n\nAn order is shipped after the payment is confirmed.\n",
            ["docs/invoices.md"] = "# Invoices\n\nAn invoice is sent with every shipment.\n",
        });
        var bundle = Path.Combine(source.Root, "orders.ciproject");
        await source.UseAsync(async sp =>
        {
            using var export = await sp.GetRequiredService<ProjectPortabilityService>().ExportAsync(WebTestFactory.Admin, Project, Ct);
            File.Copy(export.File, bundle);
            return true;
        });
        return (source, bundle);
    }

    [Fact]
    public async Task A_bundle_is_imported_with_its_vectors_and_an_unmapped_folder_stays_untouched()
    {
        var (source, bundle) = await ExportAsync();
        await using var first = source;
        await using var target = new Server();
        await target.EnsureAdminAsync();

        // Without a profile of the vector space the vectors cannot be used, and nothing is created.
        var plan = await target.InspectAsync(bundle);
        Assert.Equal(BundleModelStates.Unavailable, plan.ModelState);
        await Assert.ThrowsAsync<ProjectBundleException>(() => target.ImportAsync(bundle));

        await target.AddHashProfileAsync(isDefault: false);
        plan = await target.InspectAsync(bundle);
        Assert.Equal(BundleModelStates.Compatible, plan.ModelState);
        Assert.True(plan.Ready);
        Assert.True(plan.NeedsMapping);

        var result = await target.ImportAsync(bundle);
        Assert.True(result.VectorsKept);
        Assert.Equal(["src"], result.UnmappedFolders);
        var before = await source.CountAsync(Project);
        var after = await target.CountAsync(Project);
        Assert.Equal(before.Documents, after.Documents);
        Assert.Equal(before.DocumentFingerprint, after.DocumentFingerprint);
        Assert.Equal(before.EmbeddingsByModel, after.EmbeddingsByModel);
        Assert.NotEmpty(after.EmbeddingsByModel);

        // An indexing run does not read or delete the documents of the unmapped folder.
        await target.IndexAsync(Project);
        Assert.Equal(before.Documents, (await target.CountAsync(Project)).Documents);

        var folder = await target.UseAsync(sp => sp.GetRequiredService<IProjectsDb>().SourceFolders.AsNoTracking().SingleAsync(f => f.ProjectId == Project, Ct));
        Assert.False(folder.Enabled);
        var actions = await target.UseAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.Select(a => a.Action).ToListAsync(Ct));
        Assert.Contains("project.imported", actions);
        Assert.Contains("project.import-failed", actions);
        Assert.Contains("project.import-checked", actions);

        // The id is taken now.
        Assert.True((await target.InspectAsync(bundle)).ProjectExists);
    }

    [Fact]
    public async Task Enabling_an_unmapped_folder_is_checked_like_a_location_change()
    {
        var (source, bundle) = await ExportAsync();
        await using var first = source;
        await using var target = new Server();
        await target.EnsureAdminAsync();
        await target.AddHashProfileAsync(isDefault: false);
        await target.ImportAsync(bundle);

        var project = await target.UseAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(Server.Admin, Project, Ct)) ?? throw new InvalidOperationException();
        var folder = project.Folders.Single(f => !f.Enabled);
        Assert.True(folder.Path.Length > 0);
        folder.Enabled = true;

        // A maintainer may enable/disable folders, but turning on this one needs an administrator: its path came from the bundle,
        // unchecked while disabled (it is not read), so enabling it is itself a location change even though the path field is unchanged.
        var maintainer = new AccessScope { IsAuthenticated = true, UserId = "maint", DisplayName = "maint", CanManageAll = true };
        await Assert.ThrowsAsync<AccessDeniedException>(
            () => target.UseAsync(sp => sp.GetRequiredService<ProjectService>().UpdateAsync(maintainer, project, Ct)));

        var updated = await target.UseAsync(sp => sp.GetRequiredService<ProjectService>().UpdateAsync(Server.Admin, project, Ct));
        Assert.True(updated.Folders.Single(f => f.Id == folder.Id).Enabled);
    }

    [Fact]
    public async Task A_mapped_folder_keeps_its_vectors_and_reembedding_leaves_them_out()
    {
        var (source, bundle) = await ExportAsync();
        await using var first = source;
        await using var target = new Server();
        await target.AddHashProfileAsync(isDefault: true);
        var folder = Path.Combine(target.Root, "sources", "copy");
        Directory.CreateDirectory(Path.Combine(folder, "docs"));
        foreach (var file in Directory.GetFiles(Path.Combine(source.Root, "sources", Project, "docs")))
            File.Copy(file, Path.Combine(folder, "docs", Path.GetFileName(file)));
        var mapping = new Dictionary<string, string> { ["src"] = folder };

        var result = await target.ImportAsync(bundle, new ProjectImportOptions { Folders = mapping });
        Assert.Empty(result.UnmappedFolders);
        var imported = await target.CountAsync(Project);
        var run = await target.IndexAsync(Project);
        Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        Assert.Equal(0, run.ChunksEmbedded);
        var indexed = await target.CountAsync(Project);
        Assert.Equal(imported.Documents, indexed.Documents);
        Assert.Equal(imported.EmbeddingsByModel, indexed.EmbeddingsByModel);

        var second = await target.ImportAsync(bundle, new ProjectImportOptions { ProjectId = "port-copy", Reembed = true });
        Assert.False(second.VectorsKept);
        Assert.Empty((await target.CountAsync("port-copy")).EmbeddingsByModel);
    }

    /// <summary>The bundle is the same SQLite format whatever database the project is in, on both sides.</summary>
    [PostgresFact]
    public async Task A_project_in_postgresql_is_imported_into_sqlite_and_into_postgresql()
    {
        var server = Environment.GetEnvironmentVariable(PostgresTestDatabase.EnvironmentVariable)!;
        var names = new List<string>();
        async Task<string> DatabaseAsync()
        {
            var name = await PostgresTestServer.CreateDatabaseAsync(server, "port", Ct);
            names.Add(name);
            return new Npgsql.NpgsqlConnectionStringBuilder(server) { Database = name }.ConnectionString;
        }

        try
        {
            var (source, bundle) = await ExportAsync(await DatabaseAsync());
            await using var first = source;
            var before = await source.CountAsync(Project);
            foreach (var postgres in new[] { null, await DatabaseAsync() })
            {
                await using var target = new Server(postgres);
                await target.AddHashProfileAsync(isDefault: true);
                var result = await target.ImportAsync(bundle);
                Assert.True(result.VectorsKept);
                var after = await target.CountAsync(Project);
                Assert.Equal(before.Documents, after.Documents);
                Assert.Equal(before.DocumentFingerprint, after.DocumentFingerprint);
                Assert.Equal(before.EmbeddingsByModel, after.EmbeddingsByModel);
            }
        }
        finally
        {
            foreach (var name in names) await PostgresTestServer.DropDatabaseAsync(server, name);
        }
    }

    [Fact]
    public async Task A_changed_bundle_is_refused()
    {
        var (source, bundle) = await ExportAsync();
        await using var first = source;
        using (var zip = ZipFile.Open(bundle, ZipArchiveMode.Update))
        {
            var entry = zip.GetEntry(ProjectBundleFile.DataEntry)!;
            using var stream = entry.Open();
            stream.Position = stream.Length - 1;
            var last = stream.ReadByte();
            stream.Position = stream.Length - 1;
            stream.WriteByte((byte)(last ^ 0xff));
        }
        var error = await Assert.ThrowsAsync<ProjectBundleException>(() => source.InspectAsync(bundle));
        Assert.Equal(ProjectBundleException.Damaged, error.Code);

        var text = Path.Combine(source.Root, "not-a-bundle.ciproject");
        await File.WriteAllTextAsync(text, "hello", Ct);
        error = await Assert.ThrowsAsync<ProjectBundleException>(() => source.InspectAsync(text));
        Assert.Equal(ProjectBundleException.Invalid, error.Code);
    }

    [Fact]
    public async Task The_api_exports_checks_and_imports_for_administrators_only()
    {
        var (source, _) = await ExportAsync();
        await using var first = source;
        var admin = await source.EnsureAdminAsync();
        await source.CreateUserAsync("port-reader", Roles.Reader);
        var reader = await source.LoginAsync("port-reader", WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync($"/api/v1/manage/projects/{Project}/export", Ct)).StatusCode);

        var client = source.CreateKeyClient(await source.CreateScopedKeyAsync(admin, [ApiKeyScopes.Admin]));
        var export = await client.GetAsync($"/api/v1/manage/projects/{Project}/export", Ct);
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        var bytes = await export.Content.ReadAsByteArrayAsync(Ct);

        MultipartFormDataContent Form() => new() { { new ByteArrayContent(bytes), "bundle", "orders.ciproject" }, { new StringContent("port-api"), "projectId" } };
        var check = await client.PostAsync("/api/v1/manage/project-bundles/inspect", Form(), Ct);
        Assert.Equal(HttpStatusCode.OK, check.StatusCode);
        Assert.Equal("compatible", JsonDocument.Parse(await check.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("modelState").GetString());
        var import = await client.PostAsync("/api/v1/manage/project-bundles/import", Form(), Ct);
        Assert.True(import.StatusCode == HttpStatusCode.Created, await import.Content.ReadAsStringAsync(Ct));
        var again = await client.PostAsync("/api/v1/manage/project-bundles/import", Form(), Ct);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }
}
