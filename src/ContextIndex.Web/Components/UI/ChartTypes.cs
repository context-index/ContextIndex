// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Web.Components.UI;

/// <summary>
/// A measured value at a point in time (<see cref="LineChart"/>). The minimum, maximum and 95th percentile of an aggregated
/// bucket (when known) and <paramref name="Detail"/> are shown in the point's tooltip.
/// </summary>
public sealed record ChartPoint(DateTimeOffset Time, double Value, double? Min = null, double? Max = null, double? P95 = null, string? Detail = null);

/// <summary>A named series of <see cref="LineChart"/> (series 1–4 use the chart colors and distinct dash patterns).</summary>
public sealed record ChartSeries(string Name, IReadOnlyList<ChartPoint> Points);

/// <summary>
/// One part of a <see cref="StackedBar"/>: name, value (in any unit, parts are compared with each other and the total),
/// the value as text for the legend and a tone (1–4: chart colors, 0: neutral for "free"/"idle").
/// </summary>
public sealed record StackSegment(string Label, double Value, string Text, int Tone);
