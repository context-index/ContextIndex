// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Web.Components.UI;

/// <summary>What a retrieved source is (its icon in <see cref="SourcesFlyIn"/>).</summary>
public enum MotionSourceKind
{
    /// <summary>A file of an indexed project (code or documentation).</summary>
    Code,
    Web,
    /// <summary>Project data a tool looked up.</summary>
    Data,
    Memory,
}

/// <summary>A source card of <see cref="SourcesFlyIn"/>: a stable id (the card's key), the short name, an optional detail and the tooltip.</summary>
public sealed record MotionSource(string Id, string Name, string? Meta = null, MotionSourceKind Kind = MotionSourceKind.Code, string? Title = null);
