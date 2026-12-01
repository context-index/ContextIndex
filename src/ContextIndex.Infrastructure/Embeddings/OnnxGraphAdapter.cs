// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// Adapts a model's graph for DirectML without changing its result: the ONNX <c>Gelu</c> operator (opset 20; EmbeddingGemma's MLP activation,
/// <c>approximate="tanh"</c>) has no DirectML kernel, so ONNX Runtime runs every such node on the CPU and copies the activations between GPU
/// and CPU in every layer. Measured on an RTX 5080 Laptop GPU with EmbeddingGemma fp32: 14-17 chunks/s with 4-5 CPU cores busy; with the
/// activation written out as the elementary operators DirectML runs (<c>Mul</c>, <c>Add</c>, <c>Tanh</c>, <c>Erf</c>) 27 / 50 / 64 chunks/s
/// with 1 / 2 / 4 sessions and under 1.5 cores, with the same vectors as the CPU (minimum cosine 1.000000 over 24 texts).
/// </summary>
/// <remarks>
/// <para>
/// Only the small graph file is rewritten (the weights stay in the model's external data file, referenced by the same relative location),
/// next to the original as <c>model.directml.onnx</c>; it is written again when the original is newer. Graphs without a plain <c>Gelu</c> node,
/// graphs whose outputs are not float32 (the inserted constants are float32) and anything that does not parse are left as they are: the
/// caller then loads the original file. The rewrite is a pure function of the file (unit-tested on a synthetic graph).
/// </para>
/// <para>
/// <c>approximate="tanh"</c>: <c>0.5·x·(1 + tanh(√(2/π)·(x + 0.044715·x³)))</c>; <c>approximate="none"</c> (default):
/// <c>0.5·x·(1 + erf(x/√2))</c> - the definitions of the operator.
/// </para>
/// </remarks>
public static class OnnxGraphAdapter
{
    /// <summary>The adapted graph's file name (next to <c>model.onnx</c>).</summary>
    public const string DirectMlFileName = "model.directml.onnx";
    private const string ConstantPrefix = "contextindex_gelu_";
    private const int MaxGraphBytes = 64 << 20;

    /// <summary>
    /// The graph file a DirectML session should load: the adapted copy when the graph needs one (written or refreshed now), else
    /// <paramref name="modelPath"/>. Never throws for an unwritable folder or an unusual graph (the original is returned).
    /// </summary>
    public static string PathForDirectMl(string modelPath)
    {
        try
        {
            var info = new FileInfo(modelPath);
            if (!info.Exists || info.Length > MaxGraphBytes) return modelPath;
            var adapted = Path.Combine(info.DirectoryName!, DirectMlFileName);
            var existing = new FileInfo(adapted);
            if (existing.Exists && existing.LastWriteTimeUtc >= info.LastWriteTimeUtc && existing.Length > 0) return adapted;
            var rewritten = DecomposeGelu(File.ReadAllBytes(modelPath), out var replaced);
            if (rewritten is null || replaced == 0)
            {
                if (existing.Exists) File.Delete(adapted);
                return modelPath;
            }
            var temporary = adapted + "." + Environment.ProcessId + ".tmp";
            File.WriteAllBytes(temporary, rewritten);
            File.Move(temporary, adapted, overwrite: true);
            return adapted;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            return modelPath;
        }
    }

    /// <summary>
    /// The model with every plain <c>Gelu</c> node replaced by its elementary operators, or null when the model has none, its outputs are
    /// not float32 or it does not parse. <paramref name="replaced"/> counts the replaced nodes.
    /// </summary>
    public static byte[]? DecomposeGelu(ReadOnlySpan<byte> model, out int replaced)
    {
        replaced = 0;
        try
        {
            var output = new ProtoWriter();
            var reader = new ProtoReader(model);
            var count = 0;
            var graphSeen = false;
            while (!reader.End)
            {
                var start = reader.Position;
                var (field, wire) = reader.Tag();
                if (field == 7 && wire == 2)
                {
                    var graph = RewriteGraph(reader.Bytes(), out count);
                    if (graph is null) return null;
                    output.Bytes(7, graph);
                    graphSeen = true;
                    continue;
                }
                reader.Skip(wire);
                output.Raw(model[start..reader.Position]);
            }
            replaced = count;
            return graphSeen && count > 0 ? output.ToArray() : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static byte[]? RewriteGraph(ReadOnlySpan<byte> graph, out int replaced)
    {
        replaced = 0;
        if (!FloatOutputs(graph)) return null;
        var output = new ProtoWriter();
        var reader = new ProtoReader(graph);
        var tanh = false;
        var erf = false;
        while (!reader.End)
        {
            var start = reader.Position;
            var (field, wire) = reader.Tag();
            if (field == 1 && wire == 2)
            {
                var node = reader.Bytes();
                if (ParseGelu(node) is { } gelu)
                {
                    foreach (var replacement in Decompose(gelu)) output.Bytes(1, replacement);
                    replaced++;
                    tanh |= gelu.Tanh;
                    erf |= !gelu.Tanh;
                    continue;
                }
                output.Raw(graph[start..reader.Position]);
                continue;
            }
            reader.Skip(wire);
            output.Raw(graph[start..reader.Position]);
        }
        if (replaced == 0) return null;
        // The constants (scalar float32 initializers; the order of graph fields does not matter to parsers).
        output.Bytes(5, Scalar("half", 0.5f));
        output.Bytes(5, Scalar("one", 1f));
        if (tanh)
        {
            output.Bytes(5, Scalar("cubic", 0.044715f));
            output.Bytes(5, Scalar("sqrt_2_over_pi", 0.7978845608028654f));
        }
        if (erf) output.Bytes(5, Scalar("inv_sqrt_2", 0.7071067811865476f));
        return output.ToArray();
    }

    private sealed record GeluNode(string Input, string Output, string Name, bool Tanh);

    /// <summary>A node of the default domain with op type <c>Gelu</c>, one input and one output (null otherwise).</summary>
    private static GeluNode? ParseGelu(ReadOnlySpan<byte> node)
    {
        var reader = new ProtoReader(node);
        var inputs = new List<string>();
        var outputs = new List<string>();
        string name = "", op = "", domain = "";
        var tanh = false;
        while (!reader.End)
        {
            var (field, wire) = reader.Tag();
            switch (field)
            {
                case 1 when wire == 2: inputs.Add(reader.String()); break;
                case 2 when wire == 2: outputs.Add(reader.String()); break;
                case 3 when wire == 2: name = reader.String(); break;
                case 4 when wire == 2: op = reader.String(); break;
                case 7 when wire == 2: domain = reader.String(); break;
                case 5 when wire == 2:
                    var (attribute, value) = ParseStringAttribute(reader.Bytes());
                    if (attribute == "approximate") tanh = value == "tanh";
                    else if (attribute is not null) return null;
                    break;
                default: reader.Skip(wire); break;
            }
        }
        if (op != "Gelu" || domain is not ("" or "ai.onnx") || inputs.Count != 1 || outputs.Count != 1 || inputs[0].Length == 0) return null;
        return new GeluNode(inputs[0], outputs[0], name.Length > 0 ? name : outputs[0], tanh);
    }

    private static (string? Name, string? Value) ParseStringAttribute(ReadOnlySpan<byte> attribute)
    {
        var reader = new ProtoReader(attribute);
        string? name = null, value = null;
        while (!reader.End)
        {
            var (field, wire) = reader.Tag();
            if (field == 1 && wire == 2) name = reader.String();
            else if (field == 4 && wire == 2) value = reader.String();
            else reader.Skip(wire);
        }
        return (name, value);
    }

    private static IEnumerable<byte[]> Decompose(GeluNode gelu)
    {
        var x = gelu.Input;
        var p = gelu.Name + "/contextindex";
        if (gelu.Tanh)
        {
            yield return Node("Mul", p + "/x2", x, x);
            yield return Node("Mul", p + "/x3", p + "/x2", x);
            yield return Node("Mul", p + "/cubic", p + "/x3", ConstantPrefix + "cubic");
            yield return Node("Add", p + "/inner", x, p + "/cubic");
            yield return Node("Mul", p + "/scaled", p + "/inner", ConstantPrefix + "sqrt_2_over_pi");
            yield return Node("Tanh", p + "/tanh", p + "/scaled");
            yield return Node("Add", p + "/plus_one", p + "/tanh", ConstantPrefix + "one");
        }
        else
        {
            yield return Node("Mul", p + "/scaled", x, ConstantPrefix + "inv_sqrt_2");
            yield return Node("Erf", p + "/erf", p + "/scaled");
            yield return Node("Add", p + "/plus_one", p + "/erf", ConstantPrefix + "one");
        }
        yield return Node("Mul", p + "/times_x", x, p + "/plus_one");
        yield return Node("Mul", gelu.Output, p + "/times_x", ConstantPrefix + "half", name: p + "/out");
    }

    private static byte[] Node(string op, string output, string a, string? b = null, string? name = null)
    {
        var writer = new ProtoWriter();
        writer.String(1, a);
        if (b is not null) writer.String(1, b);
        writer.String(2, output);
        writer.String(3, name ?? output);
        writer.String(4, op);
        return writer.ToArray();
    }

    /// <summary>A scalar float32 initializer (TensorProto: data_type 1, name, raw_data little-endian).</summary>
    private static byte[] Scalar(string name, float value)
    {
        var writer = new ProtoWriter();
        writer.Varint(2, 1);
        writer.String(8, ConstantPrefix + name);
        writer.Bytes(9, BitConverter.GetBytes(value));
        return writer.ToArray();
    }

    /// <summary>Every graph output (field 12) is a float32 tensor (element type 1).</summary>
    private static bool FloatOutputs(ReadOnlySpan<byte> graph)
    {
        var reader = new ProtoReader(graph);
        var any = false;
        while (!reader.End)
        {
            var (field, wire) = reader.Tag();
            if (field == 12 && wire == 2)
            {
                if (ElementType(reader.Bytes()) != 1) return false;
                any = true;
            }
            else reader.Skip(wire);
        }
        return any;
    }

    /// <summary>The element type of a ValueInfoProto's tensor type (type 2 → tensor_type 1 → elem_type 1), or -1.</summary>
    private static long ElementType(ReadOnlySpan<byte> valueInfo)
    {
        var reader = new ProtoReader(valueInfo);
        while (!reader.End)
        {
            var (field, wire) = reader.Tag();
            if (field != 2 || wire != 2) { reader.Skip(wire); continue; }
            var type = new ProtoReader(reader.Bytes());
            while (!type.End)
            {
                var (typeField, typeWire) = type.Tag();
                if (typeField != 1 || typeWire != 2) { type.Skip(typeWire); continue; }
                var tensor = new ProtoReader(type.Bytes());
                while (!tensor.End)
                {
                    var (tensorField, tensorWire) = tensor.Tag();
                    if (tensorField == 1 && tensorWire == 0) return (long)tensor.Varint();
                    tensor.Skip(tensorWire);
                }
            }
        }
        return -1;
    }

    private ref struct ProtoReader(ReadOnlySpan<byte> data)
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

        public string String() => Encoding.UTF8.GetString(Bytes());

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

    internal sealed class ProtoWriter
    {
        private readonly MemoryStream stream = new();

        public void Raw(ReadOnlySpan<byte> bytes) => stream.Write(bytes);

        public void Varint(int field, ulong value)
        {
            WriteVarint(((ulong)field << 3) | 0);
            WriteVarint(value);
        }

        public void Bytes(int field, ReadOnlySpan<byte> bytes)
        {
            WriteVarint(((ulong)field << 3) | 2);
            WriteVarint((ulong)bytes.Length);
            stream.Write(bytes);
        }

        public void String(int field, string value) => Bytes(field, Encoding.UTF8.GetBytes(value));

        public byte[] ToArray() => stream.ToArray();

        private void WriteVarint(ulong value)
        {
            while (value >= 0x80)
            {
                stream.WriteByte((byte)(value | 0x80));
                value >>= 7;
            }
            stream.WriteByte((byte)value);
        }
    }
}
