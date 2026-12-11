// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>A plugin-style analyzer that throws for files named <c>boom-*.md</c>.</summary>
public sealed class ThrowingAnalyzer : IContentAnalyzer
{
    private int calls;
    public string Id => "test-throw";
    public string DisplayName => "Throwing test analyzer";
    public string Version => "1";
    public int Priority => -100;
    public int Calls => Volatile.Read(ref calls);
    public bool CanAnalyze(SourceFileDescriptor file) => file.FileName.StartsWith("boom-", StringComparison.Ordinal);

    public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref calls);
        throw new InvalidOperationException("Plugin bug for " + file.RelativePath);
    }
}

/// <summary>An analyzer whose applicability check itself throws for files named <c>bad-check-*.md</c>.</summary>
public sealed class BrokenApplicabilityAnalyzer : IContentAnalyzer
{
    public string Id => "test-bad-check";
    public string DisplayName => "Broken applicability check";
    public string Version => "1";
    public int Priority => -100;
    public bool CanAnalyze(SourceFileDescriptor file) =>
        file.FileName.StartsWith("bad-check-", StringComparison.Ordinal) ? throw new NotSupportedException("broken check") : false;
    public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken) =>
        Task.FromResult(new DocumentAnalysis());
}

/// <summary>
/// An analyzer that hangs (asynchronously, honouring the cancellation token) for files named <c>hang-*.md</c>.
/// <see cref="Started"/> completes when the first such file is being analyzed.
/// </summary>
public sealed class HangingAnalyzer : IContentAnalyzer
{
    private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public string Id => "test-hang";
    public string DisplayName => "Hanging test analyzer";
    public string Version => "1";
    public int Priority => -100;
    public Task Started => started.Task;
    public bool CanAnalyze(SourceFileDescriptor file) => file.FileName.StartsWith("hang-", StringComparison.Ordinal);

    public async Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
    {
        started.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        return new DocumentAnalysis();
    }
}
