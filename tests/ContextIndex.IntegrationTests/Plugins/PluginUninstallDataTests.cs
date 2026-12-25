// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.Plugins.Data;
using ContextIndex.Plugins.Signing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>Removing a plugin with a choice about its data: the listing, keeping it (a reinstall finds it) and deleting it, kind by kind.</summary>
public sealed class PluginUninstallDataTests : IAsyncLifetime
{
    private const string Id = "acme.uninstall";
    private const string Other = "acme.other";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private PackageWebFactory factory = null!;
    private HttpClient admin = null!;

    public async ValueTask InitializeAsync() => await StartAsync(null);

    public async ValueTask DisposeAsync()
    {
        admin.Dispose();
        await factory.DisposeAsync();
    }

    private async Task StartAsync(string? root)
    {
        factory = new PackageWebFactory(root: root);
        await factory.EnsureAdminAsync();
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
    }

    private async Task InstallAndApproveAsync(byte[] package, string id)
    {
        var content = new ByteArrayContent(package);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.contextindex.plugin-package");
        var upload = await admin.PostAsync("/api/v1/admin/plugins/packages?fileName=test.cipkg", content, Ct);
        Assert.True(upload.StatusCode == HttpStatusCode.OK, await upload.Content.ReadAsStringAsync(Ct));
        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct);
        var plugin = overview.GetProperty("plugins").EnumerateArray()
            .Single(p => p.GetProperty("expectedPluginId").GetString() == id && p.GetProperty("fileOnDisk").GetBoolean());
        var approval = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path = plugin.GetProperty("path").GetString(), sha256 = plugin.GetProperty("sha256").GetString(),
            manifestSha256 = plugin.GetProperty("manifestSha256").GetString(), confirmPluginId = id,
        }, Ct);
        Assert.True(approval.StatusCode == HttpStatusCode.OK, await approval.Content.ReadAsStringAsync(Ct));
    }

    private Task InstallLinesAsync() => InstallAndApproveAsync(TestPackages.LinesPackage(Id, "1.0.0", "v1:"), Id);

    private string ProtectedFile(string plugin) => Path.Combine(factory.DataDirectory, "plugin-data", plugin, "protected", "token.bin");

    /// <summary>One item of every kind (except the indexed documents) for a plugin.</summary>
    private async Task SeedAsync(string plugin)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var now = DateTimeOffset.UtcNow;
        db.PluginData.Add(new PluginDataRecord { PluginId = plugin, Collection = "c", Key = "k", Value = [1, 2, 3], Size = 3, Sha256 = "x", CreatedAt = now, UpdatedAt = now });
        db.PluginProtectedValues.Add(new PluginProtectedEntry { PluginId = plugin, Key = "token", Value = "AAAA" });
        db.PluginCredentials.Add(new PluginCredentialEntry { PluginId = plugin, Name = "api", ProtectedValue = "AAAA", UpdatedBy = "test" });
        db.PluginPermissionGrants.Add(new PluginPermissionGrant { PluginId = plugin, PermissionId = "capability:test", Granted = true, DecidedBy = "test" });
        db.PluginLicenses.Add(new PluginLicenseFile { PluginId = plugin, Content = "{}", Sha256 = "x", UploadedBy = "test" });
        await db.SaveChangesAsync(Ct);
        Directory.CreateDirectory(Path.GetDirectoryName(ProtectedFile(plugin))!);
        await File.WriteAllBytesAsync(ProtectedFile(plugin), [1], Ct);
    }

    private async Task<Dictionary<string, long>> CountsAsync(string plugin)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        return new()
        {
            ["data-store"] = await db.PluginData.CountAsync(d => d.PluginId == plugin, Ct),
            ["protected-store"] = await db.PluginProtectedValues.CountAsync(v => v.PluginId == plugin, Ct) + (File.Exists(ProtectedFile(plugin)) ? 1 : 0),
            ["credentials"] = await db.PluginCredentials.CountAsync(c => c.PluginId == plugin, Ct),
            ["permissions"] = await db.PluginPermissionGrants.CountAsync(g => g.PluginId == plugin, Ct),
            ["licence"] = await db.PluginLicenses.CountAsync(l => l.PluginId == plugin && l.RemovedAt == null, Ct),
        };
    }

    private async Task<Dictionary<string, long>> ListingAsync(string plugin)
    {
        var preview = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/admin/plugins/packages/{plugin}/data", Ct);
        return preview.GetProperty("data").EnumerateArray().ToDictionary(d => d.GetProperty("kind").GetString()!, d => d.GetProperty("count").GetInt64());
    }

    [Fact]
    public async Task Data_that_is_not_selected_stays_and_a_reinstall_finds_it()
    {
        await InstallLinesAsync();
        await SeedAsync(Id);
        var listing = await ListingAsync(Id);
        Assert.Equal(1, listing["data-store"]);
        Assert.Equal(1, listing["protected-store"]); // The file and the row of one key.
        Assert.Equal(1, listing["credentials"]);
        Assert.Equal(1, listing["permissions"]);
        Assert.Equal(1, listing["licence"]);
        Assert.False(listing.ContainsKey("indexed-documents")); // No source connector.
        var before = await CountsAsync(Id);

        var removed = await admin.DeleteAsync($"/api/v1/admin/plugins/packages/{Id}", Ct);
        Assert.True(removed.StatusCode == HttpStatusCode.OK, await removed.Content.ReadAsStringAsync(Ct));
        Assert.Empty((await removed.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("deleted").EnumerateArray());
        Assert.Equal(before, await CountsAsync(Id));
        Assert.Empty(await factory.AuditAsync(PluginUninstallService.DeletedAction));

        await InstallLinesAsync();
        Assert.Equal(listing, await ListingAsync(Id));
    }

    [Fact]
    public async Task Selected_data_is_deleted_audited_per_kind_and_a_reinstall_starts_fresh()
    {
        await InstallLinesAsync();
        await SeedAsync(Id);
        await SeedAsync(Other);
        var other = await CountsAsync(Other);

        var removed = await admin.DeleteAsync(
            $"/api/v1/admin/plugins/packages/{Id}?delete=data-store&delete=protected-store&delete=credentials&delete=permissions&delete=licence&confirm={Id}", Ct);
        Assert.True(removed.StatusCode == HttpStatusCode.OK, await removed.Content.ReadAsStringAsync(Ct));
        var result = await removed.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Empty(result.GetProperty("failed").EnumerateArray());
        Assert.Equal(5, result.GetProperty("deleted").GetArrayLength());

        Assert.All(await CountsAsync(Id), pair => Assert.Equal(0, pair.Value));
        Assert.False(Directory.Exists(Path.Combine(factory.DataDirectory, "plugin-data", Id)));
        Assert.Equal(other, await CountsAsync(Other));
        var audit = await factory.AuditAsync(PluginUninstallService.DeletedAction);
        Assert.Equal(5, audit.Count);
        Assert.All(audit, entry => Assert.True(entry.Success));
        Assert.Contains(audit, entry => entry.Details!.Contains("data: data-store; items: 1", StringComparison.Ordinal));

        await InstallLinesAsync();
        Assert.All(await ListingAsync(Id), pair => Assert.Equal(0, pair.Value));
    }

    [Theory]
    [InlineData("delete=data-store")]
    [InlineData("delete=data-store&confirm=acme.other")]
    [InlineData("delete=everything&confirm=acme.uninstall")]
    public async Task A_deletion_without_the_typed_id_or_with_an_unknown_kind_removes_nothing(string query)
    {
        await InstallLinesAsync();
        await SeedAsync(Id);
        var before = await CountsAsync(Id);

        var response = await admin.DeleteAsync($"/api/v1/admin/plugins/packages/{Id}?{query}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, await CountsAsync(Id));
        Assert.True(Directory.Exists(Path.Combine(factory.Plugins, Id)));
    }

    [Fact]
    public async Task The_indexed_documents_of_a_connectors_folders_are_deleted_only_when_selected()
    {
        const string connector = "acme.reader";
        const string source = """
            using System.Threading;
            using System.Threading.Tasks;
            using ContextIndex.Core.Plugins;
            using ContextIndex.Core.Projects;

            namespace Acme;

            public sealed class ReaderPlugin : IContextIndexPlugin
            {
                public string Id => "acme.reader";
                public string DisplayName => "Reader";
                public string Version => "1.0.0";
                public void Register(IPluginRegistration registration) => registration.AddSourceConnector(new ReaderConnector());
            }

            public sealed class ReaderConnector : ISourceConnector
            {
                public string Id => "reader";
                public string DisplayName => "Reader";
                public int Priority => 1000;
                public bool CanHandle(SourceFolder folder) => folder.IncludeExtensions.Contains(".lines");
                public Task<SourceSnapshot> ScanAsync(SourceFolder folder, SourceScanOptions options, CancellationToken cancellationToken) =>
                    throw new System.NotSupportedException();
                public Task<byte[]> ReadAsync(SourceFolder folder, SourceEntry entry, CancellationToken cancellationToken) =>
                    throw new System.NotSupportedException();
            }
            """;
        var manifest = TestPackages.Manifest(connector, "1.0.0").Replace("content-analyzer", "source-connector", StringComparison.Ordinal)
            .Replace("\"requiresRestart\": false", "\"requiresRestart\": true", StringComparison.Ordinal);
        await factory.CreateLinesProjectAsync("read", ".lines", "alpha\n");
        Assert.Equal(Core.Indexing.IndexRunStatus.Succeeded, (await factory.IndexAsync("read")).Status);
        await InstallAndApproveAsync(TestPackages.Pack(new Dictionary<string, byte[]>
        {
            ["Acme.Lines.dll"] = TestPackages.Compile("Acme.Lines", source),
            [PluginPackageArchive.ManifestFileName] = Encoding.UTF8.GetBytes(manifest),
        }), connector);
        // A source connector is loaded at the next start.
        var root = factory.Root;
        factory.KeepRoot = true;
        admin.Dispose();
        await factory.DisposeAsync();
        await StartAsync(root);
        Assert.Equal(1, (await ListingAsync(connector))["indexed-documents"]);

        var removed = await admin.DeleteAsync($"/api/v1/admin/plugins/packages/{connector}?delete=indexed-documents&confirm={connector}", Ct);
        Assert.True(removed.StatusCode == HttpStatusCode.OK, await removed.Content.ReadAsStringAsync(Ct));

        using var scope = factory.Services.CreateScope();
        var folder = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().SourceFolders.AsNoTracking().SingleAsync(Ct);
        Assert.Null(folder.LastIndexedAt);
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<IKnowledgeIndexWriter>().GetDocumentStatesAsync(folder.ProjectId, folder.Id, Ct));
    }
}
