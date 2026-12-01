// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared.Chat;

/// <summary>The words and tone of a model runtime event (the cards' recent events and the full list of model events).</summary>
public static class ModelEventText
{
    /// <summary>How many events a card shows; the full list has all of them.</summary>
    public const int CardEvents = 5;

    /// <summary>The page with every stored event of the models (filtered by model, kind and time).</summary>
    public const string EventsPage = "/admin/ai-models/events";

    public static string EventsLink(string? model) => model is null ? EventsPage : EventsPage + "?model=" + Uri.EscapeDataString(model);

    public static string Text(IStringLocalizer localizer, ModelRuntimeEvent entry)
    {
        var who = entry.Actor ?? localizer["AiRtSystemActor"].Value;
        return entry.Kind switch
        {
            ModelRuntimeEventKinds.Loaded => localizer["AiEvtLoaded", who],
            ModelRuntimeEventKinds.AutoLoaded => localizer["AiEvtAutoLoaded"],
            ModelRuntimeEventKinds.Reloaded => localizer["AiEvtReloaded", who],
            ModelRuntimeEventKinds.LoadFailed => localizer["AiEvtLoadFailed"],
            ModelRuntimeEventKinds.LoadCancelled => localizer["AiEvtLoadCancelled", who],
            ModelRuntimeEventKinds.EjectRequested => localizer["AiEvtEjectRequested", who],
            ModelRuntimeEventKinds.Ejected => localizer["AiEvtEjected", who],
            ModelRuntimeEventKinds.EjectedForced => localizer["AiEvtEjectedForced", who],
            ModelRuntimeEventKinds.UnloadedIdle => localizer["AiEvtUnloadedIdle", entry.Minutes ?? 0],
            ModelRuntimeEventKinds.UnloadedSchedule => localizer["AiEvtUnloadedSchedule", entry.Schedule ?? ""],
            ModelRuntimeEventKinds.UnloadedForRoom => localizer["AiEvtUnloadedForRoom", entry.ForModel ?? ""],
            ModelRuntimeEventKinds.Refused => localizer["AiEvtRefused"],
            ModelRuntimeEventKinds.PlacementFallback => localizer["AiEvtPlacementFallback"],
            ModelRuntimeEventKinds.DevicePinFallback => localizer["AiEvtDevicePinFallback"] + (entry.InstanceId is { } instance and not ModelInstances.Default ? $" (#{instance})" : ""),
            ModelRuntimeEventKinds.GpuShared => localizer["AiEvtGpuShared", entry.ForModel ?? ""],
            _ => entry.Kind,
        };
    }

    /// <summary>The kind's name in the filter of the full list.</summary>
    public static string KindName(IStringLocalizer localizer, string kind) =>
        localizer["AiEvtKind_" + kind.Replace('-', '_')] is { ResourceNotFound: false } text ? text.Value : kind;

    public static string Tone(string kind) => kind switch
    {
        ModelRuntimeEventKinds.LoadFailed or ModelRuntimeEventKinds.Refused or ModelRuntimeEventKinds.EjectedForced => "error",
        ModelRuntimeEventKinds.Loaded or ModelRuntimeEventKinds.AutoLoaded or ModelRuntimeEventKinds.Reloaded => "success",
        ModelRuntimeEventKinds.EjectRequested or ModelRuntimeEventKinds.PlacementFallback or ModelRuntimeEventKinds.DevicePinFallback
            or ModelRuntimeEventKinds.LoadCancelled => "warning",
        _ => "neutral",
    };
}
