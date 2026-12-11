// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json.Nodes;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// The contract and smoke test the release job runs against a new ContextIndex for the previous first-party plugin versions (at least N-1 and
/// N-2; <c>scripts/release/verify-plugin-compatibility.sh</c>): every package of <c>CONTEXTINDEX_PLUGIN_SMOKE_PACKAGES</c> is installed through
/// the real installer, approved with every permission it declares, and must load and register against this host. The outcome per package is
/// written to <c>CONTEXTINDEX_PLUGIN_SMOKE_RESULTS</c> (format <c>contextindex-plugin-verification</c>), which the release tool merges into
/// <c>versions[].verifiedHosts</c> of the signed catalog. Skipped without the variables.
/// </summary>
public sealed class FirstPartyPluginSmokeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Previous_first_party_plugin_versions_install_approve_and_load_against_this_host()
    {
        var folder = Environment.GetEnvironmentVariable("CONTEXTINDEX_PLUGIN_SMOKE_PACKAGES");
        var publicKey = Environment.GetEnvironmentVariable("CONTEXTINDEX_PLUGIN_SMOKE_PUBLISHER_KEY");
        var output = Environment.GetEnvironmentVariable("CONTEXTINDEX_PLUGIN_SMOKE_RESULTS");
        Assert.SkipWhen(string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(publicKey) || string.IsNullOrEmpty(output),
            "Set CONTEXTINDEX_PLUGIN_SMOKE_PACKAGES (folder of .cipkg), CONTEXTINDEX_PLUGIN_SMOKE_PUBLISHER_KEY (the first-party public key) and " +
            "CONTEXTINDEX_PLUGIN_SMOKE_RESULTS (the verification file to write) to run the release smoke test.");
        var fingerprint = PublisherKeys.FormatFingerprint(PublisherKeys.Fingerprint(PublisherKeys.ParsePublicKey(publicKey!)));

        var results = new JsonArray();
        foreach (var file in Directory.EnumerateFiles(folder!, "*.cipkg").Order(StringComparer.Ordinal))
        {
            var (id, version, passed, detail) = await SmokeAsync(file, publicKey!, fingerprint);
            results.Add(new JsonObject { ["id"] = id, ["version"] = version, ["passed"] = passed, ["detail"] = detail, ["package"] = Path.GetFileName(file) });
        }
        var document = new JsonObject
        {
            ["format"] = "contextindex-plugin-verification", ["host"] = PluginCompatibility.CurrentHostVersion, ["testedAt"] = DateTimeOffset.UtcNow.ToString("u"),
            ["results"] = results,
        };
        await File.WriteAllTextAsync(output!, document.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }), Ct);
        Assert.NotEmpty(results);
        Assert.All(results, r => Assert.True(r!["passed"]!.GetValue<bool>(), $"{r["id"]} {r["version"]}: {r["detail"]}"));
    }

    private static async Task<(string? Id, string? Version, bool Passed, string Detail)> SmokeAsync(string file, string publicKey, string fingerprint)
    {
        await using var env = await TestEnvironment.CreateAsync(environmentName: "Development", settingsOverrides: new Dictionary<string, string?>
        {
            ["ContextIndex:Plugins:Enabled"] = "true",
            ["ContextIndex:Plugins:PackageInstallAvailable"] = "true",
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:Name"] = "ContextIndex",
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:PublicKey"] = publicKey,
            ["ContextIndex:Plugins:Signing:FirstPartyKeyFingerprints:0"] = fingerprint,
        });
        string? id = null, version = null;
        try
        {
            await using var scope = env.Services.CreateAsyncScope();
            await using (var stream = File.OpenRead(file))
            {
                var installed = await scope.ServiceProvider.GetRequiredService<PluginPackageInstaller>().InstallAsync(TestEnvironment.Admin, stream, Path.GetFileName(file), Ct);
                (id, version) = (installed.PluginId, installed.Version);
            }
            var admin = scope.ServiceProvider.GetRequiredService<PluginAdministrationService>();
            var plugin = (await admin.GetOverviewAsync(TestEnvironment.Admin, Ct)).Plugins.Single(p => p.ExpectedPluginId == id && p.FileOnDisk);
            var permissions = plugin.Permissions?.Select(p => new PluginPermissionDecision(p.Id, true, p.Endpoint ? p.ExampleAddress ?? "http://127.0.0.1:9" : null)).ToList();
            var approved = await admin.ApproveAsync(TestEnvironment.Admin,
                new ApprovePluginRequest(plugin.Path, plugin.Sha256, plugin.ManifestSha256, id, "release smoke test", permissions is { Count: > 0 } ? permissions : null), Ct);
            var status = approved.Plugin?.Status;
            return (id, version, status is PluginStatuses.Active or PluginStatuses.RequiresRestart, $"{approved.Outcome}: {status} {approved.Message}");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return (id, version, false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
