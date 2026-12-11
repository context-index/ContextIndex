// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;

namespace ContextIndex.Core.Storage;

/// <summary>What was written per second over the last <see cref="KnowledgeWriteMeter.WindowSeconds"/> complete seconds.</summary>
/// <param name="RowsPerSecond">Rows written (documents, chunks, sections, entities, relations, vectors).</param>
/// <param name="BytesPerSecond">Estimated payload (text characters and 4 bytes per vector dimension; no database overhead, indexes or write-ahead log).</param>
/// <param name="Writing">Something was written within the window.</param>
public readonly record struct KnowledgeWriteRate(double RowsPerSecond, double BytesPerSecond, bool Writing)
{
    public static KnowledgeWriteRate None => default;

    public static KnowledgeWriteRate operator +(KnowledgeWriteRate a, KnowledgeWriteRate b) =>
        new(a.RowsPerSecond + b.RowsPerSecond, a.BytesPerSecond + b.BytesPerSecond, a.Writing || b.Writing);
}

/// <summary>
/// Cheap counters of what indexing writes into the knowledge databases (the live model cards, the system monitor history and the usage
/// statistics' write-speed classes): one call per written document or vector batch adds its rows and estimated bytes to a per-second bucket of
/// its project and of the total, under a short lock. No timer, no allocation per call after the first second of a project; the rate is read
/// from the last complete seconds.
/// </summary>
public sealed class KnowledgeWriteMeter(TimeProvider? time = null)
{
    /// <summary>The rate is averaged over this many complete seconds (the current second is still filling and is left out).</summary>
    public const int WindowSeconds = 5;
    private const int Slots = WindowSeconds + 3;
    /// <summary>Projects without a write for this long are dropped from the per-project buckets (they are recreated by the next write).</summary>
    private static readonly TimeSpan ForgetAfter = TimeSpan.FromMinutes(10);

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly Ring all = new();
    private readonly ConcurrentDictionary<string, Ring> projects = new(StringComparer.Ordinal);
    private long lastSweep;

    /// <summary>Rows and estimated bytes written since the process started (all projects).</summary>
    public long TotalRows => all.TotalRows;

    public long TotalBytes => all.TotalBytes;

    /// <summary>Adds one write of <paramref name="projectId"/> (null: a write that is not attributable to one project).</summary>
    public void Record(string? projectId, long rows, long bytes)
    {
        if (rows <= 0 && bytes <= 0) return;
        var second = clock.GetUtcNow().ToUnixTimeSeconds();
        all.Add(second, Math.Max(0, rows), Math.Max(0, bytes));
        if (projectId is { Length: > 0 }) projects.GetOrAdd(projectId, _ => new Ring()).Add(second, Math.Max(0, rows), Math.Max(0, bytes));
        if (second - Interlocked.Read(ref lastSweep) > 60) Sweep(second);
    }

    /// <summary>Adds a document write (the document row, its chunks, sections and facts; content and chunk texts as payload).</summary>
    public void RecordDocument(DocumentWrite document)
    {
        long bytes = document.Content.Length + document.Title.Length + document.Path.Length;
        foreach (var chunk in document.Chunks) bytes += chunk.Text.Length + chunk.SearchText.Length + (chunk.HeadingPath?.Length ?? 0) + 64;
        bytes += 64L * (document.Sections.Count + document.Entities.Count + document.Relations.Count);
        Record(document.ProjectId, 1L + document.Chunks.Count + document.Sections.Count + document.Entities.Count + document.Relations.Count, bytes);
    }

    /// <summary>Adds stored vectors (one row each; 4 bytes per dimension plus the text hash).</summary>
    public void RecordVectors(string projectId, int count, int dimensions) =>
        Record(projectId, count, (long)count * (Math.Max(0, dimensions) * 4L + 64));

    /// <summary>The rate of all projects.</summary>
    public KnowledgeWriteRate Rate() => all.Rate(clock.GetUtcNow().ToUnixTimeSeconds());

    /// <summary>The rate of one project (none when it wrote nothing recently).</summary>
    public KnowledgeWriteRate Rate(string projectId) =>
        projects.TryGetValue(projectId, out var ring) ? ring.Rate(clock.GetUtcNow().ToUnixTimeSeconds()) : KnowledgeWriteRate.None;

    /// <summary>The summed rate of <paramref name="projectIds"/>.</summary>
    public KnowledgeWriteRate Rate(IEnumerable<string> projectIds)
    {
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var total = KnowledgeWriteRate.None;
        foreach (var id in projectIds.Distinct(StringComparer.Ordinal))
            if (projects.TryGetValue(id, out var ring)) total += ring.Rate(now);
        return total;
    }

    private void Sweep(long second)
    {
        Interlocked.Exchange(ref lastSweep, second);
        foreach (var (id, ring) in projects)
            if (second - ring.LastSecond > ForgetAfter.TotalSeconds) projects.TryRemove(id, out _);
    }

    /// <summary>Per-second buckets in a small ring: slot = second mod <see cref="Slots"/>, stamped with its second.</summary>
    private sealed class Ring
    {
        private readonly Lock gate = new();
        private readonly long[] seconds = new long[Slots];
        private readonly long[] rows = new long[Slots];
        private readonly long[] bytes = new long[Slots];
        private long totalRows, totalBytes, last;

        public long TotalRows { get { lock (gate) return totalRows; } }

        public long TotalBytes { get { lock (gate) return totalBytes; } }

        public long LastSecond { get { lock (gate) return last; } }

        public void Add(long second, long r, long b)
        {
            var slot = (int)(second % Slots);
            lock (gate)
            {
                if (seconds[slot] != second)
                {
                    seconds[slot] = second;
                    rows[slot] = 0;
                    bytes[slot] = 0;
                }
                rows[slot] += r;
                bytes[slot] += b;
                totalRows += r;
                totalBytes += b;
                if (second > last) last = second;
            }
        }

        public KnowledgeWriteRate Rate(long now)
        {
            long r = 0, b = 0;
            lock (gate)
            {
                for (var i = 0; i < Slots; i++)
                {
                    var age = now - seconds[i];
                    if (age is < 1 or > WindowSeconds) continue;
                    r += rows[i];
                    b += bytes[i];
                }
            }
            return new KnowledgeWriteRate(r / (double)WindowSeconds, b / (double)WindowSeconds, r > 0 || b > 0);
        }
    }
}
