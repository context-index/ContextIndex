// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Updates;
using ContextIndex.Infrastructure.Updates.Install;
using ContextIndex.Modules.Monitoring.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Updates;

/// <summary>A web host that records the stop an installation asks for (the test host never restarts).</summary>
internal sealed class FakeUpdateHost : IInAppUpdateHost
{
    public UpdateServiceManager ServiceManager { get; set; } = UpdateServiceManager.None;
    public List<string> Stops { get; } = [];
    public void RequestStop(string reason) => Stops.Add(reason);
}

/// <summary>
/// The in-app installation end to end with fakes: a fake archive installation in a temporary folder, a verified release archive on disk,
/// a process runner that test-starts nothing for real, and a host that records the stop. Prepare → restart → switch → the new version
/// confirms (installed), or fails and is rolled back (with the SQLite database restored), every step audited. No process is restarted.
/// </summary>
public sealed class InAppUpdateServiceTests
{
    private const string From = "1.0.0";
    private const string To = "1.2.0";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed class Setup(TestEnvironment env, InAppUpdateService installer, FakeUpdateHost host, FakeProcessRunner runner, string root, bool windows)
        : IAsyncDisposable
    {
        public TestEnvironment Env => env;
        public InAppUpdateService Installer => installer;
        public FakeUpdateHost Host => host;
        public FakeProcessRunner Runner => runner;
        public string Root => root;
        public string Web => Path.Combine(root, "web");
        public bool Windows => windows;
        public InstallJournalStore Journal => new(installer.UpdatesRoot);

        public ValueTask DisposeAsync() => env.DisposeAsync();

        public async Task<List<Core.Auditing.AuditEvent>> AuditAsync() =>
            await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.Where(a => a.Action.StartsWith("updates.")).ToListAsync());

        public async Task<InstallProgress> PrepareAndWaitAsync(bool confirmBackup = false)
        {
            await installer.PrepareAsync(new InstallRequest(To, confirmBackup), "admin", "admin-id", CancellationToken.None);
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (installer.Progress.Phase is InstallPhase.Downloading or InstallPhase.Verifying && DateTime.UtcNow < deadline) await Task.Delay(50);
            return installer.Progress;
        }

        /// <summary>The same installer acting as the version that starts after the switch.</summary>
        public void RunAs(string version) => installer.Installed = Build(version);
    }

    private static ProductBuild Build(string version) => ProductInfo.Parse(version + "+0123456789abcdef", "stable", null, "acme/contextindex", null);

    private static async Task<Setup> CreateAsync(bool windows = false, DeploymentKind deployment = DeploymentKind.Direct, string smokeVersion = To)
    {
        var host = new FakeUpdateHost();
        var runner = new FakeProcessRunner { Respond = (_, arguments) => arguments is ["--version"] ? (0, smokeVersion + "\n") : (1, "") };
        var env = await TestEnvironment.CreateAsync(settingsOverrides: new Dictionary<string, string?> { ["ContextIndex:Updates:Repository"] = "acme/contextindex" },
            configureServices: s =>
            {
                s.AddSingleton<IInAppUpdateHost>(host);
                s.AddSingleton<IUpdateProcessRunner>(runner);
                s.AddHttpClient(GitHubReleaseClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new FakeGitHub());
            });
        var root = FakeInstallation.Create(Path.Combine(env.Root, "programs"), From, windows, appsettings: "{ \"Kestrel\": { \"Endpoints\": { } } }");
        var installed = Build(From);
        env.Services.GetRequiredService<UpdateService>().Installed = installed;
        var probe = (InstallEnvironmentProbe)env.Services.GetRequiredService<IInstallEnvironmentProbe>();
        probe.BaseDirectory = Path.Combine(root, "web");
        probe.Installed = installed;
        probe.Deployment = () => deployment;
        var installer = env.Services.GetRequiredService<InAppUpdateService>();
        installer.BaseDirectory = Path.Combine(root, "web");
        installer.Installed = installed;
        installer.Windows = windows;

        // The verified archive of an earlier download (its .sha256 next to it) and the last check that found the release.
        var assetName = UpdateDownloadService.ArchiveName(To, FakeInstallation.Rid);
        var archive = Path.Combine(installer.UpdatesRoot, To, assetName);
        FakeInstallation.WriteArchive(archive, UpdateArchive.TopFolder(To, FakeInstallation.Rid), FakeInstallation.ReleaseFiles(To, windows));
        var sha = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(archive)));
        await File.WriteAllTextAsync(archive + ".sha256", $"{sha}  {assetName}\n");
        var state = new UpdateCheckState
        {
            CheckedAt = DateTimeOffset.UtcNow, Success = true, Repository = "acme/contextindex",
            Releases =
            [
                new ReleaseInfo("v" + To, To, "ContextIndex " + To, false, DateTimeOffset.UtcNow, null, "## Added\n\n- New.",
                [
                    new ReleaseAsset(assetName, new FileInfo(archive).Length, $"https://github.com/acme/contextindex/releases/download/v{To}/{assetName}", sha),
                    new ReleaseAsset(UpdateDownloadService.ChecksumsAssetName, 200, $"https://github.com/acme/contextindex/releases/download/v{To}/SHA256SUMS.txt", null),
                ]),
            ],
        };
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            db.Settings.Add(new SettingEntry { Key = "updates.state", Value = JsonSerializer.Serialize(state, Json) });
            await db.SaveChangesAsync();
            return 0;
        });
        return new Setup(env, installer, host, runner, root, windows);
    }

    [Fact]
    public async Task Prepare_restart_switch_and_confirm_install_the_new_version_and_audit_every_step()
    {
        await using var setup = await CreateAsync();
        var status = await setup.Installer.GetStatusAsync(CancellationToken.None);
        Assert.True(status.Readiness.Possible, string.Join("; ", status.Readiness.Blockers.Select(b => b.Detail)));
        Assert.Equal(RestartModes.Spawn, status.Readiness.RestartMode);

        var prepared = await setup.PrepareAndWaitAsync();
        Assert.Equal(InstallPhase.ReadyToRestart, prepared.Phase);
        var journal = setup.Journal.Read()!;
        Assert.Equal(InstallStates.Prepared, journal.State);
        Assert.Equal((From, To), (journal.FromVersion, journal.ToVersion));
        Assert.Equal(To, File.ReadAllText(Path.Combine(journal.StagedRoot, "VERSION")).Trim());
        Assert.Contains("Kestrel", File.ReadAllText(Path.Combine(journal.StagedRoot, "web", "appsettings.json")), StringComparison.Ordinal);
        Assert.Equal(["web/appsettings.json"], journal.CarriedOver);
        // Both new programs were test-started; the running installation is untouched.
        Assert.Equal(2, setup.Runner.Runs.Count(r => r.Arguments is ["--version"]));
        Assert.Equal(From, File.ReadAllText(Path.Combine(setup.Root, "VERSION")).Trim());
        // After a restart of the old version the prepared state is still offered.
        Assert.Equal(InstallPhase.ReadyToRestart, (await setup.Installer.GetStatusAsync(CancellationToken.None)).Progress.Phase);

        var restarting = await setup.Installer.RequestRestartAsync("admin", "admin-id", CancellationToken.None);
        Assert.Equal(InstallPhase.Restarting, restarting.Phase);
        Assert.Single(setup.Host.Stops);
        Assert.Equal(InstallStates.Applying, setup.Journal.Read()!.State);
        Assert.NotNull(InstallMarker.Read(journal.StagedRoot));

        var exit = setup.Installer.CompleteAfterStop();
        Assert.Equal(0, exit.ExitCode);
        Assert.Equal(InstallationLayout.WebExecutable(setup.Root, false), exit.Start!.FileName);
        Assert.Equal(To, File.ReadAllText(Path.Combine(setup.Root, "VERSION")).Trim());
        Assert.Equal(From, File.ReadAllText(Path.Combine(journal.PreviousRoot, "VERSION")).Trim());
        Assert.Equal(InstallStates.Swapped, setup.Journal.Read()!.State);

        // The new version starts, counts its start and confirms once it serves requests.
        setup.RunAs(To);
        Assert.Null(InAppUpdateBoot.OnProcessStart(setup.Web, To, UpdateServiceManager.None, setup.Runner, windows: false));
        await setup.Installer.BeforeDatabaseAsync(CancellationToken.None);
        await setup.Installer.ConfirmStartedAsync();
        var done = setup.Journal.Read()!;
        Assert.Equal(InstallStates.Installed, done.State);
        Assert.True(done.Reported);
        Assert.Null(InstallMarker.Read(setup.Root));
        Assert.Contains(setup.Env.Services.GetRequiredService<NotificationCenter>().Transient, n => n.Kind == InAppUpdateService.InstalledNotificationKind);

        var audit = await setup.AuditAsync();
        foreach (var action in new[] { "updates.install-started", "updates.install-prepared", "updates.restart-requested", "updates.installed" })
        {
            var entry = Assert.Single(audit, a => a.Action == action);
            Assert.Equal("admin", entry.Actor);
            Assert.Contains($"{From} → {To}", entry.Details, StringComparison.Ordinal);
        }
        // Reported once: a second start of the same version writes nothing more.
        await setup.Installer.ConfirmStartedAsync();
        Assert.Single(await setup.AuditAsync(), a => a.Action == "updates.installed");

        // Usage meters (feature-usage-keys.json): the start, how it installs and restarts, preparation, restart and the outcome.
        var counts = setup.Env.Services.GetRequiredService<Core.Usage.FeatureUsageCounters>().Snapshot();
        foreach (var key in new[]
                 {
                     "updates.install.started", "updates.install.strategy.swap", "updates.install.restart-mode.spawn", "updates.install.prepared",
                     "updates.install.restart-requested", "updates.install.installed",
                 })
        {
            Assert.True(Core.Usage.FeatureUsageKeys.IsAllowed("feature:" + key), key);
            Assert.Equal(1, counts.GetValueOrDefault("feature:" + key));
        }
        Assert.False(counts.ContainsKey("feature:updates.install.backup-confirmed"));
    }

    [Fact]
    public async Task A_new_version_that_fails_after_upgrading_sqlite_is_rolled_back_and_the_database_restored()
    {
        await using var setup = await CreateAsync();
        Assert.Equal(InstallPhase.ReadyToRestart, (await setup.PrepareAndWaitAsync()).Phase);
        await setup.Installer.RequestRestartAsync("admin", "admin-id", CancellationToken.None);
        setup.Installer.CompleteAfterStop();

        // The new version makes its verified pre-upgrade backup, applies migrations, and then fails before it serves requests.
        setup.RunAs(To);
        var migrator = setup.Env.Services.GetRequiredService<SchemaMigrator>();
        var schema = await migrator.GetStatusAsync(CancellationToken.None);
        var backup = await setup.Env.Services.GetRequiredService<InstallationBackupService>().CreateAsync("pre-upgrade-" + To, schema.Applied, [], CancellationToken.None);
        setup.Installer.DatabaseInitialized(new MigrationResult(schema with { HasTables = true }, ["20990101000000_Future"], backup, []));
        Assert.True(setup.Journal.Read()!.DatabaseUpgraded);
        Assert.Equal(75, InAppUpdateBoot.OnStartFailed(setup.Web, To, new InvalidOperationException("The new version could not bind its port."),
            UpdateServiceManager.Systemd, setup.Runner, windows: false));
        Assert.Equal(From, File.ReadAllText(Path.Combine(setup.Root, "VERSION")).Trim());

        // The previous version starts: the database is restored (the upgraded file is kept next to it), the outcome audited and announced.
        setup.RunAs(From);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        await setup.Installer.BeforeDatabaseAsync(CancellationToken.None);
        var journal = setup.Journal.Read()!;
        Assert.Equal(InstallStates.RolledBack, journal.State);
        Assert.Equal(backup.Directory, journal.RestoredBackup);
        var database = Path.Combine(setup.Env.DataDirectory, "contextindex.db");
        Assert.True(File.Exists(database));
        Assert.Single(Directory.GetFiles(setup.Env.DataDirectory, "contextindex.db.rolled-back-1.2.0-*"),
            f => !f.EndsWith("-wal", StringComparison.Ordinal) && !f.EndsWith("-shm", StringComparison.Ordinal));
        await setup.Installer.ReportAsync();
        var rolledBack = Assert.Single(await setup.AuditAsync(), a => a.Action == "updates.rolled-back");
        Assert.False(rolledBack.Success);
        Assert.Equal("admin", rolledBack.Actor);
        Assert.Contains("could not bind its port", rolledBack.Details, StringComparison.Ordinal);
        Assert.Contains("database restored from", rolledBack.Details, StringComparison.Ordinal);
        Assert.Contains(setup.Env.Services.GetRequiredService<NotificationCenter>().Transient, n => n.Kind == InAppUpdateService.FailedNotificationKind);
        // The restored database is the one of this version: it opens.
        Assert.True((await migrator.GetStatusAsync(CancellationToken.None)).IsUpToDate);
    }

    [Fact]
    public async Task A_new_version_that_fails_its_test_start_is_never_offered_for_the_restart()
    {
        await using var setup = await CreateAsync(smokeVersion: "9.9.9");
        var failed = await setup.PrepareAndWaitAsync();
        Assert.Equal(InstallPhase.Failed, failed.Phase);
        Assert.Contains("test start", failed.Error, StringComparison.Ordinal);
        Assert.NotEqual(InstallStates.Prepared, setup.Journal.Read()?.State);
        Assert.Empty(Directory.GetDirectories(Path.GetDirectoryName(setup.Root)!, "*.update-*"));
        Assert.Contains(await setup.AuditAsync(), a => a.Action == "updates.install-failed" && !a.Success);
        await Assert.ThrowsAsync<InvalidOperationException>(() => setup.Installer.RequestRestartAsync("admin", null, CancellationToken.None));
        Assert.Empty(setup.Host.Stops);
    }

    [Fact]
    public async Task A_prepared_version_can_be_discarded_before_the_restart()
    {
        await using var setup = await CreateAsync();
        await setup.PrepareAndWaitAsync();
        var staged = setup.Journal.Read()!.StagedRoot;
        Assert.True(await setup.Installer.DiscardAsync("admin", null, CancellationToken.None));
        Assert.False(Directory.Exists(staged));
        Assert.Equal(InstallStates.Cancelled, setup.Journal.Read()!.State);
        Assert.Equal(InstallPhase.Idle, setup.Installer.Progress.Phase);
        Assert.Contains(await setup.AuditAsync(), a => a.Action == "updates.install-cancelled");
        Assert.False(await setup.Installer.DiscardAsync("admin", null, CancellationToken.None));
        Assert.Equal(1, setup.Env.Services.GetRequiredService<Core.Usage.FeatureUsageCounters>().Snapshot().GetValueOrDefault("feature:updates.install.discarded"));
    }

    [Fact]
    public async Task A_container_gets_the_image_commands_and_cannot_install_in_place()
    {
        await using var setup = await CreateAsync(deployment: DeploymentKind.Container);
        var status = await setup.Installer.GetStatusAsync(CancellationToken.None);
        Assert.Equal(InstallBlockers.Container, Assert.Single(status.Readiness.Blockers).Code);
        Assert.Contains(status.ManualCommands, c => c.Kind == UpgradeCommandKinds.Compose && c.Code.Contains("CONTEXTINDEX_VERSION=" + To, StringComparison.Ordinal));
        await Assert.ThrowsAsync<InvalidOperationException>(() => setup.Installer.PrepareAsync(new InstallRequest(To), "admin", null, CancellationToken.None));
        Assert.DoesNotContain(await setup.AuditAsync(), a => a.Action == "updates.install-started");
    }

    [Fact]
    public async Task Windows_hands_the_switch_to_the_helper_and_a_failed_helper_is_reported_by_the_old_version()
    {
        await using var setup = await CreateAsync(windows: true);
        await setup.PrepareAndWaitAsync();
        await setup.Installer.RequestRestartAsync("admin", "admin-id", CancellationToken.None);
        var helper = Assert.Single(setup.Runner.Started);
        Assert.Equal(WindowsUpdateHelper.ModeApply, helper.ArgumentList[helper.ArgumentList.IndexOf("-Mode") + 1]);
        Assert.Contains("-ExecutionPolicy", helper.ArgumentList);
        var journal = setup.Journal.Read()!;
        var marker = InstallMarker.Read(journal.StagedRoot)!;
        Assert.True(File.Exists(marker.WindowsHelper));

        // The process ends without touching the folders (they are locked while it runs).
        var exit = setup.Installer.CompleteAfterStop();
        Assert.Null(exit.Start);
        Assert.Equal(From, File.ReadAllText(Path.Combine(setup.Root, "VERSION")).Trim());

        // The helper could not switch (the service manager started the old version first): the old version reports why.
        var folder = Path.GetDirectoryName(marker.WindowsHelper)!;
        await File.WriteAllTextAsync(Path.Combine(folder, WindowsUpdateHelper.ResultName), "failed: Could not move 'C:\\x' to 'C:\\y': in use");
        await setup.Installer.BeforeDatabaseAsync(CancellationToken.None);
        var failed = setup.Journal.Read()!;
        Assert.Equal(InstallStates.Failed, failed.State);
        Assert.Contains("in use", failed.Error, StringComparison.Ordinal);
        await setup.Installer.ReportAsync();
        Assert.Contains(await setup.AuditAsync(), a => a.Action == "updates.install-failed" && a.Details!.Contains("in use", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_windows_helper_script_switches_and_rolls_back_the_folders()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() && File.Exists(WindowsUpdateHelper.PowerShellPath), "Runs the PowerShell helper on Windows.");
        var temp = FakeInstallation.TempDirectory();
        try
        {
            var root = FakeInstallation.Create(temp, From, windows: true);
            var staged = root + ".update-" + To;
            Directory.Move(FakeInstallation.Create(Path.Combine(temp, "new"), To, windows: true), staged);
            var folder = Path.Combine(temp, "helper");
            var parameters = new WindowsUpdateHelper.Parameters
            {
                Root = root, Staged = staged, Previous = root + ".previous-" + From, Failed = root + ".failed-" + To,
                Ready = Path.Combine(folder, WindowsUpdateHelper.ReadyName), Result = Path.Combine(folder, WindowsUpdateHelper.ResultName),
                Log = Path.Combine(folder, WindowsUpdateHelper.LogName),
            };
            var (script, parametersFile) = WindowsUpdateHelper.Write(folder, parameters, From);
            using var ended = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c exit 0") { CreateNoWindow = true, UseShellExecute = false })!;
            await ended.WaitForExitAsync();
            var runner = new UpdateProcessRunner();
            foreach (var (mode, expected, version) in new[] { (WindowsUpdateHelper.ModeApply, "swapped", To), (WindowsUpdateHelper.ModeRollback, "rolled-back", From) })
            {
                var start = WindowsUpdateHelper.StartInfo(script, parametersFile, mode, ended.Id);
                var (code, output) = await runner.RunAsync(start.FileName, start.ArgumentList.ToList(), TimeSpan.FromSeconds(60), CancellationToken.None);
                Assert.True(code == 0, output);
                Assert.Equal(expected, WindowsUpdateHelper.ReadResult(folder));
                Assert.Equal(version, File.ReadAllText(Path.Combine(root, "VERSION")).Trim());
            }
            Assert.Equal(To, File.ReadAllText(Path.Combine(parameters.Failed, "VERSION")).Trim());
        }
        finally
        {
            FakeInstallation.Delete(temp);
        }
    }

    [Fact]
    public async Task Only_the_first_start_of_an_installed_version_carries_a_confirmed_postgresql_backup()
    {
        await using var setup = await CreateAsync();
        Assert.False(setup.Installer.WebHostMigrationRequest().BackupConfirmed);
        await setup.PrepareAndWaitAsync();
        await setup.Installer.RequestRestartAsync("admin", null, CancellationToken.None);
        var staged = setup.Journal.Read()!.StagedRoot;
        InstallMarker.Write(staged, InstallMarker.Read(staged)! with { PostgresBackupConfirmed = true });
        setup.Installer.CompleteAfterStop();
        setup.RunAs(To);
        Assert.True(setup.Installer.WebHostMigrationRequest().BackupConfirmed);
        Assert.True(InAppUpdateBoot.PostgresBackupConfirmed(setup.Web, To, windows: false));
        Assert.False(InAppUpdateBoot.PostgresBackupConfirmed(setup.Web, From, windows: false));
        await setup.Installer.ConfirmStartedAsync();
        Assert.False(setup.Installer.WebHostMigrationRequest().BackupConfirmed);
    }
}
