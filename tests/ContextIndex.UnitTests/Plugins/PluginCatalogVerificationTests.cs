// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using ContextIndex.Plugins.Signing;
using ContextIndex.ReleaseTool;

namespace ContextIndex.UnitTests.Plugins;

/// <summary>The release side of the verified hosts: the merge into the catalog index and its signature.</summary>
public sealed class PluginCatalogVerificationTests
{
    private static JsonObject Index() => JsonNode.Parse("""
        { "format": "contextindex-plugin-catalog", "formatVersion": 1, "version": "2026.12.03",
          "plugins": [ { "id": "contextindex.dark-mode", "version": "1.2.0",
                         "versions": [ { "version": "1.1.0", "verifiedHosts": ["1.1.0"] }, { "version": "1.0.0", "status": "revoked" } ] },
                       { "id": "contextindex.gpu-top-bar", "version": "1.2.0" } ] }
        """)!.AsObject();

    private static JsonObject Results(string host, params (string Id, string Version, bool Passed)[] results) => new()
    {
        ["format"] = PluginCatalogVerification.ResultsFormat, ["host"] = host,
        ["results"] = new JsonArray(results.Select(r => (JsonNode)new JsonObject { ["id"] = r.Id, ["version"] = r.Version, ["passed"] = r.Passed }).ToArray()),
    };

    private static List<string?> Hosts(JsonObject index, string id, string version) =>
        index["plugins"]!.AsArray().First(p => p!["id"]!.GetValue<string>() == id)!["versions"]!.AsArray()
            .First(v => v!["version"]!.GetValue<string>() == version)!["verifiedHosts"]!.AsArray().Select(h => h?.GetValue<string>()).ToList();

    [Fact]
    public void Passed_versions_get_the_new_host_and_failed_or_unknown_ones_do_not()
    {
        var (index, added) = PluginCatalogVerification.Merge(Index(), Results("1.2.0",
            ("contextindex.dark-mode", "1.1.0", true), ("contextindex.dark-mode", "1.0.0", false), ("contextindex.gpu-top-bar", "1.1.0+build.7", true),
            ("contextindex.unknown", "1.1.0", true)));
        Assert.Equal(["contextindex.dark-mode 1.1.0", "contextindex.gpu-top-bar 1.1.0"], added);
        Assert.Equal(["1.1.0", "1.2.0"], Hosts(index, "contextindex.dark-mode", "1.1.0"));
        Assert.Equal(["1.2.0"], Hosts(index, "contextindex.gpu-top-bar", "1.1.0"));
        var revoked = index["plugins"]![0]!["versions"]!.AsArray().First(v => v!["version"]!.GetValue<string>() == "1.0.0")!;
        Assert.Null(revoked["verifiedHosts"]);
        Assert.Equal("revoked", revoked["status"]!.GetValue<string>());

        // Running the job twice adds nothing.
        Assert.Empty(PluginCatalogVerification.Merge(index, Results("1.2.0", ("contextindex.dark-mode", "1.1.0", true))).Added);
        Assert.Throws<FormatException>(() => PluginCatalogVerification.Merge(Index(), new JsonObject { ["format"] = "other", ["host"] = "1.2.0" }));
        Assert.Throws<FormatException>(() => PluginCatalogVerification.Merge(Index(), Results("next")));
    }

    [Fact]
    public void The_signed_index_verifies_with_the_catalog_id_and_version_and_a_changed_index_does_not()
    {
        var key = PublisherKeys.Generate();
        var bytes = Encoding.UTF8.GetBytes(PluginCatalogVerification.Merge(Index(), Results("1.2.0", ("contextindex.dark-mode", "1.1.0", true))).Index.ToJsonString());
        var signature = PluginCatalogVerification.Sign(bytes, "ContextIndex", key.PrivateKeyPem);
        var spki = PublisherKeys.ParsePublicKey(key.PublicKey);
        TrustedPublisherKey? Trust(string fingerprint) => fingerprint == PublisherKeys.Fingerprint(spki) ? new TrustedPublisherKey("ContextIndex", spki) : null;
        PackageSignatureState Verify(byte[] index) => PackageSigner.Verify(signature, new Dictionary<string, string> { ["index.json"] = Convert.ToHexStringLower(SHA256.HashData(index)) },
            PluginCatalogVerification.CatalogId, "2026.12.03", Trust).State;
        Assert.Equal(PackageSignatureState.Trusted, Verify(bytes));
        // verifiedHosts added after the signature (or by anyone without the key) do not verify.
        var tampered = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace("\"1.2.0\"]", "\"1.2.0\",\"9.9.9\"]", StringComparison.Ordinal));
        Assert.NotEqual(PackageSignatureState.Trusted, Verify(tampered));
    }
}
