using System.Reflection;
using System.Runtime.Loader;
using ContextIndex.Core.Plugins;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>One <c>IContextIndexPlugin</c> implementation of a loaded assembly.</summary>
public sealed record LoadedPluginEntry(string Id, string DisplayName, string Version, IReadOnlyList<string> Contributions);

/// <summary>
/// A plugin assembly loaded into its own collectible <see cref="AssemblyLoadContext"/>, with the components its entry
/// points registered.
/// </summary>
public sealed class LoadedPlugin
{
    internal LoadedPlugin(PluginPackage package, PluginLoader.PluginLoadContext context)
    {
        Sha256 = package.Sha256;
        ManifestSha256 = package.ManifestSha256;
        RelativePath = package.RelativePath;
        Context = context;
        ContextReference = new WeakReference(context, trackResurrection: true);
    }

    public string Sha256 { get; }
    public string ManifestSha256 { get; }
    public string RelativePath { get; }
    internal PluginLoader.PluginLoadContext Context { get; }
    /// <summary>Tracks the load context after <see cref="Unload"/> (alive until no code or object of the plugin is referenced).</summary>
    public WeakReference ContextReference { get; }
    public List<LoadedPluginEntry> Entries { get; } = [];
    public List<IContentAnalyzer> ContentAnalyzers { get; } = [];
    public List<ICorpusAnalyzer> CorpusAnalyzers { get; } = [];
    public List<IDiagramParser> DiagramParsers { get; } = [];
    public List<IFragmentLanguageAnalyzer> FragmentAnalyzers { get; } = [];
    public List<ISourceConnector> SourceConnectors { get; } = [];
    public List<IEmbeddingProviderFactory> EmbeddingProviderFactories { get; } = [];
    public IReadOnlyList<string> RejectedDependencies => Context.RejectedDependencies;

    /// <summary>
    /// Source connectors and embedding providers are registered in the dependency-injection container at startup, so
    /// plugins contributing them are activated and deactivated only by a restart.
    /// </summary>
    public bool HasServiceContributions => SourceConnectors.Count > 0 || EmbeddingProviderFactories.Count > 0;

    public IReadOnlyList<string> Contributions => Entries.SelectMany(e => e.Contributions).ToList();

    public string PluginId => Entries.Count == 0 ? Path.GetFileNameWithoutExtension(RelativePath) : string.Join("+", Entries.Select(e => e.Id));
    public string Version => Entries.FirstOrDefault()?.Version ?? "";

    /// <summary>Starts unloading the load context. In-flight calls finish; the memory is released once nothing references the plugin.</summary>
    internal void Unload()
    {
        ContentAnalyzers.Clear();
        CorpusAnalyzers.Clear();
        DiagramParsers.Clear();
        FragmentAnalyzers.Clear();
        SourceConnectors.Clear();
        EmbeddingProviderFactories.Clear();
        try { Context.Unload(); }
        catch (InvalidOperationException) { /* already unloading */ }
    }
}

/// <summary>Loading a plugin failed; the message is meant for administrators.</summary>
public sealed class PluginLoadException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Loads an approved plugin package. The caller decides about approval; this loader only ever loads the main assembly from
/// the bytes that were hashed during the scan (no time-of-check/time-of-use gap) after re-verifying their hash, and loads
/// dependencies only when their SHA-256 is in the approved set. Managed dependencies are loaded from verified bytes; native
/// libraries are copied from verified bytes into a private cache directory and loaded from there. Each plugin gets its own
/// collectible <see cref="AssemblyLoadContext"/> sharing only the ContextIndex.Core contract assembly (and framework
/// assemblies) with the host.
/// </summary>
public static class PluginLoader
{
    public static string Hash(string file) => PluginPackageScanner.Hash(File.ReadAllBytes(file));

    public static string Hash(byte[] bytes) => PluginPackageScanner.Hash(bytes);

    /// <summary>
    /// Loads the package and runs its entry points' <c>Register</c>. Throws <see cref="PluginLoadException"/> and never
    /// leaves a load context behind on failure.
    /// </summary>
    public static LoadedPlugin Load(PluginPackage package, string pluginsDirectory, IReadOnlySet<string> approvedDependencies,
        string nativeCacheDirectory, ILogger logger)
    {
        // Re-verify at load time: the bytes about to be loaded must be exactly the approved ones.
        if (package.Bytes.Length == 0 || !string.Equals(Hash(package.Bytes), package.Sha256, StringComparison.Ordinal))
            throw new PluginLoadException("The plugin bytes do not match the approved SHA-256.");
        var context = new PluginLoadContext(package.FullPath, pluginsDirectory, approvedDependencies,
            Path.Combine(nativeCacheDirectory, package.ManifestSha256[..16]), logger);
        var loaded = new LoadedPlugin(package, context);
        try
        {
            var assembly = context.LoadVerified(package.Bytes, package.FullPath);
            var entryTypes = assembly.GetExportedTypes()
                .Where(t => typeof(IContextIndexPlugin).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false }).ToList();
            if (entryTypes.Count == 0) throw new PluginLoadException("No public IContextIndexPlugin implementation found.");
            foreach (var type in entryTypes)
            {
                var plugin = (IContextIndexPlugin)Activator.CreateInstance(type)!;
                var registration = new Registration(loaded);
                plugin.Register(registration);
                loaded.Entries.Add(new LoadedPluginEntry(Limit(plugin.Id), Limit(plugin.DisplayName), Limit(plugin.Version), registration.Contributions));
            }
            return loaded;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var rejected = context.RejectedDependencies.Count > 0
                ? " Unapproved or changed dependencies: " + string.Join(", ", context.RejectedDependencies) + "."
                : "";
            loaded.Unload();
            var message = ex is PluginLoadException ? ex.Message : ex.GetType().Name + ": " + ex.Message;
            throw new PluginLoadException(Limit(message, 1500) + rejected, ex);
        }
    }

    private static string Limit(string? value, int max = 200)
    {
        var text = new string((value ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        return text.Length > max ? text[..max] : text;
    }

    private sealed class Registration(LoadedPlugin loaded) : IPluginRegistration
    {
        public List<string> Contributions { get; } = [];

        private void Track(string kind, string id) => Contributions.Add($"{kind}:{Limit(id, 100)}");

        public void AddContentAnalyzer(IContentAnalyzer analyzer) { ArgumentNullException.ThrowIfNull(analyzer); loaded.ContentAnalyzers.Add(analyzer); Track("content-analyzer", analyzer.Id); }
        public void AddCorpusAnalyzer(ICorpusAnalyzer analyzer) { ArgumentNullException.ThrowIfNull(analyzer); loaded.CorpusAnalyzers.Add(analyzer); Track("corpus-analyzer", analyzer.Id); }
        public void AddDiagramParser(IDiagramParser parser) { ArgumentNullException.ThrowIfNull(parser); loaded.DiagramParsers.Add(parser); Track("diagram-parser", parser.Id); }
        public void AddFragmentAnalyzer(IFragmentLanguageAnalyzer analyzer) { ArgumentNullException.ThrowIfNull(analyzer); loaded.FragmentAnalyzers.Add(analyzer); Track("fragment-analyzer", analyzer.Id); }
        public void AddSourceConnector(ISourceConnector connector) { ArgumentNullException.ThrowIfNull(connector); loaded.SourceConnectors.Add(connector); Track("source-connector", connector.Id); }
        public void AddEmbeddingProviderFactory(IEmbeddingProviderFactory factory) { ArgumentNullException.ThrowIfNull(factory); loaded.EmbeddingProviderFactories.Add(factory); Track("embedding-provider", factory.ProviderId); }
    }

    /// <summary>
    /// Isolated, collectible load context; the shared contract assembly (ContextIndex.Core) always comes from the host.
    /// Dependencies found next to the plugin (inside the plugins directory) are loaded from verified bytes only when their
    /// SHA-256 is approved; otherwise resolution falls back to the host (assemblies the host ships) or fails.
    /// </summary>
    internal sealed class PluginLoadContext(string pluginPath, string pluginsDirectory, IReadOnlySet<string> approved, string nativeCacheDirectory, ILogger logger)
        : AssemblyLoadContext(name: "plugin:" + Path.GetFileNameWithoutExtension(pluginPath), isCollectible: true)
    {
        private readonly AssemblyDependencyResolver resolver = new(pluginPath);
        private readonly string directory = Path.GetDirectoryName(Path.GetFullPath(pluginPath))!;
        private readonly List<string> rejected = [];

        public IReadOnlyList<string> RejectedDependencies
        {
            get { lock (rejected) return rejected.ToList(); }
        }

        public Assembly LoadVerified(byte[] bytes, string path)
        {
            using var assembly = new MemoryStream(bytes, writable: false);
            // Symbols are loaded only when the symbol file is approved as well.
            var symbols = TryReadApproved(Path.ChangeExtension(path, ".pdb"));
            if (symbols is null) return LoadFromStream(assembly);
            using var symbolStream = new MemoryStream(symbols, writable: false);
            return LoadFromStream(assembly, symbolStream);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name is null or "ContextIndex.Core") return null; // use the host's copy so contract types match
            var path = resolver.ResolveAssemblyToPath(assemblyName) ?? Candidate(assemblyName.Name + ".dll");
            if (path is null || !File.Exists(path)) return null;
            if (!PluginPackageScanner.IsInside(pluginsDirectory, path))
            {
                Reject(path);
                return null;
            }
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
            if (path is null || !File.Exists(path)) return IntPtr.Zero;
            if (!PluginPackageScanner.IsInside(pluginsDirectory, path))
            {
                Reject(path);
                return IntPtr.Zero;
            }
            var bytes = File.ReadAllBytes(path);
            var hash = Hash(bytes);
            if (!approved.Contains(hash))
            {
                Reject(path);
                return IntPtr.Zero;
            }
            // Native libraries can only be loaded from a path: load a private copy written from the verified bytes, so
            // replacing the original file after the check has no effect.
            Directory.CreateDirectory(nativeCacheDirectory);
            var copy = Path.Combine(nativeCacheDirectory, Path.GetFileName(path));
            if (!File.Exists(copy) || !string.Equals(Hash(File.ReadAllBytes(copy)), hash, StringComparison.Ordinal))
                File.WriteAllBytes(copy, bytes);
            return LoadUnmanagedDllFromPath(copy);
        }

        private byte[]? TryReadApproved(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var bytes = File.ReadAllBytes(path);
                return approved.Contains(Hash(bytes)) ? bytes : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        private string? Candidate(string fileName)
        {
            var candidate = Path.Combine(directory, fileName);
            return File.Exists(candidate) ? candidate : null;
        }

        private void Reject(string path)
        {
            var name = Path.GetFileName(path);
            lock (rejected) if (!rejected.Contains(name)) rejected.Add(name);
            logger.LogWarning("Plugin {Plugin}: dependency {Dependency} is not approved (SHA-256 not part of the approval) and was not loaded", Name, name);
        }
    }
}
