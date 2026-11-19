namespace ContextIndex.Web.Components.UI;

/// <summary>A measured value at a point in time (<see cref="LineChart"/>).</summary>
public sealed record ChartPoint(DateTimeOffset Time, double Value);

/// <summary>A named series of <see cref="LineChart"/> (series 1–4 use the chart colors and distinct dash patterns).</summary>
public sealed record ChartSeries(string Name, IReadOnlyList<ChartPoint> Points);
