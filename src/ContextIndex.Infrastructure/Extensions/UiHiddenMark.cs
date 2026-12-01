// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Infrastructure.Extensions;

/// <summary>Who hid a UI contribution for everyone and when (shown by the theme switch's dialog about the Dark Mode plugin).</summary>
public sealed class UiHiddenMark
{
    public string? By { get; set; }

    public DateTimeOffset At { get; set; }
}
