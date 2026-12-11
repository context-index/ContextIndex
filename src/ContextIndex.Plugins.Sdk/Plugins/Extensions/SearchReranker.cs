// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Plugins;

public static partial class PluginExtensionPoints
{
    /// <summary>
    /// Re-orders the leading search results after reciprocal-rank fusion (<see cref="ISearchReranker"/>; plugin API 1.6,
    /// <see cref="PluginApiRevisions.SearchReranker"/>), for example with a cross-encoder model.
    /// </summary>
    public const string SearchReranker = "search-reranker";
}

/// <summary>
/// A search reranker (extension point <c>search-reranker</c>, plugin API 1.6, selectable per installation and per project). After the
/// keyword and semantic results are fused by rank (and grouped, the test-file prior applied, duplicates collapsed), the host hands the
/// leading candidates - at most the configured top-k - with their text to the reranker, within the configured time limit; the reranker
/// answers with their new order and optionally its own scores. The results after the top-k keep the fused order.
/// </summary>
/// <remarks>
/// <para>
/// The host falls back to the fused order silently - the search never fails because of a reranker - when the reranker does not answer
/// within the time limit, throws (also <see cref="PluginWorkRefusedException"/>: no usable licence) or answers with something invalid (an id
/// that is not a candidate, an id twice, a score that is not a finite number, an empty order). Each fallback is logged, counted and audited
/// (<c>extension-point.fell-back</c>, at most once an hour per reranker and reason). The response of the search reports what happened
/// (<c>reranking.status</c>: applied, fallback or skipped).
/// </para>
/// <para>
/// A reranker is a consumer of the resource limits (Administration → Settings → Resource limits, feature <c>reranking</c>): work on the CPU
/// uses at most <see cref="ISearchRerankResources.CpuThreads"/> threads, every call on a GPU waits for the GPU limit and is recorded as busy
/// time with <see cref="ISearchRerankResources.EnterGpuAsync"/>, and synchronous CPU work runs at background priority with
/// <see cref="ISearchRerankResources.EnterBackgroundPriority"/> while the administrator keeps that setting on.
/// </para>
/// <para>Calls can run concurrently (one per search); keep the reranker thread-safe. Texts are plain text.</para>
/// </remarks>
public interface ISearchReranker : IPluginExtension
{
    /// <summary>The new order of the candidates (best first), optionally with the reranker's scores.</summary>
    Task<SearchRerankResult> RerankAsync(SearchRerankRequest request, ISearchRerankResources resources, CancellationToken cancellationToken);
}

/// <summary>The limits and defaults of the <c>search-reranker</c> extension point (settings <c>SearchRerankTopK</c> and <c>SearchRerankTimeoutMs</c>).</summary>
public static class SearchRerankLimits
{
    /// <summary>The newest contract version of the extension point.</summary>
    public const int ContractVersion = 1;
    public const int MinTopK = 2;
    public const int MaxTopK = 200;
    public const int DefaultTopK = 50;
    public const int MinTimeoutMs = 50;
    public const int MaxTimeoutMs = 30_000;
    public const int DefaultTimeoutMs = 1500;
    /// <summary>Characters of a candidate's text at most (longer passages are cut).</summary>
    public const int MaxCandidateTextCharacters = 4000;
}

/// <summary>What a reranker receives.</summary>
/// <param name="Query">The query as the user typed it (trimmed, 1-1000 characters).</param>
/// <param name="Mode">The search mode used: hybrid, keyword or semantic.</param>
/// <param name="ProjectIds">The projects of the search (every candidate is from one of them).</param>
/// <param name="Candidates">The leading results in the fused order (best first), at most the configured top-k.</param>
/// <param name="TimeLimit">The time limit of the call; the host cancels <c>cancellationToken</c> when it is over and uses the fused order.</param>
public sealed record SearchRerankRequest(string Query, string Mode, IReadOnlyList<string> ProjectIds, IReadOnlyList<SearchRerankCandidate> Candidates,
    TimeSpan TimeLimit);

/// <summary>A search result the reranker orders: its passage, where it comes from and how the fusion ranked it.</summary>
public sealed record SearchRerankCandidate
{
    /// <summary>The candidate's id in this request (answer with it in <see cref="SearchRerankedCandidate.Id"/>).</summary>
    public required string Id { get; init; }
    public long ChunkId { get; init; }
    public long DocumentId { get; init; }
    public required string ProjectId { get; init; }
    /// <summary>The source folder's name.</summary>
    public required string Source { get; init; }
    /// <summary>The document's path within its source folder ('/' separated).</summary>
    public required string Path { get; init; }
    public required string Title { get; init; }
    /// <summary>The document kind (markdown, csharp, sql, ...).</summary>
    public required string Kind { get; init; }
    /// <summary>The headings above the passage ("Guide > Shipping"), or null.</summary>
    public string? HeadingPath { get; init; }
    public int StartLine { get; init; }
    public int EndLine { get; init; }
    /// <summary>The passage's text (plain text, at most <see cref="SearchRerankLimits.MaxCandidateTextCharacters"/> characters).</summary>
    public required string Text { get; init; }
    /// <summary>The fused score (reciprocal-rank fusion and the priors; higher is better; comparable within one request only).</summary>
    public double FusedScore { get; init; }
    /// <summary>The position in the fused order (1 = best).</summary>
    public int FusedRank { get; init; }
    public bool MatchedByKeyword { get; init; }
    public bool MatchedBySemantic { get; init; }
}

/// <summary>
/// A reranker's answer: the candidates in their new order (best first). Candidates it leaves out follow in their fused order; every id must
/// be a candidate's and appear once.
/// </summary>
public sealed record SearchRerankResult(IReadOnlyList<SearchRerankedCandidate> Order);

/// <summary>A candidate in the reranker's order.</summary>
/// <param name="Id">The candidate's <see cref="SearchRerankCandidate.Id"/>.</param>
/// <param name="Score">The reranker's score (a finite number, higher is better), or null; reported as <c>rerankScore</c> of the result.</param>
public sealed record SearchRerankedCandidate(string Id, double? Score = null);

/// <summary>A GPU (or NPU) the reranker runs on, by the identities its runtime knows (the resource monitor matches any of them).</summary>
/// <param name="Luid">The Windows adapter LUID (DirectML, Vulkan), hexadecimal.</param>
/// <param name="PciAddress">The PCI address (0000:01:00.0).</param>
/// <param name="Uuid">The Vulkan or NVML UUID.</param>
/// <param name="Name">The device name as the operating system reports it.</param>
public sealed record SearchRerankDevice(string? Luid = null, string? PciAddress = null, string? Uuid = null, string? Name = null);

/// <summary>
/// The resource limits a reranker respects (feature <c>reranking</c> of the resource limits: the administrator's CPU and GPU limits, default
/// 80 %, and the background priority).
/// </summary>
public interface ISearchRerankResources
{
    /// <summary>The CPU limit of reranking in percent of the logical processors (10-100).</summary>
    int CpuLimitPercent { get; }

    /// <summary>At most <paramref name="wanted"/> threads for CPU work, capped by the CPU limit (at least one).</summary>
    int CpuThreads(int wanted);

    /// <summary>
    /// Waits until the GPU limit lets the next call run on <paramref name="device"/> and returns a scope that records the call as busy
    /// time of the device: dispose it right after the call (<c>using var gpu = await resources.EnterGpuAsync(device, ct);</c>).
    /// </summary>
    ValueTask<IDisposable> EnterGpuAsync(SearchRerankDevice device, CancellationToken cancellationToken);

    /// <summary>Whether background work runs below normal priority (setting <c>BackgroundPriority</c>, default on).</summary>
    bool BackgroundPriority { get; }

    /// <summary>
    /// Lowers the current thread's priority while <see cref="BackgroundPriority"/> is on, until the scope is disposed. Only for synchronous
    /// sections (no <c>await</c> inside, disposed on the same thread), for example the scoring loop of a CPU model; no-op where the operating
    /// system does not allow it.
    /// </summary>
    IDisposable EnterBackgroundPriority();
}
