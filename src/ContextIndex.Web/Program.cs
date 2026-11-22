using ContextIndex.Web;

// A restart (requested by the first-run setup after a database was chosen) builds a new host in the same process: the
// management database is selected before the service container is built. Only when this assembly started the process;
// test hosts (WebApplicationFactory) restart their own host.
var ownsProcess = System.Reflection.Assembly.GetEntryAssembly() == typeof(Program).Assembly;
while (true)
{
    var app = ContextIndexWebHost.Build(args);
    var restart = app.Services.GetRequiredService<HostRestart>();
    restart.StopsHost = ownsProcess;
    await ContextIndexWebHost.InitializeAsync(app);
    await app.RunAsync();
    if (!ownsProcess || !restart.Requested) break;
}

/// <summary>Entry point marker for WebApplicationFactory-based tests.</summary>
public partial class Program;
