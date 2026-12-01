// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.IntegrationTests.Plugins;

public sealed class PluginToolingTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly string work = Path.Combine(Path.GetTempPath(), "ci-tooling-" + Guid.NewGuid().ToString("N")[..8]);

    public PluginToolingTests() => Directory.CreateDirectory(work);

    public void Dispose()
    {
        try { Directory.Delete(work, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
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
