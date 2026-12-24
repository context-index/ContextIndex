// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.ExceptionServices;
using System.Text.Json;
using EngineEmbeddings = ContextIndex.Engine.Embeddings;
using EngineOnnx = ContextIndex.Engine.Embeddings.Onnx;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>Turns text into the token ids an embedding model expects, including the model's special tokens.</summary>
/// <remarks>Implementations are immutable after loading and safe to use from several threads.</remarks>
public interface IEmbeddingTokenizer
{
    /// <summary>Id used to pad batched inputs (the attention mask hides it).</summary>
    int PadId { get; }

    /// <summary>
    /// Encodes <paramref name="text"/> with the special tokens of the model (for example &lt;s&gt; … &lt;/s&gt; or a trailing
    /// end-of-text token). Longer texts are truncated at the end so that the result, special tokens included, has at most
    /// <paramref name="maxTokens"/> ids; the special tokens are always kept.
    /// </summary>
    int[] Encode(string text, int maxTokens);
}

/// <summary>Loads the tokenizer of a model from a Hugging Face <c>tokenizer.json</c>.</summary>
public static class EmbeddingTokenizer
{
    /// <summary>The tokenizer model types (<c>model.type</c> of <c>tokenizer.json</c>) with an implementation.</summary>
    public static readonly IReadOnlySet<string> SupportedModelTypes = new HashSet<string>(StringComparer.Ordinal) { "Unigram", "BPE", "WordPiece" };

    /// <summary>
    /// Selects the implementation from the tokenizer model type: <c>Unigram</c> (SentencePiece Unigram, XLM-RoBERTa family:
    /// multilingual-e5, bge-m3, snowflake-arctic-embed-l-v2.0), <c>BPE</c> (SentencePiece BPE with byte fallback such as
    /// Gemma, or byte-level BPE such as Qwen) or <c>WordPiece</c> (BERT family: bge, MiniLM, gte, MPNet).
    /// </summary>
    /// <param name="tokenizerJsonPath">The file.</param>
    /// <param name="useEngine">
    /// The tokenizers of ContextIndex Engine; false: the previous ones (<c>ContextIndex:Embeddings:EngineInference</c>). The ids are the same, so
    /// stored vectors stay valid: a file the engine reads differently since 0.1.0-preview.5 keeps its previous tokenizer
    /// (<see cref="KeepsPreviousIds"/>).
    /// </param>
    public static IEmbeddingTokenizer Load(string tokenizerJsonPath, bool useEngine = true)
    {
        using var stream = File.OpenRead(tokenizerJsonPath);
        using var document = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 256 });
        var root = document.RootElement;
        if (useEngine && !KeepsPreviousIds(root)) return EngineTokenizer.Load(tokenizerJsonPath);
        var type = root.TryGetProperty("model", out var model) && model.TryGetProperty("type", out var t) ? t.GetString() : null;
        return type switch
        {
            "Unigram" => UnigramTokenizer.FromJson(root),
            "BPE" => BpeTokenizer.FromJson(root),
            "WordPiece" => WordPieceTokenizer.FromJson(root),
            _ => throw new InvalidDataException($"Unsupported tokenizer model type '{type ?? "(none)"}' in {Path.GetFileName(tokenizerJsonPath)}."),
        };
    }

    /// <summary>
    /// Whether the engine gives a byte-level BPE file other ids than before 0.1.0-preview.5. The new ids are those the model was trained with, but
    /// vectors made from them do not fit the ones that are stored, and nothing would notice it: such a model needs its passages embedded again.
    /// Three things decide: a <c>ByteLevel</c> step that does not say <c>use_regex</c>, <c>add_prefix_space</c> after another step, and added
    /// tokens with <c>lstrip</c>, <c>rstrip</c>, <c>single_word</c> or <c>normalized</c>. None of the catalog models is one of them. Files that the
    /// previous tokenizer refuses have no stored vectors.
    /// </summary>
    internal static bool KeepsPreviousIds(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || Property(root, "model") is not { } model || Property(model, "type") is not { ValueKind: JsonValueKind.String } type
            || type.GetString() != "BPE") return false;
        var steps = Steps(Property(root, "pre_tokenizer")).ToList();
        // Refused by the previous tokenizer.
        if (steps.Any(step => IsByteLevel(step) && Flag(step, "use_regex"))) return false;
        return steps.Where((step, index) => IsByteLevel(step)
                && (Property(step, "use_regex") is not { ValueKind: JsonValueKind.False } || index > 0 && Flag(step, "add_prefix_space"))).Any()
            || Property(root, "added_tokens") is { ValueKind: JsonValueKind.Array } tokens
                && tokens.EnumerateArray().Any(token => Flag(token, "lstrip") || Flag(token, "rstrip") || Flag(token, "single_word") || Flag(token, "normalized"));

        static JsonElement? Property(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : null;

        static bool Flag(JsonElement element, string name) => Property(element, name) is { ValueKind: JsonValueKind.True };

        static bool IsByteLevel(JsonElement step) => Property(step, "type") is { ValueKind: JsonValueKind.String } name && name.GetString() == "ByteLevel";

        static IEnumerable<JsonElement> Steps(JsonElement? step) =>
            step is not { ValueKind: JsonValueKind.Object } single ? []
            : Property(single, "pretokenizers") is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray().SelectMany(inner => Steps(inner))
            : [single];
    }

    /// <summary>A tokenizer of the engine behind the interface of this product.</summary>
    private sealed class EngineTokenizer(EngineOnnx.IEmbeddingTokenizer tokenizer) : IEmbeddingTokenizer
    {
        public int PadId => tokenizer.PadId;

        public int[] Encode(string text, int maxTokens) => tokenizer.Encode(text, maxTokens);

        public static EngineTokenizer Load(string path)
        {
            try
            {
                // The ids of the previous Unigram tokenizer, which stored vectors were made from. The reference ids differ for some models from
                // Hugging Face in texts with several spaces in a row (never for the catalog models).
                return new EngineTokenizer(EngineOnnx.EmbeddingTokenizer.Load(path, EngineOnnx.EmbeddingTokenizerIds.Preview4));
            }
            catch (EngineEmbeddings.EmbeddingException exception) when (exception.InnerException is { } cause)
            {
                // The callers know the cause (a missing file, damaged JSON, an unsupported type), and its message says more.
                ExceptionDispatchInfo.Throw(cause);
                throw;
            }
        }
    }
}
