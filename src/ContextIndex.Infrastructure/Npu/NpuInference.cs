// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.Infrastructure.Npu;

/// <summary>Sessions of an embedding model on an NPU: one per fixed input shape, created with the same options everywhere (the cache keys match).</summary>
public static class NpuSessions
{
    /// <summary>The symbolic dimension names of <c>input_ids</c> (batch, sequence) of a model, read from a session.</summary>
    public static (string? Batch, string? Sequence) Dimensions(InferenceSession session)
    {
        if (!session.InputMetadata.TryGetValue("input_ids", out var ids)) throw new InvalidDataException("The model has no input_ids input.");
        var symbols = ids.SymbolicDimensions;
        string? Name(int i) => symbols.Length > i && symbols[i] is { Length: > 0 } s ? s : null;
        return (Name(0), Name(1));
    }

    /// <summary>
    /// Creates the session of <paramref name="shape"/> on the NPU: the free dimensions fixed to the shape, the provider of the device with its
    /// options and cache key, the compiled model of a provider that writes one (QNN) when it exists.
    /// </summary>
    public static InferenceSession Create(Action<SessionOptions> configureProvider, string modelPath, (string? Batch, string? Sequence) dimensions, NpuShape shape,
        string? compiledModelPath = null, string? profilePrefix = null)
    {
        using var options = new SessionOptions { ExecutionMode = ExecutionMode.ORT_SEQUENTIAL };
        if (dimensions.Batch is { } batch) options.AddFreeDimensionOverrideByName(batch, shape.Batch);
        if (dimensions.Sequence is { } sequence) options.AddFreeDimensionOverrideByName(sequence, shape.Sequence);
        if (profilePrefix is not null)
        {
            options.ProfileOutputPathPrefix = profilePrefix;
            options.EnableProfiling = true;
        }
        configureProvider(options);
        var path = compiledModelPath is { } compiled && File.Exists(compiled) ? compiled : modelPath;
        OnnxTelemetry.DisableEvents();
        return new InferenceSession(path, options);
    }

    /// <summary>The rows of one call: the texts, then copies of the last one up to the shape's batch (their vectors are discarded).</summary>
    public static int[][] Fill(int[][] texts, NpuShape shape)
    {
        if (texts.Length == 0 || texts.Length > shape.Batch) throw new ArgumentException($"A call of the {shape} shape holds 1-{shape.Batch} texts.", nameof(texts));
        var rows = new int[shape.Batch][];
        for (var i = 0; i < rows.Length; i++)
        {
            var text = i < texts.Length ? texts[i] : texts[^1];
            rows[i] = text.Length > shape.Sequence ? text[..shape.Sequence] : text;
        }
        return rows;
    }

    /// <summary>
    /// Runs one padded call (rows of at most the shape's length) and returns the pooled, L2-normalized vector of every row (model dimensions).
    /// Used by the preparation worker; the provider uses its own run (Matryoshka, key/value inputs) on the same padded rows.
    /// </summary>
    public static float[][] Embed(InferenceSession session, IReadOnlyList<string> inputNames, string output, EmbeddingPooling pooling, int[][] rows, int length, long pad)
    {
        var count = rows.Length;
        var ids = new long[count * length];
        var mask = new long[count * length];
        var types = new long[count * length];
        var positions = new long[count * length];
        for (var b = 0; b < count; b++)
            for (var i = 0; i < length; i++)
            {
                var index = b * length + i;
                positions[index] = i;
                if (i < rows[b].Length)
                {
                    ids[index] = rows[b][i];
                    mask[index] = 1;
                }
                else ids[index] = pad;
            }
        long[] shape = [count, length];
        using var idsValue = OrtValue.CreateTensorValueFromMemory(ids, shape);
        using var maskValue = OrtValue.CreateTensorValueFromMemory(mask, shape);
        using var typesValue = OrtValue.CreateTensorValueFromMemory(types, shape);
        using var positionsValue = OrtValue.CreateTensorValueFromMemory(positions, shape);
        var values = inputNames.Select(n => n switch
        {
            "input_ids" => idsValue,
            "attention_mask" => maskValue,
            "token_type_ids" => typesValue,
            "position_ids" => positionsValue,
            _ => throw new InvalidDataException($"Unsupported model input '{n}'."),
        }).ToArray();
        using var runOptions = new RunOptions();
        using var outputs = session.Run(runOptions, inputNames.ToArray(), values, [output]);
        var info = outputs[0].GetTensorTypeAndShape();
        var dims = (int)info.Shape[^1];
        float[] data;
        if (info.ElementDataType == Microsoft.ML.OnnxRuntime.Tensors.TensorElementType.Float16)
        {
            var half = outputs[0].GetTensorDataAsSpan<Float16>();
            data = new float[half.Length];
            for (var i = 0; i < half.Length; i++) data[i] = (float)half[i];
        }
        else data = outputs[0].GetTensorDataAsSpan<float>().ToArray();
        var vectors = new float[count][];
        for (var b = 0; b < count; b++)
        {
            var vector = pooling == EmbeddingPooling.SentenceEmbedding ? data.AsSpan(b * dims, dims).ToArray()
                : EmbeddingPoolingMath.Pool(pooling, data, b, length, Math.Min(rows[b].Length, length), dims);
            vectors[b] = EmbeddingPoolingMath.Finish(vector, dims);
        }
        return vectors;
    }

    /// <summary>
    /// The share of a session's kernel time spent on <paramref name="provider"/>, from an ONNX Runtime profile (JSON trace events: one per
    /// node run, with its execution provider). A provider that took no node leaves 0; null when the profile has no node events.
    /// </summary>
    public static double? ProviderTimeShare(string profileJson, string provider)
    {
        using var document = JsonDocument.Parse(profileJson);
        double total = 0, on = 0;
        foreach (var e in document.RootElement.EnumerateArray())
        {
            if (!e.TryGetProperty("cat", out var cat) || cat.GetString() != "Node") continue;
            if (!e.TryGetProperty("args", out var args) || !args.TryGetProperty("provider", out var p) || !e.TryGetProperty("dur", out var dur)) continue;
            var micros = dur.GetDouble();
            total += micros;
            if (p.GetString() == provider) on += micros;
        }
        return total > 0 ? on / total : null;
    }
}
