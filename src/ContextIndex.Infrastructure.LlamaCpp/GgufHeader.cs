// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;

namespace ContextIndex.Infrastructure.LlamaCpp;

/// <summary>Architecture figures from a GGUF file's metadata (for the video memory estimate of models without catalog data).</summary>
/// <param name="Architecture"><c>general.architecture</c> (llama, qwen3, gemma3, ...).</param>
/// <param name="Layers"><c>{arch}.block_count</c>.</param>
/// <param name="KeyValueHeads"><c>{arch}.attention.head_count_kv</c> (the largest value when it is given per layer).</param>
/// <param name="HeadDimension"><c>{arch}.attention.key_length</c>, else embedding length / heads.</param>
/// <param name="ContextLength"><c>{arch}.context_length</c>.</param>
public sealed record GgufHeader(string? Architecture, int Layers, int KeyValueHeads, int HeadDimension, int ContextLength)
{
    /// <summary>The texts asked for that are control tokens of the model (<c>tokenizer.ggml.token_type</c> 3).</summary>
    public IReadOnlyList<string> ControlTokens { get; init; } = [];

    private const int ControlType = 3;
    private const uint Magic = 0x46554747; // "GGUF"
    private const int MaxEntries = 100_000;

    /// <summary>Reads the metadata (never the tensors); null for files that are not GGUF version 2 or 3 or that are malformed.</summary>
    /// <param name="path">The GGUF file.</param>
    /// <param name="tokens">The texts looked up for <see cref="ControlTokens"/>.</param>
    public static GgufHeader? TryRead(string path, IReadOnlyCollection<string>? tokens = null)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
            return Read(stream, tokens);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or EndOfStreamException or ArgumentException)
        {
            return null;
        }
    }

    public static GgufHeader? Read(Stream stream, IReadOnlyCollection<string>? tokens = null)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        if (reader.ReadUInt32() != Magic) return null;
        var version = reader.ReadUInt32();
        if (version is not (2 or 3)) return null;
        _ = reader.ReadUInt64(); // tensor count
        var entries = reader.ReadUInt64();
        if (entries > MaxEntries) return null;
        string? architecture = null;
        var numbers = new Dictionary<string, long>(StringComparer.Ordinal);
        // The places of the texts asked for in the vocabulary, and the places of its control tokens.
        var places = new Dictionary<ulong, string>();
        var control = new HashSet<ulong>();
        var lengths = (tokens ?? []).Select(t => (ulong)Encoding.UTF8.GetByteCount(t)).ToHashSet();
        for (ulong i = 0; i < entries; i++)
        {
            var key = ReadString(reader, 1 << 16);
            var type = reader.ReadUInt32();
            if (type == 8)
            {
                var text = ReadString(reader, 1 << 20);
                if (key == "general.architecture") architecture = text;
                continue;
            }
            if (type == 9)
            {
                // Arrays: numbers are kept (the largest element: head_count_kv per layer), strings skipped (the vocabulary).
                var elementType = reader.ReadUInt32();
                var count = reader.ReadUInt64();
                long max = long.MinValue;
                for (ulong e = 0; e < count; e++)
                {
                    if (elementType == 8)
                    {
                        var length = reader.ReadUInt64();
                        if (key == "tokenizer.ggml.tokens" && lengths.Contains(length))
                        {
                            var text = Encoding.UTF8.GetString(reader.ReadBytes((int)length));
                            if (tokens!.Contains(text)) places[e] = text;
                        }
                        else Skip(reader, length);
                    }
                    else if (Number(reader, elementType) is { } value)
                    {
                        max = Math.Max(max, value);
                        if (lengths.Count > 0 && value == ControlType && key == "tokenizer.ggml.token_type") control.Add(e);
                    }
                    else return null;
                }
                if (max != long.MinValue) numbers[key] = max;
                continue;
            }
            if (Number(reader, type) is { } number) numbers[key] = number;
            else return null;
        }
        int Get(string name) => architecture is not null && numbers.TryGetValue(architecture + "." + name, out var v) ? (int)Math.Clamp(v, 0, int.MaxValue) : 0;
        var heads = Get("attention.head_count");
        var keyLength = Get("attention.key_length");
        var embedding = Get("embedding_length");
        return new GgufHeader(architecture, Get("block_count"), Get("attention.head_count_kv") is > 0 and var kv ? kv : heads,
            keyLength > 0 ? keyLength : heads > 0 ? embedding / heads : 0, Get("context_length"))
        {
            ControlTokens = places.Where(p => control.Contains(p.Key)).Select(p => p.Value).ToList(),
        };
    }

    /// <summary>Scalar values as long (floats truncated, booleans 0/1); null for unknown types.</summary>
    private static long? Number(BinaryReader reader, uint type) => type switch
    {
        0 => reader.ReadByte(),
        1 => reader.ReadSByte(),
        2 => reader.ReadUInt16(),
        3 => reader.ReadInt16(),
        4 => reader.ReadUInt32(),
        5 => reader.ReadInt32(),
        6 => (long)reader.ReadSingle(),
        7 => reader.ReadByte(),
        10 => (long)Math.Min(reader.ReadUInt64(), long.MaxValue),
        11 => reader.ReadInt64(),
        12 => (long)reader.ReadDouble(),
        _ => null,
    };

    private static string ReadString(BinaryReader reader, int limit)
    {
        var length = reader.ReadUInt64();
        if (length > (ulong)limit) throw new InvalidDataException("GGUF string too long.");
        return Encoding.UTF8.GetString(reader.ReadBytes((int)length));
    }

    private static void Skip(BinaryReader reader, ulong length)
    {
        if (length > 1 << 20) throw new InvalidDataException("GGUF string too long.");
        reader.BaseStream.Seek((long)length, SeekOrigin.Current);
    }
}
