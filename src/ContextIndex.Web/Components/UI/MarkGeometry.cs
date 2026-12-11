// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Web.Components.UI;

/// <summary>
/// The brand mark's geometry on its 64-unit grid (docs/brand) for the motion components (css/motion.css): the full mark above 32 px, the
/// simplified favicon geometry (one heavier index line) at 32 px and below. The animations move parts of this geometry while something
/// loads; they never change it.
/// </summary>
public static class MarkGeometry
{
    /// <summary>At this size and below the simplified (favicon) geometry is used (docs/brand: "Full mark: larger than 32 px").</summary>
    public const int SimplifiedMax = 32;

    /// <summary>The open frame, stroke 6.</summary>
    public const string Frame = "M46 12H23a11 11 0 0 0-11 11v18a11 11 0 0 0 11 11h23";
    /// <summary>The favicon frame, stroke 8.</summary>
    public const string FrameSmall = "M46 12H24a12 12 0 0 0-12 12v16a12 12 0 0 0 12 12h22";
    /// <summary>The three index lines, stroke 4.</summary>
    public static readonly IReadOnlyList<string> Lines = ["M24 24h28", "M24 32h18", "M24 40h10"];
    /// <summary>The favicon's single index line, stroke 7.</summary>
    public const string LineSmall = "M26 32h14";
    /// <summary>The single index line of the simplified assistant mark (shorter: clear of the sparkle).</summary>
    public const string LineSmallAssistant = "M26 32h12";

    /// <summary>The dot as four quadratic curves: the same commands as the sparkle, so the two can morph (SparkMorph).</summary>
    public const string DotAsCurves = "M43 36.55Q46.45 36.55 46.45 40Q46.45 43.45 43 43.45Q39.55 43.45 39.55 40Q39.55 36.55 43 36.55Z";
    public const string DotAsCurvesSmall = "M50 26.7Q55.3 26.7 55.3 32Q55.3 37.3 50 37.3Q44.7 37.3 44.7 32Q44.7 26.7 50 26.7Z";

    /// <summary>The closed orbit of the dot (Orbit): the frame, closed through its open side a little further out, clear of the index lines.</summary>
    public const string OrbitPath = "M46 12H23a11 11 0 0 0-11 11v18a11 11 0 0 0 11 11h24a11 11 0 0 0 11-11V23a11 11 0 0 0-11-11Z";
    public const string OrbitPathSmall = "M46 12H24a12 12 0 0 0-12 12v16a12 12 0 0 0 12 12h22a12 12 0 0 0 12-12V24a12 12 0 0 0-12-12Z";

    public static bool IsSimplified(int size) => size <= SimplifiedMax;
}
