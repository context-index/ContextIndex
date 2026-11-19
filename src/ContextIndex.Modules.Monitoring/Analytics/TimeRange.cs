using System.Globalization;
using System.Text;

namespace ContextIndex.Modules.Monitoring.Analytics;

/// <summary>A query time window and the bucket resolution used for it (minute buckets up to 6 hours, hourly rollups beyond).</summary>
public sealed record TimeRange(DateTimeOffset From, DateTimeOffset To, int ResolutionMinutes, string Name)
{
    public static readonly IReadOnlyList<string> Names = ["15m", "1h", "6h", "24h", "7d", "30d", "90d"];

    /// <summary>Parses a named range (15m, 1h, 6h, 24h, 7d, 30d, 90d) or explicit from/to (UTC, at most 400 days).</summary>
    public static TimeRange Parse(string? range, DateTimeOffset? from = null, DateTimeOffset? to = null, DateTimeOffset? now = null)
    {
        var end = (to ?? now ?? DateTimeOffset.UtcNow).ToUniversalTime();
        DateTimeOffset start;
        string name;
        if (from is { } explicitFrom)
        {
            start = explicitFrom.ToUniversalTime();
            if (start >= end) throw new ArgumentException("'from' must be before 'to'.");
            if (end - start > TimeSpan.FromDays(400)) throw new ArgumentException("The time range is limited to 400 days.");
            name = "custom";
        }
        else
        {
            name = string.IsNullOrWhiteSpace(range) ? "24h" : range.Trim().ToLowerInvariant();
            var span = name switch
            {
                "15m" => TimeSpan.FromMinutes(15),
                "1h" => TimeSpan.FromHours(1),
                "6h" => TimeSpan.FromHours(6),
                "24h" or "1d" => TimeSpan.FromHours(24),
                "7d" => TimeSpan.FromDays(7),
                "30d" => TimeSpan.FromDays(30),
                "90d" => TimeSpan.FromDays(90),
                _ => throw new ArgumentException("range must be one of 15m, 1h, 6h, 24h, 7d, 30d, 90d (or pass from/to)."),
            };
            start = end - span;
        }
        var resolution = end - start <= TimeSpan.FromHours(6) ? Resolution.Minute : Resolution.Hour;
        return new TimeRange(Resolution.Floor(start, resolution), end, resolution, name);
    }

    public double Seconds => Math.Max(1, (To - From).TotalSeconds);
}

/// <summary>CSV writing with formula-injection protection (cells starting with = + - @ are prefixed with an apostrophe).</summary>
public static class Csv
{
    public static string Write(IEnumerable<string> header, IEnumerable<IEnumerable<object?>> rows)
    {
        var builder = new StringBuilder();
        builder.AppendJoin(',', header.Select(Cell)).Append("\r\n");
        foreach (var row in rows) builder.AppendJoin(',', row.Select(Cell)).Append("\r\n");
        return builder.ToString();
    }

    public static string Cell(object? value)
    {
        var text = value switch
        {
            null => "",
            DateTimeOffset d => d.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "",
        };
        if (text.Length > 0 && value is string && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r') text = "'" + text;
        return text.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : text;
    }
}
