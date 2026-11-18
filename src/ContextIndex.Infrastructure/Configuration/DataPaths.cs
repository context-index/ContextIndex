using ContextIndex.Core.Settings;

namespace ContextIndex.Infrastructure.Configuration;

/// <summary>Resolves and creates application-owned directories.</summary>
public sealed class DataPaths : IDataPaths
{
    public DataPaths(string? configuredDirectory)
    {
        DataDirectory = Path.GetFullPath(string.IsNullOrWhiteSpace(configuredDirectory)
            ? DefaultDataDirectory()
            : Environment.ExpandEnvironmentVariables(configuredDirectory));
        ModelsDirectory = Path.Combine(DataDirectory, "models");
        GitMirrorsDirectory = Path.Combine(DataDirectory, "git-mirrors");
        PluginsDirectory = Path.Combine(DataDirectory, "plugins");
        KeysDirectory = Path.Combine(DataDirectory, "keys");
        ReportsDirectory = Path.Combine(DataDirectory, "reports");
        foreach (var dir in new[] { DataDirectory, ModelsDirectory, GitMirrorsDirectory, PluginsDirectory, KeysDirectory })
            Directory.CreateDirectory(dir);
    }

    public string DataDirectory { get; }
    public string ModelsDirectory { get; }
    public string GitMirrorsDirectory { get; }
    public string PluginsDirectory { get; }
    public string KeysDirectory { get; }
    public string ReportsDirectory { get; }
    public string SqliteDatabaseFile => Path.Combine(DataDirectory, "contextindex.db");
    public string DatabaseBootstrapFile => Path.Combine(DataDirectory, "database.json");

    public static string DefaultDataDirectory()
    {
        var env = Environment.GetEnvironmentVariable("CONTEXTINDEX_DATA");
        if (!string.IsNullOrWhiteSpace(env)) return env;
        if (OperatingSystem.IsWindows())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ContextIndex");
        if (OperatingSystem.IsMacOS())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "ContextIndex");
        var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        return Path.Combine(string.IsNullOrWhiteSpace(xdg)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share") : xdg, "contextindex");
    }
}
