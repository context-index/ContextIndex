// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The background start of the real agent on the real operating system (ticket P2-01): <c>contextindex-agent autostart install --start</c>
/// registers the scheduled task (Windows), the systemd user unit (Linux) or the LaunchAgent (macOS) of the OS user and starts it; the
/// started agent syncs the folder of the enrolled device without a terminal and reports the background start once
/// (<c>agent.autostart.installed</c>); <c>autostart uninstall</c> stops it and removes the registration.
/// It uses the standard locations of the signed-in OS user (no <c>CONTEXTINDEX_AGENT_HOME</c>), so it runs only with
/// <c>CONTEXTINDEX_AGENT_AUTOSTART_E2E=1</c> (ci.yml, job <i>Client agent on the real OS</i>; Linux: with lingering on, so the user's
/// systemd instance runs without a login session) and the executable of <c>CONTEXTINDEX_AGENT_EXE</c> (named <c>contextindex-agent</c>).
/// </summary>
public sealed class AgentAutostartPlatformTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Autostart_install_starts_the_agent_in_the_background_it_syncs_and_uninstall_stops_it()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("CONTEXTINDEX_AGENT_AUTOSTART_E2E") == "1",
            "Set CONTEXTINDEX_AGENT_AUTOSTART_E2E=1 and CONTEXTINDEX_AGENT_EXE to run this test; it registers the background start of the signed-in OS user.");
        var executable = Environment.GetEnvironmentVariable("CONTEXTINDEX_AGENT_EXE");
        Assert.True(File.Exists(executable), $"CONTEXTINDEX_AGENT_EXE={executable} does not exist.");
        executable = Path.GetFullPath(executable);

        await using var server = await AppServer.StartAsync(new AppServerOptions
        {
            Settings = new Dictionary<string, string?> { ["ContextIndex:DeploymentMode"] = "Central", ["ContextIndex:AllowInsecureHttp"] = "true" },
        });
        await server.Services.GetRequiredService<ClientAgentPolicyService>().SaveAsync(
            new ClientAgentPolicy { Enabled = true, PersonalIndexing = new ClientAgentPersonalIndexing { DebounceSeconds = 0 } }, "admin", null, CancellationToken.None);
        var dave = await server.CreateUserAsync("dave", "Correct-Horse-Battery-9", Roles.Reader);
        var scope = new AccessScope { IsAuthenticated = true, UserId = dave, DisplayName = "dave" };
        var code = await server.WithScopeAsync(sp => sp.GetRequiredService<AgentDeviceService>().CreateCodeAsync(scope, null, null, null, CancellationToken.None));
        var folder = Path.Combine(server.Root, "autostart-folder");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "notes.md"), "Background sync of gazelleevening.\n");

        try
        {
            await RunAsync(executable, 0, "enroll", server.BaseUrl, "--code", code.Code, "--name", "e2e-autostart");
            var projectId = (string)(await JsonAsync(executable, 0, "add", folder, "--json"))["projectId"]!;

            // ---- Install and start: the registration exists, points at this executable, and the agent runs and syncs on its own.
            var installed = await JsonAsync(executable, 0, "autostart", "install", "--start", "--json");
            Assert.True((bool)installed["installed"]!, installed.ToJsonString());
            Assert.Equal(OperatingSystem.IsWindows() ? "scheduled-task" : OperatingSystem.IsMacOS() ? "launch-agent" : "systemd-user-unit", (string?)installed["mechanism"]);
            var status = await JsonAsync(executable, 0, "autostart", "status", "--json");
            Assert.Equal(executable, (string?)status["executable"], ignoreCase: OperatingSystem.IsWindows());
            Assert.NotEqual(false, (bool?)status["enabled"]);
            await WaitAsync(async () => (bool)(await JsonAsync(executable, 0, "autostart", "status", "--json"))["running"]!, "the background agent did not start");
            await WaitAsync(() => server.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking()
                .AnyAsync(r => r.ProjectId == projectId && r.Trigger == IndexTrigger.ClientSync && r.Status == IndexRunStatus.Succeeded)), "the background agent did not sync");
            // A second start is refused quietly: one agent per OS user.
            await RunAsync(executable, 0, "run", "--background");

            // ---- Uninstall: the agent stops, the registration is gone.
            var removed = await JsonAsync(executable, 0, "autostart", "uninstall", "--json");
            Assert.Equal("removed", (string?)removed["result"]);
            await JsonAsync(executable, 1, "autostart", "status", "--json");
            await WaitAsync(async () => !(bool)(await JsonAsync(executable, 1, "autostart", "status", "--json"))["running"]!, "the background agent still runs");
        }
        finally
        {
            await CaptureAsync(executable, "autostart", "uninstall");
            await CaptureAsync(executable, "logout", "--yes");
        }
    }

    private static async Task WaitAsync(Func<Task<bool>> condition, string message)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(3);
        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < deadline, message);
            await Task.Delay(1000);
        }
    }

    private async Task<JsonObject> JsonAsync(string executable, int expectedExitCode, params string[] arguments) =>
        Assert.IsType<JsonObject>(JsonNode.Parse(await RunAsync(executable, expectedExitCode, arguments)));

    private async Task<string> RunAsync(string executable, int expectedExitCode, params string[] arguments)
    {
        var (exitCode, text) = await CaptureAsync(executable, arguments);
        Assert.True(exitCode == expectedExitCode, $"contextindex-agent {string.Join(' ', arguments)} ended with {exitCode}, expected {expectedExitCode}.\n{text}");
        return text;
    }

    private async Task<(int ExitCode, string Output)> CaptureAsync(string executable, params string[] arguments)
    {
        var info = new ProcessStartInfo(executable)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        info.Environment.Remove("CONTEXTINDEX_AGENT_HOME");
        info.Environment["NO_PROXY"] = "127.0.0.1,localhost";
        using var process = Process.Start(info)!;
        process.StandardInput.Close();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        await process.WaitForExitAsync(timeout.Token);
        var text = await stdout;
        output.WriteLine($"$ contextindex-agent {string.Join(' ', arguments)} -> {process.ExitCode}\n{text}{await stderr}");
        return (process.ExitCode, text);
    }
}
