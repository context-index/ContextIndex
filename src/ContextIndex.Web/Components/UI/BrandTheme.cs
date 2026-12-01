// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.UI;

/// <summary>Colour variant of the ContextIndex brand mark and wordmark (docs/brand/README.md).</summary>
public enum BrandTheme
{
    /// <summary>Follows the UI theme (brand colour tokens of css/tokens.css): the dark variant in the dark theme, the light one in the light theme.</summary>
    Auto,
    /// <summary>For dark backgrounds: mint frame, paper lines, violet dot.</summary>
    Dark,
    /// <summary>For light backgrounds: teal frame, ink lines, violet dot.</summary>
    Light,
    /// <summary>One colour (currentColor), e.g. white on dark or ink on white.</summary>
    Mono,
}
