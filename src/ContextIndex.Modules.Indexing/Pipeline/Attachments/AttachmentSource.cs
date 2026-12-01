// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;

namespace ContextIndex.Modules.Indexing.Pipeline.Attachments;

/// <summary>
/// The bytes of an attachment during its analysis: the connector's stream when it can seek (files on disk, small Git blobs), otherwise a copy in
/// a temporary file that is deleted when the analysis ends (large Git blobs stream from <c>git cat-file</c>). It is read once for its SHA-256
/// (the document's content hash: unchanged files are not analyzed again), then analyzers read it through independent read-only views.
/// Memory stays bounded whatever the file's size.
/// </summary>
internal sealed class AttachmentSource : IAsyncDisposable
{
    private readonly Stream shared;
    private readonly Lock gate = new();

    private AttachmentSource(Stream shared, string sha256)
    {
        this.shared = shared;
        Sha256 = sha256;
    }

    /// <summary>SHA-256 of the bytes (lowercase hex).</summary>
    public string Sha256 { get; }

    public long Length => shared.Length;

    public static async Task<AttachmentSource> OpenAsync(Func<CancellationToken, Task<Stream>> open, string spoolDirectory, CancellationToken cancellationToken)
    {
        var stream = await open(cancellationToken);
        try
        {
            if (!stream.CanSeek)
            {
                Directory.CreateDirectory(spoolDirectory);
                var path = Path.Combine(spoolDirectory, "attachment-" + Guid.NewGuid().ToString("N") + ".tmp");
                var copy = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1 << 16, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
                try
                {
                    await stream.CopyToAsync(copy, 1 << 16, cancellationToken);
                }
                catch
                {
                    await copy.DisposeAsync();
                    throw;
                }
                await stream.DisposeAsync();
                stream = copy;
            }
            stream.Position = 0;
            var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
            stream.Position = 0;
            return new AttachmentSource(stream, hash);
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
    }

    /// <summary>A new read-only view positioned at the start (the analyzer disposes it; the bytes stay open until this source is disposed).</summary>
    public Task<Stream> OpenViewAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<Stream>(new View(this));
    }

    public ValueTask DisposeAsync()
    {
        lock (gate) return shared.DisposeAsync();
    }

    /// <summary>A view with its own position over the shared stream (reads are serialized; views never close the shared stream).</summary>
    private sealed class View(AttachmentSource owner) : Stream
    {
        private long position;

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => owner.shared.Length;

        public override long Position
        {
            get => position;
            set => position = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            lock (owner.gate)
            {
                owner.shared.Position = position;
                var read = owner.shared.Read(buffer);
                position += read;
                return read;
            }
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            Position = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => position + offset,
                _ => Length + offset,
            };
            return position;
        }

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
