// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Runtime.CompilerServices;
using ContextIndex.Core.Security;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Hosting;

/// <summary>
/// Disposed hosts are collected. Timers, threads and loops started while a test runs capture the test's execution context, which holds
/// the test framework's context, the test class and through its fields the factory and its host: anything long-lived that keeps such a
/// context (or a host directly) after the host was disposed keeps the whole host alive, and the integration test process grew to several
/// gigabytes on CI runners until the collections stalled the run. Each host here runs in a context of its own that holds the host, as a
/// test class does, and is used as tests use it (sign-in, pages, API, MCP, indexing, a loaded plugin); after disposal nothing may keep it.
/// </summary>
public sealed class HostLeakTests
{
    /// <summary>Two hosts per kind: a leak keeps every disposed host, so the first already shows it; the second shows it is not a one-off.</summary>
    private const int Hosts = 2;

    /// <summary>
    /// Stands in for the test class instance that the test framework's context keeps. It holds the host's services directly (the test
    /// factories let go of their host when disposed, see <see cref="FactoryRelease"/>, which would hide a capture here).
    /// </summary>
    private sealed class TestClassStandIn
    {
        public IServiceProvider? Services;
    }

    private static readonly AsyncLocal<TestClassStandIn?> CurrentTest = new();

    [Fact]
    public async Task Disposed_web_hosts_are_collected()
    {
        var hosts = new List<WeakReference>();
        for (var i = 0; i < Hosts; i++) hosts.Add(await RunWebHostAsync(i, () => new WebTestFactory()));
        await AssertCollectedAsync(hosts, "web host");
    }

    [Fact]
    public async Task Disposed_web_hosts_with_a_loaded_plugin_are_collected()
    {
        var sample = Plugins.PluginWebFactory.SampleAssembly();
        Assert.SkipWhen(sample is null, "Sample plugin not built.");
        var hash = Infrastructure.Plugins.PluginLoader.Hash(sample);
        var hosts = new List<WeakReference>();
        for (var i = 0; i < Hosts; i++) hosts.Add(await RunWebHostAsync(i, () => new Plugins.PluginWebFactory(approvedByConfiguration: hash)));
        await AssertCollectedAsync(hosts, "web host with a plugin");
    }

    [Fact]
    public async Task Disposed_backends_are_collected()
    {
        var providers = new List<WeakReference>();
        for (var i = 0; i < Hosts; i++) providers.Add(await RunBackendAsync(i));
        await AssertCollectedAsync(providers, "composed backend");
    }

    /// <summary>Starts, uses and disposes one web host in an execution context of its own and returns a weak reference to its services.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> RunWebHostAsync(int index, Func<WebTestFactory> create)
    {
        var test = new TestClassStandIn();
        CurrentTest.Value = test;
        var factory = create();
        WeakReference services;
        try
        {
            test.Services = factory.Services;
            await factory.EnsureAdminAsync();
            await factory.CreateIndexedProjectAsync("leak" + index, new Dictionary<string, string>
            {
                ["README.md"] = "# Leak\n\nThe host is collected after disposal.\n",
                ["src/Program.cs"] = "namespace Leak; public static class Program { public static int Main() => 0; }\n",
            });
            using (var admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword))
            {
                Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/")).StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/admin/settings")).StatusCode);
            }
            var key = await factory.CreateScopedKeyAsync(await factory.EnsureAdminAsync(), [ApiKeyScopes.Write]);
            using (var client = factory.CreateKeyClient(key))
            {
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/projects")).StatusCode);
                var search = await WebTestFactory.CallMcpToolAsync(client, "search_knowledge", new { query = "collected", mode = "keyword" });
                WebTestFactory.McpText(search, out var isError);
                Assert.False(isError);
            }
            services = new WeakReference(factory.Services);
        }
        finally
        {
            await factory.DisposeAsync();
        }
        return services;
    }

    /// <summary>The same for a composed backend (CLI composition) as most module tests use it.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> RunBackendAsync(int index)
    {
        var test = new TestClassStandIn();
        CurrentTest.Value = test;
        var environment = await TestEnvironment.CreateAsync();
        try
        {
            test.Services = environment.Services;
            var folder = Path.Combine(environment.Root, "sources", "leak" + index);
            Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(Path.Combine(folder, "README.md"), "# Leak\n\nThe backend is collected after disposal.\n");
            await environment.CreateProjectAsync("leak" + index, ("src", folder, Core.Projects.SourceKind.Mixed));
            await environment.IndexAsync("leak" + index);
            return new WeakReference(environment.Services);
        }
        finally
        {
            await environment.DisposeAsync();
        }
    }

    private static async Task AssertCollectedAsync(List<WeakReference> references, string what)
    {
        // Background work that ends shortly after disposal (a debounce, an idle thread's last wait) gets a moment to end: up to 30 s, as a
        // busy CI runner can keep a disposed host's last timer callback queued for several seconds.
        for (var attempt = 0; attempt < 120 && references.Any(r => r.IsAlive); attempt++)
        {
            HostTracker.CollectFully();
            if (references.Any(r => r.IsAlive)) await Task.Delay(250, TestContext.Current.CancellationToken);
        }
        var alive = references.Where(r => r.IsAlive).ToList();
        if (alive.Count == 0) return;
        var which = string.Join(", ", references.Select((r, i) => (r, i)).Where(x => x.r.IsAlive).Select(x => "#" + x.i));
        Assert.Fail($"{alive.Count} of {references.Count} disposed {what}s are still reachable ({which}). What keeps them:" +
                    HeapRoots.Describe(alive, TimeSpan.FromMinutes(5)));
    }
}
