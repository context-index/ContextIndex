// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Security.Claims;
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
/// The client agent on the real operating system (ticket P1-09): the real web host on a loopback port (Central mode, the client agent
/// switched on, deterministic test embeddings) and the real <c>contextindex-agent</c> executable as a separate process. Enroll with a
/// one-time code, add a fixture folder, sync, find a snippet through the owner's search, sync changes (edit, add, delete), keep watching
/// with <c>run</c>, revoke the device: the agent exits with code 4.
/// Per operating system: a file locked by another process (Windows: skipped, synced once released), a path longer than 260 characters
/// (Windows), a file name in Unicode NFD (as macOS writes it; normalized to NFC by the agent) and two names that differ only in case (Linux).
/// The executable is <c>CONTEXTINDEX_AGENT_EXE</c> when set (CI: the trimmed single file of <c>dotnet publish -r &lt;rid&gt;</c>, job
/// <i>Client agent on the real OS</i> in ci.yml), otherwise the solution's build output of <c>src/ContextIndex.Agent</c>.
/// </summary>
public sealed class AgentPlatformTests(ITestOutputHelper output)
{
    private const string Password = "Correct-Horse-Battery-9";
    private static readonly TimeSpan RunTimeout = TimeSpan.FromMinutes(3);

    [Fact]
    public async Task The_real_agent_enrolls_syncs_a_folder_the_owner_finds_syncs_changes_and_stops_when_revoked()
    {
        var executable = AgentExecutable();
        await using var server = await AppServer.StartAsync(new AppServerOptions
        {
            Settings = new Dictionary<string, string?> { ["ContextIndex:DeploymentMode"] = "Central", ["ContextIndex:AllowInsecureHttp"] = "true" },
        });
        // Switched on (off by default); personal runs start right after a commit, so the test does not wait for the 60 s debounce.
        await server.Services.GetRequiredService<ClientAgentPolicyService>().SaveAsync(
            new ClientAgentPolicy { Enabled = true, PersonalIndexing = new ClientAgentPersonalIndexing { DebounceSeconds = 0 } }, "admin", null, CancellationToken.None);
        var alice = await server.CreateUserAsync("alice", Password, Roles.Reader);
        var aliceScope = new AccessScope { IsAuthenticated = true, UserId = alice, DisplayName = "alice" };
        var code = await server.WithScopeAsync(sp => sp.GetRequiredService<AgentDeviceService>().CreateCodeAsync(aliceScope, null, null, null, CancellationToken.None));
        using var search = new HttpClient { BaseAddress = server.BaseUri, Timeout = TimeSpan.FromMinutes(1) };
        search.DefaultRequestHeaders.Add("X-Api-Key", await ApiKeyAsync(server, alice));

        var home = Path.Combine(server.Root, "agent-home");
        var folder = Path.Combine(server.Root, "laptop", "notes-app");
        Write(folder, "src/Alpha.md", "The alpha module explains quokkasunrise in detail.");
        Write(folder, "src/Beta.md", "The beta module mentions wombatmoonrise once.");
        Write(folder, "docs/readme.md", "Readme of the notes app.");
        // A file name in Unicode NFD (decomposed, as macOS writes names): the agent sends it in NFC.
        Write(folder, "docs/Café notes.md", "Notes about the espressonfdtoken menu.");
        var lockedPath = OperatingSystem.IsWindows() ? Write(folder, "src/Locked.md", "A locked file with lockedfiletoken inside.") : null;
        var longPathWritten = OperatingSystem.IsWindows() && TryWriteLongPath(folder, "Deep content with longpathtoken.");
        var caseVariants = OperatingSystem.IsLinux();
        if (caseVariants)
        {
            Write(folder, "docs/Guide.md", "Upper case guide with uppercasetoken.");
            Write(folder, "docs/guide.md", "Lower case guide with lowercasetoken.");
        }

        var agent = new AgentProcess(executable, home, output);
        // ---- Enroll with the one-time code (plain HTTP is accepted on loopback only).
        var enrolled = await agent.JsonAsync(0, "enroll", server.BaseUrl, "--code", code.Code, "--name", "e2e-" + OperatingSystem.IsWindows() switch
        {
            true => "windows",
            _ => OperatingSystem.IsMacOS() ? "macos" : "linux",
        }, "--json");
        var deviceId = Guid.Parse((string)enrolled["deviceId"]!);
        Assert.Equal("alice", (string?)enrolled["account"]);
        // The code worked once: another computer (another agent home) cannot enroll with it (exit code 2).
        await new AgentProcess(executable, Path.Combine(server.Root, "agent-home-2"), output).RunAsync(2, "enroll", server.BaseUrl, "--code", code.Code);

        // ---- Add the folder: a new personal project of alice.
        var added = await agent.JsonAsync(0, "add", folder, "--json");
        var projectId = (string)added["projectId"]!;
        Assert.StartsWith("u-", projectId, StringComparison.Ordinal);

        // ---- First sync (Windows: one file is held open exclusively by another process and skipped).
        FileStream? locked = lockedPath is null ? null : new FileStream(lockedPath, FileMode.Open, FileAccess.Read, FileShare.None);
        JsonObject first;
        try
        {
            first = Single(await agent.JsonArrayAsync(0, "sync", "--json"));
        }
        finally
        {
            locked?.Dispose();
        }
        Assert.Contains((string?)first["mode"], new[] { "full", "delta" });
        if (lockedPath is not null) Assert.True((int)first["skipped"]! >= 1, "the locked file was not skipped: " + first.ToJsonString());
        await WaitForRunsAsync(server, projectId, 1);
        Assert.True(await FoundAsync(search, "quokkasunrise"), "quokkasunrise not found");
        Assert.True(await FoundAsync(search, "wombatmoonrise"), "wombatmoonrise not found");
        Assert.True(await FoundAsync(search, "espressonfdtoken"), "espressonfdtoken not found");
        if (lockedPath is not null) Assert.False(await FoundAsync(search, "lockedfiletoken"), "lockedfiletoken still found");
        if (longPathWritten) Assert.True(await FoundAsync(search, "longpathtoken"), "longpathtoken not found");
        if (caseVariants)
        {
            // Linux keeps both names; both are indexed, or one is refused as a case conflict and reported.
            var upper = await FoundAsync(search, "uppercasetoken");
            var lower = await FoundAsync(search, "lowercasetoken");
            Assert.True(upper || lower, "neither case variant was indexed");
            if (!(upper && lower)) Assert.True((int)first["skipped"]! + (int)first["rejected"]! >= 1, "a case variant vanished without a report: " + first.ToJsonString());
        }
        // Nobody else finds it: another user and the administrator (metadata only).
        var bob = await server.CreateUserAsync("bob", Password, Roles.Reader);
        using (var other = new HttpClient { BaseAddress = server.BaseUri })
        {
            other.DefaultRequestHeaders.Add("X-Api-Key", await ApiKeyAsync(server, bob));
            Assert.False(await FoundAsync(other, "quokkasunrise"), "quokkasunrise still found");
        }

        // ---- Change sync: an edit, a new file, a deleted file (and the formerly locked file).
        Write(folder, "src/Alpha.md", "The alpha module now explains platypusdawn instead.");
        Write(folder, "src/Gamma.md", "The new gamma module covers echidnadusk.");
        File.Delete(Path.Combine(folder, "src", "Beta.md"));
        var second = Single(await agent.JsonArrayAsync(0, "sync", "--json"));
        Assert.Equal("delta", (string?)second["mode"]);
        Assert.Equal(1, (int)second["deleted"]!);
        await WaitForRunsAsync(server, projectId, 2);
        Assert.True(await FoundAsync(search, "platypusdawn"), "platypusdawn not found");
        Assert.True(await FoundAsync(search, "echidnadusk"), "echidnadusk not found");
        Assert.False(await FoundAsync(search, "quokkasunrise"), "quokkasunrise still found");
        Assert.False(await FoundAsync(search, "wombatmoonrise"), "wombatmoonrise still found");
        if (lockedPath is not null) Assert.True(await FoundAsync(search, "lockedfiletoken"), "lockedfiletoken not found");
        // Nothing changed since: the next sync uploads nothing.
        Assert.Equal("none", (string?)Single(await agent.JsonArrayAsync(0, "sync", "--json"))["mode"]);

        // ---- run: the watcher syncs a change on its own; revoking the device ends it with exit code 4.
        using var running = agent.Start("run");
        try
        {
            await running.WaitForOutputAsync("running", TimeSpan.FromMinutes(1));
            Write(folder, "src/Delta.md", "Watched change with koalatwilight.");
            await WaitForRunsAsync(server, projectId, 3);
            Assert.True(await FoundAsync(search, "koalatwilight"), "koalatwilight not found");

            await server.WithScopeAsync(sp => sp.GetRequiredService<AgentDeviceService>().RevokeDeviceAsync(aliceScope, deviceId, CancellationToken.None));
            // The next request is refused: a change triggers a sync at once (the heartbeat would follow within a minute).
            Write(folder, "src/Epsilon.md", "A change after the revocation.");
            var exitCode = await running.WaitForExitAsync(TimeSpan.FromMinutes(2));
            Assert.True(exitCode == 4, $"run ended with exit code {exitCode}, expected 4 (device revoked).\n{running.Transcript}");
        }
        finally
        {
            running.Kill();
        }
        // Every later command is refused the same way.
        await agent.RunAsync(4, "sync");
    }

    // ---- The agent process --------------------------------------------------------------------------------------------------------------

    /// <summary><c>contextindex-agent</c> with its own home directory (configuration, state, token, logs) and fast test timings.</summary>
    private sealed class AgentProcess(string executable, string home, ITestOutputHelper output)
    {
        public ProcessStartInfo StartInfo(params string[] arguments)
        {
            var info = new ProcessStartInfo(executable)
            {
                RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var argument in arguments) info.ArgumentList.Add(argument);
            info.Environment["CONTEXTINDEX_AGENT_HOME"] = home;
            info.Environment["CONTEXTINDEX_AGENT_DEBOUNCE_SECONDS"] = "1";
            info.Environment["CONTEXTINDEX_AGENT_HEARTBEAT_MINUTES"] = "1";
            // The runner's proxy (if any) must not intercept the loopback server.
            info.Environment["NO_PROXY"] = "127.0.0.1,localhost";
            info.Environment["no_proxy"] = "127.0.0.1,localhost";
            return info;
        }

        public async Task<string> RunAsync(int expectedExitCode, params string[] arguments)
        {
            using var process = Process.Start(StartInfo(arguments))!;
            process.StandardInput.Close();
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                throw new TimeoutException($"contextindex-agent {string.Join(' ', arguments)} did not finish within 5 minutes.\n{await stdout}\n{await stderr}\n{Logs()}");
            }
            var text = await stdout;
            var error = await stderr;
            output.WriteLine($"$ contextindex-agent {string.Join(' ', arguments)} -> {process.ExitCode}\n{text}{error}");
            Assert.True(process.ExitCode == expectedExitCode,
                $"contextindex-agent {string.Join(' ', arguments)} ended with {process.ExitCode}, expected {expectedExitCode}.\n{text}\n{error}\n{Logs()}");
            return text;
        }

        public async Task<JsonObject> JsonAsync(int expectedExitCode, params string[] arguments) =>
            (JsonNode.Parse(await RunAsync(expectedExitCode, arguments)) as JsonObject) ?? throw new InvalidOperationException("no JSON object");

        public async Task<JsonArray> JsonArrayAsync(int expectedExitCode, params string[] arguments) =>
            (JsonNode.Parse(await RunAsync(expectedExitCode, arguments)) as JsonArray) ?? throw new InvalidOperationException("no JSON array");

        public RunningAgent Start(params string[] arguments) => new(Process.Start(StartInfo(arguments))!, this);

        /// <summary>The agent's own log files (they never contain file content or the token).</summary>
        public string Logs()
        {
            var directory = Path.Combine(home, "logs");
            return Directory.Exists(directory)
                ? string.Join('\n', Directory.EnumerateFiles(directory).Select(f => $"--- {Path.GetFileName(f)}\n{ReadShared(f)}"))
                : "(no agent log)";
        }

        private static string ReadShared(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return new StreamReader(stream).ReadToEnd();
        }
    }

    /// <summary>A running <c>contextindex-agent run</c> whose output is collected while it runs.</summary>
    private sealed class RunningAgent : IDisposable
    {
        private readonly Process process;
        private readonly AgentProcess agent;
        private readonly StringBuilder transcript = new();

        public RunningAgent(Process process, AgentProcess agent)
        {
            this.process = process;
            this.agent = agent;
            process.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (transcript) transcript.AppendLine(e.Data); };
            process.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (transcript) transcript.AppendLine(e.Data); };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            process.StandardInput.Close();
        }

        public string Transcript
        {
            get
            {
                lock (transcript) return transcript + "\n" + agent.Logs();
            }
        }

        public async Task WaitForOutputAsync(string text, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (true)
            {
                lock (transcript)
                    if (transcript.ToString().Contains(text, StringComparison.OrdinalIgnoreCase)) return;
                Assert.False(process.HasExited, $"run ended early with exit code {(process.HasExited ? process.ExitCode : 0)}.\n{Transcript}");
                Assert.True(DateTime.UtcNow < deadline, $"run did not print '{text}' in time.\n{Transcript}");
                await Task.Delay(200);
            }
        }

        public async Task<int> WaitForExitAsync(TimeSpan timeout)
        {
            using var cancel = new CancellationTokenSource(timeout);
            try
            {
                await process.WaitForExitAsync(cancel.Token);
            }
            catch (OperationCanceledException)
            {
                throw new TimeoutException($"run did not end within {timeout}.\n{Transcript}");
            }
            return process.ExitCode;
        }

        public void Kill()
        {
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }
        }

        public void Dispose()
        {
            Kill();
            process.Dispose();
        }
    }

    // ---- Helpers --------------------------------------------------------------------------------------------------------------------------

    /// <summary><c>CONTEXTINDEX_AGENT_EXE</c>, or the agent built with the solution in the configuration of this test assembly.</summary>
    private static string AgentExecutable()
    {
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_AGENT_EXE") is { Length: > 0 } configured)
        {
            Assert.True(File.Exists(configured), $"CONTEXTINDEX_AGENT_EXE={configured} does not exist.");
            return Path.GetFullPath(configured);
        }
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "ContextIndex.sln"))) root = root.Parent;
        Assert.NotNull(root);
        var configuration = AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ? "Release" : "Debug";
        var name = OperatingSystem.IsWindows() ? "contextindex-agent.exe" : "contextindex-agent";
        var path = Path.Combine(root.FullName, "src", "ContextIndex.Agent", "bin", configuration, "net11.0", name);
        Assert.True(File.Exists(path), $"The agent executable {path} was not built (build the solution, or set CONTEXTINDEX_AGENT_EXE).");
        return path;
    }

    private static string Write(string folder, string relative, string content)
    {
        var path = Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content + "\n");
        return path;
    }

    /// <summary>A file whose full path is longer than 260 characters (Windows' old MAX_PATH); false where the file system refuses it.</summary>
    private static bool TryWriteLongPath(string folder, string content)
    {
        var path = folder;
        for (var i = 0; path.Length <= 300; i++) path = Path.Combine(path, $"nested-directory-level-{i:00}");
        try
        {
            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path, "deep.md"), content + "\n");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static JsonObject Single(JsonArray results) => Assert.IsType<JsonObject>(Assert.Single(results));

    /// <summary>A read-only API key of the user (as the user would create it in the dashboard).</summary>
    private static Task<string> ApiKeyAsync(AppServer server, string userId) => server.WithScopeAsync(async sp =>
    {
        var owner = await sp.GetRequiredService<IAccessScopeResolver>().ResolveAsync(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test")), CancellationToken.None);
        return (await sp.GetRequiredService<ApiKeyService>().CreateAsync(owner, "e2e", null, null, null, null, CancellationToken.None)).Secret;
    });

    /// <summary>Whether a keyword search of the caller returns a result with <paramref name="word"/> (the response also echoes the query: only its result lists count).</summary>
    private static async Task<bool> FoundAsync(HttpClient client, string word)
    {
        using var response = await client.GetAsync("api/v1/search?mode=keyword&q=" + word);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        var results = Assert.IsType<JsonObject>(JsonNode.Parse(body));
        return results.Where(p => p.Value is JsonArray).Any(p => p.Value!.ToJsonString().Contains(word, StringComparison.Ordinal));
    }

    /// <summary>Waits until the project has <paramref name="count"/> finished client-sync index runs; the last must have succeeded.</summary>
    private static async Task WaitForRunsAsync(AppServer server, string projectId, int count)
    {
        var deadline = DateTime.UtcNow + RunTimeout;
        while (true)
        {
            var runs = await server.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking()
                .Where(r => r.ProjectId == projectId && r.Trigger == IndexTrigger.ClientSync).ToListAsync());
            var finished = runs.Where(r => r.Status is not (IndexRunStatus.Queued or IndexRunStatus.Running)).OrderBy(r => r.QueuedAt).ToList();
            if (finished.Count >= count)
            {
                var run = finished[count - 1];
                Assert.True(run.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors, $"{run.Status}: {run.Error} {run.Summary}");
                return;
            }
            Assert.True(DateTime.UtcNow < deadline, $"The client-sync run {count} of {projectId} did not finish in time ({runs.Count} runs).");
            await Task.Delay(250);
        }
    }
}
