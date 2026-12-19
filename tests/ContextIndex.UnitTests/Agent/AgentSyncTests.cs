// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using ContextIndex.Agent;
using ContextIndex.Agent.Protocol;
using ContextIndex.Agent.Scanning;
using ContextIndex.Agent.State;
using ContextIndex.Agent.Sync;
using ContextIndex.Core.ClientAgents;

namespace ContextIndex.UnitTests.Agent;

/// <summary>The agent's protocol client and sync engine against the in-memory protocol server (<see cref="FakeAgentServer"/>).</summary>
public sealed class AgentSyncTests
{
    private static readonly string AwsKey = "AKIA" + "ABCDEFGHIJKLMNOP";

    [Fact]
    public async Task Enroll_add_and_sync_upload_exactly_the_selected_files_and_a_second_sync_changes_nothing()
    {
        using var host = new AgentTestHost();
        host.Write("README.md", "# Shop");
        host.Write("src/App.cs", "class App {}");
        host.Write("src/App.generated.cs", "// generated");   // policy exclusion
        host.Write("bin/out.cs", "class Out {}");              // server exclusion
        host.Write("ignored/x.md", "x");                       // .gitignore
        host.Write(".gitignore", "ignored/\n");
        host.Write(".env", "A=1");                             // sensitive file
        host.Write("notes.bin", "binary");                     // not a selected extension
        host.Write("config.json", $"{{\"key\": \"{AwsKey}\"}}"); // secret-like value
        await host.EnrollAndAddAsync();

        var sync = await host.RunAsync("sync");
        Assert.True(sync.Exit == 0, sync.Error);
        Assert.Contains("full sync, generation 1", sync.Output, StringComparison.Ordinal);
        Assert.Equal(["README.md", "src/App.cs"], host.Source.Manifest.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("# Shop"u8.ToArray(), host.Server.Blobs[Hash("# Shop")]);
        Assert.DoesNotContain(host.Server.Blobs.Values, b => System.Text.Encoding.UTF8.GetString(b).Contains(AwsKey, StringComparison.Ordinal));

        var requests = host.Server.Requests.Count;
        var again = await host.RunAsync("sync");
        Assert.True(again.Exit == 0, again.Error);
        Assert.Contains("up to date", again.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(host.Server.Requests.Skip(requests), r => r.Contains("/sessions", StringComparison.Ordinal));
        Assert.Equal(1, host.Source.Generation);

        var status = await host.RunAsync("status", "--json");
        Assert.True(status.Exit == 0, status.Error);
        var json = JsonNode.Parse(status.Output)!;
        Assert.Equal("Jane Doe", (string?)json["account"]);
        Assert.Equal(2, (int)json["folders"]![0]!["files"]!);
        Assert.Equal(0, (int)json["folders"]![0]!["pending"]!);
        Assert.Equal(1, (int)json["skipped"]!["secret"]!);
        Assert.Equal("succeeded", (string?)json["folders"]![0]!["index"]!["state"]);
    }

    [Fact]
    public async Task A_delta_sends_changes_renames_and_deletes_and_uploads_only_new_content()
    {
        using var host = new AgentTestHost();
        host.Write("a.md", "alpha");
        host.Write("b.md", "bravo");
        host.Write("c.md", "charlie");
        await host.EnrollAndAddAsync();
        Assert.Equal(0, (await host.RunAsync("sync")).Exit);
        var packs = host.Server.PacksReceived;

        host.Write("a.md", "alpha 2");
        File.Move(Path.Combine(host.Folder, "b.md"), Path.Combine(host.Folder, "renamed.md"));
        File.Delete(Path.Combine(host.Folder, "c.md"));
        var sync = await host.RunAsync("sync");
        Assert.True(sync.Exit == 0, sync.Error);

        var session = host.Server.Sessions.Values.Last();
        Assert.Equal(ClientSyncMode.Delta, session.Mode);
        Assert.Contains(session.Changes, c => c.Operation == ClientChangeOperation.Rename && c.Path == "renamed.md" && c.From == "b.md");
        Assert.Contains(session.Changes, c => c.Operation == ClientChangeOperation.Delete && c.Path == "c.md");
        Assert.Contains(session.Changes, c => c.Operation == ClientChangeOperation.Upsert && c.Path == "a.md");
        Assert.Equal(["a.md", "renamed.md"], host.Source.Manifest.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(packs + 1, host.Server.PacksReceived);
        Assert.Contains("1 uploaded", sync.Output, StringComparison.Ordinal);
        Assert.Contains("1 renamed", sync.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_large_file_upload_resumes_after_a_cut_without_sending_received_parts_again()
    {
        using var host = new AgentTestHost();
        var content = RandomNumberGenerator.GetBytes(80 * 1024); // 5 parts of 16 KB, above the 64 KB threshold
        File.WriteAllBytes(Path.Combine(host.Folder, "big.json"), content);
        await host.EnrollAndAddAsync();
        var cut = true;
        host.Server.Intercept = (request, path) =>
            cut && request.Method == HttpMethod.Put && path.EndsWith("/parts/2", StringComparison.Ordinal) ? throw new HttpRequestException("connection reset") : null;

        using (var workspace = host.Workspace())
        using (var api = workspace.CreateClient())
        {
            var engine = new SyncEngine(workspace, api) { Delay = (_, _) => Task.CompletedTask };
            var failure = await Assert.ThrowsAsync<AgentApiException>(() => engine.SyncRootAsync(workspace.State.ListRoots().Single().RootId, false, TestContext.Current.CancellationToken));
            Assert.Equal(AgentExitCodes.Unreachable, failure.ExitCode);
        }
        Assert.Equal([0, 1], host.Server.PartsReceived.Select(p => p.Part).Distinct().Order());

        cut = false;
        var sync = await host.RunAsync("sync");
        Assert.True(sync.Exit == 0, sync.Error);
        Assert.Equal([0, 1, 2, 3, 4], host.Server.PartsReceived.Select(p => p.Part).Order());
        Assert.Equal(content, host.Server.Blobs[Convert.ToHexStringLower(SHA256.HashData(content))]);
        Assert.Equal(["big.json"], host.Source.Manifest.Keys);
    }

    [Fact]
    public async Task A_generation_conflict_falls_back_to_a_full_manifest_with_the_servers_generation()
    {
        using var host = new AgentTestHost();
        host.Write("a.md", "alpha");
        await host.EnrollAndAddAsync();
        Assert.Equal(0, (await host.RunAsync("sync")).Exit);
        host.Write("b.md", "bravo");
        // Another commit lands between the handshake and this commit.
        var once = true;
        host.Server.Intercept = (request, path) =>
        {
            if (once && path.EndsWith("/commit", StringComparison.Ordinal))
            {
                once = false;
                host.Source.Generation = 7;
            }
            return null;
        };
        var sync = await host.RunAsync("sync");
        Assert.True(sync.Exit == 0, sync.Error);
        Assert.Equal(8, host.Source.Generation);
        Assert.Equal(ClientSyncMode.Full, host.Server.Sessions.Values.Last().Mode);
        Assert.Equal(["a.md", "b.md"], host.Source.Manifest.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Retry_after_of_a_busy_server_is_honoured()
    {
        using var host = new AgentTestHost();
        host.Write("a.md", "alpha");
        await host.EnrollAndAddAsync();
        var busy = 2;
        host.Server.Intercept = (request, path) =>
        {
            if (!path.EndsWith("/hello", StringComparison.Ordinal) || busy-- <= 0) return null;
            var response = FakeAgentServer.Problem(HttpStatusCode.ServiceUnavailable, "Busy.", ClientAgentErrorCodes.ServerBusy);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(7));
            return response;
        };
        var waits = new List<TimeSpan>();
        using var workspace = host.Workspace();
        using var api = workspace.CreateClient();
        var engine = new SyncEngine(workspace, api) { Delay = (wait, _) => { waits.Add(wait); return Task.CompletedTask; } };
        var results = await engine.SyncAllAsync(false, TestContext.Current.CancellationToken);
        Assert.Null(results.Single().Error);
        Assert.Equal([TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(7)], waits);
    }

    [Fact]
    public async Task A_revoked_device_ends_sync_and_run_with_exit_code_4()
    {
        using var host = new AgentTestHost();
        host.Write("a.md", "alpha");
        await host.EnrollAndAddAsync();
        host.Server.Revoked = true;
        var sync = await host.RunAsync("sync");
        Assert.Equal(AgentExitCodes.Forbidden, sync.Exit);
        Assert.Contains("revoked", sync.Error, StringComparison.Ordinal);
        var run = await host.RunAsync("run");
        Assert.Equal(AgentExitCodes.Forbidden, run.Exit);
    }

    [Fact]
    public async Task A_rotated_token_is_stored_confirmed_with_the_new_token_and_used_afterwards()
    {
        using var host = new AgentTestHost();
        host.Write("a.md", "alpha");
        await host.EnrollAndAddAsync();
        var first = host.Server.Token!;
        host.Server.RotateOnNextHello = true;
        Assert.Equal(0, (await host.RunAsync("sync")).Exit);
        var rotated = host.Server.Token!;
        Assert.NotEqual(first, rotated);
        Assert.Equal([rotated[..ClientAgentProtocol.DeviceTokenLookupLength]], host.Server.ConfirmedPrefixes);
        using (var workspace = host.Workspace()) Assert.Equal(rotated, workspace.Tokens.Read());
        // The old token is no longer accepted after the confirmation; the agent keeps working with the new one.
        Assert.Null(host.Server.PreviousToken);
        Assert.Equal(0, (await host.RunAsync("status")).Exit);
        // No log line or output carries a token.
        foreach (var log in Directory.EnumerateFiles(host.Paths.LogDirectory))
            Assert.DoesNotContain("cid_", File.ReadAllText(log), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Offline_changes_are_kept_and_sent_after_reconnecting_without_uploading_stored_content_again()
    {
        using var host = new AgentTestHost();
        host.Write("a.md", "alpha");
        await host.EnrollAndAddAsync();
        Assert.Equal(0, (await host.RunAsync("sync")).Exit);

        host.Server.Offline = true;
        host.Write("b.md", "bravo");
        host.Write("copy-of-a.md", "alpha");
        var offline = await host.RunAsync("sync");
        Assert.Equal(AgentExitCodes.Unreachable, offline.Exit);
        var list = await host.RunAsync("list");
        Assert.Equal(0, list.Exit);
        Assert.Contains(host.Folder, list.Output, StringComparison.Ordinal);
        var status = await host.RunAsync("status");
        Assert.Equal(AgentExitCodes.Unreachable, status.Exit);
        Assert.Contains("NOT reachable", status.Output, StringComparison.Ordinal);
        // Not reachable is no error: the folder waits, and status says since when.
        Assert.Contains("Offline since", status.Output, StringComparison.Ordinal);
        using (var workspace = host.Workspace())
        {
            Assert.Equal(AgentRootStates.Waiting, workspace.State.ListRoots().Single().State);
            Assert.NotNull(workspace.State.GetMeta(AgentMeta.OfflineSince));
        }

        host.Server.Offline = false;
        var bytes = host.Server.PackBytesReceived;
        var sync = await host.RunAsync("sync");
        Assert.True(sync.Exit == 0, sync.Error);
        Assert.Equal(["a.md", "b.md", "copy-of-a.md"], host.Source.Manifest.Keys.Order(StringComparer.Ordinal));
        // Only "bravo" travelled: the copy's content was already stored.
        Assert.Equal(PackFrame.HeaderBytes + "bravo".Length, host.Server.PackBytesReceived - bytes);
        using (var workspace = host.Workspace())
        {
            Assert.Equal(AgentRootStates.Synced, workspace.State.ListRoots().Single().State);
            Assert.Null(workspace.State.GetMeta(AgentMeta.OfflineSince));
        }
    }

    [Fact]
    public async Task Run_records_offline_changes_as_queued_and_sends_them_as_soon_as_the_network_changes()
    {
        using var host = new AgentTestHost();
        host.Write("a.md", "alpha");
        host.Variables["CONTEXTINDEX_AGENT_DEBOUNCE_SECONDS"] = "1";
        await host.EnrollAndAddAsync();
        Assert.Equal(0, (await host.RunAsync("sync")).Exit);
        host.Server.Offline = true;
        host.Write("b.md", "bravo");

        using var workspace = host.Workspace();
        using var api = workspace.CreateClient();
        // Without the network notice the agent would wait an hour before it tries again.
        using var runner = new AgentRunner(workspace, new SyncEngine(workspace, api))
        {
            Tick = TimeSpan.FromMilliseconds(50), BackoffFactory = () => new Backoff(TimeSpan.FromHours(1), TimeSpan.FromHours(1)),
        };
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var run = runner.RunAsync(stop.Token);
        using (var reader = host.Workspace())
        {
            var root = reader.State.ListRoots().Single().RootId;
            // The offline scan records the file first and marks the folder waiting right after: wait for both.
            await WaitAsync(() => reader.State.Counts(root).Pending == 1 && reader.State.ListRoots().Single().State == AgentRootStates.Waiting);
            Assert.NotNull(reader.State.GetMeta(AgentMeta.NextAttemptAt));
        }
        var status = await host.RunAsync("status", "--json");
        var json = System.Text.Json.Nodes.JsonNode.Parse(status.Output)!;
        Assert.Equal(1, (int)json["queued"]!);
        Assert.NotNull(json["offlineSince"]);
        Assert.Equal(["a.md"], host.Source.Manifest.Keys);

        host.Server.Offline = false;
        runner.OnNetworkChanged();
        await WaitAsync(() => host.Source.Manifest.Count == 2);
        await stop.CancelAsync();
        Assert.Equal(AgentExitCodes.Success, await run);
        using var after = host.Workspace();
        Assert.Null(after.State.GetMeta(AgentMeta.OfflineSince));
        Assert.Null(after.State.GetMeta(AgentMeta.NextAttemptAt));
        Assert.Equal(0, after.State.Counts(after.State.ListRoots().Single().RootId).Pending);
    }

    [Fact]
    public async Task A_stricter_secret_scan_applies_to_every_folder_even_after_another_folder_was_scanned_with_it()
    {
        using var host = new AgentTestHost();
        host.Server.Rules = host.Server.Rules with { SecretScan = SecretScanModes.Off };
        host.Write("secret.md", "password = \"hunter2hunter2\"");
        var other = Path.Combine(host.Home, "work", "notes");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "plain.md"), "plain");
        await host.EnrollAndAddAsync();
        Assert.Equal(0, (await host.RunAsync("add", other)).Exit);
        Assert.Equal(0, (await host.RunAsync("sync")).Exit);
        var shop = host.Server.Sources.Values.Single(s => s.DisplayName == "shop");
        Assert.Contains("secret.md", shop.Manifest.Keys);

        // The policy now skips secrets. The other folder is scanned first: the shop's cached "no secret" must not be reused.
        host.Server.Rules = host.Server.Rules with { SecretScan = SecretScanModes.Skip };
        Assert.Equal(0, (await host.RunAsync("sync", other)).Exit);
        Assert.Equal(0, (await host.RunAsync("sync", host.Folder)).Exit);
        Assert.DoesNotContain("secret.md", shop.Manifest.Keys);
    }

    [Fact]
    public async Task An_offline_scan_never_undoes_a_pause_or_a_removal_made_meanwhile()
    {
        using var host = new AgentTestHost();
        host.Write("a.md", "alpha");
        await host.EnrollAndAddAsync();
        Assert.Equal(0, (await host.RunAsync("sync")).Exit);
        host.Write("b.md", "bravo");
        using var workspace = host.Workspace();
        using var api = workspace.CreateClient();
        var rootId = workspace.State.ListRoots().Single().RootId;

        // Another command pauses the folder while the scan runs.
        var pausing = new AgentScanner { OnHashed = _ => { using var other = host.Workspace(); var r = other.State.FindRoot(rootId)!; other.State.SaveRoot(r with { Paused = true }); } };
        new SyncEngine(workspace, api, pausing).ScanQueued(rootId, TestContext.Current.CancellationToken);
        using (var reader = host.Workspace()) Assert.True(reader.State.FindRoot(rootId)!.Paused);

        // Another command removes the folder while the scan runs: no root and no file rows come back.
        using (var resume = host.Workspace()) resume.State.SaveRoot(resume.State.FindRoot(rootId)! with { Paused = false });
        host.Write("c.md", "charlie");
        var removing = new AgentScanner { OnHashed = _ => { using var other = host.Workspace(); other.State.RemoveRoot(rootId); } };
        new SyncEngine(workspace, api, removing).ScanQueued(rootId, TestContext.Current.CancellationToken);
        using var after = host.Workspace();
        Assert.Null(after.State.FindRoot(rootId));
        Assert.Empty(after.State.LoadFiles(rootId));
    }

    [Fact]
    public async Task After_an_outage_the_agent_asks_for_the_current_rules_before_it_uploads_the_queued_changes()
    {
        using var host = new AgentTestHost();
        host.Write("a.md", "alpha");
        host.Variables["CONTEXTINDEX_AGENT_DEBOUNCE_SECONDS"] = "1";
        await host.EnrollAndAddAsync();
        using var workspace = host.Workspace();
        using var api = workspace.CreateClient();
        using var runner = new AgentRunner(workspace, new SyncEngine(workspace, api))
        {
            Tick = TimeSpan.FromMilliseconds(50), BackoffFactory = () => new Backoff(TimeSpan.FromHours(1), TimeSpan.FromHours(1)),
        };
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var run = runner.RunAsync(stop.Token);
        await WaitAsync(() => host.Server.Sources.Values.SingleOrDefault()?.Manifest.Count == 1);

        host.Server.Offline = true;
        host.Write("private.md", "bravo");
        using (var reader = host.Workspace()) await WaitAsync(() => reader.State.GetMeta(AgentMeta.NextAttemptAt) is not null);
        // Meanwhile the administrator excludes the file; the handshake of the last heartbeat does not know it yet.
        host.Server.Rules = host.Server.Rules with { ExtraExcludePatterns = ["private.md"] };
        var hellos = host.Server.Hellos.Count;

        host.Server.Offline = false;
        runner.OnNetworkChanged();
        using (var reader = host.Workspace()) await WaitAsync(() => reader.State.GetMeta(AgentMeta.NextAttemptAt) is null);
        await stop.CancelAsync();
        Assert.Equal(AgentExitCodes.Success, await run);
        Assert.True(host.Server.Hellos.Count > hellos);
        Assert.Equal(["a.md"], host.Source.Manifest.Keys);
    }

    [Fact]
    public async Task A_folder_taken_over_by_another_device_stops_syncing_here()
    {
        using var host = new AgentTestHost();
        host.Write("a.md", "alpha");
        await host.EnrollAndAddAsync();
        host.Source.ActiveDevice = Guid.NewGuid();
        var sync = await host.RunAsync("sync");
        Assert.Equal(AgentExitCodes.Negative, sync.Exit);
        Assert.Contains("took", sync.Error, StringComparison.Ordinal);
        using var workspace = host.Workspace();
        Assert.Equal(AgentRootStates.TakenOver, workspace.State.ListRoots().Single().State);
    }

    [Fact]
    public async Task Add_takeover_attaches_the_folder_of_another_device()
    {
        using var host = new AgentTestHost();
        host.Write("a.md", "alpha");
        var enroll = await host.RunAsync("enroll", "https://agent.test", "--code", FakeAgentServer.ValidCode);
        Assert.Equal(0, enroll.Exit);
        var foreign = host.Server.AddForeignSource("shop");
        var add = await host.RunAsync("add", host.Folder, "--takeover", foreign.Id.ToString());
        Assert.True(add.Exit == 0, add.Error);
        Assert.Equal(host.Server.DeviceId, foreign.ActiveDevice);
        Assert.Equal(0, (await host.RunAsync("sync")).Exit);
        Assert.Equal(["a.md"], foreign.Manifest.Keys);
    }

    [Fact]
    public async Task Rejected_entries_are_reported_and_not_sent_again_while_unchanged()
    {
        using var host = new AgentTestHost();
        host.Write("a.md", "alpha");
        host.Write("b.md", "bravo");
        host.Server.RejectPaths.Add("b.md");
        host.Server.MissingPageSize = 1;
        await host.EnrollAndAddAsync();
        var sync = await host.RunAsync("sync");
        Assert.True(sync.Exit == 0, sync.Error);
        Assert.Contains("1 rejected by the server", sync.Output, StringComparison.Ordinal);
        Assert.Equal(["a.md"], host.Source.Manifest.Keys);
        var again = await host.RunAsync("sync");
        Assert.Contains("up to date", again.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remove_keeps_the_server_copy_unless_asked_and_logout_revokes_and_deletes_the_local_state()
    {
        using var host = new AgentTestHost();
        host.Write("a.md", "alpha");
        await host.EnrollAndAddAsync();
        Assert.Equal(0, (await host.RunAsync("sync")).Exit);
        var remove = await host.RunAsync("remove", host.Folder);
        Assert.True(remove.Exit == 0, remove.Error);
        Assert.Single(host.Server.Sources);
        Assert.Equal(0, (await host.RunAsync("add", host.Folder)).Exit);
        var refused = await host.RunAsync("remove", host.Folder, "--delete-server-copy");
        Assert.Equal(AgentExitCodes.Failed, refused.Exit);
        Assert.Contains("--yes", refused.Error, StringComparison.Ordinal);
        Assert.Equal(0, (await host.RunAsync("remove", host.Folder, "--delete-server-copy", "--yes")).Exit);
        Assert.Single(host.Server.Sources);

        var logout = await host.RunAsync("logout", "--yes");
        Assert.True(logout.Exit == 0, logout.Error);
        Assert.True(host.Server.Revoked);
        Assert.False(File.Exists(host.Paths.TokenFile));
        Assert.False(File.Exists(host.Paths.StateDatabase));
        Assert.Equal(AgentExitCodes.Negative, (await host.RunAsync("status")).Exit);
    }

    [Fact]
    public async Task Pause_skips_a_folder_until_resume()
    {
        using var host = new AgentTestHost();
        host.Write("a.md", "alpha");
        await host.EnrollAndAddAsync();
        Assert.Equal(0, (await host.RunAsync("pause")).Exit);
        Assert.Equal(0, (await host.RunAsync("sync")).Exit);
        Assert.Empty(host.Source.Manifest);
        Assert.Equal(0, (await host.RunAsync("resume", host.Folder)).Exit);
        Assert.Equal(0, (await host.RunAsync("sync")).Exit);
        Assert.Single(host.Source.Manifest);
    }

    [Fact]
    public async Task Run_watches_the_folder_and_syncs_a_change_after_the_debounce()
    {
        using var host = new AgentTestHost();
        host.Write("a.md", "alpha");
        host.Variables["CONTEXTINDEX_AGENT_DEBOUNCE_SECONDS"] = "1";
        await host.EnrollAndAddAsync();
        using var workspace = host.Workspace();
        using var api = workspace.CreateClient();
        var engine = new SyncEngine(workspace, api);
        using var runner = new AgentRunner(workspace, engine) { Tick = TimeSpan.FromMilliseconds(50) };
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var synced = new List<RootSyncResult>();
        runner.Synced += r => { lock (synced) synced.Add(r); };
        var run = runner.RunAsync(stop.Token);
        await WaitAsync(() => host.Server.Sources.Values.SingleOrDefault()?.Manifest.Count == 1);
        host.Write("b.md", "bravo");
        await WaitAsync(() => host.Source.Manifest.Count == 2);
        await stop.CancelAsync();
        Assert.Equal(AgentExitCodes.Success, await run);
        Assert.Equal(2, host.Source.Generation);
        Assert.Contains(synced, r => r.Mode == "delta");
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("The condition was not met in time.");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
}
