// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.Plugins.Data;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Administration → Plugins → Plugin data (plugin API 1.6) on a real SQLite management database: the usage of every plugin against its quota,
/// the read-only state after a licence ended (the data stays exportable and deletable), the details per project and collection, the quota
/// dialog, the deletion of one project's data and of all of it (each audited), and the Arabic right-to-left rendering.
/// </summary>
public sealed class PluginDataUiTests : IAsyncDisposable
{
    private const string Memory = "acme.memory";
    private const string Other = "acme.other";
    private readonly BunitContext context = TestHost.Create();
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ci-plugin-data-ui-" + Guid.NewGuid().ToString("N"));
    private readonly MemoryAudit audit = new();
    private readonly PluginRuntime runtime;

    public PluginDataUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        Directory.CreateDirectory(directory);
        var connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "management.db"), Pooling = false }.ToString();
        using (var db = CreateDb(connectionString))
        {
            db.Database.Migrate();
            db.Projects.Add(new Project { Id = "advanced-calculator", Name = "Advanced calculator" });
            db.Projects.Add(new Project { Id = "my-blog", Name = "My blog" });
            db.SaveChanges();
        }
        runtime = new PluginRuntime(new PluginOptions(), Path.Combine(directory, "plugins"), Path.Combine(directory, "native"), NullLogger.Instance);
        var services = context.Services;
        services.AddLogging();
        services.AddScoped(_ => CreateDb(connectionString));
        services.AddSingleton<IAuditLog>(audit);
        services.AddSingleton(runtime);
        services.AddSingleton(new ContextIndexOptions());
        services.AddSingleton<PluginDataService>();
        services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
    }

    public async ValueTask DisposeAsync()
    {
        await context.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(directory, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static ContextIndexDbContext CreateDb(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ContextIndexDbContext>();
        new SqliteProviderModule().ConfigureDbContext(options, connectionString);
        options.UseOpenIddict();
        options.ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, ProviderAwareModelCacheKeyFactory>();
        return new ContextIndexDbContext(options.Options);
    }

    private PluginDataService Data => context.Services.GetRequiredService<PluginDataService>();

    private async Task SeedAsync()
    {
        var memory = Data.For(Memory);
        await memory.PutAsync(PluginDataWrite.Json(new PluginDataKey("memory", "agent/1/notes"), """{"text":"hello"}"""), Ct);
        await memory.PutAsync(PluginDataWrite.Json(new PluginDataKey("memory", "calc", "advanced-calculator"), "1"), Ct);
        await memory.PutAsync(PluginDataWrite.Binary(new PluginDataKey("baselines", "blog", "my-blog"), new byte[2048]), Ct);
        await memory.SetCollectionRetentionAsync("memory", TimeSpan.FromDays(30), Ct);
        await Data.For(Other).PutAsync(PluginDataWrite.Json(new PluginDataKey("memory", "x"), "2"), Ct);
    }

    /// <summary>
    /// The plugin is an active licensed plugin (it checks its licence; only those are gated) whose subscription ended. A plugin without a
    /// licence check, or a free one, stays writable whatever it reported.
    /// </summary>
    private void ExpireLicence(string pluginId)
    {
        typeof(PluginRuntime).GetMethod("RegisterLicensedPluginForTests", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(runtime, ["sha-" + pluginId, pluginId, false]);
        typeof(PluginRuntime).GetMethod("RecordLicenseStatus", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(runtime, [pluginId, new PluginLicenseStatus(PluginLicenseStates.Expired, "Subscription ended.", DateTimeOffset.UtcNow)]);
    }

    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    private static IRenderedComponent<PluginDataSection> WaitForRows(IRenderedComponent<PluginDataSection> cut, int rows)
    {
        cut.WaitForAssertion(() => Assert.Equal(rows, All(cut, "[data-testid=plugin-data-row]").Count));
        return cut;
    }

    private async Task ConfirmAsync(IRenderedComponent<ConfirmHost> host, string button)
    {
        host.WaitForAssertion(() => Assert.NotEmpty(All(host, "dialog button")));
        await host.InvokeAsync(() => All(host, "dialog button").Single(b => b.TextContent.Trim() == button).Click());
    }

    [Fact]
    public async Task A_detail_page_only_lists_storage_for_its_plugin()
    {
        await SeedAsync();
        var cut = WaitForRows(context.Render<PluginDataSection>(p => p.Add(c => c.PluginId, Memory)), 1);
        Assert.Equal(Memory, cut.Find("[data-testid=plugin-data-row]").GetAttribute("data-ui-key"));
    }

    [Fact]
    public async Task After_an_approval_the_section_shows_the_plugins_data_without_a_page_reload_and_stops_listening_when_it_is_disposed()
    {
        var cut = context.Render<PluginDataSection>();
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-testid=plugin-data-empty]")));

        // The plugin is approved (on this page, in another browser or through the API) and writes its data: the runtime tells the open
        // sections, which reload - no reload of the page.
        await SeedAsync();
        runtime.NotifyStateChanged(PluginChangeReasons.Approved, Memory);
        WaitForRows(cut, 2);
        Assert.Empty(All(cut, "[data-testid=plugin-data-empty]"));
        Assert.Equal(1, cut.Instance.LiveReloads);

        // Several changes in a row (the approval activates the plugin and publishes its contributions) reload once.
        runtime.NotifyStateChanged(PluginChangeReasons.Approved, Memory);
        runtime.NotifyStateChanged(PluginChangeReasons.Extensions);
        runtime.NotifyStateChanged(PluginChangeReasons.Selection);
        cut.WaitForAssertion(() => Assert.Equal(2, cut.Instance.LiveReloads));
        await Task.Delay(PluginLiveComponent.Debounce * 3, Ct);
        Assert.Equal(2, cut.Instance.LiveReloads);

        // Disposed (the page was left): the subscription ends.
        var section = cut.Instance;
        await context.DisposeComponentsAsync().WaitAsync(TestHost.Wait, Ct);
        runtime.NotifyStateChanged(PluginChangeReasons.Revoked, Memory);
        await Task.Delay(PluginLiveComponent.Debounce * 3, Ct);
        Assert.Equal(2, section.LiveReloads);
    }

    [Fact]
    public void Without_plugin_data_the_section_says_so()
    {
        var cut = context.Render<PluginDataSection>();
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-testid=plugin-data-empty]")));
        Assert.NotNull(One(cut, "[data-ui-id='admin.plugins.data']"));
        Assert.Contains("No plugin stores data yet", One(cut, "[data-testid=plugin-data-empty]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_plugin_shows_its_usage_quota_and_write_state_and_an_ended_licence_makes_it_read_only_but_exportable()
    {
        await SeedAsync();
        ExpireLicence(Memory);
        var cut = WaitForRows(context.Render<PluginDataSection>(), 2);

        var rows = All(cut, "[data-ui-id='admin.plugins.data.plugin']");
        Assert.Equal([Memory, Other], rows.Select(r => r.GetAttribute("data-ui-key")));
        Assert.Equal(["Read-only", "Writable"], All(cut, "[data-testid=plugin-data-state]").Select(s => s.TextContent.Trim()));
        Assert.Contains("of 256.0 MB", All(cut, "[data-testid=plugin-data-usage]")[0].TextContent, StringComparison.Ordinal);
        Assert.Single(All(cut, "[data-testid=plugin-data-read-only-reason]"));
        // The export stays a link to the administration API (the browser session downloads it), also while the data is read-only.
        var export = One(cut, $"[data-ui-id='admin.plugins.data.plugin.export'][data-ui-key='{Memory}']");
        Assert.Equal($"/api/v1/admin/plugins/data/{Memory}/export", export.GetAttribute("href"));
        Assert.False(One(cut, $"[data-ui-id='admin.plugins.data.plugin.delete'][data-ui-key='{Memory}']").HasAttribute("disabled"));

        // The details per project (the plugin-wide entries first) and per collection with its retention.
        await cut.InvokeAsync(() => One(cut, $"[data-ui-id='admin.plugins.data.plugin.projects'][data-ui-key='{Memory}']").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-testid=plugin-data-details]")));
        Assert.NotEmpty(All(cut, "[data-testid=plugin-data-read-only]"));
        Assert.Equal(["-", "advanced-calculator", "my-blog"], All(cut, "[data-ui-id='admin.plugins.data.details.project']").Select(p => p.GetAttribute("data-ui-key")));
        Assert.Contains("Advanced calculator", All(cut, "[data-ui-id='admin.plugins.data.details.project']")[1].TextContent, StringComparison.Ordinal);
        Assert.Equal($"/api/v1/admin/plugins/data/{Memory}/export?projectId=my-blog",
            One(cut, "[data-ui-id='admin.plugins.data.details.project.export'][data-ui-key='my-blog']").GetAttribute("href"));
        var collections = One(cut, "[data-testid=plugin-data-collections]").TextContent;
        Assert.Contains("baselines", collections, StringComparison.Ordinal);
        Assert.Contains("30 days", collections, StringComparison.Ordinal);
        Assert.Contains("Kept", collections, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_quota_dialog_sets_and_resets_a_plugins_quota_and_the_change_is_audited()
    {
        await SeedAsync();
        var cut = WaitForRows(context.Render<PluginDataSection>(), 2);
        await cut.InvokeAsync(() => One(cut, $"[data-ui-id='admin.plugins.data.plugin.quota'][data-ui-key='{Memory}']").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-ui-id='admin.plugins.data.quota-dialog']")));
        Assert.Contains("256.0 MB", One(cut, "[data-testid=plugin-data-quota-defaults]").TextContent, StringComparison.Ordinal);

        await cut.InvokeAsync(() => One(cut, "[data-testid=plugin-data-quota-default]").Change(false));
        await cut.InvokeAsync(() => One(cut, "[data-testid=plugin-data-quota-mb]").Change("8"));
        await cut.InvokeAsync(() => One(cut, "[data-testid=plugin-data-quota-entries]").Change("50"));
        await cut.InvokeAsync(() => One(cut, "[data-testid=plugin-data-quota-save]").Click());
        cut.WaitForAssertion(() => Assert.Contains("8.0 MB", All(cut, "[data-testid=plugin-data-usage]")[0].TextContent, StringComparison.Ordinal));
        var summary = (await Data.GetOverviewAsync(AccessScope.LocalAdministrator("test"), Ct)).Plugins.Single(p => p.PluginId == Memory);
        Assert.Equal((8L * 1024 * 1024, 50L, true), (summary.MaxBytes, summary.MaxEntries, summary.CustomQuota));
        var changed = Assert.Single(audit.Events, e => e.Action == "plugin.data.quota-changed");
        Assert.Contains("maxEntries: 100000 → 50", changed.Details, StringComparison.Ordinal);

        await cut.InvokeAsync(() => One(cut, $"[data-ui-id='admin.plugins.data.plugin.quota'][data-ui-key='{Memory}']").Click());
        await cut.InvokeAsync(() => One(cut, "[data-testid=plugin-data-quota-default]").Change(true));
        await cut.InvokeAsync(() => One(cut, "[data-testid=plugin-data-quota-save]").Click());
        cut.WaitForAssertion(() => Assert.Equal(2, audit.Events.Count(e => e.Action == "plugin.data.quota-changed")));
        Assert.False((await Data.GetOverviewAsync(AccessScope.LocalAdministrator("test"), Ct)).Plugins.Single(p => p.PluginId == Memory).CustomQuota);
    }

    [Fact]
    public async Task One_projects_data_and_then_all_of_a_plugins_data_are_deleted_after_a_confirmation()
    {
        await SeedAsync();
        ExpireLicence(Memory);
        var confirm = context.Render<ConfirmHost>();
        var cut = WaitForRows(context.Render<PluginDataSection>(), 2);
        await cut.InvokeAsync(() => One(cut, $"[data-ui-id='admin.plugins.data.plugin.projects'][data-ui-key='{Memory}']").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-ui-id='admin.plugins.data.details.project.delete'][data-ui-key='my-blog']")));

        await cut.InvokeAsync(() => One(cut, "[data-ui-id='admin.plugins.data.details.project.delete'][data-ui-key='my-blog']").Click());
        await ConfirmAsync(confirm, "Delete data");
        cut.WaitForAssertion(() => Assert.Equal(["-", "advanced-calculator"],
            All(cut, "[data-ui-id='admin.plugins.data.details.project']").Select(p => p.GetAttribute("data-ui-key"))));
        var project = Assert.Single(audit.Events, e => e.Action == "plugin.data.purged");
        Assert.Equal($"plugin-data:{Memory}/my-blog", project.Target);

        await cut.InvokeAsync(() => One(cut, $"[data-ui-id='admin.plugins.data.plugin.delete'][data-ui-key='{Memory}']").Click());
        await ConfirmAsync(confirm, "Delete data");
        cut.WaitForAssertion(() => Assert.Equal(2, audit.Events.Count(e => e.Action == "plugin.data.purged")));
        Assert.Equal(0, (await Data.GetPluginAsync(AccessScope.LocalAdministrator("test"), Memory, Ct)).Summary.Entries);
    }

    [Fact]
    public async Task Arabic_renders_translated_labels_and_keeps_technical_values_left_to_right()
    {
        await SeedAsync();
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar");
        var cut = WaitForRows(context.Render<PluginDataSection>(), 2);
        Assert.DoesNotContain("Plugin data", One(cut, "[data-ui-id='admin.plugins.data']").TextContent, StringComparison.Ordinal);
        Assert.All(All(cut, "[data-ui-id='admin.plugins.data.plugin'] .ci-mono"), cell => Assert.Equal("ltr", cell.GetAttribute("dir")));
        await cut.InvokeAsync(() => One(cut, $"[data-ui-id='admin.plugins.data.plugin.projects'][data-ui-key='{Memory}']").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-testid=plugin-data-collections]")));
        Assert.All(All(cut, "[data-testid=plugin-data-details] .ci-mono"), cell => Assert.Equal("ltr", cell.GetAttribute("dir")));
        Assert.NotEmpty(All(cut, "[data-testid=plugin-data-details] .ci-mono"));
    }

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    private sealed class MemoryAudit : IAuditLog
    {
        private readonly ConcurrentQueue<AuditEvent> events = new();
        public IReadOnlyList<AuditEvent> Events => events.ToList();

        public Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
        {
            events.Enqueue(auditEvent);
            return Task.CompletedTask;
        }
    }
}
