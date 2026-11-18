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
/// assembly's SHA-256 is on the administrator-approved list. The file is read once, hashed and loaded from those bytes
/// (no time-of-check/time-of-use gap). Dependency assemblies and native libraries of a plugin are only loaded when their
/// own SHA-256 is approved as well; assemblies the host already provides are shared. Each plugin gets its own
/// <see cref="AssemblyLoadContext"/> (sharing only the ContextIndex.Core contract assembly). Failures while loading or
/// registering are contained and reported; they never prevent ContextIndex from starting.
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
            byte[] bytes;
            try { bytes = File.ReadAllBytes(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Cannot read plugin file {File}", file);
                continue;
            }
            var hash = Hash(bytes);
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
            LoadApproved(file, bytes, relative, hash, approved);
        }
        return this;
    }

    private void LoadApproved(string file, byte[] bytes, string relative, string hash, IReadOnlySet<string> approved)
    {
        PluginLoadContext? context = null;
        try
        {
            context = new PluginLoadContext(file, approved, logger);
            // Load exactly the bytes that were hashed (never re-read the path after the check).
            var assembly = context.LoadVerified(bytes, file);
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
            var rejected = context is { RejectedDependencies.Count: > 0 }
                ? " Unapproved dependencies (approve their SHA-256 as well): " + string.Join(", ", context.RejectedDependencies) + "."
                : "";
            statuses.Add(new PluginStatus(relative, hash, "failed", null, null, null, [], ex.GetType().Name + ": " + ex.Message + rejected));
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

    public static string Hash(string file) => Hash(File.ReadAllBytes(file));

    public static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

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

    /// <summary>
    /// Isolated load context; the shared contract assembly (ContextIndex.Core) always comes from the host. Dependencies
    /// found next to the plugin are loaded from verified bytes only when their SHA-256 is approved; otherwise resolution
    /// falls back to the host (assemblies the host ships) or fails.
    /// </summary>
    internal sealed class PluginLoadContext(string pluginPath, IReadOnlySet<string> approved, ILogger logger)
        : AssemblyLoadContext(name: Path.GetFileNameWithoutExtension(pluginPath), isCollectible: false)
    {
        private readonly AssemblyDependencyResolver resolver = new(pluginPath);
        private readonly string directory = Path.GetDirectoryName(Path.GetFullPath(pluginPath))!;

        public List<string> RejectedDependencies { get; } = [];

        public Assembly LoadVerified(byte[] bytes, string path)
        {
            using var assembly = new MemoryStream(bytes, writable: false);
            var pdb = Path.ChangeExtension(path, ".pdb");
            if (!File.Exists(pdb)) return LoadFromStream(assembly);
            using var symbols = new MemoryStream(File.ReadAllBytes(pdb), writable: false);
            return LoadFromStream(assembly, symbols);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name is null or "ContextIndex.Core") return null; // use the host's copy so contract types match
            var path = resolver.ResolveAssemblyToPath(assemblyName) ?? Candidate(assemblyName.Name + ".dll");
            if (path is null || !File.Exists(path)) return null;
            var bytes = File.ReadAllBytes(path);
            if (!approved.Contains(Hash(bytes)))
            {
                Reject(path);
                return null;
            }
            return LoadVerified(bytes, path);
        }

        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
        {
            var path = resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            if (path is null) return IntPtr.Zero;
            // Native libraries can only be loaded from a path; the hash is checked immediately before loading.
            if (!approved.Contains(Hash(File.ReadAllBytes(path))))
            {
                Reject(path);
                return IntPtr.Zero;
            }
            return LoadUnmanagedDllFromPath(path);
        }

        private string? Candidate(string fileName)
        {
            var candidate = Path.Combine(directory, fileName);
            return File.Exists(candidate) ? candidate : null;
        }

        private void Reject(string path)
        {
            var name = Path.GetFileName(path);
            lock (RejectedDependencies) if (!RejectedDependencies.Contains(name)) RejectedDependencies.Add(name);
            logger.LogWarning("Plugin {Plugin}: dependency {Dependency} is not approved (sha256 not in ContextIndex:Plugins:ApprovedSha256) and was not loaded",
                Name, name);
        }
    }
}
