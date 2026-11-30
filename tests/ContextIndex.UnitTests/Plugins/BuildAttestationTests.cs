using System.Text.Json;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.UnitTests.Plugins;

public sealed class BuildAttestationTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("ci-build-").FullName;

    [Fact]
    public void Identity_and_inventory_round_trip_and_detect_changed_added_and_removed_assets()
    {
        var path = Path.Combine(this.directory, "ContextIndex.Core.dll");
        File.WriteAllText(path, "assembly");
        var web = Directory.CreateDirectory(Path.Combine(this.directory, "wwwroot", "css")).FullName;
        var asset = Path.Combine(web, "site.css");
        File.WriteAllText(asset, "initial");
        var key = PublisherKeys.Generate();
        var signed = BuildAttestation.Sign(this.directory, "1.0.0", "abcdef0", DateTimeOffset.UtcNow, key.PrivateKeyPem);
        var copy = JsonSerializer.Deserialize<BuildAttestation>(JsonSerializer.Serialize(signed, BuildAttestation.Json), BuildAttestation.Json)!;
        Assert.True(copy.VerifyIdentity(key.PublicKey));
        Assert.False(copy.VerifyIdentity(PublisherKeys.Generate().PublicKey));
        Assert.False((copy with { Identity = copy.Identity with { Commit = "abcdef1" } }).VerifyIdentity(key.PublicKey));
        Assert.False((copy with { BuiltAt = copy.BuiltAt.AddSeconds(1) }).Matches(this.directory));
        var plugins = Directory.CreateDirectory(Path.Combine(this.directory, "plugins")).FullName;
        File.WriteAllText(Path.Combine(plugins, "plugin.dll"), "installed later");
        Assert.True(copy.Matches(this.directory));
        File.WriteAllText(asset, "changed");
        Assert.False(copy.Matches(this.directory));
        File.WriteAllText(asset, "initial");
        var extra = Path.Combine(web, "extra.js");
        File.WriteAllText(extra, "");
        Assert.False(copy.Matches(this.directory));
        File.Delete(extra);
        File.Delete(asset);
        Assert.False(copy.Matches(this.directory));
    }

    [Fact]
    public void Invalid_manifest_build_policy_is_refused_by_package_reader()
    {
        var exception = Assert.Throws<PluginPackageException>(() => PluginPackageBuilder.ParseManifest("""{ "builds": "sometimes" }"""u8.ToArray()));
        Assert.Contains("builds", exception.Message, StringComparison.Ordinal);
    }

    public void Dispose() => Directory.Delete(this.directory, recursive: true);
}
