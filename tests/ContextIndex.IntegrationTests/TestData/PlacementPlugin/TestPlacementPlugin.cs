// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Plugins;
using ContextIndex.Plugins.Licensing;

namespace ContextIndex.Tests.PlacementPlugin;

/// <summary>
/// A test-only <c>model-placement</c> plugin (never shipped): a fake layer split across GPUs and a two-replica strategy with a router and
/// status rows. It proves the extension points end to end against the faked native layer: the manifest capability, the approval, a license
/// checked with a publisher key that the tests generate (compiled in by replacing <see cref="PublisherPublicKey"/>), the placement being
/// used, and the host's fallback to automatic placement when the license is not valid. Compiled with Roslyn by the tests (no generators).
/// </summary>
public sealed class TestPlacementPlugin : IContextIndexPlugin
{
    /// <summary>Replaced by the tests with a key generated per run. Public key only - never a private key.</summary>
    internal const string PublisherPublicKey = "";

    private static readonly byte[] ClockSecret = "test-placement/clock/5d1e9a3c7b2f"u8.ToArray();

    public string Id => "test.placement";
    public string DisplayName => "Test placement strategies";
    public string Version => "1.0.0";

    public void Register(IPluginRegistration registration)
    {
        // Host services are not available during Register: the guard checks lazily, on the first plan.
        var guard = new LicenseGuard(registration.Host, new LicenseGuardOptions { PluginId = Id, PublisherPublicKeys = [PublisherPublicKey], ClockSecret = ClockSecret });
        registration.AddModelPlacementStrategy(new SplitStrategy(guard));
        registration.AddModelPlacementStrategy(new ReplicaStrategy(guard));
    }
}

/// <summary>Option 2 (fake): one instance split by layers across the chosen GPUs, the main GPU taking <c>main-share</c> percent.</summary>
public sealed class SplitStrategy(LicenseGuard guard) : IModelPlacementStrategy, IPlacementStatusProvider
{
    public string Id => "test.placement/split";
    public string DisplayName => "Test layer split";
    public int ContractVersion => ModelPlacementApi.Version;

    public IReadOnlyList<PlacementSettingField> SettingsSchema { get; } =
    [
        new() { Key = "devices", Label = "GPUs", Type = PlacementSettingTypes.Devices, Description = "The GPUs to split across (default: every usable GPU)." },
        new() { Key = "main-share", Label = "Share of the main GPU (%)", Type = PlacementSettingTypes.Number, Min = 10, Max = 90, DefaultValue = "60" },
    ];

    public async Task<PlacementPlan> PlanAsync(PlacementRequest request, PlacementContext context, CancellationToken cancellationToken)
    {
        await guard.EnsureLicensedAsync(cancellationToken: cancellationToken);
        var ids = request.Settings.TryGetValue("devices", out var list) && list.Length > 0
            ? list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            : request.Devices.Where(d => d.Usable).OrderByDescending(d => d.FreeMemoryBytes).Select(d => d.Id).ToArray();
        if (ids.Length < 2) return PlacementPlan.Single(PlacementTarget.Automatic(), "Fewer than two GPUs: automatic placement.");
        var main = request.Settings.TryGetValue("main-share", out var text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var share) ? share : 60;
        var rest = (100 - main) / (ids.Length - 1);
        return PlacementPlan.Single(PlacementTarget.LayerSplit(ids[0], ids.Select((id, i) => new DeviceShare(id, i == 0 ? main : rest)).ToArray()),
            $"Split across {ids.Length} GPUs.");
    }

    public IReadOnlyList<PlacementStatusRow> DescribeStatus(PlacementStatusRequest request) => [new PlacementStatusRow("Split mode", "layer")];
}

/// <summary>Option 3 (fake): N replicas, one per usable GPU (round robin), questions routed to the least busy replica.</summary>
public sealed class ReplicaStrategy(LicenseGuard guard) : IModelPlacementStrategy, IInstanceRouter, IPlacementStatusProvider
{
    public string Id => "test.placement/replicas";
    public string DisplayName => "Test replicas";
    public int ContractVersion => ModelPlacementApi.Version;

    public IReadOnlyList<PlacementSettingField> SettingsSchema { get; } =
    [
        new() { Key = "replicas", Label = "Replicas", Type = PlacementSettingTypes.Number, Min = 1, Max = 4, DefaultValue = "2" },
    ];

    public async Task<PlacementPlan> PlanAsync(PlacementRequest request, PlacementContext context, CancellationToken cancellationToken)
    {
        await guard.EnsureLicensedAsync(cancellationToken: cancellationToken);
        var count = request.Settings.TryGetValue("replicas", out var text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 2;
        var gpus = request.Devices.Where(d => d.Usable).Select(d => d.Id).ToList();
        var targets = Enumerable.Range(0, count).Select(i => gpus.Count == 0 ? PlacementTarget.Cpu() : PlacementTarget.Device(gpus[i % gpus.Count]));
        return PlacementPlan.Replicas(targets, $"{count} replicas.");
    }

    public string? Route(InstanceRoutingRequest request) =>
        request.Instances.OrderBy(i => i.Running / (double)Math.Max(1, i.Slots)).ThenByDescending(i => i.TokensPerSecond ?? 0).Select(i => i.InstanceId).FirstOrDefault();

    public IReadOnlyList<PlacementStatusRow> DescribeStatus(PlacementStatusRequest request) =>
        [new PlacementStatusRow("Replicas", request.Instances.Count.ToString(CultureInfo.InvariantCulture)),
         .. request.Instances.Select(i => new PlacementStatusRow("Replica", $"{i.InstanceId}: {i.Running} running", i.InstanceId))];
}
