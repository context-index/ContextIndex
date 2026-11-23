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

    [Theory]
    [InlineData("Unknown option '--bogus' for 'search'. Its options: --project, --mode, --limit.", "search", "orders", "--bogus")]
    [InlineData("Unknown option '--project' for 'index'. Its options: --full.", "index", "--project", "shop")]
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

    [Theory]
    [InlineData("docs=/tmp;colour=red", "unknown part 'colour='")]
    [InlineData("docs=/tmp;code", "'code' must look like key=value")]
    [InlineData("docs=/tmp;git=7", "'7' is not a valid git= value. Use one of: Auto, WorkingTree, Ref, RemoteMirror, None.")]
    [InlineData("docs=/tmp;kind=code;kind=mixed", "'kind=' is given twice.")]
    [InlineData(";kind=code", "must start with name=path")]
    public async Task Invalid_folder_parts_are_errors(string spec, string message)
    {
        var result = await CliRunner.RunAsync(data, null, "projects", "add", "invalid", "--folder", spec);
        AssertNoStackTrace(result);
        Assert.Equal(2, result.ExitCode);
        Assert.Contains(message, result.Error, StringComparison.Ordinal);
    }
}
