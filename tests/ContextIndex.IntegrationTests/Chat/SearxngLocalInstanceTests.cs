// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Infrastructure.Chat.Web.Searxng;
using ContextIndex.Modules.Chat;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// The pure logic behind <c>contextindex searxng install|status|uninstall</c> and the web host's supervision of the installed instance:
/// paths, the downloaded archive's URL and root folder, the rendered settings.yml and Windows compatibility shim, the bundled-Python
/// fallback asset, port selection, the run command, and the <see cref="WebSearchSettings.LocalManaged"/> validation rule. No network,
/// process or file-system call is made here; <see cref="SearxngInstaller"/> (not covered by fast unit tests: it downloads, extracts and
/// runs pip) is exercised through these building blocks instead.
/// </summary>
public sealed class SearxngLocalInstanceTests
{
    private const string DataDir = "C:\\data";

    [Fact]
    public void The_pinned_commit_is_a_full_git_hash() =>
        Assert.Matches("^[0-9a-f]{40}$", SearxngLocalInstance.PinnedCommit);

    [Fact]
    public void The_source_archive_url_and_root_folder_use_the_given_commit()
    {
        const string commit = "abcdef0123456789abcdef0123456789abcdef01";
        Assert.Equal($"https://codeload.github.com/searxng/searxng/tar.gz/{commit}", SearxngLocalInstance.SourceArchiveUrl(commit).ToString());
        Assert.Equal($"searxng-{commit}", SearxngLocalInstance.ArchiveRootFolder(commit));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-hex")]
    [InlineData("abc")]
    public void An_invalid_commit_is_refused(string commit) => Assert.Throws<ArgumentException>(() => SearxngLocalInstance.SourceArchiveUrl(commit));

    [Fact]
    public void Install_paths_nest_under_the_data_directory()
    {
        var install = SearxngLocalInstance.InstallDirectory(DataDir);
        Assert.StartsWith(install, SearxngLocalInstance.SourceDirectory(DataDir), StringComparison.Ordinal);
        Assert.StartsWith(install, SearxngLocalInstance.VenvDirectory(DataDir), StringComparison.Ordinal);
        Assert.StartsWith(install, SearxngLocalInstance.SettingsFilePath(DataDir), StringComparison.Ordinal);
        Assert.StartsWith(install, SearxngLocalInstance.MarkerFilePath(DataDir), StringComparison.Ordinal);
        Assert.StartsWith(install, SearxngLocalInstance.BundledPythonDirectory(DataDir), StringComparison.Ordinal);
    }

    [Fact]
    public void The_endpoint_is_a_loopback_url_with_the_given_port() =>
        Assert.Equal("http://127.0.0.1:8890/", SearxngLocalInstance.EndpointUrl(8890).ToString());

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(70000)]
    public void An_invalid_port_is_refused(int port) => Assert.Throws<ArgumentOutOfRangeException>(() => SearxngLocalInstance.EndpointUrl(port));

    [Fact]
    public void Settings_yaml_enables_json_and_carries_the_secret_key_and_instance_name()
    {
        var yaml = SearxngLocalInstance.RenderSettingsYaml("deadbeef", "ContextIndex");
        Assert.Contains("secret_key: \"deadbeef\"", yaml, StringComparison.Ordinal);
        Assert.Contains("instance_name: \"ContextIndex\"", yaml, StringComparison.Ordinal);
        Assert.Contains("- html", yaml, StringComparison.Ordinal);
        Assert.Contains("- json", yaml, StringComparison.Ordinal);
        Assert.Contains("use_default_settings: true", yaml, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("has\nnewline")]
    [InlineData("")]
    public void Settings_yaml_refuses_an_unsafe_secret_key(string key) =>
        Assert.Throws<ArgumentException>(() => SearxngLocalInstance.RenderSettingsYaml(key, "ContextIndex"));

    [Theory]
    [InlineData("has\"quote")]
    [InlineData("has\nnewline")]
    [InlineData("")]
    public void Settings_yaml_refuses_an_unsafe_instance_name(string name) =>
        Assert.Throws<ArgumentException>(() => SearxngLocalInstance.RenderSettingsYaml("deadbeef", name));

    [Fact]
    public void The_generated_secret_key_is_64_lowercase_hex_characters_of_32_random_bytes()
    {
        var key = SearxngLocalInstance.GenerateSecretKey(n => Enumerable.Range(0, n).Select(i => (byte)i).ToArray());
        Assert.Equal(64, key.Length);
        Assert.Matches("^[0-9a-f]{64}$", key);
        Assert.StartsWith("000102", key, StringComparison.Ordinal);
    }

    [Fact]
    public void Generating_a_secret_key_from_the_wrong_number_of_bytes_is_refused() =>
        Assert.Throws<ArgumentException>(() => SearxngLocalInstance.GenerateSecretKey(_ => new byte[16]));

    [Fact]
    public void Picking_a_port_returns_the_preferred_one_when_it_is_free() =>
        Assert.Equal(SearxngLocalInstance.DefaultPort, SearxngLocalInstance.PickPort(SearxngLocalInstance.DefaultPort, _ => true));

    [Fact]
    public void Picking_a_port_skips_busy_ones_up_to_the_probe_limit()
    {
        var busy = new HashSet<int> { 8890, 8891, 8892 };
        Assert.Equal(8893, SearxngLocalInstance.PickPort(8890, port => !busy.Contains(port)));
    }

    [Fact]
    public void Picking_a_port_fails_when_every_probed_port_is_busy() =>
        Assert.Throws<InvalidOperationException>(() => SearxngLocalInstance.PickPort(SearxngLocalInstance.DefaultPort, _ => false));

    [Fact]
    public void The_run_command_uses_the_venv_python_module_form_of_granian_with_the_given_port()
    {
        var command = SearxngLocalInstance.RunCommand(DataDir, 8890);
        Assert.Equal(SearxngLocalInstance.VenvPythonExecutable(DataDir), command[0]);
        Assert.Contains("granian", command);
        Assert.Contains("searx.webapp:app", command);
        Assert.Contains("8890", command);
        Assert.Contains("127.0.0.1", command);
    }

    [Fact]
    public void The_run_environment_points_SEARXNG_SETTINGS_PATH_at_the_rendered_settings_file() =>
        Assert.Equal(SearxngLocalInstance.SettingsFilePath(DataDir), SearxngLocalInstance.RunEnvironment(DataDir)["SEARXNG_SETTINGS_PATH"]);

    [Fact]
    public void Bootstrap_commands_create_the_venv_then_use_its_own_interpreter_for_pip()
    {
        var commands = SearxngLocalInstance.BootstrapCommands("python3", DataDir);
        Assert.Equal(["python3", "-m", "venv", SearxngLocalInstance.VenvDirectory(DataDir)], commands[0]);
        Assert.All(commands.Skip(1), step => Assert.Equal(SearxngLocalInstance.VenvPythonExecutable(DataDir), step[0]));
        Assert.Contains(commands, step => step.Contains("granian"));
        Assert.Contains(commands, step => step.Any(arg => arg.EndsWith("requirements.txt", StringComparison.Ordinal)));
    }

    [Fact]
    public void The_Windows_compatibility_shim_stubs_pwd_only_on_win32_and_only_fills_in_os_getuid()
    {
        var shim = SearxngLocalInstance.WindowsPosixCompatibilityShim();
        Assert.Contains("sys.platform == \"win32\"", shim, StringComparison.Ordinal);
        Assert.Contains("sys.modules[\"pwd\"]", shim, StringComparison.Ordinal);
        Assert.Contains("os.getuid", shim, StringComparison.Ordinal);
    }

    [Fact]
    public void The_bundled_Python_asset_is_available_for_the_platforms_ContextIndex_ships_on()
    {
        // The current test runner's own platform must resolve to a real download (Windows x64, Linux x64/arm64, macOS x64/arm64).
        var asset = SearxngLocalInstance.BundledPythonAsset();
        Assert.NotNull(asset);
        Assert.StartsWith("https://github.com/astral-sh/python-build-standalone/releases/download/", asset!.Value.Url.ToString(), StringComparison.Ordinal);
        Assert.Contains(SearxngLocalInstance.PythonBuildStandaloneVersion, asset.Value.ArchiveFileName, StringComparison.Ordinal);
        Assert.EndsWith("install_only.tar.gz", asset.Value.ArchiveFileName, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------------------------------------------- WebSearchSettings.LocalManaged

    [Fact]
    public void LocalManaged_needs_a_loopback_endpoint()
    {
        var settings = new ChatSettings
        {
            WebSearch = new WebSearchSettings { Enabled = true, Provider = WebSearchProviders.Searxng, Endpoint = "http://example.com:8890", LocalManaged = true },
        };
        var ex = Assert.Throws<ContextIndex.Modules.Projects.ValidationException>(settings.Validate);
        Assert.Contains("WebSearch.LocalManaged", ex.Errors.Keys);
    }

    [Fact]
    public void LocalManaged_is_accepted_with_a_loopback_endpoint()
    {
        var settings = new ChatSettings
        {
            WebSearch = new WebSearchSettings { Enabled = true, Provider = WebSearchProviders.Searxng, Endpoint = "http://127.0.0.1:8890", LocalManaged = true },
        };
        settings.Validate();
    }
}
