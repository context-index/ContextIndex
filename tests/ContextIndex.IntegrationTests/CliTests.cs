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
}
