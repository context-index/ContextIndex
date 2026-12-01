// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.Configuration;

namespace ContextIndex.IntegrationTests.Cloud;

public sealed class CommerceReleaseConfigurationTests
{
    private const string ProductionFingerprint = "ebae80cd5187ae4fe3ba4da97b94aa01d8b0fe36efa41f9bc4022c9bc45a3866";

    private static readonly string[] DevelopmentFingerprints =
    [
        "6ccf972ceaa839447a74dc4569fc142b220fd2aa0008578d339aa4ca6297b794",
        "5524e598e9d2e6ba590217def1f8103e10f388df557ea77df7ef370c1d69c2eb",
    ];

    // Read the web host's copied settings without starting a host or consulting the machine's environment.
    private static IConfigurationBuilder ReleaseConfiguration() => new ConfigurationBuilder()
        .SetBasePath(AppContext.BaseDirectory)
        .AddJsonFile("appsettings.json")
        .AddJsonFile("appsettings.Production.json", optional: true);

    [Fact]
    public void Shipped_store_uses_the_production_cloud_and_licence_key()
    {
        var commerce = ReleaseConfiguration().Build().GetRequiredSection("ContextIndex:Commerce").Get<CommerceOptions>()!;
        Assert.True(commerce.Enabled);
        Assert.Equal(new Uri("https://account.contextindex.ch"), new Uri(commerce.CloudUrl));
        var fingerprints = commerce.LicenseKeys.Select(key => PublisherKeys.Fingerprint(key)).ToArray();
        Assert.Contains(ProductionFingerprint, fingerprints);
        Assert.All(fingerprints, fingerprint => Assert.DoesNotContain(fingerprint, DevelopmentFingerprints));
    }

    [Fact]
    public void Host_pins_the_production_build_attestation_key() =>
        Assert.Equal("316489dbbe89231fc751883f24968fa4b404df3412b79c9ab7451434958915b8",
            PublisherKeys.Fingerprint(HostBuildState.ProductionVerifier));

    [Fact]
    public void Operator_can_disable_the_shipped_store_with_one_setting()
    {
        var configuration = ReleaseConfiguration()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ContextIndex:Commerce:Enabled"] = "false" })
            .Build();
        Assert.False(configuration.GetRequiredSection("ContextIndex:Commerce").Get<CommerceOptions>()!.Enabled);
    }
}
