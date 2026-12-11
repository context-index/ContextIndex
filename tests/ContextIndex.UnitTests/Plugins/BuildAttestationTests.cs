// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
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
        var signed = BuildAttestation.Sign(this.directory, "1.0.0", new string('a', 40), DateTimeOffset.UtcNow, key.PrivateKeyPem);
        var copy = JsonSerializer.Deserialize<BuildAttestation>(JsonSerializer.Serialize(signed, BuildAttestation.Json), BuildAttestation.Json)!;
        Assert.True(copy.VerifyIdentity(key.PublicKey));
        Assert.False(copy.VerifyIdentity(PublisherKeys.Generate().PublicKey));
        Assert.False((copy with { Payload = copy.Payload + "AAAA" }).VerifyIdentity(key.PublicKey));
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

    [Fact]
    public void Both_verifiers_follow_the_shared_release_vectors()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "fixtures", "build-attestation");
        var expectations = JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllBytes(Path.Combine(folder, "expectations.json")))!;
        var spki = File.ReadAllText(Path.Combine(folder, "public.spki")).Trim();
        foreach (var (name, valid) in expectations)
        {
            var envelope = JsonSerializer.Deserialize<BuildAttestation>(File.ReadAllBytes(Path.Combine(folder, name + ".json")), BuildAttestation.Json)!;
            Assert.Equal(valid, envelope.VerifyIdentity(spki));
        }
    }

    [Fact]
    public void Release_command_emits_an_envelope_the_host_verifies()
    {
        const string version = "1.0.0";
        var commit = new string('a', 40);
        var key = PublisherKeys.Generate();
        var variable = "CI_TEST_ATTEST_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(variable, key.PrivateKeyPem);
        try
        {
            File.WriteAllText(Path.Combine(this.directory, "ContextIndex.Core.dll"), "fixture");
            Assert.Equal(0, ReleaseTool.Program.Main(["attest", this.directory, "--version", version, "--commit", commit,
                "--key-env", variable, "--built-at", "2026-01-01T00:00:00Z"]));
            var bytes = File.ReadAllBytes(Path.Combine(this.directory, BuildAttestation.FileName));
            var document = JsonSerializer.Deserialize<BuildAttestation>(bytes, BuildAttestation.Json)!;
            Assert.True(document.VerifyIdentity(key.PublicKey));
            Assert.True(document.Matches(this.directory));
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
        }
    }

    public void Dispose() => Directory.Delete(this.directory, recursive: true);
}
