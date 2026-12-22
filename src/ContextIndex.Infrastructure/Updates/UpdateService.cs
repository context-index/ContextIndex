// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Settings;
using ContextIndex.Modules.Monitoring.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ProductInfo = ContextIndex.Core.Versioning.ProductInfo;

namespace ContextIndex.Infrastructure.Updates;

/// <summary>
/// The update check (docs-site/docs/administration/updates.mdx). The periodic check is on by default on new installations (installations
/// upgraded from a version where it was off keep it off, see <see cref="UpdateSettings"/>) and can be turned off by an administrator or
/// forbidden by the deployment (<see cref="UpdateOptions.Allowed"/>); the request goes to the GitHub Releases API of the configured
/// repository and carries no installation data.
/// Results are cached in the management database; the navigation indicator and the notification read only the cache.
/// </summary>
public sealed class UpdateService(IServiceScopeFactory scopes, GitHubReleaseClient client, UpdateOptions options, NotificationCenter notifications,
    TimeProvider time, ILogger<UpdateService> logger, Notifications.UpdateNotifications? channels = null)
{
    internal const string SettingsKey = "updates";
    internal const string StateKey = "updates.state";
    internal const string NotificationKey = "update.available";
    public const string NotificationKind = "update.available";
    /// <summary>The in-app notification kind when a newer release has a Security section (shown as a warning).</summary>
    public const string SecurityNotificationKind = "update.security";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim checkGate = new(1, 1);
    private volatile UpdateStatus? cached;
    private string? announced;
    private string? raised;

    /// <summary>Raised after settings changes and checks (UI refresh of the indicator).</summary>
    public event Action? Changed;

    /// <summary>The build facts this service compares against (replaceable by tests).</summary>
    internal ProductBuild Installed { get; set; } = ProductInfo.Current;

    /// <summary>Last evaluated status without touching the database or the network (navigation indicator).</summary>
    public UpdateStatus? Cached => cached;

    public string? Repository => ResolveRepository(options, Installed);

    /// <summary>The repository whose releases are checked: <see cref="UpdateOptions.Repository"/>, else the one the release was built from.</summary>
    public static string? ResolveRepository(UpdateOptions options, ProductBuild installed) =>
        !string.IsNullOrWhiteSpace(options.Repository) ? options.Repository.Trim() : installed.Repository;

    public static DeploymentKind DetectDeployment() =>
        string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase) ? DeploymentKind.Container
        : PackageInstall.Current is not null ? DeploymentKind.Package
        : DeploymentKind.Direct;

    public async Task<UpdateSettings> GetSettingsAsync(CancellationToken cancellationToken) =>
        await ReadAsync<UpdateSettings>(SettingsKey, cancellationToken) ?? new UpdateSettings();

    public static void Validate(UpdateSettings settings)
    {
        if (settings.Channel is not (UpdateChannels.Stable or UpdateChannels.Prerelease))
            throw new ArgumentException(Core.Text.ServiceMessages.UpdateChannelInvalid);
        if (settings.IntervalHours is < UpdateSettings.MinIntervalHours or > UpdateSettings.MaxIntervalHours)
            throw new ArgumentException(Core.Text.ServiceMessages.Format(Core.Text.ServiceMessages.UpdateIntervalRange, UpdateSettings.MinIntervalHours, UpdateSettings.MaxIntervalHours));
    }

    public async Task<UpdateStatus> SaveSettingsAsync(UpdateSettings settings, string actor, string? actorId, CancellationToken cancellationToken)
    {
        Validate(settings);
        var previous = await GetSettingsAsync(cancellationToken);
        // Turning the check on is refused while the deployment forbids it; the stored "on" of the default may stay (it has no effect then),
        // so the other settings can still be saved.
        if (settings.Enabled && !previous.Enabled && !options.Allowed) throw new InvalidOperationException(Core.Text.ServiceMessages.UpdatesDisabledByConfiguration);
        await WriteAsync(SettingsKey, settings, actor, cancellationToken);
        await AuditAsync(actor, actorId, "updates.settings-changed", ConfigurationAudit.DescribeChanges(previous, settings) ?? "no changes", true, cancellationToken);
        var status = await GetStatusAsync(cancellationToken);
        Changed?.Invoke();
        return status;
    }

    /// <summary>
    /// "Turn off update notifications" of the update notification: stores <see cref="UpdateSettings.Notify"/> = false (audited old → new like
    /// every settings change), which resolves the in-app notification and stops the e-mail, Telegram and webhook messages. The periodic check
    /// keeps running; administrators turn notifications on again under Administration → Updates. Nothing changes when they are already off.
    /// </summary>
    public async Task<UpdateStatus> TurnOffNotificationsAsync(string actor, string? actorId, CancellationToken cancellationToken)
    {
        var settings = await GetSettingsAsync(cancellationToken);
        return settings.Notify
            ? await SaveSettingsAsync(settings with { Notify = false }, actor, actorId, cancellationToken)
            : await GetStatusAsync(cancellationToken);
    }

    public async Task<UpdateStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        var settings = await GetSettingsAsync(cancellationToken);
        var state = await ReadAsync<UpdateCheckState>(StateKey, cancellationToken);
        var deployment = DetectDeployment();
        var status = Evaluate(Installed, settings, state, options.Allowed, Repository, deployment, deployment == DeploymentKind.Package ? PackageInstall.Current : null);
        Publish(status);
        return status;
    }

    /// <summary>Runs a check now (administrator action or the periodic check), unless a rate limit forbids it.</summary>
    public async Task<UpdateStatus> CheckNowAsync(string actor, string? actorId, CancellationToken cancellationToken)
    {
        if (!options.Allowed) throw new InvalidOperationException(Core.Text.ServiceMessages.UpdatesDisabledByConfiguration);
        await checkGate.WaitAsync(cancellationToken);
        try
        {
            var previous = await ReadAsync<UpdateCheckState>(StateKey, cancellationToken);
            var now = time.GetUtcNow();
            if (previous?.RetryAfter is { } retry && retry > now && previous.Error == UpdateErrors.RateLimited)
                return await GetStatusAsync(cancellationToken);
            var state = await CheckCoreAsync(previous, now, cancellationToken);
            await WriteAsync(StateKey, state, actor, cancellationToken);
            await AuditAsync(actor, actorId, "updates.checked",
                state.Success ? $"{state.Repository}: {state.Releases.Count} release(s)" : $"{state.Repository}: {state.Error} {state.ErrorDetail}", state.Success,
                cancellationToken);
            var status = await GetStatusAsync(cancellationToken);
            Changed?.Invoke();
            return status;
        }
        finally
        {
            checkGate.Release();
        }
    }

    private async Task<UpdateCheckState> CheckCoreAsync(UpdateCheckState? previous, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var repository = Repository;
        if (repository is null || !ProductInfo.IsRepositoryName(repository))
            return new UpdateCheckState
            {
                CheckedAt = now, Error = UpdateErrors.NoRepository,
                ErrorDetail = "No repository is known for this build; set ContextIndex:Updates:Repository (owner/name).",
            };
        var sameRepository = previous?.Repository == repository;
        var fetch = await client.FetchAsync(repository, sameRepository ? previous?.ETag : null, cancellationToken);
        if (fetch.Success && fetch.NotModified && sameRepository && previous is not null)
            return previous with { CheckedAt = now, Success = true, Error = null, ErrorDetail = null, RetryAfter = null, ConsecutiveFailures = 0 };
        if (fetch.Success)
            return new UpdateCheckState
            {
                CheckedAt = now, Success = true, ETag = fetch.ETag, Repository = repository, Releases = fetch.Releases,
                Warnings = fetch.Skipped > 0 ? [UpdateWarnings.SkippedReleases] : [],
            };
        var failures = (previous?.ConsecutiveFailures ?? 0) + 1;
        logger.LogInformation("Update check failed: {Error} {Detail}", fetch.Error, fetch.ErrorDetail);
        // Keep the last known releases so the page still shows them while offline; back off on repeated failures.
        return new UpdateCheckState
        {
            CheckedAt = now, Success = false, Error = fetch.Error, ErrorDetail = fetch.ErrorDetail, Repository = repository,
            RetryAfter = fetch.RetryAfter ?? now + TimeSpan.FromHours(Math.Min(24, Math.Pow(2, Math.Min(failures, 5)) / 2)),
            ConsecutiveFailures = failures, ETag = sameRepository ? previous?.ETag : null,
            Releases = sameRepository ? previous?.Releases ?? [] : [], Warnings = sameRepository ? previous?.Warnings ?? [] : [],
        };
    }

    /// <summary>When the periodic check is due (null: not enabled).</summary>
    public static DateTimeOffset? NextCheck(UpdateSettings settings, UpdateCheckState? state, bool allowed)
    {
        if (!allowed || !settings.Enabled) return null;
        var due = state?.CheckedAt is { } checkedAt ? checkedAt + TimeSpan.FromHours(Math.Clamp(settings.IntervalHours, UpdateSettings.MinIntervalHours, UpdateSettings.MaxIntervalHours)) : DateTimeOffset.MinValue;
        if (state is { Success: false, RetryAfter: { } retry }) due = retry < due ? retry : due;
        if (state is { Error: UpdateErrors.RateLimited, RetryAfter: { } reset } && reset > due) due = reset;
        return due;
    }

    /// <summary>
    /// Whether prereleases are offered: always on the <see cref="UpdateChannels.Prerelease"/> channel; on the stable channel also to an
    /// installation that runs a prerelease (or a development build) as long as no final release newer than it is published. Without this a
    /// beta on the default channel was told "up to date" while a newer beta existed (owner report 2026-12-21: every release so far is a
    /// prerelease). Once a newer final release exists, the stable channel offers final releases only again, so such an installation moves
    /// to it. The status, the notifications (in-app, e-mail, Telegram, webhooks), the installation from the application and the release
    /// list of the updates page all use this rule.
    /// </summary>
    public static bool OffersPrereleases(ProductBuild installed, UpdateSettings settings, IEnumerable<ReleaseInfo> releases) =>
        settings.Channel == UpdateChannels.Prerelease
        || (installed.Semantic.IsPrerelease
            && !releases.Any(r => !r.Prerelease && SemanticVersion.TryParse(r.Version, out var version) && version > installed.Semantic));

    /// <summary>Pure evaluation of a check result against the installed build (unit-tested).</summary>
    public static UpdateStatus Evaluate(ProductBuild installed, UpdateSettings settings, UpdateCheckState? state, bool allowed, string? repository, DeploymentKind deployment,
        string? packageSource = null)
    {
        var warnings = new List<string>();
        if (installed.IsDevelopmentBuild) warnings.Add(UpdateWarnings.DevelopmentBuild);
        var releases = state?.Releases ?? [];
        var prereleases = OffersPrereleases(installed, settings, releases);
        var channel = releases.Where(r => prereleases || !r.Prerelease)
            .Where(r => SemanticVersion.TryParse(r.Version, out _)).OrderByDescending(r => r.Semantic).ToList();
        var latest = channel.FirstOrDefault();
        var newer = channel.Where(r => r.Semantic > installed.Semantic).ToList();
        if (latest is not null && latest.Semantic.Major > installed.Semantic.Major) warnings.Add(UpdateWarnings.MajorUpgrade);
        if (state?.Success == true && !installed.IsDevelopmentBuild && releases.All(r => r.Semantic != installed.Semantic))
            warnings.Add(UpdateWarnings.InstalledNotPublished);
        if (state?.Warnings.Contains(UpdateWarnings.SkippedReleases) == true) warnings.Add(UpdateWarnings.SkippedReleases);
        return new UpdateStatus
        {
            Installed = installed, RuntimeIdentifier = ProductInfo.RuntimeIdentifier, Deployment = deployment, PackageSource = packageSource,
            Settings = settings, AllowedByConfiguration = allowed, Repository = repository, LastCheck = state, Latest = latest, UpdateAvailable = newer.Count > 0,
            SecurityUpdate = newer.Any(r => r.Security),
            Newer = newer, Warnings = warnings, NextCheckAt = NextCheck(settings, state, allowed),
        };
    }

    private void Publish(UpdateStatus status)
    {
        cached = status;
        if (status.UpdateAvailable && status.Settings.Notify && status.Latest is { } latest)
        {
            // E-mail, Telegram and webhooks (docs/NOTIFICATIONS.md): deduplicated per version, so a repeated check does not announce it again.
            // A newer release whose notes have a Security section (the latest or one in between) is a warning instead of information.
            var security = status.SecurityUpdate;
            if (channels is not null && announced != latest.Version)
            {
                announced = latest.Version;
                _ = channels.PublishAsync(latest.Version, status.Installed.Version, security, CancellationToken.None);
            }
            // The notification center keeps an open item's kind and title: a different version or kind replaces the item.
            var current = (security ? SecurityNotificationKind : NotificationKind) + "|" + latest.Version;
            if (Interlocked.Exchange(ref raised, current) is { } previous && previous != current) notifications.Resolve(NotificationKey);
            notifications.Raise(NotificationKey, new NotificationItem
            {
                Kind = security ? SecurityNotificationKind : NotificationKind, Severity = security ? "warning" : "info", Title = "ContextIndex " + latest.Version,
                Message = security
                    ? $"ContextIndex {latest.Version} is available and contains security fixes (installed: {status.Installed.Version})."
                    : $"ContextIndex {latest.Version} is available (installed: {status.Installed.Version}).",
                CreatedAt = time.GetUtcNow(),
                UpdatedAt = time.GetUtcNow(), Occurrences = 1, Transient = true,
            });
        }
        else
        {
            raised = null;
            notifications.Resolve(NotificationKey);
        }
    }

    private async Task<T?> ReadAsync<T>(string key, CancellationToken cancellationToken) where T : class
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (row is null) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(row.Value, Json);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Ignoring unreadable update data {Key}", key);
            return null;
        }
    }

    private async Task WriteAsync<T>(string key, T value, string actor, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var json = JsonSerializer.Serialize(value, Json);
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (row is null) db.Settings.Add(new SettingEntry { Key = key, Value = json, UpdatedBy = actor });
        else
        {
            row.Value = json;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            row.UpdatedBy = actor;
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task AuditAsync(string actor, string? actorId, string action, string details, bool success, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
            await audit.WriteAsync(new AuditEvent { Actor = actor, ActorId = actorId, Action = action, Target = "updates", Details = details, Success = success },
                cancellationToken);
    }
}

/// <summary>Runs the periodic check in the web host while it is on (the default of new installations) and the configuration allows it.</summary>
public sealed class UpdateCheckBackgroundService(UpdateService updates, UpdateOptions options, TimeProvider time, ILogger<UpdateCheckBackgroundService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Allowed) return;
        // Let the host start; then evaluate the cached state (indicator after a restart) and check when due.
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), time, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15), time);
        do
        {
            try
            {
                var status = await updates.GetStatusAsync(stoppingToken);
                // Small random delay so that many instances do not hit the API at the same second. A build that knows no repository
                // (development builds without ContextIndex:Updates:Repository) has nothing to check periodically; "Check now" explains it.
                if (status.Repository is not null && status.NextCheckAt is { } due && due <= time.GetUtcNow())
                {
                    await Task.Delay(TimeSpan.FromSeconds(Random.Shared.Next(0, 120)), time, stoppingToken);
                    await updates.CheckNowAsync("system", null, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger.LogWarning(ex, "Periodic update check failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }
}
