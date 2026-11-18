using ContextIndex.Web;

var app = ContextIndexWebHost.Build(args);
await ContextIndexWebHost.InitializeAsync(app);
await app.RunAsync();

/// <summary>Entry point marker for WebApplicationFactory-based tests.</summary>
public partial class Program;
