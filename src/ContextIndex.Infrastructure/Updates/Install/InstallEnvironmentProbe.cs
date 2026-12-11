// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Text;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;

namespace ContextIndex.Infrastructure.Updates.Install;

/// <summary>Runs the short helper processes of an installation (test start of the new version, service queries, the Windows helper).</summary>
public interface IUpdateProcessRunner
{
    /// <summary>Runs a program to its end (killed after <paramref name="timeout"/>) and returns its exit code and output (stdout and stderr, bounded).</summary>
    Task<(int ExitCode, string Output)> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken);

    /// <summary>Starts a detached program and returns its process id.</summary>
    int Start(ProcessStartInfo startInfo);
}

public sealed class UpdateProcessRunner : IUpdateProcessRunner
{
    private const int MaxOutput = 64 * 1024;

    public async Task<(int ExitCode, string Output)> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var info = new ProcessStartInfo(fileName) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        if (Path.GetDirectoryName(fileName) is { Length: > 0 } folder) info.WorkingDirectory = folder;
        using var process = Process.Start(info) ?? throw new IOException($"{fileName} could not be started.");
        var output = new StringBuilder();
        void Append(string? line)
        {
            if (line is null) return;
            lock (output)
                if (output.Length < MaxOutput) output.AppendLine(line);
        }
        process.OutputDataReceived += (_, e) => Append(e.Data);
        process.ErrorDataReceived += (_, e) => Append(e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Ended meanwhile.
            }
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException($"{Path.GetFileName(fileName)} did not finish within {timeout.TotalSeconds:0} seconds.");
        }
        process.WaitForExit();
        lock (output) return (process.ExitCode, output.ToString());
    }

    public int Start(ProcessStartInfo startInfo)
    {
        using var process = Process.Start(startInfo) ?? throw new IOException($"{startInfo.FileName} could not be started.");
        return process.Id;
    }
}

/// <summary>Gathers <see cref="InstallEnvironment"/> (replaceable in tests).</summary>
public interface IInstallEnvironmentProbe
{
    /// <param name="archiveBytes">The size of the release archive, for the disk-space estimate (null: not checked).</param>
    Task<InstallEnvironment> ProbeAsync(long? archiveBytes, CancellationToken cancellationToken);
}

/// <summary>
/// The real probe: recognises the installation folder, tries to create and rename a folder next to it (the only rights an installation
/// needs), reads the service manager's restart setting best effort (systemctl show, sc.exe qfailure; read-only queries), the disk space,
/// and the database policy. It never changes permissions or services.
/// </summary>
public sealed class InstallEnvironmentProbe(UpdateOptions options, ContextIndexOptions contextIndexOptions, EffectiveDatabase database, IUpdateProcessRunner runner,
    IInAppUpdateHost? host = null) : IInstallEnvironmentProbe
{
    /// <summary>The web host's folder (replaceable by tests).</summary>
    internal string BaseDirectory { get; set; } = AppContext.BaseDirectory;

    /// <summary>The running build (replaceable by tests: test builds are development builds).</summary>
    internal ProductBuild Installed { get; set; } = ProductInfo.Current;

    /// <summary>Container or direct installation (replaceable by tests).</summary>
    internal Func<DeploymentKind> Deployment { get; set; } = UpdateService.DetectDeployment;

    public async Task<InstallEnvironment> ProbeAsync(long? archiveBytes, CancellationToken cancellationToken)
    {
        var layout = InstallationLayout.Detect(BaseDirectory);
        var manager = host?.ServiceManager ?? UpdateServiceManager.None;
        var (restart, serviceName) = await RestartConfiguredAsync(manager, cancellationToken);
        long? free = null;
        long? required = null;
        if (layout is not null)
        {
            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(layout.Parent)!);
                if (drive.IsReady) free = drive.AvailableFreeSpace;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
            {
                // Unknown: the extraction reports a full disk.
            }
            if (archiveBytes is { } size) required = Math.Max(FolderSize(layout.Root), size * 3) + 256L * 1024 * 1024;
        }
        return new InstallEnvironment
        {
            AllowedByConfiguration = options.Allowed, InAppInstallAllowed = options.InAppInstall, Deployment = Deployment(),
            PackageSource = PackageInstall.Current,
            DevelopmentBuild = Installed.IsDevelopmentBuild, Layout = layout, Windows = OperatingSystem.IsWindows(), MacOs = OperatingSystem.IsMacOS(),
            ParentWritable = layout is null ? null : CanCreateAndRename(layout.Parent), Account = Account(), ServiceManager = manager,
            RestartConfigured = restart, ServiceName = serviceName, HelperAvailable = !OperatingSystem.IsWindows() || File.Exists(WindowsUpdateHelper.PowerShellPath),
            Provider = database.Provider, AutomaticUpgrade = contextIndexOptions.Database.Migrations.AutomaticUpgrade, FreeBytes = free, RequiredBytes = required,
            RestartHostAvailable = host is not null,
        };
    }

    public static string Account() => OperatingSystem.IsWindows() ? $@"{Environment.UserDomainName}\{Environment.UserName}" : Environment.UserName;

    /// <summary>Creates, renames and removes a folder in <paramref name="parent"/>: what the switch to the new version needs.</summary>
    public static bool CanCreateAndRename(string parent)
    {
        var probe = Path.Combine(parent, $".contextindex-write-test-{Guid.NewGuid():N}");
        var renamed = probe + "-renamed";
        try
        {
            Directory.CreateDirectory(probe);
            Directory.Move(probe, renamed);
            Directory.Delete(renamed);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try
            {
                if (Directory.Exists(probe)) Directory.Delete(probe);
                if (Directory.Exists(renamed)) Directory.Delete(renamed);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // Nothing more to do.
            }
            return false;
        }
    }

    private static long FolderSize(string root)
    {
        try
        {
            return new DirectoryInfo(root).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private async Task<(bool? Configured, string? Name)> RestartConfiguredAsync(UpdateServiceManager manager, CancellationToken cancellationToken)
    {
        try
        {
            switch (manager)
            {
                case UpdateServiceManager.Systemd:
                {
                    var unit = SystemdUnit(await ReadCgroupAsync(cancellationToken));
                    if (unit is null) return (null, null);
                    var (code, output) = await runner.RunAsync("systemctl", ["show", "--property=Restart", "--value", unit], TimeSpan.FromSeconds(10), cancellationToken);
                    return code == 0 ? (SystemdRestarts(output), unit) : (null, unit);
                }
                case UpdateServiceManager.WindowsService:
                {
                    var name = Hosting.ServiceDefinition.ServiceName;
                    var sc = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "sc.exe");
                    var (code, failure) = await runner.RunAsync(sc, ["qfailure", name], TimeSpan.FromSeconds(10), cancellationToken);
                    if (code != 0) return (null, name);
                    var (flagCode, flag) = await runner.RunAsync(sc, ["qfailureflag", name], TimeSpan.FromSeconds(10), cancellationToken);
                    return (WindowsRestarts(failure, flagCode == 0 ? flag : null), name);
                }
                default:
                    return (null, null);
            }
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or TimeoutException or UnauthorizedAccessException)
        {
            return (null, null);
        }
    }

    private static async Task<string> ReadCgroupAsync(CancellationToken cancellationToken) =>
        File.Exists("/proc/self/cgroup") ? await File.ReadAllTextAsync("/proc/self/cgroup", cancellationToken) : "";

    /// <summary>The unit of this process from <c>/proc/self/cgroup</c> (<c>0::/system.slice/contextindex.service</c>).</summary>
    public static string? SystemdUnit(string cgroup)
    {
        foreach (var line in cgroup.Split('\n'))
        {
            var path = line.Trim().Split(':', 3) is [_, _, var p] ? p : "";
            var last = path.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            if (last is not null && last.EndsWith(".service", StringComparison.Ordinal) && last.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or '@'))
                return last;
        }
        return null;
    }

    /// <summary>systemd restarts after exit code 75 with Restart=on-failure or always (not with no, on-abnormal, on-abort, on-watchdog).</summary>
    public static bool? SystemdRestarts(string value) => value.Trim() switch
    {
        "on-failure" or "always" => true,
        "no" or "on-success" or "on-abnormal" or "on-abort" or "on-watchdog" => false,
        _ => null,
    };

    /// <summary>A Windows service restarts after a stop with an error exit code when it has a restart action and failure actions on non-crash failures.</summary>
    public static bool? WindowsRestarts(string qfailure, string? qfailureflag)
    {
        if (!qfailure.Contains("RESTART", StringComparison.OrdinalIgnoreCase)) return false;
        if (qfailureflag is null) return null;
        return qfailureflag.Contains("TRUE", StringComparison.OrdinalIgnoreCase);
    }
}
