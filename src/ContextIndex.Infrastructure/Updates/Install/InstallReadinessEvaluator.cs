using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;

namespace ContextIndex.Infrastructure.Updates.Install;

/// <summary>The facts that decide whether an in-app installation is possible (gathered by <see cref="IInstallEnvironmentProbe"/>).</summary>
public sealed record InstallEnvironment
{
    public bool AllowedByConfiguration { get; init; } = true;
    public bool InAppInstallAllowed { get; init; } = true;
    public DeploymentKind Deployment { get; init; }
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
        if (!env.AllowedByConfiguration)
            blockers.Add(new(InstallBlockers.DisabledByConfiguration, "ContextIndex:Updates:Allowed is false: update checks, downloads and installations are off."));
        if (!env.InAppInstallAllowed)
            blockers.Add(new(InstallBlockers.DisabledByPolicy, "ContextIndex:Updates:InAppInstall is false: updates are installed by the operator (managed installation)."));
        if (env.Deployment == DeploymentKind.Container)
        {
            blockers.Add(new(InstallBlockers.Container,
                "This instance runs from a container image. A container cannot replace its own image, and changed program files would be lost (and the " +
                "application silently downgraded) the next time the container is recreated. Pull the new image tag and recreate the container."));
            return Result(env, blockers, warnings);
        }
        if (env.DevelopmentBuild)
            blockers.Add(new(InstallBlockers.DevelopmentBuild, "This is a development build (built from source); it is not installed from a release archive."));
        if (env.Layout is null)
        {
            blockers.Add(new(InstallBlockers.UnknownLayout,
                "The program does not run from an extracted release archive (a folder with web/, cli/ and VERSION), for example dotnet run, a .NET tool " +
                "or a custom layout. Install the new version by hand."));
            return Result(env, blockers, warnings);
        }
        if (!env.RestartHostAvailable)
            blockers.Add(new(InstallBlockers.NoRestartHost, "Only the web host installs updates (it stops and restarts itself)."));
        var parent = env.Layout.Parent;
        if (env.ParentWritable == false)
            blockers.Add(new(InstallBlockers.NotWritable,
                $"The account '{env.Account}' cannot create or rename folders in '{parent}', so the new version cannot be put next to the running one. " +
                "ContextIndex never asks for more rights by itself; grant them, or upgrade by hand.", WritableRemedy(env, parent)));
        else if (env.ParentWritable == true && env.ServiceManager != UpdateServiceManager.None)
            warnings.Add(InstallWarnings.WritableProgramFolder);
        if (env.ServiceManager != UpdateServiceManager.None)
        {
            if (env.RestartConfigured == false)
                blockers.Add(new(InstallBlockers.RestartNotConfigured,
                    $"The service {env.ServiceName ?? "ContextIndex"} is not restarted by its service manager when the process ends with exit code 75, so it would " +
                    "stay stopped after the update.", RestartRemedy(env)));
            else if (env.RestartConfigured is null)
                warnings.Add(InstallWarnings.RestartUnverified);
        }
        if (env.Windows && !env.HelperAvailable)
            blockers.Add(new(InstallBlockers.HelperUnavailable,
                "Windows PowerShell (powershell.exe) was not found. On Windows the files of a running program cannot be replaced; a PowerShell helper " +
                "replaces them after the server process ended."));
        if (env.AutomaticUpgrade == AutomaticUpgradeMode.Never)
            blockers.Add(new(InstallBlockers.ManualMigrations,
                "ContextIndex:Database:Migrations:AutomaticUpgrade is Never: database upgrades are run by the operator (contextindex migrate), so the new " +
                "version could refuse to start. Upgrade by hand."));
        if (env.FreeBytes is { } free && env.RequiredBytes is { } required && free < required)
            blockers.Add(new(InstallBlockers.DiskSpace,
                $"Not enough free disk space next to the installation ({parent}): {required / (1024 * 1024)} MB needed, {free / (1024 * 1024)} MB available."));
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
        string runtimeIdentifier, string? repository, string dataDirectory, bool windows, bool macOs)
    {
        if (deployment == DeploymentKind.Container) return Container(version, repository);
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
