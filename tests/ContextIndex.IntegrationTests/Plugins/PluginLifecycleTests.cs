// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Plugins;

namespace ContextIndex.IntegrationTests.Plugins;

public sealed class PluginLifecycleTests
{
    private static PluginInfo Package(string status) => new("advanced-calculator/plugin.dll", "hash", 10, "manifest", status, null,
        "advanced-calculator", null, null, "1.0.0", null, null, null, [], [], false, true, false, false, false);

    [Theory]
    [InlineData(PluginStatuses.NotApproved, "needs-approval", "approve")]
    [InlineData(PluginStatuses.Changed, "needs-approval", "approve")]
    [InlineData(PluginStatuses.UpdateAvailable, "needs-approval", "approve")]
    [InlineData(PluginStatuses.PermissionsPending, "needs-permissions", "permissions")]
    [InlineData(PluginStatuses.PermissionsDenied, "denied", "permissions")]
    [InlineData(PluginStatuses.Failed, "failed", "technical")]
    [InlineData(PluginStatuses.Approved, "needs-activation", "activate")]
    [InlineData(PluginStatuses.RequiresRestart, "needs-restart", null)]
    [InlineData(PluginStatuses.BlockedByConfiguration, "blocked", "settings")]
    public void Runtime_blocks_take_precedence_over_catalog_updates(string status, string state, string? step)
    {
        var lifecycle = PluginLifecycle.Describe(Package(status), [], "2.0.0");
        Assert.Equal((state, step), (lifecycle.State, lifecycle.NextStep));
    }

    [Fact]
    public void Licence_selection_and_then_catalog_update_determine_the_next_step()
    {
        var plugin = Package(PluginStatuses.Active) with { Contributions = ["ui-contributions:theme"] };
        var contribution = new PluginLifecycleContribution("ui-contributions", "advanced-calculator/theme", "Theme", false, false, []);
        Assert.Equal("switch-on", PluginLifecycle.Describe(plugin, [contribution], "2.0.0").NextStep);
        Assert.Equal("licence", PluginLifecycle.Describe(plugin with { Pricing = new PluginPricing(PluginPricingModels.Paid, false) }, [contribution]).NextStep);
        var selected = contribution with { Selected = true, InUse = true };
        Assert.Equal("in-use", PluginLifecycle.Describe(plugin, [selected]).State);
        Assert.Equal("update", PluginLifecycle.Describe(plugin, [selected], "2.0.0").NextStep);
        Assert.Equal("install", PluginLifecycle.NotInstalled.NextStep);
    }
}
