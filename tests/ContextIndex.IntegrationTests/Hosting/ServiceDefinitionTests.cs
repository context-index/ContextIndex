// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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

    [Fact]
    public void The_launchd_sample_is_a_property_list_with_an_explicit_data_directory()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Repository sources not available.");
        using var reader = System.Xml.XmlReader.Create(Path.Combine(root!, "contrib", "launchd", "local.contextindex.plist"),
            new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null });
        var plist = XDocument.Load(reader);
        var keys = plist.Descendants("key").Select(k => k.Value).ToList();
        foreach (var key in new[] { "Label", "ProgramArguments", "WorkingDirectory", "ContextIndex__DataDirectory", "RunAtLoad", "KeepAlive" })
            Assert.Contains(key, keys);
        var label = plist.Descendants("key").First(k => k.Value == "Label").ElementsAfterSelf().First().Value;
        Assert.Equal("local.contextindex", label);
    }

    /// <summary>The active directives of a unit (comments and blank lines removed).</summary>
    private static List<string> Directives(string unit) =>
        unit.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#') && !l.StartsWith('[')).ToList();

    public void Dispose() => TestPaths.TryDeleteDirectory(temp);
}
