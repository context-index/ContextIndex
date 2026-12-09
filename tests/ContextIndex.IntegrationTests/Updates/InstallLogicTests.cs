// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Updates;
using ContextIndex.Infrastructure.Updates.Install;

namespace ContextIndex.IntegrationTests.Updates;

/// <summary>A fake archive installation and release archives for the in-app installation tests (no real programs, no restarts).</summary>
internal static class FakeInstallation
{
    public static string Rid => ContextIndex.Core.Versioning.ProductInfo.RuntimeIdentifier;

    /// <summary>An installation folder <c>&lt;parent&gt;/contextindex-&lt;version&gt;-&lt;rid&gt;</c> with web/, cli/ and VERSION.</summary>
    public static string Create(string parent, string version, bool windows, string? appsettings = null)
    {
        var root = Path.Combine(parent, UpdateArchive.TopFolder(version, Rid));
        Directory.CreateDirectory(Path.Combine(root, "web"));
        Directory.CreateDirectory(Path.Combine(root, "cli"));
        File.WriteAllText(InstallationLayout.WebExecutable(root, windows), "web " + version);
        File.WriteAllText(InstallationLayout.CliExecutable(root, windows), "cli " + version);
        File.WriteAllText(Path.Combine(root, "web", "appsettings.json"), appsettings ?? "{ }");
        File.WriteAllText(Path.Combine(root, "VERSION"), version + "\n");
        return root;
    }

    /// <summary>The files of a release archive (path below the top folder → content).</summary>
    public static Dictionary<string, string> ReleaseFiles(string version, bool windows) => new()
    {
        [windows ? "web/ContextIndex.Web.exe" : "web/ContextIndex.Web"] = "web " + version,
        ["web/appsettings.json"] = "{ \"shipped\": true }",
        [windows ? "cli/contextindex.exe" : "cli/contextindex"] = "cli " + version,
        ["VERSION"] = version + "\n",
    };

    /// <summary>Writes a .zip or .tar.gz (by the file name) with the top folder of a release.</summary>
    public static void WriteArchive(string path, string topFolder, IReadOnlyDictionary<string, string> files)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (path.EndsWith(".zip", StringComparison.Ordinal))
        {
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            zip.CreateEntry(topFolder + "/");
            foreach (var (name, content) in files)
            {
                using var stream = zip.CreateEntry(topFolder + "/" + name).Open();
                stream.Write(Encoding.UTF8.GetBytes(content));
            }
            return;
        }
        using var file = File.Create(path);
        using var gzip = new GZipStream(file, CompressionLevel.Fastest);
        using var tar = new TarWriter(gzip, TarEntryFormat.Pax);
        tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, topFolder + "/"));
        foreach (var (name, content) in files)
        {
            var entry = new PaxTarEntry(TarEntryType.RegularFile, topFolder + "/" + name)
            {
                DataStream = new MemoryStream(Encoding.UTF8.GetBytes(content)),
                Mode = name.Contains("/contextindex", StringComparison.Ordinal) || name.EndsWith("ContextIndex.Web", StringComparison.Ordinal)
                    ? UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.SetUser
                    : UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherWrite,
            };
            tar.WriteEntry(entry);
        }
    }

    public static string TempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "ci-install-" + Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(path);
        return path;
    }

    public static void Delete(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
            // Best effort.
        }
    }
}

/// <summary>A process runner that runs nothing: the test start answers a version, started helpers report "ready" at once.</summary>
internal sealed class FakeProcessRunner : IUpdateProcessRunner
{
    public Func<string, IReadOnlyList<string>, (int ExitCode, string Output)> Respond { get; set; } = (_, _) => (0, "");
    public List<(string File, IReadOnlyList<string> Arguments)> Runs { get; } = [];
    public List<ProcessStartInfo> Started { get; } = [];

    public Task<(int ExitCode, string Output)> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        lock (Runs) Runs.Add((fileName, arguments));
        return Task.FromResult(Respond(fileName, arguments));
    }

    public int Start(ProcessStartInfo startInfo)
    {
        lock (Started) Started.Add(startInfo);
        var arguments = startInfo.ArgumentList;
        var index = arguments.IndexOf("-ParamsFile");
        if (index >= 0)
        {
            var parameters = JsonSerializer.Deserialize<WindowsUpdateHelper.Parameters>(File.ReadAllText(arguments[index + 1]), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            File.WriteAllText(parameters.Ready, arguments[arguments.IndexOf("-Mode") + 1]);
        }
        return 424242;
    }
}

/// <summary>
/// The pure parts of the in-app installation: readiness (blockers, remedies, warnings), the manual commands, the archive extraction's
/// defences, the folder recognition, the switch and its rollback, the first-start counting of a new version, and the journal format.
/// </summary>
public sealed class InstallLogicTests : IDisposable
{
    private readonly string temp = FakeInstallation.TempDirectory();

    public void Dispose() => FakeInstallation.Delete(temp);

    private InstallEnvironment Possible() => new()
    {
        Deployment = DeploymentKind.Direct, Layout = new InstallationLayout(Path.Combine(temp, "contextindex-1.0.0-linux-x64"), null), ParentWritable = true,
        Account = "contextindex", ServiceManager = UpdateServiceManager.Systemd, RestartConfigured = true, ServiceName = "contextindex.service",
        Provider = DatabaseProvider.Sqlite, AutomaticUpgrade = AutomaticUpgradeMode.Safe,
    };

    // ------------------------------------------------------------------------------------------------------------- readiness

    [Fact]
    public void An_archive_installation_with_a_writable_folder_and_a_restarting_service_can_install()
    {
        var readiness = InstallReadinessEvaluator.Evaluate(Possible());
        Assert.True(readiness.Possible);
        Assert.Equal(InstallStrategies.Swap, readiness.Strategy);
        Assert.Equal(RestartModes.ServiceManager, readiness.RestartMode);
        Assert.False(readiness.BackupConfirmationRequired);
        // The trade-off is named: the service account can change its own program folder.
        Assert.Contains(InstallWarnings.WritableProgramFolder, readiness.Warnings);
        Assert.Equal(RestartModes.Spawn, InstallReadinessEvaluator.Evaluate(Possible() with { ServiceManager = UpdateServiceManager.None }).RestartMode);
    }

    [Fact]
    public void A_container_is_never_updated_in_place()
    {
        var readiness = InstallReadinessEvaluator.Evaluate(Possible() with { Deployment = DeploymentKind.Container });
        var blocker = Assert.Single(readiness.Blockers);
        Assert.Equal(InstallBlockers.Container, blocker.Code);
        Assert.Contains("downgraded", blocker.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void An_installer_package_is_upgraded_by_its_package_manager_not_in_place()
    {
        var readiness = InstallReadinessEvaluator.Evaluate(Possible() with { Deployment = DeploymentKind.Package, PackageSource = PackageInstall.Deb });
        var blocker = Assert.Single(readiness.Blockers);
        Assert.Equal(InstallBlockers.Package, blocker.Code);
        Assert.Contains("(deb)", blocker.Detail, StringComparison.Ordinal);
        Assert.False(readiness.Possible);
    }

    [Theory]
    [InlineData("deb", "deb")]
    [InlineData(" RPM\n", "rpm")]
    [InlineData("msi\r\n", "msi")]
    [InlineData("pkg", "pkg")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("snap", null)]
    [InlineData("deb rpm", null)]
    [InlineData(null, null)]
    public void The_install_source_marker_names_only_a_known_package(string? text, string? expected) =>
        Assert.Equal(expected, PackageInstall.Parse(text));

    [Fact]
    public void The_install_source_marker_is_read_next_to_VERSION_only()
    {
        var root = FakeInstallation.Create(temp, "1.0.0", OperatingSystem.IsWindows());
        var web = Path.Combine(root, "web");
        Assert.Null(PackageInstall.Detect(web));
        File.WriteAllText(Path.Combine(root, PackageInstall.MarkerFile), "rpm\n");
        Assert.Equal(PackageInstall.Rpm, PackageInstall.Detect(web));
        Assert.Equal(PackageInstall.Rpm, PackageInstall.Detect(Path.Combine(root, "cli") + Path.DirectorySeparatorChar));
        File.WriteAllText(Path.Combine(root, PackageInstall.MarkerFile), "unknown");
        Assert.Null(PackageInstall.Detect(web));
        File.WriteAllText(Path.Combine(root, PackageInstall.MarkerFile), new string(' ', 100) + "deb");
        Assert.Null(PackageInstall.Detect(web));
        // A marker without VERSION next to it is not an installation.
        File.WriteAllText(Path.Combine(root, PackageInstall.MarkerFile), "deb");
        File.Delete(Path.Combine(root, InstallationLayout.VersionFile));
        Assert.Null(PackageInstall.Detect(web));
    }

    [Fact]
    public void A_folder_the_service_account_cannot_write_is_explained_with_the_commands_an_administrator_runs()
    {
        var parent = Path.GetDirectoryName(Possible().Layout!.Root)!;
        var readiness = InstallReadinessEvaluator.Evaluate(Possible() with { ParentWritable = false });
        var blocker = Assert.Single(readiness.Blockers);
        Assert.Equal(InstallBlockers.NotWritable, blocker.Code);
        Assert.Contains("contextindex", blocker.Detail, StringComparison.Ordinal);
        Assert.Contains("never asks for more rights", blocker.Detail, StringComparison.Ordinal);
        Assert.Contains($"sudo chown -R contextindex: {parent}", blocker.Remedy, StringComparison.Ordinal);
        Assert.Contains($"ReadWritePaths={parent}", blocker.Remedy, StringComparison.Ordinal);

        var windows = InstallReadinessEvaluator.Evaluate(Possible() with
        {
            ParentWritable = false, Windows = true, Account = @"NT AUTHORITY\LOCAL SERVICE", ServiceManager = UpdateServiceManager.WindowsService,
        });
        Assert.Contains(@"icacls """ + parent + @""" /grant ""NT AUTHORITY\LOCAL SERVICE:(OI)(CI)M""", windows.Blockers.Single().Remedy, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, InstallBlockers.RestartNotConfigured)]
    [InlineData(null, null)]
    public void A_service_that_would_not_restart_blocks_and_an_unreadable_setting_warns(bool? configured, string? blocker)
    {
        var readiness = InstallReadinessEvaluator.Evaluate(Possible() with { RestartConfigured = configured });
        Assert.Equal(blocker, readiness.Blockers.SingleOrDefault()?.Code);
        if (blocker is null) Assert.Contains(InstallWarnings.RestartUnverified, readiness.Warnings);
        else Assert.Contains("Restart=on-failure", readiness.Blockers.Single().Remedy, StringComparison.Ordinal);
    }

    [Fact]
    public void The_database_policy_decides_what_the_administrator_must_confirm()
    {
        Assert.True(InstallReadinessEvaluator.Evaluate(Possible() with { Provider = DatabaseProvider.PostgreSql }).BackupConfirmationRequired);
        var always = InstallReadinessEvaluator.Evaluate(Possible() with { Provider = DatabaseProvider.PostgreSql, AutomaticUpgrade = AutomaticUpgradeMode.Always });
        Assert.False(always.BackupConfirmationRequired);
        Assert.Contains(InstallWarnings.PostgresNoBackup, always.Warnings);
        Assert.Equal(InstallBlockers.ManualMigrations,
            InstallReadinessEvaluator.Evaluate(Possible() with { AutomaticUpgrade = AutomaticUpgradeMode.Never }).Blockers.Single().Code);
    }

    [Fact]
    public void Policy_development_builds_unknown_layouts_missing_helpers_and_disk_space_block()
    {
        Assert.Equal(InstallBlockers.DisabledByPolicy, InstallReadinessEvaluator.Evaluate(Possible() with { InAppInstallAllowed = false }).Blockers.Single().Code);
        Assert.Contains(InstallBlockers.DisabledByConfiguration,
            InstallReadinessEvaluator.Evaluate(Possible() with { AllowedByConfiguration = false }).Blockers.Select(b => b.Code));
        Assert.Contains(InstallBlockers.DevelopmentBuild, InstallReadinessEvaluator.Evaluate(Possible() with { DevelopmentBuild = true }).Blockers.Select(b => b.Code));
        Assert.Equal(InstallBlockers.UnknownLayout, InstallReadinessEvaluator.Evaluate(Possible() with { Layout = null }).Blockers.Single().Code);
        Assert.Contains(InstallBlockers.HelperUnavailable,
            InstallReadinessEvaluator.Evaluate(Possible() with { Windows = true, HelperAvailable = false }).Blockers.Select(b => b.Code));
        Assert.Contains(InstallBlockers.DiskSpace,
            InstallReadinessEvaluator.Evaluate(Possible() with { FreeBytes = 10, RequiredBytes = 1000 }).Blockers.Select(b => b.Code));
        Assert.Contains(InstallBlockers.NoRestartHost, InstallReadinessEvaluator.Evaluate(Possible() with { RestartHostAvailable = false }).Blockers.Select(b => b.Code));
    }

    // ------------------------------------------------------------------------------------------------------------- manual commands

    [Fact]
    public void Containers_get_the_image_commands_never_latest()
    {
        var commands = UpgradeCommands.For(DeploymentKind.Container, null, "1.0.0", "1.2.0", "linux-x64", "Acme/ContextIndex", "/data", windows: false, macOs: false);
        Assert.Equal([UpgradeCommandKinds.Compose, UpgradeCommandKinds.ComposePostgres, UpgradeCommandKinds.Docker], commands.Select(c => c.Kind));
        Assert.Contains("CONTEXTINDEX_VERSION=1.2.0", commands[0].Code, StringComparison.Ordinal);
        Assert.Contains("up -d", commands[0].Code, StringComparison.Ordinal);
        Assert.Contains("migrate --confirm-backup", commands[1].Code, StringComparison.Ordinal);
        Assert.Contains("docker pull ghcr.io/acme/contextindex:1.2.0", commands[2].Code, StringComparison.Ordinal);
        Assert.DoesNotContain(":latest", string.Concat(commands.Select(c => c.Code)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1.2.0", "1.2.0")]
    [InlineData("0.9.0-beta.1", "0.9.0~beta.1")]
    [InlineData("1.0.0-rc.2+abcdef1", "1.0.0~rc.2")]
    [InlineData("1.0.0-rc-2", "1.0.0~rc-2")]
    public void Linux_packages_sort_a_prerelease_before_its_release(string version, string expected) =>
        Assert.Equal(expected, PackageInstall.LinuxVersion(version));

    [Fact]
    public void Installer_packages_get_the_package_manager_commands()
    {
        UpgradeCommand Command(string source, string rid) =>
            UpgradeCommands.For(DeploymentKind.Package, null, "0.9.0-beta.1", "0.9.0-beta.2", rid, "acme/contextindex", "/data", windows: false, macOs: false, source).Single();

        var deb = Command(PackageInstall.Deb, "linux-x64");
        Assert.Equal(UpgradeCommandKinds.Deb, deb.Kind);
        Assert.Contains("sudo apt install ./contextindex_0.9.0~beta.2_amd64.deb", deb.Code, StringComparison.Ordinal);
        Assert.Contains("--data /data backup", deb.Code, StringComparison.Ordinal);
        Assert.Contains("_arm64.deb", Command(PackageInstall.Deb, "linux-arm64").Code, StringComparison.Ordinal);
        var rpm = Command(PackageInstall.Rpm, "linux-x64");
        Assert.Equal(UpgradeCommandKinds.Rpm, rpm.Kind);
        Assert.Contains("sudo dnf install ./contextindex-0.9.0~beta.2-1.x86_64.rpm", rpm.Code, StringComparison.Ordinal);
        Assert.Contains("-1.aarch64.rpm", Command(PackageInstall.Rpm, "linux-arm64").Code, StringComparison.Ordinal);
        var msi = Command(PackageInstall.Msi, "win-x64");
        Assert.Equal(UpgradeCommandKinds.Msi, msi.Kind);
        Assert.Equal("powershell", msi.Language);
        Assert.Contains("msiexec /i contextindex-0.9.0-beta.2-win-x64.msi", msi.Code, StringComparison.Ordinal);
        var pkg = Command(PackageInstall.Pkg, "osx-arm64");
        Assert.Equal(UpgradeCommandKinds.Pkg, pkg.Kind);
        Assert.Contains("sudo installer -pkg contextindex-0.9.0-beta.2-osx-arm64.pkg -target /", pkg.Code, StringComparison.Ordinal);
        // Never the archive switch: the package manager owns the files.
        Assert.DoesNotContain("tar -xzf", deb.Code + rpm.Code + pkg.Code, StringComparison.Ordinal);
        Assert.DoesNotContain("Expand-Archive", msi.Code, StringComparison.Ordinal);
    }

    [Fact]
    public void Archive_installations_get_the_commands_of_their_platform()
    {
        // The commands are made on the platform they are for (with its path rules).
        if (OperatingSystem.IsWindows())
        {
            var windows = UpgradeCommands.For(DeploymentKind.Direct, new InstallationLayout(@"C:\ContextIndex\contextindex-1.0.0-win-x64", null), "1.0.0", "1.2.0",
                "win-x64", "acme/contextindex", @"C:\ProgramData\ContextIndex", windows: true, macOs: false).Single();
            Assert.Equal(UpgradeCommandKinds.Windows, windows.Kind);
            Assert.Contains("Stop-Service ContextIndex", windows.Code, StringComparison.Ordinal);
            Assert.Contains("contextindex-1.2.0-win-x64.zip", windows.Code, StringComparison.Ordinal);
            Assert.Contains(@"Rename-Item ""C:\ContextIndex\contextindex-1.0.0-win-x64"" ""contextindex-1.0.0-win-x64.previous-1.0.0""", windows.Code, StringComparison.Ordinal);
            Assert.Contains(@"Rename-Item ""C:\ContextIndex\contextindex-1.2.0-win-x64"" ""contextindex-1.0.0-win-x64""", windows.Code, StringComparison.Ordinal);
            Assert.Contains(@"--data ""C:\ProgramData\ContextIndex"" backup", windows.Code, StringComparison.Ordinal);
            return;
        }
        var linux = UpgradeCommands.For(DeploymentKind.Direct, new InstallationLayout("/opt/contextindex/contextindex-1.0.0-linux-x64", "/opt/contextindex/current"),
            "1.0.0", "1.2.0", "linux-x64", "acme/contextindex", "/var/lib/contextindex", windows: false, macOs: false).Single();
        Assert.Equal(UpgradeCommandKinds.LinuxSystemd, linux.Kind);
        Assert.Contains("sudo ln -sfn /opt/contextindex/contextindex-1.2.0-linux-x64 /opt/contextindex/current", linux.Code, StringComparison.Ordinal);
        Assert.Contains("--data /var/lib/contextindex backup", linux.Code, StringComparison.Ordinal);
        var mac = UpgradeCommands.For(DeploymentKind.Direct, null, "1.0.0", "1.2.0", "osx-arm64", "acme/contextindex", "/Users/a/Library/Application Support/ContextIndex",
            windows: false, macOs: true).Single();
        Assert.Equal(UpgradeCommandKinds.MacOs, mac.Kind);
        Assert.Contains("launchctl load", mac.Code, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------------------------------------------- archives

    [Theory]
    [InlineData(".zip")]
    [InlineData(".tar.gz")]
    public async Task An_archive_is_extracted_without_its_top_folder(string extension)
    {
        var archive = Path.Combine(temp, "release" + extension);
        FakeInstallation.WriteArchive(archive, "contextindex-1.2.0-linux-x64", FakeInstallation.ReleaseFiles("1.2.0", windows: false));
        var target = Path.Combine(temp, "staged");
        await UpdateArchive.ExtractAsync(archive, target, "contextindex-1.2.0-linux-x64", CancellationToken.None);
        Assert.Equal("1.2.0", File.ReadAllText(Path.Combine(target, "VERSION")).Trim());
        Assert.Equal("cli 1.2.0", File.ReadAllText(Path.Combine(target, "cli", "contextindex")));
        Assert.False(Directory.Exists(target + ".partial"));
        if (extension == ".tar.gz" && !OperatingSystem.IsWindows())
        {
            var mode = File.GetUnixFileMode(Path.Combine(target, "cli", "contextindex"));
            Assert.True(mode.HasFlag(UnixFileMode.UserExecute));
            Assert.False(mode.HasFlag(UnixFileMode.SetUser));
            Assert.False(File.GetUnixFileMode(Path.Combine(target, "VERSION")).HasFlag(UnixFileMode.OtherWrite));
        }
    }

    [Theory]
    [InlineData("contextindex-1.2.0-linux-x64/../../escape.txt")]
    [InlineData("/etc/passwd")]
    [InlineData("other-folder/web/x.dll")]
    [InlineData("C:/Windows/x.dll")]
    [InlineData("contextindex-1.2.0-linux-x64\\..\\escape.txt")]
    public async Task Entries_outside_the_release_folder_are_refused_and_nothing_is_left(string entry)
    {
        var archive = Path.Combine(temp, "evil.zip");
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        {
            using (var stream = zip.CreateEntry("contextindex-1.2.0-linux-x64/VERSION").Open()) stream.Write("1.2.0"u8);
            using (var stream = zip.CreateEntry(entry).Open()) stream.Write("x"u8);
        }
        var target = Path.Combine(temp, "staged");
        await Assert.ThrowsAsync<InvalidDataException>(() => UpdateArchive.ExtractAsync(archive, target, "contextindex-1.2.0-linux-x64", CancellationToken.None));
        Assert.False(Directory.Exists(target));
        Assert.False(Directory.Exists(target + ".partial"));
        Assert.False(File.Exists(Path.Combine(temp, "escape.txt")));
    }

    [Fact]
    public async Task Links_in_a_tar_archive_are_refused()
    {
        var archive = Path.Combine(temp, "links.tar.gz");
        using (var file = File.Create(archive))
        using (var gzip = new GZipStream(file, CompressionLevel.Fastest))
        using (var tar = new TarWriter(gzip, TarEntryFormat.Pax))
        {
            tar.WriteEntry(new PaxTarEntry(TarEntryType.SymbolicLink, "contextindex-1.2.0-linux-x64/web/evil") { LinkName = "/etc" });
        }
        await Assert.ThrowsAsync<InvalidDataException>(() => UpdateArchive.ExtractAsync(archive, Path.Combine(temp, "staged"), "contextindex-1.2.0-linux-x64",
            CancellationToken.None));
    }

    // ------------------------------------------------------------------------------------------------------------- layout

    [Fact]
    public void Only_the_web_folder_of_an_extracted_archive_is_recognised()
    {
        var root = FakeInstallation.Create(temp, "1.0.0", windows: true);
        var layout = InstallationLayout.Detect(Path.Combine(root, "web") + Path.DirectorySeparatorChar, windows: true);
        Assert.NotNull(layout);
        Assert.Equal(root, layout.Root);
        Assert.Equal(InstallStrategies.Swap, layout.Strategy);
        Assert.Equal(Path.Combine(temp, Path.GetFileName(root) + ".update-1.2.0"), layout.StagedRootFor("1.2.0", "win-x64"));
        Assert.Equal(Path.Combine(temp, Path.GetFileName(root) + ".previous-1.0.0"), layout.PreviousRootFor("1.0.0"));

        Assert.Null(InstallationLayout.Detect(Path.Combine(root, "cli"), windows: true));
        File.Delete(Path.Combine(root, "VERSION"));
        Assert.Null(InstallationLayout.Detect(Path.Combine(root, "web"), windows: true));
    }

    [Fact]
    public void A_current_link_selects_the_link_strategy()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The link strategy is used on Linux and macOS.");
        var root = FakeInstallation.Create(temp, "1.0.0", windows: false);
        var link = Path.Combine(temp, "current");
        Directory.CreateSymbolicLink(link, root);
        foreach (var start in new[] { Path.Combine(link, "web"), Path.Combine(root, "web") })
        {
            var layout = InstallationLayout.Detect(start, windows: false)!;
            Assert.Equal(root, layout.Root);
            Assert.Equal(link, layout.LinkPath);
            Assert.Equal(InstallStrategies.Link, layout.Strategy);
            Assert.Equal(Path.Combine(temp, "contextindex-1.2.0-linux-x64"), layout.StagedRootFor("1.2.0", "linux-x64"));
        }
        var staged = FakeInstallation.Create(temp, "1.2.0", windows: false);
        InstallationSwitch.Apply(InstallStrategies.Link, root, staged, root, link);
        Assert.Equal("1.2.0", File.ReadAllText(Path.Combine(link, "VERSION")).Trim());
        InstallationSwitch.Rollback(InstallStrategies.Link, staged, root, "", link);
        Assert.Equal("1.0.0", File.ReadAllText(Path.Combine(link, "VERSION")).Trim());
    }

    // ------------------------------------------------------------------------------------------------------------- switch

    [Fact]
    public void The_swap_keeps_the_folder_name_and_the_rollback_puts_the_previous_version_back()
    {
        var root = FakeInstallation.Create(temp, "1.0.0", windows: false);
        var staged = Path.Combine(temp, "staged");
        Directory.Move(FakeInstallation.Create(Path.Combine(temp, "new"), "1.2.0", windows: false), staged);
        var previous = root + ".previous-1.0.0";
        InstallationSwitch.Apply(InstallStrategies.Swap, root, staged, previous, null);
        Assert.Equal("1.2.0", File.ReadAllText(Path.Combine(root, "VERSION")).Trim());
        Assert.Equal("1.0.0", File.ReadAllText(Path.Combine(previous, "VERSION")).Trim());
        Assert.False(Directory.Exists(staged));

        var failed = InstallationLayout.FailedRootFor(root, "1.2.0");
        InstallationSwitch.Rollback(InstallStrategies.Swap, root, previous, failed, null);
        Assert.Equal("1.0.0", File.ReadAllText(Path.Combine(root, "VERSION")).Trim());
        Assert.Equal("1.2.0", File.ReadAllText(Path.Combine(failed, "VERSION")).Trim());
        Assert.False(Directory.Exists(previous));
    }

    [Fact]
    public void A_missing_prepared_version_changes_nothing()
    {
        var root = FakeInstallation.Create(temp, "1.0.0", windows: false);
        Assert.Throws<IOException>(() => InstallationSwitch.Apply(InstallStrategies.Swap, root, Path.Combine(temp, "missing"), root + ".previous", null));
        Assert.Equal("1.0.0", File.ReadAllText(Path.Combine(root, "VERSION")).Trim());
        Assert.Throws<IOException>(() => InstallationSwitch.Rollback(InstallStrategies.Swap, root, Path.Combine(temp, "missing"), root + ".failed", null));
        Assert.True(Directory.Exists(root));
    }

    [Fact]
    public void Windows_command_lines_are_quoted_like_CommandLineToArgvW()
    {
        // A trailing backslash is doubled only inside quotes (before the closing quote).
        Assert.Equal(@"--urls http://localhost:5000 ""C:\Program Files\x"" ""say \""hi\"""" trailing\ ""with space\\"" """"",
            InstallationSwitch.WindowsCommandLine(["--urls", "http://localhost:5000", @"C:\Program Files\x", "say \"hi\"", @"trailing\", @"with space\", ""]));
    }

    // ------------------------------------------------------------------------------------------------------------- service manager queries

    [Fact]
    public void Service_manager_answers_are_read_conservatively()
    {
        Assert.Equal("contextindex.service", InstallEnvironmentProbe.SystemdUnit("0::/system.slice/contextindex.service\n"));
        Assert.Null(InstallEnvironmentProbe.SystemdUnit("0::/user.slice/user-1000.slice/session-2.scope\n"));
        Assert.True(InstallEnvironmentProbe.SystemdRestarts("on-failure\n"));
        Assert.True(InstallEnvironmentProbe.SystemdRestarts("always"));
        Assert.False(InstallEnvironmentProbe.SystemdRestarts("no"));
        Assert.False(InstallEnvironmentProbe.SystemdRestarts("on-abnormal"));
        Assert.Null(InstallEnvironmentProbe.SystemdRestarts("something-new"));
        const string failure = "FAILURE_ACTIONS: RESTART -- Delay = 5000 milliseconds.";
        Assert.True(InstallEnvironmentProbe.WindowsRestarts(failure, "FAILURE_ACTIONS_ON_NONCRASH_FAILURES: TRUE"));
        Assert.False(InstallEnvironmentProbe.WindowsRestarts(failure, "FAILURE_ACTIONS_ON_NONCRASH_FAILURES: FALSE"));
        Assert.False(InstallEnvironmentProbe.WindowsRestarts("RESET_PERIOD (in seconds)    : 0", null));
        Assert.Null(InstallEnvironmentProbe.WindowsRestarts(failure, null));
    }

    // ------------------------------------------------------------------------------------------------------------- first start of a new version

    private (string Root, string Previous, string Journal) Swapped(InstallMarker? overrides = null, int attempts = 0)
    {
        var root = FakeInstallation.Create(temp, "1.0.0", windows: false);
        var previous = root + ".previous-1.0.0";
        Directory.Move(root, previous);
        Directory.Move(FakeInstallation.Create(Path.Combine(temp, "new"), "1.2.0", windows: false), root);
        var journal = Path.Combine(temp, "install.json");
        new InstallJournalStore(temp).Write(new InstallJournal
        {
            State = InstallStates.Swapped, FromVersion = "1.0.0", ToVersion = "1.2.0", InstallRoot = root, PreviousRoot = previous, RequestedBy = "admin",
        });
        InstallMarker.Write(root, (overrides ?? new InstallMarker()) with
        {
            Id = "x", FromVersion = "1.0.0", ToVersion = "1.2.0", JournalPath = journal, InstallRoot = root, PreviousRoot = previous, Attempts = attempts,
        });
        return (root, previous, journal);
    }

    [Fact]
    public void A_new_version_that_never_becomes_ready_is_rolled_back_after_the_last_attempt()
    {
        var (root, previous, journal) = Swapped();
        var runner = new FakeProcessRunner();
        var web = Path.Combine(root, "web");
        for (var start = 1; start <= InstallMarker.DefaultMaxAttempts; start++)
        {
            Assert.Null(InAppUpdateBoot.OnProcessStart(web, "1.2.0", UpdateServiceManager.Systemd, runner, windows: false));
            Assert.Equal(start, InstallMarker.Read(root)!.Attempts);
        }
        Assert.Equal(75, InAppUpdateBoot.OnProcessStart(web, "1.2.0", UpdateServiceManager.Systemd, runner, windows: false));
        Assert.Equal("1.0.0", File.ReadAllText(Path.Combine(root, "VERSION")).Trim());
        Assert.False(Directory.Exists(previous));
        Assert.True(Directory.Exists(root + ".failed-1.2.0"));
        var state = new InstallJournalStore(temp).Read()!;
        Assert.Equal(InstallStates.RolledBack, state.State);
        Assert.Contains("did not become ready in 3 starts", state.Error, StringComparison.Ordinal);
        // The previous version (no marker of its own) starts normally.
        Assert.Null(InAppUpdateBoot.OnProcessStart(web, "1.0.0", UpdateServiceManager.Systemd, runner, windows: false));
        Assert.Equal(Path.Combine(temp, InstallJournalStore.FileName), journal);
    }

    [Fact]
    public void A_start_failure_rolls_back_at_once_and_other_versions_are_not_affected()
    {
        var (root, _, _) = Swapped();
        var runner = new FakeProcessRunner();
        var web = Path.Combine(root, "web");
        Assert.Null(InAppUpdateBoot.OnStartFailed(web, "1.1.0", new InvalidOperationException("x"), UpdateServiceManager.Systemd, runner, windows: false));
        Assert.Equal("1.2.0", File.ReadAllText(Path.Combine(root, "VERSION")).Trim());
        Assert.Equal(75, InAppUpdateBoot.OnStartFailed(web, "1.2.0", new InvalidOperationException("The port is in use."), UpdateServiceManager.Systemd, runner,
            windows: false));
        Assert.Equal("1.0.0", File.ReadAllText(Path.Combine(root, "VERSION")).Trim());
        Assert.Contains("The port is in use.", new InstallJournalStore(temp).Read()!.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_postgresql_database_upgraded_without_a_backup_is_never_rolled_back_automatically()
    {
        var (root, previous, _) = Swapped(new InstallMarker { DatabaseUpgraded = true, DatabaseBackup = null });
        Assert.Null(InAppUpdateBoot.OnStartFailed(Path.Combine(root, "web"), "1.2.0", new InvalidOperationException("boom"), UpdateServiceManager.Systemd,
            new FakeProcessRunner(), windows: false));
        Assert.Equal("1.2.0", File.ReadAllText(Path.Combine(root, "VERSION")).Trim());
        Assert.True(Directory.Exists(previous));
        var state = new InstallJournalStore(temp).Read()!;
        Assert.Equal(InstallStates.Failed, state.State);
        Assert.Contains("pg_dump", state.Error, StringComparison.Ordinal);
        // It is not retried as a rollback on every start either.
        Assert.Null(InAppUpdateBoot.OnProcessStart(Path.Combine(root, "web"), "1.2.0", UpdateServiceManager.Systemd, new FakeProcessRunner(), windows: false));
    }

    [Fact]
    public void Windows_rolls_back_through_the_helper_after_the_process_ended()
    {
        var helper = Path.Combine(temp, "helper");
        var parameters = new WindowsUpdateHelper.Parameters { Ready = Path.Combine(helper, "ready"), Result = Path.Combine(helper, "result"), Log = Path.Combine(helper, "log") };
        var (script, parametersFile) = WindowsUpdateHelper.Write(helper, parameters, "1.0.0");
        var (root, _, _) = Swapped(new InstallMarker { WindowsHelper = script, WindowsHelperParameters = parametersFile });
        var runner = new FakeProcessRunner();
        Assert.Equal(0, InAppUpdateBoot.OnStartFailed(Path.Combine(root, "web"), "1.2.0", new InvalidOperationException("boom"), UpdateServiceManager.None, runner,
            windows: true));
        var started = Assert.Single(runner.Started);
        Assert.EndsWith("powershell.exe", started.FileName, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(WindowsUpdateHelper.ModeRollback, started.ArgumentList[started.ArgumentList.IndexOf("-Mode") + 1]);
        Assert.Equal(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), started.ArgumentList[started.ArgumentList.IndexOf("-WaitPid") + 1]);
        Assert.Equal(InstallStates.RolledBack, new InstallJournalStore(temp).Read()!.State);
    }

    // ------------------------------------------------------------------------------------------------------------- journal and configuration

    [Fact]
    public void A_patch_from_another_version_keeps_the_fields_it_does_not_know()
    {
        var path = Path.Combine(temp, "install.json");
        File.WriteAllText(path, """{ "formatVersion": 1, "state": "swapped", "toVersion": "1.2.0", "fromVersion": "1.0.0", "futureField": { "a": 1 } }""");
        Assert.True(InstallJournalStore.Patch(path, new Dictionary<string, JsonNode?> { ["state"] = "rolled-back", ["error"] = "x" }));
        var node = JsonNode.Parse(File.ReadAllText(path))!;
        Assert.Equal("rolled-back", node["state"]!.GetValue<string>());
        Assert.Equal(1, node["futureField"]!["a"]!.GetValue<int>());
        Assert.Equal(InstallStates.RolledBack, new InstallJournalStore(temp).Read()!.State);
        Assert.False(InstallJournalStore.Patch(Path.Combine(temp, "missing.json"), new Dictionary<string, JsonNode?>()));
    }

    [Fact]
    public void Local_configuration_next_to_the_program_is_carried_over()
    {
        var root = FakeInstallation.Create(temp, "1.0.0", windows: false, appsettings: "{ \"Kestrel\": { \"Endpoints\": {} } }");
        File.WriteAllText(Path.Combine(root, "web", "appsettings.Production.json"), "{ \"local\": true }");
        var staged = FakeInstallation.Create(Path.Combine(temp, "new"), "1.2.0", windows: false, appsettings: "{ \"shipped\": true }");
        var carried = InAppUpdateService.CarryOverConfiguration(root, staged);
        Assert.Equal(["web/appsettings.Production.json", "web/appsettings.json"], carried.Order(StringComparer.Ordinal));
        Assert.Contains("Kestrel", File.ReadAllText(Path.Combine(staged, "web", "appsettings.json")), StringComparison.Ordinal);
        Assert.Contains("shipped", File.ReadAllText(Path.Combine(staged, "web", "appsettings.json.release")), StringComparison.Ordinal);
        Assert.Equal("{ \"local\": true }", File.ReadAllText(Path.Combine(staged, "web", "appsettings.Production.json")));
        // Unchanged files are not reported.
        var same = FakeInstallation.Create(Path.Combine(temp, "same"), "1.2.0", windows: false, appsettings: "{ \"Kestrel\": { \"Endpoints\": {} } }");
        Assert.Equal(["web/appsettings.Production.json"], InAppUpdateService.CarryOverConfiguration(root, same));
    }
}
