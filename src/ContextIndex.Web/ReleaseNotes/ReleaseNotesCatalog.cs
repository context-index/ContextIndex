// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.ReleaseNotes;
using ContextIndex.Infrastructure.Updates;

namespace ContextIndex.Web.ReleaseNotes;

/// <summary>
/// The release notes of this build: the repository's <c>CHANGELOG.md</c>, embedded at compile time (<c>ContextIndex.Web.csproj</c>) and
/// parsed once. Works without any network; the text is English in every UI language.
/// </summary>
public sealed class ReleaseNotesCatalog : ContextIndex.Modules.Chat.Tools.IReleaseNotesSource
{
    public const string ResourceName = "ContextIndex.Web.CHANGELOG.md";

    internal ReleaseNotesCatalog(string? markdown, ProductBuild installed)
    {
        Installed = installed;
        Document = ChangelogParser.Parse(markdown);
        Available = !string.IsNullOrWhiteSpace(markdown);
        Releases = Document.For(installed.Semantic, installed.IsDevelopmentBuild);
    }

    /// <summary>The catalog of the running build (the embedded changelog and <see cref="ProductInfo.Current"/>).</summary>
    public static ReleaseNotesCatalog FromEmbeddedResource(ILogger? logger = null)
    {
        var catalog = new ReleaseNotesCatalog(ReadEmbedded(), ProductInfo.Current);
        if (!catalog.Available) logger?.LogWarning("The release notes are not embedded in this build ({Resource})", ResourceName);
        foreach (var warning in catalog.Document.Warnings) logger?.LogWarning("CHANGELOG.md: {Warning}", warning);
        return catalog;
    }

    internal static string? ReadEmbedded()
    {
        using var stream = typeof(ReleaseNotesCatalog).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return null;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public ProductBuild Installed { get; }

    /// <summary>The installed version without build metadata: what "seen" is recorded and compared as (<c>0.9.0-beta.1</c>, <c>0.9.0-dev</c>).</summary>
    public string InstalledKey => Installed.Semantic.Core;

    /// <summary>The installed version for the chat's release-notes source (<see cref="InstalledKey"/>).</summary>
    public string InstalledVersion => InstalledKey;

    public ChangelogDocument Document { get; }

    /// <summary>False when the build has no embedded changelog (the page says so).</summary>
    public bool Available { get; }

    /// <summary>The versions shown, newest first (<see cref="ChangelogDocument.For"/>).</summary>
    public IReadOnlyList<ChangelogRelease> Releases { get; }

    /// <summary>True when <paramref name="release"/> is the installed build's own section.</summary>
    public bool IsInstalled(ChangelogRelease release) =>
        release.Version is { } version ? version == Installed.Semantic : Installed.IsDevelopmentBuild;

    /// <summary>
    /// The "What's new" indicator for a user. No record yet (a new user, or the first version with release notes): nothing is shown and
    /// the installed version is recorded as seen - a user is told about updates they lived through, not about the version they started with.
    /// </summary>
    public WhatsNewEvaluation Evaluate(ReleaseNotesSeen? seen)
    {
        if (seen?.SeenVersion is null) return new WhatsNewEvaluation(false, false, RecordBaseline: true);
        if (!SemanticVersion.TryParse(seen.SeenVersion, out var seenVersion)) return new WhatsNewEvaluation(false, false, RecordBaseline: true);
        var unseen = Installed.Semantic > seenVersion;
        var dismissed = seen.NoticeDismissedVersion is { } d && SemanticVersion.TryParse(d, out var dismissedVersion) && dismissedVersion >= Installed.Semantic;
        return new WhatsNewEvaluation(unseen, unseen && !dismissed, RecordBaseline: false);
    }

    /// <summary>
    /// True when <paramref name="release"/> came after <paramref name="seenVersion"/> (the version whose notes the user read last) and is
    /// at most the installed one: the versions the user has not read yet. The unreleased section of a development build counts as the
    /// installed version. False without a usable <paramref name="seenVersion"/>.
    /// </summary>
    public bool IsNewSince(ChangelogRelease release, string? seenVersion)
    {
        if (seenVersion is null || !SemanticVersion.TryParse(seenVersion, out var seen) || Installed.Semantic <= seen) return false;
        return release.Version is { } version ? version > seen && version <= Installed.Semantic : IsInstalled(release);
    }
}

/// <summary>Result of <see cref="ReleaseNotesCatalog.Evaluate"/>.</summary>
/// <param name="HasUnseen">The installed version is newer than the last one whose notes the user opened (badge in the user menu).</param>
/// <param name="ShowNotice">Show the one-time "ContextIndex was updated" notice (not dismissed for this version).</param>
/// <param name="RecordBaseline">No usable record: store the installed version as seen, silently.</param>
public sealed record WhatsNewEvaluation(bool HasUnseen, bool ShowNotice, bool RecordBaseline);

/// <summary>The newest release an administrator could upgrade to, from the cached result of the optional update check (never the network).</summary>
public interface INewerReleaseSource
{
    /// <summary>The version, when the update check is enabled and its last result found a newer release; otherwise null.</summary>
    Task<string?> GetAsync(CancellationToken cancellationToken);
}

/// <summary><see cref="INewerReleaseSource"/> from <see cref="UpdateService"/>: its cache, else the stored check result (database only).</summary>
internal sealed class UpdateServiceNewerReleaseSource(UpdateService updates) : INewerReleaseSource
{
    public async Task<string?> GetAsync(CancellationToken cancellationToken)
    {
        var status = updates.Cached ?? await updates.GetStatusAsync(cancellationToken);
        return status is { AllowedByConfiguration: true, Settings.Enabled: true, UpdateAvailable: true, Latest: { } latest } ? latest.Version : null;
    }
}
