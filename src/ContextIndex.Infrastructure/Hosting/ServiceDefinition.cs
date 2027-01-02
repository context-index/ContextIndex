// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using System.Xml;
using System.Xml.Linq;
using ContextIndex.Infrastructure.Configuration;

namespace ContextIndex.Infrastructure.Hosting;

/// <summary>
/// The service manager that started the web host (none for console runs, Docker, launchd and test hosts). launchd needs no value of its
/// own: under it the host keeps the console lifetime (SIGTERM stops it gracefully) and restarts in-process after the first-run setup,
/// and the launchd daemon of <c>contextindex service install</c> always sets the data directory.
/// </summary>
public enum ServiceManager
{
    None,
    WindowsService,
    Systemd,
}

/// <summary>
/// Names, defaults and generated configuration of ContextIndex as an operating-system service (docs/DEPLOYMENT.md, "Running as a
/// service"): the web host uses the names and the data-directory notice, <c>contextindex service install|uninstall|status</c> the
/// generated sc.exe arguments, systemd unit and launchd property list. Everything here is pure (no processes, registry or file writes) and unit-tested.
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
    /// <summary>The hidden system user of the launchd daemon (macOS system accounts start with '_').</summary>
    public const string MacOsUser = "_contextindex";
    /// <summary>The machine-wide data directory of the launchd daemon (the interactive one is ~/Library/Application Support/ContextIndex).</summary>
    public const string MacOsDataDirectory = "/Library/Application Support/ContextIndex";
    public const string LaunchDaemonDirectory = "/Library/LaunchDaemons";
    public const string MacOsLogDirectory = "/Library/Logs/ContextIndex";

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
    public static string DefaultServiceDataDirectory() =>
        OperatingSystem.IsWindows() ? WindowsDataDirectory : OperatingSystem.IsMacOS() ? MacOsDataDirectory : LinuxDataDirectory;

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

    // ------------------------------------------------------------------------------------------------------------- Windows: server tray autostart

    /// <summary>
    /// The Scheduled Task that starts the server tray icon in every interactive session (<c>contextindex service install</c> registers it,
    /// because the service process itself has no desktop to start one beside the web host: <c>ContextIndex.Web/ServerTray.cs</c>). Fixed
    /// regardless of <c>--name</c>, like <see cref="EventLogSource"/>: a machine shows one tray, polling whichever named service's default
    /// address it was given.
    /// </summary>
    public const string TrayTaskName = "ContextIndex Server Tray";

    private const string TrayTaskNamespace = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    /// <summary>
    /// One access control entry of a file or folder, kept OS-agnostic (just the facts a security decision needs) so the decision itself
    /// is a pure, unit-tested function; <c>ServiceCommands.cs</c> reads the real ACL into these.
    /// </summary>
    public readonly record struct AccessRuleFact(string Sid, bool Write, bool Allow);

    /// <summary>
    /// SIDs allowed to write to the executable a privileged autostart definition (the server tray's Scheduled Task) points at: SYSTEM,
    /// BUILTIN\Administrators and NT SERVICE\TrustedInstaller - the accounts a correctly installed program folder is writable by. Any
    /// other account able to write the executable or one of its parent folders could replace it with its own code that then runs
    /// automatically, for every signed-in user, at every sign-in.
    /// </summary>
    public static readonly IReadOnlySet<string> TrustedExecutableWriterSids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "S-1-5-18", // NT AUTHORITY\SYSTEM
        "S-1-5-32-544", // BUILTIN\Administrators
        "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", // NT SERVICE\TrustedInstaller
    };

    /// <summary>
    /// Whether any of these access control facts (of the autostart's target executable or one of its parent folders) grants write
    /// access to an account other than <see cref="TrustedExecutableWriterSids"/>: that executable must not be trusted with a
    /// privileged, automatic, multi-user autostart.
    /// </summary>
    public static bool HasUntrustedWriteAccess(IEnumerable<AccessRuleFact> rules) =>
        rules.Any(r => r.Allow && r.Write && !TrustedExecutableWriterSids.Contains(r.Sid));

    /// <summary>The sample task shipped as <c>contrib/windows-service/contextindex-server-tray.task.xml</c> (embedded, LF line endings).</summary>
    public static string TrayTaskTemplate()
    {
        using var stream = typeof(ServiceDefinition).Assembly.GetManifestResourceStream("ContextIndex.Infrastructure.Hosting.contextindex-server-tray.task.xml")
                            ?? throw new InvalidOperationException("The embedded server tray task template is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    /// <summary>
    /// The task for this installation: the template without its comments, running <paramref name="cliExecutable"/> <c>tray</c> through
    /// <paramref name="conhost"/> <c>--headless</c> (so no console window appears at sign-in). Returns the XML with a UTF-16 declaration;
    /// write it with <see cref="TrayTaskFileBytes"/>.
    /// </summary>
    public static string RenderTrayTask(string template, string cliExecutable, string conhost)
    {
        RequireWindowsTaskPath(cliExecutable, "CLI executable");
        RequireWindowsTaskPath(conhost, "conhost.exe");
        XNamespace ns = TrayTaskNamespace;
        var document = XDocument.Parse(template, LoadOptions.None);
        document.DescendantNodes().OfType<XComment>().ToList().ForEach(c => c.Remove());
        var task = document.Root ?? throw new InvalidOperationException("The task template has no root element.");
        var exec = task.Element(ns + "Actions")?.Element(ns + "Exec") ?? throw new InvalidOperationException("The task template has no Exec action.");
        (exec.Element(ns + "Command") ?? throw new InvalidOperationException("The task template has no Command.")).Value = conhost;
        (exec.Element(ns + "Arguments") ?? throw new InvalidOperationException("The task template has no Arguments.")).Value = "--headless \"" + cliExecutable + "\" tray";
        var settings = new XmlWriterSettings { OmitXmlDeclaration = true, Indent = true, IndentChars = "  ", NewLineChars = "\r\n" };
        var text = new StringBuilder();
        using (var writer = XmlWriter.Create(text, settings)) task.WriteTo(writer);
        return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" + text + "\r\n";
    }

    /// <summary>The bytes of a task file for <c>schtasks /Create /XML</c>: UTF-16 little endian with a byte order mark.</summary>
    public static byte[] TrayTaskFileBytes(string xml) => [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(xml)];

    /// <summary>
    /// Registers (and replaces) the task from <paramref name="taskFile"/>. Never also runs it: Task Scheduler refuses to start a task
    /// immediately on demand ("schtasks /Run") when its principal is a group, such as this task's Users group, rather than one specific
    /// signed-in user - only the task's own trigger (signing in) can resolve that. Starting it for whoever is signed in right now, if
    /// anyone is, needs a different mechanism (<see cref="ContextIndex.Cli.ServiceCommands"/>, launched into that user's own session).
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> TrayAutostartInstallCommands(string taskFile) =>
        [["/Create", "/TN", TrayTaskName, "/XML", taskFile, "/F"]];

    /// <summary>Ends any running instance of the task (every session) and removes it.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> TrayAutostartRemoveCommands() =>
        [["/End", "/TN", TrayTaskName], ["/Delete", "/TN", TrayTaskName, "/F"]];

    private static void RequireWindowsTaskPath(string path, string what)
    {
        if (string.IsNullOrWhiteSpace(path) || !(path.Length > 2 && path[1] == ':' && path[2] == '\\'))
            throw new ArgumentException($"The {what} must be an absolute path: '{path}'.");
        if (path.Any(c => char.IsControl(c) || c == '"')) throw new ArgumentException($"The {what} '{path}' contains quotes or control characters.");
    }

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

    // ------------------------------------------------------------------------------------------------------------- launchd (macOS)

    /// <summary>Settings of a generated launchd daemon.</summary>
    public sealed record LaunchdSettings(string Label, string WebExecutable, string User, string Group, string DataDirectory, string LogFile);

    /// <summary>The state of a loaded launchd job (<c>launchctl print system/&lt;label&gt;</c>).</summary>
    public sealed record LaunchdJobState(string State, string? Pid, string? LastExitCode);

    /// <summary>The launchd label of a service name: <c>local.contextindex</c>.</summary>
    public static string LaunchdLabel(string serviceName)
    {
        ValidateServiceName(serviceName);
        return "local." + serviceName.ToLowerInvariant();
    }

    /// <summary>The property list of the daemon: <c>/Library/LaunchDaemons/local.contextindex.plist</c>.</summary>
    public static string LaunchdPlistPath(string serviceName) => $"{LaunchDaemonDirectory}/{LaunchdLabel(serviceName)}.plist";

    /// <summary>The log file of the daemon (standard output and error): <c>/Library/Logs/ContextIndex/contextindex.log</c>.</summary>
    public static string LaunchdLogFile(string serviceName) => $"{MacOsLogDirectory}/{LaunchdLabel(serviceName)["local.".Length..]}.log";

    /// <summary>The sample daemon shipped as <c>contrib/launchd/local.contextindex.plist</c> (embedded, LF line endings).</summary>
    public static string LaunchdPlistTemplate()
    {
        using var stream = typeof(ServiceDefinition).Assembly.GetManifestResourceStream("ContextIndex.Infrastructure.Hosting.local.contextindex.plist")
                           ?? throw new InvalidOperationException("The embedded launchd property list template is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    /// <summary>
    /// The daemon for this installation: the template with the label, the web host executable (and its folder as working directory), the
    /// service user and group, the data directory and the log file. Values are XML-escaped; launchd starts the program without a shell, so
    /// paths may contain spaces.
    /// </summary>
    public static string RenderLaunchdPlist(string template, LaunchdSettings settings)
    {
        var executable = RequireLaunchdPath(settings.WebExecutable, "web host executable");
        var data = RequireLaunchdPath(settings.DataDirectory, "data directory").TrimEnd('/');
        if (data.Length == 0) throw new ArgumentException("The data directory must not be the root directory.");
        var log = RequireLaunchdPath(settings.LogFile, "log file");
        if (!IsAccountName(settings.User) || !IsAccountName(settings.Group))
            throw new ArgumentException($"Invalid user or group name '{settings.User}' / '{settings.Group}'.");
        var workingDirectory = executable[..executable.LastIndexOf('/')];
        if (workingDirectory.Length == 0) throw new ArgumentException($"'{executable}' has no folder.");
        var document = ParsePlist(template);
        var dict = document.Root?.Element("dict") ?? throw new InvalidOperationException("The launchd template has no top-level dict.");
        PlistValue(dict, "Label").Value = settings.Label;
        PlistValue(dict, "ProgramArguments").Elements("string").First().Value = executable;
        PlistValue(dict, "WorkingDirectory").Value = workingDirectory;
        PlistValue(dict, "UserName").Value = settings.User;
        PlistValue(dict, "GroupName").Value = settings.Group;
        PlistValue(PlistValue(dict, "EnvironmentVariables"), DataDirectoryVariable).Value = data;
        PlistValue(dict, "StandardOutPath").Value = log;
        PlistValue(dict, "StandardErrorPath").Value = log;
        // An empty internal subset would be written as "[]".
        if (document.DocumentType is { InternalSubset: "" } doctype) doctype.InternalSubset = null;
        // The top-level nodes (comments, DOCTYPE, plist) one per line; values contain no line breaks (control characters are refused).
        var nodes = document.Nodes().Where(n => n is not XText).Select(n => n.ToString(SaveOptions.DisableFormatting));
        return $"{document.Declaration}\n{string.Join('\n', nodes)}\n".ReplaceLineEndings("\n");
    }

    /// <summary>A string value of a property list's top-level dict (for example <c>ContextIndex__DataDirectory</c> of
    /// EnvironmentVariables, or UserName); null when it is missing or the file is not an XML property list.</summary>
    public static string? LaunchdValue(string plist, string key, string? inDict = null)
    {
        try
        {
            var dict = ParsePlist(plist).Root?.Element("dict");
            if (dict is not null && inDict is not null) dict = PlistValue(dict, inDict);
            return dict is null ? null : PlistValue(dict, key).Value;
        }
        catch (Exception ex) when (ex is XmlException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The state, process id and last exit code of <c>launchctl print system/&lt;label&gt;</c> (the job's own top-level lines).</summary>
    public static LaunchdJobState ParseLaunchctlPrint(string output)
    {
        string? Value(string key) => output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith(key + " = ", StringComparison.Ordinal))?[(key.Length + 3)..].Trim();
        return new(Value("state") ?? "unknown", Value("pid"), Value("last exit code"));
    }

    /// <summary>
    /// The user and group ids of <c>dscl . -list /Users UniqueID</c> or <c>dscl . -list /Groups PrimaryGroupID</c> (name and id per
    /// line; a record may list several ids).
    /// </summary>
    public static IReadOnlySet<int> ParseDsclIds(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .SelectMany(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1))
            .Select(v => int.TryParse(v, out var id) ? id : (int?)null).OfType<int>().ToHashSet();

    /// <summary>
    /// A free id for a new system user and its group (the same number for both): the highest one below 500 (the first regular user) and
    /// from 200 up (lower ids belong to macOS's own accounts) that is used by neither a user nor a group.
    /// </summary>
    public static int FreeMacOsSystemId(IReadOnlySet<int> userIds, IReadOnlySet<int> groupIds)
    {
        for (var id = 499; id >= 200; id--)
            if (!userIds.Contains(id) && !groupIds.Contains(id)) return id;
        throw new InvalidOperationException("No free system user id between 200 and 499. Create the service user yourself and pass it with --user.");
    }

    /// <summary>
    /// The commands that create a hidden system user and its group of the same name and id (no login shell, no password, the data
    /// directory as home), as <c>sysadminctl</c> does not create role accounts with their own group.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> MacOsUserCommands(string user, int id, string home)
    {
        if (!IsAccountName(user)) throw new ArgumentException($"Invalid user name '{user}'.");
        var number = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        const string realName = "ContextIndex service";
        return
        [
            ["dscl", ".", "-create", $"/Groups/{user}"],
            ["dscl", ".", "-create", $"/Groups/{user}", "PrimaryGroupID", number],
            ["dscl", ".", "-create", $"/Groups/{user}", "RealName", realName],
            ["dscl", ".", "-create", $"/Groups/{user}", "Password", "*"],
            ["dscl", ".", "-create", $"/Users/{user}"],
            ["dscl", ".", "-create", $"/Users/{user}", "UniqueID", number],
            ["dscl", ".", "-create", $"/Users/{user}", "PrimaryGroupID", number],
            ["dscl", ".", "-create", $"/Users/{user}", "UserShell", "/usr/bin/false"],
            ["dscl", ".", "-create", $"/Users/{user}", "NFSHomeDirectory", home],
            ["dscl", ".", "-create", $"/Users/{user}", "RealName", realName],
            ["dscl", ".", "-create", $"/Users/{user}", "Password", "*"],
            ["dscl", ".", "-create", $"/Users/{user}", "IsHidden", "1"],
        ];
    }

    /// <summary>
    /// The commands (run as root, in this order, after the property list was written to <paramref name="plistPath"/>) that create the
    /// service user when <paramref name="newUserId"/> is set, the data directory and the log file for it, enable the daemon and load (start)
    /// it unless <paramref name="start"/> is false; then it starts at the next boot. <paramref name="userOwnedParents"/>: missing folders
    /// between an existing user's home and the data directory.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> LaunchdSetupCommands(LaunchdSettings settings, string plistPath, int? newUserId,
        bool start = true, IReadOnlyList<string>? userOwnedParents = null)
    {
        var commands = new List<IReadOnlyList<string>>();
        if (newUserId is { } id) commands.AddRange(MacOsUserCommands(settings.User, id, settings.DataDirectory));
        if (userOwnedParents is { Count: > 0 })
            commands.Add(["install", "-d", "-m", "0700", "-o", settings.User, "-g", settings.Group, .. userOwnedParents]);
        commands.Add(["install", "-d", "-m", "0700", "-o", settings.User, "-g", settings.Group, settings.DataDirectory]);
        // The log folder belongs to root, so the service user cannot replace the log file with a link that root or launchd would follow;
        // the file is created anew (install removes an existing one first) for the service user only: it holds the setup token of a new
        // installation.
        commands.Add(["install", "-d", "-m", "0755", "-o", "root", "-g", "wheel", settings.LogFile[..settings.LogFile.LastIndexOf('/')]]);
        commands.Add(["install", "-m", "0600", "-o", settings.User, "-g", settings.Group, "/dev/null", settings.LogFile]);
        commands.Add(["launchctl", "enable", $"system/{settings.Label}"]);
        if (start) commands.Add(["launchctl", "bootstrap", "system", plistPath]);
        return commands;
    }

    /// <summary>The commands that stop and unload the daemon and remove its property list (the user, data and log stay).</summary>
    public static IReadOnlyList<IReadOnlyList<string>> LaunchdRemoveCommands(string serviceName) =>
        [["launchctl", "bootout", $"system/{LaunchdLabel(serviceName)}"], ["rm", "-f", LaunchdPlistPath(serviceName)]];

    private static XDocument ParsePlist(string plist)
    {
        // The DOCTYPE is kept but its external DTD is never loaded.
        using var reader = XmlReader.Create(new StringReader(plist), new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null });
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
    }

    /// <summary>The value element that follows <c>&lt;key&gt;name&lt;/key&gt;</c> in a dict.</summary>
    private static XElement PlistValue(XElement dict, string key) =>
        dict.Elements("key").FirstOrDefault(k => k.Value == key)?.ElementsAfterSelf().FirstOrDefault()
        ?? throw new InvalidOperationException($"The property list has no key '{key}'.");

    private static string RequireLaunchdPath(string path, string what)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.StartsWith('/'))
            throw new ArgumentException($"The {what} must be an absolute path: '{path}'.");
        if (path.Any(char.IsControl)) throw new ArgumentException($"The {what} '{path}' contains control characters.");
        return path;
    }

    /// <summary>
    /// A command line for display (POSIX shell or cmd quoting is not needed for the values used here; empty values show as "", values with
    /// whitespace or a '*' that a shell would expand are quoted).
    /// </summary>
    public static string Display(IReadOnlyList<string> command) =>
        string.Join(' ', command.Select(a => a.Length == 0 ? "\"\"" : (a.Any(char.IsWhiteSpace) || a.Contains('*')) && !a.StartsWith('"') ? "\"" + a + "\"" : a));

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
