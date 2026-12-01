// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// The diagram-parser and embedding-provider extension points, exercised with plugins compiled by Roslyn: a diagram
/// parser is activated by approval without a restart and parses fenced blocks of its language in Markdown; an embedding
/// provider needs a restart, after which its factory is registered and produces vectors.
/// </summary>
public sealed class PluginContributionTests : IAsyncLifetime
{
    private const string DiagramPlugin = """
        using ContextIndex.Core.Knowledge;
        using ContextIndex.Core.Plugins;

        namespace Acme.Flow;

        public sealed class FlowPlugin : IContextIndexPlugin
        {
            public string Id => "acme-flow";
            public string DisplayName => "Acme flow diagrams";
            public string Version => "1.0.0";
            public void Register(IPluginRegistration registration) => registration.AddDiagramParser(new FlowParser());
        }

        /// <summary>"acmeflow" blocks: one "A -> B" dependency per line.</summary>
        public sealed class FlowParser : IDiagramParser
        {
            public string Id => "acme-flow";
            public string DisplayName => "Acme flow";
            public string Version => "1";
            public bool CanParse(string language) => language == "acmeflow";
            public DocumentAnalysis Parse(AnalysisContext context, string diagramText, int firstLine)
            {
                var analysis = new DocumentAnalysis();
                var lines = diagramText.Split('\n');
                for (var i = 0; i < lines.Length; i++)
                {
                    var parts = lines[i].Split("->");
                    if (parts.Length != 2) continue;
                    var from = parts[0].Trim();
                    var to = parts[1].Trim();
                    foreach (var name in new[] { from, to })
                        analysis.Entities.Add(new ExtractedEntity { Key = "feature:" + name.ToLowerInvariant(), Kind = "feature", Name = name,
                            StartLine = firstLine + i, EndLine = firstLine + i, Certainty = context.FactCertainty });
                    analysis.Relations.Add(new ExtractedRelation { FromKey = "feature:" + from.ToLowerInvariant(), ToKey = "feature:" + to.ToLowerInvariant(),
                        Kind = "depends_on", Certainty = context.FactCertainty, Line = firstLine + i });
                }
                return analysis;
            }
        }
        """;

    private const string EmbeddingPlugin = """
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading;
        using System.Threading.Tasks;
        using ContextIndex.Core.Plugins;

        namespace Acme.Vectors;

        public sealed class VectorPlugin : IContextIndexPlugin
        {
            public string Id => "acme-vectors";
            public string DisplayName => "Acme vectors";
            public string Version => "1.0.0";
            public void Register(IPluginRegistration registration) => registration.AddEmbeddingProviderFactory(new Factory());
        }

        public sealed class Factory : IEmbeddingProviderFactory
        {
            public string ProviderId => "acme-vectors";
            public string DisplayName => "Acme vectors";
            public IEmbeddingProvider Create(EmbeddingProfile profile, EmbeddingProviderContext context) => new Provider(profile.ModelKey);
        }

        public sealed class Provider(string modelKey) : IEmbeddingProvider
        {
            public string ModelKey => modelKey;
            public int Dimensions => 8;
            public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingAvailability(true, "ok"));
            public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<float[]>>(inputs.Select(text =>
                {
                    var v = new float[8];
                    v[text.Length % 8] = 1;
                    return v;
                }).ToList());
        }
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly PluginWebFactory factory = new();
    private HttpClient admin = null!;

    public async ValueTask InitializeAsync()
    {
        TestPluginCompiler.Compile("Acme.FlowPlugin", DiagramPlugin, Path.Combine(factory.DataDirectory, "plugins", "flow", "Acme.FlowPlugin.dll"));
        TestPluginCompiler.Compile("Acme.VectorPlugin", EmbeddingPlugin, Path.Combine(factory.DataDirectory, "plugins", "vectors", "Acme.VectorPlugin.dll"));
        await factory.EnsureAdminAsync();
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
    }

    public async ValueTask DisposeAsync()
    {
        admin.Dispose();
        await factory.DisposeAsync();
    }

    private async Task<JsonElement> ApproveAsync(string path)
    {
        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct);
        var plugin = overview.GetProperty("plugins").EnumerateArray().Single(p => p.GetProperty("path").GetString() == path);
        var response = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path, sha256 = plugin.GetProperty("sha256").GetString(), manifestSha256 = plugin.GetProperty("manifestSha256").GetString(),
            confirmPluginId = plugin.GetProperty("expectedPluginId").GetString(),
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    [Fact]
    public async Task Diagram_parser_plugins_parse_fenced_blocks_of_their_language_after_approval()
    {
        var folder = Path.Combine(factory.Root, "sources", "flows");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "checkout.md"), "# Checkout\n\n```acmeflow\nCheckout -> Payment\nPayment -> Ledger\n```\n", Ct);
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ProjectService>().CreateAsync(WebTestFactory.Admin, new Project
            {
                Id = "flows", Name = "flows", IndexingMode = IndexingMode.Manual,
                Folders = [new SourceFolder { Name = "docs", Path = folder, Kind = SourceKind.Documentation, GitMode = GitMode.None }],
            });
        }
        Assert.Equal(IndexRunStatus.Succeeded, (await factory.IndexAsync("flows")).Status);
        Assert.Empty(await FeaturesAsync());

        var approved = await ApproveAsync("flow/Acme.FlowPlugin.dll");
        Assert.Equal("activated", approved.GetProperty("outcome").GetString());
        Assert.Equal(["diagram-parser:acme-flow"], approved.GetProperty("plugin").GetProperty("contributions").EnumerateArray().Select(c => c.GetString()));
        var registered = Assert.Single(factory.Services.GetRequiredService<AnalyzerRegistry>().Describe(), a => a.Id == "acme-flow");
        Assert.Equal("diagram", registered.Type);
        Assert.Equal("plugin:acme-flow", registered.Origin);

        var run = await factory.IndexAsync("flows");
        Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        Assert.Equal(1, run.FilesChanged); // re-analyzed because the analyzer set changed
        Assert.Equal(["Checkout", "Ledger", "Payment"], await FeaturesAsync());
        // The diagram's relationships are documented facts with the fence's line numbers as evidence.
        var trace = await admin.GetFromJsonAsync<JsonElement>("/api/v1/graph/trace?key=feature:checkout&project=flows&depth=3", Ct);
        var edges = trace.GetProperty("edges").EnumerateArray().Select(e => (e.GetProperty("from").GetString(), e.GetProperty("to").GetString(),
            e.GetProperty("certainty").GetString(), e.GetProperty("evidence").GetProperty("startLine").GetInt32())).ToList();
        Assert.Contains(("feature:checkout", "feature:payment", "documented", 4), edges);
        Assert.Contains(("feature:payment", "feature:ledger", "documented", 5), edges);
    }

    [Fact]
    public async Task Embedding_provider_plugins_are_registered_after_a_restart_and_produce_vectors()
    {
        var approved = await ApproveAsync("vectors/Acme.VectorPlugin.dll");
        Assert.Equal("restart-required", approved.GetProperty("outcome").GetString());
        Assert.Equal(["embedding-provider:acme-vectors"], approved.GetProperty("plugin").GetProperty("contributions").EnumerateArray().Select(c => c.GetString()));
        // Not used by the running host.
        Assert.DoesNotContain(factory.Services.GetServices<IEmbeddingProviderFactory>(), f => f.ProviderId == "acme-vectors");

        // What a restart does: read the approvals from the database, then load the plugin before services are registered.
        var database = factory.Services.GetRequiredService<EffectiveDatabase>();
        var module = DatabaseBootstrap.Module(factory.Services.GetRequiredService<IReadOnlyList<IDatabaseProviderModule>>(), database.Provider);
        var paths = factory.Services.GetRequiredService<DataPaths>();
        var runtime = new PluginRuntime(new PluginOptions { Enabled = true }, paths.PluginsDirectory, Path.Combine(factory.Root, "native-restart"), NullLogger.Instance, isDevelopment: true);
        runtime.LoadAtStartup(() => PluginApprovalBootstrap.ReadApprovals(module, database, paths, NullLogger.Instance));
        var pluginFactory = Assert.Single(runtime.StartupEmbeddingProviderFactories);
        Assert.Equal("acme-vectors", pluginFactory.ProviderId);
        Assert.Equal(PluginRuntimeState.Active, Assert.Single(runtime.Describe()).State);

        // The registered factory serves profiles of its provider id like a built-in one.
        var provider = pluginFactory.Create(new EmbeddingProfile { Id = "acme", Provider = "acme-vectors", Model = "tiny" },
            new EmbeddingProviderContext { ModelsDirectory = Path.Combine(factory.DataDirectory, "models"), Services = factory.Services });
        Assert.Equal("acme-vectors:tiny@default", provider.ModelKey);
        Assert.True((await provider.CheckAvailabilityAsync(Ct)).Available);
        var vectors = await provider.EmbedAsync(["abc", "abcd"], EmbeddingPurpose.Passage, Ct);
        Assert.Equal(2, vectors.Count);
        Assert.All(vectors, v => Assert.Equal(8, v.Length));
    }

    private async Task<IReadOnlyList<string>> FeaturesAsync()
    {
        var response = await admin.GetFromJsonAsync<JsonElement>("/api/v1/entities?kind=feature&project=flows&pageSize=50", Ct);
        return response.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("name").GetString()!).Order(StringComparer.Ordinal).ToList();
    }
}
