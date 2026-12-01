// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.E2ETests.Tests;

public sealed class PluginUiServerFixture : ServerFixture
{
    protected override AppServerOptions Options => new()
    {
        EnvironmentName = "Development",
        Settings = new Dictionary<string, string?> { ["ContextIndex:Plugins:Enabled"] = "true" },
        ConfigureServices = services => services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider()),
    };

    protected override Task SeedAsync(AppServer app)
    {
        PluginFiles.Install(app.DataDirectory);
        return File.WriteAllTextAsync(Path.Combine(app.DataDirectory, "plugins", "proto", "contextindex-plugin.json"), """
            {
              "schemaVersion": 1, "id": "sample-proto", "name": "Example plugin", "version": "1.0.0",
              "publisher": { "name": "Example" }, "license": "MIT", "pluginApiVersion": 1, "pluginApiMinorVersion": 6,
              "host": { "minVersion": "0.9.0" }, "capabilities": ["vector-search"], "pricing": { "model": "paid" }
            }
            """);
    }
}
