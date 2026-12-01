// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared.SystemMonitor;

/// <summary>Localized texts of the system monitor for service codes (unavailability reasons, GPU engine types, interface kinds).</summary>
public static class MonitorText
{
    /// <summary>"Not available: …" for a reason code of <see cref="ResourceSnapshot.Unavailable"/>.</summary>
    public static string Reason(IStringLocalizer localizer, string? code) => code switch
    {
        UnavailableReasons.Platform => localizer["MonNaPlatform"],
        UnavailableReasons.Container => localizer["MonNaContainer"],
        UnavailableReasons.None => localizer["MonNaNone"],
        UnavailableReasons.Disabled => localizer["MonNaDisabled"],
        UnavailableReasons.Warmup => localizer["MonNaWarmup"],
        UnavailableReasons.Error => localizer["MonNaError"],
        _ => localizer["NotAvailable"],
    };

    public static string EngineType(IStringLocalizer localizer, string type) => type switch
    {
        "3d" => localizer["MonEngine3d"],
        "compute" => localizer["MonEngineCompute"],
        "copy" => localizer["MonEngineCopy"],
        "video-decode" => localizer["MonEngineVideoDecode"],
        "video-encode" => localizer["MonEngineVideoEncode"],
        _ => localizer["MonEngineOther"],
    };

    public static string InterfaceKind(IStringLocalizer localizer, string kind) => kind switch
    {
        "ethernet" => localizer["MonNicEthernet"],
        "wifi" => localizer["MonNicWifi"],
        "cellular" => localizer["MonNicCellular"],
        "virtual" => localizer["MonNicVirtual"],
        _ => localizer["MonNicOther"],
    };
}
