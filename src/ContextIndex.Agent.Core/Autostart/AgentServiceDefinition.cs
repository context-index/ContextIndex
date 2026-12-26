// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace ContextIndex.Agent.Autostart;

/// <summary>The operating system an autostart definition is generated for.</summary>
public enum AutostartPlatform
{
    Windows,
    MacOS,
    Linux,
}

/// <summary>A program call of an autostart step: <see cref="Arguments"/>[0] is the program; <see cref="MayFail"/> steps are allowed to fail
/// (stopping something that does not run, unloading something that is not loaded).</summary>
public sealed record AutostartStep(IReadOnlyList<string> Arguments, bool MayFail = false)
{
    public override string ToString() =>
        string.Join(' ', Arguments.Select(a => a.Length == 0 ? "\"\"" : a.Any(char.IsWhiteSpace) ? "\"" + a + "\"" : a));
}

/// <summary>
/// Names, templates and generated definitions of the client agent's background start per OS user (ticket P2-01), following the pattern of
/// the server's <c>ServiceDefinition</c>: everything here is pure (no processes, registry or file writes) and unit-tested; the templates are
/// the files in <c>contrib/windows-agent</c>, <c>contrib/launchd-agent</c> and <c>contrib/systemd-agent</c> (embedded).
/// <list type="bullet">
/// <item>Windows: a Scheduled Task started at sign-in, for the current user (<c>ContextIndex Agent (&lt;SID&gt;)</c>, no administrator rights
/// needed) or for every user (<c>ContextIndex Agent</c>, principal the group Users). The console program runs through
/// <c>conhost.exe --headless</c>, so no window appears.</item>
/// <item>macOS: a LaunchAgent in <c>~/Library/LaunchAgents</c> or, for every user, <c>/Library/LaunchAgents</c>.</item>
/// <item>Linux: a systemd user unit in <c>~/.config/systemd/user</c> or, for every user, <c>/etc/systemd/user</c> (<c>systemctl --global</c>).</item>
/// </list>
/// The agent always runs as the signed-in user, never as a service account: it reads the user's folders and keeps the device token in the
/// user's protected store.
/// </summary>
public static class AgentServiceDefinition
{
    /// <summary>The name of the all-users task; a user's own task appends the user's SID.</summary>
    public const string TaskName = "ContextIndex Agent";
    /// <summary>BUILTIN\Users (the same in every Windows language).</summary>
    public const string UsersGroupSid = "S-1-5-32-545";
    public const string LaunchAgentLabel = "local.contextindex.agent";
    public const string GlobalLaunchAgentDirectory = "/Library/LaunchAgents";
    public const string SystemdUnitName = "contextindex-agent.service";
    /// <summary>The directory of user units enabled for every user by an administrator (packages use /usr/lib/systemd/user).</summary>
    public const string GlobalSystemdUserDirectory = "/etc/systemd/user";

    /// <summary>The XDG autostart entry of the tray icon (Linux).</summary>
    public const string TrayEntryName = "contextindex-agent-tray.desktop";

    /// <summary>The arguments the background start passes to the agent.</summary>
    public static IReadOnlyList<string> RunArguments { get; } = ["run", "--background"];

    private const string TaskNamespace = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    // ------------------------------------------------------------------------------------------------------------- templates

    /// <summary><c>contrib/windows-agent/contextindex-agent.task.xml</c>.</summary>
    public static string TaskTemplate() => Template("contextindex-agent.task.xml");

    /// <summary><c>contrib/launchd-agent/local.contextindex.agent.plist</c>.</summary>
    public static string LaunchAgentTemplate() => Template("local.contextindex.agent.plist");

    /// <summary><c>contrib/systemd-agent/contextindex-agent.service</c>.</summary>
    public static string SystemdUnitTemplate() => Template("contextindex-agent.service");

    /// <summary><c>packaging/agent-linux/contextindex-agent-tray.desktop</c>.</summary>
    public static string TrayEntryTemplate() => Template(TrayEntryName);

    private static string Template(string name)
    {
        using var stream = typeof(AgentServiceDefinition).Assembly.GetManifestResourceStream("ContextIndex.Agent.Autostart." + name)
                           ?? throw new InvalidOperationException($"The embedded autostart template {name} is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    // ------------------------------------------------------------------------------------------------------------- Windows

    /// <summary>The task name: <c>ContextIndex Agent</c> for every user, <c>ContextIndex Agent (S-1-5-21-…)</c> for one user.</summary>
    public static string TaskNameFor(string? userSid) => userSid is null ? TaskName : $"{TaskName} ({RequireSid(userSid)})";

    /// <summary>
    /// The task for this installation: the template without its comments, with <paramref name="conhost"/> as the program and the agent
    /// <paramref name="executable"/> (in quotes) with <see cref="RunArguments"/> as its arguments. With <paramref name="userSid"/> the task
    /// belongs to that user only: the principal is the user (logon type InteractiveToken, so it runs in the user's session with the user's
    /// credentials and DPAPI keys) and the logon trigger fires for that user only. Returns the XML with a UTF-16 declaration; write it with
    /// <see cref="TaskFileBytes"/>.
    /// </summary>
    public static string RenderTask(string template, string executable, string conhost, string? userSid,
        IReadOnlyList<string>? runArguments = null, string? description = null)
    {
        RequireWindowsPath(executable, "agent executable");
        RequireWindowsPath(conhost, "conhost.exe");
        XNamespace ns = TaskNamespace;
        var document = XDocument.Parse(template, LoadOptions.None);
        document.DescendantNodes().OfType<XComment>().ToList().ForEach(c => c.Remove());
        var task = document.Root ?? throw new InvalidOperationException("The task template has no root element.");
        var exec = task.Element(ns + "Actions")?.Element(ns + "Exec") ?? throw new InvalidOperationException("The task template has no Exec action.");
        Child(exec, ns + "Command").Value = conhost;
        Child(exec, ns + "Arguments").Value = "--headless \"" + executable + "\" " +
                                              string.Join(' ', (runArguments ?? RunArguments).Select(QuoteArgument));
        if (description is not null && task.Element(ns + "RegistrationInfo")?.Element(ns + "Description") is { } summary) summary.Value = description;
        if (userSid is not null)
        {
            RequireSid(userSid);
            var principal = task.Element(ns + "Principals")?.Element(ns + "Principal") ?? throw new InvalidOperationException("The task template has no principal.");
            principal.Element(ns + "GroupId")?.Remove();
            principal.AddFirst(new XElement(ns + "UserId", userSid), new XElement(ns + "LogonType", "InteractiveToken"));
            var trigger = task.Element(ns + "Triggers")?.Element(ns + "LogonTrigger") ?? throw new InvalidOperationException("The task template has no logon trigger.");
            // The schema's order: the base trigger elements, then UserId, then Delay.
            var userElement = new XElement(ns + "UserId", userSid);
            if (trigger.Element(ns + "Delay") is { } delay) delay.AddBeforeSelf(userElement);
            else trigger.Add(userElement);
        }
        var settings = new XmlWriterSettings { OmitXmlDeclaration = true, Indent = true, IndentChars = "  ", NewLineChars = "\r\n" };
        var text = new StringBuilder();
        using (var writer = XmlWriter.Create(text, settings)) task.WriteTo(writer);
        return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" + text + "\r\n";
    }

    /// <summary>The bytes of a task file for <c>schtasks /Create /XML</c>: UTF-16 little endian with a byte order mark.</summary>
    public static byte[] TaskFileBytes(string xml) => [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(xml)];

    /// <summary>The program and arguments of a registered task (<c>schtasks /Query /XML</c>), or null when the XML has none.</summary>
    public static (string Command, string Arguments)? TaskAction(string xml)
    {
        try
        {
            XNamespace ns = TaskNamespace;
            var exec = XDocument.Parse(xml.TrimStart('\uFEFF')).Root?.Element(ns + "Actions")?.Element(ns + "Exec");
            if (exec?.Element(ns + "Command")?.Value is not { } command) return null;
            return (command, exec.Element(ns + "Arguments")?.Value ?? "");
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>The agent executable in the arguments of a task (<c>--headless "C:\…\contextindex-agent.exe" run --background</c>), or null.</summary>
    public static string? TaskExecutable(string arguments)
    {
        var start = arguments.IndexOf('"');
        var end = start < 0 ? -1 : arguments.IndexOf('"', start + 1);
        return end > start ? arguments[(start + 1)..end] : null;
    }

    /// <summary>Registers (and replaces) the task from <paramref name="taskFile"/>; with <paramref name="start"/> it starts at once.</summary>
    public static IReadOnlyList<AutostartStep> WindowsInstallCommands(string taskName, string taskFile, bool start)
    {
        var commands = new List<AutostartStep> { new(["schtasks", "/Create", "/TN", taskName, "/XML", taskFile, "/F"]) };
        if (start) commands.Add(new(["schtasks", "/Run", "/TN", taskName]));
        return commands;
    }

    /// <summary>Ends the running instance (if any) and deletes the task.</summary>
    public static IReadOnlyList<AutostartStep> WindowsRemoveCommands(string taskName) =>
        [new(["schtasks", "/End", "/TN", taskName], MayFail: true), new(["schtasks", "/Delete", "/TN", taskName, "/F"])];

    /// <summary>The registered task as XML (exit code 0 when it exists).</summary>
    public static AutostartStep WindowsQueryCommand(string taskName) => new(["schtasks", "/Query", "/TN", taskName, "/XML"], MayFail: true);

    // ------------------------------------------------------------------------------------------------------------- macOS

    /// <summary>The LaunchAgent file: <c>~/Library/LaunchAgents/local.contextindex.agent.plist</c>, or in <c>/Library/LaunchAgents</c> for every user.</summary>
    public static string LaunchAgentPath(string home, bool allUsers) =>
        (allUsers ? GlobalLaunchAgentDirectory : home.TrimEnd('/') + "/Library/LaunchAgents") + "/" + LaunchAgentLabel + ".plist";

    /// <summary>The LaunchAgent for this installation: the template with the agent executable as the program (XML-escaped; no shell involved).</summary>
    public static string RenderLaunchAgent(string template, string executable)
    {
        RequirePosixPath(executable, "agent executable", allowSpaces: true);
        using var reader = XmlReader.Create(new StringReader(template), new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null });
        var document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        var dict = document.Root?.Element("dict") ?? throw new InvalidOperationException("The LaunchAgent template has no top-level dict.");
        var arguments = PlistValue(dict, "ProgramArguments").Elements("string").ToList();
        arguments[0].Value = executable;
        if (document.DocumentType is { InternalSubset: "" } doctype) doctype.InternalSubset = null;
        var nodes = document.Nodes().Where(n => n is not XText).Select(n => n.ToString(SaveOptions.DisableFormatting));
        return $"{document.Declaration}\n{string.Join('\n', nodes)}\n".ReplaceLineEndings("\n");
    }

    /// <summary>The program of a LaunchAgent file (the first ProgramArguments entry), or null.</summary>
    public static string? LaunchAgentExecutable(string plist)
    {
        try
        {
            using var reader = XmlReader.Create(new StringReader(plist), new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null });
            var dict = XDocument.Load(reader).Root?.Element("dict");
            return dict is null ? null : PlistValue(dict, "ProgramArguments").Elements("string").FirstOrDefault()?.Value;
        }
        catch (Exception ex) when (ex is XmlException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Loads the user's LaunchAgent into the user's GUI domain (RunAtLoad starts it); an older copy is unloaded first. Without
    /// <paramref name="start"/> nothing is called: launchd loads it at the next sign-in.
    /// </summary>
    public static IReadOnlyList<AutostartStep> LaunchdInstallCommands(string uid, string plistPath, bool start) => start
        ? [new(["launchctl", "bootout", $"gui/{uid}/{LaunchAgentLabel}"], MayFail: true), new(["launchctl", "bootstrap", $"gui/{uid}", plistPath])]
        : [];

    /// <summary>Unloads (stops) the user's LaunchAgent; the file is removed afterwards.</summary>
    public static IReadOnlyList<AutostartStep> LaunchdRemoveCommands(string uid) =>
        [new(["launchctl", "bootout", $"gui/{uid}/{LaunchAgentLabel}"], MayFail: true)];

    /// <summary>Whether the LaunchAgent is loaded in the user's GUI domain (exit code 0).</summary>
    public static AutostartStep LaunchdQueryCommand(string uid) => new(["launchctl", "print", $"gui/{uid}/{LaunchAgentLabel}"], MayFail: true);

    // ------------------------------------------------------------------------------------------------------------- Linux

    /// <summary>The unit file: <c>$XDG_CONFIG_HOME/systemd/user/contextindex-agent.service</c>, or in <c>/etc/systemd/user</c> for every user.</summary>
    public static string SystemdUnitPath(string configHome, bool allUsers) =>
        (allUsers ? GlobalSystemdUserDirectory : configHome.TrimEnd('/') + "/systemd/user") + "/" + SystemdUnitName;

    /// <summary>The unit for this installation: the template with the agent executable in ExecStart.</summary>
    public static string RenderSystemdUnit(string template, string executable)
    {
        RequirePosixPath(executable, "agent executable", allowSpaces: false);
        var output = new StringBuilder();
        foreach (var line in template.ReplaceLineEndings("\n").Split('\n'))
            output.Append(line.StartsWith("ExecStart=", StringComparison.Ordinal) ? "ExecStart=" + executable + " " + string.Join(' ', RunArguments) : line).Append('\n');
        return output.ToString().TrimEnd('\n') + "\n";
    }

    /// <summary>The program of a unit file (the first word of ExecStart), or null.</summary>
    public static string? SystemdUnitExecutable(string unit) =>
        unit.ReplaceLineEndings("\n").Split('\n').FirstOrDefault(l => l.StartsWith("ExecStart=", StringComparison.Ordinal))?["ExecStart=".Length..]
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();

    /// <summary>
    /// Enables the unit for the current user (and starts it with <paramref name="start"/>), or for every user (<c>systemctl --global</c>; it
    /// starts at each user's next sign-in).
    /// </summary>
    public static IReadOnlyList<AutostartStep> SystemdInstallCommands(bool allUsers, bool start) => allUsers
        ? [new(["systemctl", "--global", "enable", SystemdUnitName])]
        : [new(["systemctl", "--user", "daemon-reload"]), new(start ? ["systemctl", "--user", "enable", "--now", SystemdUnitName] : ["systemctl", "--user", "enable", SystemdUnitName])];

    /// <summary>Disables (and for the current user stops) the unit; the file is removed afterwards.</summary>
    public static IReadOnlyList<AutostartStep> SystemdRemoveCommands(bool allUsers) => allUsers
        ? [new(["systemctl", "--global", "disable", SystemdUnitName], MayFail: true)]
        : [new(["systemctl", "--user", "disable", "--now", SystemdUnitName], MayFail: true)];

    /// <summary>Reloads the user's units after the file was removed.</summary>
    public static AutostartStep SystemdReloadCommand() => new(["systemctl", "--user", "daemon-reload"], MayFail: true);

    /// <summary>Whether the unit is enabled (prints <c>enabled</c>) and, for the current user, active (prints <c>active</c>).</summary>
    public static AutostartStep SystemdEnabledCommand(bool allUsers) =>
        new(["systemctl", allUsers ? "--global" : "--user", "is-enabled", SystemdUnitName], MayFail: true);

    public static AutostartStep SystemdActiveCommand() => new(["systemctl", "--user", "is-active", SystemdUnitName], MayFail: true);

    /// <summary>
    /// The tray icon's autostart entry: <c>$XDG_CONFIG_HOME/autostart</c>, or <c>/etc/xdg/autostart</c> for every user. The desktop starts it,
    /// because the user unit starts before DISPLAY or WAYLAND_DISPLAY is set.
    /// </summary>
    public static string TrayEntryPath(string configHome, bool allUsers) => (allUsers ? "/etc/xdg" : configHome.TrimEnd('/')) + "/autostart/" + TrayEntryName;

    /// <summary>The autostart entry for this installation: the template with the agent executable in TryExec and Exec.</summary>
    public static string RenderTrayEntry(string template, string executable)
    {
        RequirePosixPath(executable, "agent executable", allowSpaces: false);
        // Exec is quoted; of the characters the unit check lets through, only the backtick needs an escape inside the quotes.
        var quoted = "\"" + executable.Replace("`", "\\\\`", StringComparison.Ordinal) + "\"";
        var output = new StringBuilder();
        foreach (var line in template.ReplaceLineEndings("\n").Split('\n'))
            output.Append(line.StartsWith("TryExec=", StringComparison.Ordinal) ? "TryExec=" + executable
                : line.StartsWith("Exec=", StringComparison.Ordinal) ? "Exec=" + quoted + " tray" : line).Append('\n');
        return output.ToString().TrimEnd('\n') + "\n";
    }

    // ------------------------------------------------------------------------------------------------------------- checks

    /// <summary>A Windows security identifier (<c>S-1-…</c>, digits and hyphens).</summary>
    public static string RequireSid(string sid)
    {
        if (sid.Length is < 5 or > 184 || !sid.StartsWith("S-1-", StringComparison.Ordinal) || !sid.All(c => char.IsAsciiDigit(c) || c is '-' or 'S'))
            throw new ArgumentException($"'{sid}' is not a security identifier (S-1-…).");
        return sid;
    }

    private static string QuoteArgument(string argument)
    {
        if (argument.Any(c => char.IsControl(c) || c == '"')) throw new ArgumentException($"The argument '{argument}' contains quotes or control characters.");
        // A backslash before the closing quote would escape it: doubled it stands for itself.
        return argument.Any(char.IsWhiteSpace) ? "\"" + argument + (argument.EndsWith('\\') ? "\\" : "") + "\"" : argument;
    }

    private static void RequireWindowsPath(string path, string what)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) && !(path.Length > 2 && path[1] == ':' && path[2] == '\\'))
            throw new ArgumentException($"The {what} must be an absolute path: '{path}'.");
        if (path.Any(c => char.IsControl(c) || c == '"')) throw new ArgumentException($"The {what} '{path}' contains quotes or control characters.");
    }

    /// <summary>
    /// An absolute POSIX path without control characters; for a unit file also without the characters systemd would interpret (whitespace,
    /// quotes, %, $, \ and ;).
    /// </summary>
    private static void RequirePosixPath(string path, string what, bool allowSpaces)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.StartsWith('/')) throw new ArgumentException($"The {what} must be an absolute path: '{path}'.");
        if (path.Any(char.IsControl)) throw new ArgumentException($"The {what} '{path}' contains control characters.");
        if (!allowSpaces && path.Any(c => char.IsWhiteSpace(c) || c is '"' or '\'' or '%' or '$' or '\\' or ';'))
            throw new ArgumentException($"The {what} '{path}' contains characters a systemd unit would interpret (whitespace, quotes, %, $, \\ or ;); " +
                                        "install the agent in a folder without them (for example ~/.local/bin).");
    }

    private static XElement Child(XElement parent, XName name) =>
        parent.Element(name) ?? throw new InvalidOperationException($"The template has no {name.LocalName} in {parent.Name.LocalName}.");

    private static XElement PlistValue(XElement dict, string key) =>
        dict.Elements("key").FirstOrDefault(k => k.Value == key)?.ElementsAfterSelf().FirstOrDefault()
        ?? throw new InvalidOperationException($"The property list has no key '{key}'.");
}
