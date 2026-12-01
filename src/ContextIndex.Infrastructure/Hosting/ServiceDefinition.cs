// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using ContextIndex.Infrastructure.Configuration;

namespace ContextIndex.Infrastructure.Hosting;

/// <summary>The service manager that started the web host (none for console runs, Docker, launchd and test hosts).</summary>
public enum ServiceManager
{
    None,
    WindowsService,
    Systemd,
}

/// <summary>
/// Names, defaults and generated configuration of ContextIndex as an operating-system service (docs/DEPLOYMENT.md, "Running as a
/// service"): the web host uses the names and the data-directory notice, <c>contextindex service install|uninstall|status</c> the
/// generated sc.exe arguments and systemd unit. Everything here is pure (no processes, registry or file writes) and unit-tested.
/// </summary>
public static class ServiceDefinition
{
    /// <summary>Windows service name, systemd unit name (<c>contextindex.service</c> in lower case) and Event Log source.</summary>
    public const string ServiceName = "ContextIndex";
    public const string DisplayName = "ContextIndex";
    public const string Description = "ContextIndex knowledge engine: web UI, HTTP API and remote MCP server.";
    /// <summary>Event Log source (log "Application") of the Windows service; registered by <c>contextindex service install</c>.</summary>
    public const string EventLogSource = "ContextIndex";
    public const string EventLogName = "Application";
    /// <summary>The dedicated system user of the systemd service.</summary>
    public const string LinuxUser = "contextindex";
    public const string LinuxDataDirectory = "/var/lib/contextindex";
    public const string SystemdUnitDirectory = "/etc/systemd/system";

    /// <summary>
    /// Exit code of a restart that the first-run setup requested while running under a service manager (EX_TEMPFAIL): the host
    /// cannot start a second host in the same service process, so it ends and the service manager starts it again (Windows: recovery
    /// actions with "failure actions on non-crash failures"; systemd: <c>Restart=on-failure</c>).
    /// </summary>
    public const int RestartExitCode = 75;

    /// <summary>The Windows environment variable of the data directory (also used in the systemd unit).</summary>
    public const string DataDirectoryVariable = "ContextIndex__DataDirectory";

    /// <summary>
    /// The data directory a Windows service is installed with: <c>%ProgramData%\ContextIndex</c>, a machine-wide folder (the
    /// service account's own %LOCALAPPDATA% is a hidden folder under C:\Windows\ServiceProfiles).
    /// </summary>
    public static string WindowsDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolderOption.DoNotVerify), ServiceName);

    /// <summary>The default data directory of <c>contextindex service install</c> on this platform.</summary>
    public static string DefaultServiceDataDirectory() => OperatingSystem.IsWindows() ? WindowsDataDirectory : LinuxDataDirectory;

    /// <summary>
    /// Whether the data directory is configured explicitly (<c>ContextIndex:DataDirectory</c> or <c>CONTEXTINDEX_DATA</c>) rather than
    /// the platform default of the account the process runs as.
    /// </summary>
    public static bool DataDirectoryConfigured(string? configuredDirectory, string? contextIndexDataVariable) =>
        !string.IsNullOrWhiteSpace(configuredDirectory) || !string.IsNullOrWhiteSpace(contextIndexDataVariable);

    /// <summary>
    /// The warning a service logs when it runs on the account default data directory: that is the service account's folder, not the
    /// data directory of the user who used ContextIndex interactively, so a new installation (with an empty database) starts there.
    /// Null when no warning is due (no service, or an explicitly configured data directory).
    /// </summary>
    public static string? DataDirectoryNotice(ServiceManager manager, bool configured, string dataDirectory, bool databaseExists)
    {
        if (manager == ServiceManager.None || configured) return null;
        var kind = manager == ServiceManager.WindowsService ? "a Windows service" : "a systemd service";
        var interactive = manager == ServiceManager.WindowsService ? @"%LOCALAPPDATA%\ContextIndex" : "~/.local/share/contextindex";
        var state = databaseExists
            ? "It already contains a database."
            : "It contains no database yet, so a new, empty installation is created there (with its own first-run setup).";
        return $"ContextIndex runs as {kind} without a configured data directory and uses the default of the service account: '{dataDirectory}'. " +
               $"{state} This is not the data directory of your user account ({interactive}); projects, users and settings created there are not " +
               $"visible to this service. Set {DataDirectoryVariable} for the service (contextindex service install does) - see docs/DEPLOYMENT.md, " +
               "\"Running as a service\".";
    }

    /// <summary>Whether <paramref name="dataDirectory"/> already holds a ContextIndex installation (SQLite database or database.json).</summary>
    public static bool ContainsInstallation(string dataDirectory) =>
        File.Exists(Path.Combine(dataDirectory, "contextindex.db")) || File.Exists(Path.Combine(dataDirectory, "database.json"));

    /// <summary>The interactive user's default data directory (what the web host and the CLI use without configuration).</summary>
    public static string InteractiveDataDirectory() => Path.GetFullPath(DataPaths.DefaultDataDirectory());

    // ------------------------------------------------------------------------------------------------------------- Windows

    /// <summary>A built-in account a Windows service can run as without a password.</summary>
    public sealed record WindowsAccount(string Name, string ObjectName, string Sid);

    public static readonly WindowsAccount LocalService = new("LocalService", @"NT AUTHORITY\LocalService", "S-1-5-19");
    public static readonly WindowsAccount NetworkService = new("NetworkService", @"NT AUTHORITY\NetworkService", "S-1-5-20");
    public static readonly WindowsAccount LocalSystem = new("LocalSystem", "LocalSystem", "S-1-5-18");

    /// <summary>LocalService (default), NetworkService or LocalSystem; also accepts the <c>NT AUTHORITY\…</c> names.</summary>
    public static WindowsAccount ParseWindowsAccount(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return LocalService;
        var name = value.Trim();
        foreach (var account in new[] { LocalService, NetworkService, LocalSystem })
            if (string.Equals(name, account.Name, StringComparison.OrdinalIgnoreCase) || string.Equals(name, account.ObjectName, StringComparison.OrdinalIgnoreCase))
                return account;
        throw new ArgumentException($"Unsupported service account '{value}'. Use LocalService (default), NetworkService or LocalSystem; to run the service " +
                                    "as a user account, change it afterwards in services.msc (Log On tab; it also grants the 'Log on as a service' right).");
    }

    /// <summary>
    /// The sc.exe calls that register the service: automatic start (delayed, after the boot-critical services), the account, a
    /// description, and recovery actions (restart after 5 s, 30 s, then every 60 s; the failure count resets after a day) that also
    /// apply when the service stops with an error exit code (failureflag), which is how a restart requested by the first-run setup
    /// ends (<see cref="RestartExitCode"/>).
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> WindowsInstallCommands(string serviceName, string webExecutable, WindowsAccount account)
    {
        ValidateServiceName(serviceName);
        var create = new List<string>
        {
            "create", serviceName, "binPath=", Quote(webExecutable), "start=", "delayed-auto", "obj=", account.ObjectName,
            "DisplayName=", serviceName == ServiceName ? DisplayName : $"{DisplayName} ({serviceName})",
        };
        // Built-in service accounts have no password, but sc.exe expects the parameter for every account other than LocalSystem.
        if (account != LocalSystem) create.AddRange(["password=", ""]);
        return
        [
            create,
            ["description", serviceName, Description],
            ["failure", serviceName, "reset=", "86400", "actions=", "restart/5000/restart/30000/restart/60000"],
            ["failureflag", serviceName, "1"],
        ];
    }

    /// <summary>The service's environment block (registry value <c>Environment</c> of the service key, REG_MULTI_SZ).</summary>
    public static string[] WindowsServiceEnvironment(string dataDirectory) => [$"{DataDirectoryVariable}={dataDirectory}"];

    /// <summary>Letters, digits, '.', '-' and '_' (a Windows service name, a systemd unit name).</summary>
    public static void ValidateServiceName(string serviceName)
    {
        if (string.IsNullOrWhiteSpace(serviceName) || serviceName.Length > 80
            || !serviceName.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))
            throw new ArgumentException($"Invalid service name '{serviceName}': use letters, digits, '.', '-' and '_' (at most 80 characters).");
    }

    private static string Quote(string path) => "\"" + path + "\"";

    // ------------------------------------------------------------------------------------------------------------- systemd

    /// <summary>Settings of a generated systemd unit.</summary>
    public sealed record SystemdUnitSettings(string WebExecutable, string User, string DataDirectory, string? Group = null)
    {
        /// <summary>The primary group of the user: a new system user gets its own group (useradd --user-group).</summary>
        public string GroupName => string.IsNullOrWhiteSpace(Group) ? User : Group;
    }

    /// <summary>The sample unit shipped as <c>contrib/systemd/contextindex.service</c> (embedded, LF line endings).</summary>
    public static string SystemdUnitTemplate()
    {
        using var stream = typeof(ServiceDefinition).Assembly.GetManifestResourceStream("ContextIndex.Infrastructure.Hosting.contextindex.service")
                           ?? throw new InvalidOperationException("The embedded systemd unit template is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    /// <summary>The systemd unit file name for a service name (<c>contextindex.service</c>).</summary>
    public static string SystemdUnitName(string serviceName)
    {
        ValidateServiceName(serviceName);
        return serviceName.ToLowerInvariant() + ".service";
    }

    /// <summary>
    /// The unit for this installation: the template with the web host executable (and its folder as working directory), the service
    /// user and the data directory. The template's StateDirectory= creates /var/lib/contextindex; for another data directory those
    /// lines are commented out and the directory must exist (the installer creates it).
    /// </summary>
    public static string RenderSystemdUnit(string template, SystemdUnitSettings settings)
    {
        var executable = RequireUnitPath(settings.WebExecutable, "web host executable");
        var data = RequireUnitPath(settings.DataDirectory, "data directory").TrimEnd('/');
        if (data.Length == 0) throw new ArgumentException("The data directory must not be the root directory.");
        if (!IsAccountName(settings.User) || !IsAccountName(settings.GroupName))
            throw new ArgumentException($"Invalid user or group name '{settings.User}' / '{settings.GroupName}'.");
        var workingDirectory = Path.GetDirectoryName(executable.Replace('\\', '/'))?.Replace('\\', '/');
        if (string.IsNullOrEmpty(workingDirectory)) throw new ArgumentException($"'{executable}' has no folder.");
        var defaultData = string.Equals(data, LinuxDataDirectory, StringComparison.Ordinal);
        var output = new StringBuilder();
        foreach (var line in template.ReplaceLineEndings("\n").Split('\n'))
        {
            var replaced = line switch
            {
                _ when line.StartsWith("ExecStart=", StringComparison.Ordinal) => "ExecStart=" + executable,
                _ when line.StartsWith("WorkingDirectory=", StringComparison.Ordinal) => "WorkingDirectory=" + workingDirectory,
                _ when line.StartsWith("User=", StringComparison.Ordinal) => "User=" + settings.User,
                _ when line.StartsWith("Group=", StringComparison.Ordinal) => "Group=" + settings.GroupName,
                _ when line.StartsWith($"Environment={DataDirectoryVariable}=", StringComparison.Ordinal) => $"Environment={DataDirectoryVariable}={data}",
                _ when line.StartsWith("ReadWritePaths=", StringComparison.Ordinal) => "ReadWritePaths=" + data,
                _ when !defaultData && (line.StartsWith("StateDirectory=", StringComparison.Ordinal) || line.StartsWith("StateDirectoryMode=", StringComparison.Ordinal))
                    => $"# {line} (data directory: {data})",
                _ => line,
            };
            output.Append(replaced).Append('\n');
        }
        return output.ToString().TrimEnd('\n') + "\n";
    }

    /// <summary>
    /// The commands that create the service user and the data directory and enable the unit, and start it unless <paramref name="start"/>
    /// is false (run as root, in this order). <paramref name="userOwnedParents"/>: missing folders between the user's home and the data
    /// directory (for a data directory in an existing user's home), created for that user - <c>install -d</c> would create them for root.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> SystemdSetupCommands(string serviceName, SystemdUnitSettings settings, string nologinShell,
        bool userExists, IReadOnlyList<string> gpuGroups, bool start = true, IReadOnlyList<string>? userOwnedParents = null)
    {
        var unit = SystemdUnitName(serviceName);
        var commands = new List<IReadOnlyList<string>>();
        if (!userExists)
            commands.Add(["useradd", "--system", "--user-group", "--home-dir", settings.DataDirectory, "--no-create-home", "--shell", nologinShell, settings.User]);
        if (gpuGroups.Count > 0) commands.Add(["usermod", "--append", "--groups", string.Join(',', gpuGroups), settings.User]);
        if (userOwnedParents is { Count: > 0 })
            commands.Add(["install", "-d", "-m", "0700", "-o", settings.User, "-g", settings.GroupName, .. userOwnedParents]);
        commands.Add(["install", "-d", "-m", "0700", "-o", settings.User, "-g", settings.GroupName, settings.DataDirectory]);
        commands.Add(["systemctl", "daemon-reload"]);
        commands.Add(start ? ["systemctl", "enable", "--now", unit] : ["systemctl", "enable", unit]);
        return commands;
    }

    /// <summary>The commands that stop, disable and remove the unit (the user and the data directory stay).</summary>
    public static IReadOnlyList<IReadOnlyList<string>> SystemdRemoveCommands(string serviceName)
    {
        var unit = SystemdUnitName(serviceName);
        return [["systemctl", "disable", "--now", unit], ["rm", "-f", $"{SystemdUnitDirectory}/{unit}"], ["systemctl", "daemon-reload"]];
    }

    /// <summary>A command line for display (POSIX shell or cmd quoting is not needed for the values used here; empty values show as "").</summary>
    public static string Display(IReadOnlyList<string> command) =>
        string.Join(' ', command.Select(a => a.Length == 0 ? "\"\"" : a.Any(char.IsWhiteSpace) && !a.StartsWith('"') ? "\"" + a + "\"" : a));

    /// <summary>
    /// Absolute paths without characters a unit file would interpret: whitespace and quotes (word splitting), '%' (specifiers),
    /// '$' (variable expansion in ExecStart), '\' (escapes) and ';'.
    /// </summary>
    private static string RequireUnitPath(string path, string what)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.StartsWith('/'))
            throw new ArgumentException($"The {what} must be an absolute path: '{path}'.");
        if (path.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '"' or '\'' or '%' or '$' or '\\' or ';'))
            throw new ArgumentException($"The {what} '{path}' contains characters a systemd unit would interpret (whitespace, quotes, %, $, \\ or ;); " +
                                        "use a path without them.");
        return path;
    }

    /// <summary>A POSIX user or group name (letters, digits, '.', '-', '_'; not starting with '-').</summary>
    private static bool IsAccountName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 32 && name[0] != '-' && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    /// <summary>
    /// The folders between <paramref name="home"/> and <paramref name="dataDirectory"/> (exclusive) that do not exist yet, outermost
    /// first; empty when the data directory is not inside that home directory.
    /// </summary>
    public static IReadOnlyList<string> MissingParentsInHome(string? home, string dataDirectory, Func<string, bool> exists)
    {
        if (string.IsNullOrWhiteSpace(home) || home == "/") return [];
        var root = home.TrimEnd('/');
        var data = dataDirectory.TrimEnd('/');
        if (!data.StartsWith(root + "/", StringComparison.Ordinal)) return [];
        var missing = new List<string>();
        for (var parent = data[..data.LastIndexOf('/')]; parent.Length > root.Length; parent = parent[..parent.LastIndexOf('/')])
            if (!exists(parent)) missing.Insert(0, parent);
        return missing;
    }
}
