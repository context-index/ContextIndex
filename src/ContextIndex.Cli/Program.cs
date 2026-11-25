namespace ContextIndex.Cli;

/// <summary>The entry point of the command-line tool; the commands are in <see cref="Framework.CliCatalog"/>.</summary>
public static class Program
{
    public static Task<int> Main(string[] args) => Framework.CliApplication.RunAsync(args);
}
