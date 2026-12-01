// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Pages.Monitoring;

public partial class SystemMonitorPage
{
    internal static readonly PageTab[] MonitorTabs =
    [
        new("overview", "NavOverview", "network", "sensors"),
        new("processor", "Processor", "cpu", "process"),
        new("memory", "MonMemory", "memory", "container"),
        new("gpu", "Gpu", "gpu", "gpu-more-title"),
        new("disk", "MonDisk", "disks"),
    ];
}
