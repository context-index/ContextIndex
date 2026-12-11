// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>A graph input or output: its name, element type (ONNX <c>TensorProto.DataType</c>) and dimensions (null: symbolic or unknown).</summary>
public sealed record OnnxValueInfo(string Name, int ElementType, IReadOnlyList<long?> Dimensions);

/// <summary>What an ONNX model file declares without loading it: IR version, operator sets, graph inputs and outputs, external data files.</summary>
public sealed record OnnxModelInfo
{
    public long IrVersion { get; init; }
    /// <summary>Operator set version per domain ("" is the default ONNX domain).</summary>
    public IReadOnlyDictionary<string, long> Opsets { get; init; } = new Dictionary<string, long>();
    /// <summary>Graph inputs (null: not determined, e.g. only part of a large file was read).</summary>
    public IReadOnlyList<OnnxValueInfo>? Inputs { get; init; }
    public IReadOnlyList<OnnxValueInfo>? Outputs { get; init; }
    /// <summary>Files the initializers reference (<c>external_data location</c>); null when the initializers were not read.</summary>
    public IReadOnlyList<string>? ExternalDataFiles { get; init; }
    /// <summary>Names of the initializers (only when the whole file was read): older exports (IR version &lt; 4) also list them as inputs.</summary>
    public IReadOnlySet<string>? InitializerNames { get; init; }
    /// <summary>The whole file was parsed (inputs, outputs, initializers and operator sets are exact).</summary>
    public bool Complete { get; init; }

    public long? DefaultOpset => Opsets.TryGetValue("", out var v) ? v : Opsets.TryGetValue("ai.onnx", out var w) ? w : null;

    /// <summary>The inputs a session asks for: graph inputs without initializers (older exports list weights as inputs too).</summary>
    public IReadOnlyList<OnnxValueInfo>? RequiredInputs =>
        Inputs is null ? null : InitializerNames is { Count: > 0 } names ? Inputs.Where(i => !names.Contains(i.Name)).ToList() : Inputs;
}

/// <summary>
/// Reads the declarations of an ONNX model (protocol buffers <c>ModelProto</c>) without ONNX Runtime and without the weights: either the whole
/// file (small graphs whose weights live in external data files), or only its first and last bytes (large single-file models, read with two
/// HTTP range requests before a download). Untrusted input: lengths are bounded and every read is checked; anything malformed yields null.
/// </summary>
/// <remarks>
/// Serializers write the fields in field-number order: the graph (field 7) follows a few small header fields, the operator sets (field 8)
/// follow the graph at the end of the file, and inside the graph the inputs (11), outputs (12) and value infos (13) follow the nodes (1) and
/// the initializers (5, the weights). From the head the position and length of the graph are known, so the operator sets are read exactly
/// from the tail. The inputs and outputs are the earliest sequence of graph fields 11-15 in the tail that parses completely and ends exactly
/// at the end of the graph, starting with an input: the true start; later starts are its suffixes, and a false start inside the weights
/// would have to form a valid chain of value infos ending exactly at the graph's end.
/// </remarks>
public static class OnnxModelInspector
{
    /// <summary>Bytes of the head that suffice to find the graph (the header fields before it are a few short strings).</summary>
    public const int HeadBytes = 64 * 1024;
    /// <summary>Bytes of the tail searched for the inputs and outputs.</summary>
    public const int TailBytes = 1024 * 1024;
    private const int MaxNameLength = 1024;
    private const int MaxValueInfos = 4096;

    /// <summary>Parses a complete model file. Null when it is not a well-formed ONNX model.</summary>
    public static OnnxModelInfo? Inspect(ReadOnlySpan<byte> file)
    {
        try
        {
            var reader = new Reader(file);
            long ir = 0;
            var opsets = new Dictionary<string, long>(StringComparer.Ordinal);
            GraphParts? graph = null;
            while (!reader.End)
            {
                var (field, wire) = reader.Tag();
                if (field == 1 && wire == 0) ir = (long)reader.Varint();
                else if (field == 7 && wire == 2) graph = ParseGraph(reader.Bytes());
                else if (field == 8 && wire == 2) AddOpset(reader.Bytes(), opsets);
                else reader.Skip(wire);
            }
            if (graph is null || ir <= 0) return null;
            return new OnnxModelInfo
            {
                IrVersion = ir, Opsets = opsets, Inputs = graph.Inputs, Outputs = graph.Outputs, ExternalDataFiles = graph.ExternalFiles,
                InitializerNames = graph.Initializers, Complete = true,
            };
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Position of the graph in the file from its first bytes: (IR version, offset of the graph's content, its length). Null when not found.</summary>
    public static (long IrVersion, long GraphStart, long GraphLength)? LocateGraph(ReadOnlySpan<byte> head)
    {
        try
        {
            var reader = new Reader(head);
            long ir = 0;
            while (!reader.End)
            {
                var (field, wire) = reader.Tag();
                if (field == 1 && wire == 0)
                {
                    ir = (long)reader.Varint();
                    continue;
                }
                if (field == 7 && wire == 2)
                {
                    var length = (long)reader.Varint();
                    return ir > 0 && length > 0 ? (ir, reader.Position, length) : null;
                }
                // Header fields before the graph: producer, domain, version, doc string (all short except a doc string).
                if (field is 2 or 3 or 4 or 5 or 6 or 8 or 14) reader.Skip(wire);
                else return null;
            }
            return null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Inputs, outputs and operator sets from the end of a large model file. <paramref name="tail"/> holds the file's bytes from
    /// <paramref name="tailOffset"/> to its end; the graph's position comes from <see cref="LocateGraph"/>. Null when the tail does not
    /// contain the end of the graph or does not parse.
    /// </summary>
    public static OnnxModelInfo? InspectTail(long irVersion, long graphStart, long graphLength, ReadOnlySpan<byte> tail, long tailOffset)
    {
        var graphEnd = graphStart + graphLength;
        var end = (int)(graphEnd - tailOffset);
        if (end < 0 || end > tail.Length) return null;
        var opsets = new Dictionary<string, long>(StringComparer.Ordinal);
        try
        {
            var after = new Reader(tail[end..]);
            while (!after.End)
            {
                var (field, wire) = after.Tag();
                if (field == 8 && wire == 2) AddOpset(after.Bytes(), opsets);
                else after.Skip(wire);
            }
        }
        catch (FormatException)
        {
            return null;
        }
        // The graph may start inside the tail (a small file read as a tail): never search before it.
        var first = (int)Math.Max(0, graphStart - tailOffset);
        (List<OnnxValueInfo> Inputs, List<OnnxValueInfo> Outputs)? best = null;
        for (var p = end - 1; p >= first; p--)
        {
            if (tail[p] != 0x5A) continue; // field 11 (input), length-delimited
            if (TryParseIoChain(tail[p..end]) is { } chain) best = chain;
        }
        if (best is not { } found) return null;
        return new OnnxModelInfo { IrVersion = irVersion, Opsets = opsets, Inputs = found.Inputs, Outputs = found.Outputs, Complete = false };
    }

    /// <summary>A sequence of graph fields 11-15 (and doc strings) that parses completely, with at least one input and one output.</summary>
    private static (List<OnnxValueInfo>, List<OnnxValueInfo>)? TryParseIoChain(ReadOnlySpan<byte> span)
    {
        try
        {
            var reader = new Reader(span);
            var inputs = new List<OnnxValueInfo>();
            var outputs = new List<OnnxValueInfo>();
            var count = 0;
            while (!reader.End)
            {
                var (field, wire) = reader.Tag();
                if (wire != 2 || field is not (10 or 11 or 12 or 13 or 14 or 15 or 16)) return null;
                var bytes = reader.Bytes();
                if (++count > MaxValueInfos) return null;
                if (field is 11 or 12)
                {
                    var info = ParseValueInfo(bytes);
                    if (info is null) return null;
                    (field == 11 ? inputs : outputs).Add(info);
                }
            }
            return inputs.Count > 0 && outputs.Count > 0 ? (inputs, outputs) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private sealed record GraphParts(List<OnnxValueInfo> Inputs, List<OnnxValueInfo> Outputs, List<string> ExternalFiles, HashSet<string> Initializers);

    private static GraphParts ParseGraph(ReadOnlySpan<byte> graph)
    {
        var reader = new Reader(graph);
        var inputs = new List<OnnxValueInfo>();
        var outputs = new List<OnnxValueInfo>();
        var external = new List<string>();
        var initializers = new HashSet<string>(StringComparer.Ordinal);
        while (!reader.End)
        {
            var (field, wire) = reader.Tag();
            if (wire == 2 && field is 11 or 12)
            {
                var info = ParseValueInfo(reader.Bytes()) ?? throw new FormatException("Invalid value info.");
                (field == 11 ? inputs : outputs).Add(info);
            }
            else if (wire == 2 && field == 5) ParseInitializer(reader.Bytes(), external, initializers);
            else if (wire == 2 && field == 1) ParseNodeAttributes(reader.Bytes(), external);
            else reader.Skip(wire);
        }
        return new GraphParts(inputs, outputs, external, initializers);
    }

    /// <summary>A <c>TensorProto</c>: its name and, for external data, the referenced file.</summary>
    private static void ParseInitializer(ReadOnlySpan<byte> tensor, List<string> external, HashSet<string> names)
    {
        var reader = new Reader(tensor);
        while (!reader.End)
        {
            var (field, wire) = reader.Tag();
            if (field == 8 && wire == 2) names.Add(Name(reader.Bytes()));
            else if (field == 13 && wire == 2)
            {
                // StringStringEntryProto { key = 1, value = 2 }: "location" names the file (relative to the model).
                var entry = new Reader(reader.Bytes());
                string? key = null, value = null;
                while (!entry.End)
                {
                    var (f, w) = entry.Tag();
                    if (f == 1 && w == 2) key = Name(entry.Bytes());
                    else if (f == 2 && w == 2) value = Name(entry.Bytes());
                    else entry.Skip(w);
                }
                if (key == "location" && value is not null && !external.Contains(value, StringComparer.Ordinal)) external.Add(value);
            }
            else reader.Skip(wire);
        }
    }

    /// <summary>Constant nodes can hold tensors with external data too (attribute <c>t</c>, field 5 of <c>AttributeProto</c>).</summary>
    private static void ParseNodeAttributes(ReadOnlySpan<byte> node, List<string> external)
    {
        var reader = new Reader(node);
        while (!reader.End)
        {
            var (field, wire) = reader.Tag();
            if (field == 5 && wire == 2)
            {
                var attribute = new Reader(reader.Bytes());
                while (!attribute.End)
                {
                    var (f, w) = attribute.Tag();
                    if (f == 5 && w == 2) ParseInitializer(attribute.Bytes(), external, new HashSet<string>(StringComparer.Ordinal));
                    else attribute.Skip(w);
                }
            }
            else reader.Skip(wire);
        }
    }

    /// <summary><c>ValueInfoProto</c>: name (1), type (2: <c>TypeProto.tensor_type</c> = 1 with element type 1 and shape 2).</summary>
    private static OnnxValueInfo? ParseValueInfo(ReadOnlySpan<byte> bytes)
    {
        var reader = new Reader(bytes);
        string? name = null;
        var elementType = 0;
        var dims = new List<long?>();
        while (!reader.End)
        {
            var (field, wire) = reader.Tag();
            if (field == 1 && wire == 2) name = Name(reader.Bytes());
            else if (field == 2 && wire == 2)
            {
                var type = new Reader(reader.Bytes());
                while (!type.End)
                {
                    var (tf, tw) = type.Tag();
                    if (tf == 1 && tw == 2)
                    {
                        var tensor = new Reader(type.Bytes());
                        while (!tensor.End)
                        {
                            var (f, w) = tensor.Tag();
                            if (f == 1 && w == 0) elementType = (int)tensor.Varint();
                            else if (f == 2 && w == 2)
                            {
                                var shape = new Reader(tensor.Bytes());
                                while (!shape.End)
                                {
                                    var (sf, sw) = shape.Tag();
                                    if (sf == 1 && sw == 2)
                                    {
                                        var dim = new Reader(shape.Bytes());
                                        long? value = null;
                                        while (!dim.End)
                                        {
                                            var (df, dw) = dim.Tag();
                                            if (df == 1 && dw == 0) value = (long)dim.Varint();
                                            else dim.Skip(dw);
                                        }
                                        dims.Add(value);
                                        if (dims.Count > 16) return null;
                                    }
                                    else shape.Skip(sw);
                                }
                            }
                            else tensor.Skip(w);
                        }
                    }
                    else type.Skip(tw);
                }
            }
            else reader.Skip(wire);
        }
        return name is { Length: > 0 } ? new OnnxValueInfo(name, elementType, dims) : null;
    }

    private static void AddOpset(ReadOnlySpan<byte> bytes, Dictionary<string, long> opsets)
    {
        var reader = new Reader(bytes);
        var domain = "";
        long version = 0;
        while (!reader.End)
        {
            var (field, wire) = reader.Tag();
            if (field == 1 && wire == 2) domain = Name(reader.Bytes());
            else if (field == 2 && wire == 0) version = (long)reader.Varint();
            else reader.Skip(wire);
        }
        if (opsets.Count < 64) opsets[domain] = version;
    }

    /// <summary>A printable UTF-8 name of bounded length.</summary>
    private static string Name(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > MaxNameLength) throw new FormatException("Name too long.");
        string text;
        try
        {
            text = new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            throw new FormatException("Invalid name.");
        }
        foreach (var c in text)
            if (char.IsControl(c))
                throw new FormatException("Invalid name.");
        return text;
    }

    /// <summary>A bounds-checked protocol buffers reader.</summary>
    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> data = data;
        public int Position { get; private set; }
        public readonly bool End => Position >= data.Length;

        public (int Field, int Wire) Tag()
        {
            var tag = Varint();
            var field = tag >> 3;
            if (field is 0 or > 536_870_911) throw new FormatException("Invalid field.");
            return ((int)field, (int)(tag & 7));
        }

        public ulong Varint()
        {
            ulong result = 0;
            for (var shift = 0; shift < 64; shift += 7)
            {
                if (Position >= data.Length) throw new FormatException("Truncated varint.");
                var b = data[Position++];
                result |= (ulong)(b & 0x7F) << shift;
                if (b < 0x80) return result;
            }
            throw new FormatException("Varint too long.");
        }

        public ReadOnlySpan<byte> Bytes()
        {
            var length = Varint();
            if (length > (ulong)(data.Length - Position)) throw new FormatException("Truncated field.");
            var slice = data.Slice(Position, (int)length);
            Position += (int)length;
            return slice;
        }

        public void Skip(int wire)
        {
            switch (wire)
            {
                case 0: Varint(); break;
                case 1: Advance(8); break;
                case 2: Bytes(); break;
                case 5: Advance(4); break;
                default: throw new FormatException("Unsupported wire type.");
            }
        }

        private void Advance(int count)
        {
            if (count > data.Length - Position) throw new FormatException("Truncated field.");
            Position += count;
        }
    }
}
