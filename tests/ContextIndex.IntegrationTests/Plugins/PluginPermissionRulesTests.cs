// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Plugins;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// Declared plugin permissions (plugin API 1.6) without a host: the manifest declarations and their validation, host and endpoint matching,
/// the evaluation of stored decisions (granted, denied, pending, limited; an update that asks for more is pending again) and the addresses an
/// administrator enters for a network endpoint (a self-hosted Qdrant server, for example).
/// </summary>
public sealed class PluginPermissionRulesTests
{
    private const string Qdrant = """
        { "schemaVersion": 1, "id": "acme.qdrant", "name": "Qdrant vector search", "version": "1.0.0", "publisher": { "name": "Acme" }, "license": "MIT",
          "pluginApiVersion": 1, "pluginApiMinorVersion": 6, "host": { "minVersion": "0.9.0" }, "capabilities": [ "content-analyzer" ],
          "permissions": {
            "network": [
              { "endpoint": "qdrant", "displayName": "Qdrant server", "exampleAddress": "http://localhost:6333", "schemes": [ "http", "https" ],
                "purpose": "Stores and searches the vectors." },
              { "host": "*.cloud.qdrant.io", "purpose": "Qdrant Cloud.", "optional": true }
            ],
            "credentials": [ { "name": "qdrant-api-key", "displayName": "Qdrant API key", "optional": true } ],
            "capabilities": [ { "name": "process.start", "purpose": "Starts a local Qdrant.", "optional": true } ]
          } }
        """;

    private static PluginManifest Parse(string json)
    {
        var manifest = PluginManifestReader.Parse(Encoding.UTF8.GetBytes(json), out var error);
        Assert.True(manifest is not null, error);
        return manifest;
    }

    private static Dictionary<string, PluginGrantRecord> Grants(params (string Id, bool Granted, string Scope)[] grants) =>
        grants.ToDictionary(g => g.Id, g => new PluginGrantRecord(g.Granted, g.Scope), StringComparer.Ordinal);

    [Fact]
    public void A_manifest_declares_hosts_endpoints_credentials_and_capabilities_under_plugin_api_1_6()
    {
        var manifest = Parse(Qdrant);
        Assert.Empty(PluginManifestReader.Validate(manifest));
        Assert.Equal(["network:@qdrant", "network:*.cloud.qdrant.io", "credential:qdrant-api-key", "capability:process.start"],
            PluginPermissionRules.Enumerate(manifest.Permissions).Select(p => p.Id));
        Assert.Equal("https:443", PluginPermissionRules.Enumerate(manifest.Permissions)[1].Scope);
        Assert.Equal("", PluginPermissionRules.Enumerate(manifest.Permissions)[0].Scope);

        // Permissions need plugin API 1.6.
        var old = Parse(Qdrant.Replace("\"pluginApiMinorVersion\": 6", "\"pluginApiMinorVersion\": 5", StringComparison.Ordinal));
        Assert.Contains(PluginManifestReader.Validate(old), e => e.Contains("permissions need plugin API 1.6", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""{ "host": "API.github.com" }""", "must be a lower-case host name")]
    [InlineData("""{ "host": "*.com" }""", "at least two labels")]
    [InlineData("""{ "host": "https://api.github.com" }""", "must be a lower-case host name")]
    [InlineData("""{ "host": "api.github.com", "schemes": [ "ftp" ] }""", "schemes must list 'https' and/or 'http'")]
    [InlineData("""{ "host": "api.github.com", "ports": [ 0 ] }""", "ports must list at most 10 ports")]
    [InlineData("""{ "host": "a.example.org", "endpoint": "qdrant" }""", "set one of them")]
    [InlineData("""{ "endpoint": "Qdrant Server" }""", "endpoint 'Qdrant Server' must be")]
    [InlineData("""{ }""", "must be a lower-case host name")]
    public void Invalid_network_declarations_are_reported(string network, string expected)
    {
        var errors = PluginManifestReader.Validate(Parse(Qdrant.Replace("""{ "host": "*.cloud.qdrant.io", "purpose": "Qdrant Cloud.", "optional": true }""", network,
            StringComparison.Ordinal)));
        Assert.Contains(errors, e => e.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Credentials_and_capabilities_are_validated()
    {
        var errors = PluginManifestReader.Validate(Parse(Qdrant
            .Replace("""{ "name": "qdrant-api-key", "displayName": "Qdrant API key", "optional": true }""",
                """{ "name": "Qdrant_Key" }, { "name": "token", "displayName": "Token" }, { "name": "token", "displayName": "Again" }""", StringComparison.Ordinal)
            .Replace("\"process.start\"", "\"kernel.load\"", StringComparison.Ordinal)));
        Assert.Contains(errors, e => e.Contains("credentials[].name 'Qdrant_Key'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("displayName is required", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("lists the credential 'token' twice", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("Unknown sensitive capability 'kernel.load'", StringComparison.Ordinal));
        Assert.True(PluginPermissionRules.IsKnownOrCustomCapability("x-acme.gpu-tuning"));
        Assert.False(PluginPermissionRules.IsKnownOrCustomCapability("acme.gpu-tuning"));
    }

    [Fact]
    public void Hosts_match_exactly_or_as_subdomains_with_the_declared_schemes_and_ports()
    {
        var github = new PluginNetworkPermission { Host = "api.github.com" };
        Assert.True(PluginPermissionRules.Matches(github, new Uri("https://api.github.com/repos")));
        Assert.True(PluginPermissionRules.Matches(github, new Uri("https://API.GitHub.com./repos")));
        Assert.False(PluginPermissionRules.Matches(github, new Uri("http://api.github.com/")));
        Assert.False(PluginPermissionRules.Matches(github, new Uri("https://api.github.com:8443/")));
        Assert.False(PluginPermissionRules.Matches(github, new Uri("https://api.github.com.evil.example/")));
        Assert.False(PluginPermissionRules.Matches(github, new Uri("https://evilapi.github.com/")));

        var atlassian = new PluginNetworkPermission { Host = "*.atlassian.net", Schemes = ["https", "http"], Ports = [443, 8080] };
        Assert.True(PluginPermissionRules.Matches(atlassian, new Uri("https://acme.atlassian.net/")));
        Assert.True(PluginPermissionRules.Matches(atlassian, new Uri("http://a.b.atlassian.net:8080/")));
        Assert.False(PluginPermissionRules.Matches(atlassian, new Uri("https://atlassian.net/")));
        Assert.False(PluginPermissionRules.Matches(atlassian, new Uri("https://evilatlassian.net/")));
        Assert.False(PluginPermissionRules.Matches(atlassian, new Uri("http://acme.atlassian.net/")));
        Assert.Equal("http:443,http:8080,https:443,https:8080", PluginPermissionRules.Scope(atlassian));

        var v6 = new PluginNetworkPermission { Host = "[::1]", Schemes = ["http"], Ports = [6333] };
        Assert.True(PluginPermissionRules.IsValidHostPattern("[::1]"));
        Assert.True(PluginPermissionRules.Matches(v6, new Uri("http://[::1]:6333/")));
        Assert.True(PluginPermissionRules.Matches(new PluginNetworkPermission { Host = "xn--bcher-kva.example" }, new Uri("https://bücher.example/")));
    }

    [Fact]
    public void Decisions_are_granted_denied_or_pending_and_an_update_that_asks_for_more_is_pending_again()
    {
        var declarations = Parse(Qdrant).Permissions!;
        var none = PluginPermissionEvaluator.Evaluate(declarations, Grants());
        Assert.Equal(PluginPermissionSummaries.Pending, none.Summary);
        Assert.False(none.Loadable);

        var all = PluginPermissionEvaluator.Evaluate(declarations, Grants(("network:@qdrant", true, "http://qdrant.internal:6333"), ("network:*.cloud.qdrant.io", true, "https:443"),
            ("credential:qdrant-api-key", true, ""), ("capability:process.start", true, "")));
        Assert.Equal(PluginPermissionSummaries.Granted, all.Summary);
        Assert.Equal("http://qdrant.internal:6333", all.EndpointAddress("qdrant"));

        var limited = PluginPermissionEvaluator.Evaluate(declarations, Grants(("network:@qdrant", true, "http://qdrant.internal:6333"), ("capability:process.start", false, "")));
        Assert.Equal(PluginPermissionSummaries.Limited, limited.Summary);
        Assert.True(limited.Loadable);
        Assert.Equal(PluginPermissionStates.Denied, limited.Items.Single(i => i.Id == "capability:process.start").State);

        var denied = PluginPermissionEvaluator.Evaluate(declarations, Grants(("network:@qdrant", false, "")));
        Assert.Equal((PluginPermissionSummaries.Denied, false), (denied.Summary, denied.Loadable));
        Assert.Null(denied.EndpointAddress("qdrant"));

        // An update asks for another port on the same host: the earlier grant no longer covers it.
        var update = declarations with
        {
            Network = [declarations.Network[0], new PluginNetworkPermission { Host = "*.cloud.qdrant.io", Ports = [443, 6334] }],
        };
        var again = PluginPermissionEvaluator.Evaluate(update, Grants(("network:@qdrant", true, "http://qdrant.internal:6333"), ("network:*.cloud.qdrant.io", true, "https:443")));
        Assert.Equal(PluginPermissionStates.Pending, again.Items.Single(i => i.Id == "network:*.cloud.qdrant.io").State);
        Assert.True(PluginPermissionRules.Covers("https:443,https:6334", "https:443"));
        Assert.False(PluginPermissionRules.Covers("https:443", "https:443,https:6334"));

        // An update that allows only https makes the granted http address of the endpoint pending again.
        var httpsOnly = declarations with { Network = [declarations.Network[0] with { Schemes = ["https"] }] };
        var endpoint = PluginPermissionEvaluator.Evaluate(httpsOnly, Grants(("network:@qdrant", true, "http://qdrant.internal:6333")));
        Assert.Equal(PluginPermissionStates.Pending, endpoint.Items.Single(i => i.Id == "network:@qdrant").State);
        Assert.Equal(PluginPermissionSummaries.Pending, endpoint.Summary);
    }

    [Theory]
    [InlineData("http://localhost:6333", "http://localhost:6333")]
    [InlineData("HTTP://Qdrant.Internal:6333/", "http://qdrant.internal:6333")]
    [InlineData("https://qdrant.example.org/prefix/", "https://qdrant.example.org:443/prefix")]
    [InlineData("http://[::1]:6334", "http://[::1]:6334")]
    [InlineData(" http://10.0.0.5:6333 ", "http://10.0.0.5:6333")]
    public void Endpoint_addresses_are_normalized(string entered, string stored)
    {
        var qdrant = Parse(Qdrant).Permissions!.Network[0];
        Assert.Equal(stored, PluginPermissionRules.NormalizeEndpointAddress(qdrant, entered, out var problem));
        Assert.Null(problem);
        Assert.True(PluginPermissionRules.EndpointAddressAllowed(qdrant, stored));
    }

    [Theory]
    [InlineData("localhost:6333", "absolute http or https URL")]
    [InlineData("ftp://localhost", "absolute http or https URL")]
    [InlineData("http://admin:secret@localhost:6333", "user name or password")]
    [InlineData("http://localhost:6333/?api-key=secret", "query or fragment")]
    [InlineData("", "absolute http or https URL")]
    public void Invalid_endpoint_addresses_are_refused_with_the_reason(string entered, string expected)
    {
        var qdrant = Parse(Qdrant).Permissions!.Network[0];
        Assert.Null(PluginPermissionRules.NormalizeEndpointAddress(qdrant, entered, out var problem));
        Assert.Contains(expected, problem, StringComparison.Ordinal);
        // The declared schemes and ports bind the address too.
        var grpcOnly = qdrant with { Schemes = ["https"], Ports = [6334] };
        Assert.Contains("only https", Problem(grpcOnly, "http://localhost:6334"), StringComparison.Ordinal);
        Assert.Contains("only the ports 6334", Problem(grpcOnly, "https://localhost:6333"), StringComparison.Ordinal);
    }

    private static string? Problem(PluginNetworkPermission permission, string address)
    {
        PluginPermissionRules.NormalizeEndpointAddress(permission, address, out var problem);
        return problem;
    }

    [Fact]
    public void Requests_match_an_endpoint_by_scheme_host_and_port_only()
    {
        const string address = "http://qdrant.internal:6333/prefix";
        Assert.True(PluginPermissionRules.MatchesEndpoint(address, new Uri("http://qdrant.internal:6333/collections/docs/points/search")));
        Assert.True(PluginPermissionRules.MatchesEndpoint(address, new Uri("http://QDRANT.internal:6333/")));
        Assert.False(PluginPermissionRules.MatchesEndpoint(address, new Uri("http://qdrant.internal:6334/")));
        Assert.False(PluginPermissionRules.MatchesEndpoint(address, new Uri("https://qdrant.internal:6333/")));
        Assert.False(PluginPermissionRules.MatchesEndpoint(address, new Uri("http://other.internal:6333/")));
        Assert.True(PluginPermissionRules.IsEndpointId("network:@qdrant"));
        Assert.False(PluginPermissionRules.IsEndpointId("network:qdrant.internal"));
    }

    [Fact]
    public void A_secret_does_not_reveal_its_value_when_logged()
    {
        var secret = new PluginSecret("qdrant-api-key", "s3cr3t-value");
        Assert.Equal("qdrant-api-key: ***", secret.ToString());
        Assert.DoesNotContain("s3cr3t", $"{secret}", StringComparison.Ordinal);
    }
}
