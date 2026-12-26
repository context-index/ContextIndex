// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Cli.Framework;

namespace ContextIndex.IntegrationTests.Parity;

/// <summary>
/// Local mode next to an installed service (<see cref="LocalStoreGuard"/>): it reaches the service's data directory or says that it does
/// not. The service is given to the tool, so no service has to be installed.
/// </summary>
public sealed class CliLocalStoreTests : IDisposable
{
    private readonly string serviceData = TestPaths.NewTempDirectory("ci-cli-service-");
    private readonly string otherData = TestPaths.NewTempDirectory("ci-cli-other-");

    public void Dispose()
    {
        TestPaths.TryDeleteDirectory(serviceData);
        TestPaths.TryDeleteDirectory(otherData);
    }

    private async Task<(int ExitCode, string Output, string Error)> RunAsync(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exit = await CliApplication.RunAsync(args, output, error, new StringReader(""), inputRedirected: true,
            installedServices: () => [new InstalledService("ContextIndex", serviceData)]);
        return (exit, output.ToString(), error.ToString());
    }

    [Fact]
    public async Task Without_a_chosen_data_directory_a_change_is_refused_when_the_service_uses_another_one()
    {
        // Only where the data directory is not configured for the test process (the refusal comes before anything is opened).
        Assert.SkipWhen(Environment.GetEnvironmentVariable("CONTEXTINDEX_DATA") is { Length: > 0 }
                        || Environment.GetEnvironmentVariable("ContextIndex__DataDirectory") is { Length: > 0 }, "A data directory is configured.");

        var result = await RunAsync("projects", "add", "cli-store-probe");

        Assert.Equal(CliExitCodes.Failed, result.ExitCode);
        Assert.Empty(result.Output);
        Assert.Contains("was not run", result.Error, StringComparison.Ordinal);
        Assert.Contains(serviceData, result.Error, StringComparison.Ordinal);
        Assert.Contains(Infrastructure.Configuration.DataPaths.Resolve(null), result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_the_services_data_directory_the_command_changes_the_services_store()
    {
        var added = await RunAsync("projects", "add", "cli-store-probe", "--data", serviceData);
        Assert.True(added.ExitCode == 0, added.Error);
        Assert.Contains($"data directory: {serviceData}", added.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("warning:", added.Error, StringComparison.Ordinal);

        var listed = await RunAsync("projects", "list", "--data", serviceData, "--json");
        Assert.Contains("cli-store-probe", listed.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_another_chosen_data_directory_the_command_runs_and_says_that_the_service_does_not_see_it()
    {
        var added = await RunAsync("projects", "add", "cli-store-probe", "--data", otherData);

        Assert.True(added.ExitCode == 0, added.Error);
        Assert.Contains($"data directory: {otherData}", added.Error, StringComparison.Ordinal);
        Assert.Contains("warning:", added.Error, StringComparison.Ordinal);
        Assert.Contains(serviceData, added.Error, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(serviceData, "contextindex.db")));
    }

    [Fact]
    public void The_data_directory_of_a_service_is_resolved_as_the_web_host_does()
    {
        const string settings = """{ /* comment */ "ContextIndex": { "DataDirectory": "from-settings" } }""";
        static string? None(string name) => null;

        Assert.Equal("own", LocalStoreGuard.ConfiguredDirectory(["ContextIndex__DataDirectory=own"], _ => "machine", settings));
        Assert.Equal("machine", LocalStoreGuard.ConfiguredDirectory([], n => n == "ContextIndex__DataDirectory" ? "machine" : null, settings));
        Assert.Equal("from-settings", LocalStoreGuard.ConfiguredDirectory(["CONTEXTINDEX_DATA=variable"], None, settings));
        Assert.Equal("variable", LocalStoreGuard.ConfiguredDirectory(["CONTEXTINDEX_DATA=variable"], None, "{}"));
        Assert.Null(LocalStoreGuard.ConfiguredDirectory([], None, "not json"));
    }

    [Fact]
    public void A_systemd_unit_counts_when_it_starts_the_web_host()
    {
        var unit = "[Service]\nExecStart=/opt/contextindex/web/ContextIndex.Web\nEnvironment=ContextIndex__DataDirectory=/var/lib/contextindex\n";

        Assert.Equal(new InstalledService("contextindex", "/var/lib/contextindex"), LocalStoreGuard.FromSystemdUnit("contextindex", unit));
        Assert.Null(LocalStoreGuard.FromSystemdUnit("other", "[Service]\nExecStart=/usr/bin/other\n"));
    }
}
