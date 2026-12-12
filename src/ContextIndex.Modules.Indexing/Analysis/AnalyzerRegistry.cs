// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Indexing.Analysis;

public sealed record AnalyzerDescriptor(string Id, string DisplayName, string Version, string Type, bool Enabled, string Origin);

/// <summary>
/// Hosts analyzer plugins (built-in and approved external). Every plugin call is isolated: exceptions and timeouts
/// become diagnostics, and a plugin that keeps failing is disabled for the rest of the run (circuit breaker).
/// The catalog combines the built-in analyzers with the analyzers of the currently active plugins
/// (<see cref="IPluginAnalyzerSource"/>), which change at runtime when an administrator approves or revokes a plugin.
/// Each indexing run works with the catalog captured by <see cref="BeginRun"/>: runs that start after a revocation no
/// longer use the plugin, while runs already in progress finish with the analyzers they started with.
/// </summary>
public sealed class AnalyzerRegistry
{
    private const int CircuitBreakerThreshold = 25;

    private readonly IReadOnlyList<IContentAnalyzer> builtInContent;
    private readonly IReadOnlyList<ICorpusAnalyzer> builtInCorpus;
    private readonly IReadOnlyList<IDiagramParser> builtInDiagram;
    private readonly IReadOnlyList<IFragmentLanguageAnalyzer> builtInFragment;
    private readonly IPluginAnalyzerSource? plugins;
    private readonly ILogger<AnalyzerRegistry> logger;
    private readonly Lock catalogLock = new();
    private volatile CatalogEntry? cached;
    /// <summary>Circuit-breaker state of the current indexing run (flows with the run's async context).</summary>
    private readonly AsyncLocal<BreakerState?> currentRun = new();
    /// <summary>State used outside a run, and the analyzers tripped by the most recent runs (for display).</summary>
    private readonly BreakerState defaultState = new();
    private readonly ConcurrentDictionary<string, bool> recentlyTripped = new(StringComparer.Ordinal);
    /// <summary>Analyses in which a plugin refused the work (<see cref="PluginWorkRefusedException"/>).</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<DocumentAnalysis, object> refused = new();
    /// <summary>
    /// One call at a time per plugin analyzer: the file stage parses files in parallel, and a plugin's analyzer may keep state that is not
    /// thread-safe. Built-in analyzers are thread-safe (no shared mutable state; caches are locked or concurrent) and run in parallel.
    /// </summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, SemaphoreSlim> pluginGates = new();

    private sealed class BreakerState
    {
        public ConcurrentDictionary<string, int> ConsecutiveFailures { get; } = new(StringComparer.Ordinal);
        public ConcurrentDictionary<string, bool> Tripped { get; } = new(StringComparer.Ordinal);
        /// <summary>Analyzer catalog of the run (null outside a run: the current catalog applies). Cleared when the run ends.</summary>
        public Catalog? Catalog { get; set; }
    }

    private sealed record CatalogEntry(PluginAnalyzerSet Source, Catalog Catalog);

    /// <summary>Immutable combination of built-in and plugin analyzers.</summary>
    private sealed class Catalog
    {
        public required IReadOnlyList<IContentAnalyzer> Content { get; init; }
        public required IReadOnlyList<ICorpusAnalyzer> Corpus { get; init; }
        public required IReadOnlyList<IDiagramParser> Diagram { get; init; }
        public required IReadOnlyList<IFragmentLanguageAnalyzer> Fragment { get; init; }
        /// <summary>Origin per plugin instance ("plugin:&lt;id&gt;@&lt;version&gt;"); instances not listed are built-in.</summary>
        public required IReadOnlyDictionary<object, string> Origins { get; init; }
        /// <summary>Plugin fragment analyzers: they can change what any document yields, so they are part of every fingerprint.</summary>
        public required string FragmentFingerprint { get; init; }
    }

    private BreakerState State => currentRun.Value ?? defaultState;

    /// <summary>The catalog of the current run, or the current catalog outside a run.</summary>
    private Catalog Analyzers => currentRun.Value?.Catalog ?? CurrentCatalog;

    /// <summary>Timeout of a single file analyzer call (tests may shorten it).</summary>
    public TimeSpan FileAnalyzerTimeout { get; init; } = TimeSpan.FromSeconds(60);
    public TimeSpan CorpusAnalyzerTimeout { get; init; } = TimeSpan.FromMinutes(20);

    public AnalyzerRegistry(
        IEnumerable<IContentAnalyzer> contentAnalyzers,
        IEnumerable<ICorpusAnalyzer> corpusAnalyzers,
        IEnumerable<IDiagramParser> diagramParsers,
        IEnumerable<IFragmentLanguageAnalyzer> fragmentAnalyzers,
        ILogger<AnalyzerRegistry> logger,
        IPluginAnalyzerSource? plugins = null)
    {
        builtInContent = contentAnalyzers.ToList();
        builtInCorpus = corpusAnalyzers.ToList();
        builtInDiagram = diagramParsers.ToList();
        builtInFragment = fragmentAnalyzers.ToList();
        this.logger = logger;
        this.plugins = plugins;
    }

    /// <summary>The catalog for the currently active plugins (rebuilt when the plugin set changes).</summary>
    private Catalog CurrentCatalog
    {
        get
        {
            var source = plugins?.Current ?? PluginAnalyzerSet.Empty;
            if (cached is { } hit && ReferenceEquals(hit.Source, source)) return hit.Catalog;
            lock (catalogLock)
            {
                if (cached is { } again && ReferenceEquals(again.Source, source)) return again.Catalog;
                var catalog = Build(source);
                cached = new CatalogEntry(source, catalog);
                return catalog;
            }
        }
    }

    private Catalog Build(PluginAnalyzerSet source)
    {
        var origins = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        var fragmentVersions = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        var content = new List<IContentAnalyzer>(builtInContent);
        var corpus = new List<ICorpusAnalyzer>(builtInCorpus);
        var diagram = new List<IDiagramParser>(builtInDiagram);
        var fragment = new List<IFragmentLanguageAnalyzer>(builtInFragment);
        foreach (var plugin in source.Plugins)
        {
            foreach (var a in plugin.ContentAnalyzers) origins[a] = plugin.Origin;
            foreach (var a in plugin.CorpusAnalyzers) origins[a] = plugin.Origin;
            foreach (var a in plugin.DiagramParsers) origins[a] = plugin.Origin;
            foreach (var a in plugin.FragmentAnalyzers)
            {
                origins[a] = plugin.Origin;
                fragmentVersions[a] = plugin.PluginId + "@" + plugin.Version;
            }
            content.AddRange(plugin.ContentAnalyzers);
            corpus.AddRange(plugin.CorpusAnalyzers);
            diagram.AddRange(plugin.DiagramParsers);
            fragment.AddRange(plugin.FragmentAnalyzers);
        }
        // Built-in analyzers come first, so a plugin can never replace a built-in analyzer by reusing its id.
        var fragments = Distinct(fragment, a => a.Id);
        var fingerprint = new StringBuilder();
        foreach (var f in fragments.Where(fragmentVersions.ContainsKey))
            fingerprint.Append("fragment:").Append(f.Id).Append('@').Append(fragmentVersions[f]).Append(';');
        return new Catalog
        {
            Content = Distinct(content, a => a.Id).OrderByDescending(a => a.Priority).ThenBy(a => a.Id, StringComparer.Ordinal).ToList(),
            Corpus = Distinct(corpus, a => a.Id),
            Diagram = Distinct(diagram, a => a.Id),
            Fragment = fragments,
            Origins = origins,
            FragmentFingerprint = fingerprint.ToString(),
        };

        List<T> Distinct<T>(List<T> items, Func<T, string> id) where T : class
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<T>();
            foreach (var item in items)
            {
                if (seen.Add(id(item))) result.Add(item);
                else if (origins.TryGetValue(item, out var origin))
                    logger.LogWarning("Analyzer id {Analyzer} of {Origin} is already used by another analyzer; the plugin's analyzer is ignored", id(item), origin);
            }
            return result;
        }
    }

    public IReadOnlyList<AnalyzerDescriptor> Describe()
    {
        var catalog = CurrentCatalog;
        var list = new List<AnalyzerDescriptor>();
        list.AddRange(catalog.Content.Select(a => new AnalyzerDescriptor(a.Id, a.DisplayName, a.Version, "content", !IsTrippedForDisplay(a.Id), OriginOf(catalog, a))));
        list.AddRange(catalog.Corpus.Select(a => new AnalyzerDescriptor(a.Id, a.DisplayName, a.Version, "corpus", !IsTrippedForDisplay(a.Id), OriginOf(catalog, a))));
        list.AddRange(catalog.Diagram.Select(a => new AnalyzerDescriptor(a.Id, a.DisplayName, a.Version, "diagram", !IsTrippedForDisplay(a.Id), OriginOf(catalog, a))));
        list.AddRange(catalog.Fragment.Select(a => new AnalyzerDescriptor(a.Id, a.Id, "-", "fragment", !IsTrippedForDisplay(a.Id), OriginOf(catalog, a))));
        return list;
    }

    /// <summary>
    /// Starts fresh circuit breakers for the calling indexing run and captures the analyzer catalog the run uses.
    /// Concurrent runs (several projects) have independent state; dispose the returned scope when the run ends.
    /// </summary>
    public IDisposable BeginRun()
    {
        var previous = currentRun.Value;
        var state = new BreakerState { Catalog = CurrentCatalog };
        currentRun.Value = state;
        recentlyTripped.Clear();
        return new RunScope(() =>
        {
            // Timers or pools created during the run capture the execution context (and with it this AsyncLocal value) for their
            // lifetime: drop the catalog so that it cannot keep unloaded plugin load contexts alive.
            state.Catalog = null;
            currentRun.Value = previous;
        });
    }

    private sealed class RunScope(Action end) : IDisposable
    {
        private int disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0) end();
        }
    }

    public IReadOnlyList<IContentAnalyzer> ContentAnalyzersFor(SourceFileDescriptor file) =>
        Analyzers.Content.Where(a => SafeCanAnalyze(() => a.CanAnalyze(file), a.Id)).ToList();

    public IReadOnlyList<ICorpusAnalyzer> CorpusAnalyzersFor(SourceFileDescriptor file) =>
        Analyzers.Corpus.Where(a => SafeCanAnalyze(() => a.CanAnalyze(file), a.Id)).ToList();

    public IReadOnlyList<ICorpusAnalyzer> CorpusAnalyzers => Analyzers.Corpus;

    /// <summary>Identity of all analyzer versions that apply to a file. A change forces re-analysis.</summary>
    public string FingerprintFor(SourceFileDescriptor file)
    {
        var sb = new StringBuilder();
        foreach (var a in ContentAnalyzersFor(file)) sb.Append(a.Id).Append('@').Append(a.Version).Append(';');
        foreach (var a in CorpusAnalyzersFor(file)) sb.Append(a.Id).Append('@').Append(a.Version).Append(';');
        var catalog = Analyzers;
        foreach (var p in catalog.Diagram) sb.Append(p.Id).Append('@').Append(p.Version).Append(';');
        sb.Append(catalog.FragmentFingerprint);
        // Raised when the pipeline writes documents differently (every file is analyzed again once). 4: keyword text without Arabic marks.
        sb.Append("pipeline@4");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16];
    }

    /// <summary>Runs all applicable file analyzers and merges their results. Never throws (except for cancellation).</summary>
    public async Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
    {
        var analyzers = ContentAnalyzersFor(file.Descriptor);
        var context2 = new AnalysisContext
        {
            ProjectId = context.ProjectId, SourceName = context.SourceName, SourceKind = context.SourceKind,
            DocumentKey = context.DocumentKey, FactCertainty = context.FactCertainty, Services = context.Services,
            ChunkTargetCharacters = context.ChunkTargetCharacters, ChunkMaxCharacters = context.ChunkMaxCharacters, LinkedProjects = context.LinkedProjects,
            Fragments = new FragmentRouter(this, depth: 0),
        };
        DocumentAnalysis? merged = null;
        foreach (var analyzer in analyzers)
        {
            if (IsTripped(analyzer.Id)) continue;
            var result = await SerializedForPluginsAsync(analyzer, () => RunIsolatedAsync(analyzer.Id, FileAnalyzerTimeout,
                ct => analyzer.AnalyzeAsync(context2, file, ct), cancellationToken), cancellationToken);
            if (result.Analysis is null)
            {
                merged ??= new DocumentAnalysis();
                // A plugin that deliberately refuses work (for example without a valid license) is not a failure.
                merged.Diagnostics.Add(new AnalysisDiagnostic(result.Refused ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error, result.Error ?? "Analyzer failed.", null, analyzer.Id));
                if (result.Refused) refused.AddOrUpdate(merged, analyzer.Id);
                continue;
            }
            if (merged is null) merged = result.Analysis;
            else
            {
                var wasRefused = refused.TryGetValue(merged, out _);
                merged.Merge(result.Analysis);
                if (wasRefused) refused.AddOrUpdate(merged, analyzer.Id);
            }
        }
        return merged ?? new DocumentAnalysis();
    }

    /// <summary>
    /// The binary analyzer of a file (PDF, Office, images; the applicable <see cref="IBinaryContentAnalyzer"/> with the highest priority), or null
    /// for files read as text. A tripped analyzer counts as absent, so its files are skipped rather than decoded as text.
    /// </summary>
    public IBinaryContentAnalyzer? BinaryAnalyzerFor(SourceFileDescriptor file) =>
        ContentAnalyzersFor(file).OfType<IBinaryContentAnalyzer>().FirstOrDefault();

    /// <summary>The contributors of text to the file's attachment (text recognition plugins, <see cref="IAttachmentTextContributor"/>).</summary>
    public IReadOnlyList<IAttachmentTextContributor> TextContributorsFor(SourceFileDescriptor file) =>
        ContentAnalyzersFor(file).OfType<IAttachmentTextContributor>().ToList();

    /// <summary>Runs a text contributor isolated like every analyzer; null with the error when it failed, timed out or refused.</summary>
    public async Task<(AttachmentTextContribution? Contribution, string? Error)> ContributeTextAsync(IAttachmentTextContributor contributor, AnalysisContext context,
        BinarySourceFile file, BinaryDocumentAnalysis primary, BinaryAnalysisLimits limits, CancellationToken cancellationToken)
    {
        if (IsTripped(contributor.Id)) return (null, $"Analyzer '{contributor.Id}' is disabled for this run after repeated failures.");
        var result = await SerializedForPluginsAsync(contributor, () => RunIsolatedAsync(contributor.Id, limits.Timeout,
            async ct => await contributor.ContributeAsync(context, file, primary, limits, ct) ?? new AttachmentTextContribution(), cancellationToken), cancellationToken);
        return (result.Analysis, result.Error);
    }

    /// <summary>True when a binary analyzer applies to the file (also when it is tripped for the run).</summary>
    public bool IsBinary(SourceFileDescriptor file) => BinaryAnalyzerFor(file) is not null;

    /// <summary>
    /// Runs a binary analyzer with the same isolation as text analyzers (its own time limit <see cref="BinaryAnalysisLimits.Timeout"/>, the circuit
    /// breaker, one call at a time for plugins). Null with the error when the analyzer failed, timed out or refused (never throws, except for
    /// cancellation).
    /// </summary>
    public async Task<(BinaryDocumentAnalysis? Analysis, string? Error, bool Refused)> AnalyzeBinaryAsync(IBinaryContentAnalyzer analyzer, AnalysisContext context,
        BinarySourceFile file, BinaryAnalysisLimits limits, CancellationToken cancellationToken)
    {
        if (IsTripped(analyzer.Id)) return (null, $"Analyzer '{analyzer.Id}' is disabled for this run after repeated failures.", false);
        var context2 = new AnalysisContext
        {
            ProjectId = context.ProjectId, SourceName = context.SourceName, SourceKind = context.SourceKind,
            DocumentKey = context.DocumentKey, FactCertainty = context.FactCertainty, Services = context.Services,
            ChunkTargetCharacters = context.ChunkTargetCharacters, ChunkMaxCharacters = context.ChunkMaxCharacters, LinkedProjects = context.LinkedProjects,
            Fragments = new FragmentRouter(this, depth: 0),
        };
        var result = await SerializedForPluginsAsync(analyzer, () => RunIsolatedAsync(analyzer.Id, limits.Timeout,
            ct => analyzer.AnalyzeBinaryAsync(context2, file, limits, ct), cancellationToken), cancellationToken);
        return (result.Analysis, result.Error, result.Refused);
    }

    /// <summary>
    /// True when a plugin analyzer refused to analyze the file (for example without a valid license). The pipeline then keeps the
    /// previously indexed version of the document and analyzes the file again in the next run.
    /// </summary>
    public bool WasRefused(DocumentAnalysis analysis) => refused.TryGetValue(analysis, out _);

    /// <summary>A fingerprint that never equals a real one, so that a file analyzed while a plugin refused is analyzed again next time.</summary>
    public static string RefusedFingerprint(string fingerprint) => "r" + fingerprint[1..];

    public async Task<(IReadOnlyDictionary<string, DocumentAnalysis>? Results, string? Error)> AnalyzeCorpusAsync(
        ICorpusAnalyzer analyzer, CorpusContext context, IReadOnlyList<SourceFile> files, CancellationToken cancellationToken)
    {
        if (IsTripped(analyzer.Id)) return (null, $"Analyzer '{analyzer.Id}' is disabled for this run after repeated failures.");
        var result = await RunIsolatedAsync(analyzer.Id, CorpusAnalyzerTimeout,
            ct => analyzer.AnalyzeAsync(context, files, ct), cancellationToken);
        return (result.Analysis, result.Error);
    }

    /// <summary>Incremental corpus analysis with the same isolation (timeout, circuit breaker) as <see cref="AnalyzeCorpusAsync"/>.</summary>
    public async Task<(IncrementalCorpusResult? Result, string? Error)> AnalyzeCorpusIncrementalAsync(
        IIncrementalCorpusAnalyzer analyzer, CorpusContext context, IncrementalCorpusRequest request, CancellationToken cancellationToken)
    {
        if (IsTripped(analyzer.Id)) return (null, $"Analyzer '{analyzer.Id}' is disabled for this run after repeated failures.");
        var result = await RunIsolatedAsync(analyzer.Id, CorpusAnalyzerTimeout,
            ct => analyzer.AnalyzeIncrementalAsync(context, request, ct), cancellationToken);
        return (result.Analysis, result.Error);
    }

    internal async Task<DocumentAnalysis?> AnalyzeFragmentAsync(AnalysisContext context, string language, string content, int firstLine, int depth, CancellationToken cancellationToken)
    {
        if (depth > 2 || string.IsNullOrWhiteSpace(language)) return null;
        var lang = language.Trim().ToLowerInvariant();
        var nested = new AnalysisContext
        {
            ProjectId = context.ProjectId, SourceName = context.SourceName, SourceKind = context.SourceKind,
            DocumentKey = context.DocumentKey, FactCertainty = context.FactCertainty, Services = context.Services,
            ChunkTargetCharacters = context.ChunkTargetCharacters, ChunkMaxCharacters = context.ChunkMaxCharacters, LinkedProjects = context.LinkedProjects,
            Fragments = new FragmentRouter(this, depth + 1),
        };
        var catalog = Analyzers;
        foreach (var parser in catalog.Diagram)
        {
            if (IsTripped(parser.Id) || !SafeCanAnalyze(() => parser.CanParse(lang), parser.Id)) continue;
            var result = await SerializedForPluginsAsync(parser, () => RunIsolatedAsync(parser.Id, FileAnalyzerTimeout,
                _ => Task.FromResult(parser.Parse(nested, content, firstLine)), cancellationToken), cancellationToken);
            return result.Analysis ?? Failed(parser.Id, result.Error, firstLine);
        }
        foreach (var analyzer in catalog.Fragment)
        {
            if (IsTripped(analyzer.Id) || !SafeCanAnalyze(() => analyzer.CanAnalyzeFragment(lang), analyzer.Id)) continue;
            var result = await SerializedForPluginsAsync(analyzer, () => RunIsolatedAsync(analyzer.Id, FileAnalyzerTimeout,
                ct => analyzer.AnalyzeFragmentAsync(nested, lang, content, firstLine, ct), cancellationToken), cancellationToken);
            return result.Analysis ?? Failed(analyzer.Id, result.Error, firstLine);
        }
        return null;
    }

    /// <summary>Runs a plugin analyzer's call under its own gate (one call at a time); built-in analyzers run directly.</summary>
    private async Task<T> SerializedForPluginsAsync<T>(object analyzer, Func<Task<T>> call, CancellationToken cancellationToken)
    {
        if (!Analyzers.Origins.ContainsKey(analyzer)) return await call();
        var gate = pluginGates.GetValue(analyzer, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try { return await call(); }
        finally { gate.Release(); }
    }

    private static DocumentAnalysis Failed(string id, string? error, int line)
    {
        var analysis = new DocumentAnalysis();
        analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Error, error ?? "Fragment analysis failed.", line, id));
        return analysis;
    }

    private async Task<(T? Analysis, string? Error, bool Refused)> RunIsolatedAsync<T>(string analyzerId, TimeSpan timeout,
        Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken) where T : class
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        try
        {
            // Task.Run: a plugin that blocks synchronously (no await, CPU loop, catastrophic regex) must not block the
            // indexing worker, and the timeout below must still fire.
            var task = Task.Run(() => action(cts.Token), CancellationToken.None);
            var completed = await Task.WhenAny(task, Task.Delay(Timeout.InfiniteTimeSpan, cts.Token)).ConfigureAwait(false);
            if (completed != task)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RecordFailure(analyzerId);
                _ = task.ContinueWith(t => _ = t.Exception, TaskScheduler.Default);
                return (null, $"Analyzer '{analyzerId}' timed out after {timeout.TotalSeconds:0} s.", false);
            }
            var value = await task.ConfigureAwait(false);
            State.ConsecutiveFailures[analyzerId] = 0;
            return (value, null, false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (PluginWorkRefusedException ex)
        {
            // Deliberate refusal (license): reported, but it neither counts toward the circuit breaker nor is logged as an error.
            return (null, $"Analyzer '{analyzerId}' refused the work: {ex.Message}", true);
        }
        catch (Exception ex)
        {
            RecordFailure(analyzerId);
            logger.LogWarning(ex, "Analyzer {Analyzer} failed", analyzerId);
            return (null, $"Analyzer '{analyzerId}' failed: {ex.GetType().Name}: {ex.Message}", false);
        }
    }

    private void RecordFailure(string analyzerId)
    {
        var state = State;
        var count = state.ConsecutiveFailures.AddOrUpdate(analyzerId, 1, (_, c) => c + 1);
        if (count >= CircuitBreakerThreshold && state.Tripped.TryAdd(analyzerId, true))
        {
            recentlyTripped[analyzerId] = true;
            logger.LogError("Analyzer {Analyzer} disabled for the current run after {Count} consecutive failures", analyzerId, count);
        }
    }

    private bool IsTripped(string analyzerId) => State.Tripped.ContainsKey(analyzerId);

    private bool IsTrippedForDisplay(string analyzerId) => recentlyTripped.ContainsKey(analyzerId) || defaultState.Tripped.ContainsKey(analyzerId);

    private bool SafeCanAnalyze(Func<bool> predicate, string analyzerId)
    {
        try { return predicate(); }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Analyzer {Analyzer} threw in its applicability check", analyzerId);
            RecordFailure(analyzerId);
            return false;
        }
    }

    private static string OriginOf(Catalog catalog, object analyzer) => catalog.Origins.TryGetValue(analyzer, out var origin) ? origin : "built-in";

    private sealed class FragmentRouter(AnalyzerRegistry registry, int depth) : IFragmentAnalyzer
    {
        public Task<DocumentAnalysis?> AnalyzeFragmentAsync(AnalysisContext context, string language, string content, int firstLine, CancellationToken cancellationToken) =>
            registry.AnalyzeFragmentAsync(context, language, content, firstLine, depth, cancellationToken);
    }
}

/// <summary>
/// Analyzer contributions of the currently active plugins. Implementations publish a new immutable
/// <see cref="PluginAnalyzerSet"/> whenever a plugin is activated or deactivated.
/// </summary>
public interface IPluginAnalyzerSource
{
    PluginAnalyzerSet Current { get; }
}

/// <summary>Immutable snapshot of the analyzers contributed by active plugins.</summary>
public sealed class PluginAnalyzerSet(IReadOnlyList<PluginAnalyzerContribution> plugins)
{
    public static PluginAnalyzerSet Empty { get; } = new([]);
    public IReadOnlyList<PluginAnalyzerContribution> Plugins { get; } = plugins;
}

/// <summary>Analyzers of one active plugin.</summary>
public sealed record PluginAnalyzerContribution(
    string PluginId,
    string Version,
    IReadOnlyList<IContentAnalyzer> ContentAnalyzers,
    IReadOnlyList<ICorpusAnalyzer> CorpusAnalyzers,
    IReadOnlyList<IDiagramParser> DiagramParsers,
    IReadOnlyList<IFragmentLanguageAnalyzer> FragmentAnalyzers)
{
    public string Origin => "plugin:" + PluginId;
}
