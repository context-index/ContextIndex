// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.IntegrationTests;

/// <summary>The command-line tool (<c>contextindex</c>) as a child process: error handling, option checks, folder specifications, info.</summary>
public sealed class CliTests : IDisposable
{
    private readonly string data = TestPaths.NewTempDirectory("ci-cli-");

    public void Dispose() => TestPaths.TryDeleteDirectory(data);

    private static void AssertNoStackTrace(CliRunner.Result result)
    {
        Assert.DoesNotContain("Unhandled exception", result.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", result.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unreachable_database_server_is_one_error_line_with_exit_code_3()
    {
        var result = await CliRunner.RunAsync(data, new Dictionary<string, string>
        {
            ["ContextIndex__Database__Provider"] = "PostgreSql",
            // Nothing listens on port 1: the connection is refused (or times out after 2 s).
            ["ContextIndex__Database__ConnectionString"] = "Host=127.0.0.1;Port=1;Username=ci;Password=not-used;Database=ci;Timeout=2",
        }, "info");
        AssertNoStackTrace(result);
        Assert.Equal(3, result.ExitCode);
        Assert.StartsWith("error: Cannot reach the database server: ", result.Error, StringComparison.Ordinal);
        Assert.Contains("ContextIndex__Database__ConnectionString", result.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("not-used", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unreachable_download_host_is_one_error_line_with_exit_code_3()
    {
        var result = await CliRunner.RunAsync(data, new Dictionary<string, string> { ["ContextIndex__Models__DownloadBaseUrl"] = "https://127.0.0.1:1/" },
            "models", "download", "multilingual-e5-small");
        AssertNoStackTrace(result);
        Assert.Equal(3, result.ExitCode);
        Assert.Contains("error: Network error: ", result.Error, StringComparison.Ordinal);
        Assert.Contains("HTTPS_PROXY", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Models_list_shows_the_embedding_models_installed_from_hugging_face()
    {
        const string id = "hf-tiny-embed-int8-0123abcd";
        var folder = Path.Combine(data, "models", id);
        Directory.CreateDirectory(folder);
        new ContextIndex.Infrastructure.Embeddings.HfEmbeddingManifest
        {
            Id = id, DisplayName = "tiny-embed (int8, 8 dimensions)", Repository = "acme/tiny-embed", Revision = new string('a', 40),
            OnnxPath = "onnx/model_quantized.onnx", Precision = "int8", Dimensions = 8, License = "mit",
            Files = [new ContextIndex.Infrastructure.Embeddings.HfEmbeddingManifestFile { RemotePath = "onnx/model_quantized.onnx", LocalName = "model.onnx", Sha256 = new string('b', 64), SizeBytes = 2 << 20 }],
        }.Write(folder);
        var result = await CliRunner.RunAsync(data, null, "models", "list");
        AssertNoStackTrace(result);
        Assert.Equal(0, result.ExitCode);
        Assert.Contains($"{id}  installed  2 MB  tiny-embed (int8, 8 dimensions)  [Hugging Face acme/tiny-embed@aaaaaaaaaaaa onnx/model_quantized.onnx; 8 dimensions; mit]",
            result.Output, StringComparison.Ordinal);
        Assert.Contains("multilingual-e5-small", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Unknown option '--bogus' for 'search'. Its options: --project, --mode, --limit, --page, --kind, --branch, --path-prefix, --include-linked.", "search", "orders", "--bogus")]
    [InlineData("Unknown option '--project' for 'index'. Its options: --full, --wait.", "index", "--project", "shop")]
    [InlineData("Unknown option '--force': 'unlock' has no options.", "unlock", "alice", "--force")]
    [InlineData("The option '--project' needs a value.", "search", "orders", "--project")]
    [InlineData("The option '--data' needs a value.", "info", "--data")]
    public async Task Unknown_options_and_options_without_a_value_are_errors_with_the_usage(string message, params string[] arguments)
    {
        var result = await CliRunner.RunAsync(data, null, arguments);
        AssertNoStackTrace(result);
        Assert.Equal(2, result.ExitCode);
        Assert.StartsWith("error: " + message, result.Error, StringComparison.Ordinal);
        Assert.Contains("Usage: contextindex <command>", result.Error, StringComparison.Ordinal);
        Assert.Equal("", result.Output);
    }

    [Fact]
    public async Task Known_options_still_work()
    {
        var result = await CliRunner.RunAsync(data, null, "search", "nothing-indexed-yet", "--mode", "keyword", "--limit", "5");
        Assert.True(result.ExitCode == 0, result.Error);
        Assert.Contains("0 result(s), mode keyword", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Folder_parts_may_come_in_any_order()
    {
        // The usage text shows [;ref=branch][;remote=url]; both orders are the same remote mirror (the last of ref/remote used to
        // decide the Git mode, so remote=...;ref=... became a Ref folder on an empty path).
        foreach (var (id, spec) in new[]
                 {
                     ("mirror-a", "mirror=;kind=mixed;ref=main;remote=https://git.example.org/platform.git"),
                     ("mirror-b", "mirror=;remote=https://git.example.org/platform.git;kind=mixed;ref=main"),
                 })
        {
            var added = await CliRunner.RunAsync(data, null, "projects", "add", id, "--folder", spec);
            Assert.True(added.ExitCode == 0, added.Error);
        }
        var sources = Path.Combine(data, "..", Path.GetFileName(data) + "-sources");
        Directory.CreateDirectory(sources);
        try
        {
            var reference = await CliRunner.RunAsync(data, null, "projects", "add", "pinned", "--folder", $"docs={Path.GetFullPath(sources)};ref=v1.0;kind=documentation");
            Assert.True(reference.ExitCode == 0, reference.Error);
            var list = await CliRunner.RunAsync(data, null, "projects", "list");
            Assert.True(list.ExitCode == 0, list.Error);
            var mirrors = list.Output.Split('\n').Where(l => l.Contains("- mirror:", StringComparison.Ordinal)).Select(l => l.Trim()).ToList();
            Assert.Equal(2, mirrors.Count);
            Assert.All(mirrors, m => Assert.Equal("- mirror:  [Mixed, git RemoteMirror main, remote https://git.example.org/platform.git]", m));
            Assert.Contains("[Documentation, git Ref v1.0]", list.Output, StringComparison.Ordinal);
        }
        finally
        {
            TestPaths.TryDeleteDirectory(sources);
        }
    }

    [Fact]
    public async Task Commands_that_change_state_are_audited_as_the_operating_system_user_on_the_cli_channel()
    {
        var sources = Path.Combine(data, "..", Path.GetFileName(data) + "-audited");
        Directory.CreateDirectory(sources);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(sources, "readme.md"), "# Audited from the command line\n", TestContext.Current.CancellationToken);
            foreach (var arguments in new[]
                     {
                         new[] { "projects", "add", "cli-audited", "--folder", $"docs={Path.GetFullPath(sources)};git=none;kind=documentation" },
                         ["index", "cli-audited"], ["backup", "--management-only"],
                     })
            {
                var result = await CliRunner.RunAsync(data, null, arguments);
                Assert.True(result.ExitCode == 0, string.Join(" ", arguments) + ": " + result.Error);
            }
            var rows = new List<(string Actor, string? ActorId, string? Channel, string Action)>();
            await using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(data, "contextindex.db")};Pooling=False"))
            {
                await connection.OpenAsync(TestContext.Current.CancellationToken);
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT Actor, ActorId, Channel, Action FROM ci_audit_events ORDER BY Id";
                await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
                while (await reader.ReadAsync(TestContext.Current.CancellationToken))
                    rows.Add((reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.GetString(3)));
            }
            var expected = "cli:" + Environment.UserName;
            foreach (var action in new[] { "project.created", "indexing.run-queued", "indexing.run-finished", "backup.created" })
                Assert.Contains(rows, r => r.Action == action && r.Actor == expected && r.Channel == "cli" && r.ActorId is null);
        }
        finally
        {
            TestPaths.TryDeleteDirectory(sources);
        }
    }

    [Theory]
    [InlineData("docs=/tmp;colour=red", "unknown part 'colour='")]
    [InlineData("docs=/tmp;code", "'code' must look like key=value")]
    [InlineData("docs=/tmp;git=7", "'7' is not a valid git= value. Use one of: Auto, WorkingTree, Ref, RemoteMirror, None.")]
    // ClientSync is internal (client agent personal projects): a user can neither choose it nor see it listed.
    [InlineData("docs=/tmp;git=ClientSync", "'ClientSync' is not a valid git= value. Use one of: Auto, WorkingTree, Ref, RemoteMirror, None.")]
    [InlineData("docs=/tmp;kind=code;kind=mixed", "'kind=' is given twice.")]
    [InlineData(";kind=code", "must start with name=path")]
    public async Task Invalid_folder_parts_are_errors(string spec, string message)
    {
        var result = await CliRunner.RunAsync(data, null, "projects", "add", "invalid", "--folder", spec);
        AssertNoStackTrace(result);
        Assert.Equal(2, result.ExitCode);
        Assert.Contains(message, result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Info_json_is_complete_and_consistent_with_the_version_text()
    {
        var info = await CliRunner.RunAsync(data, null, "info");
        var json = await CliRunner.RunAsync(data, null, "info", "--json");
        Assert.True(info.ExitCode == 0, info.Error);
        Assert.True(json.ExitCode == 0, json.Error);
        Assert.Equal(info.Output, json.Output);
        // The version is written as it is ('+' of development builds, not the escape sequence of the default encoder).
        Assert.Contains($"\"version\": \"{Core.Versioning.ProductInfo.Current.Version}\"", json.Output, StringComparison.Ordinal);

        var root = System.Text.Json.JsonDocument.Parse(json.Output).RootElement;
        var version = await CliRunner.RunAsync(data, null, "version");
        Assert.True(version.ExitCode == 0, version.Error);
        var lines = version.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith($"ContextIndex {root.GetProperty("version").GetString()} ({root.GetProperty("channel").GetString()}", lines[0], StringComparison.Ordinal);
        if (root.GetProperty("buildTime").GetString() is { } built) Assert.Contains("built " + built, lines[0], StringComparison.Ordinal);
        Assert.Equal($"Runtime: {root.GetProperty("runtime").GetString()} ({root.GetProperty("runtimeIdentifier").GetString()})", lines[1]);
        Assert.Equal($"Plugin API: {root.GetProperty("pluginApi").GetInt32()}", lines[2]);
        foreach (var property in new[] { "commit", "buildTimeApproximate", "dataDirectory", "database", "databaseSource", "connection", "projects" })
            Assert.True(root.TryGetProperty(property, out _), property);
        // Every property is camelCase, also those of the models (they used to be "Id" next to "installed").
        var model = root.GetProperty("models").EnumerateArray().First();
        Assert.Equal(["id", "displayName", "installed"], model.EnumerateObject().Select(p => p.Name));
        Assert.Equal("multilingual-e5-small", model.GetProperty("id").GetString());
    }
}
