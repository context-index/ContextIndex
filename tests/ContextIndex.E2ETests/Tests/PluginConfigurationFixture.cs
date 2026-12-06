// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.E2ETests.Tests;

public class PluginConfigurationFixture : ServerFixture
{
    private readonly IDataProtectionProvider provider = new EphemeralDataProtectionProvider();

    protected override AppServerOptions Options => new()
    {
        ConfigureServices = services => services.AddSingleton(this.provider),
        // Plugin loading is on by default; these tests cover a deployment that turned it off.
        Settings = new Dictionary<string, string?> { ["ContextIndex:Plugins:Enabled"] = "false" },
    };
}
