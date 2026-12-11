// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Modules.Indexing.Pipeline.LargeFiles;

/// <summary>
/// The chunks of a streamed file between its parse worker and the writer, in a temporary file (deleted when disposed, and by the operating
/// system when the process ends): the worker's memory stays bounded and the writer stores them batch by batch in file order.
/// </summary>
internal sealed class ChunkSpool : IDisposable
{
    private readonly FileStream file;
    private readonly BinaryWriter writer;
    private bool reading;

    public ChunkSpool(string directory)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".chunks");
        file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1 << 16, FileOptions.DeleteOnClose | FileOptions.SequentialScan);
        writer = new BinaryWriter(file, Encoding.UTF8, leaveOpen: true);
    }

    public int Count { get; private set; }
    public long Bytes => file.Length;

    public void Add(ExtractedChunk chunk)
    {
        if (reading) throw new InvalidOperationException("The spool is being read.");
        writer.Write(chunk.StartLine);
        writer.Write(chunk.EndLine);
        writer.Write(chunk.HeadingPath is not null);
        if (chunk.HeadingPath is not null) writer.Write(chunk.HeadingPath);
        writer.Write(chunk.Text);
        Count++;
    }

    /// <summary>Drops every chunk (the file is read again, e.g. with another encoding).</summary>
    public void Reset()
    {
        writer.Flush();
        file.SetLength(0);
        Count = 0;
    }

    /// <summary>The chunks in order, in batches of at most <paramref name="batchSize"/> (read once).</summary>
    public IEnumerable<IReadOnlyList<ExtractedChunk>> Read(int batchSize)
    {
        writer.Flush();
        reading = true;
        file.Position = 0;
        using var reader = new BinaryReader(file, Encoding.UTF8, leaveOpen: true);
        var batch = new List<ExtractedChunk>(batchSize);
        for (var i = 0; i < Count; i++)
        {
            var start = reader.ReadInt32();
            var end = reader.ReadInt32();
            var heading = reader.ReadBoolean() ? reader.ReadString() : null;
            batch.Add(new ExtractedChunk(start, end, reader.ReadString(), heading));
            if (batch.Count == batchSize)
            {
                yield return batch;
                batch = new List<ExtractedChunk>(batchSize);
            }
        }
        if (batch.Count > 0) yield return batch;
    }

    public void Dispose()
    {
        writer.Dispose();
        file.Dispose();
    }
}
