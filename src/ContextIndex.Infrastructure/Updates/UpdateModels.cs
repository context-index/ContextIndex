// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Versioning;

namespace ContextIndex.Infrastructure.Updates;

/// <summary>Bound from <c>ContextIndex:Updates</c> (deployment policy; the administrator's choices are <see cref="UpdateSettings"/>).</summary>
public sealed class UpdateOptions
{
    /// <summary>False: the update check and downloads are unavailable (air-gapped or centrally managed installations).</summary>
    public bool Allowed { get; set; } = true;
    /// <summary>GitHub repository (<c>owner/name</c>) whose releases are checked; default: the repository the release was built from.</summary>
    public string? Repository { get; set; }
    /// <summary>GitHub REST API base URL (HTTPS). GitHub Enterprise Server: <c>https://ghe.example.org/api/v3</c>.</summary>
    public string ApiBaseUrl { get; set; } = "https://api.github.com";
    /// <summary>Hosts release assets may be downloaded from (after redirects). HTTPS only.</summary>
    public List<string> AllowedDownloadHosts { get; set; } = ["github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com"];
    /// <summary>Largest release asset that is downloaded.</summary>
    public long MaxDownloadBytes { get; set; } = 1024L * 1024 * 1024;
    /// <summary>Where verified downloads are stored; default <c>&lt;data&gt;/updates</c>.</summary>
    public string? DownloadDirectory { get; set; }
    /// <summary>
    /// False: administrators cannot install a release from the application (centrally managed or air-gapped installations; the check and the
    /// download stay as <see cref="Allowed"/> says). True (default): an archive installation can install a verified release and restart itself
    /// when its folder, service manager and database policy allow it (docs-site/docs/administration/updates.mdx, "Installing an update").
    /// </summary>
    public bool InAppInstall { get; set; } = true;
}

/// <summary>
/// The administrator's update-check settings (stored in the management database). Without a stored value the defaults apply: the periodic
/// check is on, on the stable channel, with notifications. Installations that existed before the check became on by default got their old
/// default ("off") written by the migration <c>UpdateCheckDefaultOn</c>, so an upgrade never turns the check on by itself.
/// </summary>
public sealed record UpdateSettings
{
    public const int MinIntervalHours = 6;
    public const int MaxIntervalHours = 168;

    /// <summary>
    /// Periodic background check (one request to the GitHub Releases API per interval, no installation data). On by default on new
    /// installations; administrators turn it off under Administration → Updates, a deployment forbids it with <see cref="UpdateOptions.Allowed"/>.
    /// </summary>
    public bool Enabled { get; init; } = true;
    /// <summary>
    /// <see cref="UpdateChannels.Stable"/> (default) or <see cref="UpdateChannels.Prerelease"/>. An installation that runs a prerelease is
    /// also offered newer prereleases on the stable channel until a newer final release exists (<see cref="UpdateService.OffersPrereleases"/>).
    /// </summary>
    public string Channel { get; init; } = UpdateChannels.Stable;
    public int IntervalHours { get; init; } = 24;
    /// <summary>
    /// Notifications when a newer version is available: in-app for administrators, and the e-mail, Telegram and webhook channels. The in-app
    /// notification offers to turn them off (<see cref="UpdateService.TurnOffNotificationsAsync"/>).
    /// </summary>
    public bool Notify { get; init; } = true;
}

public static class UpdateChannels
{
    public const string Stable = "stable";
    /// <summary>Also offers prereleases (release candidates, betas).</summary>
    public const string Prerelease = "prerelease";
}

/// <summary>An asset of a release (validated: safe name, HTTPS URL on an allowed host).</summary>
/// <param name="Sha256">The SHA-256 GitHub reports for the asset (<c>digest</c>), when present.</param>
public sealed record ReleaseAsset(string Name, long SizeBytes, string DownloadUrl, string? Sha256);

/// <summary>A published GitHub release (drafts, invalid tags and invalid fields are dropped by the client).</summary>
/// <param name="Notes">Release notes as Markdown (length-limited; rendered without HTML by the UI).</param>
public sealed record ReleaseInfo(
    string Tag,
    string Version,
    string Name,
    bool Prerelease,
    DateTimeOffset? PublishedAt,
    string? HtmlUrl,
    string Notes,
    IReadOnlyList<ReleaseAsset> Assets)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public SemanticVersion Semantic => SemanticVersion.Parse(Version);

    /// <summary>
    /// The notes have a non-empty <c>Security</c> section (Keep a Changelog's <c>### Security</c>, which the release workflow copies from
    /// CHANGELOG.md into the GitHub release): administrators are told more prominently. Derived from <see cref="Notes"/>, never stored.
    /// </summary>
    public bool Security => ReleaseNotesText.HasSecuritySection(Notes);
}

/// <summary>Facts read from release notes (Markdown).</summary>
public static class ReleaseNotesText
{
    /// <summary>
    /// True when <paramref name="notes"/> have a heading "Security" (any level, outside code blocks) followed by content before the next
    /// heading of the same or a higher level.
    /// </summary>
    public static bool HasSecuritySection(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes)) return false;
        var inFence = false;
        var level = 0;
        foreach (var raw in notes.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal))
            {
                if (level > 0) return true;
                inFence = !inFence;
                continue;
            }
            if (inFence) continue;
            var hashes = 0;
            while (hashes < line.Length && line[hashes] == '#') hashes++;
            if (hashes is >= 1 and <= 6 && (line.Length == hashes || line[hashes] == ' '))
            {
                if (level > 0 && hashes <= level) level = 0;
                if (string.Equals(line[hashes..].Trim().TrimEnd('#').Trim(), "Security", StringComparison.OrdinalIgnoreCase)) level = hashes;
                continue;
            }
            if (level > 0 && line.Length > 0) return true;
        }
        return false;
    }
}

public static class UpdateErrors
{
    public const string Offline = "offline";
    public const string RateLimited = "rate-limited";
    public const string NotFound = "not-found";
    public const string Moved = "moved";
    public const string InvalidResponse = "invalid-response";
    public const string HttpError = "http-error";
    public const string NoRepository = "no-repository";
    public const string NotAllowed = "not-allowed";
}

/// <summary>Result of the last check (persisted so the page shows it after a restart).</summary>
public sealed record UpdateCheckState
{
    public DateTimeOffset? CheckedAt { get; init; }
    public bool Success { get; init; }
    /// <summary>One of <see cref="UpdateErrors"/>, null on success.</summary>
    public string? Error { get; init; }
    /// <summary>Safe, English detail of the error (no response bodies, no secrets).</summary>
    public string? ErrorDetail { get; init; }
    /// <summary>No request before this time (rate limit reset, Retry-After, error backoff).</summary>
    public DateTimeOffset? RetryAfter { get; init; }
    public int ConsecutiveFailures { get; init; }
    public string? ETag { get; init; }
    public string? Repository { get; init; }
    /// <summary>The releases of the last successful check (newest first, at most <see cref="GitHubReleaseClient.MaxReleases"/>).</summary>
    public IReadOnlyList<ReleaseInfo> Releases { get; init; } = [];
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>How this instance was deployed (decides which upgrade path the UI offers).</summary>
/// <remarks><see cref="Package"/>: installed by an installer package (<see cref="PackageInstall"/>); its package manager owns the program files.</remarks>
public enum DeploymentKind { Direct, Container, Package }

/// <summary>
/// The installer packages (msi, pkg, deb, rpm) write the marker <c>install-source</c> with one word next to <c>VERSION</c> in the installation
/// folder. Such an installation is upgraded with its package manager, never by the in-app installation (it would replace files the package
/// manager owns).
/// </summary>
public static class PackageInstall
{
    public const string MarkerFile = "install-source";
    public const string Msi = "msi";
    public const string Pkg = "pkg";
    public const string Deb = "deb";
    public const string Rpm = "rpm";

    /// <summary>The package this process was installed from (read once, from the folder above the program's own folder), null when none.</summary>
    public static string? Current { get; internal set; } = Detect(AppContext.BaseDirectory);

    /// <summary>The marker's package type, null for a missing, empty, unknown or unreadable marker.</summary>
    public static string? Parse(string? text) => text?.Trim().ToLowerInvariant() is var source && source is Msi or Pkg or Deb or Rpm ? source : null;

    /// <summary>Reads the marker of the installation whose <c>web</c> or <c>cli</c> folder is <paramref name="baseDirectory"/>.</summary>
    public static string? Detect(string baseDirectory)
    {
        try
        {
            var root = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(baseDirectory)));
            if (root is null || !File.Exists(Path.Combine(root, Install.InstallationLayout.VersionFile))) return null;
            var marker = new FileInfo(Path.Combine(root, MarkerFile));
            return marker is { Exists: true, Length: <= 64 } ? Parse(File.ReadAllText(marker.FullName)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}

/// <summary>Everything the updates page shows.</summary>
public sealed record UpdateStatus
{
    public required ProductBuild Installed { get; init; }
    public required string RuntimeIdentifier { get; init; }
    public required DeploymentKind Deployment { get; init; }
    /// <summary>The installer package (<see cref="PackageInstall"/>: msi, pkg, deb or rpm) when <see cref="Deployment"/> is Package, else null.</summary>
    public string? PackageSource { get; init; }
    public required UpdateSettings Settings { get; init; }
    public required bool AllowedByConfiguration { get; init; }
    public string? Repository { get; init; }
    public UpdateCheckState? LastCheck { get; init; }
    /// <summary>Highest offered release (the selected channel, see <see cref="UpdateService.OffersPrereleases"/>), when a check succeeded.</summary>
    public ReleaseInfo? Latest { get; init; }
    public bool UpdateAvailable { get; init; }
    /// <summary>At least one of <see cref="Newer"/> has a Security section in its notes (<see cref="ReleaseInfo.Security"/>).</summary>
    public bool SecurityUpdate { get; init; }
    /// <summary>Offered releases newer than the installed version (newest first; same rule as <see cref="Latest"/>).</summary>
    public IReadOnlyList<ReleaseInfo> Newer { get; init; } = [];
    /// <summary>Warning codes for the UI (see <see cref="UpdateWarnings"/>).</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public DateTimeOffset? NextCheckAt { get; init; }
}

public static class UpdateWarnings
{
    public const string DevelopmentBuild = "development-build";
    public const string MajorUpgrade = "major-upgrade";
    public const string InstalledNotPublished = "installed-not-published";
    public const string SkippedReleases = "skipped-releases";
}
