// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Resources;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>
/// The <c>search-reranker</c> extension point in the search path. A search over several projects is reranked only when every project uses the
/// same reranker. The reranker runs on a thread-pool task within the time limit (its cancellation token is cancelled when the limit is over and
/// its answer is not awaited any longer); a timeout, an exception or an invalid answer is a fallback to the fused order, reported once an hour
/// per reranker and reason (<see cref="IExtensionPointResolver.ReportFallback"/>: log, usage count and the audit entry
/// <c>extension-point.fell-back</c>).
/// </summary>
public sealed class SearchRerankDispatcher(IExtensionPointResolver resolver) : ISearchRerankDispatcher
{
    public SearchRerankResolution? Resolve(IReadOnlyList<string> projectIds)
    {
        if (projectIds.Count == 0) return null;
        var first = resolver.Resolve<ISearchReranker>(PluginExtensionPoints.SearchReranker, projectIds[0]);
        for (var i = 1; i < projectIds.Count; i++)
        {
            var other = resolver.Resolve<ISearchReranker>(PluginExtensionPoints.SearchReranker, projectIds[i]);
            if (!string.Equals(other?.Key, first?.Key, StringComparison.Ordinal)) return SearchRerankResolution.MixedSelection;
        }
        return first is null ? null : new SearchRerankResolution(first, false);
    }

    public async Task<SearchRerankOutcome> RerankAsync(ActiveExtension<ISearchReranker> reranker, SearchRerankRequest request, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        string reason, detail;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(request.TimeLimit);
            var result = await Task.Run(() => reranker.Extension.RerankAsync(request, Resources.Instance, timeout.Token), timeout.Token).WaitAsync(timeout.Token);
            // The usage counts of the outcome are the search service's (SearchRerankUsage).
            if (Validate(request.Candidates, result) is { } order)
                return new SearchRerankOutcome(order.Order, order.Scores, null, stopwatch.ElapsedMilliseconds);
            (reason, detail) = (SearchRerankReasons.InvalidOutput, "The reranker answered with an invalid order.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (PluginWorkRefusedException)
        {
            (reason, detail) = (SearchRerankReasons.Refused, "The reranker refused the work (no usable licence).");
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
        {
            (reason, detail) = (SearchRerankReasons.Timeout, "The reranker did not answer in time.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            (reason, detail) = (SearchRerankReasons.Failed, "The reranker failed: " + ex.GetType().Name);
        }
        resolver.ReportFallback(PluginExtensionPoints.SearchReranker, reranker.Key, detail);
        return new SearchRerankOutcome(null, Empty, reason, stopwatch.ElapsedMilliseconds);
    }

    private static readonly IReadOnlyDictionary<string, double> Empty = new Dictionary<string, double>(0);

    /// <summary>
    /// The full order of an answer (the reranker's ids, then the candidates it left out in the fused order) and its scores, or null when the
    /// answer is invalid: empty, an unknown or repeated id, a score that is not finite.
    /// </summary>
    internal static (IReadOnlyList<string> Order, IReadOnlyDictionary<string, double> Scores)? Validate(IReadOnlyList<SearchRerankCandidate> candidates,
        SearchRerankResult? result)
    {
        if (result?.Order is not { Count: > 0 } answer || answer.Count > candidates.Count) return null;
        var known = new HashSet<string>(candidates.Count, StringComparer.Ordinal);
        foreach (var candidate in candidates) known.Add(candidate.Id);
        var seen = new HashSet<string>(answer.Count, StringComparer.Ordinal);
        var order = new List<string>(candidates.Count);
        var scores = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var item in answer)
        {
            if (item?.Id is not { } id || !known.Contains(id) || !seen.Add(id)) return null;
            if (item.Score is { } score)
            {
                if (!double.IsFinite(score)) return null;
                scores[id] = score;
            }
            order.Add(id);
        }
        foreach (var candidate in candidates)
            if (!seen.Contains(candidate.Id)) order.Add(candidate.Id);
        return (order, scores);
    }

    /// <summary>The resource limits of the feature <see cref="ResourceFeature.Reranking"/> (process-wide, like the GPU limit's controller).</summary>
    internal sealed class Resources : ISearchRerankResources
    {
        public static Resources Instance { get; } = new();

        public int CpuLimitPercent => ResourceLimits.CpuPercent(ResourceFeature.Reranking);

        public int CpuThreads(int wanted) => ResourceLimits.CpuThreads(ResourceFeature.Reranking, Math.Max(1, wanted));

        public async ValueTask<IDisposable> EnterGpuAsync(SearchRerankDevice device, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(device);
            var gpu = new GpuDeviceRef(device.Luid, device.PciAddress, device.Uuid, device.Name);
            await GpuBudget.Shared.WaitAsync(gpu, ResourceLimits.GpuPercent(ResourceFeature.Reranking, gpu), ResourceFeature.Reranking, cancellationToken);
            return new GpuScope(GpuBudget.Shared.Busy(gpu, ResourceFeature.Reranking));
        }

        public bool BackgroundPriority => ResourceLimits.BackgroundPriority;

        public IDisposable EnterBackgroundPriority() => new PriorityScope(Core.Resources.BackgroundPriority.Enter());

        private sealed class GpuScope(GpuBudget.BusyScope busy) : IDisposable
        {
            private int disposed;
            public void Dispose()
            {
                if (Interlocked.Exchange(ref disposed, 1) == 0) busy.Dispose();
            }
        }

        private sealed class PriorityScope(Core.Resources.BackgroundPriority.Scope scope) : IDisposable
        {
            private int disposed;
            public void Dispose()
            {
                if (Interlocked.Exchange(ref disposed, 1) == 0) scope.Dispose();
            }
        }
    }
}
