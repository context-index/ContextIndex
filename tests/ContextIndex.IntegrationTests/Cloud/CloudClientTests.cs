// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.IntegrationTests.Cloud;

/// <summary>The cloud client's problem reading, the reconnect detection that sends the usage statistics, and the catalog verification.</summary>
public sealed class CloudClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly PublisherKeyPair Cloud = PublisherKeys.Generate();

    [Fact]
    public void Problems_and_oauth_errors_are_read_with_their_code_and_extension_members()
    {
        var problem = CloudClient.ReadProblem(409, """{"type":"about:blank","title":"x","status":409,"code":"terms-outdated","detail":"Changed.","termsVersion":"2026-12","reconfirm":true,"retryAfterSeconds":60}"""u8.ToArray());
        Assert.Equal("terms-outdated", problem.Code);
        Assert.Equal("Changed.", problem.Detail);
        Assert.Equal("2026-12", problem.Text("termsVersion"));
        Assert.True(problem.Flag("reconfirm"));
        Assert.Equal(60, problem.Number("retryAfterSeconds"));
        var oauth = CloudClient.ReadProblem(400, """{"error":"slow_down","error_description":"Too fast.","interval":10}"""u8.ToArray());
        Assert.Equal(("slow_down", "Too fast.", 10L), (oauth.Code, oauth.Detail, oauth.Number("interval")));
        Assert.Equal("unauthorized", CloudClient.ReadProblem(401, "not json"u8.ToArray()).Code);
        Assert.Equal("internal-error", CloudClient.ReadProblem(502, null).Code);
    }

    private sealed class ManualTime(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void Connectivity_returns_after_failures_or_a_long_gap_and_fires_once()
    {
        var time = new ManualTime(Now);
        var connectivity = new CloudConnectivity(time);
        var reasons = new List<string>();
        connectivity.Reconnected += reasons.Add;
        connectivity.Reached();
        Assert.Empty(reasons);
        connectivity.Failed();
        connectivity.Failed();
        time.Now += TimeSpan.FromHours(2);
        connectivity.Reached();
        Assert.Equal(["after 2 failed call(s)"], reasons);
        connectivity.Reached();
        Assert.Single(reasons);
        // A month without contact (for example a restart while offline, the stored last contact is seeded).
        var restarted = new CloudConnectivity(time);
        restarted.Reconnected += reasons.Add;
        restarted.Seed(time.Now - TimeSpan.FromDays(31));
        restarted.Reached();
        Assert.Equal("after 744 hour(s) without contact", reasons[^1]);
        // Debounced: failures right after a reconnect do not fire again within the hour.
        restarted.Failed();
        restarted.Reached();
        Assert.Equal(2, reasons.Count);
        time.Now += TimeSpan.FromHours(2);
        restarted.Failed();
        restarted.Reached();
        Assert.Equal(3, reasons.Count);
    }

    [Fact]
    public void The_catalog_is_verified_with_the_cloud_key_only()
    {
        var index = Encoding.UTF8.GetBytes("""{"format":"contextindex-plugin-catalog","formatVersion":1,"version":"20261127T120000Z","hostVersion":"2.0.0","plugins":[{"id":"a.b","name":"A"}]}""");
        var signature = PackageSigner.Sign(new Dictionary<string, string> { ["index.json"] = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(index)) },
            CloudProtocol.CatalogId, "20261127T120000Z", "ContextIndex", Cloud.PrivateKeyPem);
        var (parsed, fingerprint, error) = CloudService.VerifyCatalog(index, signature, "2.0.0", [Cloud.PublicKey]);
        Assert.Null(error);
        Assert.Equal(PublisherKeys.Fingerprint(Cloud.PublicKey), fingerprint);
        Assert.Equal("a.b", Assert.Single(parsed!.Plugins!).Id);
        Assert.Contains("not signed by a trusted", CloudService.VerifyCatalog(index, signature, "2.0.0", [PublisherKeys.Generate().PublicKey]).Error, StringComparison.Ordinal);
        Assert.Contains("ContextIndex:Commerce:LicenseKeys", CloudService.VerifyCatalog(index, signature, "2.0.0", []).Error, StringComparison.Ordinal);
        Assert.Contains("is for ContextIndex 2.0.0", CloudService.VerifyCatalog(index, signature, "2.1.0", [Cloud.PublicKey]).Error, StringComparison.Ordinal);
    }
}
