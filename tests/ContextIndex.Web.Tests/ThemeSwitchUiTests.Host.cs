// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Security.Claims;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The real extension-point host behind the Dark Mode dialog's "Switch on and use it" and Undo: a SQLite management database (the selection
/// document), the plugin runtime, the audit log in memory and the circuit's session as an administrator. When the selection of ui-contributions
/// contains Dark Mode's key, the fake theme list offers its dark theme (what UiContributionService does with a selected, available plugin).
/// </summary>
public sealed partial class ThemeSwitchUiTests
{
    private const string DarkModeKey = "contextindex.dark-mode/appearance";
    private readonly MemoryAudit audit = new();
    private string? hostDirectory;

    /// <summary>Registers the host (call before the first render).</summary>
    private ExtensionPointHost UseHost()
    {
        hostDirectory = Path.Combine(Path.GetTempPath(), "ci-theme-dialog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(hostDirectory);
        var connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(hostDirectory, "management.db"), Pooling = false }.ToString();
        using (var db = CreateDb(connectionString)) db.Database.Migrate();
        var runtime = new PluginRuntime(new PluginOptions(), Path.Combine(hostDirectory, "plugins"), Path.Combine(hostDirectory, "native"), NullLogger.Instance);
        var services = context.Services;
        services.AddLogging();
        services.AddScoped(_ => CreateDb(connectionString));
        services.AddSingleton<IAuditLog>(audit);
        services.AddSingleton(runtime);
        services.AddSingleton<ExtensionStateStore>();
        services.AddSingleton<ExtensionPointHost>();
        services.AddScoped(_ => new UiSession(new Anonymous(), new Administrator()));
        var host = services.BuildServiceProvider().GetRequiredService<ExtensionPointHost>();
        // The registration above is resolved again by the renderer: follow the selection of the instance the dialog uses.
        var store = context.Services.GetRequiredService<ExtensionStateStore>();
        var used = context.Services.GetRequiredService<ExtensionPointHost>();
        used.SelectionChanged += (point, _) =>
        {
            if (point != PluginExtensionPoints.UiContributions) return;
            var selected = store.GetCached<ExtensionSelections>(ExtensionPointHost.SelectionsDocument).Global.GetValueOrDefault(point) ?? [];
            lock (ui.Themes)
            {
                ui.Themes.Remove(DarkMode);
                if (selected.Contains(DarkModeKey)) ui.Themes.Add(DarkMode);
            }
        };
        _ = host;
        return used;
    }

    private static async Task<IReadOnlyList<string>> SelectionAsync(ExtensionPointHost host) =>
        (await host.DescribeAsync(AccessScope.LocalAdministrator("test"), CancellationToken.None)).Single(p => p.Name == PluginExtensionPoints.UiContributions).Selected;

    private void DisposeHost()
    {
        if (hostDirectory is null) return;
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(hostDirectory, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static ContextIndexDbContext CreateDb(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ContextIndexDbContext>();
        new SqliteProviderModule().ConfigureDbContext(options, connectionString);
        options.UseOpenIddict();
        options.ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, ProviderAwareModelCacheKeyFactory>();
        return new ContextIndexDbContext(options.Options);
    }

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    /// <summary>The circuit's caller is an administrator (the dialog resolves the scope again before every change).</summary>
    private sealed class Administrator : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("alice"));
    }

    private sealed class MemoryAudit : IAuditLog
    {
        private readonly ConcurrentQueue<AuditEvent> events = new();
        public IReadOnlyList<AuditEvent> Events => events.ToList();

        public void Clear() => events.Clear();

        public Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
        {
            events.Enqueue(auditEvent);
            return Task.CompletedTask;
        }
    }
}
