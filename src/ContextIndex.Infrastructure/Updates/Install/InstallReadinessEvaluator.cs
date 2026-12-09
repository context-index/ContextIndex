// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;

namespace ContextIndex.Infrastructure.Updates.Install;

/// <summary>The facts that decide whether an in-app installation is possible (gathered by <see cref="IInstallEnvironmentProbe"/>).</summary>
public sealed record InstallEnvironment
{
    public bool AllowedByConfiguration { get; init; } = true;
    public bool InAppInstallAllowed { get; init; } = true;
    public DeploymentKind Deployment { get; init; }
    /// <summary>The installer package (<see cref="PackageInstall"/>) when <see cref="Deployment"/> is Package.</summary>
    public string? PackageSource { get; init; }
    public bool DevelopmentBuild { get; init; }
    public InstallationLayout? Layout { get; init; }
    public bool Windows { get; init; }
    public bool MacOs { get; init; }
    /// <summary>The installation's parent folder accepts new folders and renames (probed), null when unknown.</summary>
    public bool? ParentWritable { get; init; }
    public string Account { get; init; } = "";
    public UpdateServiceManager ServiceManager { get; init; }
    /// <summary>The service manager restarts the process after exit code 75 (read best effort), null when unknown.</summary>
    public bool? RestartConfigured { get; init; }
    /// <summary>The Windows service name or the systemd unit, when known.</summary>
    public string? ServiceName { get; init; }
    /// <summary>Windows: Windows PowerShell (the helper that replaces the files after the server process ended) is present.</summary>
    public bool HelperAvailable { get; init; } = true;
    public DatabaseProvider Provider { get; init; }
    public AutomaticUpgradeMode AutomaticUpgrade { get; init; } = AutomaticUpgradeMode.Safe;
    public long? FreeBytes { get; init; }
    public long? RequiredBytes { get; init; }
    /// <summary>A host that can stop and restart itself is present (the web host; never the CLI).</summary>
    public bool RestartHostAvailable { get; init; } = true;
}

/// <summary>Pure evaluation of <see cref="InstallEnvironment"/> (unit-tested): blockers with remedies, warnings, strategy and restart mode.</summary>
public static class InstallReadinessEvaluator
{
    public static InstallReadiness Evaluate(InstallEnvironment env)
    {
        var blockers = new List<InstallBlocker>();
        var warnings = new List<string>();
        if (!env.AllowedByConfiguration) blockers.Add(new(InstallBlockers.DisabledByConfiguration, ServiceMessages.UpdateBlockDisabledByConfiguration));
        if (!env.InAppInstallAllowed) blockers.Add(new(InstallBlockers.DisabledByPolicy, ServiceMessages.UpdateBlockDisabledByPolicy));
        if (env.Deployment == DeploymentKind.Container)
        {
            blockers.Add(new(InstallBlockers.Container, ServiceMessages.UpdateBlockContainer));
            return Result(env, blockers, warnings);
        }
        if (env.Deployment == DeploymentKind.Package)
        {
            blockers.Add(new(InstallBlockers.Package, ServiceMessages.Format(ServiceMessages.UpdateBlockPackage, env.PackageSource ?? "?")));
            return Result(env, blockers, warnings);
        }
        if (env.DevelopmentBuild) blockers.Add(new(InstallBlockers.DevelopmentBuild, ServiceMessages.UpdateBlockDevelopmentBuild));
        if (env.Layout is null)
        {
            blockers.Add(new(InstallBlockers.UnknownLayout, ServiceMessages.UpdateBlockUnknownLayout));
            return Result(env, blockers, warnings);
        }
        if (!env.RestartHostAvailable) blockers.Add(new(InstallBlockers.NoRestartHost, ServiceMessages.UpdateBlockNoRestartHost));
        var parent = env.Layout.Parent;
        if (env.ParentWritable == false)
            blockers.Add(new(InstallBlockers.NotWritable, ServiceMessages.Format(ServiceMessages.UpdateBlockNotWritable, env.Account, parent), WritableRemedy(env, parent)));
        else if (env.ParentWritable == true && env.ServiceManager != UpdateServiceManager.None)
            warnings.Add(InstallWarnings.WritableProgramFolder);
        if (env.ServiceManager != UpdateServiceManager.None)
        {
            if (env.RestartConfigured == false)
                blockers.Add(new(InstallBlockers.RestartNotConfigured,
                    ServiceMessages.Format(ServiceMessages.UpdateBlockRestartNotConfigured, env.ServiceName ?? "ContextIndex"), RestartRemedy(env)));
            else if (env.RestartConfigured is null)
                warnings.Add(InstallWarnings.RestartUnverified);
        }
        if (env.Windows && !env.HelperAvailable) blockers.Add(new(InstallBlockers.HelperUnavailable, ServiceMessages.UpdateBlockHelperUnavailable));
        if (env.AutomaticUpgrade == AutomaticUpgradeMode.Never) blockers.Add(new(InstallBlockers.ManualMigrations, ServiceMessages.UpdateBlockManualMigrations));
        if (env.FreeBytes is { } free && env.RequiredBytes is { } required && free < required)
            blockers.Add(new(InstallBlockers.DiskSpace,
                ServiceMessages.Format(ServiceMessages.UpdateBlockDiskSpace, parent, required / (1024 * 1024), free / (1024 * 1024))));
        if (env.Provider == DatabaseProvider.PostgreSql && env.AutomaticUpgrade == AutomaticUpgradeMode.Always) warnings.Add(InstallWarnings.PostgresNoBackup);
        return Result(env, blockers, warnings);
    }

    private static InstallReadiness Result(InstallEnvironment env, List<InstallBlocker> blockers, List<string> warnings) => new()
    {
        Blockers = blockers, Warnings = warnings,
        BackupConfirmationRequired = env.Provider == DatabaseProvider.PostgreSql && env.AutomaticUpgrade == AutomaticUpgradeMode.Safe,
        Strategy = env.Layout?.Strategy,
        RestartMode = env.ServiceManager == UpdateServiceManager.None ? RestartModes.Spawn : RestartModes.ServiceManager,
        ServiceManager = env.ServiceManager, InstallRoot = env.Layout?.Root, Account = env.Account,
    };

    private static string WritableRemedy(InstallEnvironment env, string parent)
    {
        if (env.Windows)
            return $"""
                    # In an elevated PowerShell (gives the service account modify rights on the program folder):
                    icacls "{parent}" /grant "{env.Account}:(OI)(CI)M"
                    """;
        if (env.ServiceManager == UpdateServiceManager.Systemd)
            return $"""
                    # The account must own the program folder, and the unit must allow writes to it (ProtectSystem=strict keeps /opt read-only):
                    sudo chown -R {env.Account}: {parent}
                    sudo systemctl edit {env.ServiceName ?? "contextindex.service"}
                    #   [Service]
                    #   ReadWritePaths={parent}
                    sudo systemctl restart {env.ServiceName ?? "contextindex.service"}
                    """;
        return $"sudo chown -R {env.Account} {parent}";
    }

    private static string? RestartRemedy(InstallEnvironment env) => env.ServiceManager switch
    {
        UpdateServiceManager.WindowsService => $"""
                                                 # In an elevated prompt (contextindex service install configures the same):
                                                 sc.exe failure {env.ServiceName ?? "ContextIndex"} reset= 86400 actions= restart/5000/restart/30000/restart/60000
                                                 sc.exe failureflag {env.ServiceName ?? "ContextIndex"} 1
                                                 """,
        UpdateServiceManager.Systemd => $"""
                                         sudo systemctl edit {env.ServiceName ?? "contextindex.service"}
                                         #   [Service]
                                         #   Restart=on-failure
                                         sudo systemctl daemon-reload
                                         """,
        _ => null,
    };
}

/// <summary>The commands of a manual upgrade (containers; archive installations when the in-app installation is not possible or failed).</summary>
public static class UpgradeCommands
{
    /// <summary>The image of the release repository on GitHub Container Registry (<c>ghcr.io/&lt;owner&gt;/&lt;name&gt;</c>, lower case).</summary>
    public static string Image(string? repository) =>
        string.IsNullOrWhiteSpace(repository) || !repository.Contains('/') ? "ghcr.io/<owner>/contextindex" : "ghcr.io/" + repository.Trim().ToLowerInvariant();

    public static IReadOnlyList<UpgradeCommand> For(DeploymentKind deployment, InstallationLayout? layout, string installedVersion, string version,
        string runtimeIdentifier, string? repository, string dataDirectory, bool windows, bool macOs, string? packageSource = null)
    {
        if (deployment == DeploymentKind.Container) return Container(version, repository);
        if (deployment == DeploymentKind.Package && packageSource is not null) return [Package(packageSource, layout, version, runtimeIdentifier, dataDirectory)];
        var archive = UpdateDownloadService.ArchiveName(version, runtimeIdentifier);
        var folder = UpdateArchive.TopFolder(version, runtimeIdentifier);
        if (windows)
        {
            // The same switch as the in-app installation: the folder keeps its name, so the service's binPath stays valid.
            var root = layout?.Root ?? @"C:\ContextIndex\contextindex";
            var parent = Path.GetDirectoryName(root) ?? root;
            var name = Path.GetFileName(root);
            return
            [
                new(UpgradeCommandKinds.Windows, "powershell", $"""
                    # In an elevated PowerShell, in the folder with the downloaded archive:
                    & "{InstallationLayout.CliExecutable(root, true)}" --data "{dataDirectory}" backup
                    Stop-Service ContextIndex
                    Rename-Item "{root}" "{name}.previous-{installedVersion}"
                    Expand-Archive {archive} -DestinationPath "{parent}"
                    Rename-Item "{parent}\{folder}" "{name}"
                    Start-Service ContextIndex
                    """),
            ];
        }
        var top = layout?.LinkPath is { } link ? Path.GetDirectoryName(link) ?? "/opt/contextindex" : layout?.Parent ?? "/opt/contextindex";
        if (macOs)
            return
            [
                new(UpgradeCommandKinds.MacOs, "bash", $"""
                    tar -xzf {archive} -C {top}
                    launchctl unload ~/Library/LaunchAgents/local.contextindex.plist
                    {top}/current/cli/contextindex --data "{dataDirectory}" backup
                    ln -sfn {top}/{folder} {top}/current
                    launchctl load ~/Library/LaunchAgents/local.contextindex.plist
                    """),
            ];
        return
        [
            new(UpgradeCommandKinds.LinuxSystemd, "bash", $"""
                sudo tar -xzf {archive} -C {top}
                sudo systemctl stop contextindex
                sudo -u contextindex {top}/current/cli/contextindex --data {dataDirectory} backup
                sudo ln -sfn {top}/{folder} {top}/current
                sudo systemctl start contextindex
                sudo journalctl -u contextindex -f
                """),
        ];
    }

    /// <summary>The package file of a release (named by the installer builds) and the package manager's upgrade, after a backup.</summary>
    private static UpgradeCommand Package(string source, InstallationLayout? layout, string version, string runtimeIdentifier, string dataDirectory)
    {
        var arm = runtimeIdentifier.EndsWith("arm64", StringComparison.Ordinal);
        var cli = layout is null ? "contextindex" : InstallationLayout.CliExecutable(layout.Root, source == PackageInstall.Msi);
        return source switch
        {
            PackageInstall.Msi => new(UpgradeCommandKinds.Msi, "powershell", $"""
                # Download contextindex-{version}-{runtimeIdentifier}.msi from the release page (or open it), then in an elevated PowerShell:
                & "{cli}" --data "{dataDirectory}" backup
                msiexec /i contextindex-{version}-{runtimeIdentifier}.msi
                """),
            PackageInstall.Pkg => new(UpgradeCommandKinds.Pkg, "bash", $"""
                # Download contextindex-{version}-{runtimeIdentifier}.pkg from the release page (or open it in the Finder), then:
                "{cli}" --data "{dataDirectory}" backup
                sudo installer -pkg contextindex-{version}-{runtimeIdentifier}.pkg -target /
                """),
            PackageInstall.Rpm => new(UpgradeCommandKinds.Rpm, "bash", $"""
                # Download the package from the release page, then:
                sudo -u contextindex {cli} --data {dataDirectory} backup
                sudo dnf install ./contextindex-{PackageInstall.LinuxVersion(version)}-1.{(arm ? "aarch64" : "x86_64")}.rpm
                """),
            _ => new(UpgradeCommandKinds.Deb, "bash", $"""
                # Download the package from the release page, then:
                sudo -u contextindex {cli} --data {dataDirectory} backup
                sudo apt install ./contextindex_{PackageInstall.LinuxVersion(version)}_{(arm ? "arm64" : "amd64")}.deb
                """),
        };
    }

    private static IReadOnlyList<UpgradeCommand> Container(string version, string? repository)
    {
        var image = Image(repository);
        return
        [
            new(UpgradeCommandKinds.Compose, "bash", $"""
                # .env: CONTEXTINDEX_VERSION={version}   (an explicit version, never "latest")
                docker compose -f compose.release.yaml exec contextindex contextindex backup
                docker compose -f compose.release.yaml pull
                docker compose -f compose.release.yaml up -d
                docker compose -f compose.release.yaml logs contextindex
                """),
            new(UpgradeCommandKinds.ComposePostgres, "bash", $"""
                F="-f compose.release.yaml -f compose.release.postgres.yaml"
                docker compose $F stop contextindex
                docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex-pre-upgrade.dump   # and every ci_* database
                # .env: CONTEXTINDEX_VERSION={version}
                docker compose $F pull
                docker compose $F run --rm --entrypoint contextindex contextindex migrate --confirm-backup
                docker compose $F up -d
                """),
            new(UpgradeCommandKinds.Docker, "bash", $"""
                docker pull {image}:{version}
                docker exec contextindex contextindex backup
                docker stop contextindex && docker rm contextindex      # the volumes are kept
                # Start it again with the SAME options as before (ports, volumes, environment), only the tag changes:
                docker run -d --name contextindex --restart unless-stopped -p 127.0.0.1:5184:8080 \
                  -v contextindex-data:/data -v contextindex-models:/data/models --read-only --tmpfs /tmp {image}:{version}
                docker logs -f contextindex
                """),
        ];
    }
}
