// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Storage;
using ContextIndex.UnitTests.Plugins;

namespace ContextIndex.UnitTests.Indexing;

/// <summary>
/// The write meter of the knowledge databases: rows and estimated bytes per second over the last complete seconds (the current second is left
/// out), per project and in total; documents count their chunks, sections and facts, vectors their dimensions; nothing written is no rate.
/// </summary>
public sealed class KnowledgeWriteMeterTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 24, 9, 0, 0, TimeSpan.Zero);

    private static DocumentWrite Document(string project, int chunks, int contentLength = 1000) => new()
    {
        ProjectId = project, SourceId = Guid.Empty, SourceName = "docs", Path = "a.md", DocumentKey = "a", Title = "A", Kind = "markdown",
        Content = new string('x', contentLength), ContentHash = "h", AnalyzerFingerprint = "f",
        Chunks = Enumerable.Range(0, chunks).Select(i => new ChunkWrite(i, 1, 2, new string('t', 100), new string('s', 100), "hash" + i, null, 25)).ToList(),
    };

    [Fact]
    public void Writes_are_averaged_over_the_last_complete_seconds_per_project_and_in_total()
    {
        var clock = new ManualTimeProvider(Start);
        var meter = new KnowledgeWriteMeter(clock);
        Assert.False(meter.Rate().Writing);

        // Second 0: a document with 4 chunks (5 rows) in alpha, 100 vectors of 384 dimensions in beta.
        meter.RecordDocument(Document("alpha", 4));
        meter.RecordVectors("beta", 100, 384);
        // Still the current second: not part of the rate yet.
        Assert.False(meter.Rate().Writing);

        clock.Now = Start.AddSeconds(1);
        var all = meter.Rate();
        Assert.True(all.Writing);
        Assert.Equal(105 / (double)KnowledgeWriteMeter.WindowSeconds, all.RowsPerSecond, 6);
        var alpha = meter.Rate("alpha");
        Assert.Equal(5 / (double)KnowledgeWriteMeter.WindowSeconds, alpha.RowsPerSecond, 6);
        // Content + title + path + per chunk (text + search text + 64).
        Assert.Equal((1000 + 1 + 4 + 4 * (100 + 100 + 64)) / (double)KnowledgeWriteMeter.WindowSeconds, alpha.BytesPerSecond, 6);
        Assert.Equal(100 * (384 * 4 + 64) / (double)KnowledgeWriteMeter.WindowSeconds, meter.Rate("beta").BytesPerSecond, 6);
        Assert.Equal(all, meter.Rate(["alpha", "beta", "alpha"]));
        Assert.False(meter.Rate("gamma").Writing);
        Assert.Equal(105, meter.TotalRows);

        // After the window the old second no longer counts; the totals stay.
        clock.Now = Start.AddSeconds(KnowledgeWriteMeter.WindowSeconds + 1);
        Assert.False(meter.Rate().Writing);
        Assert.Equal(0, meter.Rate().RowsPerSecond);
        Assert.Equal(105, meter.TotalRows);
    }

    [Fact]
    public void A_slot_reused_after_the_ring_wrapped_starts_from_zero()
    {
        var clock = new ManualTimeProvider(Start);
        var meter = new KnowledgeWriteMeter(clock);
        meter.Record("alpha", 1000, 0);
        // Many seconds later the same ring slot is used again: the old count is gone.
        clock.Now = Start.AddSeconds(80);
        meter.Record("alpha", 10, 0);
        clock.Now = Start.AddSeconds(81);
        Assert.Equal(10 / (double)KnowledgeWriteMeter.WindowSeconds, meter.Rate("alpha").RowsPerSecond, 6);
        Assert.Equal(1010, meter.TotalRows);
    }

    [Fact]
    public void Empty_writes_and_writes_without_a_project_are_handled()
    {
        var clock = new ManualTimeProvider(Start);
        var meter = new KnowledgeWriteMeter(clock);
        meter.Record("alpha", 0, 0);
        meter.Record(null, 7, 70);
        clock.Now = Start.AddSeconds(2);
        Assert.False(meter.Rate("alpha").Writing);
        Assert.True(meter.Rate().Writing);
        Assert.Equal(7 / (double)KnowledgeWriteMeter.WindowSeconds, meter.Rate().RowsPerSecond, 6);
    }
}
