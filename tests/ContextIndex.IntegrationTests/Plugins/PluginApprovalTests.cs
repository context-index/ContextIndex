// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.IntegrationTests.OAuth;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>A web host whose plugins directory contains the sample Protocol Buffers plugin.</summary>
public class PluginWebFactory : WebTestFactory
{
    public const string PluginPath = "proto/ContextIndex.Samples.ProtoAnalyzer.dll";
    public const string ProtoFile = """
        syntax = "proto3";
        package shop;

        message OrderRequest {
          string id = 1;
        }

        message Order {
          string id = 1;
        }

        service OrderService {
          rpc GetOrder (OrderRequest) returns (Order);
        }
        """;

    private readonly Dictionary<string, string?> settings;

    public PluginWebFactory(bool enabled = true, string? approvedByConfiguration = null, bool requireTrustedSignature = false)
    {
        settings = new Dictionary<string, string?> { ["ContextIndex:Plugins:Enabled"] = enabled ? "true" : "false" };
        if (requireTrustedSignature) settings["ContextIndex:Plugins:Signing:RequireTrustedSignature"] = "true";
        if (approvedByConfiguration is not null) settings["ContextIndex:Plugins:ApprovedSha256:0"] = approvedByConfiguration;
        Sample = SampleAssembly();
        if (Sample is null) return;
        var target = Path.Combine(DataDirectory, "plugins", "proto");
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(Sample)!, "ContextIndex.Samples.ProtoAnalyzer.*"))
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
    }

    /// <summary>The built sample plugin (null when the sample was not built).</summary>
    public string? Sample { get; }

    public string PluginFile => Path.Combine(DataDirectory, "plugins", "proto", "ContextIndex.Samples.ProtoAnalyzer.dll");

    protected override IReadOnlyDictionary<string, string?> Settings => settings;

    public static string? SampleAssembly()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        if (root is null) return null;
        var bin = Path.Combine(root, "samples", "ContextIndex.Samples.ProtoAnalyzer", "bin");
        return Directory.Exists(bin)
            ? Directory.EnumerateFiles(bin, "ContextIndex.Samples.ProtoAnalyzer.dll", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
            : null;
    }

    /// <summary>Creates a project whose code folder includes .proto files.</summary>
    public async Task CreateProtoProjectAsync(string id)
    {
        var folder = Path.Combine(Root, "sources", id);
        Directory.CreateDirectory(Path.Combine(folder, "api"));
        await File.WriteAllTextAsync(Path.Combine(folder, "api", "orders.proto"), ProtoFile);
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ProjectService>().CreateAsync(Admin, new Project
        {
            Id = id, Name = id, IndexingMode = IndexingMode.Manual,
            Folders = [new SourceFolder { Name = "src", Path = folder, Kind = SourceKind.Code, GitMode = GitMode.None, IncludeExtensions = [".proto"] }],
        });
    }

    public async Task<List<string>> AuditActionsAsync()
    {
        using var scope = Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            // Successful actions only: refused requests are audited as failures too (the endpoint guard).
            .Where(a => a.Action.StartsWith("plugin.") && a.Success).OrderBy(a => a.Id).Select(a => a.Action).ToListAsync();
    }
}

public sealed class DisabledPluginWebFactory() : PluginWebFactory(enabled: false);

/// <summary>Approval through the administration API: dynamic activation, revocation, integrity and access control.</summary>
public sealed class PluginApprovalTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private PluginWebFactory factory = null!;
    private HttpClient admin = null!;

    public async ValueTask InitializeAsync()
    {
        factory = new PluginWebFactory();
        if (factory.Sample is null) return;
        await factory.EnsureAdminAsync();
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
    }

    public async ValueTask DisposeAsync()
    {
        admin?.Dispose();
        await factory.DisposeAsync();
    }

    private async Task<JsonElement> OverviewAsync()
    {
        var response = await admin.GetAsync("/api/v1/admin/plugins", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static JsonElement Plugin(JsonElement overview, string path = PluginWebFactory.PluginPath) =>
        overview.GetProperty("plugins").EnumerateArray().Single(p => p.GetProperty("path").GetString() == path && p.GetProperty("fileOnDisk").GetBoolean());

    private Task<HttpResponseMessage> ApproveAsync(JsonElement plugin, string? confirm = null, HttpClient? client = null, string? path = null) =>
        (client ?? admin).PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path = path ?? plugin.GetProperty("path").GetString(),
            sha256 = plugin.GetProperty("sha256").GetString(),
            manifestSha256 = plugin.GetProperty("manifestSha256").GetString(),
            confirmPluginId = confirm ?? plugin.GetProperty("expectedPluginId").GetString(),
            note = "reviewed in TICKET-1",
        }, Ct);

    private async Task<IReadOnlyList<string>> ProtoEntitiesAsync()
    {
        var response = await admin.GetFromJsonAsync<JsonElement>("/api/v1/entities?name=Order&kind=class&kind=service&project=shop&pageSize=50", Ct);
        return response.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("name").GetString()!).Order(StringComparer.Ordinal).ToList();
    }

    private IReadOnlyList<AnalyzerDescriptor> Analyzers() => factory.Services.GetRequiredService<AnalyzerRegistry>().Describe();

    [Fact]
    public async Task Lifecycle_reads_compatible_cached_offers_and_keeps_approval_as_the_next_step()
    {
        Assert.SkipWhen(this.factory.Sample is null, "Sample plugin not built.");
        await using var scope = this.factory.Services.CreateAsyncScope();
        var options = scope.ServiceProvider.GetRequiredService<ContextIndexOptions>();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var store = scope.ServiceProvider.GetRequiredService<CloudStateStore>();
        var entry = new CloudCatalogPlugin
        {
            Id = "sample-proto", Version = "99.0.0",
            Package = new CloudCatalogPackage(null, CloudClient.HostVersion, 0, null),
        };
        var catalog = new CloudCatalogState { HostVersion = CloudClient.HostVersion, Plugins = [entry] };
        options.Commerce.Enabled = true;
        await store.WriteCatalogAsync(db, catalog, "admin", Ct);
        const string url = "/api/v1/admin/plugins/sample-proto/lifecycle";
        var lifecycle = await this.admin.GetFromJsonAsync<JsonElement>(url, Ct);
        Assert.Equal("99.0.0", lifecycle.GetProperty("updateVersion").GetString());
        Assert.Equal("approve", lifecycle.GetProperty("nextStep").GetString());
        await store.WriteCatalogAsync(db, catalog with { HostVersion = "0.0.1" }, "admin", Ct);
        lifecycle = await this.admin.GetFromJsonAsync<JsonElement>(url, Ct);
        Assert.False(lifecycle.TryGetProperty("updateVersion", out _));
    }

    [Fact]
    public async Task Unsigned_plugins_copied_into_the_folder_cannot_be_approved_when_trusted_signatures_are_required()
    {
        await using var trustedOnly = new PluginWebFactory(requireTrustedSignature: true);
        Assert.SkipWhen(trustedOnly.Sample is null, "Sample plugin not built.");
        await trustedOnly.EnsureAdminAsync();
        using var client = await trustedOnly.LoginAsync("admin", WebTestFactory.AdminPassword);
        var overview = await (await client.GetAsync("/api/v1/admin/plugins", Ct)).Content.ReadFromJsonAsync<JsonElement>(Ct);
        var plugin = Plugin(overview);
        var refused = await ApproveAsync(plugin, client: client);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains(ContextIndex.Core.Text.ServiceMessages.PluginFirstPartyRequired, await refused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Empty(trustedOnly.Services.GetRequiredService<PluginRuntime>().Describe());
    }

    [Fact]
    public async Task Approving_activates_the_analyzer_without_a_restart_and_revoking_deactivates_it()
    {
        Assert.SkipWhen(factory.Sample is null, "Sample plugin not built.");
        await factory.CreateProtoProjectAsync("shop");

        // Discovered with its hash and the id read from the metadata; nothing of the plugin is loaded.
        var plugin = Plugin(await OverviewAsync());
        Assert.Equal("not-approved", plugin.GetProperty("status").GetString());
        Assert.Equal(PluginLoader.Hash(factory.Sample!), plugin.GetProperty("sha256").GetString());
        Assert.Equal("sample-proto", plugin.GetProperty("expectedPluginId").GetString());
        Assert.Equal("Protocol Buffers (sample plugin)", plugin.GetProperty("displayName").GetString());
        Assert.True(plugin.GetProperty("canApprove").GetBoolean());
        Assert.Contains(plugin.GetProperty("dependencies").EnumerateArray(), d => d.GetProperty("path").GetString() == "proto/ContextIndex.Samples.ProtoAnalyzer.pdb");
        Assert.DoesNotContain(Analyzers(), a => a.Id == "proto");
        Assert.Empty(factory.Services.GetRequiredService<PluginRuntime>().Describe());
        var before = await factory.IndexAsync("shop");
        Assert.Equal(IndexRunStatus.Succeeded, before.Status);
        Assert.Empty(await ProtoEntitiesAsync());

        using var unsignedReview = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path = plugin.GetProperty("path").GetString(), sha256 = plugin.GetProperty("sha256").GetString(),
            manifestSha256 = plugin.GetProperty("manifestSha256").GetString(), reviewed = true,
        }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, unsignedReview.StatusCode);
        Assert.Contains("confirmPluginId", await unsignedReview.Content.ReadAsStringAsync(Ct));

        // The plugin id must be typed exactly.
        var wrong = await ApproveAsync(plugin, confirm: "sample");
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Contains("confirmPluginId", await wrong.Content.ReadAsStringAsync(Ct));

        var approved = await ApproveAsync(plugin);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var result = await approved.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("activated", result.GetProperty("outcome").GetString());
        Assert.True(result.GetProperty("reindexRecommended").GetBoolean());
        Assert.Equal("active", result.GetProperty("plugin").GetProperty("status").GetString());
        Assert.Equal("database", result.GetProperty("plugin").GetProperty("approvalSource").GetString());
        Assert.Equal(["content-analyzer:proto"], result.GetProperty("plugin").GetProperty("contributions").EnumerateArray().Select(c => c.GetString()));
        var registered = Assert.Single(Analyzers(), a => a.Id == "proto");
        Assert.Equal("plugin:sample-proto", registered.Origin);

        // The next (incremental) run re-analyzes the unchanged .proto file with the new analyzer: no restart, no full rebuild.
        var after = await factory.IndexAsync("shop");
        Assert.Equal(IndexRunStatus.Succeeded, after.Status);
        Assert.Equal(1, after.FilesChanged);
        Assert.Equal(["Order", "OrderRequest", "OrderService"], await ProtoEntitiesAsync());

        var overview = await OverviewAsync();
        var approval = Assert.Single(overview.GetProperty("approvals").EnumerateArray());
        Assert.Equal("database", approval.GetProperty("source").GetString());
        Assert.Equal("admin", approval.GetProperty("approvedBy").GetString());
        Assert.Equal("reviewed in TICKET-1", approval.GetProperty("note").GetString());
        Assert.Equal(plugin.GetProperty("manifestSha256").GetString(), approval.GetProperty("manifestSha256").GetString());
        Assert.Contains(approval.GetProperty("dependencies").EnumerateArray(), d => d.GetProperty("path").GetString()!.EndsWith(".pdb", StringComparison.Ordinal));
        var duplicate = await ApproveAsync(plugin);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        // Revoke: new runs no longer use the analyzer and the load context is unloaded.
        var sha = plugin.GetProperty("sha256").GetString();
        var revoked = await admin.DeleteAsync($"/api/v1/admin/plugins/approvals/{sha}", Ct);
        Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
        var revokeResult = await revoked.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("deactivated", revokeResult.GetProperty("outcome").GetString());
        Assert.Equal("not-approved", revokeResult.GetProperty("plugin").GetProperty("status").GetString());
        Assert.DoesNotContain(Analyzers(), a => a.Id == "proto");
        var withoutPlugin = await factory.IndexAsync("shop");
        Assert.Equal(1, withoutPlugin.FilesChanged);
        Assert.Empty(await ProtoEntitiesAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/v1/admin/plugins/approvals/{sha}", Ct)).StatusCode);

        var runtime = factory.Services.GetRequiredService<PluginRuntime>();
        // Unloading a collectible load context completes only after the garbage collector has released every reference;
        // slow CI runners need more than a few collections, so wait up to 20 seconds with full blocking collections.
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (runtime.Describe(sha!)?.UnloadPending == true && DateTime.UtcNow < deadline)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true);
            await Task.Delay(100, Ct);
        }
        Assert.False(runtime.Describe(sha!)!.UnloadPending, "The plugin's load context was not unloaded.");

        Assert.Equal(["plugin.approved", "plugin.loaded", "plugin.revoked", "plugin.unloaded"], await factory.AuditActionsAsync());
    }

    [Fact]
    public async Task Changed_files_are_not_loaded_and_need_a_new_approval()
    {
        Assert.SkipWhen(factory.Sample is null, "Sample plugin not built.");
        var plugin = Plugin(await OverviewAsync());
        Assert.Equal(HttpStatusCode.OK, (await ApproveAsync(plugin)).StatusCode);

        // A file added to the package (an unapproved dependency) makes the package differ from the approval.
        var helper = Path.Combine(Path.GetDirectoryName(factory.PluginFile)!, "Helper.dll");
        await File.WriteAllBytesAsync(helper, Encoding.UTF8.GetBytes("not a real library"), Ct);
        var changed = Plugin(await OverviewAsync());
        Assert.Equal("changed", changed.GetProperty("status").GetString());
        Assert.Contains("added proto/Helper.dll", changed.GetProperty("statusDetail").GetString());
        var dependency = Assert.Single(changed.GetProperty("dependencies").EnumerateArray(), d => d.GetProperty("path").GetString() == "proto/Helper.dll");
        Assert.False(dependency.GetProperty("approved").GetBoolean());
        // Approving with the hashes shown before the change is rejected: the administrator must review the new state.
        Assert.Equal(HttpStatusCode.Conflict, (await ApproveAsync(plugin)).StatusCode);
        File.Delete(helper);
        Assert.Equal("active", Plugin(await OverviewAsync()).GetProperty("status").GetString());

        // A modified main assembly is a different plugin: not loaded under the old approval.
        var revoke = await admin.DeleteAsync($"/api/v1/admin/plugins/approvals/{plugin.GetProperty("sha256").GetString()}", Ct);
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ApproveAsync(plugin)).StatusCode);
        var bytes = await File.ReadAllBytesAsync(factory.PluginFile, Ct);
        bytes[^1] ^= 0xFF;
        await File.WriteAllBytesAsync(factory.PluginFile, bytes, Ct);
        var modified = Plugin(await OverviewAsync());
        Assert.Equal("changed", modified.GetProperty("status").GetString());
        Assert.NotEqual(plugin.GetProperty("sha256").GetString(), modified.GetProperty("sha256").GetString());
        Assert.True(modified.GetProperty("canApprove").GetBoolean());
        // The previously loaded bytes stay active (they were verified); the changed file on disk is listed separately.
        var orphan = (await OverviewAsync()).GetProperty("plugins").EnumerateArray().Single(p => !p.GetProperty("fileOnDisk").GetBoolean());
        Assert.Equal(plugin.GetProperty("sha256").GetString(), orphan.GetProperty("sha256").GetString());

        // Approving the new version supersedes the old approval: the old version is unloaded, the new one activated.
        var upgraded = await ApproveAsync(modified);
        Assert.Equal(HttpStatusCode.OK, upgraded.StatusCode);
        Assert.Equal("activated", (await upgraded.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("outcome").GetString());
        var afterUpgrade = await OverviewAsync();
        Assert.DoesNotContain(afterUpgrade.GetProperty("plugins").EnumerateArray(), p => !p.GetProperty("fileOnDisk").GetBoolean());
        Assert.Equal("active", Plugin(afterUpgrade).GetProperty("status").GetString());
        Assert.Equal(modified.GetProperty("sha256").GetString(), Assert.Single(afterUpgrade.GetProperty("approvals").EnumerateArray()).GetProperty("sha256").GetString());
        Assert.Single(Analyzers(), a => a.Id == "proto");
        // Changing the file again: the restart below sees a file that matches no approval.
        bytes[^2] ^= 0xFF;
        await File.WriteAllBytesAsync(factory.PluginFile, bytes, Ct);

        // On a restart (startup load) the changed package is not loaded; the approval matches neither file hash nor manifest.
        var runtime = new PluginRuntime(new PluginOptions { Enabled = true }, Path.Combine(factory.DataDirectory, "plugins"),
            Path.Combine(factory.Root, "native"), NullLogger.Instance, isDevelopment: true);
        List<PluginApproval> approvals;
        using (var scope = factory.Services.CreateScope())
            approvals = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().PluginApprovals.AsNoTracking().Where(a => a.RevokedAt == null).ToListAsync(Ct);
        runtime.LoadAtStartup(() => approvals);
        Assert.Empty(runtime.Describe());
        Assert.Empty(runtime.Current.Plugins);
        Assert.True(runtime.Evaluate(runtime.Scan().Packages.Single(), approvals).ChangedSinceApproval);
    }

    [Fact]
    public async Task Startup_loads_database_approvals_only_when_every_dependency_matches()
    {
        Assert.SkipWhen(factory.Sample is null, "Sample plugin not built.");
        var helper = Path.Combine(Path.GetDirectoryName(factory.PluginFile)!, "Helper.dll");
        await File.WriteAllBytesAsync(helper, Encoding.UTF8.GetBytes("helper v1"), Ct);
        var plugin = Plugin(await OverviewAsync());
        Assert.Equal(HttpStatusCode.OK, (await ApproveAsync(plugin)).StatusCode);
        List<PluginApproval> approvals;
        using (var scope = factory.Services.CreateScope())
            approvals = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().PluginApprovals.AsNoTracking().Where(a => a.RevokedAt == null).ToListAsync(Ct);
        PluginRuntime Restart()
        {
            var runtime = new PluginRuntime(new PluginOptions { Enabled = true }, Path.Combine(factory.DataDirectory, "plugins"),
                Path.Combine(factory.Root, "native"), NullLogger.Instance, isDevelopment: true);
            runtime.LoadAtStartup(() => approvals);
            return runtime;
        }

        var intact = Restart();
        Assert.Equal(PluginRuntimeState.Active, Assert.Single(intact.Describe()).State);
        Assert.Equal("proto", Assert.Single(Assert.Single(intact.Current.Plugins).ContentAnalyzers).Id);

        // A dependency that is not the approved one (changed bytes) blocks the whole package.
        await File.WriteAllBytesAsync(helper, Encoding.UTF8.GetBytes("helper v2 - tampered"), Ct);
        var tampered = Restart();
        Assert.Empty(tampered.Describe());
        Assert.Empty(tampered.Current.Plugins);
        Assert.Equal("changed", Plugin(await OverviewAsync()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Plugin_administration_requires_an_interactive_administrator_and_the_csrf_header()
    {
        Assert.SkipWhen(factory.Sample is null, "Sample plugin not built.");
        var plugin = Plugin(await OverviewAsync());
        var adminId = await factory.EnsureAdminAsync();
        await factory.CreateUserAsync("maintainer", Roles.Maintainer);
        using var maintainer = await factory.LoginAsync("maintainer", WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await maintainer.GetAsync("/api/v1/admin/plugins", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ApproveAsync(plugin, client: maintainer)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await maintainer.PostAsync("/api/v1/admin/plugins/rescan", null, Ct)).StatusCode);

        // API keys are read-only, even an administrator's.
        using var key = factory.CreateKeyClient(await factory.CreateKeyAsync(adminId));
        Assert.Equal(HttpStatusCode.Forbidden, (await key.GetAsync("/api/v1/admin/plugins", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ApproveAsync(plugin, client: key)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await key.DeleteAsync($"/api/v1/admin/plugins/approvals/{plugin.GetProperty("sha256").GetString()}", Ct)).StatusCode);

        // Cookie requests without the CSRF header are rejected.
        using var noHeader = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        noHeader.DefaultRequestHeaders.Remove("X-Requested-With");
        var csrf = await ApproveAsync(plugin, client: noHeader);
        Assert.Equal(HttpStatusCode.Forbidden, csrf.StatusCode);
        Assert.Contains("CSRF", await csrf.Content.ReadAsStringAsync(Ct));

        // Demoted administrators lose access immediately (permissions are re-read per request).
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
            var second = new ApplicationUser { UserName = "second-admin", DisplayName = "second-admin" };
            Assert.True((await users.CreateAsync(second, WebTestFactory.AdminPassword)).Succeeded);
            await users.AddToRoleAsync(second, Roles.Administrator);
        }
        using var demoted = await factory.LoginAsync("second-admin", WebTestFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.OK, (await demoted.GetAsync("/api/v1/admin/plugins", Ct)).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
            var second = await users.FindByNameAsync("second-admin");
            await scope.ServiceProvider.GetRequiredService<UserService>().UpdateAsync(WebTestFactory.Admin, second!.Id, "second-admin", null, true, Roles.Reader, Ct);
        }
        // (403, or 401 once the session is invalidated by the role change)
        var demotedResponse = await ApproveAsync(plugin, client: demoted);
        Assert.True(demotedResponse.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized, $"{demotedResponse.StatusCode}: {await demotedResponse.Content.ReadAsStringAsync(Ct)}");

        // Nothing was approved by any of these requests.
        Assert.Equal("not-approved", Plugin(await OverviewAsync()).GetProperty("status").GetString());
        Assert.DoesNotContain("plugin.approved", await factory.AuditActionsAsync());
    }

    [Fact]
    public async Task Requests_are_validated_and_paths_outside_the_discovered_plugins_are_rejected()
    {
        Assert.SkipWhen(factory.Sample is null, "Sample plugin not built.");
        var plugin = Plugin(await OverviewAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await ApproveAsync(plugin, path: "../plugins/proto/ContextIndex.Samples.ProtoAnalyzer.dll")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ApproveAsync(plugin, path: factory.PluginFile)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ApproveAsync(plugin, path: "proto/ContextIndex.Samples.ProtoAnalyzer.pdb")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync("/api/v1/admin/plugins/approvals/not-a-hash", Ct)).StatusCode);
        var invalid = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new { path = PluginWebFactory.PluginPath, sha256 = "abc", manifestSha256 = "", confirmPluginId = "" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        // Oversized bodies are refused before they are processed.
        var huge = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path = PluginWebFactory.PluginPath, sha256 = plugin.GetProperty("sha256").GetString(), manifestSha256 = plugin.GetProperty("manifestSha256").GetString(),
            confirmPluginId = "sample-proto", note = new string('x', 64 * 1024),
        }, Ct);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, huge.StatusCode);
        Assert.Equal("not-approved", Plugin(await OverviewAsync()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Rescan_and_reindex_are_audited_and_queue_runs_for_all_projects()
    {
        Assert.SkipWhen(factory.Sample is null, "Sample plugin not built.");
        await factory.CreateProtoProjectAsync("shop");
        var rescan = await admin.PostAsync("/api/v1/admin/plugins/rescan", null, Ct);
        Assert.Equal(HttpStatusCode.OK, rescan.StatusCode);
        var reindex = await admin.PostAsJsonAsync("/api/v1/admin/plugins/reindex", new { fullRebuild = false }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, reindex.StatusCode);
        var body = await reindex.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(1, body.GetProperty("queued").GetInt32());
        Assert.Equal(["plugin.rescanned", "plugin.reindex-requested"], await factory.AuditActionsAsync());
    }
}

/// <summary>Approvals from the configuration are shown as such and cannot be changed through the API.</summary>
public sealed class ConfigurationPluginApprovalTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private PluginWebFactory factory = null!;
    private string? hash;

    public async ValueTask InitializeAsync()
    {
        var sample = PluginWebFactory.SampleAssembly();
        hash = sample is null ? null : PluginLoader.Hash(sample);
        factory = new PluginWebFactory(approvedByConfiguration: hash?.ToUpperInvariant());
        if (sample is not null) await factory.EnsureAdminAsync();
    }

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Configuration_approvals_are_active_and_read_only()
    {
        Assert.SkipWhen(hash is null, "Sample plugin not built.");
        using var admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct);
        Assert.Equal(1, overview.GetProperty("configurationApprovalCount").GetInt32());
        var plugin = Assert.Single(overview.GetProperty("plugins").EnumerateArray());
        Assert.Equal("active", plugin.GetProperty("status").GetString());
        Assert.Equal("configuration", plugin.GetProperty("approvalSource").GetString());
        Assert.False(plugin.GetProperty("canApprove").GetBoolean());
        Assert.False(plugin.GetProperty("canRevoke").GetBoolean());
        var approval = Assert.Single(overview.GetProperty("approvals").EnumerateArray());
        Assert.Equal("configuration", approval.GetProperty("source").GetString());
        Assert.Equal(hash, approval.GetProperty("sha256").GetString());
        Assert.Contains(factory.Services.GetRequiredService<AnalyzerRegistry>().Describe(), a => a.Id == "proto" && a.Origin == "plugin:sample-proto");

        var revoke = await admin.DeleteAsync($"/api/v1/admin/plugins/approvals/{hash}", Ct);
        Assert.Equal(HttpStatusCode.Conflict, revoke.StatusCode);
        Assert.Contains("configuration", await revoke.Content.ReadAsStringAsync(Ct));
        var approve = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path = plugin.GetProperty("path").GetString(), sha256 = hash, manifestSha256 = plugin.GetProperty("manifestSha256").GetString(), confirmPluginId = "sample-proto",
        }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, approve.StatusCode);
        Assert.Contains(factory.Services.GetRequiredService<AnalyzerRegistry>().Describe(), a => a.Id == "proto");

        // The startup load is audited once the database is available.
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PluginAdministrationService>().FlushRuntimeEventsAsync(Ct);
        var loaded = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == "plugin.loaded").ToListAsync(Ct);
        var entry = Assert.Single(loaded);
        Assert.Equal("system", entry.Actor);
        Assert.Contains("startup", entry.Details);
    }
}

/// <summary>With plugin loading disabled by the deployment, plugins are listed but cannot be approved.</summary>
public sealed class DisabledPluginLoadingTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly DisabledPluginWebFactory factory = new();

    public async ValueTask InitializeAsync()
    {
        if (factory.Sample is not null) await factory.EnsureAdminAsync();
    }

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Plugins_are_blocked_by_configuration()
    {
        Assert.SkipWhen(factory.Sample is null, "Sample plugin not built.");
        using var admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct);
        Assert.False(overview.GetProperty("loadingEnabled").GetBoolean());
        var plugin = Assert.Single(overview.GetProperty("plugins").EnumerateArray());
        Assert.Equal("blocked-by-configuration", plugin.GetProperty("status").GetString());
        Assert.False(plugin.GetProperty("canApprove").GetBoolean());
        var approve = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path = plugin.GetProperty("path").GetString(), sha256 = plugin.GetProperty("sha256").GetString(),
            manifestSha256 = plugin.GetProperty("manifestSha256").GetString(), confirmPluginId = "sample-proto",
        }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, approve.StatusCode);
        Assert.Contains("Plugins:Enabled", await approve.Content.ReadAsStringAsync(Ct));
    }
}

/// <summary>OAuth access tokens are read-only: they never reach plugin administration, even for administrators.</summary>
public sealed class PluginAdministrationOAuthTests(OAuthWebFactory factory) : IClassFixture<OAuthWebFactory>
{
    [Fact]
    public async Task Access_tokens_cannot_administer_plugins()
    {
        using var browser = factory.NewBrowser();
        var tokens = await OAuthClient.GetTokensAsync(browser, "admin", OAuthWebFactory.AdminPassword);
        using var api = OAuthClient.Bearer(factory, tokens.GetProperty("access_token").GetString()!);
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal(HttpStatusCode.Forbidden, (await api.GetAsync("/api/v1/admin/plugins", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.PostAsync("/api/v1/admin/plugins/rescan", null, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.PostAsJsonAsync("/api/v1/admin/plugins/approvals",
            new { path = "x/y.dll", sha256 = new string('a', 64), manifestSha256 = new string('b', 64), confirmPluginId = "x" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.DeleteAsync("/api/v1/admin/plugins/approvals/" + new string('a', 64), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.PostAsJsonAsync("/api/v1/admin/plugins/reindex", new { fullRebuild = true }, ct)).StatusCode);
    }
}
