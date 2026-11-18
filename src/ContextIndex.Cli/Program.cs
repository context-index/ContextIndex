using ContextIndex.Application;
using ContextIndex.Domain;
using ContextIndex.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

if (args.Length >= 1 && args[0] == "setup-admin")
{
    var dataDir = Path.GetFullPath(args.Length > 1 ? args[1] : "./data");
    var accounts = new LocalAccounts(Path.Combine(dataDir, "admin.json"));
    if (accounts.Exists) { Console.Error.WriteLine("An administrator already exists. No changes made."); return 1; }
    if (Console.IsInputRedirected) { Console.Error.WriteLine("Run interactively: password input from redirected stdin is disabled."); return 2; }
    Console.Write("Choose administrator password (at least 12 characters): ");
    var password = new System.Text.StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter) break;
        if (key.Key == ConsoleKey.Backspace && password.Length > 0) { password.Length--; continue; }
        if (key.KeyChar is >= ' ' and <= '~' && password.Length < 1024) password.Append(key.KeyChar);
    }
    Console.WriteLine();
    if (password.Length < 12) { Console.Error.WriteLine("Password too short."); return 2; }
    var success = await accounts.CreateFirstAsync(password.ToString());
    Console.WriteLine(success ? "Administrator created. Restart/sign in through the web UI." : "Account exists.");
    return success ? 0 : 1;
}
if (args.Length < 3 || args[0] != "index")
{
    Console.WriteLine("Usage:\n  ContextIndex.Cli index <project-id> <path> [sqlite-database-path]\n  ContextIndex.Cli setup-admin [data-directory]");
    return 2;
}
var services = new ServiceCollection();
services.AddLogging();
services.AddContextIndex(args.Length > 3 ? args[3] : "./data/contextindex.db");
using var provider = services.BuildServiceProvider();
var result = await provider.GetRequiredService<IIndexService>()
    .IndexDirectoryAsync(new ProjectDefinition(args[1], args[1], args[2]));
Console.WriteLine($"Processed: {result.Processed}, skipped: {result.Skipped}, failed: {result.Failed}");
foreach (var error in result.Errors) Console.Error.WriteLine(error);
return result.Failed == 0 ? 0 : 1;
