// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.Configuration;

namespace ContextIndex.IntegrationTests.Cloud;

public sealed class DevelopmentCloudTests
{
    [Theory]
    [InlineData("off", "")]
    [InlineData("local", "https://127.0.0.1:8790")]
    [InlineData("dev", "https://account-dev.contextindex.ch")]
    [InlineData("staging", "https://account-staging.contextindex.ch")]
    public void Startup_replaces_production_settings(string choice, string url)
    {
        var publicKey = PublisherKeys.Generate().PublicKey;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DevelopmentCloudKeys:" + choice] = publicKey,
        }).Build();
        var options = new CommerceOptions { Enabled = true, LicenseKeys = ["production"] };
        DevelopmentCloud.Apply(options, configuration, choice);
        Assert.Equal(url, options.CloudUrl);
        Assert.Equal(choice != "off", options.Enabled);
        if (choice == "off") Assert.Empty(options.LicenseKeys);
        else Assert.Equal(choice == "staging" ? DevelopmentCloud.StagingVerifier : publicKey, Assert.Single(options.LicenseKeys));
        Assert.Throws<ArgumentException>(() => DevelopmentCloud.Apply(options, configuration, "production"));
    }
}
