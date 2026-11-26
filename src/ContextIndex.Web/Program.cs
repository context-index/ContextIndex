using ContextIndex.Web;

// The NPU preparation worker (Infrastructure/Npu/NpuPreparation.cs): this executable started again to compile a model for the NPU in its own
// process, so that a vendor compiler that fails cannot end the server.
if (args is [ContextIndex.Infrastructure.Npu.NpuPreparationWorker.Argument, var npuRequest]) return ContextIndex.Infrastructure.Npu.NpuPreparationWorker.Main(npuRequest);

// A restart (requested by the first-run setup after a database was chosen) builds a new host in the same process: the
// management database is selected before the service container is built. Only when this assembly started the process;
// test hosts (WebApplicationFactory) restart their own host. Under a Windows service or systemd the process ends with
// ServiceDefinition.RestartExitCode instead, and the service manager starts a new one (HostRestart.ExitsProcess).
var ownsProcess = System.Reflection.Assembly.GetEntryAssembly() == typeof(Program).Assembly;
while (true)
{
    var app = ContextIndexWebHost.Build(args);
    var restart = app.Services.GetRequiredService<HostRestart>();
    restart.StopsHost = ownsProcess;
    await ContextIndexWebHost.InitializeAsync(app);
    await app.RunAsync();
    if (!ownsProcess || !restart.Requested) break;
    if (restart.ExitsProcess) return ContextIndex.Infrastructure.Hosting.ServiceDefinition.RestartExitCode;
}
return 0;

/// <summary>Entry point marker for WebApplicationFactory-based tests.</summary>
public partial class Program;
