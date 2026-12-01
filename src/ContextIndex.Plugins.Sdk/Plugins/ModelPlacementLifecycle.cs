// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Plugins;

/// <summary>
/// Optional interface of an <see cref="IModelPlacementStrategy"/> (plugin API 1.3): the host reports what happens to the instances (replicas)
/// it placed - loaded, failed, unloaded and every finished answer with its speed - so a replica or split strategy can balance, avoid a failing
/// device at the next plan and show its own statistics. Calls run in the background with <see cref="ModelPlacementApi.CallTimeout"/>;
/// exceptions are logged and ignored, so an observer never delays an answer or a load.
/// </summary>
public interface IInstanceLifecycleObserver
{
    void OnInstanceEvent(InstanceLifecycleEvent lifecycleEvent);
}

/// <summary>The kinds of <see cref="InstanceLifecycleEvent"/>.</summary>
public static class InstanceLifecycleKinds
{
    public const string Loaded = "loaded";
    public const string LoadFailed = "load-failed";
    public const string Unloaded = "unloaded";
    /// <summary>An answer finished (<see cref="InstanceLifecycleEvent.TokensPerSecond"/> when it completed normally).</summary>
    public const string Answered = "answered";
}

/// <param name="ModelRef">The model.</param>
/// <param name="InstanceId">The instance (<c>i0</c>, <c>i1</c>, ...).</param>
/// <param name="Kind">One of <see cref="InstanceLifecycleKinds"/>.</param>
/// <param name="Device">Where the instance runs ("GPU NVIDIA ...", "GPU split A + B", "CPU"), when known.</param>
/// <param name="Detail">Reason of a failure or an unload (one line, no paths).</param>
/// <param name="TokensPerSecond">Generation speed of a finished answer.</param>
public sealed record InstanceLifecycleEvent(string ModelRef, string InstanceId, string Kind, string? Device, string? Detail, double? TokensPerSecond, DateTimeOffset At);
