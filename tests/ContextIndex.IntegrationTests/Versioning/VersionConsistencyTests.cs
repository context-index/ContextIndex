// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using ContextIndex.Core.Versioning;

namespace ContextIndex.IntegrationTests.Versioning;

/// <summary>
/// One version everywhere (docs/VERSIONING.md): every ContextIndex assembly, the HTTP API, the CLI (<c>--version</c>, <c>version</c>,
/// <c>info</c>) and - in the MCP protocol tests - both MCP transports report <see cref="ProductInfo.Current"/>.
/// </summary>
public sealed class VersionConsistencyTests(VersionConsistencyTests.Fixture fixture) : IClassFixture<VersionConsistencyTests.Fixture>
{
    public sealed class Fixture : WebTestFactory;

    [Fact]
    public void Every_contextindex_assembly_has_the_same_informational_version()
    {
        // The ContextIndex.Engine.* assemblies are the separately released engine packages (their own version, docs/design/ENGINE-ADOPTION.md):
        // they are not product assemblies and do not follow the product version.
        var files = Directory.GetFiles(AppContext.BaseDirectory, "ContextIndex.*.dll")
            .Where(f => !Path.GetFileName(f).Contains("Tests", StringComparison.Ordinal) && !Path.GetFileName(f).Contains("TestIdentity", StringComparison.Ordinal)
                && !Path.GetFileName(f).StartsWith("ContextIndex.Engine", StringComparison.Ordinal))
            .ToList();
        Assert.True(files.Count >= 10, string.Join(", ", files));
        var versions = files.ToDictionary(f => Path.GetFileName(f), f => AssemblyName.GetAssemblyName(f).Version);
        var informational = files.Select(f => Assembly.LoadFrom(f).GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion).Distinct().ToList();
        Assert.Single(informational);
        Assert.Equal(ProductInfo.Current.Version, ProductInfo.Parse(informational[0], ProductInfo.Current.Channel, null, null, null).Version);
        // Binding identity: the product major version; the plugin contract assemblies follow the plugin API version instead.
        foreach (var (name, version) in versions)
            Assert.Equal(name is "ContextIndex.Core.dll" or "ContextIndex.Plugins.Sdk.dll" ? Core.Plugins.PluginSdk.ApiVersion : (int)ProductInfo.Current.Semantic.Major,
                version!.Major);
    }

    [Fact]
    public async Task The_http_api_reports_the_product_version()
    {
        using var client = fixture.CreateClient();
        var health = await client.GetFromJsonAsync<JsonElement>("/api/v1/health", TestContext.Current.CancellationToken);
        Assert.Equal(ProductInfo.Current.Version, health.GetProperty("version").GetString());
    }

    [Fact]
    public async Task The_cli_reports_the_same_version()
    {
        var data = TestPaths.NewTempDirectory("ci-version-");
        try
        {
            var plain = await CliRunner.RunAsync(data, null, "--version");
            Assert.Equal(0, plain.ExitCode);
            Assert.Equal(ProductInfo.Current.Version, plain.Output.Trim());

            var verbose = await CliRunner.RunAsync(data, null, "version");
            Assert.Equal(0, verbose.ExitCode);
            Assert.StartsWith($"ContextIndex {ProductInfo.Current.Version} ({ProductInfo.Current.Channel}", verbose.Output, StringComparison.Ordinal);
            Assert.Contains("Plugin API: 1", verbose.Output, StringComparison.Ordinal);

            var info = await CliRunner.RunAsync(data, null, "info");
            Assert.True(info.ExitCode == 0, info.Error);
            var json = JsonSerializer.Deserialize<JsonElement>(info.Output);
            Assert.Equal(ProductInfo.Current.Version, json.GetProperty("version").GetString());
            Assert.Equal(ProductInfo.Current.Channel, json.GetProperty("channel").GetString());
        }
        finally
        {
            TestPaths.TryDeleteDirectory(data);
        }
    }
}
