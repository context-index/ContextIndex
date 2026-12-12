// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Parity;

/// <summary>
/// The command-line tool in this process: parsing and help, remote mode against the test server (the HTTP API with an API key from a file;
/// the key's owner is the audited actor) and local mode on a temporary data directory (audited as cli:&lt;user&gt;, change signals for a
/// running server, the folder kind chosen from the files).
/// </summary>
[Collection(nameof(CliParityTests))]
public sealed class CliParityTests(CliParityTests.Fixture fixture) : IClassFixture<CliParityTests.Fixture>, IDisposable
{
    /// <summary>
    /// The data directory of local mode, one per test: a test that creates the first administrator must not find the one another test of
    /// the class created (the order of the tests is not fixed).
    /// </summary>
    private readonly string localData = TestPaths.NewTempDirectory("ci-cli-local-");

    public void Dispose() => TestPaths.TryDeleteDirectory(localData);

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string AdminKeyFile { get; } = Path.Combine(Path.GetTempPath(), "ci-cli-admin-" + Guid.NewGuid().ToString("N") + ".key");
        public string ReadKeyFile { get; } = Path.Combine(Path.GetTempPath(), "ci-cli-read-" + Guid.NewGuid().ToString("N") + ".key");

        public async ValueTask InitializeAsync()
        {
            var admin = await EnsureAdminAsync();
            await CreateIndexedProjectAsync("alpha", new Dictionary<string, string> { ["alpha.md"] = "# Alpha\n\nAlpha content.\n" });
            await CreateIndexedProjectAsync("beta", new Dictionary<string, string> { ["beta.md"] = "# Beta\n" });
            await File.WriteAllTextAsync(AdminKeyFile, await CreateScopedKeyAsync(admin, [ApiKeyScopes.Admin]));
            await File.WriteAllTextAsync(ReadKeyFile, await CreateKeyAsync(admin));
            RemoteApi.HandlerFactory = () => Server.CreateHandler();
        }

        public override async ValueTask DisposeAsync()
        {
            RemoteApi.HandlerFactory = null;
            File.Delete(AdminKeyFile);
            File.Delete(ReadKeyFile);
            await base.DisposeAsync();
        }
    }

    private sealed record Result(int ExitCode, string Output, string Error);

    private static Task<Result> RunAsync(params string[] args) => RunAsync(null, args);

    /// <summary>Runs the tool in this process; <paramref name="secrets"/> are its secret variables for this run only (never the process
    /// environment, which test classes running in parallel share).</summary>
    private static async Task<Result> RunAsync(IReadOnlyDictionary<string, string>? secrets, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exit = await CliApplication.RunAsync(args, output, error, new StringReader(""), inputRedirected: true, secrets);
        return new Result(exit, output.ToString(), error.ToString());
    }

    [Fact]
    public async Task Diagnostics_reports_the_same_build_state_over_the_API_CLI_and_MCP()
    {
        var expected = fixture.Services.GetRequiredService<Infrastructure.Plugins.HostBuildState>().State;
        var result = await RemoteAsync("diagnostics", "--json");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(expected, JsonNode.Parse(result.Output)!["buildState"]!.GetValue<string>());
        Assert.Equal(expected, new ContextIndex.Mcp.KnowledgeTools(fixture.Services).GetBuildState());
    }

    private Task<Result> RemoteAsync(params string[] args) => RunAsync([.. args, "--server", "http://localhost", "--api-key-file", fixture.AdminKeyFile]);

    private Task<Result> LocalAsync(params string[] args) => RunAsync([.. args, "--data", localData]);

    private Task<Result> SetupAdminAsync(string user) =>
        RunAsync(new Dictionary<string, string> { ["CONTEXTINDEX_ADMIN_PASSWORD"] = "Local-Cli-Password-1" }, "setup-admin", user, "--data", localData);

    private async Task<AuditEvent> AuditedAsync(string action)
    {
        using var scope = fixture.Services.CreateScope();
        var match = await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Where(e => e.Action == action)
            .OrderByDescending(e => e.Id).FirstOrDefaultAsync(TestContext.Current.CancellationToken);
        Assert.True(match is not null, $"No audit event {action}.");
        return match!;
    }

    [Fact]
    public async Task Users_delete_names_the_chat_conversations_and_deletes_them_with_the_account()
    {
        var id = await fixture.CreateUserAsync("dora-cli", Roles.Reader);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ContextIndex.Modules.Chat.Conversations.IChatDb>();
            db.ChatConversations.Add(new ContextIndex.Modules.Chat.Conversations.ChatConversation { UserId = id, Title = "Orders" });
            await db.SaveChangesAsync();
        }
        // No terminal and no --yes: the question names the conversation and nothing is deleted.
        var refused = await RemoteAsync("users", "delete", "dora-cli");
        Assert.NotEqual(0, refused.ExitCode);
        Assert.Contains("1 chat conversation(s)", refused.Error, StringComparison.Ordinal);
        var deleted = await RemoteAsync("users", "delete", "dora-cli", "--yes");
        Assert.True(deleted.ExitCode == 0, deleted.Error);
        using (var scope = fixture.Services.CreateScope())
            Assert.False(await scope.ServiceProvider.GetRequiredService<ContextIndex.Modules.Chat.Conversations.IChatDb>().ChatConversations
                .AnyAsync(c => c.UserId == id));
    }

    [Fact]
    public async Task Turning_on_the_automatic_deletion_of_conversations_asks_once_more_like_the_dialog()
    {
        try
        {
            // No terminal to ask on and no --yes: refused, nothing saved.
            var refused = await RemoteAsync("chat", "settings", "set", "--set", "retentionDays=90");
            Assert.NotEqual(0, refused.ExitCode);
            Assert.Contains("--yes", refused.Error, StringComparison.Ordinal);
            Assert.Equal(0, (int)JsonNode.Parse((await RemoteAsync("chat", "settings", "show", "--json")).Output)!["retentionDays"]!);

            var saved = await RemoteAsync("chat", "settings", "set", "--set", "retentionDays=90", "--yes");
            Assert.True(saved.ExitCode == 0, saved.Error);
            Assert.Equal(90, (int)JsonNode.Parse((await RemoteAsync("chat", "settings", "show", "--json")).Output)!["retentionDays"]!);
            // A longer period deletes less: no second question.
            var longer = await RemoteAsync("chat", "settings", "set", "--set", "retentionDays=365");
            Assert.True(longer.ExitCode == 0, longer.Error);
        }
        finally
        {
            var never = await RemoteAsync("chat", "settings", "set", "--set", "retentionDays=0");
            Assert.True(never.ExitCode == 0, never.Error);
        }
    }

    [Fact]
    public async Task First_time_settings_accept_omitted_properties_and_reject_misspellings()
    {
        var saved = await RemoteAsync("notifications", "set", "--set", "Email.HOST=smtp.example.org",
            "--set", "email.userName=operator", "--set", "email.fromAddress=operator@example.org");
        Assert.True(saved.ExitCode == 0, saved.Error);
        var shown = await RemoteAsync("notifications", "show", "--json");
        var email = JsonNode.Parse(shown.Output)!["settings"]!["email"]!;
        Assert.Equal("smtp.example.org", (string?)email["host"]);
        Assert.Equal("operator", (string?)email["userName"]);
        Assert.Equal("operator@example.org", (string?)email["fromAddress"]);
        var typo = await RemoteAsync("notifications", "set", "--set", "email.hots=x");
        Assert.Equal(2, typo.ExitCode);
        Assert.Contains("Unknown setting", typo.Error, StringComparison.Ordinal);
        var keys = await LocalAsync("settings", "keys", "--json");
        Assert.Contains("embeddingCpuLimitPercent", keys.Output, StringComparison.Ordinal);
        var local = await LocalAsync("settings", "set", "--set", "embeddingCpuLimitPercent=50");
        Assert.True(local.ExitCode == 0, local.Error);
    }

    [Fact]
    public async Task Help_is_generated_from_the_catalog_and_options_are_checked()
    {
        var help = await RunAsync("--help");
        Assert.Equal(0, help.ExitCode);
        foreach (var command in CliCatalog.All) Assert.Contains(command.Name, help.Output, StringComparison.Ordinal);
        var add = await RunAsync("projects", "add", "--help");
        Assert.Contains("HTTP API: POST /api/v1/manage/projects", add.Output, StringComparison.Ordinal);
        Assert.Contains("Audited: project.created", add.Output, StringComparison.Ordinal);
        var unknown = await RunAsync("projects", "frobnicate");
        Assert.Equal(2, unknown.ExitCode);
        Assert.StartsWith("error: Unknown command 'projects frobnicate'.", unknown.Error, StringComparison.Ordinal);
        var remoteOnly = await RunAsync("embedding", "hardware", "pin", "default", "cpu");
        Assert.Equal(2, remoteOnly.ExitCode);
        Assert.Contains("--server", remoteOnly.Error, StringComparison.Ordinal);
        var localOnly = await RunAsync("migrate", "--server", "http://localhost");
        Assert.Equal(2, localOnly.ExitCode);
        Assert.StartsWith("error: Unknown option '--server' for 'migrate'.", localOnly.Error, StringComparison.Ordinal);
        var flagWithValue = await RunAsync("projects", "list", "--json=yes");
        Assert.StartsWith("error: The option '--json' takes no value.", flagWithValue.Error, StringComparison.Ordinal);
        var badServer = await RunAsync("users", "list", "--server", "ftp://example", "--api-key-file", fixture.AdminKeyFile);
        Assert.StartsWith("error: --server must be an http or https address", badServer.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remote_users_are_created_and_listed_as_the_key_owner_and_a_read_only_key_gets_exit_code_4()
    {
        var created = await RunAsync(new Dictionary<string, string> { ["CONTEXTINDEX_USER_PASSWORD"] = "Remote-Cli-Password-1" },
            "users", "create", "remote-cli-user", "--role", "reader", "--display-name", "Remote CLI", "--server", "http://localhost", "--api-key-file", fixture.AdminKeyFile);
        Assert.True(created.ExitCode == 0, created.Error);
        var audit = await AuditedAsync("user.created");
        Assert.Equal("api", audit.Channel);
        var list = await RemoteAsync("users", "list", "--json");
        Assert.Contains("remote-cli-user", list.Output, StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Array, JsonDocument.Parse(list.Output).RootElement.ValueKind);
        var refused = await RunAsync("users", "list", "--server", "http://localhost", "--api-key-file", fixture.ReadKeyFile);
        Assert.Equal(4, refused.ExitCode);
        Assert.Contains("403", refused.Error, StringComparison.Ordinal);
        var missingKey = await RunAsync("users", "list", "--server", "http://localhost");
        Assert.Equal(2, missingKey.ExitCode);
        Assert.Contains("CONTEXTINDEX_API_KEY", missingKey.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remote_projects_are_updated_indexed_and_followed()
    {
        var updated = await RemoteAsync("projects", "update", "alpha", "--description", "Changed from the CLI", "--schedule", "manual");
        Assert.True(updated.ExitCode == 0, updated.Error);
        var shown = JsonDocument.Parse((await RemoteAsync("projects", "show", "alpha", "--json")).Output).RootElement;
        Assert.Equal("Changed from the CLI", shown.GetProperty("description").GetString());
        Assert.Equal("Manual", shown.GetProperty("indexingMode").GetString());
        Assert.Equal(0, (await RemoteAsync("projects", "disable", "alpha")).ExitCode);
        Assert.False(JsonDocument.Parse((await RemoteAsync("projects", "show", "alpha", "--json")).Output).RootElement.GetProperty("enabled").GetBoolean());
        Assert.Equal(0, (await RemoteAsync("projects", "enable", "alpha")).ExitCode);
        var queued = await RemoteAsync("index", "alpha", "--wait");
        Assert.True(queued.ExitCode is 0 or 1, queued.Error);
        Assert.Contains("alpha: run ", queued.Output, StringComparison.Ordinal);
        var runs = JsonDocument.Parse((await RemoteAsync("runs", "list", "--project", "alpha", "--json")).Output).RootElement;
        var runId = runs.GetProperty("items").EnumerateArray().First().GetProperty("id").GetString()!;
        var run = JsonDocument.Parse((await RemoteAsync("runs", "show", runId, "--json")).Output).RootElement;
        Assert.Equal("alpha", run.GetProperty("run").GetProperty("projectId").GetString());
        // A destructive command without a terminal needs --yes, like the confirmation dialog.
        var remove = await RemoteAsync("projects", "remove", "beta");
        Assert.Equal(2, remove.ExitCode);
        Assert.Contains("--yes", remove.Error, StringComparison.Ordinal);
    }

    /// <summary>Counts the requests of each HTTP method (the CLI must send exactly one DELETE, however long the deletion takes).</summary>
    private sealed class MethodCounter(HttpMessageHandler inner, List<string> methods) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (methods) methods.Add($"{request.Method} {request.RequestUri?.AbsolutePath}");
            return base.SendAsync(request, cancellationToken);
        }
    }

    [Fact]
    public async Task Remote_project_removal_sends_exactly_one_delete_and_reports_what_was_removed()
    {
        await fixture.CreateIndexedProjectAsync("removed-by-cli", new Dictionary<string, string> { ["removed.md"] = "# Removed\n" });
        var requests = new List<string>();
        RemoteApi.HandlerFactory = () => new MethodCounter(fixture.Server.CreateHandler(), requests);
        Result result;
        try
        {
            result = await RemoteAsync("projects", "remove", "removed-by-cli", "--yes");
        }
        finally
        {
            RemoteApi.HandlerFactory = () => fixture.Server.CreateHandler();
        }
        Assert.True(result.ExitCode == 0, result.Error);
        Assert.Contains("Project 'removed-by-cli' deleted (databases removed: sqlite removed-by-cli-", result.Output, StringComparison.Ordinal);
        Assert.Single(requests, r => r.StartsWith("DELETE ", StringComparison.Ordinal));

        var status = JsonDocument.Parse((await RemoteAsync("projects", "deletion", "removed-by-cli", "--json")).Output).RootElement;
        Assert.Equal("completed", status.GetProperty("state").GetString());
        var again = await RemoteAsync("projects", "remove", "removed-by-cli", "--yes");
        Assert.Equal(2, again.ExitCode);
        Assert.Contains("(404)", again.Error, StringComparison.Ordinal);

        var orphans = await RemoteAsync("storage", "orphans", "--json");
        Assert.True(orphans.ExitCode == 0, orphans.Error);
        Assert.Empty(JsonDocument.Parse(orphans.Output).RootElement.GetProperty("orphans").EnumerateArray());
        // Removing databases with an API key is infrastructure (off by default); local mode on the data directory works.
        var remote = await RemoteAsync("storage", "orphans-remove", "--all", "--yes");
        Assert.Equal(4, remote.ExitCode);
        Assert.Contains("AllowInfrastructureWithApiKeys", remote.Error, StringComparison.Ordinal);
        var local = await LocalAsync("storage", "orphans-remove", "--all", "--yes");
        Assert.True(local.ExitCode == 0, local.Error);
        Assert.Contains("Removed 0, failed 0.", local.Output, StringComparison.Ordinal);
        var unconfirmed = await LocalAsync("storage", "orphans-remove", "--all");
        Assert.Equal(2, unconfirmed.ExitCode);
    }

    [Fact]
    public async Task Remote_settings_change_one_value_and_print_the_change()
    {
        var before = JsonDocument.Parse((await RemoteAsync("settings", "show", "--json")).Output).RootElement.GetProperty("defaultIntervalMinutes").GetInt32();
        var changed = await RemoteAsync("settings", "set", "--set", $"defaultIntervalMinutes={before + 7}");
        Assert.True(changed.ExitCode == 0, changed.Error);
        Assert.Contains($"defaultIntervalMinutes: {before} → {before + 7}", changed.Output, StringComparison.Ordinal);
        Assert.Equal("api", (await AuditedAsync("settings.updated")).Channel);
        var unknown = await RemoteAsync("settings", "set", "--set", "noSuchSetting=1");
        Assert.Equal(2, unknown.ExitCode);
        Assert.Contains("Unknown setting 'noSuchSetting'", unknown.Error, StringComparison.Ordinal);
        var hardware = await RemoteAsync("embedding", "hardware", "show", "--json");
        Assert.True(hardware.ExitCode == 0, hardware.Error);
    }

    [Fact]
    public async Task Remote_api_keys_are_issued_once_and_revoked()
    {
        var created = await RemoteAsync("api-keys", "create", "--name", "cli-issued", "--scope", "write", "--expires-in-days", "7", "--json");
        Assert.True(created.ExitCode == 0, created.Error);
        var key = JsonDocument.Parse(created.Output).RootElement;
        Assert.StartsWith("cix_", key.GetProperty("secret").GetString(), StringComparison.Ordinal);
        var revoke = await RemoteAsync("api-keys", "revoke", key.GetProperty("prefix").GetString()!, "--yes");
        Assert.True(revoke.ExitCode == 0, revoke.Error);
        Assert.Equal("api", (await AuditedAsync("apikey.revoked")).Channel);
    }

    [Fact]
    public async Task Local_mode_issues_keys_for_named_users_detects_folder_kinds_signals_changes_and_audits_as_cli()
    {
        var setup = await SetupAdminAsync("localadmin");
        Assert.True(setup.ExitCode == 0, setup.Error);
        var noUser = await LocalAsync("api-keys", "create", "--name", "ci", "--scope", "admin", "--no-expiry");
        Assert.Equal(2, noUser.ExitCode);
        Assert.Contains("--user", noUser.Error, StringComparison.Ordinal);
        var noExpiry = await LocalAsync("api-keys", "create", "--name", "ci", "--user", "localadmin", "--scope", "admin");
        Assert.Contains("--expires-in-days", noExpiry.Error, StringComparison.Ordinal);
        var key = await LocalAsync("api-keys", "create", "--name", "ci", "--user", "localadmin", "--scope", "admin", "--expires-in-days", "30");
        Assert.True(key.ExitCode == 0, key.Error);
        Assert.StartsWith("cix_", key.Output.Trim(), StringComparison.Ordinal);

        var sources = Path.Combine(localData, "..", Path.GetFileName(localData) + "-src");
        Directory.CreateDirectory(Path.Combine(sources, "src"));
        try
        {
            for (var i = 0; i < 5; i++) await File.WriteAllTextAsync(Path.Combine(sources, "src", $"File{i}.cs"), "class A {}", TestContext.Current.CancellationToken);
            var added = await LocalAsync("projects", "add", "detected", "--folder", $"code={Path.GetFullPath(sources)}");
            Assert.True(added.ExitCode == 0, added.Error);
            Assert.Contains("kind=code", added.Error, StringComparison.Ordinal);
            var project = JsonDocument.Parse((await LocalAsync("projects", "show", "detected", "--json")).Output).RootElement;
            Assert.Equal("Code", project.GetProperty("folders")[0].GetProperty("kind").GetString());
            var missing = await LocalAsync("projects", "add", "unreadable", "--folder", "docs=/no/such/folder/anywhere");
            Assert.Equal(2, missing.ExitCode);
            Assert.Contains("kind=", missing.Error, StringComparison.Ordinal);
        }
        finally
        {
            TestPaths.TryDeleteDirectory(sources);
        }
        Assert.True(Directory.EnumerateFiles(Path.Combine(localData, "signals"), "*.json").Any(), "A project change must be signalled to a running server.");
        var audit = JsonDocument.Parse((await LocalAsync("audit", "query", "--action", "apikey.created", "--json")).Output).RootElement;
        var entry = audit.EnumerateArray().First();
        Assert.Equal("cli", entry.GetProperty("channel").GetString());
        Assert.Equal("cli:" + Environment.UserName, entry.GetProperty("actor").GetString());
    }

    [Fact]
    public async Task A_running_server_picks_up_the_changes_signalled_by_the_cli()
    {
        var paths = fixture.Services.GetRequiredService<Core.Settings.IDataPaths>();
        Assert.True(Infrastructure.Events.ExternalChangeSignals.TryWrite(paths, new Core.Events.SettingsChanged("system")));
        var directory = Infrastructure.Events.ExternalChangeSignals.Directory(paths);
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (Directory.EnumerateFiles(directory, "*.json").Any() && DateTime.UtcNow < deadline)
            await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Empty(Directory.EnumerateFiles(directory, "*.json"));
    }

    private sealed class Recording(HttpMessageHandler inner, List<string?> commands) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            commands.Add(request.Headers.TryGetValues(RemoteApi.CommandHeader, out var values) ? values.Single() : null);
            return base.SendAsync(request, cancellationToken);
        }
    }

    [Fact]
    public async Task A_remote_run_names_its_command_once_for_the_feature_usage_and_the_key_is_allow_listed()
    {
        var commands = new List<string?>();
        RemoteApi.HandlerFactory = () => new Recording(fixture.Server.CreateHandler(), commands);
        try
        {
            // settings set: a GET and a PUT; only the first request names the command.
            var result = await RemoteAsync("settings", "set", "--set", "defaultIntervalMinutes=60");
            Assert.True(result.ExitCode == 0, result.Error);
        }
        finally
        {
            RemoteApi.HandlerFactory = () => fixture.Server.CreateHandler();
        }
        Assert.Equal(["settings.set.remote", null], commands);
        Assert.True(Core.Usage.FeatureUsageKeys.IsAllowed("cli:settings.set.remote"));
        Assert.True(Core.Usage.FeatureUsageKeys.IsAllowed("cli:projects.add.local"));
        Assert.False(Core.Usage.FeatureUsageKeys.IsAllowed("cli:embedding.hardware.pin.local"));
    }

    [Fact]
    public async Task Every_system_setting_is_listed_and_settable_by_name_without_a_change_of_the_cli()
    {
        var keys = JsonDocument.Parse((await LocalAsync("settings", "keys", "--json")).Output).RootElement.EnumerateArray()
            .Select(k => k.GetProperty("name").GetString()!).ToList();
        var properties = JsonSerializer.SerializeToNode(new Core.Settings.SystemSettings(), CliOutput.Web)!.AsObject().Select(p => p.Key);
        Assert.All(properties, p => Assert.Contains(keys, k => k == p || k.StartsWith(p + ".", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Remote_diagnostics_watch_state_storage_and_hardware_fit()
    {
        var diagnostics = await RemoteAsync("diagnostics", "--json");
        Assert.True(diagnostics.ExitCode == 0, diagnostics.Error);
        Assert.True(JsonDocument.Parse(diagnostics.Output).RootElement.GetProperty("databaseOk").GetBoolean());
        var watch = await RemoteAsync("indexing", "watch", "--json");
        Assert.True(watch.ExitCode == 0, watch.Error);
        Assert.Contains("alpha", watch.Output, StringComparison.Ordinal);
        Assert.Equal(0, (await RemoteAsync("monitoring", "knowledge-storage")).ExitCode);
        var fit = await RemoteAsync("embedding", "hardware", "fit", "--bytes", "120000000", "--json");
        Assert.True(fit.ExitCode == 0, fit.Error);
        var missing = await RemoteAsync("embedding", "hardware", "fit");
        Assert.Equal(2, missing.ExitCode);
        Assert.Contains("--bytes", missing.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remote_embedding_consistency_sessions_placement_and_vector_space()
    {
        var threshold = await RemoteAsync("embedding", "hardware", "consistency", "--threshold", "0.9995");
        Assert.True(threshold.ExitCode == 0, threshold.Error);
        Assert.Equal("api", (await AuditedAsync("embedding-hardware.consistency-changed")).Channel);
        var policy = await RemoteAsync("embedding", "hardware", "consistency", "--policy", "continue-mark");
        Assert.True(policy.ExitCode == 0, policy.Error);
        var overview = JsonDocument.Parse((await RemoteAsync("embedding", "hardware", "show", "--json")).Output).RootElement;
        Assert.Equal(0.9995, overview.GetProperty("consistencyThresholdOwn").GetDouble());   // kept when only the policy changes
        Assert.Equal("continue-mark", overview.GetProperty("fallbackPolicyOwn").GetString());
        Assert.Equal(0, (await RemoteAsync("embedding", "hardware", "consistency", "--policy", "default", "--threshold", "default")).ExitCode);
        Assert.Equal(2, (await RemoteAsync("embedding", "hardware", "consistency")).ExitCode);

        var sessions = await RemoteAsync("embedding", "hardware", "sessions", "2");
        Assert.True(sessions.ExitCode == 0, sessions.Error);
        Assert.Equal("api", (await AuditedAsync("embedding-hardware.sessions-changed")).Channel);
        Assert.Equal(0, (await RemoteAsync("embedding", "hardware", "sessions", "auto")).ExitCode);
        Assert.Equal(2, (await RemoteAsync("embedding", "hardware", "sessions", "9")).ExitCode);

        Assert.Equal(2, (await RemoteAsync("embedding", "hardware", "placement", "default", "no.such.strategy", "--setting", "a=b")).ExitCode);
        var unconfirmed = await RemoteAsync("embedding", "hardware", "vector-space", "switch", "default", "cpu");
        Assert.NotEqual(0, unconfirmed.ExitCode);
        Assert.Contains("--yes", unconfirmed.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remote_vector_checks_decisions_and_spot_checks()
    {
        var hours = await RemoteAsync("embedding", "hardware", "vector-checks", "--spot-check-hours", "24");
        Assert.True(hours.ExitCode == 0, hours.Error);
        Assert.Equal("api", (await AuditedAsync("embedding-hardware.vector-checks-changed")).Channel);
        var days = await RemoteAsync("embedding", "hardware", "vector-checks", "--device-gone-days", "3");
        Assert.True(days.ExitCode == 0, days.Error);
        var overview = JsonDocument.Parse((await RemoteAsync("embedding", "hardware", "show", "--json")).Output).RootElement;
        Assert.Equal(24, overview.GetProperty("spotCheckHoursOwn").GetInt32());   // kept when only the days change
        Assert.Equal(3, overview.GetProperty("deviceGoneDaysOwn").GetInt32());
        Assert.Equal(0, (await RemoteAsync("embedding", "hardware", "vector-checks", "--spot-check-hours", "default", "--device-gone-days", "default")).ExitCode);
        Assert.Equal(2, (await RemoteAsync("embedding", "hardware", "vector-checks")).ExitCode);
        Assert.Equal(2, (await RemoteAsync("embedding", "hardware", "vector-checks", "--spot-check-hours", "99999")).ExitCode);

        var human = await RemoteAsync("embedding", "hardware", "show");
        Assert.True(human.ExitCode == 0, human.Error);
        var missing = await RemoteAsync("embedding", "hardware", "vector-space", "decide", "default", "--yes");
        Assert.Equal(2, missing.ExitCode);
        Assert.Contains("--decision", missing.Error, StringComparison.Ordinal);
        Assert.Equal(2, (await RemoteAsync("embedding", "hardware", "vector-space", "decide", "default", "--decision", "maybe", "--yes")).ExitCode);
        Assert.NotEqual(0, (await RemoteAsync("embedding", "hardware", "vector-space", "check", "no-such-profile")).ExitCode);
    }

    [Fact]
    public void The_overview_prints_a_vector_space_with_its_identity_last_check_and_pending_decision()
    {
        var space = JsonNode.Parse("""
            {"modelKey":"e5-small@q4","referenceDevice":"gpu:abc","referenceDeviceName":"RTX 5080","referenceDriver":"32.0.15.6094",
             "referenceRuntime":"1.23.0","referenceOs":"Windows 10.0.26300","otherMachine":true,
             "lastCheck":{"at":"2026-11-25T10:00:00+00:00","device":"cpu","minCosine":0.9981,"consistent":false,"trigger":"spot-check","change":"driver"},
             "nextSpotCheck":"2026-12-02T10:00:00+00:00","policy":"pause","state":"paused","marked":0,
             "decision":{"kind":"device-gone","since":"2026-11-20T08:00:00+00:00","device":"gpu:abc","deviceName":"RTX 5080"}}
            """)!.AsObject();
        var text = string.Join('\n', ContextIndex.Cli.Commands.EmbeddingCommands.VectorSpaceLines("default", space));
        Assert.Contains("default: e5-small@q4, made on RTX 5080 (driver 32.0.15.6094, ONNX Runtime 1.23.0, OS Windows 10.0.26300), on another machine", text, StringComparison.Ordinal);
        Assert.Contains("last check: 2026-11-25T10:00:00+00:00 on cpu (spot-check, driver changed), min cosine 0.998100: vectors differ", text, StringComparison.Ordinal);
        Assert.Contains("next spot check: 2026-12-02T10:00:00+00:00", text, StringComparison.Ordinal);
        Assert.Contains("policy: pause, state paused", text, StringComparison.Ordinal);
        Assert.Contains("decision pending: device-gone since 2026-11-20T08:00:00+00:00 (RTX 5080); answer with: contextindex embedding hardware vector-space decide default", text,
            StringComparison.Ordinal);
        var empty = ContextIndex.Cli.Commands.EmbeddingCommands.VectorSpaceLines("p", JsonNode.Parse("""{"modelKey":"k","policy":"pause"}""")!.AsObject()).ToList();
        Assert.Equal(["  p: k, no vectors yet", "    last check: none yet", "    policy: pause"], empty);
    }

    [Fact]
    public async Task Database_infrastructure_works_locally_and_is_signalled_to_a_running_server()
    {
        var setup = await SetupAdminAsync("infraadmin");
        Assert.True(setup.ExitCode == 0, setup.Error);
        var signals = Path.Combine(localData, "signals");
        var before = Directory.Exists(signals) ? Directory.EnumerateFiles(signals, "*.json").Count() : 0;
        var set = await LocalAsync("storage", "set-default", "sqlite");
        Assert.True(set.ExitCode == 0, set.Error);
        Assert.Equal("sqlite", JsonDocument.Parse((await LocalAsync("storage", "defaults", "--json")).Output).RootElement.GetProperty("defaultProvider").GetString());
        Assert.True(Directory.EnumerateFiles(signals, "*.json").Count() > before);
        var audit = JsonDocument.Parse((await LocalAsync("audit", "query", "--action", "storage.defaults-updated", "--json")).Output).RootElement.EnumerateArray().First();
        Assert.Equal("cli", audit.GetProperty("channel").GetString());
        // Remote with an admin key: refused while the server does not allow infrastructure changes with API keys.
        var remote = await RemoteAsync("storage", "set-default", "sqlite");
        Assert.Equal(4, remote.ExitCode);
        Assert.Contains("AllowInfrastructureWithApiKeys", remote.Error, StringComparison.Ordinal);
    }
}
