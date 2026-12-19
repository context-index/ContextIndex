// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using ContextIndex.Agent;
using ContextIndex.Agent.Cli;
using ContextIndex.Agent.Scanning;
using ContextIndex.Agent.Security;
using ContextIndex.Agent.State;
using ContextIndex.Agent.Sync;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Projects;

namespace ContextIndex.UnitTests.Agent;

/// <summary>The agent's local parts: token storage, scanner, state, diff, backoff, log, Git remotes and the command line.</summary>
public sealed class AgentLocalTests : IDisposable
{
    private const string Token = "cid_0123456789abcdefghijklmnopqrstuvwxyzABCDEFG";
    private readonly string home = Path.Combine(Path.GetTempPath(), "ci-agent-local-" + Guid.NewGuid().ToString("N")[..12]);

    private string Folder => Path.Combine(home, "folder");

    private void Write(string relative, string content)
    {
        var path = Path.Combine(Folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    // ---- Token storage ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_token_store_of_the_platform_round_trips_and_never_writes_the_token_in_clear_on_windows()
    {
        var paths = AgentPaths.ForCurrentUser(name => name == AgentPaths.HomeVariable ? home : null);
        var store = DeviceTokenStore.ForCurrentUser(paths);
        Assert.Null(store.Read());
        store.Write(Token);
        Assert.Equal(Token, store.Read());
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal("dpapi", store.Protection);
            Assert.DoesNotContain("cid_", Encoding.UTF8.GetString(File.ReadAllBytes(paths.TokenFile)), StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal("file-0600", store.Protection);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(paths.TokenFile));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(paths.StateDirectory));
        }
        Assert.Throws<AgentException>(() => store.Write("not a token"));
        store.Delete();
        Assert.Null(store.Read());
        store.Delete();
    }

    [Fact]
    public void A_token_file_that_others_can_read_is_refused()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "File modes exist on Linux and macOS only.");
        var file = Path.Combine(home, "token");
        var store = new FileTokenStore(file);
        store.Write(Token);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        Assert.Throws<AgentException>(store.Read);
    }

    // ---- Scanner -----------------------------------------------------------------------------------------------------------------------

    private static ClientSyncRules Rules(string secretScan = SecretScanModes.Skip) => new()
    {
        Selection = new FileSelectionSettings { DocumentationExtensions = [".md"], CodeExtensions = [".cs"], GlobalExcludePatterns = ["bin/"] },
        SecretScan = secretScan,
    };

    private static readonly ClientSyncLimits Limits = new() { MaxFileBytes = 1024, MaxFilesPerSource = 100 };

    [Fact]
    public async Task Two_commands_that_open_a_new_state_database_at_the_same_moment_both_succeed()
    {
        // `run --background` polls for the state database while `enroll` creates it: both set up the schema at once.
        for (var attempt = 0; attempt < 40; attempt++)
        {
            var path = Path.Combine(home, "race-" + attempt, "state.db");
            using var start = new Barrier(2);
            AgentStateDb OpenTogether()
            {
                start.SignalAndWait(TestContext.Current.CancellationToken);
                return AgentStateDb.Open(path);
            }
            var first = Task.Run(OpenTogether, TestContext.Current.CancellationToken);
            var second = Task.Run(OpenTogether, TestContext.Current.CancellationToken);
            using var a = await first;
            using var b = await second;
            a.SetMeta("k", "v");
            Assert.Equal("v", b.GetMeta("k"));
        }
    }

    private (AgentStateDb State, AgentRoot Root) NewRoot()
    {
        var state = AgentStateDb.Open(Path.Combine(home, "state", "state.db"));
        var root = new AgentRoot
        {
            RootId = Guid.NewGuid(), LocalPath = Folder, SourceId = Guid.NewGuid(), ProjectId = "u-0123456789", DisplayName = "folder", Kind = SourceKind.Mixed,
            AddedAt = DateTimeOffset.UtcNow,
        };
        state.SaveRoot(root);
        return (state, root);
    }

    [Fact]
    public void The_scanner_applies_the_server_rules_skips_secrets_and_large_files_and_reuses_unchanged_hashes()
    {
        Write("a.md", "alpha");
        Write("src/b.cs", "class B {}");
        Write("bin/c.cs", "class C {}");
        Write("big.md", new string('x', 2000));
        Write("secret.md", "password = \"hunter2hunter2\"");
        Write("local.md", "local");
        Write("id_rsa", "-----BEGIN " + "OPENSSH PRIVATE KEY-----"); // a marker only, split so secret scanners do not flag the test
        var (state, root) = NewRoot();
        using (state)
        {
            var scanner = new AgentScanner();
            var hashed = new List<string>();
            scanner.OnHashed = hashed.Add;
            var result = scanner.Scan(root, Rules(), Limits, ["local.md"], state);
            Assert.Equal(["a.md", "src/b.cs"], result.Files.Select(f => f.Path));
            Assert.Contains(result.Skipped, s => s is { Path: "big.md", Reason: AgentSkipReasons.TooLarge });
            Assert.Contains(result.Skipped, s => s is { Path: "secret.md", Reason: AgentSkipReasons.Secret });
            Assert.Equal(3, hashed.Count);

            hashed.Clear();
            Write("a.md", "alpha, changed");
            var again = scanner.Scan(root, Rules(), Limits, ["local.md"], state);
            Assert.Equal(["a.md"], hashed);
            Assert.Contains(again.Skipped, s => s is { Path: "secret.md", Reason: AgentSkipReasons.Secret });

            // Another secret scan mode reads every file again; "warn" uploads the file and counts it.
            hashed.Clear();
            var warned = scanner.Scan(root, Rules(SecretScanModes.Warn), Limits, ["local.md"], state);
            Assert.Equal(3, hashed.Count);
            Assert.Contains(warned.Files, f => f.Path == "secret.md");
            Assert.Equal(1, warned.SecretWarnings);
            var off = scanner.Scan(root, Rules(SecretScanModes.Off), Limits, [], state);
            Assert.Contains(off.Files, f => f.Path == "local.md");
            Assert.Equal(0, off.SecretWarnings);
        }
    }

    [Fact]
    public void A_cached_result_is_reused_only_under_the_secret_scan_mode_it_was_recorded_with_whatever_else_the_state_says()
    {
        Write("secret.md", "password = \"hunter2hunter2\"");
        var (state, root) = NewRoot();
        using (state)
        {
            var scanner = new AgentScanner();
            Assert.Contains(scanner.Scan(root, Rules(SecretScanModes.Off), Limits, [], state).Files, f => f.Path == "secret.md");
            // What two scans racing in two processes (or a marker written apart from the rows) can leave behind: a folder-level mark of
            // "skip" over rows recorded under "off". The rows carry their own mode, so the file is read again and skipped.
            state.SetMeta("scan.secret-mode", SecretScanModes.Skip);
            state.SetMeta("scan.secret-mode." + root.RootId.ToString("D"), SecretScanModes.Skip);
            var skipped = scanner.Scan(root, Rules(SecretScanModes.Skip), Limits, [], state);
            Assert.DoesNotContain(skipped.Files, f => f.Path == "secret.md");
            Assert.Contains(skipped.Skipped, s => s is { Path: "secret.md", Reason: AgentSkipReasons.Secret });
        }
    }

    [Fact]
    public void Paths_are_reported_in_nfc_and_read_with_their_spelling_on_the_disk()
    {
        var decomposed = "Cafe\u0301.md";
        Write(decomposed, "menu");
        var (state, root) = NewRoot();
        using (state)
        {
            var file = Assert.Single(new AgentScanner().Scan(root, Rules(), Limits, [], state).Files);
            Assert.Equal("Caf\u00e9.md", file.Path);
            Assert.True(File.Exists(Path.Combine(Folder, file.DiskPath)));
            Assert.True(ClientPath.IsValid(file.Path));
        }
    }

    [Fact]
    public void The_limit_of_files_per_folder_keeps_the_first_paths()
    {
        for (var i = 0; i < 5; i++) Write($"f{i}.md", "content " + i);
        var (state, root) = NewRoot();
        using (state)
        {
            var result = new AgentScanner().Scan(root, Rules(), Limits with { MaxFilesPerSource = 3 }, [], state);
            Assert.Equal(["f0.md", "f1.md", "f2.md"], result.Files.Select(f => f.Path));
            Assert.Equal(2, result.Skipped.Count(s => s.Reason == AgentSkipReasons.Limit));
        }
    }

    [Fact]
    public void A_locked_file_is_reported_instead_of_failing_the_scan()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Mandatory file locks exist on Windows only.");
        Write("a.md", "alpha");
        Write("locked.md", "locked");
        var (state, root) = NewRoot();
        using (state)
        using (new FileStream(Path.Combine(Folder, "locked.md"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var result = new AgentScanner().Scan(root, Rules(), Limits, [], state);
            Assert.Equal(["a.md"], result.Files.Select(f => f.Path));
            Assert.Contains(result.Skipped, s => s is { Path: "locked.md", Reason: AgentSkipReasons.Locked });
        }
    }

    [Fact]
    public void Cloud_placeholders_are_recognised_by_their_attributes()
    {
        Assert.True(CloudPlaceholders.IsPlaceholder((FileAttributes)0x00400000 | FileAttributes.Archive));
        Assert.True(CloudPlaceholders.IsPlaceholder((FileAttributes)0x00040000));
        Assert.True(CloudPlaceholders.IsPlaceholder(FileAttributes.Offline));
        Assert.False(CloudPlaceholders.IsPlaceholder(FileAttributes.Archive | FileAttributes.ReadOnly | FileAttributes.Normal));
    }

    [Fact]
    public void Secrets_split_across_read_chunks_are_found_and_binary_files_are_not_scanned()
    {
        Directory.CreateDirectory(Folder);
        var text = Path.Combine(Folder, "long.md");
        File.WriteAllText(text, new string('a', 1024 * 1024 - 10) + " ghp_" + new string('B', 36) + "\n");
        Assert.Equal(SecretPatterns.Kinds.Token, AgentScanner.HashAndScan(text, true, TestContext.Current.CancellationToken).Secret);
        var binary = Path.Combine(Folder, "image.md");
        File.WriteAllBytes(binary, [0, 1, 2, .. Encoding.UTF8.GetBytes(" ghp_" + new string('B', 36))]);
        Assert.Null(AgentScanner.HashAndScan(binary, true, TestContext.Current.CancellationToken).Secret);
    }

    // ---- State, diff, backoff, log -----------------------------------------------------------------------------------------------------

    [Fact]
    public void The_state_database_keeps_hashes_and_paths_but_no_content()
    {
        Write("a.md", "a unique content marker xylophone");
        var (state, root) = NewRoot();
        using (state)
        {
            var file = Assert.Single(new AgentScanner().Scan(root, Rules(), Limits, [], state).Files);
            state.RecordCommitted(root.RootId, new Dictionary<string, string> { [file.Path] = file.Hash });
            var counts = state.Counts(root.RootId);
            Assert.Equal(1, counts.Synced);
            Assert.Equal(0, counts.Pending);
        }
        var bytes = File.ReadAllBytes(Path.Combine(home, "state", "state.db"));
        // The marker has letters outside a-f: a digit string such as "4711" can appear by chance inside a random GUID or a hash in the file.
        Assert.DoesNotContain("xylophone", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void The_diff_finds_upserts_deletes_and_renames()
    {
        var server = new Dictionary<string, string> { ["a.md"] = "h1", ["b.md"] = "h2", ["c.md"] = "h3", ["d.md"] = "h4" };
        var wanted = new Dictionary<string, ClientManifestEntry>
        {
            ["a.md"] = new("a.md", "h1", 1, 0), ["b.md"] = new("b.md", "h2b", 1, 0), ["e.md"] = new("e.md", "h3", 1, 0), ["f.md"] = new("f.md", "h5", 1, 0),
        };
        var changes = ManifestDiff.Compute(server, wanted);
        Assert.Contains(changes, c => c is { Operation: ClientChangeOperation.Upsert, Path: "b.md", Hash: "h2b" });
        Assert.Contains(changes, c => c is { Operation: ClientChangeOperation.Rename, Path: "e.md", From: "c.md" });
        Assert.Contains(changes, c => c is { Operation: ClientChangeOperation.Upsert, Path: "f.md" });
        Assert.Contains(changes, c => c is { Operation: ClientChangeOperation.Delete, Path: "d.md" });
        Assert.Equal(4, changes.Count);
        var applied = ManifestDiff.Apply(server, changes, new HashSet<string> { "f.md" });
        Assert.Equal(new Dictionary<string, string> { ["a.md"] = "h1", ["b.md"] = "h2b", ["e.md"] = "h3" }, applied);
    }

    [Fact]
    public void Backoff_grows_with_jitter_up_to_the_maximum_and_honours_retry_after()
    {
        var backoff = new Backoff(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10), new Random(1));
        var first = backoff.Next();
        Assert.InRange(first, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(1));
        for (var i = 0; i < 10; i++) Assert.InRange(backoff.Next(), TimeSpan.Zero, TimeSpan.FromSeconds(10));
        Assert.InRange(backoff.Next(), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10));
        Assert.Equal(TimeSpan.FromSeconds(3), backoff.Next(TimeSpan.FromSeconds(3)));
        Assert.Equal(TimeSpan.FromSeconds(10), backoff.Next(TimeSpan.FromHours(1)));
    }

    [Fact]
    public void The_log_never_contains_a_token_and_old_files_are_pruned()
    {
        var directory = Path.Combine(home, "logs");
        Directory.CreateDirectory(directory);
        var old = Path.Combine(directory, "agent-20200101.log");
        File.WriteAllText(old, "old");
        var log = new AgentLog(directory);
        Assert.False(File.Exists(old));
        log.Error("Request with " + Token + " failed");
        var text = File.ReadAllText(Directory.EnumerateFiles(directory).Single());
        Assert.DoesNotContain("cid_", text, StringComparison.Ordinal);
        Assert.Contains(SecretPatterns.Placeholder, text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://jane:ghp_secret@github.com/acme/shop.git?x=1", "https://github.com/acme/shop.git")]
    [InlineData("git@github.com:acme/shop.git", "github.com:acme/shop.git")]
    [InlineData("ssh://git@host:2222/acme/shop", "ssh://host:2222/acme/shop")]
    [InlineData("C:/repos/shop", null)]
    [InlineData("/srv/git/shop.git", null)]
    public void Git_remotes_lose_their_credentials(string url, string? expected) => Assert.Equal(expected, GitRemote.Sanitize(url));

    [Fact]
    public void The_git_remote_of_origin_is_read_from_the_config()
    {
        Assert.Equal("https://github.com/acme/shop.git", GitRemote.Parse(
        [
            "[core]", "\tbare = false", "[remote \"upstream\"]", "\turl = https://github.com/other/shop.git", "[remote \"origin\"]",
            "\turl = https://token@github.com/acme/shop.git",
        ]));
    }

    // ---- Command line --------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("abcd-efgh-jkmn", "ABCD-EFGH-JKMN")]
    [InlineData("ABCD EFGH JKMN", "ABCD-EFGH-JKMN")]
    [InlineData("abcdefghjkmo", "ABCD-EFGH-JKM0")]
    public void Enrollment_codes_are_normalized(string code, string expected) => Assert.Equal(expected, AgentCommands.NormalizeCode(code));

    [Fact]
    public void Malformed_enrollment_codes_are_refused_before_sending() =>
        Assert.Throws<AgentException>(() => AgentCommands.NormalizeCode("ABCD-EFGH"));

    [Fact]
    public async Task The_dispatcher_reports_usage_errors_with_exit_code_2_and_help_with_0()
    {
        Task<(int, string, string)> Run(params string[] args) => RunAsync(args);
        var (exit, _, error) = await Run("frobnicate");
        Assert.Equal(AgentExitCodes.Failed, exit);
        Assert.Contains("Unknown command", error, StringComparison.Ordinal);
        (exit, _, error) = await Run("sync", "--bogus");
        Assert.Equal(AgentExitCodes.Failed, exit);
        Assert.Contains("--full", error, StringComparison.Ordinal);
        (exit, _, error) = await Run("add");
        Assert.Equal(AgentExitCodes.Failed, exit);
        (exit, var output, _) = await Run("sync", "--help");
        Assert.Equal(AgentExitCodes.Success, exit);
        Assert.Contains("contextindex-agent sync [dir]", output, StringComparison.Ordinal);
        (exit, output, _) = await Run("--version");
        Assert.Equal(AgentExitCodes.Success, exit);
        Assert.StartsWith("contextindex-agent ", output, StringComparison.Ordinal);
        (exit, _, error) = await Run("enroll", "http://ci.example.com", "--code", "ABCD-EFGH-JKMN");
        Assert.Equal(AgentExitCodes.Failed, exit);
        Assert.Contains("HTTPS", error, StringComparison.Ordinal);
        (exit, _, error) = await Run("sync");
        Assert.Equal(AgentExitCodes.Failed, exit);
        Assert.Contains("not enrolled", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Configure_stores_user_settings_and_shows_where_each_value_comes_from()
    {
        var (exit, output, error) = await RunAsync(["configure", "--scope", "user", "--server", "https://ci.example.com", "--extra-exclude", "tmp/", "--extra-exclude", "*.bak"]);
        Assert.True(exit == 0, error);
        Assert.Contains("https://ci.example.com", output, StringComparison.Ordinal);
        (exit, output, _) = await RunAsync(["configure", "--json"], ("CONTEXTINDEX_AGENT_SERVER", "https://env.example.com"));
        Assert.Equal(0, exit);
        var json = System.Text.Json.Nodes.JsonNode.Parse(output)!;
        Assert.Equal("https://env.example.com", (string?)json["settings"]!["server"]!["value"]);
        Assert.Equal("environment", (string?)json["settings"]!["server"]!["source"]);
        Assert.Equal("user", (string?)json["settings"]!["extraExcludePatterns"]!["source"]);
        (exit, _, error) = await RunAsync(["configure", "--scope", "user", "--proxy", "socks://x"]);
        Assert.Equal(AgentExitCodes.Failed, exit);
        Assert.Contains("proxy", error, StringComparison.Ordinal);
        (exit, _, _) = await RunAsync(["configure", "--scope", "user", "--unset", "server"]);
        Assert.Equal(0, exit);
        Assert.DoesNotContain("server", File.ReadAllText(Path.Combine(home, "agent.json")), StringComparison.Ordinal);
    }

    private async Task<(int, string, string)> RunAsync(string[] args, params (string Name, string Value)[] extra)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var variables = extra.ToDictionary(e => e.Name, e => e.Value);
        variables[AgentPaths.HomeVariable] = home;
        var exit = await AgentApplication.RunAsync(args, output, error, new StringReader(""), true, variables.GetValueOrDefault, TestContext.Current.CancellationToken);
        return (exit, output.ToString(), error.ToString());
    }

    public void Dispose()
    {
        try { Directory.Delete(home, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
