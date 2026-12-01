// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.UI;

/// <summary>Unique element ids for label/description associations.</summary>
public static class UiIds
{
    private static long counter;

    public static string Next(string prefix) => $"{prefix}-{System.Threading.Interlocked.Increment(ref counter):x}";
}

/// <summary>
/// Stable UI ids of the feature catalog (tools/media/catalog, AGENTS.md "Stable UI ids"): an element that is a page, section, element,
/// setting, dialog or action of the catalog carries <c>data-ui-id="&lt;catalog id&gt;"</c> (never the HTML <c>id</c>, which stays for
/// labels and ARIA references); a repeated item adds its key in <c>data-ui-key</c>. A page's id is its route
/// (<see cref="PageId"/>); sections and elements nest below it with dots: <c>admin.ai-models.loaded-card.eject</c>. Shared components
/// pass both attributes through (<c>@attributes</c>). Screenshot capture code selects by <c>[data-ui-id=…]</c>.
/// </summary>
public static class UiCatalog
{
    public const string IdAttribute = "data-ui-id";
    public const string KeyAttribute = "data-ui-key";

    /// <summary>The catalog id of a page: its route's segments joined by dots, a parameter as its name in kebab case
    /// (<c>/admin/ai-models</c> → <c>admin.ai-models</c>, <c>/indexing/runs/{runId}</c> → <c>indexing.runs.run-id</c>); the root route is
    /// <c>home</c>.</summary>
    public static string PageId(string route)
    {
        var segments = route.Split('?', '#')[0].Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Segment).ToArray();
        return segments.Length == 0 ? "home" : string.Join('.', segments);
    }

    private static string Segment(string segment)
    {
        if (!segment.StartsWith('{')) return segment.ToLowerInvariant();
        var name = segment.Trim('{', '}', '*').Split(':', '=')[0].TrimEnd('?');
        return System.Text.RegularExpressions.Regex.Replace(name, "([a-z0-9])([A-Z])", "$1-$2").ToLowerInvariant();
    }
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
