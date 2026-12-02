// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Plugins;

/// <summary>How indexing is scheduled for a project.</summary>
public enum UiProjectIndexingMode
{
    /// <summary>The project uses the installation's default scheduling mode.</summary>
    Inherit,
    Manual,
    Interval,
    Watch,
}
