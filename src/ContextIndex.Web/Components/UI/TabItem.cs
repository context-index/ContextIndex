// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.UI;

/// <summary>A tab of <see cref="TabBar"/>.</summary>
public sealed record TabItem(string Key, string Label, int? Count = null, string? Icon = null, string? UiId = null, string? PanelId = null);
