// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Indexing.Analysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>Compiles small test plugins with Roslyn (no plugin binaries are kept in the repository).</summary>
internal static class TestPluginCompiler
{
    public static void Compile(string assemblyName, string source, string outputPath)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal) || Path.GetFileName(p) is "netstandard.dll" or "mscorlib.dll")
            .Append(typeof(IContextIndexPlugin).Assembly.Location)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create(assemblyName, [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        using var output = File.Create(outputPath);
        var result = compilation.Emit(output);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
    }

    public const string ConnectorPlugin = """
        using System.Threading;
        using System.Threading.Tasks;
        using ContextIndex.Core.Plugins;
        using ContextIndex.Core.Projects;

        namespace Acme;

        public sealed class AcmePlugin : IContextIndexPlugin
        {
            public string Id => "acme-connector";
            public string DisplayName => "Acme connector";
            public string Version => "2.1.0";
            public void Register(IPluginRegistration registration)
            {
                registration.AddSourceConnector(new AcmeConnector());
                registration.AddContentAnalyzer(new AcmeAnalyzer());
            }
        }

        public sealed class AcmeConnector : ISourceConnector
        {
            public string Id => "acme";
            public string DisplayName => "Acme";
            public int Priority => -100;
            public bool CanHandle(SourceFolder folder) => false;
            public Task<SourceSnapshot> ScanAsync(SourceFolder folder, SourceScanOptions options, CancellationToken cancellationToken) =>
                throw new System.NotSupportedException();
            public Task<byte[]> ReadAsync(SourceFolder folder, SourceEntry entry, CancellationToken cancellationToken) =>
                throw new System.NotSupportedException();
        }

        public sealed class AcmeAnalyzer : IContentAnalyzer
        {
            public string Id => "acme";
            public string DisplayName => "Acme files";
            public string Version => "1";
            public int Priority => 1;
            public bool CanAnalyze(SourceFileDescriptor file) => file.Extension == ".acme";
            public Task<ContextIndex.Core.Knowledge.DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken) =>
                Task.FromResult(new ContextIndex.Core.Knowledge.DocumentAnalysis());
        }
        """;
}

/// <summary>Plugins contributing services (source connectors, embedding providers) are activated and deactivated by a restart.</summary>
public sealed class PluginRestartTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly PluginWebFactory factory = new();
    private HttpClient admin = null!;

    public async ValueTask InitializeAsync()
    {
        TestPluginCompiler.Compile("Acme.ConnectorPlugin", TestPluginCompiler.ConnectorPlugin,
            Path.Combine(factory.DataDirectory, "plugins", "acme", "Acme.ConnectorPlugin.dll"));
        await factory.EnsureAdminAsync();
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
    }

    public async ValueTask DisposeAsync()
    {
        admin.Dispose();
        await factory.DisposeAsync();
    }

    /// <summary>What a restart does: read the database approvals before the container is built, then load.</summary>
    private PluginRuntime Restart()
    {
        var database = factory.Services.GetRequiredService<EffectiveDatabase>();
        var module = DatabaseBootstrap.Module(factory.Services.GetRequiredService<IReadOnlyList<IDatabaseProviderModule>>(), database.Provider);
        var paths = factory.Services.GetRequiredService<DataPaths>();
        var runtime = new PluginRuntime(new PluginOptions { Enabled = true }, paths.PluginsDirectory, Path.Combine(factory.Root, "native-restart"), NullLogger.Instance, isDevelopment: true);
        runtime.LoadAtStartup(() => PluginApprovalBootstrap.ReadApprovals(module, database, paths, NullLogger.Instance));
        return runtime;
    }

    [Fact]
    public async Task Connector_plugins_require_a_restart_to_activate_and_to_deactivate()
    {
        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct);
        var plugin = overview.GetProperty("plugins").EnumerateArray().Single(p => p.GetProperty("path").GetString() == "acme/Acme.ConnectorPlugin.dll");
        // Read from the metadata without running the plugin.
        Assert.Equal("acme-connector", plugin.GetProperty("expectedPluginId").GetString());
        Assert.Equal("2.1.0", plugin.GetProperty("version").GetString());
        Assert.Empty(Restart().Describe());

        var approved = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path = "acme/Acme.ConnectorPlugin.dll", sha256 = plugin.GetProperty("sha256").GetString(),
            manifestSha256 = plugin.GetProperty("manifestSha256").GetString(), confirmPluginId = "acme-connector",
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var result = await approved.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("restart-required", result.GetProperty("outcome").GetString());
        Assert.Contains("Restart ContextIndex", result.GetProperty("message").GetString());
        var info = result.GetProperty("plugin");
        Assert.Equal("requires-restart", info.GetProperty("status").GetString());
        Assert.True(info.GetProperty("contributesServices").GetBoolean());
        Assert.Equal(["source-connector:acme", "content-analyzer:acme"], info.GetProperty("contributions").EnumerateArray().Select(c => c.GetString()));
        // Nothing of the plugin is used until the restart, not even its analyzer.
        Assert.DoesNotContain(factory.Services.GetRequiredService<AnalyzerRegistry>().Describe(), a => a.Id == "acme");
        Assert.DoesNotContain(factory.Services.GetServices<ISourceConnector>(), c => c.Id == "acme");

        // After a restart the approval from the database is applied before services are registered.
        var restarted = Restart();
        var state = Assert.Single(restarted.Describe());
        Assert.Equal(PluginRuntimeState.Active, state.State);
        Assert.True(state.LoadedAtStartup);
        Assert.Equal("acme", Assert.Single(restarted.StartupSourceConnectors).Id);
        Assert.Equal("acme", Assert.Single(Assert.Single(restarted.Current.Plugins).ContentAnalyzers).Id);
        // Revoking such a plugin in a running host only takes effect at the next restart.
        var deactivation = restarted.Deactivate(state.Sha256);
        Assert.Equal(PluginActivationOutcome.DeactivationRequiresRestart, deactivation.Outcome);
        Assert.True(restarted.Describe(state.Sha256)!.RevokedPendingRestart);
        Assert.Single(restarted.Current.Plugins);

        var revoked = await admin.DeleteAsync($"/api/v1/admin/plugins/approvals/{state.Sha256}", Ct);
        Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
        Assert.Equal("not-approved", (await revoked.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("plugin").GetProperty("status").GetString());
        Assert.Empty(Restart().Describe());
        Assert.Equal(["plugin.approved", "plugin.restart-required", "plugin.revoked"], await factory.AuditActionsAsync());
    }
}
