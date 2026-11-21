using System.Globalization;
using ContextIndex.Modules.Knowledge;

namespace ContextIndex.Web.Components.Shared;

/// <summary>URL builders and display helpers shared by the pages.</summary>
public static class Ui
{
    public static string DocumentUrl(long documentId, int? line = null) =>
        line is > 0 ? $"/documents/{documentId}?line={line}" : $"/documents/{documentId}";

    public static string EntityUrl(string key) => "/explore/entity?key=" + Uri.EscapeDataString(key);

    public static string TableUrl(string nameOrKey) => "/explore/table?name=" + Uri.EscapeDataString(nameOrKey);

    public static string HierarchyUrl(string projectId) => "/explore/hierarchy?project=" + Uri.EscapeDataString(projectId);

    public static string ProjectUrl(string projectId) => "/projects/" + Uri.EscapeDataString(projectId);

    /// <summary>Entities that have a dedicated table view.</summary>
    public static bool IsTableKind(string? kind) => kind is "table" or "view";

    public static string Location(EntityLocation location) =>
        $"{location.ProjectId}/{location.Source}/{location.Path}:{Lines(location.StartLine, location.EndLine)}";

    public static string Lines(int start, int end) =>
        end > start ? $"{start}-{end}" : start.ToString(CultureInfo.InvariantCulture);

    public static string Date(DateTimeOffset? value) => value?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? "–";

    public static string Time(DateTimeOffset? value) => value?.ToLocalTime().ToString("t", CultureInfo.CurrentCulture) ?? "–";

    /// <summary>"now", "5 min ago", "3 h ago", "2 d ago" (localized), falling back to the date after a week.</summary>
    public static string Relative(Microsoft.Extensions.Localization.IStringLocalizer localizer, DateTimeOffset? value)
    {
        if (value is not { } at) return "–";
        var age = DateTimeOffset.UtcNow - at;
        if (age < TimeSpan.FromMinutes(1)) return localizer["AgoNow"];
        if (age < TimeSpan.FromHours(1)) return localizer["AgoMinutes", (int)age.TotalMinutes];
        if (age < TimeSpan.FromDays(1)) return localizer["AgoHours", (int)age.TotalHours];
        if (age < TimeSpan.FromDays(7)) return localizer["AgoDays", (int)age.TotalDays];
        return Date(at);
    }

    /// <summary>Compact number (12.3k, 4.1M) for metric tiles.</summary>
    public static string Compact(long value) => value switch
    {
        >= 1_000_000 => (value / 1_000_000d).ToString("0.#", CultureInfo.CurrentCulture) + "M",
        >= 100_000 => (value / 1_000d).ToString("0", CultureInfo.CurrentCulture) + "k",
        >= 10_000 => (value / 1_000d).ToString("0.#", CultureInfo.CurrentCulture) + "k",
        _ => value.ToString("N0", CultureInfo.CurrentCulture),
    };

    public static string Duration(double? seconds)
    {
        if (seconds is null) return "–";
        var span = TimeSpan.FromSeconds(seconds.Value);
        return span.TotalHours >= 1 ? $"{(int)span.TotalHours}h {span.Minutes:00}m"
            : span.TotalMinutes >= 1 ? $"{(int)span.TotalMinutes}m {span.Seconds:00}s"
            : $"{span.TotalSeconds:0.0}s";
    }

    public static string Bytes(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        >= 1L << 10 => $"{bytes / (double)(1L << 10):0.0} KB",
        _ => $"{bytes} B",
    };

    public static string ShortCommit(string? commit) => string.IsNullOrEmpty(commit) ? "–" : commit.Length > 10 ? commit[..10] : commit;


    /// <summary>Stroke colors used by the SVG graph (work in light and dark mode).</summary>
    public static string CertaintyStroke(string? certainty) => certainty?.ToLowerInvariant() switch
    {
        "verified" => "#2e9d5b",
        "documented" => "#2f81f7",
        "inferred" or "potential" => "#d29922",
        _ => "#8b949e",
    };





    /// <summary>Splits a comma/semicolon/whitespace separated list.</summary>
    public static List<string> SplitList(string? text) =>
        (text ?? "").Split([',', ';', ' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Splits text into lines, dropping blank lines.</summary>
    public static List<string> SplitLines(string? text) =>
        (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    public static string Truncate(string? text, int length) =>
        string.IsNullOrEmpty(text) || text.Length <= length ? text ?? "" : text[..Math.Max(1, length - 1)] + "…";

    /// <summary>Document kinds produced by the built-in analyzers (used for search filters): documentation formats, then the languages.</summary>
    public static readonly IReadOnlyList<string> DocumentKinds =
        ["markdown", "text", "html", "svg", "mermaid", .. ContextIndex.Core.Text.SourceLanguages.All.Select(l => l.Id)];

    /// <summary>Document kinds of source code (the "code" search tab): every code language except SQL, which has its own tab.</summary>
    public static readonly IReadOnlyList<string> CodeDocumentKinds =
        [.. ContextIndex.Core.Text.SourceLanguages.All.Where(l => l.IsCode && l.Id != "sql").Select(l => l.Id)];

    /// <summary>Entity kinds offered as explorer filters.</summary>
    public static readonly IReadOnlyList<string> EntityKinds =
    [
        "application", "feature", "service", "module", "endpoint", "class", "interface", "record", "struct", "enum", "widget",
        "method", "function", "property", "table", "view", "column", "trigger", "procedure", "sql_function", "index",
        "diagram", "diagram_node", "document", "section",
    ];

    /// <summary>Relation kinds offered as trace filters.</summary>
    public static readonly IReadOnlyList<string> RelationKinds =
    [
        "calls", "reads", "writes", "references", "depends_on", "foreign_key", "on_table", "inherits", "implements", "uses",
        "imports", "exposes", "maps_to", "flows_to", "links_to", "mentions", "describes", "depicts", "part_of", "state_of",
    ];
}
