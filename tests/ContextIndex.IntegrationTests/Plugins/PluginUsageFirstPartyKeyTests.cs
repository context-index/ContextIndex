// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Signing;
using ContextIndex.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// The plugin usage channel (plugin API 1.6) reports a plugin's meters by name only when the package is signed with a first-party publisher key
/// (the key check of the version lockstep, <c>ContextIndex:Plugins:Signing:FirstPartyKeyFingerprints</c> or the official key), never because of
/// its id: a third-party package that calls itself <c>contextindex.*</c>, or a first-party package whose signature no longer verifies, only adds
/// to the third-party totals. Real packages, real signatures, loaded by the runtime.
/// </summary>
public sealed class PluginUsageFirstPartyKeyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static string Host => PluginCompatibility.CurrentHostVersion;

    /// <summary>A plugin that records the meter <c>licence.valid</c> when it registers (allow-listed for the GPU top-bar and OCR plugins).</summary>
    private static byte[] Package(string id, string version, string? hostVersion, PackageSigningKey key)
    {
        var manifest = $$"""
            {
              "schemaVersion": 1, "id": "{{id}}", "name": "Lines", "version": "{{version}}", "publisher": { "name": "Acme Ltd" }, "license": "MIT",
              "pluginApiVersion": 1, "pluginApiMinorVersion": 6, "host": { "minVersion": "0.0.1" }, "capabilities": [ "content-analyzer" ],
              "activation": { "requiresRestart": false }, "usageMeters": [ "licence.*" ]{{(hostVersion is null ? "" : $", \"hostVersion\": \"{hostVersion}\"")}}
            }
            """;
        return TestPackages.LinesPackage(id, version, "l:", key, extra: "registration.Host!.Usage.Count(\"licence.valid\");", manifest: manifest);
    }

    [Fact]
    public async Task Only_a_package_signed_with_a_first_party_key_reports_its_meters_by_name()
    {
        var firstParty = PublisherKeys.Generate();
        var thirdParty = PublisherKeys.Generate();
        await using var env = await TestEnvironment.CreateAsync(environmentName: "Development", settingsOverrides: new Dictionary<string, string?>
        {
            ["ContextIndex:Plugins:Enabled"] = "true",
            ["ContextIndex:Plugins:PackageInstallAvailable"] = "true",
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:Name"] = "ContextIndex",
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:PublicKey"] = firstParty.PublicKey,
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:1:Name"] = "Acme Ltd",
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:1:PublicKey"] = thirdParty.PublicKey,
            ["ContextIndex:Plugins:Signing:FirstPartyKeyFingerprints:0"] = PublisherKeys.FormatFingerprint(firstParty.Fingerprint),
        });
        async Task InstallAsync(byte[] package)
        {
            await using var scope = env.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<PluginPackageInstaller>().InstallAsync(TestEnvironment.Admin, new MemoryStream(package), "pack.cipkg", Ct);
        }

        // The genuine plugin (first-party key, built for this version) and an impostor with a ContextIndex id, signed by another (trusted) key.
        await InstallAsync(Package("contextindex.gpu-top-bar", Host, Host, new PackageSigningKey(firstParty.PrivateKeyPem, "ContextIndex")));
        await Assert.ThrowsAsync<ContextIndex.Modules.Projects.ValidationException>(() => InstallAsync(Package("contextindex.ocr", "1.0.0", null, new PackageSigningKey(thirdParty.PrivateKeyPem, "Acme Ltd"))));

        var runtime = env.Services.GetRequiredService<PluginRuntime>();
        var compatibility = new PluginCompatibility(env.Services.GetRequiredService<ContextIndexOptions>().Plugins);
        PluginPackage Scanned(string id) => runtime.Scan().Packages.Single(p => p.Manifest?.Id == id);
        Assert.True(compatibility.IsFirstParty(Scanned("contextindex.gpu-top-bar"), runtime.PluginsDirectory));
        Assert.DoesNotContain(runtime.Scan().Packages, p => p.Manifest?.Id == "contextindex.ocr");

        // Loaded by the runtime, each plugin counts licence.valid when it registers: by name for the genuine one, a total for the impostor.
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        counters.Enabled = true;
        counters.Clear();
        var package = Scanned("contextindex.gpu-top-bar");
        var result = runtime.Activate(package, package.Dependencies.Select(d => d.Sha256).ToHashSet(StringComparer.Ordinal));
        Assert.True(result.Outcome == PluginActivationOutcome.Activated, result.Message);
        runtime.Deactivate(package.Sha256);
        var counts = counters.Snapshot();
        Assert.Equal(1, counts["feature:plugin.gpu-top-bar.licence.valid"]);
        Assert.False(counts.ContainsKey("feature:" + PluginUsageKeys.ThirdPartyCount));
        Assert.DoesNotContain(counts.Keys, k => k.StartsWith("feature:plugin.ocr.", StringComparison.Ordinal));

        // A first-party package whose signature file was replaced is no longer first-party (the signature does not verify).
        var genuine = Scanned("contextindex.gpu-top-bar");
        var folder = Path.GetDirectoryName(Path.Combine(runtime.PluginsDirectory, genuine.RelativePath.Replace('/', Path.DirectorySeparatorChar)))!;
        await File.WriteAllTextAsync(Path.Combine(folder, PluginPackageArchive.SignatureFileName), "{\"format\":\"forged\"}", Encoding.UTF8, Ct);
        Assert.False(compatibility.IsFirstParty(Scanned("contextindex.gpu-top-bar"), runtime.PluginsDirectory));
        Assert.Equal(PluginPackageVerificationInfo.Invalid, PluginPackageSignatures.Verify(Scanned("contextindex.gpu-top-bar"), runtime.PluginsDirectory, _ => null)!.State);

        // Without first-party keys configured nothing is first-party, whatever the id.
        var none = new PluginCompatibility(new PluginOptions());
        Assert.False(none.IsFirstParty(Scanned("contextindex.gpu-top-bar"), runtime.PluginsDirectory));
    }
}
