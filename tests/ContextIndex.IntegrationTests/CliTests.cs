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
}
