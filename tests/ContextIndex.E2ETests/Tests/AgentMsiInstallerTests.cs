// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using System.Text.Json.Nodes;
using ContextIndex.Core.Security;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The agent's Windows Installer package (ticket P2-02) on the real system: the real web host on a loopback port and the package of
/// <c>CONTEXTINDEX_AGENT_MSI</c> (the upgrade test: <c>CONTEXTINDEX_AGENT_MSI_UPGRADE</c>, the same files with a higher version).
/// Per user (the default, no elevation): a silent install with <c>SERVER_URL</c>, <c>ENROLL_CODE</c> and <c>DEVICE_NAME</c> enrolls the
/// device with the installer code (the code is not in the verbose installer log), registers the user's logon task and starts the agent; the
/// upgrade keeps the enrollment and the settings; the uninstall signs the device out (revoked on the server) and removes the token, the task,
/// the program files and the installer settings. Per machine (<c>ALLUSERS=1</c>, elevated): a locked <c>contextindex-agent.json</c> next to the
/// package becomes the locked machine configuration and the task starts the agent for every user.
/// Workflow <c>installer-agent-msi.yml</c> runs it on windows-latest; it changes the signed-in user's profile, so it never runs by default.
/// </summary>
[SupportedOSPlatform("windows")] // every test is skipped elsewhere
public sealed class AgentMsiInstallerTests(ITestOutputHelper output)
{
    private const string Password = "Correct-Horse-Battery-9";
    private const string Folder = "ContextIndex Agent";
    private const string MachineTaskName = "ContextIndex Agent";

    [Fact]
    public async Task A_per_user_install_enrolls_with_the_installer_code_survives_an_upgrade_and_the_uninstall_signs_the_device_out()
    {
        var package = Package("CONTEXTINDEX_AGENT_MSI");
        var upgrade = Environment.GetEnvironmentVariable("CONTEXTINDEX_AGENT_MSI_UPGRADE") is { Length: > 0 } u ? Path.GetFullPath(u) : null;
        await using var server = await StartServerAsync();
        var (_, scope) = await UserAsync(server, "alice");
        var code = await InstallerCodeAsync(server, scope);
        var installDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Folder);
        var executable = Path.Combine(installDirectory, "contextindex-agent.exe");
        var state = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Folder);
        var taskName = $"ContextIndex Agent ({WindowsIdentity.GetCurrent().User!.Value})";
        try
        {
            // ---- Install silently with the public properties.
            var log = await MsiAsync(server, "/i", package, "install", $"SERVER_URL={server.BaseUrl}", $"ENROLL_CODE={code}", "DEVICE_NAME=e2e-msi");
            Assert.False(File.ReadAllText(log).Contains(code, StringComparison.OrdinalIgnoreCase), "the enrollment code is in the installer log");
            Assert.True(File.Exists(executable), $"{executable} was not installed");
            var device = Assert.Single(await DevicesAsync(server, scope));
            Assert.Equal("e2e-msi", device.Name);
            Assert.Equal(AgentEnrollmentMethods.Installer, device.EnrolledVia);
            Assert.True(File.Exists(Path.Combine(state, "device-token.dpapi")), "no device token");
            Assert.False(File.Exists(Path.Combine(state, "pending-enrollment.dpapi")), "the enrollment is still pending");
            using (var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\ContextIndex\Agent"))
                Assert.Equal(server.BaseUrl, key?.GetValue("server") as string);
            // The link type of "Connect this computer" (enroll --link), per user in HKCU\SOFTWARE\Classes.
            using (var protocol = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Classes\contextindex-agent"))
            {
                Assert.NotNull(protocol?.GetValue("URL Protocol"));
                using var command = protocol!.OpenSubKey(@"shell\open\command");
                Assert.Equal($"\"{executable}\" enroll --link \"%1\"", command?.GetValue(null) as string, ignoreCase: true);
            }
            var status = await AgentJsonAsync(executable, 0, "autostart", "status", "--json");
            Assert.True((bool)status["installed"]!, status.ToJsonString());
            Assert.Equal(taskName, (string?)status["name"]);
            // The server comes from the installer's registry values.
            var server1 = (await AgentJsonAsync(executable, 0, "configure", "--json"))["settings"]!["server"]!;
            Assert.Equal(server.BaseUrl, (string?)server1["value"]);
            Assert.Equal("installer", (string?)server1["source"]);
            await WaitForAgentProcessAsync(executable, true);

            // ---- Upgrade: same device, same settings, the task is still there.
            if (upgrade is not null)
            {
                await MsiAsync(server, "/i", upgrade, "upgrade");
                Assert.Equal(device.Id, Assert.Single(await DevicesAsync(server, scope)).Id);
                Assert.True((bool)(await AgentJsonAsync(executable, 0, "autostart", "status", "--json"))["installed"]!);
                using (var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\ContextIndex\Agent"))
                    Assert.Equal(server.BaseUrl, key?.GetValue("server") as string);
                await WaitForAgentProcessAsync(executable, true);
            }

            // ---- Uninstall: the device is signed out, token, task, program files and installer settings are gone.
            await MsiAsync(server, "/x", upgrade ?? package, "uninstall");
            Assert.Empty(await DevicesAsync(server, scope));
            Assert.False(File.Exists(Path.Combine(state, "device-token.dpapi")), "the device token was not removed");
            Assert.False(Directory.Exists(installDirectory), $"{installDirectory} was not removed");
            Assert.Null(Registry.CurrentUser.OpenSubKey(@"SOFTWARE\ContextIndex\Agent"));
            Assert.Null(Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Classes\contextindex-agent"));
            Assert.False(await TaskExistsAsync(taskName), $"the task {taskName} was not removed");
            await WaitForAgentProcessAsync(executable, false);
        }
        finally
        {
            await CleanUpAsync(upgrade ?? package, package);
        }
    }

    [Fact]
    public async Task A_per_machine_install_imports_the_locked_settings_next_to_the_package_and_registers_the_task_for_all_users()
    {
        var package = Package("CONTEXTINDEX_AGENT_MSI");
        Assert.SkipUnless(new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator) && Environment.IsPrivilegedProcess,
            "A per-machine install needs an elevated process.");
        await using var server = await StartServerAsync();
        var (_, scope) = await UserAsync(server, "carol");
        var code = await InstallerCodeAsync(server, scope);
        // The administrator's share: the package and the settings file beside it.
        var share = Path.Combine(server.Root, "share");
        Directory.CreateDirectory(share);
        var copy = Path.Combine(share, Path.GetFileName(package));
        File.Copy(package, copy);
        File.WriteAllText(Path.Combine(share, "contextindex-agent.json"),
            $$"""{ "server": "{{server.BaseUrl}}", "extraExcludePatterns": ["*.secret"], "locked": true }""" + "\n");
        var executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Folder, "contextindex-agent.exe");
        var machineFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Folder, "agent.json");
        try
        {
            await MsiAsync(server, "/i", copy, "machine-install", "ALLUSERS=1", $"ENROLL_CODE={code}", "DEVICE_NAME=e2e-msi-machine");
            Assert.True(File.Exists(executable), $"{executable} was not installed");
            var machine = Assert.IsType<JsonObject>(JsonNode.Parse(File.ReadAllText(machineFile)));
            Assert.True((bool?)machine["locked"], machine.ToJsonString());
            Assert.Equal(server.BaseUrl, (string?)machine["server"]);
            Assert.Equal("e2e-msi-machine", Assert.Single(await DevicesAsync(server, scope)).Name);
            Assert.True(await TaskExistsAsync(MachineTaskName), $"the task {MachineTaskName} was not registered");
            var status = await AgentJsonAsync(executable, 0, "autostart", "status", "--all-users", "--json");
            Assert.True((bool)status["installed"]!, status.ToJsonString());
            // The locked machine configuration wins over everything a user sets (source "policy").
            var configured = (await AgentJsonAsync(executable, 0, "configure", "--json"))["settings"]!;
            Assert.Equal("policy", (string?)configured["server"]!["source"]);
            Assert.Equal("policy", (string?)configured["extraExcludePatterns"]!["source"]);

            await MsiAsync(server, "/x", copy, "machine-uninstall");
            Assert.Empty(await DevicesAsync(server, scope));
            Assert.False(File.Exists(executable), $"{executable} was not removed");
            Assert.False(await TaskExistsAsync(MachineTaskName), $"the task {MachineTaskName} was not removed");
        }
        finally
        {
            await CleanUpAsync(copy, copy);
            if (File.Exists(machineFile)) File.Delete(machineFile);
        }
    }

    // ---- Helpers --------------------------------------------------------------------------------------------------------------------------

    private static string Package(string variable)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows Installer packages install on Windows only.");
        var path = Environment.GetEnvironmentVariable(variable);
        Assert.SkipWhen(string.IsNullOrEmpty(path),
            $"Set {variable} to an agent package (scripts/release/package-agent-msi.ps1) to run this test; it installs into the signed-in user's profile.");
        Assert.True(File.Exists(path), $"{variable}={path} does not exist.");
        return Path.GetFullPath(path);
    }

    private static async Task<AppServer> StartServerAsync()
    {
        var server = await AppServer.StartAsync(new AppServerOptions
        {
            Settings = new Dictionary<string, string?> { ["ContextIndex:DeploymentMode"] = "Central", ["ContextIndex:AllowInsecureHttp"] = "true" },
        });
        await server.Services.GetRequiredService<ClientAgentPolicyService>().SaveAsync(new ClientAgentPolicy { Enabled = true }, "admin", null, CancellationToken.None);
        return server;
    }

    private static async Task<(string Id, AccessScope Scope)> UserAsync(AppServer server, string name)
    {
        var id = await server.CreateUserAsync(name, Password, Roles.Reader);
        return (id, new AccessScope { IsAuthenticated = true, UserId = id, DisplayName = name });
    }

    private static async Task<string> InstallerCodeAsync(AppServer server, AccessScope scope) =>
        (await server.WithScopeAsync(sp => sp.GetRequiredService<AgentDeviceService>()
            .CreateCodeAsync(scope, null, AgentEnrollmentPurposes.Installer, null, CancellationToken.None))).Code;

    private static Task<IReadOnlyList<AgentDeviceInfo>> DevicesAsync(AppServer server, AccessScope scope) =>
        server.WithScopeAsync(sp => sp.GetRequiredService<AgentDeviceService>().ListDevicesAsync(scope, false, false, null, CancellationToken.None));

    /// <summary>Runs msiexec silently with a verbose log in the server's folder; exit code 0 expected. Returns the log path.</summary>
    private async Task<string> MsiAsync(AppServer server, string mode, string package, string name, params string[] properties)
    {
        var log = Path.Combine(server.Root, $"msi-{name}.log");
        var exitCode = await RunAsync("msiexec.exe", [mode, package, "/qn", "/norestart", "/l*v", log, .. properties]);
        CopyLog(log);
        Assert.True(exitCode == 0, $"msiexec {mode} {Path.GetFileName(package)} ended with {exitCode}.\n{Excerpt(log)}");
        return log;
    }

    /// <summary>Keeps the installer log for the workflow's artifact (<c>CONTEXTINDEX_AGENT_MSI_LOGS</c>).</summary>
    private static void CopyLog(string log)
    {
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_AGENT_MSI_LOGS") is not { Length: > 0 } directory || !File.Exists(log)) return;
        Directory.CreateDirectory(directory);
        File.Copy(log, Path.Combine(directory, Path.GetFileName(log)), overwrite: true);
    }

    private static string Excerpt(string log)
    {
        if (!File.Exists(log)) return "(no log)";
        var lines = File.ReadAllLines(log);
        return string.Join('\n', lines.Where(l => l.Contains("Return value 3", StringComparison.Ordinal) || l.Contains("returned actual error", StringComparison.Ordinal)
            || l.Contains("Error ", StringComparison.Ordinal) || l.Contains("CustomAction", StringComparison.Ordinal)).Take(40));
    }

    private async Task<JsonObject> AgentJsonAsync(string executable, int expectedExitCode, params string[] arguments)
    {
        var (exitCode, text) = await CaptureAsync(executable, arguments);
        Assert.True(exitCode == expectedExitCode, $"contextindex-agent {string.Join(' ', arguments)} ended with {exitCode}, expected {expectedExitCode}.\n{text}");
        return Assert.IsType<JsonObject>(JsonNode.Parse(text));
    }

    private async Task<bool> TaskExistsAsync(string name) => await RunAsync("schtasks.exe", ["/Query", "/TN", name]) == 0;

    private async Task<int> RunAsync(string file, string[] arguments) => (await CaptureAsync(file, arguments)).ExitCode;

    private async Task<(int ExitCode, string Output)> CaptureAsync(string file, string[] arguments)
    {
        var info = new ProcessStartInfo(file)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        info.Environment.Remove("CONTEXTINDEX_AGENT_HOME");
        info.Environment["NO_PROXY"] = "127.0.0.1,localhost";
        using var process = Process.Start(info)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        await process.WaitForExitAsync(timeout.Token);
        var text = await stdout;
        output.WriteLine($"$ {Path.GetFileName(file)} {string.Join(' ', arguments.Select(a => a.StartsWith("ENROLL_CODE=", StringComparison.Ordinal) ? "ENROLL_CODE=***" : a))} -> {process.ExitCode}\n{text}{await stderr}");
        return (process.ExitCode, text);
    }

    /// <summary>Waits until an agent of <paramref name="executable"/> runs (started by the installer) or none runs any more.</summary>
    private static async Task WaitForAgentProcessAsync(string executable, bool running)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(1);
        while (true)
        {
            var found = Process.GetProcessesByName("contextindex-agent").Any(p =>
            {
                try
                {
                    return string.Equals(p.MainModule?.FileName, executable, StringComparison.OrdinalIgnoreCase);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    return false;
                }
                finally
                {
                    p.Dispose();
                }
            });
            if (found == running) return;
            Assert.True(DateTime.UtcNow < deadline, running ? $"no agent of {executable} runs" : $"an agent of {executable} still runs");
            await Task.Delay(500);
        }
    }

    /// <summary>After a failed test: removes whatever the packages left (a later run starts clean).</summary>
    private async Task CleanUpAsync(params string[] packages)
    {
        foreach (var package in packages.Distinct(StringComparer.OrdinalIgnoreCase))
            if (File.Exists(package)) await RunAsync("msiexec.exe", ["/x", package, "/qn", "/norestart"]);
    }
}
