// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Administration → Plugins → Plugin catalog when the configuration sets it (ContextIndex:Plugins:Catalog) or ContextIndex runs in the official
/// container: the switch or the address is read-only and the section says why, in every language (Arabic right to left); without such a
/// configuration nothing is locked.
/// </summary>
public sealed class PluginCatalogLockUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ci-plugin-catalog-ui-" + Guid.NewGuid().ToString("N"));
    private readonly string connectionString;

    public PluginCatalogLockUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        Directory.CreateDirectory(directory);
        connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "management.db"), Pooling = false }.ToString();
        using (var db = CreateDb(connectionString)) db.Database.Migrate();
        var services = context.Services;
        services.AddLogging();
        services.AddScoped(_ => CreateDb(connectionString));
        services.AddSingleton<IAuditLog>(new MemoryAudit());
        services.AddSingleton<ExtensionStateStore>();
        services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.JSInterop.Mode = JSRuntimeMode.Loose;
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

    private void UseCatalog(PluginCatalogOptions catalog, bool container = false) =>
        context.Services.AddSingleton(sp => new PluginCatalogService(sp.GetRequiredService<ExtensionStateStore>(), new NoHttp(), sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<PluginCatalogService>.Instance, options: new PluginOptions { Catalog = catalog },
            configuration: new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                [PluginCatalogService.ContainerVariable] = container ? "true" : "false",
            }).Build()));

    private IRenderedComponent<PluginCatalogSection> Render()
    {
        var cut = context.Render<PluginCatalogSection>();
        cut.WaitForAssertion(() => Assert.NotNull(One(cut, "#plugin-catalog-url")));
        return cut;
    }

    [Fact]
    public void Without_a_catalog_configuration_the_settings_stay_editable()
    {
        UseCatalog(new PluginCatalogOptions());
        var cut = Render();
        Assert.Empty(All(cut, "[data-testid=plugin-catalog-locked]"));
        Assert.False(One(cut, "#plugin-catalog-url").HasAttribute("readonly"));
    }

    [Fact]
    public void A_configured_address_and_switch_are_read_only_with_the_reason()
    {
        UseCatalog(new PluginCatalogOptions { Enabled = true, Url = "https://plugins.example.org/index.json" });
        var cut = Render();
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-testid=plugin-catalog-locked]")));
        var note = One(cut, "[data-ui-id='admin.plugins.catalog.locked']");
        Assert.Equal("configuration", note.GetAttribute("data-reason"));
        Assert.Equal("Set by the configuration (ContextIndex:Plugins:Catalog): read-only here. Change it there and restart ContextIndex.", note.TextContent.Trim());
        var url = One(cut, "#plugin-catalog-url");
        Assert.True(url.HasAttribute("readonly"));
        Assert.Equal("https://plugins.example.org/index.json", url.GetAttribute("value"));
        Assert.True(One(cut, "[data-ui-id='admin.plugins.catalog.enabled'] input, input[data-ui-id='admin.plugins.catalog.enabled']").HasAttribute("disabled"));
    }

    [Fact]
    public void In_the_official_container_the_address_is_locked_and_the_switch_stays_free()
    {
        UseCatalog(new PluginCatalogOptions(), container: true);
        var cut = Render();
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-testid=plugin-catalog-locked]")));
        Assert.Equal("container", One(cut, "[data-testid=plugin-catalog-locked]").GetAttribute("data-reason"));
        Assert.Contains("official container", One(cut, "[data-testid=plugin-catalog-locked]").TextContent, StringComparison.Ordinal);
        Assert.True(One(cut, "#plugin-catalog-url").HasAttribute("readonly"));
        Assert.False(One(cut, "[data-ui-id='admin.plugins.catalog.enabled'] input, input[data-ui-id='admin.plugins.catalog.enabled']").HasAttribute("disabled"));
    }

    [Theory]
    [InlineData("ar")]
    [InlineData("de")]
    [InlineData("el")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("pt")]
    [InlineData("tr")]
    public void The_reason_is_shown_in_the_language_with_the_configuration_key_unchanged(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(code);
        UseCatalog(new PluginCatalogOptions(), container: true);
        var cut = Render();
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-testid=plugin-catalog-locked]")));
        var text = One(cut, "[data-testid=plugin-catalog-locked]").TextContent.Trim();
        Assert.DoesNotContain("official container", text, StringComparison.Ordinal);
        Assert.Contains("ContextIndex:Plugins:Catalog:Url", text, StringComparison.Ordinal);
        if (code == "ar")
        {
            // Right to left: Arabic prose around the left-to-right configuration key, the address field stays left to right (monospace).
            Assert.Contains("الحاوية الرسمية", text, StringComparison.Ordinal);
            Assert.Contains("ci-input-mono", One(cut, "#plugin-catalog-url").ClassName, StringComparison.Ordinal);
        }
    }

    private sealed class NoHttp : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => throw new InvalidOperationException("No request is made while the catalog is off.");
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

        public Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
        {
            events.Enqueue(auditEvent);
            return Task.CompletedTask;
        }
    }
}
