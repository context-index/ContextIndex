// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Infrastructure.Updates.Install;
using ContextIndex.Web;

// The PDF helper of ContextIndex Engine (Analyzers/Attachments/EnginePdfAnalyzer.cs): this executable started again to read one PDF file in a
// process with limits, so that a damaged or hostile file cannot end the server. First, before anything else starts.
if (ContextIndex.Analyzers.Attachments.EnginePdfAnalyzer.RunHelperIfRequested(args, typeof(Program))) return 0;

// The NPU preparation worker (Infrastructure/Npu/NpuPreparation.cs): this executable started again to compile a model for the NPU in its own
// process, so that a vendor compiler that fails cannot end the server.
if (args is [ContextIndex.Infrastructure.Npu.NpuPreparationWorker.Argument, var npuRequest]) return ContextIndex.Infrastructure.Npu.NpuPreparationWorker.Main(npuRequest);

// The version of this build. The in-app installation test-starts a new version with it before it switches to it (Updates/Install).
if (args is ["--version"])
{
    Console.WriteLine(ContextIndex.Core.Versioning.ProductInfo.Current.Version);
    return 0;
}

// A restart (requested by the first-run setup after a database was chosen) builds a new host in the same process: the
// management database is selected before the service container is built. Only when this assembly started the process;
// test hosts (WebApplicationFactory) restart their own host. Under a Windows service or systemd the process ends with
// ServiceDefinition.RestartExitCode instead, and the service manager starts a new one (HostRestart.ExitsProcess).
var ownsProcess = System.Reflection.Assembly.GetEntryAssembly() == typeof(Program).Assembly;
var version = ContextIndex.Core.Versioning.ProductInfo.Current.Version;
var updateProcesses = new UpdateProcessRunner();

// A version that was just installed from the application counts its start; after too many failed starts it puts the previous one back.
if (ownsProcess && InAppUpdateBoot.OnProcessStart(AppContext.BaseDirectory, version, InAppUpdateHost.DetectBeforeHost(), updateProcesses,
        OperatingSystem.IsWindows()) is { } rolledBack)
    return rolledBack;

while (true)
{
    WebApplication app;
    HostRestart restart;
    InAppUpdateHost update;
    InAppUpdateService installer;
    try
    {
        app = ContextIndexWebHost.Build(args);
        restart = app.Services.GetRequiredService<HostRestart>();
        restart.StopsHost = ownsProcess;
        update = app.Services.GetRequiredService<InAppUpdateHost>();
        update.StopsHost = ownsProcess;
        installer = app.Services.GetRequiredService<InAppUpdateService>();
        await ContextIndexWebHost.InitializeAsync(app);
        // The server's own tray icon (distinct from the client agent's): only once this process truly owns the host, never a test host
        // (WebApplicationFactory restarts its own), and after the addresses it reports (ServerTray.Urls) are the real bound ones.
        if (ownsProcess) app.Lifetime.ApplicationStarted.Register(() => ServerTray.StartBeside(app));
        await app.RunAsync();
    }
    catch (Exception ex) when (ownsProcess && ex is not OperationCanceledException)
    {
        // A new version that fails before it serves requests puts the previous version back (no effect without an installation).
        if (InAppUpdateBoot.OnStartFailed(AppContext.BaseDirectory, version, ex, InAppUpdateHost.DetectBeforeHost(), updateProcesses, OperatingSystem.IsWindows()) is { } code)
            return code;
        throw;
    }
    if (ownsProcess && update.Requested)
    {
        // An in-app installation: switch the program folders (Linux, macOS; Windows: the helper after this process ended) and start the new
        // version. RunAsync disposed the host already, so its services and ports are released.
        var exit = installer.CompleteAfterStop();
        if (exit.Start is { } start) using (System.Diagnostics.Process.Start(start)) { }
        return exit.ExitCode;
    }
    if (!ownsProcess || !restart.Requested) break;
    if (restart.ExitsProcess) return ContextIndex.Infrastructure.Hosting.ServiceDefinition.RestartExitCode;
}
return 0;

/// <summary>Entry point marker for WebApplicationFactory-based tests.</summary>
public partial class Program;
