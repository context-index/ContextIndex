// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text;
using Writer = ContextIndex.Infrastructure.Embeddings.OnnxGraphAdapter.ProtoWriter;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>Constructs the mixed-precision execution graph for the SHA-verified catalog E5 export.
/// The graph refers to the original FP16 weights by file offset. Only protobuf metadata is read into memory.</summary>
internal sealed class WebGpuE5Graph(FileStream source)
{
    private readonly FileStream source = source;
    private readonly HashSet<string> halfWeights = new(StringComparer.Ordinal);
    private const int Float = 1;
    private const int Half = 10;

    internal byte[] Build()
    {
        var model = new Writer();
        foreach (var field in this.Fields(0, this.source.Length))
        {
            if (field.Number == 7) model.Bytes(7, this.Graph(field));
            else this.Copy(model, field);
        }
        return model.ToArray();
    }

    private byte[] Graph(Field graph)
    {
        var fields = this.Children(graph);
        var nodes = fields.Where(f => f.Number == 1).Select(this.Children).ToArray();
        var weights = fields.Where(f => f.Number == 5).Select(this.Children).ToArray();
        foreach (var weight in weights) this.halfWeights.Add(this.String(weight, 8));
        foreach (var node in nodes)
        {
            var op = this.String(node, 4);
            var inputs = node.Where(f => f.Number == 1).Select(this.Text).ToArray();
            for (var i = 0; i < inputs.Length; i++)
                if (op != "MatMul" && !(op == "Gather" && i == 0)) this.halfWeights.Remove(inputs[i]);
        }

        var result = new Writer();
        foreach (var weight in weights) this.Weight(result, weight);
        foreach (var node in nodes) this.Node(result, node);
        foreach (var field in fields)
        {
            // Intermediate tensor declarations are optional. ORT infers the promoted types.
            if (field.Number is not (1 or 5 or 13)) this.Copy(result, field);
        }
        return result.ToArray();
    }

    private void Weight(Writer graph, List<Field> fields)
    {
        var name = this.String(fields, 8);
        var raw = fields.Single(f => f.Number == 9);
        var tensor = new Writer();
        foreach (var f in fields)
            if (f.Number is not (8 or 9)) this.Copy(tensor, f);
        tensor.String(8, Stored(name));
        tensor.Varint(14, 1); // TensorProto.EXTERNAL
        External("location", ModelCatalog.ModelFileName);
        External("offset", raw.Payload.ToString(CultureInfo.InvariantCulture));
        External("length", (raw.End - raw.Payload).ToString(CultureInfo.InvariantCulture));
        graph.Bytes(5, tensor.ToArray());
        if (!this.halfWeights.Contains(name)) Cast(graph, Stored(name), name, Float);

        void External(string key, string value)
        {
            var entry = new Writer();
            entry.String(1, key);
            entry.String(2, value);
            tensor.Bytes(13, entry.ToArray());
        }
    }

    private void Node(Writer graph, List<Field> fields)
    {
        var op = this.String(fields, 4);
        var inputs = fields.Where(f => f.Number == 1).Select(this.Text).ToArray();
        var output = this.String(fields, 2);
        var halfResult = op == "MatMul" || op == "Gather" && this.halfWeights.Contains(inputs[0]) ||
            op == "Constant" && this.HalfConstant(fields);
        var node = new Writer();
        for (var i = 0; i < inputs.Length; i++)
        {
            var input = inputs[i];
            if (this.halfWeights.Contains(input)) input = Stored(input);
            else if (op == "MatMul")
            {
                var converted = output + "/ci_input" + i.ToString(CultureInfo.InvariantCulture);
                Cast(graph, input, converted, Half);
                input = converted;
            }
            node.String(1, input);
        }
        node.String(2, halfResult ? Stored(output) : output);
        foreach (var field in fields)
        {
            if (field.Number is 1 or 2) continue;
            if (field.Number == 5 && op == "Cast")
            {
                var attribute = new Writer();
                foreach (var arg in this.Children(field))
                {
                    if (arg.Number == 3 && arg.Value == Half) attribute.Varint(3, Float);
                    else this.Copy(attribute, arg);
                }
                node.Bytes(5, attribute.ToArray());
            }
            else this.Copy(node, field);
        }
        graph.Bytes(1, node.ToArray());
        if (halfResult) Cast(graph, Stored(output), output, Float);
    }

    private bool HalfConstant(List<Field> node)
    {
        var attribute = this.Children(node.Single(f => f.Number == 5));
        var tensor = this.Children(attribute.Single(f => f.Number == 5));
        return tensor.Single(f => f.Number == 2).Value == Half;
    }

    private static string Stored(string name) => name + "/ci_stored_fp16";

    private static void Cast(Writer graph, string input, string output, ulong dtype)
    {
        var node = new Writer();
        node.String(1, input);
        node.String(2, output);
        node.String(4, "Cast");
        var to = new Writer();
        to.String(1, "to");
        to.Varint(3, dtype);
        to.Varint(20, 2); // AttributeProto.INT
        node.Bytes(5, to.ToArray());
        graph.Bytes(1, node.ToArray());
    }

    private readonly record struct Field(int Number, long Start, long Payload, long End, ulong Value);

    private List<Field> Children(Field f) => this.Fields(f.Payload, f.End);

    private List<Field> Fields(long start, long end)
    {
        var fields = new List<Field>();
        while (start < end)
        {
            this.source.Position = start;
            var tag = this.Varint();
            var wire = tag & 7;
            var value = wire is 0 or 2 ? this.Varint() : 0;
            var payload = this.source.Position;
            var next = wire switch
            {
                0 => payload,
                1 => payload + 8,
                2 => checked(payload + (long)value),
                5 => payload + 4,
                _ => throw new InvalidDataException("Invalid protobuf wire type in E5 graph."),
            };
            if (next > end) throw new InvalidDataException("Truncated E5 graph.");
            fields.Add(new Field((int)(tag >> 3), start, payload, next, value));
            start = next;
        }
        return fields;
    }

    private ulong Varint()
    {
        ulong value = 0;
        for (var shift = 0; shift < 64; shift += 7)
        {
            var b = this.source.ReadByte();
            if (b < 0) throw new EndOfStreamException();
            value |= (ulong)(b & 127) << shift;
            if (b < 128) return value;
        }
        throw new InvalidDataException("Invalid varint in E5 graph.");
    }

    private string String(List<Field> fields, int number) => this.Text(fields.First(f => f.Number == number));
    private string Text(Field f) => Encoding.UTF8.GetString(this.Read(f.Payload, f.End));
    private void Copy(Writer writer, Field f) => writer.Raw(this.Read(f.Start, f.End));

    private byte[] Read(long start, long end)
    {
        this.source.Position = start;
        var bytes = new byte[checked((int)(end - start))];
        this.source.ReadExactly(bytes);
        return bytes;
    }
}
