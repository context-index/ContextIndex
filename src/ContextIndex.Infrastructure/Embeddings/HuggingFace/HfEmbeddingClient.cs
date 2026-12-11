// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.Configuration;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// Read-only Hugging Face Hub client for embedding models: search ONNX exports of feature-extraction and sentence-similarity models, list a
/// repository's files at a pinned commit with their checksums, read its sentence-transformers configuration (pooling, normalization, maximum
/// sequence length, prompts), the tokenizer type and the ONNX graph's declarations (two small range requests instead of the whole file).
/// Nothing is contacted unless an administrator searches or opens a repository. Same transport rules as the chat model search: the client
/// <see cref="HuggingFaceClient.HttpClientName"/> (HTTPS, public addresses only, the system proxy), redirects followed manually within the
/// allowed download hosts, the access token only to huggingface.co. Every response is untrusted: sizes are bounded and names validated.
/// </summary>
public sealed partial class HfEmbeddingClient(IHttpClientFactory httpClientFactory, HuggingFaceClient huggingFace, ContextIndexOptions options)
{
    private const int MaxMetadataBytes = 4 * 1024 * 1024;
    private const int MaxConfigBytes = 1024 * 1024;
    /// <summary>ONNX files up to this size are read completely for the check (graphs with external weights, small models).</summary>
    public const long FullInspectionBytes = 24L * 1024 * 1024;
    private const int TokenizerProbeBytes = 1024 * 1024;
    private const int MaxRedirects = 5;
    private const int MaxHits = 30;

    /// <summary>The pipelines of embedding models on the Hub (both are searched).</summary>
    public static readonly IReadOnlyList<string> Pipelines = ["feature-extraction", "sentence-similarity"];
    public static readonly IReadOnlyList<string> SortOrders = ["downloads", "likes", "updated"];

    /// <summary>
    /// Searches ONNX repositories of both embedding pipelines (two requests, merged), then applies the filters the Hub cannot apply (license,
    /// multilingual, size, precision) and the order. At most 30 hits.
    /// </summary>
    public async Task<HfEmbeddingSearchResult> SearchAsync(HfEmbeddingSearchRequest request, CancellationToken cancellationToken)
    {
        var query = (request.Query ?? "").Trim();
        if (query.Length > 100 || query.Any(char.IsControl)) throw new ArgumentException(ServiceMessages.ChatDownloadRepoInvalid);
        var sort = request.Sort switch { "likes" => "likes", "updated" => "lastModified", _ => "downloads" };
        var tasks = Pipelines.Select(pipeline =>
        {
            var url = new StringBuilder("api/models?pipeline_tag=").Append(pipeline);
            if (!request.ShowUnusable) url.Append("&filter=onnx");
            if (query.Length > 0) url.Append("&search=").Append(Uri.EscapeDataString(query));
            url.Append("&sort=").Append(sort).Append("&direction=-1&limit=100");
            if (request.Language is { Length: > 0 } language && LanguagePattern().IsMatch(language)) url.Append("&filter=").Append(Uri.EscapeDataString(language.ToLowerInvariant()));
            foreach (var expand in new[] { "sha", "downloads", "likes", "lastModified", "tags", "gated", "pipeline_tag", "library_name", "siblings", "config", "safetensors" })
                url.Append("&expand%5B%5D=").Append(expand);
            return GetJsonAsync(url.ToString(), cancellationToken);
        }).ToList();
        var hits = new Dictionary<string, HfEmbeddingHit>(StringComparer.OrdinalIgnoreCase);
        foreach (var task in tasks)
        {
            using var document = await task ?? throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatHuggingFaceUnavailable, "no response"));
            if (document.RootElement.ValueKind != JsonValueKind.Array) continue;
            foreach (var item in document.RootElement.EnumerateArray())
                if (ParseHit(item) is { } hit) hits.TryAdd(hit.Id, hit);
        }
        IEnumerable<HfEmbeddingHit> ordered = request.Sort switch
        {
            "likes" => hits.Values.OrderByDescending(h => h.Likes).ThenByDescending(h => h.Downloads),
            "updated" => hits.Values.OrderByDescending(h => h.LastModified ?? DateTimeOffset.MinValue),
            _ => hits.Values.OrderByDescending(h => h.Downloads).ThenByDescending(h => h.Likes),
        };
        var filtered = ordered.Where(h => Matches(h, request)).Take(MaxHits).ToList();
        return new HfEmbeddingSearchResult(filtered, hits.Count);
    }

    /// <summary>Whether a hit passes the filters the Hub cannot apply.</summary>
    internal static bool Matches(HfEmbeddingHit hit, HfEmbeddingSearchRequest request)
    {
        if (!request.ShowUnusable && hit.UnusableReason is not null) return false;
        if (request.PermissiveOnly && !hit.Permissive) return false;
        if (request.MultilingualOnly && !hit.Multilingual) return false;
        if (request.Precision is { Length: > 0 } precision && !hit.OnnxFiles.Any(f => f.Supported && string.Equals(f.Precision, precision, StringComparison.OrdinalIgnoreCase)))
            return false;
        if (request.MaxBytes is { } max && hit.EstimatedSmallestBytes is { } smallest && smallest > max) return false;
        return true;
    }

    /// <summary>A search hit from the Hub's JSON (untrusted: names validated, numbers bounded, lists capped).</summary>
    internal static HfEmbeddingHit? ParseHit(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        var id = String(item, "id");
        if (id is null || !HuggingFaceClient.RepositoryIdPattern().IsMatch(id)) return null;
        var tags = item.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Array
            ? t.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString() ?? "").Take(500).ToList()
            : [];
        var license = HuggingFaceClient.LicenseFromTags(tags);
        string? baseModel = null;
        if (item.TryGetProperty("cardData", out var card) && card.ValueKind == JsonValueKind.Object)
        {
            if (license is null && card.TryGetProperty("license", out var cardLicense) && cardLicense.ValueKind == JsonValueKind.String) license = cardLicense.GetString();
            if (card.TryGetProperty("base_model", out var b) && b.ValueKind == JsonValueKind.String) baseModel = b.GetString();
        }
        baseModel ??= tags.Where(x => x.StartsWith("base_model:", StringComparison.Ordinal) && x.Count(c => c == ':') == 1).Select(x => x["base_model:".Length..]).FirstOrDefault();
        var languages = tags.Where(LanguageCodes.Contains).Distinct(StringComparer.Ordinal).Take(200).ToList();
        var files = new List<HfOnnxFileName>();
        var hasTokenizer = false;
        var sentenceTransformers = false;
        if (item.TryGetProperty("siblings", out var siblings) && siblings.ValueKind == JsonValueKind.Array)
        {
            var count = 0;
            foreach (var sibling in siblings.EnumerateArray())
            {
                if (++count > 5000) break;
                var name = String(sibling, "rfilename");
                if (name is null || name.Length > 300) continue;
                if (name is "tokenizer.json" or "onnx/tokenizer.json") hasTokenizer = true;
                if (name is "modules.json" or "1_Pooling/config.json" or "sentence_bert_config.json") sentenceTransformers = true;
                if (!name.EndsWith(".onnx", StringComparison.OrdinalIgnoreCase) || files.Count >= 60) continue;
                var (precision, optimization) = HfEmbeddingNames.Precision(name);
                files.Add(new HfOnnxFileName(name, precision, optimization, HfEmbeddingNames.IsModelFile(name)));
            }
        }
        string? modelType = null;
        if (item.TryGetProperty("config", out var config) && config.ValueKind == JsonValueKind.Object) modelType = Clean(String(config, "model_type"), 40);
        long? parameters = null;
        if (item.TryGetProperty("safetensors", out var safetensors) && safetensors.ValueKind == JsonValueKind.Object
            && safetensors.TryGetProperty("total", out var total) && total.TryGetInt64(out var p) && p is > 0 and < 1_000_000_000_000)
            parameters = p;
        return new HfEmbeddingHit(id, Long(item, "downloads"), Long(item, "likes"), Clean(license, 60),
            item.TryGetProperty("gated", out var gated) && gated.ValueKind is JsonValueKind.String or JsonValueKind.True,
            item.TryGetProperty("lastModified", out var modified) && modified.ValueKind == JsonValueKind.String && modified.TryGetDateTimeOffset(out var m) ? m : null,
            Clean(String(item, "pipeline_tag"), 60))
        {
            Revision = String(item, "sha") is { } sha && HuggingFaceClient.CommitPattern().IsMatch(sha) ? sha : "main",
            LibraryName = Clean(String(item, "library_name"), 60), ModelType = modelType, Parameters = parameters, Languages = languages,
            Multilingual = tags.Contains("multilingual", StringComparer.Ordinal) || languages.Count >= 5, OnnxFiles = files, HasTokenizer = hasTokenizer,
            SentenceTransformers = sentenceTransformers || string.Equals(String(item, "library_name"), "sentence-transformers", StringComparison.Ordinal),
            BaseModel = baseModel is not null && HuggingFaceClient.RepositoryIdPattern().IsMatch(baseModel) ? baseModel : null,
        };
    }

    /// <summary>
    /// Resolves <paramref name="revision"/> (default main) to its commit and reads everything the compatibility check needs except the ONNX
    /// graph: files with sizes and checksums, the sentence-transformers configuration, the model configuration and the tokenizer type.
    /// </summary>
    /// <exception cref="InvalidOperationException">Unknown or private repository.</exception>
    public async Task<HfEmbeddingRepository> GetRepositoryAsync(string repository, string? revision, CancellationToken cancellationToken)
    {
        var id = HuggingFaceClient.NormalizeRepository(repository);
        revision = string.IsNullOrWhiteSpace(revision) ? "main" : revision.Trim();
        if (!RevisionPattern().IsMatch(revision) || revision.Contains("..", StringComparison.Ordinal)) throw new ArgumentException(ServiceMessages.ChatDownloadRepoInvalid);
        using var info = await GetJsonAsync($"api/models/{id}/revision/{Uri.EscapeDataString(revision)}", cancellationToken)
                         ?? throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadRepoNotFound, id));
        var root = info.RootElement;
        var commit = String(root, "sha");
        if (commit is null || !HuggingFaceClient.CommitPattern().IsMatch(commit)) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadRepoNotFound, id));
        var gated = root.TryGetProperty("gated", out var g) ? g.ValueKind switch { JsonValueKind.String => g.GetString(), JsonValueKind.True => "true", _ => null } : null;
        var hit = ParseHit(root);
        using var tree = await GetJsonAsync($"api/models/{id}/tree/{commit}?recursive=true", cancellationToken, allowForbidden: true);
        var result = new HfEmbeddingRepository(id, commit, hit?.License, gated, tree is not null)
        {
            ModelType = hit?.ModelType, PipelineTag = hit?.PipelineTag, LibraryName = hit?.LibraryName, Downloads = hit?.Downloads ?? 0, Likes = hit?.Likes ?? 0,
            LastModified = hit?.LastModified, Parameters = hit?.Parameters, Languages = hit?.Languages ?? [], Multilingual = hit?.Multilingual ?? false,
            BaseModel = hit?.BaseModel,
        };
        if (tree is null) return result;
        var files = ParseTree(tree.RootElement);
        result = WithFiles(result, files);

        // Small configuration files at the pinned commit (only those that exist: no requests that would fail).
        var st = await ReadSentenceTransformersAsync(id, commit, files, "", cancellationToken);
        using var modelConfig = await ConfigAsync(id, commit, files, "config.json", cancellationToken);
        using var tokenizerConfig = await ConfigAsync(id, commit, files,
            files.ContainsKey("onnx/tokenizer_config.json") && !files.ContainsKey("tokenizer_config.json") ? "onnx/tokenizer_config.json" : "tokenizer_config.json", cancellationToken);
        // ONNX conversions (transformers.js, onnx-community) often omit the sentence-transformers files: those of the base model they name apply.
        if (st.Modes.Count == 0 && st.Modules.Count == 0 && result.BaseModel is { } baseModel && !string.Equals(baseModel, id, StringComparison.OrdinalIgnoreCase))
            st = await BaseModelSentenceTransformersAsync(baseModel, cancellationToken) ?? st;
        // A conversion that declares no license: the base model's license as a hint (the acceptance stays required).
        string? baseLicense = null;
        if (result.License is null && result.BaseModel is { } licensed && !string.Equals(licensed, id, StringComparison.OrdinalIgnoreCase))
            baseLicense = await BaseModelLicenseAsync(licensed, cancellationToken);

        var dimensions = st.Dimensions;
        var dimensionsSource = st.DimensionsSource;
        var maxLength = st.MaxLength;
        var maxLengthSource = st.MaxLengthSource;
        var modelType = result.ModelType;
        if (modelConfig?.RootElement is { ValueKind: JsonValueKind.Object } cfg)
        {
            modelType = Clean(String(cfg, "model_type"), 40) ?? modelType;
            if (dimensions is null && Int(cfg, "hidden_size") is { } hidden and > 0 and <= 16384) (dimensions, dimensionsSource) = (hidden, "config.json");
            if (maxLength is null && Int(cfg, "max_position_embeddings") is { } positions and > 0 and <= 1_000_000)
                // RoBERTa-style models reserve two positions for the padding offset.
                (maxLength, maxLengthSource) = (modelType is "xlm-roberta" or "roberta" or "camembert" && positions > 2 ? positions - 2 : positions, "config.json");
        }
        if (tokenizerConfig?.RootElement is { ValueKind: JsonValueKind.Object } tokCfg && maxLength is null
            && tokCfg.TryGetProperty("model_max_length", out var mml) && mml.TryGetInt64(out var tokMax) && tokMax is > 0 and <= 1_000_000)
            (maxLength, maxLengthSource) = ((int)tokMax, "tokenizer_config.json");
        var (query, passage, prefixSource) = (st.Query, st.Passage, st.PrefixSource);
        if (prefixSource is null && (HfEmbeddingNames.FamilyPrefixes(id) ?? (result.BaseModel is { } b ? HfEmbeddingNames.FamilyPrefixes(b) : null)) is { } family)
            (query, passage, prefixSource) = (family.Query, family.Passage, "family");
        var poolingModes = st.Modes;
        var moduleTypes = st.Modules;

        // The tokenizer type: from the beginning of tokenizer.json (its model section precedes the vocabulary), else from tokenizer_config.json.
        string? tokenizerType = null, tokenizerSource = null;
        if (result.Tokenizer is { } tokenizer)
        {
            var head = await GetRangeAsync(id, commit, tokenizer.Path, 0, Math.Min(tokenizer.SizeBytes, TokenizerProbeBytes), cancellationToken);
            if (head is not null && TokenizerModelType(head) is { } type) (tokenizerType, tokenizerSource) = (type, tokenizer.Path);
        }
        if (tokenizerType is null && tokenizerConfig?.RootElement is { ValueKind: JsonValueKind.Object } tc && String(tc, "tokenizer_class") is { } tokenizerClass
            && TokenizerTypeFromClass(tokenizerClass) is { } fromClass)
            (tokenizerType, tokenizerSource) = (fromClass, "tokenizer_config.json");
        return result with
        {
            PoolingModes = poolingModes, PoolingSource = st.ModesSource, Modules = moduleTypes, Dimensions = dimensions, DimensionsSource = dimensionsSource, MaxSequenceLength = maxLength,
            MaxSequenceLengthSource = maxLengthSource, QueryPrefix = query, PassagePrefix = passage, PrefixSource = prefixSource, ModelType = modelType,
            TokenizerType = tokenizerType, TokenizerTypeSource = tokenizerSource, BaseModelLicense = baseLicense,
        };
    }

    /// <summary>The sentence-transformers configuration of a repository: modules, pooling, vector size, maximum sequence length, prompts.</summary>
    private sealed record SentenceTransformersConfig(List<string> Modes, string? ModesSource, List<string> Modules, int? Dimensions, string? DimensionsSource,
        int? MaxLength, string? MaxLengthSource, string? Query, string? Passage, string? PrefixSource);

    private async Task<SentenceTransformersConfig> ReadSentenceTransformersAsync(string id, string commit, IReadOnlyDictionary<string, HfRepoFile> files, string sourcePrefix,
        CancellationToken cancellationToken)
    {
        using var modules = await ConfigAsync(id, commit, files, "modules.json", cancellationToken);
        var moduleTypes = new List<string>();
        var poolingPath = "1_Pooling";
        if (modules?.RootElement is { ValueKind: JsonValueKind.Array } moduleList)
            foreach (var module in moduleList.EnumerateArray().Take(20))
            {
                var type = String(module, "type") ?? "";
                var kind = type[(type.LastIndexOf('.') + 1)..];
                if (kind.Length is 0 or > 40) continue;
                moduleTypes.Add(kind);
                if (kind == "Pooling" && String(module, "path") is { Length: > 0 and < 100 } path && !path.Contains("..", StringComparison.Ordinal)) poolingPath = path.Trim('/');
            }
        using var pooling = await ConfigAsync(id, commit, files, poolingPath + "/config.json", cancellationToken);
        using var bertConfig = await ConfigAsync(id, commit, files, "sentence_bert_config.json", cancellationToken);
        using var stConfig = await ConfigAsync(id, commit, files, "config_sentence_transformers.json", cancellationToken);
        var poolingModes = new List<string>();
        int? dimensions = null;
        string? dimensionsSource = null;
        if (pooling?.RootElement is { ValueKind: JsonValueKind.Object } poolingRoot)
        {
            foreach (var (key, mode) in new[]
                     {
                         ("pooling_mode_cls_token", "cls"), ("pooling_mode_mean_tokens", "mean"), ("pooling_mode_max_tokens", "max"),
                         ("pooling_mode_mean_sqrt_len_tokens", "mean_sqrt_len"), ("pooling_mode_weightedmean_tokens", "weightedmean"), ("pooling_mode_lasttoken", "lasttoken"),
                     })
                if (poolingRoot.TryGetProperty(key, out var flag) && flag.ValueKind == JsonValueKind.True) poolingModes.Add(mode);
            if (Int(poolingRoot, "word_embedding_dimension") is { } d and > 0 and <= 16384) (dimensions, dimensionsSource) = (d, sourcePrefix + poolingPath + "/config.json");
        }
        int? maxLength = null;
        string? maxLengthSource = null;
        if (bertConfig?.RootElement is { ValueKind: JsonValueKind.Object } bert && Int(bert, "max_seq_length") is { } seq and > 0 and <= 1_000_000)
            (maxLength, maxLengthSource) = (seq, sourcePrefix + "sentence_bert_config.json");
        string? query = null, passage = null, prefixSource = null;
        if (stConfig?.RootElement is { ValueKind: JsonValueKind.Object } st && st.TryGetProperty("prompts", out var prompts) && prompts.ValueKind == JsonValueKind.Object)
        {
            query = Prompt(prompts, "query");
            passage = Prompt(prompts, "document") ?? Prompt(prompts, "passage") ?? Prompt(prompts, "corpus");
            if (query is not null || passage is not null) prefixSource = sourcePrefix + "config_sentence_transformers.json";
        }
        return new SentenceTransformersConfig(poolingModes, poolingModes.Count > 0 ? sourcePrefix + poolingPath + "/config.json" : null, moduleTypes, dimensions,
            dimensionsSource, maxLength, maxLengthSource, query, passage, prefixSource);
    }

    /// <summary>The sentence-transformers configuration of the base model (its main branch); null when it has none or cannot be read.</summary>
    private async Task<SentenceTransformersConfig?> BaseModelSentenceTransformersAsync(string baseModel, CancellationToken cancellationToken)
    {
        try
        {
            using var info = await GetJsonAsync($"api/models/{baseModel}/revision/main", cancellationToken);
            var commit = info is null ? null : String(info.RootElement, "sha");
            if (commit is null || !HuggingFaceClient.CommitPattern().IsMatch(commit)) return null;
            using var tree = await GetJsonAsync($"api/models/{baseModel}/tree/{commit}?recursive=true", cancellationToken, allowForbidden: true);
            if (tree is null) return null;
            var config = await ReadSentenceTransformersAsync(baseModel, commit, ParseTree(tree.RootElement), baseModel + ": ", cancellationToken);
            return config.Modes.Count > 0 || config.Modules.Count > 0 ? config : null;
        }
        catch (InvalidOperationException)
        {
            // The base model is private, gone or Hugging Face did not answer: the export's own (missing) configuration stands.
            return null;
        }
    }

    /// <summary>The license the base model declares (main branch), null when it declares none or cannot be read.</summary>
    private async Task<string?> BaseModelLicenseAsync(string baseModel, CancellationToken cancellationToken)
    {
        try
        {
            using var info = await GetJsonAsync($"api/models/{baseModel}/revision/main", cancellationToken);
            return info is null ? null : ParseHit(info.RootElement)?.License;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private async Task<JsonDocument?> ConfigAsync(string id, string commit, IReadOnlyDictionary<string, HfRepoFile> files, string path, CancellationToken cancellationToken) =>
        files.TryGetValue(path, out var file) && file.SizeBytes <= MaxConfigBytes ? await GetFileJsonAsync(id, commit, path, cancellationToken) : null;

    /// <summary>
    /// Reads the declarations of an ONNX file: completely when it is small (external weights, small models: exact inputs, outputs, operator
    /// sets and external data files), else its first 64 KB and last 1 MB (inputs, outputs and operator sets). Null when they cannot be read.
    /// </summary>
    public async Task<OnnxModelInfo?> InspectOnnxAsync(HfEmbeddingRepository repository, HfOnnxVariant variant, CancellationToken cancellationToken)
    {
        if (variant.SizeBytes <= FullInspectionBytes)
        {
            var whole = await GetRangeAsync(repository.Id, repository.Commit, variant.Path, 0, variant.SizeBytes, cancellationToken);
            return whole is not null && whole.Length == variant.SizeBytes ? OnnxModelInspector.Inspect(whole) : null;
        }
        var head = await GetRangeAsync(repository.Id, repository.Commit, variant.Path, 0, OnnxModelInspector.HeadBytes, cancellationToken);
        if (head is null || OnnxModelInspector.LocateGraph(head) is not { } graph) return null;
        var tailOffset = Math.Max(0, variant.SizeBytes - OnnxModelInspector.TailBytes);
        var tail = await GetRangeAsync(repository.Id, repository.Commit, variant.Path, tailOffset, variant.SizeBytes - tailOffset, cancellationToken);
        return tail is null ? null : OnnxModelInspector.InspectTail(graph.IrVersion, graph.GraphStart, graph.GraphLength, tail, tailOffset);
    }

    /// <summary>Files of a recursive tree listing (at most 20,000 entries).</summary>
    internal static Dictionary<string, HfRepoFile> ParseTree(JsonElement tree)
    {
        var files = new Dictionary<string, HfRepoFile>(StringComparer.Ordinal);
        if (tree.ValueKind != JsonValueKind.Array) return files;
        foreach (var entry in tree.EnumerateArray().Take(20_000))
        {
            if (String(entry, "type") != "file" || String(entry, "path") is not { Length: > 0 and <= 300 } path) continue;
            var size = Long(entry, "size");
            string? sha256 = null;
            if (entry.TryGetProperty("lfs", out var lfs) && lfs.ValueKind == JsonValueKind.Object)
            {
                sha256 = String(lfs, "oid") is { } oid && HuggingFaceClient.Sha256Pattern().IsMatch(oid) ? oid.ToLowerInvariant() : null;
                if (lfs.TryGetProperty("size", out var lfsSize) && lfsSize.TryGetInt64(out var s)) size = s;
            }
            // Files outside LFS are identified by their git blob id (SHA-1 of "blob <size>\0<content>").
            var gitSha1 = sha256 is null && String(entry, "oid") is { } git && GitSha1Pattern().IsMatch(git) ? git.ToLowerInvariant() : null;
            files[path] = new HfRepoFile(path, Math.Max(0, size), sha256, gitSha1);
        }
        return files;
    }

    /// <summary>The ONNX variants (with their external data files) and the tokenizer of a file listing.</summary>
    internal static HfEmbeddingRepository WithFiles(HfEmbeddingRepository repository, IReadOnlyDictionary<string, HfRepoFile> files)
    {
        var variants = new List<HfOnnxVariant>();
        foreach (var file in files.Values.Where(f => f.Path.EndsWith(".onnx", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f.Path, StringComparer.Ordinal).Take(60))
        {
            var (precision, optimization) = HfEmbeddingNames.Precision(file.Path);
            var folder = file.Path.Contains('/') ? file.Path[..(file.Path.LastIndexOf('/') + 1)] : "";
            var name = file.Path[folder.Length..];
            // External weights by the conventions of the exporters: model.onnx_data, model.onnx.data, model.onnx_data_1 ...
            var external = files.Values.Where(f => f.Path.StartsWith(folder, StringComparison.Ordinal) && !f.Path[folder.Length..].Contains('/')
                                                   && (f.Path[folder.Length..].StartsWith(name + "_data", StringComparison.Ordinal)
                                                       || f.Path[folder.Length..].StartsWith(name + ".data", StringComparison.Ordinal)))
                .OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
            string? problem = null;
            if (!HfEmbeddingNames.IsModelFile(file.Path)) problem = "not-model-file";
            else if (!file.Verifiable || external.Any(f => !f.Verifiable)) problem = "no-checksum";
            else if (external.Any(f => !HfEmbeddingManifest.IsPlainFileName(f.Path[folder.Length..]))) problem = "invalid-name";
            variants.Add(new HfOnnxVariant(file.Path, precision, optimization, file.SizeBytes, file.Sha256, file.GitSha1, external) { Problem = problem });
        }
        var tokenizer = files.GetValueOrDefault("onnx/tokenizer.json") ?? files.GetValueOrDefault("tokenizer.json");
        return repository with { Variants = variants, Tokenizer = tokenizer };
    }

    /// <summary>
    /// The <c>model.type</c> of a (possibly truncated) <c>tokenizer.json</c>: the reader stops at the first value of the model section, which
    /// precedes the vocabulary, so the first megabyte suffices even for large vocabularies.
    /// </summary>
    public static string? TokenizerModelType(ReadOnlySpan<byte> json)
    {
        var reader = new Utf8JsonReader(json, isFinalBlock: false, new JsonReaderState(new JsonReaderOptions { MaxDepth = 256, CommentHandling = JsonCommentHandling.Skip }));
        var inModel = false;
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType != JsonTokenType.PropertyName) continue;
                if (!inModel && reader.CurrentDepth == 1 && reader.ValueTextEquals("model"))
                {
                    if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) return null;
                    inModel = true;
                    continue;
                }
                if (inModel && reader.CurrentDepth == 2 && reader.ValueTextEquals("type"))
                {
                    if (!reader.Read() || reader.TokenType != JsonTokenType.String) return null;
                    var type = reader.GetString();
                    return type is { Length: > 0 and <= 40 } ? type : null;
                }
                if (inModel && reader.CurrentDepth == 2)
                {
                    // Another property of the model section first (rare): skip its value without reading the vocabulary twice.
                    if (!reader.TrySkip()) return null;
                }
                else if (!inModel && reader.CurrentDepth == 1)
                {
                    if (!reader.TrySkip()) return null;
                }
            }
        }
        catch (JsonException)
        {
            return null;
        }
        return null;
    }

    /// <summary>The tokenizer model of a transformers tokenizer class (when tokenizer.json could not be read far enough).</summary>
    public static string? TokenizerTypeFromClass(string tokenizerClass) => tokenizerClass.Replace("Fast", "", StringComparison.Ordinal) switch
    {
        "BertTokenizer" or "DistilBertTokenizer" or "ElectraTokenizer" or "MPNetTokenizer" or "RoFormerTokenizer" or "SqueezeBertTokenizer" => "WordPiece",
        "XLMRobertaTokenizer" or "CamembertTokenizer" or "AlbertTokenizer" or "T5Tokenizer" or "XLNetTokenizer" => "Unigram",
        "RobertaTokenizer" or "GPT2Tokenizer" or "Qwen2Tokenizer" or "GemmaTokenizer" or "LlamaTokenizer" or "BartTokenizer" or "LongformerTokenizer" => "BPE",
        _ => null,
    };

    /// <summary>The bytes [<paramref name="offset"/>, <paramref name="offset"/> + <paramref name="length"/>) of a file at a commit (HTTP range request).</summary>
    private async Task<byte[]?> GetRangeAsync(string repository, string commit, string path, long offset, long length, CancellationToken cancellationToken)
    {
        if (length <= 0 || length > FullInspectionBytes) return null;
        using var response = await SendFollowingRedirectsAsync(FileUri(repository, commit, path), (offset, offset + length - 1), cancellationToken);
        if (response is null) return null;
        // A server without range support answers 200 with the whole file: usable for the beginning only.
        if (response.StatusCode == HttpStatusCode.OK ? offset > 0 : response.StatusCode != HttpStatusCode.PartialContent || response.Content.Headers.ContentRange?.From != offset)
            return null;
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[length];
        var read = 0;
        while (read < length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read, (int)Math.Min(64 * 1024, length - read)), cancellationToken);
            if (n == 0) break;
            read += n;
        }
        return read == length ? buffer : buffer[..read];
    }

    private async Task<JsonDocument?> GetFileJsonAsync(string repository, string commit, string path, CancellationToken cancellationToken)
    {
        using var response = await SendFollowingRedirectsAsync(FileUri(repository, commit, path), null, cancellationToken);
        if (response is null || !response.IsSuccessStatusCode) return null;
        var bytes = await ReadBoundedAsync(response, MaxConfigBytes, cancellationToken);
        try
        {
            return JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 64, AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Uri FileUri(string repository, string commit, string path) =>
        new(HuggingFaceClient.BaseUri, $"{repository}/resolve/{commit}/{string.Join('/', path.Split('/').Select(Uri.EscapeDataString))}");

    /// <summary>GET with manual redirects: every hop HTTPS on the default port of an allowed host (or the same host); null on 404/401/403.</summary>
    private async Task<HttpResponseMessage?> SendFollowingRedirectsAsync(Uri first, (long From, long To)? range, CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(HuggingFaceClient.HttpClientName);
        var current = first;
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            if (!IsAllowed(current, first))
                throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.ChatDownloadHostNotAllowed, current.Scheme + "://" + current.Host,
                    string.Join(", ", options.Chat.EffectiveDownloadHosts)));
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.UserAgent.ParseAdd("ContextIndex-ModelAdmin/1");
            if (range is { } r) request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(r.From, r.To);
            await huggingFace.AuthorizeAsync(request, cancellationToken);
            HttpResponseMessage response;
            try
            {
                response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatHuggingFaceUnavailable, ex.Message), ex);
            }
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                var location = response.Headers.Location;
                response.Dispose();
                if (location is null) return null;
                current = location.IsAbsoluteUri ? location : new Uri(current, location);
                continue;
            }
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.RequestedRangeNotSatisfiable)
            {
                response.Dispose();
                return null;
            }
            if (!response.IsSuccessStatusCode)
            {
                var code = (int)response.StatusCode;
                response.Dispose();
                throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatHuggingFaceUnavailable, $"HTTP {code}"));
            }
            return response;
        }
        throw new InvalidDataException("Too many redirects.");
    }

    /// <summary>The first URL's own host, or HTTPS on the default port of an allowed download host (Hugging Face and its CDN by default).</summary>
    internal bool IsAllowed(Uri uri, Uri first)
    {
        if (!uri.IsAbsoluteUri || !string.IsNullOrEmpty(uri.UserInfo)) return false;
        if (string.Equals(uri.Scheme, first.Scheme, StringComparison.OrdinalIgnoreCase) && string.Equals(uri.Host, first.Host, StringComparison.OrdinalIgnoreCase) && uri.Port == first.Port)
            return true;
        return uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && ChatModelDownloadService.HostAllowed(uri.IdnHost, options.Chat.EffectiveDownloadHosts);
    }

    private async Task<JsonDocument?> GetJsonAsync(string relative, CancellationToken cancellationToken, bool allowForbidden = false)
    {
        var client = httpClientFactory.CreateClient(HuggingFaceClient.HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(HuggingFaceClient.BaseUri, relative));
        request.Headers.UserAgent.ParseAdd("ContextIndex-ModelAdmin/1");
        request.Headers.Accept.ParseAdd("application/json");
        await huggingFace.AuthorizeAsync(request, cancellationToken);
        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatHuggingFaceUnavailable, ex.Message), ex);
        }
        using (response)
        {
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized) return null;
            if (response.StatusCode == HttpStatusCode.Forbidden && allowForbidden) return null;
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatHuggingFaceUnavailable, $"HTTP {(int)response.StatusCode}"));
            var bytes = await ReadBoundedAsync(response, MaxMetadataBytes, cancellationToken);
            try
            {
                return JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 128 });
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatHuggingFaceUnavailable, "invalid JSON"), ex);
            }
        }
    }

    private static async Task<byte[]> ReadBoundedAsync(HttpResponseMessage response, int max, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > max) throw new InvalidDataException("The Hugging Face response is too large.");
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    private static string? Prompt(JsonElement prompts, string name) =>
        prompts.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 and <= 200 } text && !text.Any(c => char.IsControl(c) && c != '\n')
            ? text
            : null;

    private static string? String(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? Int(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;

    private static long Long(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) && number >= 0 ? number : 0;

    private static string? Clean(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = new string(value.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return text.Length <= max ? text : text[..max];
    }

    /// <summary>Two-letter language codes (tags like "mteb" are not languages).</summary>
    private static readonly HashSet<string> LanguageCodes = System.Globalization.CultureInfo.GetCultures(System.Globalization.CultureTypes.NeutralCultures)
        .Select(c => c.TwoLetterISOLanguageName).Where(c => c.Length == 2).ToHashSet(StringComparer.Ordinal);

    [GeneratedRegex(@"^[a-z]{2,3}$", RegexOptions.CultureInvariant)]
    private static partial Regex LanguagePattern();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._/-]{0,99}$", RegexOptions.CultureInvariant)]
    private static partial Regex RevisionPattern();

    [GeneratedRegex(@"^[0-9a-f]{40}$", RegexOptions.CultureInvariant)]
    private static partial Regex GitSha1Pattern();
}
