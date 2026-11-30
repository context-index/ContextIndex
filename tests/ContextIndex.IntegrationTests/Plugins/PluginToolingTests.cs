using System.Diagnostics;
using System.Text;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// The publisher tool (<c>contextindex-plugin-dev</c>: keys, packages, signatures, licenses) and the operator command
/// <c>contextindex plugins install|list|uninstall</c>, run as real processes. Keys are generated in temporary folders.
/// </summary>
public sealed class PluginToolingTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly string work = Path.Combine(Path.GetTempPath(), "ci-tooling-" + Guid.NewGuid().ToString("N")[..8]);

    public PluginToolingTests() => Directory.CreateDirectory(work);

    public void Dispose()
    {
        try { Directory.Delete(work, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>The built publisher tool (same configuration as the test assembly; by default also the same target framework).</summary>
    private static string DevTool(string? framework = null)
    {
        var root = PluginLoaderTests.FindRepositoryRoot()!;
        var output = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var path = Path.Combine(root, "tools", "ContextIndex.PluginDevTool", "bin", output.Parent!.Name, framework ?? output.Name, "contextindex-plugin-dev.dll");
        Assert.True(File.Exists(path), $"The publisher tool was not built: {path}");
        return path;
    }

    private static Task<CliRunner.Result> RunToolAsync(params string[] arguments) => RunToolOnAsync(null, arguments);

    private static Task<CliRunner.Result> RunToolOnAsync(string? framework, params string[] arguments) => RunToolWithAsync(framework, null, arguments);

    private static async Task<CliRunner.Result> RunToolWithAsync(string? framework, IReadOnlyDictionary<string, string>? environment, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var (name, value) in environment ?? new Dictionary<string, string>()) start.Environment[name] = value;
        // Another framework's build runs on that runtime when it is installed, otherwise on the next higher major (machines with SDK 11 only).
        if (framework is not null) start.Environment["DOTNET_ROLL_FORWARD"] = "Major";
        start.ArgumentList.Add(DevTool(framework));
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(Ct);
        var error = process.StandardError.ReadToEndAsync(Ct);
        await process.WaitForExitAsync(Ct);
        return new CliRunner.Result(process.ExitCode, await output, await error);
    }

    private string PluginFolder(string id, string version)
    {
        var folder = Path.Combine(work, "build-" + version);
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "Acme.Lines.dll"), TestPackages.Compile("Acme.Lines", TestPackages.LinesPlugin(id, version, "t:")));
        File.WriteAllText(Path.Combine(folder, "contextindex-plugin.json"), TestPackages.Manifest(id, version));
        return folder;
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("help")]
    [InlineData("keygen", "--help")]
    [InlineData("sign", "-h")]
    public async Task Help_prints_the_usage_and_succeeds(params string[] arguments)
    {
        // "contextindex-plugin-dev --help" used to print the usage but end with exit code 1 (--help was taken for an option).
        var result = await RunToolAsync(arguments);
        Assert.True(result.ExitCode == 0, $"{result.ExitCode}: {result.Error}");
        Assert.Contains("contextindex-plugin-dev - tooling for ContextIndex plugin publishers", result.Output, StringComparison.Ordinal);
        Assert.Equal("", result.Error);
    }

    [Fact]
    public async Task Without_a_command_the_usage_is_printed_with_exit_code_1()
    {
        var result = await RunToolAsync();
        Assert.Equal(1, result.ExitCode);
        Assert.Contains("contextindex-plugin-dev - tooling for ContextIndex plugin publishers", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_publisher_tool_creates_keys_signed_packages_and_licenses()
    {
        // Private keys never go into a repository.
        var inside = await RunToolAsync("keygen", "--out", Path.Combine(PluginLoaderTests.FindRepositoryRoot()!, "artifacts-keys-test"));
        Assert.Equal(2, inside.ExitCode);
        Assert.Contains("must never be stored in a repository", inside.Error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(PluginLoaderTests.FindRepositoryRoot()!, "artifacts-keys-test")));

        var keys = Path.Combine(work, "keys");
        // (The temporary folder may itself lie in a Git work tree, e.g. a home directory under version control: confirm explicitly.)
        var keygen = await RunToolAsync("keygen", "--out", keys, "--allow-inside-repository");
        Assert.True(keygen.ExitCode == 0, keygen.Error);
        Assert.Contains("Fingerprint:", keygen.Output, StringComparison.Ordinal);
        var privateKey = Path.Combine(keys, "publisher.private.pem");
        var publicKey = Path.Combine(keys, "publisher.public.txt");
        Assert.Contains("PRIVATE KEY", await File.ReadAllTextAsync(privateKey, Ct), StringComparison.Ordinal);
        Assert.Equal(2, (await RunToolAsync("keygen", "--out", keys, "--allow-inside-repository")).ExitCode); // never overwrites a private key
        var fingerprint = (await RunToolAsync("fingerprint", publicKey)).Output.Trim();
        Assert.Contains(fingerprint, keygen.Output, StringComparison.Ordinal);

        var package = Path.Combine(work, "acme.cipkg");
        var pack = await RunToolAsync("pack", PluginFolder("acme.tool", "1.0.0"), "--out", package, "--key", privateKey, "--publisher", "Acme Ltd");
        Assert.True(pack.ExitCode == 0, pack.Error);
        var trusted = await RunToolAsync("verify", package, "--trust", publicKey);
        Assert.Equal(0, trusted.ExitCode);
        Assert.Contains("Signature: Trusted", trusted.Output, StringComparison.Ordinal);
        Assert.Contains("Signature: Untrusted", (await RunToolAsync("verify", package)).Output, StringComparison.Ordinal);
        var tampered = Path.Combine(work, "tampered.cipkg");
        await File.WriteAllBytesAsync(tampered, TestPackages.Modify(await File.ReadAllBytesAsync(package, Ct), "contextindex-plugin.json",
            Encoding.UTF8.GetBytes(TestPackages.Manifest("acme.tool", "1.0.0", min: "0.1.0"))), Ct);
        var invalid = await RunToolAsync("verify", tampered, "--trust", publicKey);
        Assert.Equal(3, invalid.ExitCode);
        Assert.Contains("Signature: Invalid", invalid.Output, StringComparison.Ordinal);

        var license = Path.Combine(work, "acme.cilic");
        var instance = Guid.NewGuid().ToString();
        var issue = await RunToolAsync("issue-license", "--key", privateKey, "--plugin", "acme.tool", "--licensee", "Example GmbH", "--instance", instance,
            "--expires", DateTime.UtcNow.AddDays(30).ToString("yyyy-MM-dd"), "--grace-days", "7", "--features", "export,import", "--out", license);
        Assert.True(issue.ExitCode == 0, issue.Error);
        var inspect = await RunToolAsync("inspect-license", license, "--public-key", publicKey);
        Assert.Equal(0, inspect.ExitCode);
        Assert.Contains("Status:    valid", inspect.Output, StringComparison.Ordinal);
        Assert.Contains("export, import", inspect.Output, StringComparison.Ordinal);
        Assert.Equal(3, (await RunToolAsync("inspect-license", license, "--public-key", publicKey, "--instance", Guid.NewGuid().ToString())).ExitCode);
        Assert.Equal(2, (await RunToolAsync("issue-license", "--key", privateKey, "--plugin", "acme.tool", "--licensee", "X", "--out", license)).ExitCode);

        // A development trial in the licensing library's trial format: trial, no grace period, ends after the given days.
        var trial = Path.Combine(work, "acme-trial.cilic");
        var issued = await RunToolAsync("issue-license", "--key", privateKey, "--plugin", "acme.tool", "--licensee", "dev@example.org", "--any-instance",
            "--trial", "14", "--features", "export", "--out", trial);
        Assert.True(issued.ExitCode == 0, issued.Error);
        Assert.Contains("DEVELOPMENT trial licence", issued.Output, StringComparison.Ordinal);
        var payload = ContextIndex.Plugins.Licensing.LicenseVerifier.Peek(File.ReadAllBytes(trial)).Payload!;
        Assert.True(payload.IsTrial);
        Assert.Equal(0, payload.GraceDays);
        Assert.StartsWith("TRIAL-", payload.LicenseId, StringComparison.Ordinal);
        Assert.Equal(14, (int)Math.Round((payload.ExpiresAt!.Value - payload.IssuedAt).TotalDays));
        Assert.Equal(["export"], payload.Features);
        Assert.Contains("Status:    valid", (await RunToolAsync("inspect-license", trial, "--public-key", publicKey)).Output, StringComparison.Ordinal);
        Assert.Equal(2, (await RunToolAsync("issue-license", "--key", privateKey, "--plugin", "acme.tool", "--licensee", "X", "--any-instance", "--trial", "0",
            "--out", trial)).ExitCode);
        var conflicting = await RunToolAsync("issue-license", "--key", privateKey, "--plugin", "acme.tool", "--licensee", "X", "--any-instance", "--trial", "7",
            "--grace-days", "3", "--out", trial);
        Assert.Equal(2, conflicting.ExitCode);
        Assert.Contains("--grace-days", conflicting.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_release_pipeline_signs_with_a_key_from_the_environment_stamps_the_host_version_and_signs_the_catalog()
    {
        var publisher = ContextIndex.Plugins.Signing.PublisherKeys.Generate();
        var environment = new Dictionary<string, string> { ["CI_TEST_PUBLISHER_KEY"] = publisher.PrivateKeyPem };
        var folder = PluginFolder("contextindex.tool", "1.0.0");
        var package = Path.Combine(work, "contextindex.tool-2.1.0-beta.1.cipkg");

        // The key comes from the environment (never a file, never an argument); the versions are stamped into the build folder's manifest.
        var missing = await RunToolWithAsync(null, null, "pack", folder, "--out", package, "--key-env", "CI_TEST_PUBLISHER_KEY", "--publisher", "ContextIndex");
        Assert.Equal(2, missing.ExitCode);
        Assert.Contains("CI_TEST_PUBLISHER_KEY is not set", missing.Error, StringComparison.Ordinal);
        Assert.Equal(2, (await RunToolWithAsync(null, environment, "pack", folder, "--out", package, "--key-env", "CI_TEST_PUBLISHER_KEY", "--publisher", "ContextIndex",
            "--host-version", "2.1.0+abc")).ExitCode);
        var pack = await RunToolWithAsync(null, environment, "pack", folder, "--out", package, "--key-env", "CI_TEST_PUBLISHER_KEY", "--publisher", "ContextIndex",
            "--host-version", "2.1.0-beta.1", "--version", "2.1.0-beta.1");
        Assert.True(pack.ExitCode == 0, pack.Error);
        Assert.Contains("contextindex.tool 2.1.0-beta.1 for ContextIndex 2.1.0-beta.1", pack.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("PRIVATE KEY", pack.Output + pack.Error, StringComparison.Ordinal);
        var contents = ContextIndex.Plugins.Signing.PluginPackageArchive.Read(new MemoryStream(await File.ReadAllBytesAsync(package, Ct)));
        var manifest = ContextIndex.Plugins.Signing.PluginPackageBuilder.ParseManifest(contents.Manifest);
        Assert.Equal(("2.1.0-beta.1", "2.1.0-beta.1"), (manifest.Version, manifest.HostVersion));
        var publicKey = Path.Combine(work, "publisher.public.txt");
        await File.WriteAllTextAsync(publicKey, publisher.PublicKey, Ct);
        Assert.Contains("Signature: Trusted", (await RunToolAsync("verify", package, "--trust", publicKey)).Output, StringComparison.Ordinal);

        // The catalog of this host version gets a detached signature that ContextIndex verifies.
        var index = Path.Combine(work, "index.json");
        await File.WriteAllTextAsync(index, "{\"format\":\"contextindex-plugin-catalog\",\"formatVersion\":1,\"version\":\"2.1.0-beta.1\",\"hostVersion\":\"2.1.0-beta.1\",\"plugins\":[]}", Ct);
        var sign = await RunToolWithAsync(null, environment, "sign-catalog", index, "--out", index + ".sig", "--key-env", "CI_TEST_PUBLISHER_KEY", "--publisher", "ContextIndex");
        Assert.True(sign.ExitCode == 0, sign.Error);
        var bytes = await File.ReadAllBytesAsync(index, Ct);
        var verification = ContextIndex.Plugins.Signing.PackageSigner.Verify(await File.ReadAllBytesAsync(index + ".sig", Ct),
            new Dictionary<string, string> { ["index.json"] = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)) }, "contextindex.plugin-catalog",
            "2.1.0-beta.1", f => f == publisher.Fingerprint ? new ContextIndex.Plugins.Signing.TrustedPublisherKey("ContextIndex", Convert.FromBase64String(publisher.PublicKey)) : null);
        Assert.Equal(ContextIndex.Plugins.Signing.PackageSignatureState.Trusted, verification.State);
        await File.WriteAllTextAsync(Path.Combine(work, "other.json"), "{\"format\":\"other\",\"version\":\"1\"}", Ct);
        Assert.Equal(2, (await RunToolWithAsync(null, environment, "sign-catalog", Path.Combine(work, "other.json"), "--out", Path.Combine(work, "other.sig"),
            "--key-env", "CI_TEST_PUBLISHER_KEY", "--publisher", "ContextIndex")).ExitCode);
    }

    [Fact]
    public async Task The_publisher_tool_built_for_the_previous_dotnet_major_signs_packages_the_current_build_verifies()
    {
        // The tool also targets net10.0 so that publishers of net10.0 plugins can run it (docs/PLUGIN-SDK.md, "Target frameworks").
        var keys = Path.Combine(work, "keys-net10");
        var keygen = await RunToolOnAsync("net10.0", "keygen", "--out", keys, "--allow-inside-repository");
        Assert.True(keygen.ExitCode == 0, keygen.Error);
        var package = Path.Combine(work, "acme-net10.cipkg");
        var pack = await RunToolOnAsync("net10.0", "pack", PluginFolder("acme.tool", "1.0.0"), "--out", package,
            "--key", Path.Combine(keys, "publisher.private.pem"), "--publisher", "Acme Ltd");
        Assert.True(pack.ExitCode == 0, pack.Error);
        var trusted = await RunToolAsync("verify", package, "--trust", Path.Combine(keys, "publisher.public.txt"));
        Assert.Equal(0, trusted.ExitCode);
        Assert.Contains("Signature: Trusted", trusted.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Operators_install_list_and_remove_packages_with_the_command_line_tool()
    {
        var data = Path.Combine(work, "data");
        var environment = new Dictionary<string, string> { ["ContextIndex__Plugins__Enabled"] = "true" };
        var package = Path.Combine(work, "cli.cipkg");
        await File.WriteAllBytesAsync(package, TestPackages.LinesPackage("acme.cli", "1.0.0", "c:"), Ct);

        environment["DOTNET_ENVIRONMENT"] = "Production";
        var refused = await CliRunner.RunAsync(data, environment, "plugins", "install", package);
        Assert.Equal(2, refused.ExitCode);
        Assert.Contains(ContextIndex.Core.Text.ServiceMessages.PluginFirstPartyRequired, refused.Error, StringComparison.Ordinal);

        var foreign = ContextIndex.Plugins.Signing.PublisherKeys.Generate();
        var signed = Path.Combine(work, "foreign.cipkg");
        await File.WriteAllBytesAsync(signed, TestPackages.LinesPackage("acme.cli", "1.0.0", "c:",
            new ContextIndex.Plugins.Signing.PackageSigningKey(foreign.PrivateKeyPem, "ContextIndex")), Ct);
        environment["DOTNET_ENVIRONMENT"] = "Development";
        var rejected = await CliRunner.RunAsync(data, environment, "plugins", "install", signed);
        Assert.Equal(2, rejected.ExitCode);
        Assert.Contains(ContextIndex.Core.Text.ServiceMessages.PluginFirstPartyRequired, rejected.Error, StringComparison.Ordinal);

        var installed = await CliRunner.RunAsync(data, environment, "plugins", "install", package);
        Assert.True(installed.ExitCode == 0, installed.Error + installed.Output);
        Assert.Contains("installed: acme.cli 1.0.0", installed.Output, StringComparison.Ordinal);
        Assert.Contains("Publisher: unsigned", installed.Output, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(data, "plugins", "acme.cli", "Acme.Lines.dll")));

        var list = await CliRunner.RunAsync(data, environment, "plugins", "list");
        Assert.Contains("acme.cli  1.0.0  not-approved  publisher: unsigned", list.Output, StringComparison.Ordinal);

        var removed = await CliRunner.RunAsync(data, environment, "plugins", "uninstall", "acme.cli", "--yes");
        Assert.True(removed.ExitCode == 0, removed.Error);
        Assert.False(Directory.Exists(Path.Combine(data, "plugins", "acme.cli")));
    }
}
