namespace ContextIndex.Core.Settings;

/// <summary>Locations of application-owned data. Nothing here ever points into indexed source folders.</summary>
public interface IDataPaths
{
    string DataDirectory { get; }
    string ModelsDirectory { get; }
    string GitMirrorsDirectory { get; }
    string PluginsDirectory { get; }
    string KeysDirectory { get; }
    string ReportsDirectory { get; }
}
