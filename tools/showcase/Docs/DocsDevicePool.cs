// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Indexing.Engine;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// A documentation stand-in for a device-pool scheduler of an <c>indexing-engine</c> plugin, named as an example, so the device selection of
/// embedding device pools can be shown. It is offered to the host only while <see cref="Enabled"/> is set (the captures of
/// <c>ai-models/device-pool*</c>) and never schedules anything; the devices listed are the ones the product finds on the machine.
/// </summary>
public sealed class DocsDevicePool : IEmbeddingDevicePoolScheduler
{
    public const string SchedulerId = "example.parallel";
    public const string PluginId = "example.parallel";
    public const string PluginName = "Example parallel engine";

    /// <summary>Whether the host sees the stand-in (set around its captures only).</summary>
    public static volatile bool Enabled;

    public string Id => SchedulerId;
    public string DisplayName => PluginName;
    public int ContractVersion => IndexingEngineApi.Version;

    public EmbeddingSchedulePlan Plan(EmbeddingScheduleRequest request) => new();
    public string? Route(EmbeddingBatchRoutingRequest request) => null;
    public EmbeddingDevicePoolPlan? PlanDevices(EmbeddingDevicePoolRequest request) => null;

    /// <summary>Wraps the host's plugin contributions: the stand-in is added while <see cref="Enabled"/>.</summary>
    public static void Register(IServiceCollection services) =>
        services.AddSingleton<IIndexingEngineSource>(sp => new Source(ActivatorUtilities.CreateInstance<PluginIndexingEngineSource>(sp)));

    private sealed class Source(IIndexingEngineSource inner) : IIndexingEngineSource
    {
        private readonly EmbeddingSchedulerRegistration standIn = new(PluginId, PluginName, new DocsDevicePool(), false, () => null);

        public IReadOnlyList<EmbeddingSchedulerRegistration> Schedulers => Enabled ? [.. inner.Schedulers, standIn] : inner.Schedulers;
        public IReadOnlyList<ProgressObserverRegistration> Observers => inner.Observers;
    }
}
