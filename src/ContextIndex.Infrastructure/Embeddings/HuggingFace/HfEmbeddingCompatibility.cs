// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>Outcome of one compatibility check.</summary>
public enum HfCheckLevel
{
    /// <summary>Checked and fine.</summary>
    Ok = 0,
    /// <summary>A fact worth knowing (no action needed).</summary>
    Info = 1,
    /// <summary>Not determined before the download; the trial inference after the installation decides.</summary>
    Unknown = 2,
    /// <summary>Works, with a caveat (slower, more memory, guessed setting).</summary>
    Warning = 3,
    /// <summary>The model cannot run with the built-in provider (the download is refused).</summary>
    Blocked = 4,
}

/// <summary>
/// One check of a model file: a stable code (the UI's resource key is <c>HfEmbCheck_{Code}_{Level}</c>), its outcome and the values of
/// its message. <see cref="Message"/> is the English text for the HTTP API and the CLI.
/// </summary>
public sealed record HfCheck(string Code, HfCheckLevel Level, IReadOnlyList<string> Args, string Message);

/// <summary>The compatibility of one ONNX file of a repository with the built-in provider on this machine.</summary>
public sealed record HfCompatibility
{
    public required string Repository { get; init; }
    public required string Commit { get; init; }
    public required string Path { get; init; }
    public required string Precision { get; init; }
    public IReadOnlyList<HfCheck> Checks { get; init; } = [];
    /// <summary>The graph's declarations (null when they could not be read before the download).</summary>
    public OnnxModelInfo? Onnx { get; init; }
    /// <summary>cpu or gpu: where the file runs best.</summary>
    public string Device { get; init; } = "cpu";
    /// <summary>Estimated memory while embedding (weights plus activations of the parallel workers).</summary>
    public long MemoryBytes { get; init; }
    public long DownloadBytes { get; init; }
    public EmbeddingPooling Pooling { get; init; } = EmbeddingPooling.Auto;
    public int? Dimensions { get; init; }
    public int MaxTokens { get; init; } = 512;
    public bool Compatible => Checks.All(c => c.Level != HfCheckLevel.Blocked);
    public bool HasWarnings => Checks.Any(c => c.Level is HfCheckLevel.Warning or HfCheckLevel.Unknown);
    /// <summary>The reasons the file cannot be used (English), empty when it can.</summary>
    public IReadOnlyList<string> BlockingReasons => Checks.Where(c => c.Level == HfCheckLevel.Blocked).Select(c => c.Message).ToList();
}

/// <summary>The facts of this machine the check needs (injected in tests).</summary>
public sealed record HfMachine(long AvailableMemoryBytes, long? FreeDiskBytes, Architecture Architecture, bool Avx2, bool Avx512, bool Vnni, long MaxDownloadBytes)
{
    public static HfMachine Current(string modelsDirectory, long maxDownloadBytes)
    {
        long? free = null;
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(modelsDirectory))!);
            if (drive.IsReady) free = drive.AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            // Unknown drive (network share, container mount): the download reports a full disk itself.
        }
        return new HfMachine(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes, free, RuntimeInformation.ProcessArchitecture,
            System.Runtime.Intrinsics.X86.Avx2.IsSupported, Avx512F.IsSupported, Avx10v1.IsSupported || AvxVnni.IsSupported, maxDownloadBytes);
    }
}

/// <summary>
/// The rules that decide whether an ONNX file of a Hugging Face repository runs with the built-in provider (<see cref="OnnxEmbeddingProvider"/>):
/// honest and specific, every check says what was found and where. Blocked: wrong inputs or outputs, an unsupported tokenizer or pooling, a
/// Dense projection outside the graph, custom operator domains, no checksum, too large for the disk, the download limit or the memory. Unknown
/// (warned): what could not be read before the download - the trial inference after the installation settles it.
/// </summary>
public static class HfEmbeddingCompatibility
{
    /// <summary>Tokenizer models the provider implements (<see cref="EmbeddingTokenizer"/>).</summary>
    public static IReadOnlySet<string> SupportedTokenizers => EmbeddingTokenizer.SupportedModelTypes;

    /// <summary>Inputs the provider feeds (plus the key/value cache of decoder exports).</summary>
    public static readonly IReadOnlySet<string> SupportedInputs = new HashSet<string>(StringComparer.Ordinal) { "input_ids", "attention_mask", "token_type_ids", "position_ids" };

    /// <summary>Default-domain operator sets verified with the bundled ONNX Runtime builds (CPU and DirectML); newer ones are warned.</summary>
    public const long MaxVerifiedOpset = 23;

    /// <summary>Operator domains ONNX Runtime implements without extensions.</summary>
    public static readonly IReadOnlySet<string> KnownDomains = new HashSet<string>(StringComparer.Ordinal) { "", "ai.onnx", "ai.onnx.ml", "com.microsoft", "com.microsoft.nchwc", "ai.onnx.preview.training" };

    public static HfCompatibility Evaluate(HfEmbeddingRepository repository, HfOnnxVariant variant, OnnxModelInfo? onnx, HfMachine machine, int parallelism)
    {
        var checks = new List<HfCheck>();
        void Add(string code, HfCheckLevel level, string message, params string[] args) => checks.Add(new HfCheck(code, level, args, message));

        // Access and integrity.
        if (!repository.HasAccess) Add("access", HfCheckLevel.Blocked, $"The repository is gated: accept its terms on Hugging Face and store an access token.", repository.Id);
        if (variant.Problem == "not-model-file")
            Add("file", HfCheckLevel.Blocked, $"'{variant.Path}' is not a sentence embedding export (expected model*.onnx in the repository root or onnx/).", variant.Path);
        else if (variant.Problem == "invalid-name")
            Add("file-name", HfCheckLevel.Blocked, $"An external data file of '{variant.Path}' has a name that cannot be stored safely.", variant.Path);
        if (variant.Problem == "no-checksum" || !variant.ExternalData.All(f => f.Verifiable))
            Add("checksum", HfCheckLevel.Blocked, "Hugging Face reports no checksum for a file: it cannot be verified.", variant.Path);
        else if (variant.Sha256 is not null && variant.ExternalData.All(f => f.Sha256 is not null))
            Add("checksum", HfCheckLevel.Ok, "SHA-256 of every file from the Hugging Face LFS metadata; verified after the download.");
        else Add("checksum-git", HfCheckLevel.Ok, "Small files outside LFS are verified by their git blob SHA-1; LFS files by SHA-256.");

        // The graph: inputs, outputs, operator sets, external data.
        var hasSentenceOutput = false;
        var hasTokenOutput = false;
        if (onnx?.RequiredInputs is { } inputs)
        {
            var unsupported = inputs.Where(i => !SupportedInputs.Contains(i.Name) && !i.Name.StartsWith("past_key_values.", StringComparison.Ordinal)).Select(i => i.Name).ToList();
            if (!onnx.Complete && onnx.IrVersion < 4 && unsupported.Count > 0)
                Add("inputs-legacy", HfCheckLevel.Unknown, "An old export (IR version < 4) lists its weights as inputs; the inputs are checked at the trial inference.");
            else if (unsupported.Count > 0)
                Add("inputs", HfCheckLevel.Blocked, $"Unsupported model inputs: {string.Join(", ", unsupported.Take(5))} (supported: input_ids, attention_mask, token_type_ids, position_ids).",
                    string.Join(", ", unsupported.Take(5)));
            else if (inputs.All(i => i.Name != "input_ids"))
                Add("inputs-missing", HfCheckLevel.Blocked, "The model has no input_ids input.");
            else Add("inputs", HfCheckLevel.Ok, $"Inputs: {string.Join(", ", inputs.Where(i => !i.Name.StartsWith("past_key_values.", StringComparison.Ordinal)).Select(i => i.Name))}.",
                string.Join(", ", inputs.Where(i => !i.Name.StartsWith("past_key_values.", StringComparison.Ordinal)).Select(i => i.Name)));
        }
        else Add("inputs", HfCheckLevel.Unknown, "The inputs could not be read before the download; the trial inference checks them.");
        if (onnx?.Outputs is { } outputs)
        {
            hasSentenceOutput = outputs.Any(o => o.Name == "sentence_embedding");
            hasTokenOutput = outputs.Any(o => o.Name is "last_hidden_state" or "token_embeddings");
            var names = string.Join(", ", outputs.Select(o => o.Name).Take(6));
            if (hasSentenceOutput || hasTokenOutput) Add("outputs", HfCheckLevel.Ok, $"Outputs: {names}.", names);
            else Add("outputs", HfCheckLevel.Blocked, $"No embedding output (last_hidden_state, token_embeddings or sentence_embedding); the model has: {names}.", names);
        }
        else Add("outputs", HfCheckLevel.Unknown, "The outputs could not be read before the download; the trial inference checks them.");
        if (onnx is not null)
        {
            var custom = onnx.Opsets.Keys.Where(d => !KnownDomains.Contains(d)).ToList();
            var opset = onnx.DefaultOpset;
            if (custom.Count > 0)
                Add("opset-domain", HfCheckLevel.Blocked, $"Custom operator domains need ONNX Runtime extensions: {string.Join(", ", custom.Take(3))}.", string.Join(", ", custom.Take(3)));
            else if (opset is > MaxVerifiedOpset)
                Add("opset", HfCheckLevel.Warning, $"Operator set {opset} is newer than the verified {MaxVerifiedOpset}; the trial inference shows whether this ONNX Runtime supports it.",
                    opset.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), MaxVerifiedOpset.ToString(System.Globalization.CultureInfo.InvariantCulture));
            else if (opset is { } version)
                Add("opset", HfCheckLevel.Ok, $"Operator set {version} (IR version {onnx.IrVersion}).", version.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    onnx.IrVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
            else Add("opset", HfCheckLevel.Unknown, "The operator set could not be read before the download; the trial inference checks it.");
            if (onnx.ExternalDataFiles is { } external)
            {
                var folder = variant.Path.Contains('/') ? variant.Path[..(variant.Path.LastIndexOf('/') + 1)] : "";
                var missing = external.Where(f => !HfEmbeddingManifest.IsPlainFileName(f) || variant.ExternalData.All(d => d.Path != folder + f)).ToList();
                if (missing.Count > 0)
                    Add("external-data", HfCheckLevel.Blocked, $"The graph needs weight files that are not next to it in the repository: {string.Join(", ", missing.Take(3))}.",
                        string.Join(", ", missing.Take(3)));
            }
        }
        else Add("opset", HfCheckLevel.Unknown, "The operator set could not be read before the download; the trial inference checks it.");

        // Tokenizer.
        if (repository.Tokenizer is null) Add("tokenizer-missing", HfCheckLevel.Blocked, "The repository has no tokenizer.json (root or onnx/).");
        else if (repository.TokenizerType is null)
            Add("tokenizer", HfCheckLevel.Unknown, "The tokenizer type could not be read; the trial inference checks it.");
        else if (!SupportedTokenizers.Contains(repository.TokenizerType))
            Add("tokenizer", HfCheckLevel.Blocked, $"Tokenizer {repository.TokenizerType} is not supported (supported: {string.Join(", ", SupportedTokenizers.Order(StringComparer.Ordinal))}).",
                repository.TokenizerType, string.Join(", ", SupportedTokenizers.Order(StringComparer.Ordinal)));
        else Add("tokenizer", repository.TokenizerTypeSource == "tokenizer_config.json" ? HfCheckLevel.Warning : HfCheckLevel.Ok,
            repository.TokenizerTypeSource == "tokenizer_config.json"
                ? $"Tokenizer {repository.TokenizerType}, derived from the tokenizer class in tokenizer_config.json."
                : $"Tokenizer {repository.TokenizerType} ({repository.TokenizerTypeSource}).",
            repository.TokenizerType, repository.TokenizerTypeSource ?? "");

        // Pooling, Dense layers and normalization.
        var pooling = EmbeddingPooling.Auto;
        var modes = repository.PoolingModes;
        if (repository.DenseLayers > 0 && !hasSentenceOutput)
            Add("pooling-dense", onnx?.Outputs is null ? HfCheckLevel.Warning : HfCheckLevel.Blocked,
                onnx?.Outputs is null
                    ? "The model has a Dense projection after the pooling; it is only used when the ONNX graph includes it (sentence_embedding output), which is checked at the trial inference."
                    : "The model has a Dense projection after the pooling that this ONNX export does not include: its vectors would differ from the model's.");
        else if (hasSentenceOutput)
        {
            pooling = EmbeddingPooling.SentenceEmbedding;
            Add("pooling-graph", HfCheckLevel.Ok, "Pooling inside the graph (sentence_embedding output).");
        }
        else if (modes.Count == 1 && modes[0] is "mean" or "cls" or "lasttoken")
        {
            pooling = modes[0] switch { "cls" => EmbeddingPooling.Cls, "lasttoken" => EmbeddingPooling.LastToken, _ => EmbeddingPooling.Mean };
            Add("pooling", HfCheckLevel.Ok, $"Pooling: {modes[0]} ({repository.PoolingSource ?? "1_Pooling/config.json"}).", modes[0],
                repository.PoolingSource ?? "1_Pooling/config.json");
        }
        else if (modes.Count > 0)
            Add("pooling", HfCheckLevel.Blocked, $"Unsupported pooling: {string.Join(" + ", modes)} (supported: mean, cls, lasttoken).", string.Join(" + ", modes));
        else
        {
            pooling = EmbeddingPooling.Mean;
            Add("pooling-none", HfCheckLevel.Warning, "No pooling configuration (no sentence-transformers files): mean pooling is assumed. Check the model card.");
        }
        Add(repository.Normalize ? "normalize-model" : "normalize", HfCheckLevel.Info, repository.Normalize
            ? "The model normalizes its vectors; ContextIndex L2-normalizes every vector as well."
            : "ContextIndex L2-normalizes every vector (cosine similarity); the ranking is unchanged for models without normalization.");

        // Dimensions, sequence length, prefixes.
        if (repository.Dimensions is { } dimensions)
            Add("dimensions", HfCheckLevel.Ok, $"{dimensions} dimensions ({repository.DimensionsSource}).", dimensions.ToString(System.Globalization.CultureInfo.InvariantCulture),
                repository.DimensionsSource ?? "");
        else Add("dimensions", HfCheckLevel.Unknown, "The vector size is not declared; the trial inference determines it.");
        var maxTokens = repository.MaxSequenceLength is { } max ? Math.Clamp(max, 16, 32768) : 512;
        if (repository.MaxSequenceLength is not null)
            Add("max-tokens", HfCheckLevel.Ok, $"At most {maxTokens} input tokens ({repository.MaxSequenceLengthSource}).", maxTokens.ToString(System.Globalization.CultureInfo.InvariantCulture),
                repository.MaxSequenceLengthSource ?? "");
        else Add("max-tokens", HfCheckLevel.Warning, "The maximum input length is not declared: 512 tokens are assumed.");
        if (repository.PrefixSource is null)
            Add("prefixes-none", HfCheckLevel.Info, "No query or passage prefixes are declared; check the model card (they can be set in the embedding profile).");
        else Add(repository.PrefixSource == "family" ? "prefixes-family" : "prefixes", repository.PrefixSource == "family" ? HfCheckLevel.Warning : HfCheckLevel.Ok,
            repository.PrefixSource == "family"
                ? $"Prefixes of the model family: query \"{repository.QueryPrefix}\", passage \"{repository.PassagePrefix}\" (editable in the profile)."
                : $"Prefixes from config_sentence_transformers.json: query \"{repository.QueryPrefix}\", passage \"{repository.PassagePrefix}\".",
            repository.QueryPrefix ?? "", repository.PassagePrefix ?? "");

        // Size, disk, memory, device.
        var download = variant.TotalBytes + (repository.Tokenizer?.SizeBytes ?? 0);
        if (download > machine.MaxDownloadBytes)
            Add("size", HfCheckLevel.Blocked, $"The download is {Bytes(download)}; at most {Bytes(machine.MaxDownloadBytes)} are allowed.", Bytes(download), Bytes(machine.MaxDownloadBytes));
        if (machine.FreeDiskBytes is { } free && free < download + 512L * 1024 * 1024)
            Add("disk", HfCheckLevel.Blocked, $"Not enough free disk space: {Bytes(download + 512L * 1024 * 1024)} needed, {Bytes(free)} available.",
                Bytes(download + 512L * 1024 * 1024), Bytes(free));
        var memory = EstimateMemory(variant, maxTokens, repository.Dimensions ?? 1024, parallelism);
        if (memory > machine.AvailableMemoryBytes)
            Add("memory", HfCheckLevel.Blocked, $"About {Bytes(memory)} of memory needed while embedding, {Bytes(machine.AvailableMemoryBytes)} available.", Bytes(memory), Bytes(machine.AvailableMemoryBytes));
        else if (memory > machine.AvailableMemoryBytes * 0.6)
            Add("memory", HfCheckLevel.Warning, $"About {Bytes(memory)} of memory needed while embedding, {Bytes(machine.AvailableMemoryBytes)} available: little room for other work.",
                Bytes(memory), Bytes(machine.AvailableMemoryBytes));
        else Add("memory", HfCheckLevel.Ok, $"About {Bytes(memory)} of memory needed while embedding ({Bytes(machine.AvailableMemoryBytes)} available).", Bytes(memory), Bytes(machine.AvailableMemoryBytes));
        var device = variant.Precision is "fp16" or "q4f16" ? "gpu" : "cpu";
        switch (variant.Precision, variant.Optimization)
        {
            case (_, "O4"):
                Add("device-o4", HfCheckLevel.Warning, "Optimum level O4: half precision with GPU fusions; on the CPU it may be slow or fail to load. Prefer model.onnx or an int8 file for the CPU.");
                break;
            case ("fp16" or "q4f16", _):
                Add("device-fp16", HfCheckLevel.Info, "Half precision: suited to the GPU (DirectML on Windows); on the CPU it runs, but slower than fp32 or int8.");
                break;
            case ("int8" or "uint8", "arm64") when machine.Architecture != Architecture.Arm64:
                Add("device-arm64", HfCheckLevel.Warning, "Quantized for ARM64 processors; this server is x64: it runs, possibly slower or less accurate. Prefer an AVX2 or AVX-512 file.");
                break;
            case ("int8" or "uint8", { } isa) when isa.Contains("avx512", StringComparison.Ordinal) && (!machine.Avx512 || (isa.Contains("vnni", StringComparison.Ordinal) && !machine.Vnni)):
                Add("device-isa", HfCheckLevel.Warning, $"Quantized for {isa.Replace('_', ' ').ToUpperInvariant()}; this CPU lacks it: it runs, possibly slower. Prefer the AVX2 file.", isa.Replace('_', ' ').ToUpperInvariant());
                break;
            case ("int8" or "uint8", "avx2") when !machine.Avx2 && machine.Architecture == Architecture.X64:
                Add("device-avx2", HfCheckLevel.Warning, "Quantized for AVX2; this CPU lacks it: it runs, possibly slower.");
                break;
            case ("int8" or "uint8", _):
                Add("device-int8", HfCheckLevel.Ok, "8-bit weights: best on the CPU (smallest and fastest there).");
                break;
            case ("q4" or "bnb4", _):
                Add("device-q4", HfCheckLevel.Info, "4-bit weights: small download; on the CPU usually slower than int8.");
                break;
            case ("fp32", _):
                Add("device-fp32", HfCheckLevel.Ok, "Full precision: runs on the CPU and the GPU; the largest file.");
                break;
            default:
                Add("device", HfCheckLevel.Unknown, "The precision cannot be told from the file name.");
                break;
        }
        if (repository.Permissive) Add("license", HfCheckLevel.Ok, $"License {repository.License} (permissive).", repository.License ?? "");
        else if (repository.License is null && repository.BaseModelLicense is { } baseLicense)
            Add("license-base", HfCheckLevel.Warning,
                $"The repository declares no license; its base model {repository.BaseModel} is licensed {baseLicense}. Read the model card and accept the license before the download.",
                repository.BaseModel ?? "", baseLicense);
        else Add("license", HfCheckLevel.Warning, $"License {repository.License ?? "unknown"}: read it and accept it before the download.", repository.License ?? "unknown");

        return new HfCompatibility
        {
            Repository = repository.Id, Commit = repository.Commit, Path = variant.Path, Precision = variant.Precision, Checks = checks, Onnx = onnx, Device = device,
            MemoryBytes = memory, DownloadBytes = download, Pooling = pooling, Dimensions = repository.Dimensions, MaxTokens = maxTokens,
        };
    }

    /// <summary>
    /// Memory while embedding: the weights as loaded (fp16 and 4-bit files expand little on the CPU; graph optimizations add about a fifth) plus
    /// the activations of the parallel workers (12 layers' worth of attention and hidden states for inputs of the maximum length, fp32) and a
    /// fixed runtime overhead.
    /// </summary>
    public static long EstimateMemory(HfOnnxVariant variant, int maxTokens, int dimensions, int parallelism)
    {
        var weights = (long)(variant.TotalBytes * 1.2);
        var tokens = Math.Min(maxTokens, 1024);
        long perWorker = (long)tokens * Math.Max(dimensions, 256) * 4 * 24 + (long)tokens * tokens * 4 * 16;
        return weights + perWorker * Math.Max(1, parallelism) + 200L * 1024 * 1024;
    }

    private static string Bytes(long bytes) => bytes switch
    {
        >= 1L << 30 => (bytes / (double)(1L << 30)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB",
        >= 1L << 20 => (bytes / (double)(1L << 20)).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " MB",
        _ => (bytes / 1024.0).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " KB",
    };
}
