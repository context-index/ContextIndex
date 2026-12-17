// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Modules.Chat.Models;

/// <summary>The multimodal projector (llama.cpp <c>mmproj</c>) of a catalog model that reads images: same repository and revision as the model file.</summary>
public sealed record ChatCatalogProjector
{
    public required string FileName { get; init; }
    public required string Sha256 { get; init; }
    public required long SizeBytes { get; init; }
}

/// <summary>
/// A curated chat model: one GGUF file pinned to an exact upstream revision and SHA-256 (the LFS object id Hugging Face reports
/// for the file). Architecture figures (layers, key/value heads, head size) come from the model's <c>config.json</c> and are used
/// for memory estimates only.
/// </summary>
public sealed record ChatCatalogModel
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    /// <summary>Who trained the model (e.g. Alibaba Qwen, Google, Microsoft, IBM).</summary>
    public required string Provider { get; init; }
    /// <summary>Who produced the GGUF quantization when that is not the model provider.</summary>
    public string? QuantizedBy { get; init; }
    public required string Parameters { get; init; }
    public required string Quantization { get; init; }
    public required string Description { get; init; }
    /// <summary>https://huggingface.co/{organization}/{repository}</summary>
    public required string Repository { get; init; }
    /// <summary>Full commit SHA of the repository revision the file is pinned to.</summary>
    public required string Revision { get; init; }
    public required string FileName { get; init; }
    public required string Sha256 { get; init; }
    public required long SizeBytes { get; init; }
    /// <summary>Context length the model was trained for (tokens).</summary>
    public required int ContextLength { get; init; }
    public required string Languages { get; init; }
    public required string License { get; init; }
    public required string LicenseUrl { get; init; }
    /// <summary>The license has terms beyond a standard permissive license such as Apache-2.0, MIT or BSD (shown prominently in the license dialog).</summary>
    public bool SpecialLicenseTerms { get; init; }
    public int Layers { get; init; }
    public int KeyValueHeads { get; init; }
    public int HeadDimension { get; init; }
    /// <summary>Sliding-window attention: window size and share of layers that use it (Gemma 3: 5 of 6 layers, 1024 tokens).</summary>
    public int SlidingWindow { get; init; }
    public double SlidingWindowLayerShare { get; init; }
    /// <summary>Appended to the user turn (models without a reasoning switch; Qwen3 is switched by <see cref="ReasoningSwitch"/>).</summary>
    public string? PromptSuffix { get; init; }
    /// <summary>The model reasons before answering (its thinking can be shown).</summary>
    public bool Reasoning { get; init; }
    /// <summary>Reasoning is switched per request in the prompt (<c>/think</c>, <c>/no_think</c>: Qwen3).</summary>
    public bool ReasoningSwitch { get; init; }
    /// <summary>Function calling in the Hermes/Qwen format (the read-only project tools).</summary>
    public bool Tools { get; init; }
    /// <summary>
    /// The model accepts images through its multimodal projector (<c>mmproj</c>) file: true (it does, as the model card says), false (a text-only
    /// model) or null (unknown; operator entries without the field). The catalog pins the model file only: installed, the model reads images once
    /// its projector file is next to the model file (<see cref="ModelVision.OfInstalled"/>).
    /// </summary>
    public bool? Vision { get; init; }
    /// <summary>Downloaded and verified with the model file; null: the catalog pins the model file only.</summary>
    public ChatCatalogProjector? Projector { get; init; }
    /// <summary>Bytes of everything a download fetches: the model file and its projector.</summary>
    public long DownloadBytes => SizeBytes + (Projector?.SizeBytes ?? 0);
    /// <summary>Sampling while reasoning (Qwen3 thinking mode: temperature 0.6, top-p 0.95, top-k 20).</summary>
    public double? ReasoningTemperature { get; init; }
    public double? ReasoningTopP { get; init; }

    public Runtime.ChatModelCapabilities Capabilities => new(Reasoning, ReasoningSwitch, Tools);
    /// <summary>Repeat the citation rule after the question (<see cref="Rag.PromptBuilder.CitationReminder"/>).</summary>
    public bool CitationReminder { get; init; } = true;
    /// <summary>
    /// Sampling recommended by the model's authors (model card / generation config). <see cref="ChatTemperature"/> is used for general chat
    /// (answers without sources) unless the conversation sets its own temperature; answers with sources keep the configured, lower temperature.
    /// </summary>
    public double? ChatTemperature { get; init; }
    public double? TopP { get; init; }
    public int? TopK { get; init; }
    public double? MinP { get; init; }
    public double? RepeatPenalty { get; init; }
    /// <summary>Recommended first choice.</summary>
    public bool Recommended { get; init; }
    /// <summary>Additional honest remarks (third-party quantization, gated official repository, quality limits).</summary>
    public string? Notes { get; init; }

    public string Ref => "local:" + Id;
    public string DownloadUrl(string? mirrorBaseUrl = null)
    {
        var repository = string.IsNullOrWhiteSpace(mirrorBaseUrl)
            ? Repository
            : mirrorBaseUrl.Trim().TrimEnd('/') + new Uri(Repository).AbsolutePath;
        return $"{repository}/resolve/{Revision}/{FileName}";
    }

    /// <summary>"organization/name".</summary>
    public string RepositoryId => new Uri(Repository).AbsolutePath.Trim('/');
}

/// <summary>Memory estimates for running a GGUF model with llama.cpp.</summary>
public static class ChatModelResources
{
    /// <summary>Compute buffers and runtime overhead (measured: roughly 0.3-0.5 GB for 0.5-4B models at 8k context on the CPU).</summary>
    public const long RuntimeOverheadBytes = 450L * 1024 * 1024;

    /// <summary>Key/value cache bytes for <paramref name="contextLength"/> tokens (f16 cache).</summary>
    public static long KeyValueCacheBytes(ChatCatalogModel model, int contextLength)
    {
        if (model.Layers <= 0 || model.KeyValueHeads <= 0 || model.HeadDimension <= 0) return 0;
        long perLayerPerToken = 2L * model.KeyValueHeads * model.HeadDimension * 2;
        var slidingLayers = model.SlidingWindow > 0 ? (int)Math.Round(model.Layers * model.SlidingWindowLayerShare) : 0;
        var fullLayers = model.Layers - slidingLayers;
        return perLayerPerToken * (fullLayers * (long)contextLength + slidingLayers * (long)Math.Min(contextLength, model.SlidingWindow));
    }

    /// <summary>Estimated memory for weights, cache and buffers.</summary>
    public static long EstimateBytes(ChatCatalogModel model, int contextLength) => model.DownloadBytes + KeyValueCacheBytes(model, contextLength) + RuntimeOverheadBytes;

    /// <summary>Estimate for a model without architecture data (custom downloads): weights + 15 % per 8k context + overhead.</summary>
    public static long EstimateBytes(long fileBytes, int contextLength) =>
        fileBytes + (long)(fileBytes * 0.15 * contextLength / 8192.0) + RuntimeOverheadBytes;

    /// <summary>
    /// The part of <see cref="RuntimeOverheadBytes"/> that every parallel generation needs again: each one creates its own context with its own
    /// compute buffers (and its own key/value cache).
    /// </summary>
    public const long PerContextBufferBytes = 300L * 1024 * 1024;

    /// <summary>The part of <see cref="RuntimeOverheadBytes"/> needed once per loaded model.</summary>
    public const long BaseOverheadBytes = RuntimeOverheadBytes - PerContextBufferBytes;

    /// <summary>Memory of one parallel chat: its key/value cache for the context length and its compute buffers.</summary>
    public static long SlotBytes(long keyValueCacheBytes) => keyValueCacheBytes + PerContextBufferBytes;

    /// <summary>Weights once, plus <paramref name="slots"/> × (cache + buffers); one slot equals <see cref="EstimateBytes(ChatCatalogModel, int)"/>.</summary>
    public static long EstimateBytes(long weightBytes, long keyValueCacheBytes, int slots) =>
        weightBytes + BaseOverheadBytes + Math.Max(1, slots) * SlotBytes(keyValueCacheBytes);
}

/// <summary>
/// The built-in model catalog. Revisions, file sizes and SHA-256 checksums were resolved from the Hugging Face API
/// (<c>/api/models/{repo}</c> and <c>/api/models/{repo}/tree/{revision}</c>) and are verified after every download; licenses were
/// checked on the model cards. All models run on the CPU through llama.cpp (no GPU required).
/// </summary>
public static class ChatModelCatalog
{
    private const string GraniteLanguages = "English, German, Spanish, French, Japanese, Portuguese, Arabic, Czech, Italian, Korean, Dutch, Chinese";

    public static readonly IReadOnlyList<ChatCatalogModel> Models =
    [
        new()
        {
            Id = "qwen3-4b-q4km", DisplayName = "Qwen3 4B (Q4_K_M)", Provider = "Alibaba Qwen", Parameters = "4.0B", Quantization = "Q4_K_M",
            Description = "Strong multilingual reasoning and instruction following for its size; good default on CPUs with 16 GB RAM.",
            Repository = "https://huggingface.co/Qwen/Qwen3-4B-GGUF", Revision = "bc640142c66e1fdd12af0bd68f40445458f3869b",
            FileName = "Qwen3-4B-Q4_K_M.gguf", Sha256 = "7485fe6f11af29433bc51cab58009521f205840f5b4ae3a32fa7f92e8534fdf5", SizeBytes = 2_497_280_256,
            ContextLength = 32768, Languages = "119 languages and dialects (incl. English and German)",
            Vision = false,
            License = "Apache-2.0", LicenseUrl = "https://huggingface.co/Qwen/Qwen3-4B/blob/main/LICENSE",
            Layers = 36, KeyValueHeads = 8, HeadDimension = 128, Recommended = true, Reasoning = true, ReasoningSwitch = true, Tools = true,
            // Qwen3 model card, non-thinking mode: temperature 0.7, top-p 0.8, top-k 20, min-p 0; thinking mode: 0.6, 0.95, 20, 0.
            ChatTemperature = 0.7, TopP = 0.8, TopK = 20, MinP = 0, RepeatPenalty = 1.05, ReasoningTemperature = 0.6, ReasoningTopP = 0.95,
            Notes = "Hybrid thinking model: thinking stays off (/no_think) unless a conversation turns on \"Think\"; then the thinking is shown in its own panel, never in the answer. Calls the read-only project tools itself.",
        },
        new()
        {
            Id = "qwen3-8b-q4km", DisplayName = "Qwen3 8B (Q4_K_M)", Provider = "Alibaba Qwen", Parameters = "8.2B", Quantization = "Q4_K_M",
            Description = "The stronger thinking model: noticeably better reasoning, code and multilingual answers than the 4B model; for CPUs with 16 GB RAM or more (about half the speed of the 4B model).",
            Repository = "https://huggingface.co/Qwen/Qwen3-8B-GGUF", Revision = "7c41481f57cb95916b40956ab2f0b139b296d974",
            FileName = "Qwen3-8B-Q4_K_M.gguf", Sha256 = "d98cdcbd03e17ce47681435b5150e34c1417f50b5c0019dd560e4882c5745785", SizeBytes = 5_027_783_488,
            ContextLength = 32768, Languages = "119 languages and dialects (incl. English and German)",
            Vision = false,
            License = "Apache-2.0", LicenseUrl = "https://huggingface.co/Qwen/Qwen3-8B/blob/main/LICENSE",
            // config.json: 36 layers, 8 key/value heads, head size 128.
            Layers = 36, KeyValueHeads = 8, HeadDimension = 128, Reasoning = true, ReasoningSwitch = true, Tools = true,
            // Qwen3 model card, non-thinking mode: temperature 0.7, top-p 0.8, top-k 20, min-p 0; thinking mode: 0.6, 0.95, 20, 0.
            ChatTemperature = 0.7, TopP = 0.8, TopK = 20, MinP = 0, RepeatPenalty = 1.05, ReasoningTemperature = 0.6, ReasoningTopP = 0.95,
            Notes = "Hybrid thinking model like Qwen3 4B (thinking with \"Think\", otherwise /no_think). About 6.2 GB of memory at 8k context.",
        },
        new()
        {
            Id = "qwen3-1.7b-q8", DisplayName = "Qwen3 1.7B (Q8_0)", Provider = "Alibaba Qwen", Parameters = "1.7B", Quantization = "Q8_0",
            Description = "The fast thinking model: small enough for modest CPUs and quick answers, with visible reasoning; weaker than the 4B and 8B models on hard questions.",
            Repository = "https://huggingface.co/Qwen/Qwen3-1.7B-GGUF", Revision = "90862c4b9d2787eaed51d12237eafdfe7c5f6077",
            FileName = "Qwen3-1.7B-Q8_0.gguf", Sha256 = "061b54daade076b5d3362dac252678d17da8c68f07560be70818cace6590cb1a", SizeBytes = 1_834_426_016,
            ContextLength = 32768, Languages = "119 languages and dialects (incl. English and German)",
            Vision = false,
            License = "Apache-2.0", LicenseUrl = "https://huggingface.co/Qwen/Qwen3-1.7B/blob/main/LICENSE",
            // config.json: 28 layers, 8 key/value heads, head size 128.
            Layers = 28, KeyValueHeads = 8, HeadDimension = 128, Reasoning = true, ReasoningSwitch = true, Tools = true,
            ChatTemperature = 0.7, TopP = 0.8, TopK = 20, MinP = 0, RepeatPenalty = 1.05, ReasoningTemperature = 0.6, ReasoningTopP = 0.95,
            Notes = "Qwen publishes this size only as Q8_0 (no official Q4_K_M), so the file is larger than a 4-bit quantization of the same model. Hybrid thinking model like Qwen3 4B.",
        },
        new()
        {
            Id = "gemma-3-4b-it-q4km", DisplayName = "Gemma 3 4B IT (Q4_K_M)", Provider = "Google", QuantizedBy = "ggml-org (llama.cpp)",
            Parameters = "3.9B", Quantization = "Q4_K_M",
            Description = "Google's multilingual instruction model with a long context window; text-only use (the vision projector is not downloaded).",
            Repository = "https://huggingface.co/ggml-org/gemma-3-4b-it-GGUF", Revision = "d0976223747697cb51e056d85c532013931fe52e",
            FileName = "gemma-3-4b-it-Q4_K_M.gguf", Sha256 = "882e8d2db44dc554fb0ea5077cb7e4bc49e7342a1f0da57901c0802ea21a0863", SizeBytes = 2_489_757_856,
            ContextLength = 131072, Languages = "over 140 languages",
            // Gemma 3 reads images with its SigLIP projector (mmproj-model-f16.gguf in the same repository; the catalog pins the model file only).
            Vision = true,
            License = "Gemma Terms of Use", LicenseUrl = "https://ai.google.dev/gemma/terms", SpecialLicenseTerms = true,
            Layers = 34, KeyValueHeads = 4, HeadDimension = 256, SlidingWindow = 1024, SlidingWindowLayerShare = 5.0 / 6,
            // Gemma 3 generation config: temperature 1.0, top-k 64, top-p 0.95 (slightly cooler for the 4-bit quantization).
            ChatTemperature = 0.8, TopP = 0.95, TopK = 64, MinP = 0.0, RepeatPenalty = 1.0,
            Notes = "Google's own GGUF repository (google/gemma-3-4b-it-qat-q4_0-gguf) is gated: it needs a Hugging Face login, accepting the terms " +
                    "and an access token. This pinned file is the llama.cpp project's conversion of the same weights; the Gemma Terms of Use and the " +
                    "Prohibited Use Policy apply either way.",
        },
        new()
        {
            Id = "phi-4-mini-instruct-q4km", DisplayName = "Phi-4-mini-instruct (Q4_K_M)", Provider = "Microsoft", QuantizedBy = "Unsloth",
            Parameters = "3.8B", Quantization = "Q4_K_M",
            Description = "Microsoft's compact instruction model, strong at reasoning, code and English; MIT licensed.",
            Repository = "https://huggingface.co/unsloth/Phi-4-mini-instruct-GGUF", Revision = "78eb92a46fc37e6b524df991ed9aca9bc6aa7b80",
            FileName = "Phi-4-mini-instruct-Q4_K_M.gguf", Sha256 = "88c00229914083cd112853aab84ed51b87bdf6b9ce42f532d8c85c7c63b1730a", SizeBytes = 2_491_874_272,
            ContextLength = 131072,
            Vision = false,
            Languages = "23 languages (Arabic, Chinese, Czech, Danish, Dutch, English, Finnish, French, German, Hebrew, Hungarian, Italian, Japanese, Korean, " +
                        "Norwegian, Polish, Portuguese, Russian, Spanish, Swedish, Thai, Turkish, Ukrainian)",
            License = "MIT", LicenseUrl = "https://huggingface.co/microsoft/Phi-4-mini-instruct/blob/main/LICENSE",
            Layers = 32, KeyValueHeads = 8, HeadDimension = 128, ChatTemperature = 0.6, TopP = 0.9, TopK = 40, MinP = 0.05, RepeatPenalty = 1.05,
            Notes = "Microsoft publishes no GGUF files of this model; this is Unsloth's quantization (with the corrected chat template).",
        },
        new()
        {
            Id = "granite-4.0-micro-q4km", DisplayName = "IBM Granite 4.0 Micro 3B (Q4_K_M)", Provider = "IBM", Parameters = "3B", Quantization = "Q4_K_M",
            Description = "IBM's enterprise-oriented 3B instruction model (dense transformer) for RAG, summarization and tool-free Q&A.",
            Repository = "https://huggingface.co/ibm-granite/granite-4.0-micro-GGUF", Revision = "55cded3dcb8ab9f0fdd5373f4e960ffb7fda1c61",
            FileName = "granite-4.0-micro-Q4_K_M.gguf", Sha256 = "97c417dcc0534b0737c74016fb2af083cb17c3b51eaac621192d23961b7024eb", SizeBytes = 2_099_502_528,
            ContextLength = 131072, Languages = GraniteLanguages,
            Vision = false,
            License = "Apache-2.0", LicenseUrl = "https://huggingface.co/ibm-granite/granite-4.0-micro/blob/main/LICENSE",
            Layers = 40, KeyValueHeads = 8, HeadDimension = 64, ChatTemperature = 0.6, TopP = 0.9, TopK = 40, MinP = 0.05, RepeatPenalty = 1.1,
            PromptSuffix = " Write the whole answer in {language}, even when the sources are in English. Give 3 to 5 short points, about 80 to 150 words in total (not longer, not shorter). Use only the files, functions and code that appear in the sources and cite them like [P1]; leave out anything the sources do not show. Start with one direct sentence, never repeat a sentence, do not apologise, and end with a complete sentence.",
        },
        new()
        {
            Id = "granite-3.3-2b-instruct-q4km", DisplayName = "IBM Granite 3.3 2B Instruct (Q4_K_M)", Provider = "IBM", Parameters = "2.5B", Quantization = "Q4_K_M",
            Description = "Smaller IBM Granite model: quicker on modest CPUs, long context window.",
            Repository = "https://huggingface.co/ibm-granite/granite-3.3-2b-instruct-GGUF", Revision = "7cdf86ccd1f1bb3491c9b7017b033f2e51367397",
            FileName = "granite-3.3-2b-instruct-Q4_K_M.gguf", Sha256 = "ac71e9e32c0bea919b409c5918f69ca74339854b0319c5065e4e9fb6d95c4852", SizeBytes = 1_545_303_328,
            ContextLength = 131072, Languages = GraniteLanguages,
            Vision = false,
            License = "Apache-2.0", LicenseUrl = "https://huggingface.co/ibm-granite/granite-3.3-2b-instruct/blob/main/LICENSE",
            Layers = 40, KeyValueHeads = 8, HeadDimension = 64, ChatTemperature = 0.6, TopP = 0.9, TopK = 40, MinP = 0.05,
            // The 2B model repeats itself in languages it saw less (Greek: a loop) and rambles in others (Turkish): a slightly stronger repetition
            // penalty and explicit answer rules appended to the question: the reply language by name ({language}), length, and only what the sources show.
            RepeatPenalty = 1.1,
            PromptSuffix = " Write the whole answer in {language}, even when the sources are in English. Give 3 to 5 short points, about 80 to 150 words in total (not longer, not shorter). Use only the files, functions and code that appear in the sources and cite them like [P1]; leave out anything the sources do not show. Start with one direct sentence, never repeat a sentence, do not apologise, and end with a complete sentence.",
        },
        new()
        {
            Id = "qwen2.5-0.5b-instruct-q4km", DisplayName = "Qwen2.5 0.5B Instruct (Q4_K_M)", Provider = "Alibaba Qwen", Parameters = "0.5B", Quantization = "Q4_K_M",
            Description = "Tiny and fast (about 0.5 GB): for low-end machines, quick trials and tests. Answers are noticeably weaker than those of the 2-4B models.",
            Repository = "https://huggingface.co/Qwen/Qwen2.5-0.5B-Instruct-GGUF", Revision = "9217f5db79a29953eb74d5343926648285ec7e67",
            FileName = "qwen2.5-0.5b-instruct-q4_k_m.gguf", Sha256 = "74a4da8c9fdbcd15bd1f6d01d621410d31c6fc00986f5eb687824e7b93d7a9db", SizeBytes = 491_400_032,
            ContextLength = 32768, Languages = "over 29 languages (incl. English and German)",
            Vision = false,
            License = "Apache-2.0", LicenseUrl = "https://huggingface.co/Qwen/Qwen2.5-0.5B-Instruct/blob/main/LICENSE",
            Layers = 24, KeyValueHeads = 2, HeadDimension = 64, Tools = true,
            // Qwen2.5 generation config: temperature 0.7, top-p 0.8, top-k 20, repetition penalty 1.05. The tiny model drifts easily: cooler, and a
            // stronger repetition penalty (with 1.05 it repeated whole list items at low temperatures - measured).
            ChatTemperature = 0.5, TopP = 0.8, TopK = 20, MinP = 0.05, RepeatPenalty = 1.1,
            // With the reminder the 0.5B model answers with bare citation markers only (measured); without it, it writes sentences.
            CitationReminder = false,
        },
        new()
        {
            Id = "qwen3-vl-2b-instruct-q4km", DisplayName = "Qwen3-VL 2B Instruct (Q4_K_M)", Provider = "Alibaba Qwen", Parameters = "2B", Quantization = "Q4_K_M",
            Description = "Reads images: screenshots, diagrams and photos attached to a question. The small vision model, for PCs with 8 GB RAM or more.",
            Repository = "https://huggingface.co/Qwen/Qwen3-VL-2B-Instruct-GGUF", Revision = "52d6c8ffea26cc873ac5ad116f8631268d7eb503",
            FileName = "Qwen3VL-2B-Instruct-Q4_K_M.gguf", Sha256 = "089d75c52f4b7ffc56ba998ffc50aae89fcafc755f9e7208aacca281dca6c2ae", SizeBytes = 1_107_409_952,
            ContextLength = 32768, Languages = "over 29 languages (incl. English, German and Arabic)",
            Vision = true,
            Projector = new() { FileName = "mmproj-Qwen3VL-2B-Instruct-Q8_0.gguf", Sha256 = "f9a68fabba69c3b81e153367b2c7521030b0fa8bb0de400c9599c8e6725f9c82", SizeBytes = 445_053_216 },
            License = "Apache-2.0", LicenseUrl = "https://huggingface.co/Qwen/Qwen3-VL-2B-Instruct/blob/main/LICENSE",
            // config.json (text_config): 28 layers, 8 key/value heads, head size 128.
            Layers = 28, KeyValueHeads = 8, HeadDimension = 128,
            // Generation config: temperature 0.7, top-p 0.8, top-k 20, repetition penalty 1.0.
            ChatTemperature = 0.7, TopP = 0.8, TopK = 20, MinP = 0, RepeatPenalty = 1.05,
            Notes = "The download includes the image projector (mmproj). On the CPU one image takes a while to read.",
        },
        new()
        {
            Id = "qwen3-vl-8b-instruct-q4km", DisplayName = "Qwen3-VL 8B Instruct (Q4_K_M)", Provider = "Alibaba Qwen", Parameters = "8B", Quantization = "Q4_K_M",
            Description = "Reads images, with noticeably better reading of text, diagrams and details than the 2B model; for PCs with 16 GB RAM or a GPU with 8 GB.",
            Repository = "https://huggingface.co/Qwen/Qwen3-VL-8B-Instruct-GGUF", Revision = "f982a07559d4a2f6c8744d840bf6fccab30eea96",
            FileName = "Qwen3VL-8B-Instruct-Q4_K_M.gguf", Sha256 = "67d1659bfe71b89d50b45a4ad1a9e5b997e5bb16ce5da66a6a6167abd569e9e2", SizeBytes = 5_027_784_800,
            ContextLength = 32768, Languages = "over 29 languages (incl. English, German and Arabic)",
            Vision = true,
            Projector = new() { FileName = "mmproj-Qwen3VL-8B-Instruct-Q8_0.gguf", Sha256 = "c6ba85508d82f42590e6eb77d5340369ab6fecf107a7561d809523d8aa5f3bfd", SizeBytes = 752_289_728 },
            License = "Apache-2.0", LicenseUrl = "https://huggingface.co/Qwen/Qwen3-VL-8B-Instruct/blob/main/LICENSE",
            // config.json (text_config): 36 layers, 8 key/value heads, head size 128.
            Layers = 36, KeyValueHeads = 8, HeadDimension = 128,
            // Generation config: temperature 0.7, top-p 0.8, top-k 20, repetition penalty 1.0.
            ChatTemperature = 0.7, TopP = 0.8, TopK = 20, MinP = 0, RepeatPenalty = 1.05,
            Notes = "The download includes the image projector (mmproj). About 7 GB of memory at 8k context.",
        },
    ];

    public static ChatCatalogModel? Find(string? id, IEnumerable<ChatCatalogModel>? additional = null) =>
        Models.Concat(additional ?? []).FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Lowercase directory-safe id: letters, digits, '.', '-' and '_' (at most 80 characters).</summary>
    public static string SafeId(string value)
    {
        var chars = value.Trim().ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '-').ToArray();
        var id = new string(chars).Trim('.', '-');
        while (id.Contains("--", StringComparison.Ordinal)) id = id.Replace("--", "-", StringComparison.Ordinal);
        if (id.Length > 80) id = id[..80].Trim('.', '-');
        return id.Length == 0 ? "model" : id;
    }
}
