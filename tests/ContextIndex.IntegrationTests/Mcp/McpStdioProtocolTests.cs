// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Projects;
using ModelContextProtocol.Client;

namespace ContextIndex.IntegrationTests.Mcp;

/// <summary>The indexed shop-system corpus (plus an archive project) in a temporary data directory, served by <c>contextindex mcp</c>.</summary>
public sealed class McpStdioFixture : IAsyncLifetime
{
    private TestEnvironment? env;

    public TestEnvironment Environment => env ?? throw new InvalidOperationException("Not initialized.");

    public async ValueTask InitializeAsync()
    {
        env = await TestEnvironment.CreateAsync();
        await ShopSystemCorpus.CreateAndIndexAsync(env.Services, Path.Combine(env.Root, "sources", "shop-system"));
        var archive = Path.Combine(env.Root, "sources", "archive");
        Directory.CreateDirectory(archive);
        await File.WriteAllTextAsync(Path.Combine(archive, "archive.sql"),
            "CREATE TABLE archive.Orders (\n    Id INT NOT NULL PRIMARY KEY,\n    ArchivedAt DATETIME2 NOT NULL\n);\n");
        await env.CreateProjectAsync("shop-archive", ("schema", archive, SourceKind.Code));
        await env.IndexAsync("shop-archive");
    }

    /// <summary>Starts the command-line tool's stdio MCP server as a child process on the test data directory.</summary>
    public Task<McpClient> ConnectAsync(params string[] extraArguments) => ConnectAsync(null, extraArguments);

    public async Task<McpClient> ConnectAsync(McpClientOptions? options, params string[] extraArguments)
    {
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "contextindex-cli",
            Command = "dotnet",
            Arguments = [CliAssembly(), "mcp", "--data", Environment.DataDirectory, .. extraArguments],
            ShutdownTimeout = TimeSpan.FromSeconds(10),
        });
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        return await McpClient.CreateAsync(transport, options, cancellationToken: timeout.Token);
    }

    /// <summary>The built command-line tool (same configuration as the test assembly).</summary>
    public static string CliAssembly()
    {
        var root = PluginLoaderTests.FindRepositoryRoot() ?? throw new InvalidOperationException("Repository root not found.");
        var output = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var (configuration, framework) = (output.Parent!.Name, output.Name);
        var path = Path.Combine(root, "src", "ContextIndex.Cli", "bin", configuration, framework, "contextindex.dll");
        Assert.True(File.Exists(path), $"The command-line tool was not built: {path}");
        return path;
    }

    public async ValueTask DisposeAsync()
    {
        if (env is not null) await env.DisposeAsync();
    }
}

/// <summary>MCP protocol conformance of the local stdio server (<c>contextindex mcp --data dir</c>).</summary>
public sealed class McpStdioProtocolTests(McpStdioFixture fixture) : IClassFixture<McpStdioFixture>
{
    [Fact]
    public async Task Stdio_server_lists_tools_and_answers_every_tool_with_citations()
    {
        await using var client = await fixture.ConnectAsync();
        Assert.Equal("contextindex", client.ServerInfo?.Name);
        Assert.Equal(ContextIndex.Core.Versioning.ProductInfo.Current.Version, client.ServerInfo?.Version);
        await McpTestSupport.AssertToolListAsync(client);
        // The CLI process has no hash-test embedding provider: hybrid search degrades to keyword with a warning.
        await McpTestSupport.AssertEveryToolWorksAsync(client, expectSemantic: false);
        var search = await McpTestSupport.CallOkAsync(client, "search_knowledge", new() { ["query"] = "orders" });
        Assert.Contains(search.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.Contains("keyword", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Stdio_maps_the_indexed_source_inside_a_declared_root()
    {
        var root = new Uri(Path.Combine(fixture.Environment.Root, "sources", "shop-system")).AbsoluteUri;
#pragma warning disable MCP9005
        var options = CitationProtocol.ClientWithRoots(() => [new() { Uri = root }]);
#pragma warning restore MCP9005
        await using var client = await fixture.ConnectAsync(options);
        var citation = await CitationProtocol.ReadCitationAsync(client);
        Assert.Equal(root + "/database/schema.sql", citation.GetProperty("localUri").GetString());
    }

    [Fact]
    public async Task Stdio_errors_are_tool_results_and_limits_apply()
    {
        await using var client = await fixture.ConnectAsync();
        await McpTestSupport.AssertErrorsAreToolResultsAsync(client);
        await McpTestSupport.AssertPaginationAndLimitsAsync(client);
    }
}
