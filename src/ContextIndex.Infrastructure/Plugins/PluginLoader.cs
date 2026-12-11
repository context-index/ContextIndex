// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Reflection;
using System.Runtime.Loader;
using ContextIndex.Core.Plugins;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>One <c>IContextIndexPlugin</c> implementation of a loaded assembly.</summary>
public sealed record LoadedPluginEntry(string Id, string DisplayName, string Version, IReadOnlyList<string> Contributions);

/// <summary>
/// A plugin assembly loaded into its own <see cref="AssemblyLoadContext"/> (not collectible, see
/// <see cref="PluginLoader.PluginLoadContext"/>), with the components its entry points registered.
/// </summary>
public sealed partial class LoadedPlugin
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
    /// <summary>
    /// Tracks the load context after <see cref="Unload"/>. Plugin load contexts are not collectible, so it stays alive until the process
    /// exits (a collectible one would stay alive until no code or object of the plugin is referenced).
    /// </summary>
    public WeakReference ContextReference { get; }
    public List<LoadedPluginEntry> Entries { get; } = [];
    public List<IContentAnalyzer> ContentAnalyzers { get; } = [];
    public List<ICorpusAnalyzer> CorpusAnalyzers { get; } = [];
    public List<IDiagramParser> DiagramParsers { get; } = [];
    public List<IFragmentLanguageAnalyzer> FragmentAnalyzers { get; } = [];
    public List<ISourceConnector> SourceConnectors { get; } = [];
    public List<IEmbeddingProviderFactory> EmbeddingProviderFactories { get; } = [];
    /// <summary>Placement strategies for local chat models (capability <c>model-placement</c>; activated and deactivated without a restart).</summary>
    public List<IModelPlacementStrategy> PlacementStrategies { get; } = [];
    /// <summary>Placement strategies for local embedding models (capability <c>embedding-placement</c>; activated and deactivated without a restart).</summary>
    public List<IEmbeddingPlacementStrategy> EmbeddingPlacementStrategies { get; } = [];
    /// <summary>Embedding work schedulers of indexing runs (capability <c>indexing-engine</c>; activated and deactivated without a restart).</summary>
    public List<IEmbeddingWorkScheduler> EmbeddingSchedulers { get; } = [];
    /// <summary>Observers of indexing progress (capability <c>indexing-engine</c>).</summary>
    public List<IIndexingProgressObserver> ProgressObservers { get; } = [];
    /// <summary>The host services the plugin was given (its license context for placement calls).</summary>
    public IPluginHost? Host { get; internal set; }
    public IReadOnlyList<string> RejectedDependencies => Context.RejectedDependencies;

    /// <summary>
    /// Source connectors and embedding providers are registered in the dependency-injection container at startup, so
    /// plugins contributing them are activated and deactivated only by a restart.
    /// </summary>
    public bool HasServiceContributions => SourceConnectors.Count > 0 || EmbeddingProviderFactories.Count > 0;

    public IReadOnlyList<string> Contributions => Entries.SelectMany(e => e.Contributions).ToList();

    public string PluginId => Entries.Count == 0 ? Path.GetFileNameWithoutExtension(RelativePath) : string.Join("+", Entries.Select(e => e.Id));
    public string Version => Entries.FirstOrDefault()?.Version ?? "";

    /// <summary>
    /// Retires the plugin: its components are dropped and in-flight calls finish. The load context is not collectible, so the plugin's
    /// code stays in memory until ContextIndex restarts (<see cref="PluginLoader.PluginLoadContext"/> explains why).
    /// </summary>
    internal void Unload()
    {
        Extensions.Clear();
        ContentAnalyzers.Clear();
        CorpusAnalyzers.Clear();
        DiagramParsers.Clear();
        FragmentAnalyzers.Clear();
        SourceConnectors.Clear();
        EmbeddingProviderFactories.Clear();
        PlacementStrategies.Clear();
        EmbeddingPlacementStrategies.Clear();
        EmbeddingSchedulers.Clear();
        ProgressObservers.Clear();
        if (!Context.IsCollectible) return;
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
/// <see cref="AssemblyLoadContext"/> sharing only the ContextIndex.Core contract assembly (and framework assemblies) with the host.
/// </summary>
public static partial class PluginLoader
{
    public static string Hash(string file) => PluginPackageScanner.Hash(File.ReadAllBytes(file));

    public static string Hash(byte[] bytes) => PluginPackageScanner.Hash(bytes);

    /// <summary>
    /// Loads the package and runs its entry points' <c>Register</c>. Throws <see cref="PluginLoadException"/> on failure; the
    /// components registered until then are dropped (the load context itself stays in memory, like every plugin load context).
    /// </summary>
    /// <summary>How long a plugin's constructor and <c>Register</c> may run before activation is abandoned.</summary>
    public static readonly TimeSpan DefaultRegistrationTimeout = TimeSpan.FromSeconds(30);

    public static LoadedPlugin Load(PluginPackage package, string pluginsDirectory, IReadOnlySet<string> approvedDependencies,
        string nativeCacheDirectory, ILogger logger, TimeSpan? registrationTimeout = null, IPluginHost? host = null)
    {
        // Re-verify at load time: the bytes about to be loaded must be exactly the approved ones.
        if (package.Bytes.Length == 0 || !string.Equals(Hash(package.Bytes), package.Sha256, StringComparison.Ordinal))
            throw new PluginLoadException("The plugin bytes do not match the approved SHA-256.");
        CheckManifest(package);
        RevalidatePackageFiles(package, pluginsDirectory);
        var context = new PluginLoadContext(package.FullPath, pluginsDirectory, approvedDependencies,
            Path.Combine(nativeCacheDirectory, package.ManifestSha256[..16]), logger);
        var loaded = new LoadedPlugin(package, context) { Host = host };
        try
        {
            var assembly = context.LoadVerified(package.Bytes, package.FullPath);
            var entryTypes = assembly.GetExportedTypes()
                .Where(t => typeof(IContextIndexPlugin).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false }).ToList();
            if (entryTypes.Count == 0) throw new PluginLoadException("No public IContextIndexPlugin implementation found.");
            var timeout = registrationTimeout ?? DefaultRegistrationTimeout;
            foreach (var type in entryTypes)
            {
                var registration = new Registration(loaded, host);
                // Plugin code (constructor, Register, the identity getters) runs on its own thread with a deadline so that a plugin that
                // hangs cannot block the host's startup. A timed-out plugin is NOT stopped - in-process code cannot be aborted safely - it
                // is only not activated; its thread may keep running until the process restarts (docs/PLUGINS.md, "Limits").
                var run = Task.Factory.StartNew(() =>
                {
                    var plugin = (IContextIndexPlugin)Activator.CreateInstance(type)!;
                    plugin.Register(registration);
                    return new LoadedPluginEntry(Limit(plugin.Id), Limit(plugin.DisplayName), Limit(plugin.Version), registration.Contributions);
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                try
                {
                    if (!run.Wait(timeout))
                        throw new PluginLoadException($"{type.FullName}: creating the plugin and Register did not finish within {timeout.TotalSeconds:0} s; it was not activated. " +
                                                      "Its code may still be running: remove the plugin and restart ContextIndex.");
                }
                catch (AggregateException ex) when (ex.InnerException is not null)
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException is TargetInvocationException { InnerException: { } inner } ? inner : ex.InnerException).Throw();
                }
                loaded.Entries.Add(run.Result);
            }
            CheckDeclaredContributions(package, loaded);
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

    /// <summary>
    /// A manifest, when present, must be valid and compatible with this host (plugin API version, host version range). Packages without a
    /// manifest (plugins built before manifests existed) still load; the administration page reports the missing manifest.
    /// </summary>
    private static void CheckManifest(PluginPackage package)
    {
        if (!package.HasManifestFile) return;
        if (package.Manifest is null || package.ManifestErrors.Count > 0)
            throw new PluginLoadException("The plugin manifest is invalid: " + string.Join(" ", package.ManifestErrors.Take(5)));
        var host = Core.Versioning.ProductInfo.Current;
        if (PluginManifestReader.CheckCompatibility(package.Manifest, host.Semantic, host.IsDevelopmentBuild, PluginSdk.ApiVersion) is { } problem)
            throw new PluginLoadException("Incompatible plugin: " + problem);
        var expected = package.ExpectedPluginId;
        if (package.Metadata?.EntryPoints.Any(e => e.Id is not null) == true && !string.Equals(package.Manifest.Id, expected, StringComparison.Ordinal))
            throw new PluginLoadException($"The manifest id '{package.Manifest.Id}' differs from the plugin's id '{expected}'.");
    }

    /// <summary>
    /// The package files on disk must still be the ones scanned (and approved): a changed .deps.json, manifest, native library or
    /// dependency between the scan and the activation stops it. Assemblies are additionally checked when they are loaded.
    /// </summary>
    private static void RevalidatePackageFiles(PluginPackage package, string pluginsDirectory)
    {
        foreach (var file in package.Dependencies)
        {
            var path = Path.Combine(pluginsDirectory, file.Path.Replace('/', Path.DirectorySeparatorChar));
            string? hash;
            try
            {
                hash = File.Exists(path) ? Hash(path) : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                hash = null;
            }
            if (!string.Equals(hash, file.Sha256, StringComparison.Ordinal))
                throw new PluginLoadException($"{file.Path} changed or disappeared since the plugin directory was scanned; re-scan and review the approval.");
        }
    }

    /// <summary>With a manifest, every registered contribution and every entry id must be declared.</summary>
    private static void CheckDeclaredContributions(PluginPackage package, LoadedPlugin loaded)
    {
        if (package.Manifest is not { } manifest) return;
        var undeclared = loaded.Contributions.Select(c => c.Split(':', 2)[0]).Distinct(StringComparer.Ordinal)
            .Where(kind => !manifest.Capabilities.Contains(kind)).ToList();
        if (undeclared.Count > 0)
            throw new PluginLoadException("The plugin registered capabilities its manifest does not declare: " + string.Join(", ", undeclared) + ".");
        if (loaded.Entries.All(e => e.Id != manifest.Id))
            throw new PluginLoadException($"No plugin entry point has the manifest id '{manifest.Id}'.");
    }

    private static string Limit(string? value, int max = 200)
    {
        var text = new string((value ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        return text.Length > max ? text[..max] : text;
    }

    private sealed partial class Registration(LoadedPlugin loaded, IPluginHost? host) : IPluginRegistration
    {
        public List<string> Contributions { get; } = [];

        public IPluginHost? Host => host;

        private void Track(string kind, string id) => Contributions.Add($"{kind}:{Limit(id, 100)}");

        public void AddContentAnalyzer(IContentAnalyzer analyzer)
        {
            ArgumentNullException.ThrowIfNull(analyzer);
            loaded.ContentAnalyzers.Add(analyzer);
            Track("content-analyzer", analyzer.Id);
            // Attachment contracts (plugin API 1.5) are capabilities of their own: the manifest declares them, so an older host refuses the plugin.
            if (analyzer is IBinaryContentAnalyzer) Track(PluginCapabilities.BinaryAnalyzer, analyzer.Id);
            if (analyzer is IAttachmentTextContributor) Track(PluginCapabilities.AttachmentText, analyzer.Id);
        }
        public void AddCorpusAnalyzer(ICorpusAnalyzer analyzer) { ArgumentNullException.ThrowIfNull(analyzer); loaded.CorpusAnalyzers.Add(analyzer); Track("corpus-analyzer", analyzer.Id); }
        public void AddDiagramParser(IDiagramParser parser) { ArgumentNullException.ThrowIfNull(parser); loaded.DiagramParsers.Add(parser); Track("diagram-parser", parser.Id); }
        public void AddFragmentAnalyzer(IFragmentLanguageAnalyzer analyzer) { ArgumentNullException.ThrowIfNull(analyzer); loaded.FragmentAnalyzers.Add(analyzer); Track("fragment-analyzer", analyzer.Id); }
        public void AddSourceConnector(ISourceConnector connector) { ArgumentNullException.ThrowIfNull(connector); loaded.SourceConnectors.Add(connector); Track("source-connector", connector.Id); }
        public void AddEmbeddingProviderFactory(IEmbeddingProviderFactory factory) { ArgumentNullException.ThrowIfNull(factory); loaded.EmbeddingProviderFactories.Add(factory); Track("embedding-provider", factory.ProviderId); }

        /// <summary>
        /// A placement strategy: its contract version must be one this host implements (1 to <see cref="ModelPlacementApi.Version"/>), its id
        /// valid and its settings schema well-formed; otherwise the activation fails with the reason.
        /// </summary>
        public void AddModelPlacementStrategy(IModelPlacementStrategy strategy)
        {
            ArgumentNullException.ThrowIfNull(strategy);
            var version = strategy.ContractVersion;
            if (version < 1 || version > ModelPlacementApi.Version)
                throw new PluginLoadException($"The placement strategy '{Limit(strategy.Id, 80)}' implements placement contract {version}; this ContextIndex supports 1 to {ModelPlacementApi.Version}.");
            if (!ModelPlacementApi.IsValidStrategyId(strategy.Id))
                throw new PluginLoadException($"Invalid placement strategy id '{Limit(strategy.Id, 80)}' (lower-case letters and digits separated by '.', '-' or '/').");
            if (string.IsNullOrWhiteSpace(strategy.DisplayName)) throw new PluginLoadException($"The placement strategy '{strategy.Id}' has no display name.");
            if (PlacementPlanValidator.ValidateSchema(strategy.SettingsSchema) is { Count: > 0 } problems)
                throw new PluginLoadException($"The settings of the placement strategy '{strategy.Id}' are invalid: " + string.Join(" ", problems.Take(5)));
            if (loaded.PlacementStrategies.Any(s => s.Id == strategy.Id)) throw new PluginLoadException($"The placement strategy '{strategy.Id}' is registered twice.");
            loaded.PlacementStrategies.Add(strategy);
            Track(PluginCapabilities.ModelPlacement, strategy.Id);
        }

        /// <summary>
        /// An embedding placement strategy: contract version 1 to <see cref="EmbeddingPlacementApi.Version"/>, a valid id, a display name and a
        /// well-formed settings schema; otherwise the activation fails with the reason.
        /// </summary>
        public void AddEmbeddingPlacementStrategy(IEmbeddingPlacementStrategy strategy)
        {
            ArgumentNullException.ThrowIfNull(strategy);
            var version = strategy.ContractVersion;
            if (version < 1 || version > EmbeddingPlacementApi.Version)
                throw new PluginLoadException($"The embedding placement strategy '{Limit(strategy.Id, 80)}' implements contract {version}; this ContextIndex supports 1 to {EmbeddingPlacementApi.Version}.");
            if (!ModelPlacementApi.IsValidStrategyId(strategy.Id))
                throw new PluginLoadException($"Invalid embedding placement strategy id '{Limit(strategy.Id, 80)}' (lower-case letters and digits separated by '.', '-' or '/').");
            if (string.IsNullOrWhiteSpace(strategy.DisplayName)) throw new PluginLoadException($"The embedding placement strategy '{strategy.Id}' has no display name.");
            if (PlacementPlanValidator.ValidateSchema(strategy.SettingsSchema) is { Count: > 0 } problems)
                throw new PluginLoadException($"The settings of the embedding placement strategy '{strategy.Id}' are invalid: " + string.Join(" ", problems.Take(5)));
            if (loaded.EmbeddingPlacementStrategies.Any(s => s.Id == strategy.Id))
                throw new PluginLoadException($"The embedding placement strategy '{strategy.Id}' is registered twice.");
            loaded.EmbeddingPlacementStrategies.Add(strategy);
            Track(PluginCapabilities.EmbeddingPlacement, strategy.Id);
        }

        /// <summary>An embedding work scheduler: contract version 1 to <see cref="IndexingEngineApi.Version"/>, a valid id that is not the built-in one.</summary>
        public void AddEmbeddingWorkScheduler(IEmbeddingWorkScheduler scheduler)
        {
            ArgumentNullException.ThrowIfNull(scheduler);
            var version = scheduler.ContractVersion;
            if (version < 1 || version > IndexingEngineApi.Version)
                throw new PluginLoadException($"The embedding scheduler '{Limit(scheduler.Id, 80)}' implements indexing-engine contract {version}; this ContextIndex supports 1 to {IndexingEngineApi.Version}.");
            if (!IndexingEngineApi.IsValidSchedulerId(scheduler.Id) || scheduler.Id == IndexingEngineApi.DefaultSchedulerId)
                throw new PluginLoadException($"Invalid embedding scheduler id '{Limit(scheduler.Id, 80)}' (lower-case letters and digits separated by '.', '-' or '/'; not '{IndexingEngineApi.DefaultSchedulerId}').");
            if (string.IsNullOrWhiteSpace(scheduler.DisplayName)) throw new PluginLoadException($"The embedding scheduler '{scheduler.Id}' has no display name.");
            if (loaded.EmbeddingSchedulers.Any(s => s.Id == scheduler.Id)) throw new PluginLoadException($"The embedding scheduler '{scheduler.Id}' is registered twice.");
            loaded.EmbeddingSchedulers.Add(scheduler);
            Track(PluginCapabilities.IndexingEngine, "scheduler/" + scheduler.Id);
        }

        /// <summary>An indexing progress observer (contract version 1 to <see cref="IndexingEngineApi.Version"/>).</summary>
        public void AddIndexingProgressObserver(IIndexingProgressObserver observer)
        {
            ArgumentNullException.ThrowIfNull(observer);
            if (observer.ContractVersion < 1 || observer.ContractVersion > IndexingEngineApi.Version)
                throw new PluginLoadException($"The indexing progress observer implements indexing-engine contract {observer.ContractVersion}; this ContextIndex supports 1 to {IndexingEngineApi.Version}.");
            loaded.ProgressObservers.Add(observer);
            Track(PluginCapabilities.IndexingEngine, "observer/" + loaded.ProgressObservers.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// Isolated load context; the shared contract assembly (ContextIndex.Core) always comes from the host.
    /// Dependencies found next to the plugin (inside the plugins directory) are loaded from verified bytes only when their
    /// SHA-256 is approved; otherwise resolution falls back to the host (assemblies the host ships) or fails.
    /// </summary>
    /// <remarks>
    /// Not collectible, on purpose: collecting a collectible context corrupts the memory of the process on .NET 10.0.15 and 11.0.0 (a
    /// runtime defect fixed upstream in dotnet/runtime#134983, see docs/PLUGIN-LOAD-CONTEXTS.md). When a collectible context is collected,
    /// the runtime reuses its thread-static slots for the next collectible types, but threads that used them keep stale handles; when such
    /// a thread exits, the runtime frees those handles in the other, live context and drops whatever they now hold there (for example the
    /// static fields of <c>ArrayPool&lt;T&gt;</c> over a plugin type), which then point to reused memory. A replaced or deactivated plugin
    /// therefore stays loaded, unused, until ContextIndex restarts.
    /// </remarks>
    internal sealed class PluginLoadContext(string pluginPath, string pluginsDirectory, IReadOnlySet<string> approved, string nativeCacheDirectory, ILogger logger)
        : AssemblyLoadContext(name: "plugin:" + Path.GetFileNameWithoutExtension(pluginPath), isCollectible: false)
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
            // The contract assemblies always come from the host so that contract types match (a copy shipped with the plugin is ignored).
            if (assemblyName.Name is null or "ContextIndex.Core" or "ContextIndex.Plugins.Sdk") return null;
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
