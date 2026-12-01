// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Plugins;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

internal sealed record InstalledComponentRow(string Key, string Name, string SearchText, PluginInfo? Plugin = null,
    string? Category = null, string? SettingsHref = null);
