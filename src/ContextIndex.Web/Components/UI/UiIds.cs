namespace ContextIndex.Web.Components.UI;

/// <summary>Unique element ids for label/description associations.</summary>
public static class UiIds
{
    private static long counter;

    public static string Next(string prefix) => $"{prefix}-{System.Threading.Interlocked.Increment(ref counter):x}";
}

public enum ButtonVariant { Primary, Secondary, Ghost, Danger, Inverse, Link }

public enum ControlSize { Small, Medium, Large }

/// <summary>Where a <see cref="RowAction"/> is rendered: as a button in the row, or as an item of the row's menu.</summary>
public enum RowActionMode { Inline, Menu }

public enum Tone { Neutral, Accent, Info, Success, Warning, Error, Violet }

public enum BadgeVariant { Soft, Outline, Dashed, Solid }

/// <summary>Status shown by <see cref="StatusChip"/>; always rendered with an icon and text.</summary>
public enum StatusKind { Indexed, Success, Running, Queued, Stale, Partial, Failed, Unsupported, Cancelled, Disabled, Warning, Info, Neutral }

/// <summary>Wide: a nearly full-viewport work dialog (master-detail); full screen below 900 px.</summary>
public enum DialogSize { Small, Medium, Large, Wide }

public enum ToastLevel { Info, Success, Warning, Error }

/// <summary>Validation state of a source path (see <see cref="PathInput"/>).</summary>
public enum PathState { Unknown, Checking, Ok, Nested, Duplicate, OutsideRoots, Unreadable, Missing, Invalid }

/// <summary>An option of <see cref="SegmentedControl{TValue}"/> and <see cref="RadioCards{TValue}"/>.</summary>
public sealed record UiOption<TValue>(TValue Value, string Label, string? Description = null, string? Icon = null, bool Disabled = false);

/// <summary>A tab of <see cref="TabBar"/>.</summary>
public sealed record TabItem(string Key, string Label, int? Count = null, string? Icon = null);

/// <summary>A bar of <see cref="BarChart"/> (Secondary is drawn stacked on top, e.g. failures).</summary>
public sealed record ChartBar(string Label, double Value, double Secondary = 0, string? Detail = null, bool Highlight = false);

/// <summary>An entry of <see cref="ActivityList"/>.</summary>
public sealed record ActivityEntry(string Time, string Title, string? Detail = null, Tone Tone = Tone.Neutral, string? Href = null, string? DateTime = null);

/// <summary>A breadcrumb (Href null: current page).</summary>
public sealed record Crumb(string Label, string? Href = null);

internal static class ToneClass
{
    public static string Of(Tone tone) => tone switch
    {
        Tone.Accent => "accent",
        Tone.Info => "info",
        Tone.Success => "success",
        Tone.Warning => "warning",
        Tone.Error => "error",
        Tone.Violet => "violet",
        _ => "neutral",
    };
}
