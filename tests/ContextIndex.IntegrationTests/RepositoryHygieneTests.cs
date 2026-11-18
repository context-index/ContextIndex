using System.Diagnostics;
using System.Text.RegularExpressions;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// The committed tree must never contain runtime data or key material (Data Protection key rings, databases, certificates,
/// models, local configuration). The same rules guard <c>scripts/package.ps1</c> and the CI workflow.
/// </summary>
public sealed class RepositoryHygieneTests
{
    private static readonly Regex Forbidden = new(
        @"(^|/)\.data/|(^|/)keys/key-[0-9a-f-]+\.xml$|\.(db|db-wal|db-shm|sqlite|onnx|pfx|p12|pem|key)$|(^|/)database\.json$|(^|/)\.env$|(^|/)appsettings\.[^/]*local[^/]*\.json$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex KeyMaterial = new(@"<masterKey|-----BEGIN ([A-Z]+ )?PRIVATE KEY-----", RegexOptions.CultureInvariant);

    [Fact]
    public void Tracked_files_contain_no_runtime_data_or_key_material()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        // ".git" is a folder in a clone and a file in a linked worktree.
        Assert.SkipWhen(root is null || !(Directory.Exists(Path.Combine(root, ".git")) || File.Exists(Path.Combine(root, ".git"))), "Not running from a Git working copy.");
        var files = Git(root!, "ls-files", "-z").Split('\0', StringSplitOptions.RemoveEmptyEntries);
        Assert.NotEmpty(files);

        var forbidden = files.Where(f => Forbidden.IsMatch(f)).ToArray();
        Assert.True(forbidden.Length == 0, "Committed runtime data or keys: " + string.Join(", ", forbidden));
        var withKeys = files.Where(f => !f.StartsWith("tests/", StringComparison.Ordinal) && IsSmallText(Path.Combine(root!, f))
                                        && KeyMaterial.IsMatch(File.ReadAllText(Path.Combine(root!, f)))).ToArray();
        Assert.True(withKeys.Length == 0, "Committed key material: " + string.Join(", ", withKeys));
    }

    [Theory]
    [InlineData("src/ContextIndex.AppHost/.data/keys/key-4d77db25-6596-4dec-b13f-3f88ebffec94.xml")]
    [InlineData("data/keys/key-0a1b2c3d-0000-4000-8000-000000000000.xml")]
    [InlineData("contextindex.db")]
    [InlineData("src/ContextIndex.Web/appsettings.Development.local.json")]
    [InlineData("models/multilingual-e5-small/model.onnx")]
    [InlineData("certs/oauth-signing.pfx")]
    public void Rules_reject_known_sensitive_paths(string path) => Assert.Matches(Forbidden, path);

    private static bool IsSmallText(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length > 512 * 1024) return false;
        Span<byte> head = stackalloc byte[Math.Min(4096, (int)info.Length)];
        using var stream = info.OpenRead();
        var read = stream.Read(head);
        return !head[..read].Contains((byte)0);
    }

    private static string Git(string root, params string[] args)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("git could not be started.");
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, process.StandardError.ReadToEnd());
        return output;
    }
}
