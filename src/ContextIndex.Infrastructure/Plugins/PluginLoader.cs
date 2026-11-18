using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Indexing.Analysis;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Plugins;

public sealed record PluginStatus(string File, string Sha256, string State, string? PluginId, string? DisplayName, string? Version,
    IReadOnlyList<string> Contributions, string? Error);

/// <summary>
/// Discovers external plugin assemblies. Security model: nothing is loaded unless plugin loading is enabled AND the
/// assembly's SHA-256 is on the administrator-approved list. Each plugin gets its own <see cref="AssemblyLoadContext"/>
/// (sharing only the ContextIndex.Core contract assembly). Failures while loading or registering are contained and
/// reported; they never prevent ContextIndex from starting.
/// </summary>
public sealed class PluginLoader(PluginOptions options, string pluginsDirectory, ILogger logger) : IPluginOriginProvider
{
    private readonly List<PluginStatus> statuses = [];
    private readonly Dictionary<Type, string> origins = [];

    public IReadOnlyList<PluginStatus> Statuses => statuses;
    public List<IContentAnalyzer> ContentAnalyzers { get; } = [];
    public List<ICorpusAnalyzer> CorpusAnalyzers { get; } = [];
    public List<IDiagramParser> DiagramParsers { get; } = [];
    public List<IFragmentLanguageAnalyzer> FragmentAnalyzers { get; } = [];
    public List<ISourceConnector> SourceConnectors { get; } = [];
    public List<IEmbeddingProviderFactory> EmbeddingProviderFactories { get; } = [];

    public string? GetOrigin(Type pluginType) => origins.TryGetValue(pluginType, out var origin) ? origin : null;

    public PluginLoader Load()
    {
        if (!Directory.Exists(pluginsDirectory)) return this;
        var approved = new HashSet<string>(options.ApprovedSha256.Select(h => h.Trim().ToLowerInvariant()), StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(pluginsDirectory, "*.dll", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var hash = Hash(file);
            var relative = Path.GetRelativePath(pluginsDirectory, file).Replace('\\', '/');
            if (!LooksLikePlugin(file))
            {
                continue; // dependency assemblies are loaded on demand by the plugin's load context
            }
            if (!options.Enabled)
            {
                statuses.Add(new PluginStatus(relative, hash, "disabled", null, null, null, [], "Plugin loading is disabled (ContextIndex:Plugins:Enabled=false)."));
                continue;
            }
            if (!approved.Contains(hash))
            {
                statuses.Add(new PluginStatus(relative, hash, "not-approved", null, null, null, [],
                    "The assembly hash is not approved. Add it to ContextIndex:Plugins:ApprovedSha256 after reviewing the plugin."));
                logger.LogWarning("Plugin {File} (sha256 {Hash}) is not approved and was not loaded", relative, hash);
                continue;
            }
            LoadApproved(file, relative, hash);
        }
        return this;
    }

    private void LoadApproved(string file, string relative, string hash)
    {
        try
        {
            var context = new PluginLoadContext(file);
            var assembly = context.LoadFromAssemblyPath(Path.GetFullPath(file));
            var entryTypes = assembly.GetExportedTypes().Where(t => typeof(IContextIndexPlugin).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false }).ToList();
            if (entryTypes.Count == 0)
            {
                statuses.Add(new PluginStatus(relative, hash, "invalid", null, null, null, [], "No public IContextIndexPlugin implementation found."));
                return;
            }
            foreach (var type in entryTypes)
            {
                var plugin = (IContextIndexPlugin)Activator.CreateInstance(type)!;
                var registration = new Registration(this, plugin.Id);
                plugin.Register(registration);
                statuses.Add(new PluginStatus(relative, hash, "loaded", plugin.Id, plugin.DisplayName, plugin.Version, registration.Contributions, null));
                logger.LogInformation("Loaded plugin {Plugin} {Version} from {File}", plugin.Id, plugin.Version, relative);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            statuses.Add(new PluginStatus(relative, hash, "failed", null, null, null, [], ex.GetType().Name + ": " + ex.Message));
            logger.LogError(ex, "Plugin {File} failed to load", relative);
        }
    }

    private static bool LooksLikePlugin(string file)
    {
        try
        {
            var name = AssemblyName.GetAssemblyName(file);
            return name.Name?.Contains("Plugin", StringComparison.OrdinalIgnoreCase) == true
                   || name.Name?.StartsWith("ContextIndex.Samples.", StringComparison.Ordinal) == true
                   || File.Exists(Path.ChangeExtension(file, ".contextindex-plugin"));
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }

    public static string Hash(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private sealed class Registration(PluginLoader loader, string pluginId) : IPluginRegistration
    {
        public List<string> Contributions { get; } = [];

        private void Track(object instance, string kind, string id)
        {
            loader.origins[instance.GetType()] = "plugin:" + pluginId;
            Contributions.Add($"{kind}:{id}");
        }

        public void AddContentAnalyzer(IContentAnalyzer analyzer) { loader.ContentAnalyzers.Add(analyzer); Track(analyzer, "content-analyzer", analyzer.Id); }
        public void AddCorpusAnalyzer(ICorpusAnalyzer analyzer) { loader.CorpusAnalyzers.Add(analyzer); Track(analyzer, "corpus-analyzer", analyzer.Id); }
        public void AddDiagramParser(IDiagramParser parser) { loader.DiagramParsers.Add(parser); Track(parser, "diagram-parser", parser.Id); }
        public void AddFragmentAnalyzer(IFragmentLanguageAnalyzer analyzer) { loader.FragmentAnalyzers.Add(analyzer); Track(analyzer, "fragment-analyzer", analyzer.Id); }
        public void AddSourceConnector(ISourceConnector connector) { loader.SourceConnectors.Add(connector); Track(connector, "source-connector", connector.Id); }
        public void AddEmbeddingProviderFactory(IEmbeddingProviderFactory factory) { loader.EmbeddingProviderFactories.Add(factory); Track(factory, "embedding-provider", factory.ProviderId); }
    }

    /// <summary>Isolated load context; the shared contract assembly (ContextIndex.Core) always comes from the host.</summary>
    private sealed class PluginLoadContext(string pluginPath) : AssemblyLoadContext(name: Path.GetFileNameWithoutExtension(pluginPath), isCollectible: false)
    {
        private readonly AssemblyDependencyResolver resolver = new(pluginPath);

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name is "ContextIndex.Core") return null; // use the host's copy so contract types match
            var path = resolver.ResolveAssemblyToPath(assemblyName);
            return path is null ? null : LoadFromAssemblyPath(path);
        }

        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
        {
            var path = resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            return path is null ? IntPtr.Zero : LoadUnmanagedDllFromPath(path);
        }
    }
}
