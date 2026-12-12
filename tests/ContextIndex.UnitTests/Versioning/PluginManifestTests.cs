// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Versioning;

namespace ContextIndex.UnitTests.Versioning;

public sealed class PluginManifestTests
{
    private const string Valid = """
        {
          // comments and trailing commas are tolerated
          "schemaVersion": 1,
          "id": "acme.proto-analyzer",
          "name": "Proto analyzer",
          "version": "2.1.0",
          "publisher": { "name": "Acme", "url": "https://acme.example" },
          "license": "Apache-2.0 OR MIT",
          "url": "https://acme.example/plugins/proto",
          "pluginApiVersion": 1,
          "sdkVersion": "1.0.0",
          "host": { "minVersion": "1.0.0", "maxVersion": "2.0.0" },
          "capabilities": ["content-analyzer", "source-connector"],
          "dependencies": [{ "id": "acme.base", "minVersion": "1.0.0" }],
          "activation": { "requiresRestart": true },
          "extensions": { "catalog": { "category": "languages" } },
        }
        """;

    private static PluginManifest Parse(string json)
    {
        var manifest = PluginManifestReader.Parse(Encoding.UTF8.GetBytes(json), out var error);
        Assert.True(manifest is not null, error);
        return manifest;
    }

    [Fact]
    public void The_model_placement_capability_needs_plugin_api_1_1_and_older_plugins_keep_loading()
    {
        // 1.1 introduced model placement; later additive revisions (1.2: embedding placement, 1.3: license format 2) keep it.
        Assert.Equal(1, PluginSdk.ApiVersion);
        Assert.True(PluginSdk.ApiMinorVersion >= 1);
        Assert.Contains(PluginCapabilities.ModelPlacement, PluginCapabilities.All);
        Assert.False(PluginCapabilities.RequiresRestart(PluginCapabilities.ModelPlacement));
        var host = SemanticVersion.Parse("1.5.0");
        // Without the revision: invalid (the capability is newer than API 1.0).
        var old = Parse(Valid.Replace("[\"content-analyzer\", \"source-connector\"]", "[\"model-placement\"]", StringComparison.Ordinal));
        Assert.Contains(PluginManifestReader.Validate(old), e => e.Contains("pluginApiMinorVersion", StringComparison.Ordinal));
        // With it: valid, loads on a 1.1 host, refused by a 1.0 host.
        var placement = Parse(Valid.Replace("\"pluginApiVersion\": 1,", "\"pluginApiVersion\": 1, \"pluginApiMinorVersion\": 1,", StringComparison.Ordinal)
            .Replace("[\"content-analyzer\", \"source-connector\"]", "[\"model-placement\"]", StringComparison.Ordinal));
        Assert.Empty(PluginManifestReader.Validate(placement));
        Assert.Null(PluginManifestReader.CheckCompatibility(placement, host, false, PluginSdk.ApiVersion));
        Assert.Equal("The plugin needs plugin API 1.1; this ContextIndex supports plugin API 1.0.",
            PluginManifestReader.CheckCompatibility(placement, host, false, PluginSdk.ApiVersion, 0));
        // A plugin built for API 1.0 (no revision) loads on the 1.1 host.
        Assert.Null(PluginManifestReader.CheckCompatibility(Parse(Valid), host, false, PluginSdk.ApiVersion));
        Assert.Equal(0, Parse(Valid).PluginApiMinorVersion);
        Assert.Contains(PluginManifestReader.Validate(Parse(Valid.Replace("\"pluginApiVersion\": 1,", "\"pluginApiVersion\": 1, \"pluginApiMinorVersion\": -1,",
            StringComparison.Ordinal))), e => e.Contains("negative", StringComparison.Ordinal));
        Assert.Equal(1, ModelPlacementApi.Version);
    }

    [Fact]
    public void The_embedding_placement_capability_needs_plugin_api_1_2()
    {
        Assert.Contains(PluginCapabilities.EmbeddingPlacement, PluginCapabilities.All);
        Assert.False(PluginCapabilities.RequiresRestart(PluginCapabilities.EmbeddingPlacement));
        var host = SemanticVersion.Parse("1.5.0");
        var needs11 = Parse(Valid.Replace("\"pluginApiVersion\": 1,", "\"pluginApiVersion\": 1, \"pluginApiMinorVersion\": 1,", StringComparison.Ordinal)
            .Replace("[\"content-analyzer\", \"source-connector\"]", "[\"embedding-placement\"]", StringComparison.Ordinal));
        Assert.Contains(PluginManifestReader.Validate(needs11), e => e.Contains("pluginApiMinorVersion", StringComparison.Ordinal));
        var placement = Parse(Valid.Replace("\"pluginApiVersion\": 1,", "\"pluginApiVersion\": 1, \"pluginApiMinorVersion\": 2,", StringComparison.Ordinal)
            .Replace("[\"content-analyzer\", \"source-connector\"]", "[\"embedding-placement\", \"model-placement\"]", StringComparison.Ordinal));
        Assert.Empty(PluginManifestReader.Validate(placement));
        Assert.Null(PluginManifestReader.CheckCompatibility(placement, host, false, PluginSdk.ApiVersion));
        Assert.Equal("The plugin needs plugin API 1.2; this ContextIndex supports plugin API 1.1.",
            PluginManifestReader.CheckCompatibility(placement, host, false, PluginSdk.ApiVersion, 1));
        Assert.Equal(1, EmbeddingPlacementApi.Version);
    }

    [Fact]
    public void The_indexing_engine_capability_needs_plugin_api_1_3()
    {
        Assert.Contains(PluginCapabilities.IndexingEngine, PluginCapabilities.All);
        Assert.Equal(3, PluginCapabilities.MinorVersionOf(PluginCapabilities.IndexingEngine));
        Assert.False(PluginCapabilities.RequiresRestart(PluginCapabilities.IndexingEngine));
        var host = SemanticVersion.Parse("1.5.0");
        var engine = Valid.Replace("[\"content-analyzer\", \"source-connector\"]", "[\"indexing-engine\"]", StringComparison.Ordinal);
        // Revision 2 is not enough for the capability.
        Assert.Contains(PluginManifestReader.Validate(Parse(engine.Replace("\"pluginApiVersion\": 1,", "\"pluginApiVersion\": 1, \"pluginApiMinorVersion\": 2,",
            StringComparison.Ordinal))), e => e.Contains("pluginApiMinorVersion", StringComparison.Ordinal));
        var valid = Parse(engine.Replace("\"pluginApiVersion\": 1,", "\"pluginApiVersion\": 1, \"pluginApiMinorVersion\": 3,", StringComparison.Ordinal));
        Assert.Empty(PluginManifestReader.Validate(valid));
        Assert.Null(PluginManifestReader.CheckCompatibility(valid, host, false, PluginSdk.ApiVersion));
        Assert.Equal("The plugin needs plugin API 1.3; this ContextIndex supports plugin API 1.2.",
            PluginManifestReader.CheckCompatibility(valid, host, false, PluginSdk.ApiVersion, 2));
        Assert.True(IndexingEngineApi.IsValidSchedulerId("acme.indexing/multi-gpu"));
        Assert.False(IndexingEngineApi.IsValidSchedulerId("Acme GPU"));
        Assert.Equal(2, IndexingEngineApi.Version);
    }

    [Fact]
    public void A_complete_manifest_is_valid()
    {
        var manifest = Parse(Valid);
        Assert.Empty(PluginManifestReader.Validate(manifest));
        Assert.Equal("acme.proto-analyzer", manifest.Id);
        Assert.True(manifest.Extensions.HasValue);
    }

    [Theory]
    [InlineData("\"schemaVersion\": 1", "\"schemaVersion\": 2", "schemaVersion")]
    [InlineData("\"acme.proto-analyzer\"", "\"Acme Proto\"", "id must")]
    [InlineData("\"version\": \"2.1.0\"", "\"version\": \"2.1\"", "version must")]
    [InlineData("\"Apache-2.0 OR MIT\"", "\"MIT OR\"", "SPDX")]
    [InlineData("\"https://acme.example/plugins/proto\"", "\"http://acme.example\"", "url must be an https URL")]
    [InlineData("\"pluginApiVersion\": 1", "\"pluginApiVersion\": 0", "pluginApiVersion")]
    [InlineData("\"maxVersion\": \"2.0.0\"", "\"maxVersion\": \"0.5.0\"", "host.maxVersion")]
    [InlineData("\"content-analyzer\", \"source-connector\"", "\"teleporter\"", "Unknown capability")]
    [InlineData("\"requiresRestart\": true", "\"requiresRestart\": false", "requiresRestart must be true")]
    [InlineData("\"name\": \"Acme\"", "\"name\": \"\"", "publisher.name")]
    public void Invalid_fields_are_reported(string original, string replacement, string expected)
    {
        Assert.Contains(original, Valid, StringComparison.Ordinal);
        var errors = PluginManifestReader.Validate(Parse(Valid.Replace(original, replacement, StringComparison.Ordinal)));
        Assert.Contains(errors, e => e.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Unknown_properties_and_oversized_documents_are_rejected()
    {
        Assert.Null(PluginManifestReader.Parse(Encoding.UTF8.GetBytes("{ \"schemaVersion\": 1, \"licenseKey\": \"ABC\" }"), out var unknown));
        Assert.Contains("licenseKey", unknown, StringComparison.Ordinal);
        Assert.Null(PluginManifestReader.Parse(new byte[PluginManifestReader.MaxBytes + 1], out var large));
        Assert.Contains("larger", large, StringComparison.Ordinal);
        Assert.Null(PluginManifestReader.Parse(Encoding.UTF8.GetBytes("not json"), out _));
    }

    [Theory]
    [InlineData("MIT", true)]
    [InlineData("Apache-2.0", true)]
    [InlineData("GPL-2.0+", true)]
    [InlineData("(MIT OR Apache-2.0) AND BSD-3-Clause", true)]
    [InlineData("GPL-2.0-only WITH Classpath-exception-2.0", true)]
    [InlineData("", false)]
    [InlineData("MIT OR", false)]
    [InlineData("(MIT", false)]
    [InlineData("MIT Apache-2.0", false)]
    [InlineData("MIT; rm -rf", false)]
    public void Spdx_expressions_are_checked(string value, bool valid) => Assert.Equal(valid, PluginManifestReader.IsSpdxExpression(value));

    [Fact]
    public void Compatibility_follows_the_api_version_and_the_host_range()
    {
        var manifest = Parse(Valid);
        Assert.Null(PluginManifestReader.CheckCompatibility(manifest, SemanticVersion.Parse("1.4.0"), false, 1));
        Assert.Contains("plugin API 2", PluginManifestReader.CheckCompatibility(manifest, SemanticVersion.Parse("1.4.0"), false, 2), StringComparison.Ordinal);
        Assert.Contains("1.0.0 or later", PluginManifestReader.CheckCompatibility(manifest, SemanticVersion.Parse("0.9.0"), false, 1), StringComparison.Ordinal);
        Assert.Contains("below 2.0.0", PluginManifestReader.CheckCompatibility(manifest, SemanticVersion.Parse("2.0.0"), false, 1), StringComparison.Ordinal);
        // Prerelease and development hosts belong to the release line of their MAJOR.MINOR.PATCH.
        Assert.Null(PluginManifestReader.CheckCompatibility(manifest, SemanticVersion.Parse("1.0.0-rc.1"), false, 1));
        Assert.Null(PluginManifestReader.CheckCompatibility(manifest, SemanticVersion.Parse("1.0.0-dev+abc"), true, 1));
        Assert.Contains("below 2.0.0", PluginManifestReader.CheckCompatibility(manifest, SemanticVersion.Parse("2.0.0-rc.1"), false, 1), StringComparison.Ordinal);
        Assert.Contains("below 2.0.0", PluginManifestReader.CheckCompatibility(manifest, SemanticVersion.Parse("2.0.0-dev+abc"), true, 1), StringComparison.Ordinal);
    }

    private static PluginManifest WithHostRange(string min, string? max) =>
        Parse(Valid.Replace("\"host\": { \"minVersion\": \"1.0.0\", \"maxVersion\": \"2.0.0\" }",
            "\"host\": { \"minVersion\": \"" + min + "\"" + (max is null ? "" : ", \"maxVersion\": \"" + max + "\"") + " }", StringComparison.Ordinal));

    /// <summary>The first release is 0.9.0-beta.1: plugins declaring minVersion 0.9.0 load on it and on 0.9.0 development builds.</summary>
    [Theory]
    // host, development build, minVersion, maxVersion, compatible
    [InlineData("0.9.0-beta.1", false, "0.9.0", null, true)]
    [InlineData("0.9.0-beta.1+0123456789ab", false, "0.9.0", null, true)]
    [InlineData("0.9.0-rc.1", false, "0.9.0", null, true)]
    [InlineData("0.9.0-dev", true, "0.9.0", null, true)]
    [InlineData("0.9.0-dev+0123456789ab", true, "0.9.0", null, true)]
    [InlineData("0.9.0", false, "0.9.0", null, true)]
    [InlineData("0.9.1", false, "0.9.0", "1.0.0", true)]
    [InlineData("0.10.0-dev+0123456789ab", true, "0.9.0", "1.0.0", true)]
    // A plugin for a later line is still refused by the beta and by older development builds.
    [InlineData("0.9.0-beta.1", false, "0.9.1", null, false)]
    [InlineData("0.9.0-beta.1", false, "1.0.0", null, false)]
    [InlineData("0.9.0-dev+0123456789ab", true, "1.0.0", null, false)]
    // A prerelease minimum is compared exactly against prerelease hosts.
    [InlineData("0.9.0-beta.1", false, "0.9.0-beta.2", null, false)]
    [InlineData("0.9.0-beta.2", false, "0.9.0-beta.2", null, true)]
    [InlineData("0.9.0-rc.1", false, "0.9.0-beta.2", null, true)]
    [InlineData("0.9.0-dev+0123456789ab", true, "0.9.0-beta.2", null, true)]
    // The exclusive maximum excludes its whole line, including prereleases and development builds.
    [InlineData("1.0.0-beta.1", false, "0.9.0", "1.0.0", false)]
    [InlineData("1.0.0-dev+0123456789ab", true, "0.9.0", "1.0.0", false)]
    [InlineData("1.0.0-beta.1", false, "0.9.0", "1.0.0-rc.1", true)]
    [InlineData("1.0.0-rc.1", false, "0.9.0", "1.0.0-rc.1", false)]
    public void Prerelease_and_development_hosts_compare_by_their_release_line(string host, bool development, string min, string? max, bool compatible)
    {
        var manifest = WithHostRange(min, max);
        Assert.Empty(PluginManifestReader.Validate(manifest));
        var problem = PluginManifestReader.CheckCompatibility(manifest, SemanticVersion.Parse(host), development, PluginSdk.ApiVersion);
        Assert.True(compatible == (problem is null), problem ?? "compatible");
    }

    [Theory]
    [InlineData("0.9.0-beta.6", null, "paid", true)]
    [InlineData("0.9.0-rc.1", "0.9.0-rc.1", "paid", true)]
    [InlineData("0.9.1", null, "paid", true)]
    [InlineData("1.0.0", "1.0.0", "paid", true)]
    [InlineData("0.9.0-beta.5", null, "paid", false)]
    [InlineData("0.9.0", null, "paid", false)] // the line bound 0.9.0 still accepts 0.9.0-beta.5, which refuses the member
    [InlineData("0.8.0", null, "paid", false)]
    [InlineData("0.9.0-beta.6", "0.9.0-beta.5", "paid", false)]
    [InlineData("0.9.0-beta.6", null, "free", false)]
    public void A_basic_level_needs_a_paid_model_and_hosts_that_read_the_member(string min, string? builtFor, string model, bool valid)
    {
        var manifest = Parse(Valid.Replace("\"host\": { \"minVersion\": \"1.0.0\", \"maxVersion\": \"2.0.0\" },",
            $"\"host\": {{ \"minVersion\": \"{min}\" }},{(builtFor is null ? "" : $" \"hostVersion\": \"{builtFor}\",")} \"pricing\": {{ \"model\": \"{model}\", \"basicLevel\": true }},",
            StringComparison.Ordinal));
        Assert.True(manifest.Pricing!.BasicLevel);
        var errors = PluginManifestReader.Validate(manifest);
        Assert.True(valid == (errors.Count == 0), string.Join(" ", errors));
        if (valid)
            Assert.NotNull(PluginManifestReader.CheckCompatibility(manifest, SemanticVersion.Parse("0.9.0-beta.5"), false, PluginSdk.ApiVersion));
        // Without the member the same range stays valid (scenario A and plain paid plugins are unchanged).
        Assert.Empty(PluginManifestReader.Validate(manifest with { Pricing = manifest.Pricing with { BasicLevel = false, Model = "paid" } }));
    }
}
