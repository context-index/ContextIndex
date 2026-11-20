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
        // A release candidate of the minimum version is older than the minimum; a development build compares by its numeric version.
        Assert.NotNull(PluginManifestReader.CheckCompatibility(manifest, SemanticVersion.Parse("1.0.0-rc.1"), false, 1));
        Assert.Null(PluginManifestReader.CheckCompatibility(manifest, SemanticVersion.Parse("1.0.0-dev+abc"), true, 1));
    }
}
