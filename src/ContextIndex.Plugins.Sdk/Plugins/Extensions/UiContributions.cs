// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json.Serialization;

namespace ContextIndex.Core.Plugins;

public static partial class PluginExtensionPoints
{
    /// <summary>
    /// The plugin's user interface (plugin API 1.6, <see cref="IUiContributionProvider"/>): pages with their own route and sidebar entry,
    /// sections and cards at the named slots of existing pages (<see cref="UiSlots"/>), items in the top bar, settings sections and themes.
    /// The host renders everything with its own components from a declarative description: a plugin ships no markup, script or style sheet.
    /// </summary>
    public const string UiContributions = "ui-contributions";
}

/// <summary>The kinds of UI contributions (<see cref="UiContribution.Kind"/>). Each kind has its own contract version (<see cref="UiContribution.KindVersion"/>).</summary>
public static class UiContributionKinds
{
    /// <summary>A page of its own at <c>/plugins/&lt;plugin id&gt;/&lt;contribution id&gt;</c>, with an entry in the sidebar's "Plugins" section.</summary>
    public const string Page = "page";

    /// <summary>A section at a named slot of an existing page (<see cref="UiContribution.Slot"/>), below the page's own sections.</summary>
    public const string Section = "section";

    /// <summary>A card in the card row of an existing page (<see cref="UiContribution.Slot"/>: <see cref="UiSlots.Home"/> or <see cref="UiSlots.Operations"/>).</summary>
    public const string Card = "card";

    /// <summary>An item in the top bar: a short figure (<see cref="UiContent.Figure"/>) that opens one of the plugin's pages (<see cref="UiContribution.Opens"/>).</summary>
    public const string TopBar = "top-bar";

    /// <summary>
    /// A settings section: a form (<see cref="IUiContributionProvider.GetSettingsAsync"/>) the host renders, validates, stores and audits, on the
    /// Profile page (<see cref="UiSettingsScopes.User"/>) or on Administration → Settings (<see cref="UiSettingsScopes.Global"/>).
    /// </summary>
    public const string Settings = "settings";

    /// <summary>A theme in the theme switch (<see cref="UiContribution.Theme"/>): colour design tokens on top of the light or the dark theme.</summary>
    public const string Theme = "theme";

    /// <summary>The newest contract version of every kind this host renders (a contribution with a newer <see cref="UiContribution.KindVersion"/> is left out).</summary>
    public static IReadOnlyDictionary<string, int> Versions { get; } = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        [Page] = 1, [Section] = 1, [Card] = 1, [TopBar] = 1, [Settings] = 1, [Theme] = 1,
    };

    public static IReadOnlyList<string> All { get; } = [Page, Section, Card, TopBar, Settings, Theme];
}

/// <summary>The named slots of existing pages where sections and cards appear (<see cref="UiContribution.Slot"/>).</summary>
public static class UiSlots
{
    /// <summary>The overview page (<c>/</c>): cards below the key figures, sections at the end.</summary>
    public const string Home = "home";

    /// <summary>The operations dashboard (<c>/operations</c>, administrators): cards and sections at the end of the page.</summary>
    public const string Operations = "operations";

    /// <summary>A project's page (<c>/projects/&lt;id&gt;</c>): sections at the end; the request carries <see cref="UiRequest.ProjectId"/> (readable projects only).</summary>
    public const string Project = "project";

    /// <summary>The System monitor (<c>/monitoring/system</c>, administrators): sections at the end.</summary>
    public const string SystemMonitor = "monitoring.system";

    /// <summary>The slots of sections.</summary>
    public static IReadOnlyList<string> Sections { get; } = [Home, Operations, Project, SystemMonitor];

    /// <summary>The slots of cards.</summary>
    public static IReadOnlyList<string> Cards { get; } = [Home, Operations];
}

/// <summary>Who sees a contribution (<see cref="UiContribution.Audience"/>).</summary>
public static class UiAudiences
{
    /// <summary>Every signed-in user (who can open the page the slot is on).</summary>
    public const string Everyone = "everyone";

    /// <summary>Administrators only.</summary>
    public const string Administrators = "administrators";
}

/// <summary>Where a settings section's values belong (<see cref="UiContribution.SettingsScope"/>).</summary>
public static class UiSettingsScopes
{
    /// <summary>Each user's own values, on the Profile page.</summary>
    public const string User = "user";

    /// <summary>One set of values for the installation, changed by administrators on Administration → Settings.</summary>
    public const string Global = "global";
}

/// <summary>The tones of figures, callouts and stats (<see cref="UiCallout.Tone"/>; unknown values are shown as neutral).</summary>
public static class UiTones
{
    public const string Neutral = "neutral";
    public const string Info = "info";
    public const string Success = "success";
    public const string Warning = "warning";
    public const string Error = "error";

    public static IReadOnlyList<string> All { get; } = [Neutral, Info, Success, Warning, Error];
}

/// <summary>The icons a contribution can name (<see cref="UiContribution.Icon"/>; the host's own icon set; unknown names show the plug icon).</summary>
public static class UiIcons
{
    public static IReadOnlyList<string> All { get; } =
        ["plug", "chart", "gauge", "chip", "activity", "sparkle", "shield", "folder", "search", "book", "bell", "sliders", "database", "users", "heart", "layers"];
}

/// <summary>
/// One piece of a plugin's user interface. The host composes its stable UI id from the plugin id and <see cref="Id"/>:
/// <c>plugins.&lt;plugin id&gt;.&lt;id&gt;</c> (the <c>data-ui-id</c> of the rendered element and the id of its feature catalog entry).
/// </summary>
/// <param name="Id">
/// Stable within the plugin (lower-case letters and digits separated by '-', at most 60 characters): the page's route segment
/// (<c>/plugins/&lt;plugin id&gt;/&lt;id&gt;</c>), the key administrators hide it by and the end of its UI id.
/// </param>
/// <param name="Kind"><see cref="UiContributionKinds"/>.</param>
/// <param name="Title">The title (page heading, sidebar entry, card and section title, theme name; plain text, at most 80 characters are shown).</param>
public sealed record UiContribution(string Id, string Kind, string Title)
{
    /// <summary>What it shows (administration list, feature catalog; plain text).</summary>
    public string? Description { get; init; }

    /// <summary>Sections and cards: the slot (<see cref="UiSlots"/>). A contribution without a known slot is left out.</summary>
    public string? Slot { get; init; }

    /// <summary><see cref="UiAudiences"/> (default: everyone). Settings with the global scope and the operations and System monitor slots are always administrators only.</summary>
    public string Audience { get; init; } = UiAudiences.Everyone;

    /// <summary>Order within the slot, the sidebar or the theme switch (lower first; then the title).</summary>
    public int Order { get; init; }

    /// <summary>One of <see cref="UiIcons"/> (sidebar entry, top-bar item, card).</summary>
    public string? Icon { get; init; }

    /// <summary>Top-bar items: the id of the plugin's page the item opens (null: the item is not a link).</summary>
    public string? Opens { get; init; }

    /// <summary>Settings: <see cref="UiSettingsScopes"/> (default: each user's own).</summary>
    public string SettingsScope { get; init; } = UiSettingsScopes.User;

    /// <summary>Themes: the base theme and the colour tokens.</summary>
    public UiTheme? Theme { get; init; }

    /// <summary>The version of the kind's contract this contribution implements (1 to <see cref="UiContributionKinds.Versions"/>).</summary>
    public int KindVersion { get; init; } = 1;
}

/// <summary>
/// A theme: the light or the dark theme with some of its colour design tokens replaced. The host writes the style sheet itself
/// (<c>/plugin-themes.css</c>) and accepts only <c>--ci-*</c> names with colour values (<c>#rgb</c>, <c>#rrggbb</c>, <c>#rrggbbaa</c>,
/// <c>rgb()</c>, <c>rgba()</c>, <c>hsl()</c>, <c>hsla()</c>): no other properties, selectors, imports or URLs.
/// </summary>
/// <param name="Base">"light" or "dark": the theme whose tokens apply where the plugin sets none (and its colour scheme).</param>
/// <param name="Tokens">Token name → colour, e.g. <c>--ci-bg</c> → <c>#000000</c> (at most 200).</param>
public sealed record UiTheme(string Base, IReadOnlyDictionary<string, string> Tokens);

/// <summary>What the host passes to a provider.</summary>
/// <param name="ContributionId">The contribution asked for (null for <see cref="IUiContributionProvider.GetAvailabilityAsync"/>: all of them).</param>
/// <param name="UserId">The signed-in user (null: no user, e.g. the theme style sheet).</param>
/// <param name="IsAdministrator">Whether the user is an administrator.</param>
/// <param name="Culture">The user's UI culture ("en", "ar", ...).</param>
/// <param name="RightToLeft">True for right-to-left languages (Arabic); the host mirrors the layout itself.</param>
/// <param name="ProjectId">The project of the page (slot <see cref="UiSlots.Project"/>), else null.</param>
/// <param name="Settings">
/// The stored values of the provider's settings sections: settings contribution id → field key → values (the user's own for
/// <see cref="UiSettingsScopes.User"/>, the installation's for <see cref="UiSettingsScopes.Global"/>; empty: the form's defaults).
/// </param>
public sealed record UiRequest(string? ContributionId, string? UserId, bool IsAdministrator, string Culture, bool RightToLeft, string? ProjectId,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>> Settings)
{
    internal Func<CancellationToken, Task<IReadOnlyList<UiProjectState>>>? ReadProjects { get; init; }

    internal Func<CancellationToken, Task<IReadOnlyList<PluginProjectLink>>>? ReadLinks { get; init; }

    /// <summary>
    /// Reads the current state of projects the viewer may read, including disabled projects (plugin API 1.7).
    /// Available during <see cref="IUiContributionProvider.GetAvailabilityAsync"/> and when rendering a page through
    /// <see cref="IUiContributionProvider.RenderAsync"/>. Returns an empty list outside those callbacks and without a signed-in viewer.
    /// </summary>
    public Task<IReadOnlyList<UiProjectState>> GetProjectsAsync(CancellationToken cancellationToken = default) =>
        this.ReadProjects?.Invoke(cancellationToken) ?? Task.FromResult<IReadOnlyList<UiProjectState>>([]);

    /// <summary>
    /// Reads the links of the project this request is for (<see cref="ProjectId"/>; plugin API 1.8): the other project, the link kind and the direction,
    /// ordered by project id. Read-only, and never the links of another project. Only links to projects the viewer may read are listed; the list is
    /// empty without a project (a request outside a project slot), without a signed-in viewer who may read the project, and outside the callbacks
    /// in which <see cref="ProjectId"/> is set (availability and rendering).
    /// </summary>
    public Task<IReadOnlyList<PluginProjectLink>> GetProjectLinksAsync(CancellationToken cancellationToken = default) =>
        this.ReadLinks?.Invoke(cancellationToken) ?? Task.FromResult<IReadOnlyList<PluginProjectLink>>([]);
}

/// <summary>Whether the provider's contributions can be shown now. The host may cache answers that do not read live project state.</summary>
/// <param name="Available">False: nothing of the provider is shown (for example the plugin is switched off in its own settings or not licensed).</param>
/// <param name="Unavailable">Ids of single contributions that are not available now (the others are).</param>
/// <param name="Reason">Why (shown to administrators in the list of contributions; plain text).</param>
public sealed record UiAvailability(bool Available, IReadOnlyList<string>? Unavailable = null, string? Reason = null)
{
    public static UiAvailability All { get; } = new(true);
}

/// <summary>
/// The extension point <c>ui-contributions</c> (plugin API 1.6): a plugin's pages, sections, cards, top-bar items, settings sections and
/// themes, described as data that the host renders with its own components (light and dark, right-to-left, keyboard and screen reader
/// support come from the host). Nothing is shown while the plugin is inactive, the contribution is not selected or not licensed, the
/// provider answers that it is not available, an administrator hid it, or the user is not in its audience.
/// </summary>
/// <remarks>
/// Every call runs on the thread pool with a time limit (2 s for <see cref="GetAvailabilityAsync"/>, 5 s for the others). A call that throws
/// <see cref="PluginWorkRefusedException"/> means "not available" (no licence); any other exception, a timeout or an invalid answer shows an
/// error card in place of the contribution (never a broken page) and is logged and audited as a fallback. Texts are plain text: the host
/// never interprets markup, and shortens what is too long.
/// </remarks>
public interface IUiContributionProvider : IPluginExtension
{
    /// <summary>What the plugin contributes (fast, no I/O; read on every request, so it may depend on the plugin's state).</summary>
    IReadOnlyList<UiContribution> GetContributions();

    /// <summary>
    /// What the plugin contributes for one request, with the request's culture passed explicitly (titles and descriptions in the user's
    /// language). The host calls this overload; the default implementation calls <see cref="GetContributions()"/>, which still runs with the
    /// request's <see cref="System.Globalization.CultureInfo.CurrentUICulture"/> (plugin API 1.6).
    /// </summary>
    IReadOnlyList<UiContribution> GetContributions(UiContributionsRequest request) => GetContributions();

    /// <summary>Whether the contributions can be shown for this user now (licence, the plugin's own switches).</summary>
    Task<UiAvailability> GetAvailabilityAsync(UiRequest request, CancellationToken cancellationToken);

    /// <summary>The content of a page, section, card or top-bar item (<see cref="UiRequest.ContributionId"/>).</summary>
    Task<UiContent> RenderAsync(UiRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// A button of the content (<see cref="UiButton"/>) was pressed. The host checks that the button is in the contribution's current content,
    /// refuses read-only callers and audits the call with the changes the result reports.
    /// </summary>
    Task<UiActionResult> InvokeActionAsync(UiRequest request, string actionId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("This contribution has no actions.");

    /// <summary>
    /// The form of a settings section (<see cref="UiRequest.ContributionId"/>), with the stored values in <see cref="UiRequest.Settings"/>.
    /// The fields are those of the top-bar settings (<see cref="TopBarSettingKinds"/>: choices, multiple choices, numbers and texts). The host
    /// accepts only values the form allows (options, range and step, length and pattern), stores them and audits every change.
    /// </summary>
    Task<TopBarSettingsForm> GetSettingsAsync(UiRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new TopBarSettingsForm("", null, []));
}

/// <summary>What the host passes to <see cref="IUiContributionProvider.GetContributions(UiContributionsRequest)"/>.</summary>
/// <param name="Culture">The request's UI culture ("en", "ar", "pt-PT", ...); "en" when the request has none.</param>
/// <param name="RightToLeft">True for right-to-left languages (Arabic).</param>
/// <param name="UserId">The signed-in user, or null (the theme style sheet and the sign-in pages have no user).</param>
/// <param name="IsAdministrator">Whether the user is an administrator.</param>
public sealed record UiContributionsRequest(string Culture, bool RightToLeft, string? UserId = null, bool IsAdministrator = false);

/// <summary>The content of a contribution: blocks in reading order.</summary>
/// <param name="Blocks">At most 40 blocks.</param>
public sealed record UiContent(IReadOnlyList<UiBlock> Blocks)
{
    /// <summary>Top-bar items: the figure shown in the top bar (null: the item is not shown now).</summary>
    public UiFigure? Figure { get; init; }

    public static UiContent Empty { get; } = new([]);
}

/// <summary>A block of content. The host renders each kind with its own component.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(UiHeading), "heading")]
[JsonDerivedType(typeof(UiText), "text")]
[JsonDerivedType(typeof(UiStats), "stats")]
[JsonDerivedType(typeof(UiTable), "table")]
[JsonDerivedType(typeof(UiBars), "bars")]
[JsonDerivedType(typeof(UiCallout), "callout")]
[JsonDerivedType(typeof(UiLink), "link")]
[JsonDerivedType(typeof(UiButtons), "buttons")]
public abstract record UiBlock
{
    /// <summary>Optional stable key within the contribution (lower-case letters, digits, '-'): the block's UI id is the contribution's UI id, a dot and the key.</summary>
    public string? Key { get; init; }
}

/// <summary>A sub-heading (at most 120 characters).</summary>
public sealed record UiHeading(string Text) : UiBlock;

/// <summary>A paragraph (at most 2000 characters; line breaks are kept).</summary>
public sealed record UiText(string Text) : UiBlock
{
    /// <summary>Shown in the secondary text colour.</summary>
    public bool Muted { get; init; }
}

/// <summary>A row of key figures (at most 8).</summary>
public sealed record UiStats(IReadOnlyList<UiStat> Items) : UiBlock;

/// <summary>A key figure: its label, its value and an optional hint.</summary>
public sealed record UiStat(string Label, string Value, string? Hint = null, string? Tone = null);

/// <summary>A table of plain-text cells (at most 12 columns and 200 rows; missing cells are empty).</summary>
/// <param name="Caption">The table's accessible name.</param>
public sealed record UiTable(string Caption, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows) : UiBlock;

/// <summary>Horizontal bars, e.g. a share per model (at most 50).</summary>
public sealed record UiBars(IReadOnlyList<UiBar> Items) : UiBlock;

/// <summary>A bar: its label, its length (0-100) and the value shown next to it.</summary>
public sealed record UiBar(string Label, double Percent, string? Value = null);

/// <summary>A highlighted message (<see cref="UiTones"/>).</summary>
public sealed record UiCallout(string Tone, string Text) : UiBlock
{
    public string? Title { get; init; }
}

/// <summary>A link: a path of ContextIndex ("/projects", "/plugins/acme.analytics/savings") or an https address (opened in a new tab).</summary>
public sealed record UiLink(string Text, string Href) : UiBlock;

/// <summary>Buttons that call the provider's InvokeActionAsync (at most 6).</summary>
public sealed record UiButtons(IReadOnlyList<UiButton> Items) : UiBlock;

/// <summary>A button.</summary>
/// <param name="Id">The action id passed to the provider's InvokeActionAsync (lower-case letters, digits, '-').</param>
/// <param name="Label">The button text.</param>
public sealed record UiButton(string Id, string Label)
{
    /// <summary>The primary button of the block.</summary>
    public bool Primary { get; init; }

    /// <summary>A question the user confirms before the action runs (null: no confirmation).</summary>
    public string? Confirm { get; init; }
}

/// <summary>The figure of a top-bar item: "Label value" with a tooltip.</summary>
public sealed record UiFigure(string Label, string Value, string? Detail = null, string? Tone = null);

/// <summary>The result of an action.</summary>
/// <param name="Message">Shown to the user as a notice (plain text).</param>
/// <param name="Changes">What changed, for the audit entry (old → new; never content or secrets).</param>
public sealed record UiActionResult(string? Message = null, IReadOnlyList<ExtensionAuditChange>? Changes = null)
{
    /// <summary>The action failed (the message is shown as an error).</summary>
    public bool Failed { get; init; }

    /// <summary>
    /// A file the action generated for the user, for example a CSV, PDF or JSON export (plugin API 1.6). The host checks it
    /// (<see cref="UiDownloads"/>), keeps it for a few minutes and hands the user a short-lived download link bound to him; the browser
    /// downloads it at once (never shown inline). Ignored when the action failed.
    /// </summary>
    public UiDownload? Download { get; init; }
}

/// <summary>
/// A file for the user to download (<see cref="UiActionResult.Download"/>): its name, media type and content, either as bytes or as a stream
/// the host reads once (at most <see cref="UiDownloads.MaxBytes"/>) and then disposes.
/// </summary>
/// <param name="FileName">The file name the browser saves ("token-usage-2026-11.csv"): no folders, at most 120 characters, with the extension of its media type.</param>
/// <param name="MediaType">One of <see cref="UiDownloads.MediaTypes"/> ("text/csv", "application/pdf", "application/json", ...); parameters such as "; charset=utf-8" are dropped.</param>
public sealed record UiDownload(string FileName, string MediaType)
{
    /// <summary>The content as bytes (or <see cref="Stream"/>).</summary>
    public byte[]? Content { get; init; }

    /// <summary>The content as a stream the host reads to the end and disposes (or <see cref="Content"/>).</summary>
    public Stream? Stream { get; init; }

    /// <summary>A file from bytes.</summary>
    public static UiDownload FromBytes(string fileName, string mediaType, byte[] content) => new(fileName, mediaType) { Content = content };

    /// <summary>A file from a stream (read once, then disposed by the host).</summary>
    public static UiDownload FromStream(string fileName, string mediaType, Stream stream) => new(fileName, mediaType) { Stream = stream };
}

/// <summary>The rules for <see cref="UiDownload"/>: the media types the host serves, their file name extensions and the size limit.</summary>
public static class UiDownloads
{
    /// <summary>The largest file (10 MB). A larger file is refused: the action is reported as failed and nothing is offered.</summary>
    public const int MaxBytes = 10 * 1024 * 1024;

    /// <summary>The longest file name.</summary>
    public const int MaxFileName = 120;

    /// <summary>How long the download link works (5 minutes); it is bound to the user who pressed the button.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    /// <summary>The media types the host serves, each with the file name extensions it accepts. HTML, SVG, scripts and other types a browser could run are never served.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> MediaTypes { get; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        ["text/csv"] = [".csv"],
        ["application/json"] = [".json"],
        ["application/x-ndjson"] = [".jsonl", ".ndjson"],
        ["application/pdf"] = [".pdf"],
        ["text/plain"] = [".txt", ".log"],
        ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"] = [".xlsx"],
    };
}
