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
/// </summary>
public sealed class AnalyzerRegistry
{
    private const int CircuitBreakerThreshold = 25;

    private readonly IReadOnlyList<IContentAnalyzer> contentAnalyzers;
    private readonly IReadOnlyList<ICorpusAnalyzer> corpusAnalyzers;
    private readonly IReadOnlyList<IDiagramParser> diagramParsers;
    private readonly IReadOnlyList<IFragmentLanguageAnalyzer> fragmentAnalyzers;
    private readonly IPluginOriginProvider? origins;
    private readonly ILogger<AnalyzerRegistry> logger;
    /// <summary>Circuit-breaker state of the current indexing run (flows with the run's async context).</summary>
    private readonly AsyncLocal<BreakerState?> currentRun = new();
    /// <summary>State used outside a run, and the analyzers tripped by the most recent runs (for display).</summary>
    private readonly BreakerState defaultState = new();
    private readonly ConcurrentDictionary<string, bool> recentlyTripped = new(StringComparer.Ordinal);

    private sealed class BreakerState
    {
        public ConcurrentDictionary<string, int> ConsecutiveFailures { get; } = new(StringComparer.Ordinal);
        public ConcurrentDictionary<string, bool> Tripped { get; } = new(StringComparer.Ordinal);
    }

    private BreakerState State => currentRun.Value ?? defaultState;

    /// <summary>Timeout of a single file analyzer call (tests may shorten it).</summary>
    public TimeSpan FileAnalyzerTimeout { get; init; } = TimeSpan.FromSeconds(60);
    public TimeSpan CorpusAnalyzerTimeout { get; init; } = TimeSpan.FromMinutes(20);

    public AnalyzerRegistry(
        IEnumerable<IContentAnalyzer> contentAnalyzers,
        IEnumerable<ICorpusAnalyzer> corpusAnalyzers,
        IEnumerable<IDiagramParser> diagramParsers,
        IEnumerable<IFragmentLanguageAnalyzer> fragmentAnalyzers,
        ILogger<AnalyzerRegistry> logger,
        IPluginOriginProvider? origins = null)
    {
        this.contentAnalyzers = contentAnalyzers.DistinctBy(a => a.Id).OrderByDescending(a => a.Priority).ThenBy(a => a.Id, StringComparer.Ordinal).ToList();
        this.corpusAnalyzers = corpusAnalyzers.DistinctBy(a => a.Id).ToList();
        this.diagramParsers = diagramParsers.DistinctBy(a => a.Id).ToList();
        this.fragmentAnalyzers = fragmentAnalyzers.DistinctBy(a => a.Id).ToList();
        this.logger = logger;
        this.origins = origins;
    }

    public IReadOnlyList<AnalyzerDescriptor> Describe()
    {
        var list = new List<AnalyzerDescriptor>();
        list.AddRange(contentAnalyzers.Select(a => new AnalyzerDescriptor(a.Id, a.DisplayName, a.Version, "content", !IsTrippedForDisplay(a.Id), OriginOf(a))));
        list.AddRange(corpusAnalyzers.Select(a => new AnalyzerDescriptor(a.Id, a.DisplayName, a.Version, "corpus", !IsTrippedForDisplay(a.Id), OriginOf(a))));
        list.AddRange(diagramParsers.Select(a => new AnalyzerDescriptor(a.Id, a.DisplayName, a.Version, "diagram", !IsTrippedForDisplay(a.Id), OriginOf(a))));
        list.AddRange(fragmentAnalyzers.Select(a => new AnalyzerDescriptor(a.Id, a.Id, "-", "fragment", !IsTrippedForDisplay(a.Id), OriginOf(a))));
        return list;
    }

    /// <summary>
    /// Starts fresh circuit breakers for the calling indexing run. Concurrent runs (several projects) have independent
    /// state; dispose the returned scope when the run ends.
    /// </summary>
    public IDisposable BeginRun()
    {
        var previous = currentRun.Value;
        currentRun.Value = new BreakerState();
        recentlyTripped.Clear();
        return new RunScope(() => currentRun.Value = previous);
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
        contentAnalyzers.Where(a => SafeCanAnalyze(() => a.CanAnalyze(file), a.Id)).ToList();

    public IReadOnlyList<ICorpusAnalyzer> CorpusAnalyzersFor(SourceFileDescriptor file) =>
        corpusAnalyzers.Where(a => SafeCanAnalyze(() => a.CanAnalyze(file), a.Id)).ToList();

    public IReadOnlyList<ICorpusAnalyzer> CorpusAnalyzers => corpusAnalyzers;

    /// <summary>Identity of all analyzer versions that apply to a file. A change forces re-analysis.</summary>
    public string FingerprintFor(SourceFileDescriptor file)
    {
        var sb = new StringBuilder();
        foreach (var a in ContentAnalyzersFor(file)) sb.Append(a.Id).Append('@').Append(a.Version).Append(';');
        foreach (var a in CorpusAnalyzersFor(file)) sb.Append(a.Id).Append('@').Append(a.Version).Append(';');
        foreach (var p in diagramParsers) sb.Append(p.Id).Append('@').Append(p.Version).Append(';');
        sb.Append("pipeline@3");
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
            ChunkTargetCharacters = context.ChunkTargetCharacters, ChunkMaxCharacters = context.ChunkMaxCharacters,
            Fragments = new FragmentRouter(this, depth: 0),
        };
        DocumentAnalysis? merged = null;
        foreach (var analyzer in analyzers)
        {
            if (IsTripped(analyzer.Id)) continue;
            var result = await RunIsolatedAsync(analyzer.Id, FileAnalyzerTimeout,
                ct => analyzer.AnalyzeAsync(context2, file, ct), cancellationToken);
            if (result.Analysis is null)
            {
                merged ??= new DocumentAnalysis();
                merged.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Error, result.Error ?? "Analyzer failed.", null, analyzer.Id));
                continue;
            }
            if (merged is null) merged = result.Analysis;
            else merged.Merge(result.Analysis);
        }
        return merged ?? new DocumentAnalysis();
    }

    public async Task<(IReadOnlyDictionary<string, DocumentAnalysis>? Results, string? Error)> AnalyzeCorpusAsync(
        ICorpusAnalyzer analyzer, CorpusContext context, IReadOnlyList<SourceFile> files, CancellationToken cancellationToken)
    {
        if (IsTripped(analyzer.Id)) return (null, $"Analyzer '{analyzer.Id}' is disabled for this run after repeated failures.");
        var result = await RunIsolatedAsync(analyzer.Id, CorpusAnalyzerTimeout,
            ct => analyzer.AnalyzeAsync(context, files, ct), cancellationToken);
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
            ChunkTargetCharacters = context.ChunkTargetCharacters, ChunkMaxCharacters = context.ChunkMaxCharacters,
            Fragments = new FragmentRouter(this, depth + 1),
        };
        foreach (var parser in diagramParsers)
        {
            if (IsTripped(parser.Id) || !SafeCanAnalyze(() => parser.CanParse(lang), parser.Id)) continue;
            var result = await RunIsolatedAsync(parser.Id, FileAnalyzerTimeout,
                _ => Task.FromResult(parser.Parse(nested, content, firstLine)), cancellationToken);
            return result.Analysis ?? Failed(parser.Id, result.Error, firstLine);
        }
        foreach (var analyzer in fragmentAnalyzers)
        {
            if (IsTripped(analyzer.Id) || !SafeCanAnalyze(() => analyzer.CanAnalyzeFragment(lang), analyzer.Id)) continue;
            var result = await RunIsolatedAsync(analyzer.Id, FileAnalyzerTimeout,
                ct => analyzer.AnalyzeFragmentAsync(nested, lang, content, firstLine, ct), cancellationToken);
            return result.Analysis ?? Failed(analyzer.Id, result.Error, firstLine);
        }
        return null;
    }

    private static DocumentAnalysis Failed(string id, string? error, int line)
    {
        var analysis = new DocumentAnalysis();
        analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Error, error ?? "Fragment analysis failed.", line, id));
        return analysis;
    }

    private async Task<(T? Analysis, string? Error)> RunIsolatedAsync<T>(string analyzerId, TimeSpan timeout,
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
                return (null, $"Analyzer '{analyzerId}' timed out after {timeout.TotalSeconds:0} s.");
            }
            var value = await task.ConfigureAwait(false);
            State.ConsecutiveFailures[analyzerId] = 0;
            return (value, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            RecordFailure(analyzerId);
            logger.LogWarning(ex, "Analyzer {Analyzer} failed", analyzerId);
            return (null, $"Analyzer '{analyzerId}' failed: {ex.GetType().Name}: {ex.Message}");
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

    private string OriginOf(object analyzer) => origins?.GetOrigin(analyzer.GetType()) ?? "built-in";

    private sealed class FragmentRouter(AnalyzerRegistry registry, int depth) : IFragmentAnalyzer
    {
        public Task<DocumentAnalysis?> AnalyzeFragmentAsync(AnalysisContext context, string language, string content, int firstLine, CancellationToken cancellationToken) =>
            registry.AnalyzeFragmentAsync(context, language, content, firstLine, depth, cancellationToken);
    }
}

/// <summary>Reports where a plugin type came from (built-in or an approved plugin package).</summary>
public interface IPluginOriginProvider
{
    string? GetOrigin(Type pluginType);
}
