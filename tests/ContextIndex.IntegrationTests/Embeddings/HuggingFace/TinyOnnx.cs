// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;

namespace ContextIndex.IntegrationTests.Embeddings.HuggingFace;

/// <summary>
/// Writes small, real ONNX models (protocol buffers by hand) that ONNX Runtime loads and runs: a token embedding table looked up by
/// <c>input_ids</c> and masked by <c>attention_mask</c> (<c>Gather</c>, <c>Cast</c>, <c>Unsqueeze</c>, <c>Mul</c>), output
/// <c>last_hidden_state</c> [batch, sequence, dimensions]. Options produce the variants the compatibility check must recognize: weights in an
/// external data file, other input or output names, custom operator domains, a newer operator set.
/// </summary>
public static class TinyOnnx
{
    public sealed record Options
    {
        public int Vocabulary { get; init; } = 32;
        public int Dimensions { get; init; } = 8;
        public long Opset { get; init; } = 13;
        public string OutputName { get; init; } = "last_hidden_state";
        /// <summary>An additional graph input (unsupported names make the model incompatible).</summary>
        public string? ExtraInput { get; init; }
        /// <summary>An additional operator set import of another domain.</summary>
        public string? ExtraDomain { get; init; }
        /// <summary>Store the embedding table in this external data file instead of inside the model.</summary>
        public string? ExternalDataFile { get; init; }
        /// <summary>Padding (a long doc string) so the file is larger than the full-inspection limit (tests of the head/tail reading).</summary>
        public int PaddingBytes { get; init; }
    }

    /// <summary>The model bytes and, for external weights, the data file's bytes.</summary>
    public static (byte[] Model, byte[]? ExternalData) Build(Options? options = null)
    {
        options ??= new Options();
        var table = new byte[options.Vocabulary * options.Dimensions * 4];
        var random = new Random(7);
        for (var i = 0; i < options.Vocabulary * options.Dimensions; i++)
            BitConverter.TryWriteBytes(table.AsSpan(i * 4), (float)(random.NextDouble() * 2 - 1));

        var graph = new Writer();
        graph.Message(1, Node(["attention_mask"], ["mask_f"], "Cast", w => w.Message(5, a => { a.String(1, "to"); a.Varint(3, 1); a.Varint(20, 2); })));
        graph.Message(1, Node(["mask_f", "axes"], ["mask_u"], "Unsqueeze", null));
        graph.Message(1, Node(["embeddings", "input_ids"], ["gathered"], "Gather", null));
        graph.Message(1, Node(["gathered", "mask_u"], [options.OutputName], "Mul", null));
        graph.String(2, "tiny");
        graph.Message(5, t =>
        {
            t.Varint(1, options.Vocabulary);
            t.Varint(1, options.Dimensions);
            t.Varint(2, 1); // FLOAT
            t.String(8, "embeddings");
            if (options.ExternalDataFile is { } file)
            {
                t.Message(13, e => { e.String(1, "location"); e.String(2, file); });
                t.Message(13, e => { e.String(1, "offset"); e.String(2, "0"); });
                t.Message(13, e => { e.String(1, "length"); e.String(2, table.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)); });
                t.Varint(14, 1); // EXTERNAL
            }
            else t.Bytes(9, table);
        });
        graph.Message(5, t =>
        {
            t.Varint(1, 1);
            t.Varint(2, 7); // INT64
            t.String(8, "axes");
            t.Bytes(9, BitConverter.GetBytes(-1L));
        });
        if (options.PaddingBytes > 0) graph.String(10, new string('x', options.PaddingBytes));
        graph.Message(11, ValueInfo("input_ids", 7, "batch", "sequence"));
        graph.Message(11, ValueInfo("attention_mask", 7, "batch", "sequence"));
        if (options.ExtraInput is { } extra) graph.Message(11, ValueInfo(extra, 1, "batch", "sequence"));
        graph.Message(12, ValueInfo(options.OutputName, 1, "batch", "sequence", "#" + options.Dimensions));

        var model = new Writer();
        model.Varint(1, 8); // IR version 8
        model.String(2, "contextindex-tests");
        model.Message(7, graph);
        model.Message(8, o => { o.String(1, ""); o.Varint(2, options.Opset); });
        if (options.ExtraDomain is { } domain) model.Message(8, o => { o.String(1, domain); o.Varint(2, 1); });
        return (model.ToArray(), options.ExternalDataFile is null ? null : table);
    }

    // Fixed shapes let the CoreML MLProgram provider compile the complete graph.
    public static byte[] Projection()
    {
        var graph = new Writer();
        graph.String(2, "projection");
        graph.Message(1, Node(["x", "weights"], ["scores"], "MatMul", null));
        graph.Message(1, Node(["scores"], ["y"], "Relu", null));
        graph.Message(5, tensor =>
        {
            tensor.Varint(1, 2);
            tensor.Varint(1, 2);
            tensor.Varint(2, 1);
            tensor.String(8, "weights");
            tensor.Bytes(9, new float[] { 2, -1, 1, 0 }.SelectMany(BitConverter.GetBytes).ToArray());
        });
        graph.Message(11, ValueInfo("x", 1, "#1", "#2"));
        graph.Message(12, ValueInfo("y", 1, "#1", "#2"));
        var model = new Writer();
        model.Varint(1, 8);
        model.Message(7, graph);
        model.Message(8, op => op.Varint(2, 13));
        return model.ToArray();
    }

    private static Action<Writer> Node(string[] inputs, string[] outputs, string op, Action<Writer>? attributes) => w =>
    {
        foreach (var input in inputs) w.String(1, input);
        foreach (var output in outputs) w.String(2, output);
        w.String(3, op + "_node");
        w.String(4, op);
        attributes?.Invoke(w);
    };

    /// <summary>A tensor value info; a dimension "#n" is the fixed size n, any other text a symbolic dimension.</summary>
    private static Action<Writer> ValueInfo(string name, int elementType, params string[] dims) => w =>
    {
        w.String(1, name);
        w.Message(2, type => type.Message(1, tensor =>
        {
            tensor.Varint(1, elementType);
            tensor.Message(2, shape =>
            {
                foreach (var dim in dims) shape.Message(1, d => { if (dim.StartsWith('#')) d.Varint(1, long.Parse(dim[1..], System.Globalization.CultureInfo.InvariantCulture)); else d.String(2, dim); });
            });
        }));
    };

    private sealed class Writer
    {
        private readonly MemoryStream stream = new();

        public byte[] ToArray() => stream.ToArray();

        public void Varint(int field, long value)
        {
            Tag(field, 0);
            Raw((ulong)value);
        }

        public void String(int field, string value) => Bytes(field, Encoding.UTF8.GetBytes(value));

        public void Bytes(int field, byte[] value)
        {
            Tag(field, 2);
            Raw((ulong)value.Length);
            stream.Write(value);
        }

        public void Message(int field, Action<Writer> build)
        {
            var inner = new Writer();
            build(inner);
            Bytes(field, inner.ToArray());
        }

        public void Message(int field, Writer inner) => Bytes(field, inner.ToArray());

        private void Tag(int field, int wire) => Raw((ulong)((field << 3) | wire));

        private void Raw(ulong value)
        {
            do
            {
                var b = (byte)(value & 0x7F);
                value >>= 7;
                if (value != 0) b |= 0x80;
                stream.WriteByte(b);
            }
            while (value != 0);
        }
    }
}
