// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Hosting;
using ContextIndex.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Systemd;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Hosting;

/// <summary>
/// The web host's service lifetimes are context aware: a process that no service manager started (this test process, like a console
/// run, a container or launchd) keeps the console lifetime, its content root and the in-process restart of the first-run setup.
/// The service side is verified by real installations (docs/DEPLOYMENT.md, "Running as a service").
/// </summary>
public sealed class ServiceHostingTests : IDisposable
{
    private readonly string root = TestPaths.NewTempDirectory("ci-servicehost-");

    private WebApplication BuildHost() => ContextIndexWebHost.Build(
        [$"--ContextIndex:DataDirectory={Path.Combine(root, "data")}", "--ContextIndex:Commerce:Enabled=false", "--urls=http://127.0.0.1:0", "--ContextIndex:UsageStatistics:Endpoint=",
         // The static web assets manifest of the web host (copied next to the tests) is found by its application name.
         "--applicationName=ContextIndex.Web"]);

    [Fact]
    public async Task A_console_process_keeps_the_console_lifetime()
    {
        Assert.False(ServiceHosting.RunsAsWindowsService());
        await using var app = BuildHost();
        var lifetime = app.Services.GetRequiredService<IHostLifetime>();
        Assert.IsNotType<SystemdLifetime>(lifetime);
        if (OperatingSystem.IsWindows()) Assert.IsNotType<WindowsServiceLifetime>(lifetime);
        Assert.Equal("ConsoleLifetime", lifetime.GetType().Name);
        Assert.Equal(ServiceManager.None, ServiceHosting.Current(app.Services));
    }

    [Fact]
    public void Adding_the_service_lifetimes_outside_a_service_registers_none()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root });
        var before = builder.Services.Count(d => d.ServiceType == typeof(IHostLifetime));
        ServiceHosting.AddServiceLifetimes(builder);
        Assert.Equal(before, builder.Services.Count(d => d.ServiceType == typeof(IHostLifetime)));
        Assert.DoesNotContain(builder.Services, d => d.ImplementationType == typeof(SystemdLifetime));
        if (OperatingSystem.IsWindows()) Assert.DoesNotContain(builder.Services, d => d.ImplementationType == typeof(WindowsServiceLifetime));
    }

    [Fact]
    public async Task The_host_records_how_its_data_directory_was_chosen()
    {
        await using (var app = BuildHost())
        {
            var origin = app.Services.GetRequiredService<DataDirectoryOrigin>();
            Assert.True(origin.Configured);
            Assert.False(origin.InstallationExisted);
        }
        File.WriteAllText(Path.Combine(root, "data", "contextindex.db"), "");
        await using (var app = BuildHost())
            Assert.True(app.Services.GetRequiredService<DataDirectoryOrigin>().InstallationExisted);
    }

    [Fact]
    public void A_Windows_service_uses_the_application_folder_as_content_root_unless_one_is_given()
    {
        Assert.Equal(AppContext.BaseDirectory, ContextIndexWebHost.DefaultContentRoot([], windowsService: true));
        Assert.Null(ContextIndexWebHost.DefaultContentRoot(["--contentRoot", root], windowsService: true));
    }

    [Fact]
    public async Task Outside_a_service_a_restart_stays_in_the_process()
    {
        await using var app = BuildHost();
        var restart = new HostRestart(app.Services.GetRequiredService<IHostApplicationLifetime>(), NullLogger<HostRestart>.Instance, app.Services);
        restart.Request("test");
        Assert.True(restart.Requested);
        Assert.False(restart.ExitsProcess);
        var stopping = new HostRestart(new Lifetime(), NullLogger<HostRestart>.Instance, app.Services) { StopsHost = true };
        stopping.Request("test");
        Assert.False(stopping.ExitsProcess);
    }

    [Fact]
    public async Task Status_of_a_service_that_is_not_installed()
    {
        Assert.SkipWhen(OperatingSystem.IsMacOS(), "'contextindex service' supports Windows services and systemd only.");
        Assert.SkipWhen(OperatingSystem.IsLinux() && !Directory.Exists("/run/systemd/system"), "systemd is not running.");
        var name = "ContextIndexCiMissing" + Guid.NewGuid().ToString("N")[..8];
        var result = await CliRunner.RunAsync(Path.Combine(root, "cli-data"), null, "service", "status", "--name", name);
        Assert.Equal(4, result.ExitCode);
        Assert.Contains("not installed", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_service_command_explains_its_options()
    {
        var result = await CliRunner.RunAsync(Path.Combine(root, "cli-data"), null, "service");
        Assert.Equal(2, result.ExitCode);
        Assert.Contains("contextindex service install", result.Error, StringComparison.Ordinal);
        Assert.Contains("--account", result.Error, StringComparison.Ordinal);
    }

    /// <summary>A lifetime whose stop request is ignored (the restart test must not stop the test host).</summary>
    private sealed class Lifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void StopApplication() { }
    }

    public void Dispose() => TestPaths.TryDeleteDirectory(root);
}
