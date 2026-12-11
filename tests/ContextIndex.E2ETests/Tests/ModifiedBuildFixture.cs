// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.IO.Compression;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.E2ETests.Tests;

public sealed class ModifiedBuildFixture : PluginConfigurationFixture
{
    protected override AppServerOptions Options => new()
    {
        ConfigureServices = base.Options.ConfigureServices,
        EnvironmentName = "Development",
        Settings = new Dictionary<string, string?>
        {
            ["ContextIndex:Plugins:Enabled"] = "true",
            ["ContextIndex:Plugins:BuildAttestation:VerifierKeys:0"] = PackageServerFixture.DevelopmentPublisher.PublicKey,
            ["ContextIndex:Plugins:Signing:FirstPartyKeyFingerprints:0"] = PackageServerFixture.DevelopmentPublisher.Fingerprint,
        },
    };

    protected override Task SeedAsync(AppServer app)
    {
        var signer = PackageServerFixture.DevelopmentPublisher;
        var package = E2EPackages.LinesPackage(app.DataDirectory, "1.0.0", new(signer.PrivateKeyPem, "ContextIndex"));
        var runtime = app.Services.GetRequiredService<PluginRuntime>();
        ZipFile.ExtractToDirectory(package, Path.Combine(runtime.PluginsDirectory, "lines"));
        var scanned = Assert.Single(runtime.Scan().Packages);
        var result = runtime.Activate(scanned, scanned.Dependencies.Select(d => d.Sha256).ToHashSet());
        Assert.Equal(ContextIndex.Core.Text.ServiceMessages.PluginBuildRefused, result.Message);
        return Task.CompletedTask;
    }
}
