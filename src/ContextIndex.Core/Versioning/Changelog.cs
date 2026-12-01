// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;

namespace ContextIndex.Core.Versioning;

/// <summary>The sections of a <c>CHANGELOG.md</c> version (Keep a Changelog, plus the optional user-facing <c>### Highlights</c>).</summary>
public enum ChangelogSectionKind
{
    /// <summary>A few plain-language bullets for end users (docs/RELEASING.md); shown first, before the technical sections.</summary>
    Highlights,
    Added,
    Changed,
    Deprecated,
    Removed,
    Fixed,
    Security,
    /// <summary>Any other heading, or entries directly below the version heading.</summary>
    Other,
}

/// <summary>What kind of build a changelog version describes (the type badge of the release notes page).</summary>
public enum ChangelogReleaseKind
{
    /// <summary><c>[Unreleased]</c>: the work since the last release (development builds).</summary>
    Development,
    Stable,
    /// <summary>A <c>-beta.N</c> or <c>-alpha.N</c> prerelease.</summary>
    Beta,
    /// <summary>A <c>-rc.N</c> release candidate.</summary>
    ReleaseCandidate,
    /// <summary>Any other SemVer prerelease.</summary>
    Prerelease,
}

/// <summary>One section of a version (e.g. <c>### Fixed</c>) with its entries as Markdown (one list item each).</summary>
/// <param name="Title">The heading as written (empty for entries directly below the version heading).</param>
public sealed record ChangelogSection(ChangelogSectionKind Kind, string Title, IReadOnlyList<string> Entries);

/// <summary>One version of the changelog.</summary>
/// <param name="Label">The bracketed heading text: <c>Unreleased</c> or the version (<c>0.9.0-beta.1</c>).</param>
/// <param name="Version">The version; null for <c>[Unreleased]</c>.</param>
/// <param name="Date">The release date (<c>YYYY-MM-DD</c> after the heading), when given.</param>
public sealed record ChangelogRelease(string Label, SemanticVersion? Version, DateOnly? Date, IReadOnlyList<ChangelogSection> Sections)
{
    public bool IsUnreleased => Version is null;

    /// <summary>The user-facing highlights, if the version has a <c>### Highlights</c> section with entries.</summary>
    public ChangelogSection? Highlights => Sections.FirstOrDefault(s => s.Kind == ChangelogSectionKind.Highlights && s.Entries.Count > 0);

    /// <summary>The technical sections (everything but the highlights), in the order of the file.</summary>
    public IEnumerable<ChangelogSection> Changes => Sections.Where(s => s.Kind != ChangelogSectionKind.Highlights);

    public ChangelogReleaseKind Kind => Version switch
    {
        null => ChangelogReleaseKind.Development,
        { IsPrerelease: false } => ChangelogReleaseKind.Stable,
        { Prerelease: [var first, ..] } when string.Equals(first, "rc", StringComparison.OrdinalIgnoreCase) => ChangelogReleaseKind.ReleaseCandidate,
        { Prerelease: [var first, ..] } when string.Equals(first, "beta", StringComparison.OrdinalIgnoreCase)
                                             || string.Equals(first, "alpha", StringComparison.OrdinalIgnoreCase) => ChangelogReleaseKind.Beta,
        _ => ChangelogReleaseKind.Prerelease,
    };
}

/// <summary>A parsed changelog: its versions in the order of the file, and what could not be understood (never thrown).</summary>
public sealed record ChangelogDocument(IReadOnlyList<ChangelogRelease> Releases, IReadOnlyList<string> Warnings)
{
    public static readonly ChangelogDocument Empty = new([], []);

    public ChangelogRelease? Unreleased => Releases.FirstOrDefault(r => r.IsUnreleased);

    public ChangelogRelease? Find(SemanticVersion version) => Releases.FirstOrDefault(r => r.Version is { } v && v == version);

    /// <summary>
    /// The versions a build shows, newest first: a development build its <c>[Unreleased]</c> section and the releases up to its
    /// version line; a release build the releases up to and including its own version (never <c>[Unreleased]</c>).
    /// </summary>
    public IReadOnlyList<ChangelogRelease> For(SemanticVersion installed, bool developmentBuild) =>
        Releases.Where(r => r.Version is { } v ? v <= installed : developmentBuild)
            .OrderBy(r => r.IsUnreleased ? 0 : 1)
            .ThenByDescending(r => r.Version)
            .ToList();
}

/// <summary>
/// Reads a Keep a Changelog file (<c>CHANGELOG.md</c>): <c>## [Unreleased]</c> and <c>## [X.Y.Z(-PRE)] - YYYY-MM-DD</c> versions,
/// their <c>###</c> sections (Highlights, Added, Changed, Deprecated, Removed, Fixed, Security; other headings are kept as
/// "other") and the list items of each section as Markdown entries (wrapped and indented continuation lines, nested lists and
/// further paragraphs stay part of their entry). Tolerant: unknown or malformed headings, bad dates, duplicate versions and
/// stray text are reported in <see cref="ChangelogDocument.Warnings"/> instead of failing.
/// </summary>
public static class ChangelogParser
{
    /// <summary>Longest input read (larger files are cut).</summary>
    public const int MaxInputCharacters = 4_000_000;

    /// <summary>Longest entry kept (longer entries are cut with an ellipsis).</summary>
    public const int MaxEntryCharacters = 20_000;

    public static ChangelogDocument Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return ChangelogDocument.Empty;
        if (text.Length > MaxInputCharacters) text = text[..MaxInputCharacters];
        var state = new ParserState();
        var lines = text.TrimStart('﻿').Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        for (var i = 0; i < lines.Length; i++) state.Line(lines[i], i + 1);
        return state.Finish();
    }

    /// <summary>The kind of a <c>###</c> heading (case-insensitive; common synonyms accepted).</summary>
    public static ChangelogSectionKind KindOf(string heading) => heading.Trim().ToLowerInvariant() switch
    {
        "highlights" or "highlight" => ChangelogSectionKind.Highlights,
        "added" or "new" => ChangelogSectionKind.Added,
        "changed" or "changes" => ChangelogSectionKind.Changed,
        "deprecated" => ChangelogSectionKind.Deprecated,
        "removed" => ChangelogSectionKind.Removed,
        "fixed" or "fixes" or "bug fixes" => ChangelogSectionKind.Fixed,
        "security" => ChangelogSectionKind.Security,
        _ => ChangelogSectionKind.Other,
    };

    private sealed class ReleaseBuilder(string label, SemanticVersion? version, DateOnly? date)
    {
        public List<SectionBuilder> Sections { get; } = [];

        public SectionBuilder Section(ChangelogSectionKind kind, string title)
        {
            // Two "### Added" headings in one version are one section; "other" sections are kept apart by their titles.
            var existing = Sections.FirstOrDefault(s => s.Kind == kind && (kind != ChangelogSectionKind.Other || string.Equals(s.Title, title, StringComparison.OrdinalIgnoreCase)));
            if (existing is not null) return existing;
            var section = new SectionBuilder(kind, title);
            Sections.Add(section);
            return section;
        }

        public ChangelogRelease Build() => new(label, version, date,
            Sections.Select(s => s.Build()).Where(s => s.Entries.Count > 0).ToList());
    }

    private sealed class SectionBuilder(ChangelogSectionKind kind, string title)
    {
        public ChangelogSectionKind Kind { get; } = kind;
        public string Title { get; } = title;
        public List<string> Entries { get; } = [];

        public ChangelogSection Build() => new(Kind, Title, Entries);
    }

    private sealed class ParserState
    {
        private readonly List<ChangelogRelease> releases = [];
        private readonly List<string> warnings = [];
        private readonly HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        private ReleaseBuilder? release;
        private SectionBuilder? section;
        private System.Text.StringBuilder? entry;
        // Column where the current entry's text starts ("- " → 2): continuation lines are de-indented by it.
        private int entryIndent;
        private bool blankPending;
        private string? fence;

        public void Line(string raw, int number)
        {
            var line = raw.TrimEnd();
            if (fence is not null)
            {
                // Inside a fenced code block: everything belongs to the entry, nothing is a heading.
                AppendContinuation(raw, keepBlank: true);
                if (line.TrimStart().StartsWith(fence, StringComparison.Ordinal)) fence = null;
                return;
            }
            if (line.Length == 0)
            {
                blankPending = entry is not null;
                return;
            }
            var indent = line.Length - line.TrimStart(' ', '\t').Length;
            var content = line.TrimStart(' ', '\t');

            if (indent < 4 && content.StartsWith("## ", StringComparison.Ordinal) || content == "##")
            {
                Heading2(content.Length > 2 ? content[3..] : "", number);
                return;
            }
            if (indent < 4 && (content.StartsWith("# ", StringComparison.Ordinal) || content == "#"))
            {
                // The document title ("# Changelog"); a second one ends the current version.
                CloseRelease();
                return;
            }
            if (release is null)
            {
                // Preamble (before the first version) and content of versions that could not be read.
                return;
            }
            if (indent < 4 && content.StartsWith("### ", StringComparison.Ordinal))
            {
                CloseEntry();
                var title = content[4..].Trim().TrimEnd('#').Trim();
                section = release.Section(KindOf(title), title);
                return;
            }
            if (indent < 4 && LinkReference(content))
            {
                CloseEntry();
                return;
            }
            if (content.StartsWith("```", StringComparison.Ordinal) || content.StartsWith("~~~", StringComparison.Ordinal))
            {
                fence = content[..3];
                if (entry is null) StartEntry(line, indent, 0);
                else AppendContinuation(raw, keepBlank: true);
                return;
            }
            if (indent < 2 && content is "-" or "*" or "+")
            {
                // An empty list item: nothing to show.
                CloseEntry();
                return;
            }
            if (ListItem(content, out var markerLength) && indent < 2)
            {
                StartEntry(content[markerLength..], indent, indent + markerLength);
                return;
            }
            if (entry is not null && (indent >= 2 || !blankPending))
            {
                // A wrapped or indented line of the current entry (also nested lists and later paragraphs), or a lazy
                // continuation line directly below it.
                AppendContinuation(raw, keepBlank: false);
                return;
            }
            // Text that is not a list item: a paragraph entry of its own.
            StartEntry(content, indent, indent);
        }

        private void Heading2(string text, int number)
        {
            CloseRelease();
            var heading = text.Trim();
            string label;
            string rest;
            if (heading.StartsWith('['))
            {
                var close = heading.IndexOf(']', StringComparison.Ordinal);
                if (close < 0)
                {
                    warnings.Add($"Line {number}: version heading without closing bracket: '{heading}'.");
                    return;
                }
                label = heading[1..close].Trim();
                rest = heading[(close + 1)..];
            }
            else
            {
                var space = heading.IndexOfAny([' ', '\t']);
                label = space < 0 ? heading : heading[..space];
                rest = space < 0 ? "" : heading[space..];
            }
            SemanticVersion? version = null;
            if (!string.Equals(label, "Unreleased", StringComparison.OrdinalIgnoreCase))
            {
                if (!SemanticVersion.TryParse(label, out version, allowTagPrefix: true))
                {
                    warnings.Add($"Line {number}: '{heading}' is not a version heading ([Unreleased] or [X.Y.Z] - YYYY-MM-DD); its content is skipped.");
                    return;
                }
                label = version.Core;
            }
            else
            {
                label = "Unreleased";
            }
            if (!seen.Add(label))
            {
                warnings.Add($"Line {number}: version {label} appears more than once; the later section is skipped.");
                return;
            }
            DateOnly? date = null;
            var dateText = rest.Trim().TrimStart('-', '–', '—', ':').Trim();
            if (dateText.Length > 0)
            {
                var token = dateText.Split([' ', '\t'], 2)[0];
                if (DateOnly.TryParseExact(token, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) date = parsed;
                else if (!string.Equals(token, "Unreleased", StringComparison.OrdinalIgnoreCase))
                    warnings.Add($"Line {number}: '{token}' is not a date (YYYY-MM-DD) for version {label}.");
            }
            else if (version is not null)
            {
                warnings.Add($"Line {number}: version {label} has no date (## [{label}] - YYYY-MM-DD).");
            }
            release = new ReleaseBuilder(label, version, date);
            section = null;
        }

        private void StartEntry(string text, int indent, int textColumn)
        {
            CloseEntry();
            section ??= release!.Section(ChangelogSectionKind.Other, "");
            entry = new System.Text.StringBuilder(text.Trim());
            entryIndent = Math.Max(textColumn, indent);
        }

        private void AppendContinuation(string raw, bool keepBlank)
        {
            if (entry is null) return;
            var line = raw.TrimEnd();
            var indent = line.Length - line.TrimStart(' ', '\t').Length;
            var dedented = indent >= entryIndent ? line[entryIndent..] : line.TrimStart(' ', '\t');
            entry.Append(blankPending && !keepBlank ? "\n\n" : "\n").Append(dedented);
            blankPending = false;
        }

        private void CloseEntry()
        {
            if (entry is not null && section is not null)
            {
                var value = entry.ToString().Trim();
                if (value.Length > MaxEntryCharacters) value = value[..MaxEntryCharacters] + "…";
                if (value.Length > 0) section.Entries.Add(value);
            }
            entry = null;
            blankPending = false;
            fence = null;
        }

        private void CloseRelease()
        {
            CloseEntry();
            if (release is not null) releases.Add(release.Build());
            release = null;
            section = null;
        }

        public ChangelogDocument Finish()
        {
            if (fence is not null) warnings.Add("A fenced code block is not closed.");
            CloseRelease();
            return new ChangelogDocument(releases, warnings);
        }

        private static bool ListItem(string content, out int markerLength)
        {
            markerLength = 0;
            if (content.Length >= 2 && content[0] is '-' or '*' or '+' && content[1] is ' ' or '\t')
            {
                markerLength = 2;
                return true;
            }
            // Ordered lists: "1. " or "1) ".
            var digits = 0;
            while (digits < content.Length && digits < 9 && char.IsAsciiDigit(content[digits])) digits++;
            if (digits > 0 && digits + 1 < content.Length && content[digits] is '.' or ')' && content[digits + 1] is ' ' or '\t')
            {
                markerLength = digits + 2;
                return true;
            }
            return false;
        }

        /// <summary>A Markdown link reference definition (<c>[0.9.0]: https://…</c>), used by Keep a Changelog for compare links.</summary>
        private static bool LinkReference(string content)
        {
            if (!content.StartsWith('[')) return false;
            var close = content.IndexOf("]:", StringComparison.Ordinal);
            return close > 1 && !content[1..close].Contains(']', StringComparison.Ordinal);
        }
    }
}
