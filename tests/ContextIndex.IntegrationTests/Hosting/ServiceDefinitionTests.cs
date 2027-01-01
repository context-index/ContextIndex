// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using System.Xml.Linq;
using ContextIndex.Infrastructure.Hosting;

namespace ContextIndex.IntegrationTests.Hosting;

/// <summary>
/// The operating-system service definitions (docs/DEPLOYMENT.md, "Running as a service"): which data directory a service uses and
/// when it warns about it, the sc.exe calls of <c>contextindex service install</c>, and the systemd unit generated from
/// contrib/systemd/contextindex.service.
/// </summary>
public sealed class ServiceDefinitionTests : IDisposable
{
    private readonly string temp = TestPaths.NewTempDirectory("ci-service-");

    // ------------------------------------------------------------------------------------------------------------- data directory

    [Theory]
    [InlineData(null, null, false)]
    [InlineData("", "  ", false)]
    [InlineData("/srv/contextindex", null, true)]
    [InlineData(null, "/srv/contextindex", true)]
    public void A_data_directory_is_configured_by_ContextIndex_DataDirectory_or_CONTEXTINDEX_DATA(string? configured, string? variable, bool expected) =>
        Assert.Equal(expected, ServiceDefinition.DataDirectoryConfigured(configured, variable));

    [Fact]
    public void No_notice_outside_a_service_or_with_a_configured_data_directory()
    {
        Assert.Null(ServiceDefinition.DataDirectoryNotice(ServiceManager.None, configured: false, temp, databaseExists: false));
        Assert.Null(ServiceDefinition.DataDirectoryNotice(ServiceManager.WindowsService, configured: true, temp, databaseExists: false));
        Assert.Null(ServiceDefinition.DataDirectoryNotice(ServiceManager.Systemd, configured: true, temp, databaseExists: true));
    }

    [Theory]
    [InlineData(ServiceManager.WindowsService, @"%LOCALAPPDATA%\ContextIndex")]
    [InlineData(ServiceManager.Systemd, "~/.local/share/contextindex")]
    public void A_service_on_the_account_default_explains_that_it_is_not_the_users_installation(ServiceManager manager, string interactive)
    {
        var fresh = ServiceDefinition.DataDirectoryNotice(manager, configured: false, temp, databaseExists: false)!;
        Assert.Contains(temp, fresh, StringComparison.Ordinal);
        Assert.Contains("new, empty installation", fresh, StringComparison.Ordinal);
        Assert.Contains(interactive, fresh, StringComparison.Ordinal);
        Assert.Contains("ContextIndex__DataDirectory", fresh, StringComparison.Ordinal);
        var existing = ServiceDefinition.DataDirectoryNotice(manager, configured: false, temp, databaseExists: true)!;
        Assert.Contains("already contains a database", existing, StringComparison.Ordinal);
        Assert.DoesNotContain("new, empty", existing, StringComparison.Ordinal);
    }

    [Fact]
    public void An_installation_is_a_SQLite_database_or_a_database_json()
    {
        Assert.False(ServiceDefinition.ContainsInstallation(temp));
        File.WriteAllText(Path.Combine(temp, "database.json"), "{}");
        Assert.True(ServiceDefinition.ContainsInstallation(temp));
        File.Delete(Path.Combine(temp, "database.json"));
        File.WriteAllText(Path.Combine(temp, "contextindex.db"), "");
        Assert.True(ServiceDefinition.ContainsInstallation(temp));
    }

    [Fact]
    public void The_service_data_directory_is_machine_wide_and_never_the_interactive_default()
    {
        var service = ServiceDefinition.DefaultServiceDataDirectory();
        if (OperatingSystem.IsWindows())
            Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ContextIndex"), service, ignoreCase: true);
        else if (OperatingSystem.IsMacOS())
            Assert.Equal("/Library/Application Support/ContextIndex", service);
        else
            Assert.Equal("/var/lib/contextindex", service);
        Assert.NotEqual(ServiceDefinition.InteractiveDataDirectory(), service);
    }

    // ------------------------------------------------------------------------------------------------------------- Windows

    [Theory]
    [InlineData(null, "LocalService", @"NT AUTHORITY\LocalService", "S-1-5-19")]
    [InlineData("localservice", "LocalService", @"NT AUTHORITY\LocalService", "S-1-5-19")]
    [InlineData(@"NT AUTHORITY\NetworkService", "NetworkService", @"NT AUTHORITY\NetworkService", "S-1-5-20")]
    [InlineData("LocalSystem", "LocalSystem", "LocalSystem", "S-1-5-18")]
    public void Windows_service_accounts(string? value, string name, string objectName, string sid)
    {
        var account = ServiceDefinition.ParseWindowsAccount(value);
        Assert.Equal((name, objectName, sid), (account.Name, account.ObjectName, account.Sid));
    }

    [Fact]
    public void User_accounts_are_refused_with_the_way_to_set_them()
    {
        var error = Assert.Throws<ArgumentException>(() => ServiceDefinition.ParseWindowsAccount(@".\alice"));
        Assert.Contains("services.msc", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Install_registers_a_delayed_automatic_service_with_recovery_actions()
    {
        var exe = @"C:\Program Files\ContextIndex\web\ContextIndex.Web.exe";
        var commands = ServiceDefinition.WindowsInstallCommands("ContextIndex", exe, ServiceDefinition.LocalService);
        Assert.Equal(
            ["create", "ContextIndex", "binPath=", "\"" + exe + "\"", "start=", "delayed-auto", "obj=", @"NT AUTHORITY\LocalService",
             "DisplayName=", "ContextIndex", "password=", ""],
            commands[0]);
        Assert.Equal(["description", "ContextIndex", ServiceDefinition.Description], commands[1]);
        Assert.Equal(["failure", "ContextIndex", "reset=", "86400", "actions=", "restart/5000/restart/30000/restart/60000"], commands[2]);
        // Recovery also after a stop with an error exit code: how a restart requested by the first-run setup ends.
        Assert.Equal(["failureflag", "ContextIndex", "1"], commands[3]);
        Assert.Equal(4, commands.Count);
    }

    [Fact]
    public void LocalSystem_needs_no_password_and_other_names_show_in_the_display_name()
    {
        var create = ServiceDefinition.WindowsInstallCommands("ContextIndexTest", @"C:\ci\web\ContextIndex.Web.exe", ServiceDefinition.LocalSystem)[0];
        Assert.DoesNotContain("password=", create);
        Assert.Equal("ContextIndex (ContextIndexTest)", create[create.ToList().IndexOf("DisplayName=") + 1]);
    }

    [Fact]
    public void The_service_environment_sets_the_data_directory() =>
        Assert.Equal([@"ContextIndex__DataDirectory=C:\ProgramData\ContextIndex"], ServiceDefinition.WindowsServiceEnvironment(@"C:\ProgramData\ContextIndex"));

    [Theory]
    [InlineData("ContextIndex", true)]
    [InlineData("ContextIndex-Test_2.x", true)]
    [InlineData("", false)]
    [InlineData("Context Index", false)]
    [InlineData("ci/../x", false)]
    [InlineData("a\"b", false)]
    public void Service_names(string name, bool valid)
    {
        if (valid) ServiceDefinition.ValidateServiceName(name);
        else Assert.Throws<ArgumentException>(() => ServiceDefinition.ValidateServiceName(name));
    }

    // ------------------------------------------------------------------------------------------------------------- Windows: server tray autostart

    [Fact]
    public void The_embedded_tray_task_template_is_the_contrib_sample()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Repository sources not available.");
        var contrib = File.ReadAllText(Path.Combine(root!, "contrib", "windows-service", "contextindex-server-tray.task.xml")).ReplaceLineEndings("\n");
        Assert.Equal(contrib, ServiceDefinition.TrayTaskTemplate());
    }

    [Fact]
    public void The_tray_task_runs_for_every_signed_in_user_without_a_console_window()
    {
        var xml = ServiceDefinition.TrayTaskTemplate();
        Assert.Contains("<GroupId>S-1-5-32-545</GroupId>", xml, StringComparison.Ordinal);
        Assert.Contains("<LogonTrigger>", xml, StringComparison.Ordinal);
        Assert.Contains("conhost.exe", xml, StringComparison.Ordinal);
        Assert.Contains("--headless", xml, StringComparison.Ordinal);
    }

    [Fact]
    public void A_rendered_tray_task_runs_the_cli_through_conhost_headless()
    {
        var xml = ServiceDefinition.RenderTrayTask(ServiceDefinition.TrayTaskTemplate(), @"C:\Program Files\ContextIndex\cli\contextindex.exe",
            @"C:\Windows\System32\conhost.exe");
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n", xml, StringComparison.Ordinal);
        Assert.Contains(@"<Command>C:\Windows\System32\conhost.exe</Command>", xml, StringComparison.Ordinal);
        Assert.Contains(@"<Arguments>--headless ""C:\Program Files\ContextIndex\cli\contextindex.exe"" tray</Arguments>", xml, StringComparison.Ordinal);
        // The comments (the "by hand" instructions) are not part of the installed task.
        Assert.DoesNotContain("Register-ScheduledTask", xml, StringComparison.Ordinal);
        var bytes = ServiceDefinition.TrayTaskFileBytes(xml);
        Assert.Equal(Encoding.Unicode.GetPreamble(), bytes[..2]);
        Assert.Equal(xml, Encoding.Unicode.GetString(bytes[2..]));
    }

    [Theory]
    [InlineData(@"cli\contextindex.exe")]
    [InlineData(@"C:\cli\""contextindex.exe")]
    public void Paths_a_scheduled_task_would_misread_are_refused(string executable) =>
        Assert.Throws<ArgumentException>(() => ServiceDefinition.RenderTrayTask(ServiceDefinition.TrayTaskTemplate(), executable, @"C:\Windows\System32\conhost.exe"));

    [Fact]
    public void Install_registers_the_task_and_runs_it_once_unless_told_not_to()
    {
        Assert.Equal(
        [
            "/Create /TN \"ContextIndex Server Tray\" /XML C:\\task.xml /F",
            "/Run /TN \"ContextIndex Server Tray\"",
        ], ServiceDefinition.TrayAutostartInstallCommands(@"C:\task.xml").Select(ServiceDefinition.Display));
        Assert.Equal(
        [
            "/Create /TN \"ContextIndex Server Tray\" /XML C:\\task.xml /F",
        ], ServiceDefinition.TrayAutostartInstallCommands(@"C:\task.xml", start: false).Select(ServiceDefinition.Display));
    }

    [Fact]
    public void Untrusted_write_access_is_flagged_only_for_an_allow_rule_granting_write_outside_the_trusted_sids()
    {
        const string system = "S-1-5-18", administrators = "S-1-5-32-544", trustedInstaller = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
        const string personalUser = "S-1-5-21-1111111111-2222222222-3333333333-1001", everyone = "S-1-1-0";
        // Only SYSTEM, Administrators and TrustedInstaller, even with full control: trusted.
        Assert.False(ServiceDefinition.HasUntrustedWriteAccess(
        [
            new(system, Write: true, Allow: true), new(administrators, Write: true, Allow: true), new(trustedInstaller, Write: true, Allow: true),
        ]));
        // A read-only grant to anyone else: still trusted (no write access granted).
        Assert.False(ServiceDefinition.HasUntrustedWriteAccess([new(everyone, Write: false, Allow: true)]));
        // A write grant to a personal account or Everyone: untrusted, even alongside the trusted ones.
        Assert.True(ServiceDefinition.HasUntrustedWriteAccess([new(system, Write: true, Allow: true), new(personalUser, Write: true, Allow: true)]));
        Assert.True(ServiceDefinition.HasUntrustedWriteAccess([new(everyone, Write: true, Allow: true)]));
        // A Deny rule granting no access regardless of the mask it carries: never counts as a grant.
        Assert.False(ServiceDefinition.HasUntrustedWriteAccess([new(everyone, Write: true, Allow: false)]));
        Assert.False(ServiceDefinition.HasUntrustedWriteAccess([]));
    }

    [Fact]
    public void Removal_ends_every_running_instance_then_deletes_the_task() =>
        Assert.Equal(
        [
            "/End /TN \"ContextIndex Server Tray\"",
            "/Delete /TN \"ContextIndex Server Tray\" /F",
        ], ServiceDefinition.TrayAutostartRemoveCommands().Select(ServiceDefinition.Display));

    // ------------------------------------------------------------------------------------------------------------- systemd

    [Fact]
    public void The_embedded_unit_template_is_the_contrib_sample()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Repository sources not available.");
        var contrib = File.ReadAllText(Path.Combine(root!, "contrib", "systemd", "contextindex.service")).ReplaceLineEndings("\n");
        Assert.Equal(contrib, ServiceDefinition.SystemdUnitTemplate());
    }

    [Fact]
    public void The_sample_unit_is_a_hardened_notify_service_with_an_explicit_data_directory()
    {
        var directives = Directives(ServiceDefinition.SystemdUnitTemplate());
        foreach (var expected in new[]
                 {
                     "Type=notify", "User=contextindex", "Group=contextindex", "WorkingDirectory=/opt/contextindex/current/web",
                     "ExecStart=/opt/contextindex/current/web/ContextIndex.Web", "Environment=ContextIndex__DataDirectory=/var/lib/contextindex",
                     "Restart=on-failure", "NoNewPrivileges=yes", "ProtectSystem=strict", "ReadWritePaths=/var/lib/contextindex", "PrivateTmp=yes",
                     "StateDirectory=contextindex", "StateDirectoryMode=0700", "WantedBy=multi-user.target",
                 })
            Assert.Contains(expected, directives);
        // Settings that would hide the GPU from the chat's Vulkan backend or break the JIT stay out (documented in comments only).
        foreach (var forbidden in new[] { "PrivateDevices=", "ProtectClock=", "DevicePolicy=", "DeviceAllow=", "MemoryDenyWriteExecute=", "DynamicUser=" })
            Assert.DoesNotContain(directives, d => d.StartsWith(forbidden, StringComparison.Ordinal));
        // The stop timeout leaves room for the host's 30-second graceful shutdown.
        Assert.Contains("TimeoutStopSec=45", directives);
    }

    [Fact]
    public void A_rendered_unit_uses_the_installation_paths_and_user()
    {
        var unit = ServiceDefinition.RenderSystemdUnit(ServiceDefinition.SystemdUnitTemplate(),
            new ServiceDefinition.SystemdUnitSettings("/opt/ci/contextindex-1.2.3-linux-x64/web/ContextIndex.Web", "ci-svc", "/var/lib/contextindex"));
        var directives = Directives(unit);
        Assert.Contains("ExecStart=/opt/ci/contextindex-1.2.3-linux-x64/web/ContextIndex.Web", directives);
        Assert.Contains("WorkingDirectory=/opt/ci/contextindex-1.2.3-linux-x64/web", directives);
        Assert.Contains("User=ci-svc", directives);
        Assert.Contains("Group=ci-svc", directives);
        Assert.Contains("Environment=ContextIndex__DataDirectory=/var/lib/contextindex", directives);
        Assert.Contains("StateDirectory=contextindex", directives);
        Assert.DoesNotContain('\r', unit);
        Assert.EndsWith("WantedBy=multi-user.target\n", unit, StringComparison.Ordinal);
    }

    [Fact]
    public void Another_data_directory_replaces_the_state_directory()
    {
        var unit = ServiceDefinition.RenderSystemdUnit(ServiceDefinition.SystemdUnitTemplate(),
            new ServiceDefinition.SystemdUnitSettings("/opt/contextindex/current/web/ContextIndex.Web", "contextindex", "/srv/contextindex/"));
        var directives = Directives(unit);
        Assert.Contains("Environment=ContextIndex__DataDirectory=/srv/contextindex", directives);
        Assert.Contains("ReadWritePaths=/srv/contextindex", directives);
        Assert.DoesNotContain(directives, d => d.StartsWith("StateDirectory", StringComparison.Ordinal));
        Assert.Contains("# StateDirectory=contextindex (data directory: /srv/contextindex)", unit, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("opt/contextindex/web/ContextIndex.Web", "/var/lib/contextindex", "contextindex")]
    [InlineData("/opt/context index/web/ContextIndex.Web", "/var/lib/contextindex", "contextindex")]
    [InlineData("/opt/contextindex/web/ContextIndex.Web", "/var/lib/100%", "contextindex")]
    [InlineData("/opt/contextindex/web/ContextIndex.Web", "/var/lib/$HOME", "contextindex")]
    [InlineData("/opt/contextindex/web/ContextIndex.Web", "/", "contextindex")]
    [InlineData("/opt/contextindex/web/ContextIndex.Web", "/var/lib/contextindex", "root;rm")]
    public void Paths_and_users_a_unit_would_misread_are_refused(string executable, string data, string user) =>
        Assert.Throws<ArgumentException>(() => ServiceDefinition.RenderSystemdUnit(ServiceDefinition.SystemdUnitTemplate(),
            new ServiceDefinition.SystemdUnitSettings(executable, user, data)));

    [Fact]
    public void Setup_creates_the_user_and_the_data_directory_then_enables_the_unit()
    {
        var settings = new ServiceDefinition.SystemdUnitSettings("/opt/contextindex/current/web/ContextIndex.Web", "contextindex", "/var/lib/contextindex");
        var commands = ServiceDefinition.SystemdSetupCommands("ContextIndex", settings, "/usr/sbin/nologin", userExists: false, gpuGroups: ["render"]);
        Assert.Equal(
        [
            "useradd --system --user-group --home-dir /var/lib/contextindex --no-create-home --shell /usr/sbin/nologin contextindex",
            "usermod --append --groups render contextindex",
            "install -d -m 0700 -o contextindex -g contextindex /var/lib/contextindex",
            "systemctl daemon-reload",
            "systemctl enable --now contextindex.service",
        ], commands.Select(ServiceDefinition.Display));
        var existingUser = ServiceDefinition.SystemdSetupCommands("ContextIndex", settings, "/usr/sbin/nologin", userExists: true, gpuGroups: []);
        Assert.DoesNotContain(existingUser, c => c[0] is "useradd" or "usermod");
        // An existing user with another primary group and a data directory in its home: the missing folders there belong to the user.
        var own = new ServiceDefinition.SystemdUnitSettings("/opt/contextindex/current/web/ContextIndex.Web", "alice", "/home/alice/.local/share/contextindex", "users");
        var parents = ServiceDefinition.MissingParentsInHome("/home/alice", own.DataDirectory, path => path == "/home/alice/.local");
        Assert.Equal(["/home/alice/.local/share"], parents);
        Assert.Equal(
        [
            "install -d -m 0700 -o alice -g users /home/alice/.local/share",
            "install -d -m 0700 -o alice -g users /home/alice/.local/share/contextindex",
        ], ServiceDefinition.SystemdSetupCommands("ContextIndex", own, "/usr/sbin/nologin", userExists: true, gpuGroups: [], userOwnedParents: parents)
            .Where(c => c[0] == "install").Select(ServiceDefinition.Display));
        Assert.Contains("Group=users", Directives(ServiceDefinition.RenderSystemdUnit(ServiceDefinition.SystemdUnitTemplate(), own)));
        // --no-start: enabled for the next boot, not started now.
        var notStarted = ServiceDefinition.SystemdSetupCommands("ContextIndex", settings, "/usr/sbin/nologin", userExists: true, gpuGroups: [], start: false);
        Assert.Equal("systemctl enable contextindex.service", ServiceDefinition.Display(notStarted[^1]));
    }

    [Theory]
    [InlineData("/home/alice", "/home/alice/.local/share/contextindex", "", "/home/alice/.local|/home/alice/.local/share")]
    [InlineData("/home/alice/", "/home/alice/data", "", "")]
    [InlineData("/home/alice", "/var/lib/contextindex", "", "")]
    [InlineData("/home/alice", "/home/alicex/data/contextindex", "", "")]
    [InlineData("/", "/srv/contextindex/data", "", "")]
    [InlineData("/home/alice", "/home/alice/a/b/c", "/home/alice/a", "/home/alice/a/b")]
    public void Missing_parents_in_the_users_home(string home, string data, string existing, string expected) =>
        Assert.Equal(expected.Split('|', StringSplitOptions.RemoveEmptyEntries),
            ServiceDefinition.MissingParentsInHome(home, data, path => existing.Split('|').Contains(path)));

    [Fact]
    public void Removal_disables_the_unit_and_keeps_user_and_data() =>
        Assert.Equal(
            ["systemctl disable --now contextindex-test.service", "rm -f /etc/systemd/system/contextindex-test.service", "systemctl daemon-reload"],
            ServiceDefinition.SystemdRemoveCommands("ContextIndex-Test").Select(ServiceDefinition.Display));

    // ------------------------------------------------------------------------------------------------------------- launchd (macOS)

    [Fact]
    public void The_embedded_launchd_template_is_the_contrib_sample()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Repository sources not available.");
        var contrib = File.ReadAllText(Path.Combine(root!, "contrib", "launchd", "local.contextindex.plist")).ReplaceLineEndings("\n");
        Assert.Equal(contrib, ServiceDefinition.LaunchdPlistTemplate());
    }

    [Fact]
    public void The_launchd_sample_is_a_daemon_of_a_system_user_with_an_explicit_data_directory()
    {
        var plist = LoadPlist(ServiceDefinition.LaunchdPlistTemplate());
        var dict = plist.Root!.Element("dict")!;
        Assert.Equal("local.contextindex", Value(dict, "Label").Value);
        Assert.Equal("/opt/contextindex/current/web/ContextIndex.Web", Value(dict, "ProgramArguments").Elements("string").Single().Value);
        Assert.Equal("/opt/contextindex/current/web", Value(dict, "WorkingDirectory").Value);
        Assert.Equal("_contextindex", Value(dict, "UserName").Value);
        Assert.Equal("_contextindex", Value(dict, "GroupName").Value);
        Assert.Equal("/Library/Application Support/ContextIndex", Value(Value(dict, "EnvironmentVariables"), "ContextIndex__DataDirectory").Value);
        Assert.StartsWith("/opt/homebrew/bin:", Value(Value(dict, "EnvironmentVariables"), "PATH").Value, StringComparison.Ordinal);
        Assert.Equal("63", Value(dict, "Umask").Value);
        Assert.Equal("true", Value(dict, "RunAtLoad").Name.LocalName);
        // Restarted after a crash or a non-zero exit (75 after an in-app update), not after a regular stop.
        Assert.Equal("false", Value(Value(dict, "KeepAlive"), "SuccessfulExit").Name.LocalName);
        Assert.Equal("45", Value(dict, "ExitTimeOut").Value);
        Assert.Equal("/Library/Logs/ContextIndex/contextindex.log", Value(dict, "StandardOutPath").Value);
        Assert.Equal("/Library/Logs/ContextIndex/contextindex.log", Value(dict, "StandardErrorPath").Value);
    }

    [Fact]
    public void A_rendered_daemon_uses_the_installation_paths_and_user_and_escapes_them()
    {
        var settings = new ServiceDefinition.LaunchdSettings("local.contextindex-test", "/opt/ci & co/contextindex-1.2.3-osx-arm64/web/ContextIndex.Web",
            "ci-svc", "staff", "/Users/ci/Library/Application Support/<ContextIndex>/", "/Library/Logs/ContextIndex/contextindex-test.log");
        var rendered = ServiceDefinition.RenderLaunchdPlist(ServiceDefinition.LaunchdPlistTemplate(), settings);
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!-- Copyright", rendered, StringComparison.Ordinal);
        Assert.Contains("\n<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n", rendered, StringComparison.Ordinal);
        Assert.Contains("/opt/ci &amp; co/", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', rendered);
        Assert.EndsWith("</plist>\n", rendered, StringComparison.Ordinal);
        var dict = LoadPlist(rendered).Root!.Element("dict")!;
        Assert.Equal("local.contextindex-test", Value(dict, "Label").Value);
        Assert.Equal(settings.WebExecutable, Value(dict, "ProgramArguments").Elements("string").Single().Value);
        Assert.Equal("/opt/ci & co/contextindex-1.2.3-osx-arm64/web", Value(dict, "WorkingDirectory").Value);
        Assert.Equal("ci-svc", Value(dict, "UserName").Value);
        Assert.Equal("staff", Value(dict, "GroupName").Value);
        Assert.Equal("/Users/ci/Library/Application Support/<ContextIndex>",
            ServiceDefinition.LaunchdValue(rendered, "ContextIndex__DataDirectory", "EnvironmentVariables"));
        Assert.Equal(settings.LogFile, Value(dict, "StandardErrorPath").Value);
        Assert.Equal("ci-svc", ServiceDefinition.LaunchdValue(rendered, "UserName"));
        Assert.Null(ServiceDefinition.LaunchdValue(rendered, "Missing"));
        Assert.Null(ServiceDefinition.LaunchdValue("bplist00 binary", "UserName"));
    }

    [Theory]
    [InlineData("opt/contextindex/web/ContextIndex.Web", "/Library/Application Support/ContextIndex", "_contextindex")]
    [InlineData("/opt/contextindex/web/ContextIndex.Web", "/", "_contextindex")]
    [InlineData("/opt/contextindex/web/ContextIndex.Web", "/var/ci\ndata", "_contextindex")]
    [InlineData("/opt/contextindex/web/ContextIndex.Web", "/Library/Application Support/ContextIndex", "root;rm")]
    public void Paths_and_users_a_daemon_would_misread_are_refused(string executable, string data, string user) =>
        Assert.Throws<ArgumentException>(() => ServiceDefinition.RenderLaunchdPlist(ServiceDefinition.LaunchdPlistTemplate(),
            new ServiceDefinition.LaunchdSettings("local.contextindex", executable, user, user, data, "/Library/Logs/ContextIndex/contextindex.log")));

    [Theory]
    [InlineData("ContextIndex", "local.contextindex", "/Library/LaunchDaemons/local.contextindex.plist", "/Library/Logs/ContextIndex/contextindex.log")]
    [InlineData("ContextIndex-Test", "local.contextindex-test", "/Library/LaunchDaemons/local.contextindex-test.plist", "/Library/Logs/ContextIndex/contextindex-test.log")]
    public void Launchd_names(string name, string label, string plist, string log)
    {
        Assert.Equal(label, ServiceDefinition.LaunchdLabel(name));
        Assert.Equal(plist, ServiceDefinition.LaunchdPlistPath(name));
        Assert.Equal(log, ServiceDefinition.LaunchdLogFile(name));
        Assert.Throws<ArgumentException>(() => ServiceDefinition.LaunchdLabel("../x"));
    }

    [Fact]
    public void Launchctl_print_shows_the_state_process_and_last_exit_code()
    {
        const string running = "system/local.contextindex = {\n\tactive count = 1\n\tpath = /Library/LaunchDaemons/local.contextindex.plist\n\tstate = running\n\n" +
                               "\tprogram = /opt/contextindex/current/web/ContextIndex.Web\n\tpid = 48213\n\tlast exit code = (never exited)\n" +
                               "\tendpoints = {\n\t\tstate = active\n\t}\n}\n";
        Assert.Equal(new ServiceDefinition.LaunchdJobState("running", "48213", "(never exited)"), ServiceDefinition.ParseLaunchctlPrint(running));
        Assert.Equal(new ServiceDefinition.LaunchdJobState("not running", null, "75"),
            ServiceDefinition.ParseLaunchctlPrint("system/local.contextindex = {\n\tstate = not running\n\tlast exit code = 75\n}\n"));
        Assert.Equal("unknown", ServiceDefinition.ParseLaunchctlPrint("").State);
    }

    [Fact]
    public void A_new_system_user_gets_the_highest_id_below_500_free_for_user_and_group()
    {
        var users = ServiceDefinition.ParseDsclIds("_www                     70\n_postgres  216\nnobody -2\nalice 501\nci 499\n");
        Assert.Equal([-2, 70, 216, 499, 501], users.Order());
        var groups = ServiceDefinition.ParseDsclIds("staff 20\nci 498\n_odd\n");
        Assert.Equal(497, ServiceDefinition.FreeMacOsSystemId(users, groups));
        Assert.Throws<InvalidOperationException>(() => ServiceDefinition.FreeMacOsSystemId(Enumerable.Range(200, 300).ToHashSet(), new HashSet<int>()));
    }

    [Fact]
    public void Setup_creates_the_hidden_user_and_the_folders_then_enables_and_loads_the_daemon()
    {
        var settings = new ServiceDefinition.LaunchdSettings("local.contextindex", "/opt/contextindex/current/web/ContextIndex.Web", "_contextindex",
            "_contextindex", "/Library/Application Support/ContextIndex", "/Library/Logs/ContextIndex/contextindex.log");
        var commands = ServiceDefinition.LaunchdSetupCommands(settings, "/Library/LaunchDaemons/local.contextindex.plist", newUserId: 497);
        Assert.Equal(
        [
            "dscl . -create /Groups/_contextindex",
            "dscl . -create /Groups/_contextindex PrimaryGroupID 497",
            "dscl . -create /Groups/_contextindex RealName \"ContextIndex service\"",
            "dscl . -create /Groups/_contextindex Password \"*\"",
            "dscl . -create /Users/_contextindex",
            "dscl . -create /Users/_contextindex UniqueID 497",
            "dscl . -create /Users/_contextindex PrimaryGroupID 497",
            "dscl . -create /Users/_contextindex UserShell /usr/bin/false",
            "dscl . -create /Users/_contextindex NFSHomeDirectory \"/Library/Application Support/ContextIndex\"",
            "dscl . -create /Users/_contextindex RealName \"ContextIndex service\"",
            "dscl . -create /Users/_contextindex Password \"*\"",
            "dscl . -create /Users/_contextindex IsHidden 1",
            "install -d -m 0700 -o _contextindex -g _contextindex \"/Library/Application Support/ContextIndex\"",
            "install -d -m 0755 -o root -g wheel /Library/Logs/ContextIndex",
            "install -m 0600 -o _contextindex -g _contextindex /dev/null /Library/Logs/ContextIndex/contextindex.log",
            "launchctl enable system/local.contextindex",
            "launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist",
        ], commands.Select(ServiceDefinition.Display));
        // The arguments themselves are not quoted (no shell runs them).
        Assert.Contains(commands, c => c.Contains("*") && c.Contains("Password"));
        // Nothing the service user owns lies on the path to the log file: root's folder, the user's file (no link it could plant).
        Assert.DoesNotContain(commands, c => c[0] == "install" && c.Contains("-d") && c[^1] == "/Library/Logs/ContextIndex" && c.Contains("_contextindex"));
        Assert.Contains(commands, c => c[0] == "install" && !c.Contains("-d") && c[^2] == "/dev/null" && c[^1] == settings.LogFile && c.Contains("0600"));
        // An existing user in its home: no dscl, its missing folders belong to it; --no-start: enabled for the next boot only.
        var own = settings with { User = "alice", Group = "staff", DataDirectory = "/Users/alice/Library/Application Support/ContextIndex" };
        var existing = ServiceDefinition.LaunchdSetupCommands(own, "/Library/LaunchDaemons/local.contextindex.plist", newUserId: null, start: false,
            userOwnedParents: ["/Users/alice/Library/Application Support"]);
        Assert.DoesNotContain(existing, c => c[0] == "dscl");
        Assert.Equal("install -d -m 0700 -o alice -g staff \"/Users/alice/Library/Application Support\"", ServiceDefinition.Display(existing[0]));
        Assert.Equal("launchctl enable system/local.contextindex", ServiceDefinition.Display(existing[^1]));
    }

    [Fact]
    public void Removal_unloads_the_daemon_and_keeps_user_data_and_log() =>
        Assert.Equal(["launchctl bootout system/local.contextindex-test", "rm -f /Library/LaunchDaemons/local.contextindex-test.plist"],
            ServiceDefinition.LaunchdRemoveCommands("ContextIndex-Test").Select(ServiceDefinition.Display));

    private static XDocument LoadPlist(string plist)
    {
        using var reader = System.Xml.XmlReader.Create(new StringReader(plist),
            new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null });
        return XDocument.Load(reader);
    }

    /// <summary>The value element after a key of a property list dict.</summary>
    private static XElement Value(XElement dict, string key) => dict.Elements("key").Single(k => k.Value == key).ElementsAfterSelf().First();

    /// <summary>The active directives of a unit (comments and blank lines removed).</summary>
    private static List<string> Directives(string unit) =>
        unit.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#') && !l.StartsWith('[')).ToList();

    public void Dispose() => TestPaths.TryDeleteDirectory(temp);
}
