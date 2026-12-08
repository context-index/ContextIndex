// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Monitoring.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Updates.Install;

/// <summary>The web host's side of an installation: which service manager runs it, and the stop that lets <c>Program</c> switch the files.</summary>
public interface IInAppUpdateHost
{
    UpdateServiceManager ServiceManager { get; }

    /// <summary>
    /// Stops the web host (after the current response); <c>Program</c> then calls <see cref="InAppUpdateService.CompleteAfterStop"/>. Hosts
    /// that <c>Program</c> did not start (integration and browser tests) only record the request.
    /// </summary>
    void RequestStop(string reason);
}

/// <summary>What <c>Program</c> does after the host stopped for an installation.</summary>
/// <param name="ExitCode">The process exit code (75: the service manager starts it again).</param>
/// <param name="Start">The program to start first (no service manager), or null.</param>
public sealed record UpdateExit(int ExitCode, ProcessStartInfo? Start);

/// <summary>
/// Installs a newer release from the application (docs-site/docs/administration/updates.mdx, "Installing an update"). Administrators only;
/// every step is audited. The design and its reasons are documented there and in docs/UPDATES.md:
/// <list type="number">
/// <item><b>Prepare</b> (the server keeps running): the verified archive of the last update check (<see cref="UpdateDownloadService"/>), extracted
/// next to the installation, its layout and version checked, the local <c>web/appsettings*.json</c> carried over, and both new programs
/// test-started (<c>--version</c>) on this machine. Nothing running is touched; the prepared version can be discarded.</item>
/// <item><b>Restart</b>: the host stops; the folders are switched while no ContextIndex process runs (renames on the same volume; Windows:
/// <see cref="WindowsUpdateHelper"/>); the service manager (exit code 75) or ContextIndex itself starts the new version.</item>
/// <item><b>Confirm or roll back</b>: the new version marks the installation complete once it serves requests. If it fails to start (an
/// exception before it is ready, or <see cref="InstallMarker.MaxAttempts"/> starts without becoming ready) it puts the previous version back;
/// a SQLite database it had upgraded is restored from the verified backup it made (it never served a request, so nothing is lost). A
/// PostgreSQL database upgraded without a ContextIndex backup is never rolled back automatically.</item>
/// </list>
/// Containers are never updated in place (<see cref="InstallBlockers.Container"/>): the page shows the image commands instead.
/// </summary>
public sealed class InAppUpdateService(
    UpdateService updates, UpdateDownloadService downloads, UpdateOptions options, DataPaths paths, IInstallEnvironmentProbe probe, IUpdateProcessRunner runner,
    IServiceScopeFactory scopes, NotificationCenter notifications, TimeProvider time, ILogger<InAppUpdateService> logger, IInAppUpdateHost? host = null,
    FeatureUsageCounters? usage = null)
{
    public const string InstalledNotificationKind = "update.installed";
    public const string FailedNotificationKind = "update.install-failed";
    private const string NotificationKey = "update.install";
    private static readonly TimeSpan SmokeTestTimeout = TimeSpan.FromSeconds(90);

    private readonly Lock sync = new();
    private InstallProgress progress = InstallProgress.Idle(DateTimeOffset.UtcNow);
    private CancellationTokenSource? running;
    private volatile bool exitPending;
    private UpdateServiceManager exitManager;

    public event Action<InstallProgress>? Changed;

    /// <summary>The web host's folder (replaceable by tests).</summary>
    internal string BaseDirectory { get; set; } = AppContext.BaseDirectory;

    /// <summary>The build that installs (replaceable by tests).</summary>
    internal ProductBuild Installed { get; set; } = ProductInfo.Current;

    /// <summary>The operating system's rules (replaceable by tests: Windows switches through the helper).</summary>
    internal bool Windows { get; set; } = OperatingSystem.IsWindows();

    public InstallProgress Progress
    {
        get
        {
            lock (sync) return progress;
        }
    }

    public string UpdatesRoot => downloads.DownloadRoot;
    private InstallJournalStore Journal => new(UpdatesRoot);

    /// <summary>A restart for an installation was requested and <see cref="CompleteAfterStop"/> has not run yet.</summary>
    public bool ExitPending => exitPending;

    public async Task<InstallStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        var status = await updates.GetStatusAsync(cancellationToken);
        var latest = status.Newer.FirstOrDefault();
        var asset = latest?.Assets.FirstOrDefault(a => a.Name == UpdateDownloadService.ArchiveName(latest.Version, status.RuntimeIdentifier));
        var environment = await probe.ProbeAsync(asset?.SizeBytes, cancellationToken);
        var readiness = InstallReadinessEvaluator.Evaluate(environment);
        var commands = latest is null
            ? []
            : UpgradeCommands.For(environment.Deployment, environment.Layout, status.Installed.Version, latest.Version, status.RuntimeIdentifier, updates.Repository,
                paths.DataDirectory, environment.Windows, environment.MacOs, environment.PackageSource);
        var journal = Journal.Read();
        var current = Progress;
        // After a restart the in-memory progress is gone: a prepared journal of this version is ready to restart again.
        if (current.Phase == InstallPhase.Idle && journal is { State: InstallStates.Prepared } prepared && prepared.FromVersion == Installed.Version
            && Directory.Exists(prepared.StagedRoot))
            current = new InstallProgress(InstallPhase.ReadyToRestart, prepared.ToVersion, null, prepared.PreparedAt);
        return new InstallStatus(readiness, current, journal, commands);
    }

    // ------------------------------------------------------------------------------------------------------------- prepare

    /// <summary>Starts the preparation in the background (download when needed, verify, extract, test). Throws for requests that cannot be served.</summary>
    public async Task<InstallProgress> PrepareAsync(InstallRequest request, string actor, string? actorId, CancellationToken cancellationToken)
    {
        if (!options.Allowed) throw new InvalidOperationException(ServiceMessages.UpdatesDisabledByConfiguration);
        var status = await updates.GetStatusAsync(cancellationToken);
        var release = status.Newer.FirstOrDefault(r => r.Version == request.Version)
                      ?? throw new ArgumentException(ServiceMessages.Format(ServiceMessages.UpdateInstallNotNewer, request.Version));
        var assetName = UpdateDownloadService.ArchiveName(release.Version, status.RuntimeIdentifier);
        var asset = release.Assets.FirstOrDefault(a => a.Name == assetName)
                    ?? throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.UpdateNoAssetForPlatform, release.Version, status.RuntimeIdentifier));
        if (release.Assets.All(a => a.Name != UpdateDownloadService.ChecksumsAssetName))
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.UpdateNoChecksums, release.Version));
        var environment = await probe.ProbeAsync(asset.SizeBytes, cancellationToken);
        var readiness = InstallReadinessEvaluator.Evaluate(environment);
        if (!readiness.Possible)
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.UpdateInstallNotPossible, string.Join(" ", readiness.Blockers.Select(b => b.Detail))));
        if (readiness.BackupConfirmationRequired && !request.ConfirmBackup) throw new InvalidOperationException(ServiceMessages.UpdateInstallConfirmBackup);
        if (Journal.Read() is { } open && open.State is InstallStates.Applying or InstallStates.Swapped)
            throw new InvalidOperationException(ServiceMessages.UpdateInstallRunning);
        CancellationTokenSource cts;
        lock (sync)
        {
            if (progress.Phase is InstallPhase.Downloading or InstallPhase.Verifying or InstallPhase.Restarting)
                throw new InvalidOperationException(ServiceMessages.UpdateInstallRunning);
            cts = running = new CancellationTokenSource();
            Set(new InstallProgress(InstallPhase.Downloading, release.Version, null, time.GetUtcNow()));
        }
        await AuditAsync(actor, actorId, "updates.install-started",
            $"{Installed.Version} → {release.Version} ({asset.Name}; strategy {readiness.Strategy}, restart {readiness.RestartMode}" +
            (request.ConfirmBackup ? "; PostgreSQL backup confirmed by the administrator" : "") + ")", true);
        Count("updates.install.started");
        Count("updates.install.strategy." + readiness.Strategy);
        Count("updates.install.restart-mode." + readiness.RestartMode);
        if (request.ConfirmBackup && readiness.BackupConfirmationRequired) Count("updates.install.backup-confirmed");
        _ = Task.Run(() => RunPrepareAsync(release, asset, environment.Layout!, request.ConfirmBackup && readiness.BackupConfirmationRequired, actor, actorId, cts.Token),
            CancellationToken.None);
        return Progress;
    }

    /// <summary>The preparation itself (the background task; also called directly by tests).</summary>
    internal async Task RunPrepareAsync(ReleaseInfo release, ReleaseAsset asset, InstallationLayout layout, bool backupConfirmed, string actor, string? actorId,
        CancellationToken cancellationToken)
    {
        string? staged = null;
        try
        {
            var (archive, sha256) = await VerifiedArchiveAsync(release, asset, actor, actorId, cancellationToken);
            Set(Progress with { Phase = InstallPhase.Verifying, UpdatedAt = time.GetUtcNow() });
            DiscardPrepared(Journal.Read(), "replaced by a new preparation");
            staged = layout.StagedRootFor(release.Version, ProductInfo.RuntimeIdentifier);
            UpdateArchive.TryDelete(staged);
            await UpdateArchive.ExtractAsync(archive, staged, UpdateArchive.TopFolder(release.Version, ProductInfo.RuntimeIdentifier), cancellationToken);
            VerifyLayout(staged, release.Version);
            var carried = CarryOverConfiguration(layout.Root, staged);
            await SmokeTestAsync(staged, release.Version, cancellationToken);
            var journal = new InstallJournal
            {
                State = InstallStates.Prepared, FromVersion = Installed.Version, ToVersion = release.Version, RuntimeIdentifier = ProductInfo.RuntimeIdentifier,
                Strategy = layout.Strategy, InstallRoot = layout.Root, StagedRoot = staged, PreviousRoot = layout.PreviousRootFor(Installed.Version),
                LinkPath = layout.LinkPath, Archive = archive, ArchiveSha256 = sha256, RequestedBy = actor, RequestedById = actorId, PreparedAt = time.GetUtcNow(),
                PostgresBackupConfirmed = backupConfirmed, CarriedOver = carried,
            };
            Journal.Write(journal);
            staged = null;
            await AuditAsync(actor, actorId, "updates.install-prepared",
                $"{journal.FromVersion} → {journal.ToVersion}: extracted and test-started in {journal.StagedRoot}" +
                (carried.Count > 0 ? "; kept local configuration: " + string.Join(", ", carried) : ""), true);
            Count("updates.install.prepared");
            Set(Progress with { Phase = InstallPhase.ReadyToRestart, Error = null, UpdatedAt = time.GetUtcNow() });
        }
        catch (OperationCanceledException)
        {
            await AuditAsync(actor, actorId, "updates.install-cancelled", $"{Installed.Version} → {release.Version}: cancelled while preparing", true);
            Count("updates.install.cancelled");
            Set(InstallProgress.Idle(time.GetUtcNow()));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or TimeoutException or HttpRequestException
                                       or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            logger.LogWarning("Preparing the update to {Version} failed: {Error}", release.Version, ex.Message);
            await AuditAsync(actor, actorId, "updates.install-failed", $"{Installed.Version} → {release.Version}: preparation failed: {ex.Message}", false);
            Count("updates.install.failed");
            Set(Progress with { Phase = InstallPhase.Failed, Error = ex.Message, UpdatedAt = time.GetUtcNow() });
        }
        finally
        {
            if (staged is not null) UpdateArchive.TryDelete(staged);
        }
    }

    /// <summary>
    /// The archive of this release, verified: the running download's result, an archive verified earlier (its <c>.sha256</c> file, checked
    /// again), or a new download (<see cref="UpdateDownloadService"/>: HTTPS from allowed hosts, SHA256SUMS and GitHub's digest).
    /// </summary>
    private async Task<(string Path, string Sha256)> VerifiedArchiveAsync(ReleaseInfo release, ReleaseAsset asset, string actor, string? actorId,
        CancellationToken cancellationToken)
    {
        var current = downloads.Progress;
        if (current is { State: DownloadState.Verified, Path: { } verified, Sha256: { } hash } && current.Version == release.Version && File.Exists(verified))
            return (verified, hash);
        var file = Path.Combine(UpdatesRoot, InstallationLayout.Segment(release.Version), asset.Name);
        if (await VerifiedOnDiskAsync(file, cancellationToken) is { } known) return (file, known);
        if (current.State != DownloadState.Downloading || current.Version != release.Version)
            await downloads.StartAsync(release.Version, actor, actorId, cancellationToken);
        while (true)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250), time, cancellationToken);
            var state = downloads.Progress;
            if (state.Version != release.Version) throw new IOException("Another download replaced this one.");
            switch (state.State)
            {
                case DownloadState.Verified when state.Path is { } path && state.Sha256 is { } sha:
                    return (path, sha);
                case DownloadState.Failed:
                    throw new IOException("The download failed: " + state.Error);
                case DownloadState.Cancelled:
                    throw new OperationCanceledException();
            }
        }
    }

    /// <summary>An archive verified by an earlier download: its <c>.sha256</c> file matches its content again.</summary>
    private static async Task<string?> VerifiedOnDiskAsync(string file, CancellationToken cancellationToken)
    {
        if (!File.Exists(file) || !File.Exists(file + ".sha256")) return null;
        var recorded = (await File.ReadAllTextAsync(file + ".sha256", cancellationToken)).Split(' ', 2)[0].Trim().ToLowerInvariant();
        await using var stream = File.OpenRead(file);
        var actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
        return recorded.Length == 64 && string.Equals(recorded, actual, StringComparison.Ordinal) ? actual : null;
    }

    private void VerifyLayout(string staged, string version)
    {
        var missing = new[]
            {
                InstallationLayout.WebExecutable(staged, Windows), Path.Combine(staged, InstallationLayout.WebFolder, "appsettings.json"),
                InstallationLayout.CliExecutable(staged, Windows), Path.Combine(staged, InstallationLayout.VersionFile),
            }
            .Where(f => !File.Exists(f)).Select(f => Path.GetRelativePath(staged, f)).ToList();
        if (missing.Count > 0) throw new InvalidDataException("The archive misses " + string.Join(", ", missing) + ".");
        var recorded = File.ReadAllText(Path.Combine(staged, InstallationLayout.VersionFile)).Trim();
        if (!string.Equals(recorded, version, StringComparison.Ordinal))
            throw new InvalidDataException($"The archive's VERSION file says {recorded}, not {version}.");
    }

    /// <summary>
    /// Keeps the operator's configuration next to the program: every <c>web/appsettings*.json</c> of the running installation that the new
    /// version does not have, or has with other content, is copied into the new version (the new version's own file is kept as
    /// <c>appsettings.json.release</c> for comparison). The shipped file only sets the documented defaults, so keeping a changed one is safe.
    /// </summary>
    internal static IReadOnlyList<string> CarryOverConfiguration(string root, string staged)
    {
        var carried = new List<string>();
        var oldWeb = Path.Combine(root, InstallationLayout.WebFolder);
        var newWeb = Path.Combine(staged, InstallationLayout.WebFolder);
        if (!Directory.Exists(oldWeb)) return carried;
        foreach (var file in Directory.EnumerateFiles(oldWeb, "appsettings*.json"))
        {
            var name = Path.GetFileName(file);
            var target = Path.Combine(newWeb, name);
            if (File.Exists(target))
            {
                if (File.ReadAllBytes(target).AsSpan().SequenceEqual(File.ReadAllBytes(file))) continue;
                File.Copy(target, target + ".release", overwrite: true);
            }
            File.Copy(file, target, overwrite: true);
            carried.Add("web/" + name);
        }
        return carried;
    }

    /// <summary>Both new programs must start on this machine and report the new version (architecture, native libraries, permissions).</summary>
    private async Task SmokeTestAsync(string staged, string version, CancellationToken cancellationToken)
    {
        foreach (var program in new[] { InstallationLayout.WebExecutable(staged, Windows), InstallationLayout.CliExecutable(staged, Windows) })
        {
            var (code, output) = await runner.RunAsync(program, ["--version"], SmokeTestTimeout, cancellationToken);
            var reported = output.Trim().Split('\n').LastOrDefault()?.Trim();
            if (code != 0 || !string.Equals(reported, version, StringComparison.Ordinal))
                throw new InvalidDataException($"The test start of {Path.GetRelativePath(staged, program)} failed (exit code {code}, output: " +
                                               $"{Shorten(output.Trim())}); the new version would not run on this machine.");
        }
    }

    private static string Shorten(string text) => text.Length > 300 ? text[..300] + "…" : text.Length == 0 ? "none" : text;

    // ------------------------------------------------------------------------------------------------------------- discard

    /// <summary>Cancels a running preparation or discards the prepared version (before the restart). False when there is nothing to discard.</summary>
    public async Task<bool> DiscardAsync(string actor, string? actorId, CancellationToken cancellationToken)
    {
        lock (sync)
        {
            if (progress.Phase is InstallPhase.Downloading or InstallPhase.Verifying)
            {
                if (progress.Phase == InstallPhase.Downloading) downloads.Cancel();
                running?.Cancel();
                return true;
            }
            if (progress.Phase == InstallPhase.Restarting) return false;
        }
        var journal = Journal.Read();
        if (journal is not { State: InstallStates.Prepared }) return false;
        DiscardPrepared(journal, "discarded by an administrator");
        await AuditAsync(actor, actorId, "updates.install-cancelled", $"{journal.FromVersion} → {journal.ToVersion}: the prepared version was discarded", true);
        Count("updates.install.discarded");
        Set(InstallProgress.Idle(time.GetUtcNow()));
        return true;
    }

    private void DiscardPrepared(InstallJournal? journal, string reason)
    {
        if (journal is not { State: InstallStates.Prepared }) return;
        UpdateArchive.TryDelete(journal.StagedRoot);
        Journal.Write(journal with { State = InstallStates.Cancelled, CompletedAt = time.GetUtcNow(), Error = reason, Reported = true });
    }

    // ------------------------------------------------------------------------------------------------------------- restart

    /// <summary>Starts the switch to the prepared version: the host stops, the folders are switched, the new version starts.</summary>
    public async Task<InstallProgress> RequestRestartAsync(string actor, string? actorId, CancellationToken cancellationToken)
    {
        var journal = Journal.Read();
        if (journal is not { State: InstallStates.Prepared } || journal.FromVersion != Installed.Version || !Directory.Exists(journal.StagedRoot))
            throw new InvalidOperationException(ServiceMessages.UpdateInstallNotPrepared);
        if (host is null) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.UpdateInstallNotPossible, ServiceMessages.UpdateBlockNoRestartHost));
        var environment = await probe.ProbeAsync(null, cancellationToken);
        var readiness = InstallReadinessEvaluator.Evaluate(environment);
        if (!readiness.Possible)
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.UpdateInstallNotPossible, string.Join(" ", readiness.Blockers.Select(b => b.Detail))));
        lock (sync)
        {
            if (progress.Phase is InstallPhase.Downloading or InstallPhase.Verifying or InstallPhase.Restarting)
                throw new InvalidOperationException(ServiceMessages.UpdateInstallRunning);
            Set(new InstallProgress(InstallPhase.Restarting, journal.ToVersion, null, time.GetUtcNow()));
        }
        try
        {
            var arguments = Environment.GetCommandLineArgs().Skip(1).ToList();
            var workingDirectory = Environment.CurrentDirectory;
            var spawn = readiness.RestartMode == RestartModes.Spawn;
            var marker = new InstallMarker
            {
                Id = journal.Id, FromVersion = journal.FromVersion, ToVersion = journal.ToVersion, JournalPath = Journal.Path, Strategy = journal.Strategy,
                InstallRoot = journal.Strategy == InstallStrategies.Link ? journal.StagedRoot : journal.InstallRoot, PreviousRoot = journal.PreviousRoot,
                LinkPath = journal.LinkPath, RestartMode = readiness.RestartMode ?? RestartModes.ServiceManager, Arguments = arguments,
                WorkingDirectory = workingDirectory, PostgresBackupConfirmed = journal.PostgresBackupConfirmed,
            };
            if (Windows)
            {
                var folder = Path.Combine(UpdatesRoot, "helper-" + journal.Id);
                var parameters = new WindowsUpdateHelper.Parameters
                {
                    Root = journal.InstallRoot, Staged = journal.StagedRoot, Previous = journal.PreviousRoot,
                    Failed = InstallationLayout.FailedRootFor(journal.InstallRoot, journal.ToVersion),
                    Start = spawn ? InstallationLayout.WebExecutable(journal.InstallRoot, true) : "",
                    Arguments = spawn ? InstallationSwitch.WindowsCommandLine(arguments) : "",
                    WorkingDirectory = Directory.Exists(workingDirectory) ? workingDirectory : Path.Combine(journal.InstallRoot, InstallationLayout.WebFolder),
                    ServiceName = environment.ServiceManager == UpdateServiceManager.WindowsService ? environment.ServiceName ?? Hosting.ServiceDefinition.ServiceName : "",
                    Ready = Path.Combine(folder, WindowsUpdateHelper.ReadyName), Result = Path.Combine(folder, WindowsUpdateHelper.ResultName),
                    Log = Path.Combine(folder, WindowsUpdateHelper.LogName),
                };
                var (script, parametersFile) = WindowsUpdateHelper.Write(folder, parameters, Installed.Version);
                marker = marker with { WindowsHelper = script, WindowsHelperParameters = parametersFile };
                InstallMarker.Write(journal.StagedRoot, marker);
                await WindowsUpdateHelper.StartAsync(runner, script, parametersFile, parameters, WindowsUpdateHelper.ModeApply, Environment.ProcessId, cancellationToken);
            }
            else
            {
                InstallMarker.Write(journal.StagedRoot, marker);
            }
            Journal.Write(journal with
            {
                State = InstallStates.Applying, RestartRequestedBy = actor, RestartRequestedById = actorId, RestartRequestedAt = time.GetUtcNow(),
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            InstallMarker.Delete(journal.StagedRoot);
            logger.LogWarning("The restart for the update to {Version} could not be started: {Error}", journal.ToVersion, ex.Message);
            await AuditAsync(actor, actorId, "updates.install-failed", $"{journal.FromVersion} → {journal.ToVersion}: the restart could not be started: {ex.Message}", false);
            Count("updates.install.failed");
            Set(new InstallProgress(InstallPhase.Failed, journal.ToVersion, ex.Message, time.GetUtcNow()));
            return Progress;
        }
        await AuditAsync(actor, actorId, "updates.restart-requested",
            $"{journal.FromVersion} → {journal.ToVersion}: restarting to install (strategy {journal.Strategy}, restart {readiness.RestartMode})", true);
        Count("updates.install.restart-requested");
        exitManager = environment.ServiceManager;
        exitPending = true;
        host.RequestStop($"installing ContextIndex {journal.ToVersion}");
        return Progress;
    }

    /// <summary>
    /// Called by <c>Program</c> after the host stopped for an installation: Linux/macOS switch the folders here (Windows: the helper does it
    /// once this process ended), and the exit code and the program to start tell <c>Program</c> how the new version starts.
    /// </summary>
    public UpdateExit CompleteAfterStop()
    {
        // The host and its services are disposed when this runs: only files, the journal and the console are used.
        exitPending = false;
        var manager = exitManager;
        var journal = Journal.Read();
        if (journal is not { State: InstallStates.Applying } || journal.FromVersion != Installed.Version)
            return Exit(manager, journal?.InstallRoot ?? "", [], null);
        var marker = InstallMarker.Read(journal.StagedRoot);
        var arguments = marker?.Arguments ?? [];
        var workingDirectory = marker?.WorkingDirectory;
        if (Windows)
            // The helper waits for this process, switches the folders and starts the program when no service manager does.
            return new UpdateExit(manager == UpdateServiceManager.None ? 0 : Hosting.ServiceDefinition.RestartExitCode, null);
        try
        {
            InstallationSwitch.Apply(journal.Strategy, journal.InstallRoot, journal.StagedRoot, journal.PreviousRoot, journal.LinkPath);
            Journal.Write(journal with { State = InstallStates.Swapped, SwappedAt = time.GetUtcNow() });
            Console.Error.WriteLine($"ContextIndex {journal.FromVersion} was replaced by {journal.ToVersion}; starting the new version.");
            var root = journal.Strategy == InstallStrategies.Link ? journal.LinkPath ?? journal.StagedRoot : journal.InstallRoot;
            return Exit(manager, root, arguments, workingDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"ContextIndex: replacing the program files failed, ContextIndex {journal.FromVersion} starts again: {ex.Message}");
            Journal.Write(journal with { State = InstallStates.Failed, CompletedAt = time.GetUtcNow(), Error = "The program files could not be replaced: " + ex.Message });
            InstallMarker.Delete(journal.StagedRoot);
            return Exit(manager, journal.InstallRoot, arguments, workingDirectory);
        }
    }

    private UpdateExit Exit(UpdateServiceManager manager, string root, IReadOnlyList<string> arguments, string? workingDirectory) =>
        manager != UpdateServiceManager.None || root.Length == 0
            ? new UpdateExit(Hosting.ServiceDefinition.RestartExitCode, null)
            : new UpdateExit(0, InstallationSwitch.StartInfo(root, arguments, workingDirectory, Windows));

    // ------------------------------------------------------------------------------------------------------------- after the restart

    /// <summary>
    /// Before the databases are opened: brings the journal up to date with what happened during the restart (the Windows helper's result, a
    /// new version that never confirmed its start), and after a rollback restores the SQLite management database that the new version
    /// upgraded (its verified pre-upgrade backup; the newer file is kept next to it).
    /// </summary>
    public async Task BeforeDatabaseAsync(CancellationToken cancellationToken)
    {
        var journal = Journal.Read();
        if (journal is null || !InstallStates.IsOpen(journal.State) && journal.State != InstallStates.RolledBack) return;
        var current = Installed.Version;
        var helper = WindowsUpdateHelper.ReadResult(Path.Combine(UpdatesRoot, "helper-" + journal.Id));
        var updated = journal;
        if (journal.State == InstallStates.Applying && current == journal.ToVersion)
            updated = journal with { State = InstallStates.Swapped, SwappedAt = time.GetUtcNow() };
        else if (journal.State == InstallStates.Applying && current == journal.FromVersion)
            updated = journal with
            {
                State = InstallStates.Failed, CompletedAt = time.GetUtcNow(),
                Error = helper is { } result && result.StartsWith("failed:", StringComparison.Ordinal)
                    ? "The program files were not replaced: " + result["failed:".Length..].Trim()
                    : "The program files were not replaced (the server started again before the switch).",
            };
        else if (journal.State == InstallStates.Swapped && current == journal.FromVersion)
            updated = journal with
            {
                State = InstallStates.RolledBack, CompletedAt = time.GetUtcNow(),
                Error = journal.Error ?? "The new version did not confirm its start; the previous version runs again.",
            };
        if (updated.State == InstallStates.RolledBack && current == updated.FromVersion && updated is { DatabaseUpgraded: true, DatabaseBackup: { } backup, RestoredBackup: null })
            updated = await RestoreDatabaseAsync(updated, backup, cancellationToken);
        if (!ReferenceEquals(updated, journal)) Journal.Write(updated);
    }

    private async Task<InstallJournal> RestoreDatabaseAsync(InstallJournal journal, string backup, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<EffectiveDatabase>();
        var module = DatabaseBootstrap.Module(scope.ServiceProvider.GetRequiredService<IReadOnlyList<IDatabaseProviderModule>>(), database.Provider);
        var file = module.CanBackUpDatabase ? module.DatabaseFile(database.ConnectionString) : null;
        if (file is null) return journal with { Error = journal.Error + " The database is not a SQLite file; restore it from your own backup." };
        try
        {
            var manifest = await scope.ServiceProvider.GetRequiredService<InstallationBackupService>().VerifyAsync(backup, cancellationToken);
            var source = Path.Combine(backup, "management", Path.GetFileName(file));
            if (!manifest.IncludesManagementDatabase || !File.Exists(source)) throw new InvalidDataException("the backup holds no management database.");
            var aside = $"{file}.rolled-back-{InstallationLayout.Segment(journal.ToVersion)}-{time.GetUtcNow():yyyyMMdd'T'HHmmss'Z'}";
            if (File.Exists(file)) File.Move(file, aside);
            foreach (var suffix in new[] { "-wal", "-shm" })
                if (File.Exists(file + suffix)) File.Move(file + suffix, aside + suffix);
            File.Copy(source, file);
            logger.LogWarning("Restored the management database from {Backup} after the rollback of ContextIndex {Version}; the upgraded database was kept as {Aside}",
                backup, journal.ToVersion, aside);
            return journal with { RestoredBackup = backup };
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            logger.LogError("The management database could not be restored from {Backup}: {Error}", backup, ex.Message);
            return journal with
            {
                Error = journal.Error + $" The database the new version upgraded could not be restored automatically ({ex.Message}); restore {backup} by hand " +
                        "(docs: Upgrading, Rollback).",
            };
        }
    }

    /// <summary>The web host's migration request: a PostgreSQL upgrade the administrator confirmed when installing this version.</summary>
    public MigrationRequest WebHostMigrationRequest() =>
        new(SchemaOwner.WebHost, BackupConfirmed: PendingMarker() is { PostgresBackupConfirmed: true });

    /// <summary>The marker of an installation of this version that has not confirmed its start yet.</summary>
    public InstallMarker? PendingMarker() =>
        InstallationLayout.Detect(BaseDirectory, Windows) is { } layout && InstallMarker.Read(layout.Root) is { } marker && marker.ToVersion == Installed.Version
            ? marker : null;

    /// <summary>Records that this new version upgraded the management database (and its backup), which decides how a rollback works.</summary>
    public void DatabaseInitialized(MigrationResult result)
    {
        if (result.AppliedNow.Count == 0 || result.Before.IsNew) return;
        if (InstallationLayout.Detect(BaseDirectory, Windows) is not { } layout || InstallMarker.Read(layout.Root) is not { } marker || marker.ToVersion != Installed.Version)
            return;
        var backup = result.Backup?.Directory;
        InstallMarker.Write(layout.Root, marker with { DatabaseUpgraded = true, DatabaseBackup = backup });
        InstallJournalStore.Patch(marker.JournalPath, new Dictionary<string, JsonNode?>
        {
            ["databaseUpgraded"] = true, ["databaseBackup"] = backup is null ? null : JsonValue.Create(backup),
        });
    }

    /// <summary>The new version serves requests: the installation is complete (marker removed, old leftovers cleaned up, audited).</summary>
    public async Task ConfirmStartedAsync()
    {
        try
        {
            var journal = Journal.Read();
            var layout = InstallationLayout.Detect(BaseDirectory, Windows);
            var pending = layout is not null && InstallMarker.Read(layout.Root) is { } marker && marker.ToVersion == Installed.Version;
            if (pending) InstallMarker.Delete(layout!.Root);
            // A start that failed earlier (a rollback that was not possible) may succeed later: the version that serves requests is installed.
            if (journal is { State: InstallStates.Swapped or InstallStates.Applying } or { State: InstallStates.Failed, Reported: false } && pending
                && journal.ToVersion == Installed.Version)
            {
                Journal.Write(journal with { State = InstallStates.Installed, CompletedAt = time.GetUtcNow(), Error = null });
                CleanUpLeftovers(journal);
            }
            await ReportAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            logger.LogWarning(ex, "The completed update could not be recorded");
        }
    }

    /// <summary>Removes older previous and failed folders of earlier installations (keeps the previous version of this one).</summary>
    private void CleanUpLeftovers(InstallJournal journal)
    {
        if (journal.Strategy != InstallStrategies.Swap) return;
        var parent = Path.GetDirectoryName(journal.InstallRoot);
        if (parent is null || !Directory.Exists(parent)) return;
        var name = Path.GetFileName(journal.InstallRoot);
        foreach (var folder in Directory.EnumerateDirectories(parent, name + ".*"))
        {
            // Windows also matches the folder itself for "name.*".
            var folderName = Path.GetFileName(folder);
            if (folderName.Length <= name.Length + 1 || !folderName.StartsWith(name + ".", StringComparison.Ordinal)) continue;
            var suffix = folderName[(name.Length + 1)..];
            var ours = suffix.StartsWith("previous-", StringComparison.Ordinal) || suffix.StartsWith("failed-", StringComparison.Ordinal) ||
                       suffix.StartsWith("update-", StringComparison.Ordinal);
            if (ours && !string.Equals(folder, journal.PreviousRoot, StringComparison.Ordinal)) UpdateArchive.TryDelete(folder);
        }
    }

    /// <summary>Audits and announces the outcome of the last installation once (the version that runs after it does this).</summary>
    public async Task ReportAsync()
    {
        var journal = Journal.Read();
        if (journal is null || journal.Reported) return;
        var current = Installed.Version;
        var actor = journal.RestartRequestedBy ?? journal.RequestedBy;
        var actorId = journal.RestartRequestedById ?? journal.RequestedById;
        var change = $"{journal.FromVersion} → {journal.ToVersion}";
        switch (journal.State)
        {
            case InstallStates.Installed when current == journal.ToVersion:
                await AuditAsync(actor, actorId, "updates.installed",
                    $"{change}: installed and started (restart requested {journal.RestartRequestedAt:u}); previous version kept in {journal.PreviousRoot}", true);
                Count("updates.install.installed");
                Notify(InstalledNotificationKind, "info", $"ContextIndex {journal.ToVersion} was installed (previous version: {journal.FromVersion}).");
                break;
            case InstallStates.RolledBack when current == journal.FromVersion:
                await AuditAsync(actor, actorId, "updates.rolled-back",
                    $"{change}: rolled back to {journal.FromVersion}: {journal.Error}" + (journal.RestoredBackup is { } restored ? $"; database restored from {restored}" : ""), false);
                Count("updates.install.rolled-back");
                if (journal.RestoredBackup is not null) Count("updates.install.database-restored");
                Notify(FailedNotificationKind, "warning", $"Installing ContextIndex {journal.ToVersion} failed and was rolled back: {journal.Error}");
                break;
            case InstallStates.Failed when current == journal.FromVersion || current == journal.ToVersion:
                await AuditAsync(actor, actorId, "updates.install-failed", $"{change}: {journal.Error}", false);
                Count("updates.install.failed");
                Notify(FailedNotificationKind, "warning", $"Installing ContextIndex {journal.ToVersion} failed: {journal.Error}");
                break;
            default:
                return;
        }
        Journal.Write(journal with { Reported = true });
    }

    private void Notify(string kind, string severity, string message)
    {
        notifications.Resolve(NotificationKey);
        notifications.Raise(NotificationKey, new NotificationItem
        {
            Kind = kind, Severity = severity, Title = "ContextIndex " + Installed.Version, Message = message, CreatedAt = time.GetUtcNow(), UpdatedAt = time.GetUtcNow(),
            Occurrences = 1, Transient = true,
        });
    }

    private void Count(string name) => usage?.Count(FeatureUsageKeys.Feature, name);

    private void Set(InstallProgress value)
    {
        lock (sync) progress = value;
        Changed?.Invoke(value);
    }

    private async Task AuditAsync(string actor, string? actorId, string action, string details, bool success)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
                await audit.WriteAsync(new AuditEvent { Actor = actor, ActorId = actorId, Action = action, Target = "updates", Details = details, Success = success },
                    CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Could not audit {Action}", action);
        }
    }
}
