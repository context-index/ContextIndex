// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using ContextIndex.Core.ClientAgents;

namespace ContextIndex.Modules.ClientSync;

/// <summary>Source-generated JSON of the store's own files.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ClientUploadState))]
internal sealed partial class ClientSyncStoreJson : JsonSerializerContext;

/// <summary>
/// Manifests and changes as NDJSON (one JSON object per line, the short names of <see cref="ClientManifestEntry"/> and
/// <see cref="ClientChangeEntry"/>). Reading is capped: a body that decompresses to more than the cap is refused (413), so a small compressed
/// body cannot expand without limit.
/// </summary>
public static class ClientManifestFormat
{
    private static readonly ClientAgentJsonContext Json = ClientAgentJsonContext.Default;

    /// <summary>The entries as NDJSON (UTF-8, '\n' after every line).</summary>
    public static byte[] Serialize(IEnumerable<ClientManifestEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output, new JsonWriterOptions { SkipValidation = true }))
        {
            foreach (var entry in entries)
            {
                JsonSerializer.Serialize(writer, entry, Json.ClientManifestEntry);
                writer.Flush();
                output.WriteByte((byte)'\n');
                writer.Reset(output);
            }
        }
        return output.ToArray();
    }

    /// <summary>Reads manifest lines from <paramref name="body"/> (at most <paramref name="maxBytes"/> bytes).</summary>
    public static List<ClientManifestEntry> ReadManifest(Stream body, long maxBytes) => Read(body, maxBytes, Json.ClientManifestEntry);

    /// <summary>Reads change lines from <paramref name="body"/> (at most <paramref name="maxBytes"/> bytes).</summary>
    public static List<ClientChangeEntry> ReadChanges(Stream body, long maxBytes) => Read(body, maxBytes, Json.ClientChangeEntry);

    private static List<T> Read<T>(Stream body, long maxBytes, JsonTypeInfo<T> type)
    {
        ArgumentNullException.ThrowIfNull(body);
        var list = new List<T>();
        using var reader = new StreamReader(new CappedStream(body, maxBytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 65536, leaveOpen: true);
        var number = 0;
        while (reader.ReadLine() is { } line)
        {
            number++;
            if (string.IsNullOrWhiteSpace(line)) continue;
            T? value;
            try
            {
                value = JsonSerializer.Deserialize(line, type);
            }
            catch (JsonException)
            {
                throw new ClientSyncException(400, "invalid-body", $"{ClientSyncMessages.InvalidBody} (line {number} is not valid JSON)");
            }
            if (value is null) throw new ClientSyncException(400, "invalid-body", $"{ClientSyncMessages.InvalidBody} (line {number} is empty)");
            list.Add(value);
        }
        return list;
    }

    /// <summary>A read-only view of a stream that throws 413 <c>too-large</c> after <see cref="limit"/> bytes (the decompression cap).</summary>
    public sealed class CappedStream(Stream inner, long limit) : Stream
    {
        private long read;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => read; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var n = inner.Read(buffer);
            return Count(n);
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Count(await inner.ReadAsync(buffer, cancellationToken));

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        private int Count(int n)
        {
            read += n;
            if (read > limit) throw new ClientSyncException(413, ClientAgentErrorCodes.TooLarge, ClientSyncMessages.TooLarge);
            return n;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
