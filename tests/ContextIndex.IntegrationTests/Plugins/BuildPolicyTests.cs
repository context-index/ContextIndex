// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Plugins;

public sealed class BuildPolicyTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("ci-policy-").FullName;
    private readonly PublisherKeyPair verifier = PublisherKeys.Generate();

    [Theory]
    [InlineData("official", "official", true)]
    [InlineData("official", "any", true)]
    [InlineData("development", "official", true)]
    [InlineData("development", "any", true)]
    [InlineData("modified", "official", false)]
    [InlineData("modified", "any", true)]
    public void Loads_signed_package_only_on_declared_builds(string expectedState, string declaration, bool allowed)
    {
        var core = Path.Combine(this.directory, "ContextIndex.Core.dll");
        File.WriteAllText(core, "core");
        var signed = BuildAttestation.Sign(this.directory, "1.0.0", new string('a', 40), DateTimeOffset.UtcNow, this.verifier.PrivateKeyPem);
        File.WriteAllBytes(Path.Combine(this.directory, BuildAttestation.FileName), JsonSerializer.SerializeToUtf8Bytes(signed, BuildAttestation.Json));
        if (expectedState == "modified") File.AppendAllText(core, "changed");
        var build = HostBuildState.Verify(this.directory, expectedState == "official" ? this.verifier.PublicKey : "", true, [this.verifier.PublicKey]);
        Assert.Equal(expectedState, build.State);
        Assert.Equal(expectedState == "modified", build.Attestation is null);

        var signer = PublisherKeys.Generate();
        var manifest = JsonNode.Parse(TestPackages.Manifest("test.lines", "1.0.0"))!.AsObject();
        manifest["builds"] = declaration;
        var archive = TestPackages.PackForCurrentHost(new()
        {
            ["Lines.dll"] = TestPackages.Compile("Lines", TestPackages.LinesPlugin("test.lines", "1.0.0", ">")),
            [PluginPackageArchive.ManifestFileName] = JsonSerializer.SerializeToUtf8Bytes(manifest),
        }, new(signer.PrivateKeyPem, "ContextIndex"));
        var plugins = Path.Combine(this.directory, "plugins");
        ZipFile.ExtractToDirectory(new MemoryStream(archive), Path.Combine(plugins, "lines"));
        var options = new PluginOptions { Enabled = true };
        options.Signing.FirstPartyKeyFingerprints.Add(signer.Fingerprint);
        using var runtime = new PluginRuntime(options, plugins, Path.Combine(this.directory, "native"), NullLogger.Instance, expectedState == "development", build, signer.Fingerprint);
        var package = Assert.Single(runtime.Scan().Packages);
        var result = runtime.Activate(package, package.Dependencies.Select(d => d.Sha256).ToHashSet());
        Assert.Equal(allowed ? PluginActivationOutcome.Activated : PluginActivationOutcome.Failed, result.Outcome);
        Assert.Equal(allowed, runtime.Current.Plugins.Count != 0);
        var events = runtime.DrainEvents();
        Assert.Equal(!allowed, events.Any(e => e.Action == "plugin.refused-unofficial-build"));
        Assert.Equal(expectedState == "modified", events.Any(e => e.Action == "plugins.host.build-unofficial"));
        Assert.Single(runtime.Scan().Packages);
    }

    [Fact]
    public void Owner_packages_activate_before_and_after_a_published_core_assembly_changes()
    {
        var darkMode = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_DARK_MODE_PACKAGE");
        var any = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_ANY_PACKAGE");
        var key = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_OWNER_PUBLIC_KEY");
        Assert.SkipWhen(darkMode is null || any is null || key is null, "Supply the external DEV-signed packages and publisher public key.");
        var core = Path.Combine(this.directory, "ContextIndex.Core.dll");
        File.Copy(typeof(Core.Versioning.ProductInfo).Assembly.Location, core);
        var identity = BuildAttestation.Sign(this.directory, Core.Versioning.ProductInfo.Current.Version, new string('a', 40), DateTimeOffset.UtcNow, this.verifier.PrivateKeyPem);
        File.WriteAllBytes(Path.Combine(this.directory, BuildAttestation.FileName), JsonSerializer.SerializeToUtf8Bytes(identity, BuildAttestation.Json));
        var plugins = Path.Combine(this.directory, "plugins");
        ZipFile.ExtractToDirectory(darkMode!, Path.Combine(plugins, "dark-mode"));
        ZipFile.ExtractToDirectory(any!, Path.Combine(plugins, "any"));
        var options = new PluginOptions { Enabled = true };
        options.BuildAttestation.VerifierKeys.Add(this.verifier.PublicKey);
        options.Signing.FirstPartyKeyFingerprints.Add(PublisherKeys.Fingerprint(File.ReadAllText(key!)));
        var scan = PluginPackageScanner.Scan(plugins, NullLogger.Instance);
        Assert.Equal(2, scan.Packages.Count);
        foreach (var package in scan.Packages)
        {
            options.ApprovedSha256.Add(package.Sha256);
            options.ApprovedSha256.AddRange(package.Dependencies.Select(d => d.Sha256));
        }
        foreach (var state in new[] { "development", "modified" })
        {
            if (state == "modified") File.AppendAllText(core, "changed");
            var build = HostBuildState.Inspect(this.directory, true, options.BuildAttestation.VerifierKeys);
            Assert.Equal(state, build.State);
            using var runtime = new PluginRuntime(options, plugins, Path.Combine(this.directory, "native"), NullLogger.Instance, true, build, null);
            runtime.LoadAtStartup(() => []);
            var entries = runtime.Describe();
            Assert.Contains(entries, p => p.State == PluginRuntimeState.Active && p.PluginId == "sample-proto");
            if (state == "development")
                Assert.Contains(entries, p => p.State == PluginRuntimeState.Active && p.PluginId == "contextindex.dark-mode");
            else Assert.Contains(runtime.DrainEvents(), e => e.Action == "plugin.refused-unofficial-build" && e.Target.Contains("dark-mode", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Release_configuration_ignores_development_keys_and_fails_closed_without_a_production_signature()
    {
        Assert.Equal("modified", HostBuildState.Inspect(this.directory, false, []).State);
        Assert.Equal("development", HostBuildState.Inspect(this.directory, true, []).State);
        File.WriteAllText(Path.Combine(this.directory, "ContextIndex.Core.dll"), "core");
        var signed = BuildAttestation.Sign(this.directory, "0.9.0", new string('a', 40), DateTimeOffset.UtcNow, this.verifier.PrivateKeyPem);
        var path = Path.Combine(this.directory, BuildAttestation.FileName);
        File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(signed, BuildAttestation.Json));
        Assert.Equal("modified", HostBuildState.Inspect(this.directory, false, [this.verifier.PublicKey]).State);
        Assert.Equal("development", HostBuildState.Inspect(this.directory, true, [this.verifier.PublicKey]).State);
        File.WriteAllText(path, "{}");
        Assert.Equal("modified", HostBuildState.Inspect(this.directory, true, [this.verifier.PublicKey]).State);
    }

    [Theory]
    [InlineData("local")]
    [InlineData("dev")]
    [InlineData("staging")]
    [InlineData("production")]
    public void Only_an_intact_host_forwards_a_release_accepted_by_the_target(string target)
    {
        var prod = PublisherKeys.Generate();
        var core = Path.Combine(this.directory, "ContextIndex.Core.dll");
        foreach (var development in new[] { true, false })
        {
            File.WriteAllText(core, "core");
            var signer = development ? this.verifier : prod;
            var release = BuildAttestation.Sign(this.directory, "1.0.0", new string('a', 40), DateTimeOffset.UtcNow, signer.PrivateKeyPem);
            File.WriteAllBytes(Path.Combine(this.directory, BuildAttestation.FileName), JsonSerializer.SerializeToUtf8Bytes(release, BuildAttestation.Json));
            foreach (var tampered in new[] { false, true })
            {
                if (tampered) File.AppendAllText(core, "changed");
                var host = HostBuildState.Verify(this.directory, prod.PublicKey, development, [this.verifier.PublicKey]);
                Assert.Equal(tampered ? "modified" : development ? "development" : "official", host.State);
                var cloudVerifier = target == "production" ? prod.PublicKey : this.verifier.PublicKey;
                Assert.Equal(!tampered && development == (target != "production"), host.Attestation?.VerifyIdentity(cloudVerifier) == true);
            }
        }
    }

    public void Dispose() => Directory.Delete(this.directory, recursive: true);
}
