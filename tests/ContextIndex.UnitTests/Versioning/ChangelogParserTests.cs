// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Versioning;

namespace ContextIndex.UnitTests.Versioning;

/// <summary>The release notes parser (docs/RELEASING.md, "Release notes and highlights"): Keep a Changelog versions, sections and entries.</summary>
public sealed class ChangelogParserTests
{
    private const string Sample = """
        # Changelog

        All notable changes. Intro text before the first version is not a release.

        ## [Unreleased]

        ### Highlights

        - **Search faster:** press Ctrl+K.
        - The AI shows its thinking.

        ### Added

        - Global search in the top bar (Ctrl/⌘ K): results while typing, grouped
          by kind, with `quick_search` usage records.
        - Language support:
          - TypeScript and Python
          - Go and Rust

          A second paragraph of the same entry.

        - Donation link.

        ### Fixed

        - The CPU matches Task Manager.

        ## [0.9.0-beta.1] - 2026-12-01

        ### Added

        - First beta.

        ### Security

        - Signed images.

        ## [0.8.0] - 2026-10-15

        ### Changed

        * Older star bullet.
        + Plus bullet.

        ### Removed

        1. Numbered entry.

        [Unreleased]: https://github.com/acme/contextindex/compare/v0.9.0-beta.1...HEAD
        [0.9.0-beta.1]: https://github.com/acme/contextindex/releases/tag/v0.9.0-beta.1
        """;

    [Fact]
    public void Versions_dates_and_kinds_are_read_in_file_order()
    {
        var document = ChangelogParser.Parse(Sample);

        Assert.Empty(document.Warnings);
        Assert.Equal(["Unreleased", "0.9.0-beta.1", "0.8.0"], document.Releases.Select(r => r.Label));
        var unreleased = document.Releases[0];
        Assert.True(unreleased.IsUnreleased);
        Assert.Null(unreleased.Version);
        Assert.Null(unreleased.Date);
        Assert.Equal(ChangelogReleaseKind.Development, unreleased.Kind);
        Assert.Same(unreleased, document.Unreleased);

        var beta = document.Releases[1];
        Assert.Equal(SemanticVersion.Parse("0.9.0-beta.1"), beta.Version);
        Assert.Equal(new DateOnly(2026, 12, 1), beta.Date);
        Assert.Equal(ChangelogReleaseKind.Beta, beta.Kind);
        Assert.Same(beta, document.Find(SemanticVersion.Parse("0.9.0-beta.1")));

        Assert.Equal(new DateOnly(2026, 10, 15), document.Releases[2].Date);
        Assert.Equal(ChangelogReleaseKind.Stable, document.Releases[2].Kind);
    }

    [Fact]
    public void Sections_and_entries_keep_wrapped_lines_nested_lists_and_paragraphs()
    {
        var unreleased = ChangelogParser.Parse(Sample).Releases[0];

        Assert.Equal([ChangelogSectionKind.Highlights, ChangelogSectionKind.Added, ChangelogSectionKind.Fixed], unreleased.Sections.Select(s => s.Kind));
        var added = unreleased.Sections[1];
        Assert.Equal("Added", added.Title);
        Assert.Equal(3, added.Entries.Count);
        Assert.Equal("Global search in the top bar (Ctrl/⌘ K): results while typing, grouped\nby kind, with `quick_search` usage records.", added.Entries[0]);
        Assert.Equal("Language support:\n- TypeScript and Python\n- Go and Rust\n\nA second paragraph of the same entry.", added.Entries[1]);
        Assert.Equal("Donation link.", added.Entries[2]);
        Assert.Equal(["The CPU matches Task Manager."], unreleased.Sections[2].Entries);
        Assert.Equal([ChangelogSectionKind.Added, ChangelogSectionKind.Fixed], unreleased.Changes.Select(s => s.Kind));

        var older = ChangelogParser.Parse(Sample).Releases[2];
        Assert.Equal(["Older star bullet.", "Plus bullet."], older.Sections[0].Entries);
        // Link reference definitions at the end are not entries.
        Assert.Equal(["Numbered entry."], older.Sections[1].Entries);
        Assert.Equal(ChangelogSectionKind.Security, ChangelogParser.Parse(Sample).Releases[1].Sections[1].Kind);
    }

    [Fact]
    public void Highlights_are_found_wherever_they_are_and_only_with_entries()
    {
        var unreleased = ChangelogParser.Parse(Sample).Releases[0];
        Assert.NotNull(unreleased.Highlights);
        Assert.Equal(["**Search faster:** press Ctrl+K.", "The AI shows its thinking."], unreleased.Highlights!.Entries);
        Assert.Null(ChangelogParser.Parse(Sample).Releases[1].Highlights);

        var late = ChangelogParser.Parse("## [1.0.0] - 2030-01-01\n\n### Fixed\n\n- fix\n\n### highlight\n\n- late highlight\n").Releases[0];
        Assert.Equal(["late highlight"], late.Highlights!.Entries);
        var empty = ChangelogParser.Parse("## [1.0.0] - 2030-01-01\n\n### Highlights\n\n### Fixed\n\n- fix\n").Releases[0];
        Assert.Null(empty.Highlights);
        Assert.Equal([ChangelogSectionKind.Fixed], empty.Sections.Select(s => s.Kind));
    }

    [Theory]
    [InlineData("Added", ChangelogSectionKind.Added)]
    [InlineData("changed", ChangelogSectionKind.Changed)]
    [InlineData("Deprecated", ChangelogSectionKind.Deprecated)]
    [InlineData("REMOVED", ChangelogSectionKind.Removed)]
    [InlineData("Fixed", ChangelogSectionKind.Fixed)]
    [InlineData("Bug fixes", ChangelogSectionKind.Fixed)]
    [InlineData("Security", ChangelogSectionKind.Security)]
    [InlineData("Highlights", ChangelogSectionKind.Highlights)]
    [InlineData("Upgrade notes", ChangelogSectionKind.Other)]
    public void Section_headings_map_to_kinds(string heading, ChangelogSectionKind kind) => Assert.Equal(kind, ChangelogParser.KindOf(heading));

    [Theory]
    [InlineData("1.2.3", ChangelogReleaseKind.Stable)]
    [InlineData("1.2.3-beta.2", ChangelogReleaseKind.Beta)]
    [InlineData("1.2.3-alpha.1", ChangelogReleaseKind.Beta)]
    [InlineData("1.2.3-rc.1", ChangelogReleaseKind.ReleaseCandidate)]
    [InlineData("1.2.3-preview.1", ChangelogReleaseKind.Prerelease)]
    public void Release_kinds_follow_the_prerelease_identifier(string version, ChangelogReleaseKind kind) =>
        Assert.Equal(kind, new ChangelogRelease(version, SemanticVersion.Parse(version), null, []).Kind);

    [Fact]
    public void Unreleased_is_shown_to_development_builds_only_and_releases_up_to_the_installed_version()
    {
        var document = ChangelogParser.Parse(Sample);

        var development = document.For(SemanticVersion.Parse("0.9.0-dev"), developmentBuild: true);
        // 0.9.0-beta.1 sorts before 0.9.0-dev (SemVer precedence), 0.9.0 itself would not.
        Assert.Equal(["Unreleased", "0.9.0-beta.1", "0.8.0"], development.Select(r => r.Label));

        var beta = document.For(SemanticVersion.Parse("0.9.0-beta.1"), developmentBuild: false);
        Assert.Equal(["0.9.0-beta.1", "0.8.0"], beta.Select(r => r.Label));

        var old = document.For(SemanticVersion.Parse("0.8.0"), developmentBuild: false);
        Assert.Equal(["0.8.0"], old.Select(r => r.Label));

        // Newest first even when the file is out of order.
        var shuffled = ChangelogParser.Parse("## [1.0.0] - 2030-01-01\n- a\n## [2.0.0] - 2031-01-01\n- b\n## [Unreleased]\n- c\n## [1.5.0] - 2030-06-01\n- d\n");
        Assert.Equal(["Unreleased", "2.0.0", "1.5.0", "1.0.0"], shuffled.For(SemanticVersion.Parse("2.1.0-dev"), true).Select(r => r.Label));
    }

    [Fact]
    public void Entries_directly_below_a_version_and_paragraph_text_are_kept()
    {
        var release = ChangelogParser.Parse("## [1.1.0] - 2029-12-01\n\n- old\n\nA paragraph without a bullet.\n").Releases[0];
        Assert.Equal(ChangelogSectionKind.Other, release.Sections[0].Kind);
        Assert.Equal("", release.Sections[0].Title);
        Assert.Equal(["old", "A paragraph without a bullet."], release.Sections[0].Entries);

        var other = ChangelogParser.Parse("## [1.1.0] - 2029-12-01\n### Upgrade notes\n- Run `contextindex migrate`.\n").Releases[0];
        Assert.Equal("Upgrade notes", other.Sections[0].Title);
        Assert.Equal(ChangelogSectionKind.Other, other.Sections[0].Kind);
    }

    [Fact]
    public void Fenced_code_stays_in_its_entry_and_hides_headings()
    {
        var release = ChangelogParser.Parse("## [1.0.0] - 2030-01-01\n### Added\n- Example:\n  ```bash\n  ## not a heading\n\n  echo hi\n  ```\n- next\n").Releases[0];
        Assert.Single(ChangelogParser.Parse("## [1.0.0] - 2030-01-01\n### Added\n- Example:\n  ```\n  ## x\n  ```\n").Releases);
        Assert.Equal(2, release.Sections[0].Entries.Count);
        Assert.Contains("## not a heading", release.Sections[0].Entries[0], StringComparison.Ordinal);
        Assert.Contains("echo hi", release.Sections[0].Entries[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Malformed_input_is_tolerated_and_reported()
    {
        const string text = """
            ## [Unreleased]
            - kept

            ## [not-a-version] - 2030-01-01
            - skipped

            ## [1.0.0] - yesterday
            ### Added
            - kept without a date

            ## [1.0.0] - 2030-01-01
            - duplicate, skipped

            ## [0.5.0]
            - no date

            ## [0.4.0 - 2030-01-01
            - unclosed

            ## 0.3.0 - 2029-01-01
            - without brackets

            ## [v0.2.0] – 2028-02-29
            - tag prefix and en dash

            ### Added
            -
            -
            """;
        var document = ChangelogParser.Parse(text);

        Assert.Equal(["Unreleased", "1.0.0", "0.5.0", "0.3.0", "0.2.0"], document.Releases.Select(r => r.Label));
        Assert.Null(document.Releases[1].Date);
        Assert.Equal(["kept without a date"], document.Releases[1].Sections[0].Entries);
        Assert.Equal(new DateOnly(2029, 1, 1), document.Releases[3].Date);
        Assert.Equal(new DateOnly(2028, 2, 29), document.Releases[4].Date);
        Assert.Equal(["tag prefix and en dash"], document.Releases[4].Sections.Single().Entries);
        Assert.Contains(document.Warnings, w => w.Contains("not-a-version", StringComparison.Ordinal));
        Assert.Contains(document.Warnings, w => w.Contains("'yesterday' is not a date", StringComparison.Ordinal));
        Assert.Contains(document.Warnings, w => w.Contains("1.0.0 appears more than once", StringComparison.Ordinal));
        Assert.Contains(document.Warnings, w => w.Contains("0.5.0 has no date", StringComparison.Ordinal));
        Assert.Contains(document.Warnings, w => w.Contains("without closing bracket", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n\n")]
    [InlineData("# Changelog\n\nNothing released yet.")]
    [InlineData("﻿## [Unreleased]\r\n\r\n### Added\r\n\r\n- windows line endings\r\n")]
    public void Empty_and_unusual_files_never_throw(string? text)
    {
        var document = ChangelogParser.Parse(text);
        Assert.NotNull(document);
        if (text?.Contains("windows", StringComparison.Ordinal) == true)
            Assert.Equal(["windows line endings"], document.Unreleased!.Sections[0].Entries);
        else
            Assert.Empty(document.Releases);
    }

    [Fact]
    public void Huge_entries_and_inputs_are_bounded()
    {
        var entry = new string('x', ChangelogParser.MaxEntryCharacters + 500);
        var document = ChangelogParser.Parse("## [1.0.0] - 2030-01-01\n- " + entry + "\n");
        Assert.Equal(ChangelogParser.MaxEntryCharacters + 1, document.Releases[0].Sections[0].Entries[0].Length);

        var random = new Random(42);
        const string alphabet = "#- []()`*\n\t 1.x~";
        var noise = string.Concat(Enumerable.Range(0, 20_000).Select(_ => alphabet[random.Next(alphabet.Length)]));
        Assert.NotNull(ChangelogParser.Parse(noise));
    }

    [Fact]
    public void The_repository_changelog_parses_without_warnings_and_has_highlights()
    {
        var path = Path.Combine(RepositoryRoot(), "CHANGELOG.md");
        var document = ChangelogParser.Parse(File.ReadAllText(path));

        Assert.Empty(document.Warnings);
        Assert.NotNull(document.Unreleased);
        // The convention (docs/RELEASING.md): highlights first, a few plain-language bullets.
        var firstBeta = Assert.Single(document.Releases, release => release.Label == "0.9.0-beta.1");
        Assert.Equal(ChangelogSectionKind.Highlights, firstBeta.Sections[0].Kind);
        Assert.InRange(firstBeta.Highlights!.Entries.Count, 3, 10);
        Assert.Contains(firstBeta.Sections, s => s.Kind == ChangelogSectionKind.Added && s.Entries.Count > 10);
        Assert.All(document.Releases.Where(r => !r.IsUnreleased), r => Assert.NotNull(r.Date));
        Assert.All(document.Releases.SelectMany(r => r.Sections).SelectMany(s => s.Entries), e => Assert.False(string.IsNullOrWhiteSpace(e)));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ContextIndex.sln"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
