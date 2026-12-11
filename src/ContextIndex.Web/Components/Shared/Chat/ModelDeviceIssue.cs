// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared.Chat;

/// <summary>
/// A model that does not run where its device setting says: the pinned device's name, where it runs now (null: not loaded, the pin cannot be
/// used for the next load), why (<see cref="GpuFallbackReasons"/>) and the technical detail. The model card shows it once, as one banner; the
/// device selector outside a card shows it under the selector. The title says where the model runs (<see cref="Running"/>: another GPU, the
/// CPU, or nowhere yet); the reason (<see cref="ReasonText"/>) only says why the pinned device is not used, so the two never disagree.
/// </summary>
public sealed record ModelDeviceIssue(string Pinned, string? Running, string? Reason, string? Detail)
{
    /// <summary>The issue of a model, or null when it runs where it is pinned (or has no pin, or its pin changed and waits for a reload).</summary>
    /// <param name="cpu">The localized name of the CPU ("CPU").</param>
    public static ModelDeviceIssue? Of(ModelRuntimeStatus status, string cpu)
    {
        if (status.DevicePending || status.DevicePin is not { } pin) return null;
        var placement = status.Placement;
        var notice = status.PinNotice;
        var loaded = status.State is ModelRuntimeStates.Ready or ModelRuntimeStates.Generating;
        if (loaded && placement is not null)
        {
            var running = placement.UsesGpu ? GpuNames.Short(placement.DeviceName ?? "GPU") : cpu;
            if (pin == ModelDevicePins.Cpu)
                return placement.UsesGpu ? new ModelDeviceIssue(cpu, running, null, null) : null;
            if (ModelDevicePins.DeviceIdOf(pin) is not { } id) return null;
            if (placement.UsesGpu && (placement.Pinned || placement.DeviceId == id || placement.Split.Any(s => s.DeviceId == id))) return null;
            // A replica that fell back (the backend's notice on an instance).
            var instance = status.Instances.Select(i => i.Placement).FirstOrDefault(p => p?.Notice is not null);
            return new ModelDeviceIssue(GpuNames.Short(status.DevicePinName ?? notice?.DeviceName ?? id), running,
                placement.Notice ?? instance?.Notice ?? notice?.Reason ?? placement.Reason, placement.NoticeDetail ?? instance?.NoticeDetail ?? notice?.Detail);
        }
        // Not loaded (or loading): the runtime's notice says that the pin cannot be used for the next load.
        if (notice is not null)
            return new ModelDeviceIssue(GpuNames.Short(status.DevicePinName ?? notice.DeviceName), null, notice.Reason, notice.Detail);
        return null;
    }

    /// <summary>
    /// Why the pinned device is not used, in the UI language. The GPU status's texts (<c>AiGpuReason_*</c>) describe a model that runs on the
    /// CPU and some say so ("... it runs on the CPU"); after a pinned GPU fails the automatic placement may run the model on another GPU, or it
    /// is not loaded yet. A reason whose GPU status text states the outcome has its own text about the pinned device (<c>AiPinReason_*</c>);
    /// the others are about the device or the whole machine and fit every outcome.
    /// </summary>
    public static string ReasonText(IStringLocalizer localizer, string reason)
    {
        var code = reason.Replace('-', '_');
        if (localizer["AiPinReason_" + code] is { ResourceNotFound: false } pin) return pin.Value;
        return localizer["AiGpuReason_" + code] is { ResourceNotFound: false } text ? text.Value : reason;
    }
}
