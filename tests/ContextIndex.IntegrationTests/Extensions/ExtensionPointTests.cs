// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Claims;
using System.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Events;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.Embeddings;
using ContextIndex.Mcp;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Notifications.Channels;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Signing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Extensions;

/// <summary>
/// The generic extension points of plugin API 1.3 with test plugins (the resolver is replaced, so selection and licence are given): every
/// point keeps the built-in behaviour without a contribution, and with one the core plumbing does what a plugin needs - MCP tools
/// with scope check and audit, the embedding cache, vector space versions with swap and rollback, the vector search backend, schedule
/// deferral with a CPU cap, run metrics, project compositions in search, feature map, savings facts, branding, execution providers.
/// </summary>
public sealed class ExtensionPointTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(TestEnvironment Env, FakeExtensionResolver Resolver)> CreateAsync(Action<IServiceCollection>? configure = null,
        TestDatabase database = TestDatabase.Sqlite)
    {
        var resolver = new FakeExtensionResolver();
        var env = await TestEnvironment.CreateAsync(database: database, configureServices: s =>
        {
            s.AddSingleton<IExtensionPointResolver>(resolver);
            configure?.Invoke(s);
        });
        return (env, resolver);
    }

    private static string Write(TestEnvironment env, string id, params (string Path, string Text)[] files)
    {
        var folder = Path.Combine(env.Root, "sources", id);
        foreach (var (path, text) in files)
        {
            var full = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, text);
        }
        return folder;
    }

    private static async Task CreateIndexedAsync(TestEnvironment env, string id, params (string Path, string Text)[] files)
    {
        await env.CreateProjectAsync(id, ("docs", Write(env, id, files), SourceKind.Documentation));
        Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync(id)).Status);
    }

    private static async Task<List<AuditEvent>> AuditAsync(TestEnvironment env, string action) =>
        await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action).ToListAsync(Ct));

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Without_plugins_the_host_lists_every_extension_point_with_the_built_in_behaviour_and_validates_selections(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var host = env.Services.GetRequiredService<ExtensionPointHost>();
        var points = await host.DescribeAsync(TestEnvironment.Admin, Ct);
        Assert.Equal(PluginExtensionPoints.All.Select(p => p.Name), points.Select(p => p.Name));
        Assert.All(points, p => Assert.Empty(p.Effective));
        Assert.All(points, p => Assert.Empty(p.Contributions));
        Assert.Null(host.Resolve<IMcpToolProvider>(PluginExtensionPoints.McpTools));

        // Selecting a contribution of a plugin that is not active is stored (and audited) but changes nothing.
        var selected = await host.SelectAsync(TestEnvironment.Admin, PluginExtensionPoints.Branding, new ExtensionSelectionRequest(["acme.branding/brand"], null), Ct);
        Assert.Equal(["acme.branding/brand"], selected.Selected);
        Assert.Empty(selected.Effective);
        Assert.Null(host.Resolve<IBrandingProvider>(PluginExtensionPoints.Branding));
        var audit = Assert.Single(await AuditAsync(env, "extension-point.selection-changed"));
        Assert.Contains("built-in", audit.Details, StringComparison.Ordinal);
        Assert.Contains("acme.branding/brand", audit.Details, StringComparison.Ordinal);

        await Assert.ThrowsAsync<ValidationException>(() => host.SelectAsync(TestEnvironment.Admin, PluginExtensionPoints.Branding,
            new ExtensionSelectionRequest(["a/b", "c/d"], null), Ct));
        await Assert.ThrowsAsync<ValidationException>(() => host.SelectAsync(TestEnvironment.Admin, PluginExtensionPoints.Branding,
            new ExtensionSelectionRequest(["a/b"], "alpha"), Ct));
        await Assert.ThrowsAsync<NotFoundException>(() => host.SelectAsync(TestEnvironment.Admin, "no-such-point", new ExtensionSelectionRequest([], null), Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => host.DescribeAsync(AccessScope.LocalReader("test"), Ct));
        // Project-scoped point: the project's selection overrides the global one; resetting it inherits again.
        var vector = await host.SelectAsync(TestEnvironment.Admin, PluginExtensionPoints.VectorSearch, new ExtensionSelectionRequest(["gpu.search/ann"], "alpha"), Ct);
        Assert.Equal(["gpu.search/ann"], vector.ProjectSelections["alpha"]);
        vector = await host.SelectAsync(TestEnvironment.Admin, PluginExtensionPoints.VectorSearch, new ExtensionSelectionRequest([], "alpha"), Ct);
        Assert.False(vector.ProjectSelections.ContainsKey("alpha"));
    }

    [Fact]
    public async Task Plugin_mcp_tools_are_listed_only_when_enabled_and_write_tools_need_the_scope_and_are_audited()
    {
        var resolver = new FakeExtensionResolver();
        var audit = new MemoryAuditLog();
        var services = new ServiceCollection();
        services.AddSingleton<IExtensionPointResolver>(resolver);
        services.AddSingleton<IAuditLog>(audit);
        services.AddSingleton<IMcpAccessContext>(new FixedAccess(new AccessScope
        {
            IsAuthenticated = true, UserId = "u1", DisplayName = "alice", ReadableProjects = new HashSet<string> { "alpha" }, ManageableProjects = new HashSet<string>(),
            Channel = "mcp", ApiKeyId = "key-1",
        }));
        await using var provider = services.BuildServiceProvider();
        Assert.Empty(PluginMcpTools.Catalog(provider));
        await Assert.ThrowsAsync<McpToolUserException>(() => PluginMcpTools.CallAsync(provider, null, "http", "test_echo", null, Ct));

        var tools = new TestMcpTools();
        resolver.Add(PluginExtensionPoints.McpTools, tools);
        var catalog = PluginMcpTools.Catalog(provider);
        Assert.Equal(["test_echo", "test_rename_project"], catalog.Select(t => t.Definition.Name));
        Assert.Contains(resolver.Fallbacks, f => f.Reason.Contains("search_knowledge", StringComparison.Ordinal));

        var readOnly = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1")], "test"));
        var echo = await PluginMcpTools.CallAsync(provider, readOnly, "http", "test_echo",
            new Dictionary<string, System.Text.Json.JsonElement> { ["text"] = Json.Parse("\"hello\"") }, Ct);
        Assert.False(echo.IsError);
        Assert.Equal("hello", Assert.IsType<ModelContextProtocol.Protocol.TextContentBlock>(Assert.Single(echo.Content)).Text);

        var denied = await Assert.ThrowsAsync<McpToolUserException>(() => PluginMcpTools.CallAsync(provider, readOnly, "http", "test_rename_project",
            new Dictionary<string, System.Text.Json.JsonElement> { ["projectId"] = Json.Parse("\"alpha\""), ["name"] = Json.Parse("\"New\"") }, Ct));
        Assert.Equal(McpToolUserException.Forbidden, denied.StatusCode);
        Assert.Single(tools.Calls); // the write tool never ran

        var writer = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1"), new Claim(PluginMcpTools.ApiKeyScopeClaim, McpToolScopes.Write)], "test"));
        var renamed = await PluginMcpTools.CallAsync(provider, writer, "http", "test_rename_project",
            new Dictionary<string, System.Text.Json.JsonElement> { ["projectId"] = Json.Parse("\"alpha\""), ["name"] = Json.Parse("\"New\"") }, Ct);
        Assert.False(renamed.IsError);
        var call = tools.Calls.Last();
        Assert.True(call.Caller.HasScope(McpToolScopes.Write));
        Assert.True(call.Caller.CanRead("alpha"));
        Assert.False(call.Caller.CanManage("alpha"));

        Assert.Equal(2, audit.Events.Count(e => e.Action == "plugin.mcp-tool-called"));
        var write = audit.Events.Last(e => e.Action == "plugin.mcp-tool-called");
        Assert.Equal(AuditChannels.Mcp, write.Channel);
        Assert.Equal("apikey:key-1", write.Credential);
        Assert.Contains("project:alpha", write.Target, StringComparison.Ordinal);
        Assert.Contains("Old name", write.Details, StringComparison.Ordinal);
        Assert.Contains("effect write", write.Details, StringComparison.Ordinal);
        Assert.Single(audit.Events, e => e.Action == "plugin.mcp-tool-denied");
        Assert.True(PluginMcpTools.Allowed(catalog[0].Definition, call.Caller with { Scopes = [] }));
        Assert.False(PluginMcpTools.Allowed(catalog[1].Definition, call.Caller with { Scopes = [] }));
    }

    private sealed class FixedAccess(AccessScope scope) : IMcpAccessContext
    {
        public Task<AccessScope> GetScopeAsync(CancellationToken cancellationToken) => Task.FromResult(scope);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task The_embedding_cache_supplies_hits_embeds_only_misses_and_falls_back_when_it_is_slow(TestDatabase database)
    {
        var (env, resolver) = await CreateAsync(database: database);
        await using (env)
        {
            var gate = env.Services.GetRequiredService<EmbeddingCacheGate>();
            var embedded = new List<string>();
            Task<EmbeddingCallResult> Embed(IReadOnlyList<string> texts)
            {
                embedded.AddRange(texts);
                return Task.FromResult(new EmbeddingCallResult(texts.Select(_ => new[] { 0.6f, 0.8f }).ToList(), texts.Count * 10, EmbeddingTokenSource.Estimate));
            }
            // Without a cache: everything is embedded.
            Assert.False(gate.Active);
            await gate.EmbedAsync("m@1", 2, ["a", "b"], Embed, Ct);
            Assert.Equal(["a", "b"], embedded);

            var cache = new TestEmbeddingCache();
            cache.Vectors["m@1|" + EmbeddingText.Hash("a")] = [1f, 0f];
            cache.Vectors["m@1|" + EmbeddingText.Hash("c")] = [1f, 0f, 0f]; // other dimensions: never used
            resolver.Add(PluginExtensionPoints.EmbeddingCache, cache);
            embedded.Clear();
            var result = await gate.EmbedAsync("m@1", 2, ["a", "b", "c"], Embed, Ct);
            Assert.Equal(["b", "c"], embedded);
            Assert.Equal([1f, 0f], result.Vectors[0]);
            Assert.Equal([0.6f, 0.8f], result.Vectors[1]);
            Assert.Equal(20, result.Tokens);
            await WaitUntilAsync(() => cache.Vectors.ContainsKey("m@1|" + EmbeddingText.Hash("b")));

            // A slow cache counts as a miss for the batch.
            resolver.Clear(PluginExtensionPoints.EmbeddingCache);
            resolver.Add(PluginExtensionPoints.EmbeddingCache, new TestEmbeddingCache(TimeSpan.FromSeconds(10)));
            embedded.Clear();
            await gate.EmbedAsync("m@1", 2, ["a"], Embed, Ct);
            Assert.Equal(["a"], embedded);
            Assert.Contains(resolver.Fallbacks, f => f.Point == PluginExtensionPoints.EmbeddingCache && f.Reason.Contains("in time", StringComparison.Ordinal));

            // In the indexing path: the indexer's passages go through the cache (queries never do).
            resolver.Clear(PluginExtensionPoints.EmbeddingCache);
            var indexing = new TestEmbeddingCache();
            resolver.Add(PluginExtensionPoints.EmbeddingCache, indexing);
            await CreateIndexedAsync(env, "alpha", ("a.md", "# Orders\n\nOrders are shipped daily.\n"));
            Assert.True(indexing.Lookups > 0);
            await WaitUntilAsync(() => !indexing.Vectors.IsEmpty);
        }
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_vector_space_is_built_in_the_background_activated_atomically_and_rolled_back(TestDatabase database)
    {
        var small = new RecordingHashEmbeddingFactory("hash-small", 32);
        var (env, resolver) = await CreateAsync(s => s.AddSingleton<IEmbeddingProviderFactory>(small), database);
        await using (env)
        {
            await env.WithScopeAsync(async sp =>
            {
                await sp.GetRequiredService<IEmbeddingProfileStore>().SaveAsync(new EmbeddingProfile
                    { Id = "small", DisplayName = "Small", Provider = "hash-small", Model = "small-model", Dimensions = 32 });
                return 0;
            });
            await CreateIndexedAsync(env, "alpha", ("a.md", "# Orders\n\nOrders are shipped daily.\n"), ("b.md", "# Billing\n\nInvoices go out monthly.\n"));
            var spaces = env.Services.GetRequiredService<VectorSpaceService>();
            // Without a builder plugin the core does not build in the background.
            await Assert.ThrowsAsync<InvalidOperationException>(() => spaces.CreateAsync(TestEnvironment.Admin, "alpha", new VectorSpaceCreateRequest("small"), Ct));

            var builder = new TestVectorSpaceBuilder();
            resolver.Add(PluginExtensionPoints.VectorSpaceBuilder, builder);
            var created = await spaces.CreateAsync(TestEnvironment.Admin, "alpha", new VectorSpaceCreateRequest("small"), Ct);
            Assert.Equal(VectorSpaceStates.Building, created.State);
            await builder.Done.Task.WaitAsync(TimeSpan.FromSeconds(60), Ct);

            var versions = await spaces.ListAsync(TestEnvironment.Admin, "alpha", Ct);
            Assert.Equal(2, versions.Count);
            Assert.Equal(VectorSpaceStates.Active, versions[0].State);
            Assert.Equal("small", versions[0].ProfileId);
            Assert.Equal(VectorSpaceStates.Retired, versions[1].State);
            Assert.True(versions[0].Embedded > 0);
            Assert.Equal("small", await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().Projects.Where(p => p.Id == "alpha").Select(p => p.EmbeddingProfileId).SingleAsync(Ct)));
            var stats = (await env.Services.GetRequiredService<IKnowledgeIndexReader>().GetStatisticsAsync(["alpha"], Ct)).Single();
            Assert.Equal(stats.Chunks, stats.EmbeddingsByModel.Single(e => e.Key == "hash-small:small-model@default").Count);
            // The previous space's vectors are kept for the rollback.
            Assert.Contains(versions[1].ModelKey, await spaces.RetainedModelKeysAsync(Ct));

            var back = await spaces.RollbackAsync(TestEnvironment.Admin, "alpha", Ct);
            Assert.Equal(VectorSpaceStates.Active, back.State);
            Assert.Equal(versions[1].ProfileId, await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().Projects.Where(p => p.Id == "alpha").Select(p => p.EmbeddingProfileId).SingleAsync(Ct)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => spaces.RemoveAsync(TestEnvironment.Admin, back.Id, Ct));
            await spaces.RemoveAsync(TestEnvironment.Admin, versions[0].Id, Ct);
            Assert.Single(await spaces.ListAsync(TestEnvironment.Admin, "alpha", Ct));

            foreach (var action in new[] { "vector-space.version-created", "vector-space.version-ready", "vector-space.version-activated", "vector-space.rolled-back", "vector-space.version-removed" })
                Assert.NotEmpty(await AuditAsync(env, action));
        }
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_vector_search_backend_answers_semantic_searches_with_the_filters_applied_and_the_built_in_search_answers_otherwise(TestDatabase database)
    {
        var (env, resolver) = await CreateAsync(database: database);
        await using (env)
        {
            await CreateIndexedAsync(env, "alpha", ("guide/shipping.md", "# Shipping\n\nParcels are shipped by the warehouse.\n"),
                ("notes/billing.md", "# Billing\n\nInvoices are sent monthly.\n"));
            async Task<SearchResponse> Search(string? prefix = null) => await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
                new SearchRequest { Query = "parcels shipped warehouse", Mode = "semantic", Projects = ["alpha"], PathPrefix = prefix }, Ct));
            var builtIn = await Search();

            var backend = new TestVectorBackend();
            resolver.Add(PluginExtensionPoints.VectorSearch, backend, "alpha");
            var dispatcher = env.Services.GetRequiredService<VectorSearchDispatcher>();
            // Not ready yet: the built-in search answers.
            Assert.Equal(builtIn.Results.Select(r => r.ChunkId), (await Search()).Results.Select(r => r.ChunkId));
            Assert.Equal(0, backend.Searches);
            dispatcher.Prepare("alpha");
            await backend.Prepared.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);

            var plugin = await Search();
            Assert.True(backend.Searches > 0);
            Assert.Equal(builtIn.Results.Select(r => r.ChunkId), plugin.Results.Select(r => r.ChunkId));
            var filtered = await Search("notes/");
            Assert.All(filtered.Results, r => Assert.StartsWith("notes/", r.Path, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task After_the_start_every_project_of_a_selected_vector_search_backend_is_prepared_once(TestDatabase database)
    {
        var (env, resolver) = await CreateAsync(database: database);
        await using (env)
        {
            // Indexed while no server ran (here: before the backend is selected, so no indexing run prepared it).
            await CreateIndexedAsync(env, "alpha", ("guide/shipping.md", "# Shipping\n\nParcels are shipped by the warehouse.\n"));
            await CreateIndexedAsync(env, "beta", ("notes/billing.md", "# Billing\n\nInvoices are sent monthly.\n"));
            var backend = new TestVectorBackend();
            resolver.Add(PluginExtensionPoints.VectorSearch, backend, "alpha");
            Assert.False(backend.Prepared.Task.IsCompleted);

            var lifetime = new StartedLifetime();
            var service = new VectorSearchStartupService(env.Services.GetRequiredService<VectorSearchDispatcher>(), lifetime,
                NullLogger<VectorSearchStartupService>.Instance) { Delay = TimeSpan.Zero };
            await service.StartAsync(Ct);
            try
            {
                // Only alpha has a backend: one project is prepared, in the background.
                Assert.Equal(1, await service.Completion.WaitAsync(TimeSpan.FromSeconds(30), Ct));
                await backend.Prepared.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
                Assert.Equal(VectorBackendReadiness.Ready, backend.GetReadiness(new VectorSearchTarget("alpha",
                    await env.WithScopeAsync(async sp => (await sp.GetRequiredService<IEmbeddingService>().GetProviderForProjectAsync("alpha", Ct))!.ModelKey))));
            }
            finally
            {
                await service.StopAsync(Ct);
            }
            // Without a selected backend nothing is prepared.
            resolver.Clear(PluginExtensionPoints.VectorSearch);
            Assert.Equal(0, await env.Services.GetRequiredService<VectorSearchDispatcher>().PrepareAtStartupAsync(Ct));
        }
    }

    /// <summary>A host lifetime whose start has happened.</summary>
    private sealed class StartedLifetime : Microsoft.Extensions.Hosting.IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted { get; } = new(canceled: true);
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void StopApplication() { }
    }

    [Fact]
    public async Task A_schedule_policy_defers_a_run_once_with_an_audit_entry_and_caps_the_cpu_budget_while_it_runs()
    {
        var (env, resolver) = await CreateAsync();
        await using (env)
        {
            using var scope = env.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
            var run = new IndexRun { ProjectId = "alpha", Trigger = IndexTrigger.Schedule, Status = IndexRunStatus.Queued };
            db.IndexRuns.Add(run);
            await db.SaveChangesAsync(Ct);
            // Without a policy every run starts.
            Assert.Null(await IndexingAdmissionGate.DeferAsync(scope.ServiceProvider, run, db, [], NullLogger.Instance, Ct));

            var policy = new TestSchedulePolicy();
            resolver.Add(PluginExtensionPoints.IndexingSchedule, policy);
            Assert.Equal(TimeSpan.FromSeconds(30), await IndexingAdmissionGate.DeferAsync(scope.ServiceProvider, run, db, [], NullLogger.Instance, Ct));
            Assert.Equal("schedule", policy.Requests.Single().Run.Trigger);
            var configured = IndexingCpuBudget.ConfiguredPercent;
            try
            {
                Assert.Null(await IndexingAdmissionGate.DeferAsync(scope.ServiceProvider, run, db, [], NullLogger.Instance, Ct));
                Assert.Equal(Math.Min(configured, 20), IndexingCpuBudget.Percent);
            }
            finally
            {
                IndexingAdmissionGate.Finished(run.Id);
            }
            Assert.Equal(configured, IndexingCpuBudget.Percent);
            var deferred = Assert.Single(await AuditAsync(env, "indexing.run-deferred"));
            Assert.Contains("night window", deferred.Details, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Run_metrics_reach_the_observers_and_the_read_api()
    {
        var (env, resolver) = await CreateAsync();
        await using (env)
        {
            var observer = new TestRunObserver();
            resolver.Add(PluginExtensionPoints.IndexingAnalytics, observer);
            await CreateIndexedAsync(env, "alpha", ("a.md", "# Orders\n\nOrders are shipped daily.\n"));
            var analytics = env.Services.GetRequiredService<IndexRunAnalytics>();
            var runs = await analytics.ListAsync(TestEnvironment.Admin, "alpha", null, 10, Ct);
            var metrics = Assert.Single(runs);
            Assert.Equal(IndexRunMetrics.CurrentSchemaVersion, metrics.SchemaVersion);
            Assert.Equal("succeeded", metrics.Status);
            Assert.True(metrics.ChunksWritten > 0);
            Assert.Equal(["scan", "read", "parse", "store", "corpus", "link", "embed"], metrics.StageMs.Keys);
            // The observer gets the event the coordinator publishes for every finished run.
            var run = await env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().SingleAsync(Ct));
            await analytics.HandleAsync(new IndexRunCompleted(run), Ct);
            Assert.Equal(run.Id, (await observer.Received.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct)).RunId);
        }
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_composition_is_searched_as_its_members_only_while_the_partitioning_plugin_is_in_use(TestDatabase database)
    {
        var (env, resolver) = await CreateAsync(database: database);
        await using (env)
        {
            await CreateIndexedAsync(env, "shop-orders", ("a.md", "# Orders\n\nOrders are shipped by the warehouse.\n"));
            await CreateIndexedAsync(env, "shop-billing", ("b.md", "# Billing\n\nThe warehouse sends invoices.\n"));
            var compositions = env.Services.GetRequiredService<ProjectCompositionService>();
            var request = new ProjectCompositionRequest("Shop", ["shop-orders", "shop-billing"]);
            await Assert.ThrowsAsync<InvalidOperationException>(() => compositions.SaveAsync(TestEnvironment.Admin, "shop", request, Ct));

            resolver.Add(PluginExtensionPoints.ProjectPartitioning, new TestPartitioner());
            await Assert.ThrowsAsync<ValidationException>(() => compositions.SaveAsync(TestEnvironment.Admin, "shop-orders", request, Ct)); // a project's id
            await Assert.ThrowsAsync<ValidationException>(() => compositions.SaveAsync(TestEnvironment.Admin, "shop", new ProjectCompositionRequest("Shop", ["nope"]), Ct));
            await compositions.SaveAsync(TestEnvironment.Admin, "shop", request, Ct, memberProject: "shop-orders");
            await Assert.ThrowsAsync<NotFoundException>(() => compositions.SaveAsync(TestEnvironment.Admin, "shop", request, Ct, memberProject: "my-blog"));
            await Assert.ThrowsAsync<NotFoundException>(() => compositions.DeleteAsync(TestEnvironment.Admin, "shop", Ct, memberProject: "my-blog"));
            Assert.Equal(request.Members, Assert.Single(await compositions.ListAsync(TestEnvironment.Admin, Ct)).Members);
            Assert.Single(await AuditAsync(env, "project-composition.saved"));
            var proposal = await compositions.ProposeAsync(TestEnvironment.Admin, "shop-orders", Ct);
            Assert.Equal("shop-orders-docs", Assert.Single(proposal).ProjectId);

            async Task<SearchResponse> Search() => await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
                new SearchRequest { Query = "warehouse", Mode = "keyword", Projects = ["shop"] }, Ct));
            var response = await Search();
            Assert.Equal(["shop-orders", "shop-billing"], response.ProjectsSearched.Order().Reverse());
            Assert.Equal(2, response.Results.Select(r => r.ProjectId).Distinct().Count());

            resolver.Clear(PluginExtensionPoints.ProjectPartitioning);
            await Assert.ThrowsAsync<NotFoundException>(Search);
        }
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task The_feature_map_uses_the_viewers_graph_and_savings_facts_are_measured_and_delivered(TestDatabase database)
    {
        var (env, resolver) = await CreateAsync(database: database);
        await using (env)
        {
            await CreateIndexedAsync(env, "alpha", ("a.md", "# Orders\n\nOrders are shipped daily by the warehouse team.\n"));
            var features = env.Services.GetRequiredService<FeatureMapService>();
            Assert.False((await features.GetAsync(TestEnvironment.Admin, "alpha", "en", Ct)).Available);
            resolver.Add(PluginExtensionPoints.FeatureMap, new TestFeatureMap());
            var map = await features.GetAsync(TestEnvironment.Admin, "alpha", "en", Ct);
            Assert.True(map.Available);
            var group = Assert.Single(map.Map!.Groups); // the group of an unknown kind is dropped
            Assert.Equal("Orders", Assert.Single(group.Items).Title);
            Assert.Equal("Orders", Assert.Single(await features.SearchAsync(TestEnvironment.Admin, "alpha", "order", 10, Ct)).Title);
            var stranger = AccessScope.LocalReader("test") with { ReadableProjects = new HashSet<string> { "other" } };
            await Assert.ThrowsAsync<NotFoundException>(() => features.GetAsync(stranger, "alpha", "en", Ct));

            var report = new TestSavingsReport();
            resolver.Add(PluginExtensionPoints.SavingsReport, report);
            await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
                new SearchRequest { Query = "warehouse", Mode = "keyword", Projects = ["alpha"] }, Ct));
            var meter = env.Services.GetRequiredService<SavingsMeter>();
            await meter.FlushAsync(Ct);
            var fact = Assert.Single(report.Facts);
            Assert.Equal("search-keyword", fact.Operation);
            Assert.Equal("alpha", fact.ProjectId);
            Assert.True(fact.ContextTokens > 0 && fact.NaiveTokens > 0 && fact.NaiveCalls == 1);
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var stored = Assert.Single(await meter.ListAsync(TestEnvironment.Admin, today, today, "alpha", false, Ct));
            Assert.Equal(1, stored.Calls);
            Assert.Null(stored.UserId);
        }
    }

    [Fact]
    public async Task Branding_is_validated_and_reaches_the_email_layout_and_execution_packs_configure_sessions_or_fall_back()
    {
        var (env, resolver) = await CreateAsync();
        await using (env)
        {
            var branding = env.Services.GetRequiredService<BrandingService>();
            Assert.False(branding.Current.IsCustom);
            Assert.Equal("ContextIndex", branding.ProductName);
            resolver.Add(PluginExtensionPoints.Branding, new TestBranding());
            var brand = new BrandingService(resolver).Current;
            Assert.Equal("Acme Knowledge", brand.ProductName);
            Assert.NotNull(brand.Logo);
            Assert.Null(brand.Favicon); // an SVG with a script is dropped
            Assert.Contains("--ci-accent: #ff6600;", brand.ThemeCss, StringComparison.Ordinal);
            Assert.Contains("rgb(255, 120, 0)", brand.ThemeCss, StringComparison.Ordinal);
            Assert.DoesNotContain("display:none", brand.ThemeCss, StringComparison.Ordinal);
            Assert.Equal(3, brand.Problems.Count);

            try
            {
                EmailLayout.Branding = () => new EmailBrandOverride(brand.ProductName, brand.EmailLogoPng, brand.EmailAccent);
                var html = EmailLayout.PreviewHtml(new EmailContent { Culture = "en", Subject = "S", Title = "T", Paragraphs = ["Hello"] });
                Assert.Contains("Acme Knowledge", html, StringComparison.Ordinal);
                Assert.Contains("#ff6600", html, StringComparison.Ordinal);
                Assert.Equal(TestBranding.Png, EmailLayout.Logo);
            }
            finally
            {
                EmailLayout.Branding = null;
            }

            var host = env.Services.GetRequiredService<ExecutionProviderHost>();
            var nvidia = new EmbeddingGpu { StableId = "gpu-1", Name = "NVIDIA RTX", VendorId = 0x10DE, AdapterIndex = 0 };
            using var options = new Microsoft.ML.OnnxRuntime.SessionOptions();
            Assert.Null(host.ConfigureEmbeddingSession(options, nvidia, "model"));
            var pack = new TestExecutionPack();
            resolver.Add(PluginExtensionPoints.ExecutionProviders, pack);
            Assert.Equal("cuda", host.ConfigureEmbeddingSession(options, nvidia, "model"));
            Assert.Null(host.ConfigureEmbeddingSession(options, nvidia with { VendorId = 0x8086, Name = "Intel" }, "model"));
            resolver.Clear(PluginExtensionPoints.ExecutionProviders);
            resolver.Add(PluginExtensionPoints.ExecutionProviders, new TestExecutionPack(fail: true));
            Assert.Null(host.ConfigureEmbeddingSession(options, nvidia, "model"));
            Assert.Contains(resolver.Fallbacks, f => f.Point == PluginExtensionPoints.ExecutionProviders);
            Assert.Equal(ExecutionProviderHost.BuiltIn, host.Describe().BuiltIn);
        }
    }

    [Fact]
    public async Task The_plugin_catalog_is_shown_only_when_a_trusted_publisher_signed_it()
    {
        var publisher = PublisherKeys.Generate();
        // acme.future needs the revision after the current one, so it stays incompatible whenever the plugin API grows.
        var index = Encoding.UTF8.GetBytes($$"""
            {"format":"contextindex-plugin-catalog","formatVersion":1,"version":"2026.11.25","plugins":[
              {"id":"contextindex.mcp-write","name":"MCP write tools","version":"1.0.0","publisher":"ContextIndex","url":"https://example.org/mcp",
               "capabilities":["mcp-tools","no-such-capability"],"pluginApi":"1.3","premium":true},
              {"id":"acme.future","name":"Future","version":"1.0.0","pluginApi":"1.{{PluginApiRevisions.Current + 1}}"}]}
            """);
        var signature = PackageSigner.Sign(new Dictionary<string, string> { ["index.json"] = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(index)) },
            PluginCatalogService.CatalogId, "2026.11.25", "ContextIndex", publisher.PrivateKeyPem);
        var (env, _) = await CreateAsync();
        await using (env)
        {
            var http = new FakeHttp(new Dictionary<string, byte[]> { ["https://plugins.example.org/index.json"] = index, ["https://plugins.example.org/index.json.sig"] = signature });
            var service = new PluginCatalogService(env.Services.GetRequiredService<ExtensionStateStore>(), http, env.Services.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<PluginCatalogService>.Instance);
            var trusted = new TrustedPublisherKey("ContextIndex", PublisherKeys.ParsePublicKey(publisher.PublicKey));
            var (entries, verification, version, error, _, _) = await service.FetchAsync("https://plugins.example.org/index.json",
                f => f == PublisherKeys.Fingerprint(publisher.PublicKey) ? trusted : null, Ct);
            Assert.Null(error);
            Assert.Equal(PackageSignatureState.Trusted, verification!.State);
            Assert.Equal("2026.11.25", version);
            Assert.Equal(2, entries.Count);
            Assert.Equal(["mcp-tools"], entries[0].Capabilities);
            Assert.True(entries[0].Compatible && entries[0].Premium);
            Assert.False(entries[1].Compatible);

            var untrusted = await service.FetchAsync("https://plugins.example.org/index.json", _ => null, Ct);
            Assert.Empty(untrusted.Entries);
            Assert.Contains("trusted", untrusted.Error, StringComparison.Ordinal);
            http.Files["https://plugins.example.org/index.json"] = [.. index, (byte)' '];
            Assert.NotNull((await service.FetchAsync("https://plugins.example.org/index.json", f => trusted, Ct)).Error);

            // Off by default; switching it on needs an https address and is audited.
            Assert.False((await service.GetAsync(TestEnvironment.Admin, Ct)).Enabled);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.RefreshAsync(TestEnvironment.Admin, Ct));
            await Assert.ThrowsAsync<ValidationException>(() => service.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, "http://insecure.example.org"), Ct));
            Assert.True((await service.SetAsync(TestEnvironment.Admin, new PluginCatalogSettingsRequest(true, "https://plugins.example.org/index.json"), Ct)).Enabled);
            Assert.Single(await AuditAsync(env, "plugin.catalog.settings-changed"));
        }
    }

    private sealed class FakeHttp(Dictionary<string, byte[]> files) : IHttpClientFactory
    {
        public Dictionary<string, byte[]> Files { get; } = files;

        public HttpClient CreateClient(string name) => new(new Handler(Files));

        private sealed class Handler(Dictionary<string, byte[]> files) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(files.TryGetValue(request.RequestUri!.ToString(), out var bytes)
                    ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) }
                    : new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("Timed out.");
            await Task.Delay(20, Ct);
        }
    }
}
