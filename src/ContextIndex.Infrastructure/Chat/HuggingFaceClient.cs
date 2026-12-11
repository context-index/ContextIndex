// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;

namespace ContextIndex.Infrastructure.Chat;

/// <summary>A repository found by the Hugging Face search.</summary>
public sealed record HfRepositoryHit(string Id, long Downloads, long Likes, string? License, bool Gated, DateTimeOffset? LastModified, string? PipelineTag)
{
    /// <summary>Parameters of the model (GGUF metadata <c>total</c>, else parsed from the name, e.g. "4B").</summary>
    public long? Parameters { get; init; }
    /// <summary>Model architecture from the GGUF metadata (qwen3, llama, gemma3, ...).</summary>
    public string? Architecture { get; init; }
    /// <summary>Context length the model was trained for (GGUF metadata).</summary>
    public int? ContextLength { get; init; }
    /// <summary>The GGUF files of the repository (names only; sizes and checksums come with the repository details).</summary>
    public IReadOnlyList<HfFileVariant> Variants { get; init; } = [];
    /// <summary>Language codes of the model card (en, de, ...).</summary>
    public IReadOnlyList<string> Languages { get; init; } = [];
    public string? BaseModel { get; init; }
    /// <summary>A chat or instruction model (conversational tag, or "instruct"/"chat"/"-it" in the name).</summary>
    public bool Chat { get; init; }
    /// <summary>The license is a standard permissive license (Apache-2.0, MIT, BSD, ...).</summary>
    public bool Permissive => HuggingFaceClient.IsPermissive(License);
    /// <summary>
    /// The model accepts images according to Hugging Face (<see cref="HuggingFaceClient.VisionOf"/>): true, or null when nothing says so (never
    /// false: a missing tag is no proof).
    /// </summary>
    public bool? Vision { get; init; }
    /// <summary><see cref="VisionSources.HuggingFace"/> when <see cref="Vision"/> is known.</summary>
    public string? VisionSource => Vision is null ? null : VisionSources.HuggingFace;
    /// <summary>The repository has a multimodal projector file (<c>mmproj</c>): needed next to the model file to read images locally.</summary>
    public bool HasProjector { get; init; }
}

/// <summary>A GGUF file of a search hit with its quantization (supported: a single-file chat model, not split, not a projector).</summary>
public sealed record HfFileVariant(string Path, string? Quantization, bool Supported);

/// <summary>Filters of the Hugging Face search (<see cref="HuggingFaceClient.SearchAsync(HfSearchRequest, CancellationToken)"/>).</summary>
public sealed record HfSearchRequest
{
    public string Query { get; init; } = "";
    /// <summary>downloads (default), likes, updated or trending.</summary>
    public string Sort { get; init; } = "downloads";
    /// <summary>Parameter range in billions (inclusive).</summary>
    public double? MinParametersB { get; init; }
    public double? MaxParametersB { get; init; }
    /// <summary>Only repositories with a file of this quantization (Q4_K_M, Q8_0, ...).</summary>
    public string? Quantization { get; init; }
    /// <summary>Only models whose smallest suitable file fits into the memory of this machine.</summary>
    public bool FitsInMemory { get; init; }
    /// <summary>Upper limit of the estimated file size.</summary>
    public long? MaxFileBytes { get; init; }
    /// <summary>Only permissive licenses (Apache-2.0, MIT, BSD, ...).</summary>
    public bool PermissiveOnly { get; init; }
    /// <summary>A language code the model card lists (en, de, ar, ...).</summary>
    public string? Language { get; init; }
    /// <summary>any or chat (chat and instruction models only).</summary>
    public string Task { get; init; } = "chat";
}

/// <summary>Search hits and how they were filtered.</summary>
public sealed record HfSearchResult(IReadOnlyList<HfRepositoryHit> Hits, int Found, long AvailableMemoryBytes);

/// <summary>A GGUF file of a repository (sizes and checksums as reported by Hugging Face).</summary>
public sealed record HfModelFile(string Path, long SizeBytes, string? Sha256, string? Quantization, bool Supported, string? Problem);

/// <summary>Metadata of a repository at one commit.</summary>
public sealed record HfRepository(string Id, string Commit, string? License, string? Gated, IReadOnlyList<HfModelFile> Files, bool HasAccess)
{
    /// <summary>The beginning of the model card (README.md without its front matter; Markdown, untrusted - rendered sanitized).</summary>
    public string? ModelCard { get; init; }
    public long? Parameters { get; init; }
    public string? Architecture { get; init; }
    public int? ContextLength { get; init; }
    public long Downloads { get; init; }
    public long Likes { get; init; }
    public DateTimeOffset? LastModified { get; init; }
    public IReadOnlyList<string> Languages { get; init; } = [];
    public string? BaseModel { get; init; }
    /// <summary>The model accepts images according to Hugging Face (true), or null when nothing says so.</summary>
    public bool? Vision { get; init; }
    public string? VisionSource => Vision is null ? null : VisionSources.HuggingFace;
    /// <summary>The repository has a multimodal projector file (<c>mmproj</c>).</summary>
    public bool HasProjector { get; init; }
}

/// <summary>
/// Read-only client of the Hugging Face Hub API (<c>https://huggingface.co/api</c>) for the model administration: search for GGUF repositories,
/// resolve a revision to its commit, list GGUF files with their sizes and SHA-256 (LFS object ids). Metadata is treated as untrusted input:
/// names are validated, sizes bounded, and every downloaded file is verified against the checksum regardless. The optional access token is
/// sent to huggingface.co only (never to CDN hosts or mirrors). Connections to non-public addresses are refused (<see cref="Updates.OutboundHttp"/>).
/// </summary>
public sealed partial class HuggingFaceClient(IHttpClientFactory httpClientFactory, IChatSecretStore secrets)
{
    public const string HttpClientName = "chat-huggingface";
    public const string Host = "huggingface.co";
    public static readonly Uri BaseUri = new("https://huggingface.co/");
    private const int MaxMetadataBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<HfRepositoryHit>> SearchAsync(string query, CancellationToken cancellationToken) =>
        (await SearchAsync(new HfSearchRequest { Query = query, Task = "any" }, cancellationToken)).Hits;

    /// <summary>Licenses that allow use, modification and redistribution without field-of-use restrictions.</summary>
    public static readonly IReadOnlySet<string> PermissiveLicenses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "apache-2.0", "mit", "bsd", "bsd-2-clause", "bsd-3-clause", "bsd-3-clause-clear", "isc", "unlicense", "cc0-1.0", "cc-by-4.0", "cc-by-3.0", "zlib",
        "bsl-1.0", "postgresql", "ncsa", "wtfpl",
    };

    public static bool IsPermissive(string? license) => license is not null && PermissiveLicenses.Contains(license.Trim());

    /// <summary>Sort orders of the search.</summary>
    public static readonly IReadOnlyList<string> SortOrders = ["downloads", "likes", "updated", "trending"];

    /// <summary>
    /// Searches GGUF repositories with filters. The Hub filters text, license and language; parameters, quantization, size and memory are
    /// filtered here from the GGUF metadata and file names the Hub returns with the hits (one request, at most 100 hits are considered).
    /// </summary>
    public async Task<HfSearchResult> SearchAsync(HfSearchRequest request, CancellationToken cancellationToken, long? availableMemoryBytes = null)
    {
        var query = (request.Query ?? "").Trim();
        if (query.Length is 0 or > 100) throw new ArgumentException(ServiceMessages.ChatDownloadRepoInvalid);
        var sort = request.Sort switch
        {
            "likes" => "likes",
            "updated" => "lastModified",
            "trending" => "trendingScore",
            _ => "downloads",
        };
        var url = new System.Text.StringBuilder($"api/models?search={Uri.EscapeDataString(query)}&filter=gguf&sort={sort}&direction=-1&limit=100");
        if (request.Language is { Length: > 0 } language && LanguagePattern().IsMatch(language)) url.Append("&filter=").Append(Uri.EscapeDataString(language.ToLowerInvariant()));
        foreach (var expand in new[] { "downloads", "likes", "lastModified", "gguf", "cardData", "tags", "gated", "pipeline_tag", "siblings", "config" })
            url.Append("&expand%5B%5D=").Append(expand);
        using var document = await GetJsonAsync(url.ToString(), cancellationToken) ?? throw new HttpRequestException("No response.");
        var hits = new List<HfRepositoryHit>();
        foreach (var item in document.RootElement.EnumerateArray())
            if (ParseHit(item) is { } hit) hits.Add(hit);
        var memory = availableMemoryBytes ?? GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        var filtered = hits.Where(h => Matches(h, request, memory)).Take(25).ToList();
        return new HfSearchResult(filtered, hits.Count, memory);
    }

    /// <summary>A search hit from the Hub's JSON (untrusted: names validated, numbers bounded).</summary>
    internal static HfRepositoryHit? ParseHit(JsonElement item)
    {
        var id = item.TryGetProperty("id", out var idValue) ? idValue.GetString() : null;
        if (id is null || !RepositoryIdPattern().IsMatch(id)) return null;
        var tags = item.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Array ? t.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : [];
        string? license = LicenseFromTags(tags);
        var languages = new List<string>();
        string? baseModel = null;
        if (item.TryGetProperty("cardData", out var card) && card.ValueKind == JsonValueKind.Object)
        {
            if (card.TryGetProperty("license", out var cardLicense) && cardLicense.ValueKind == JsonValueKind.String) license ??= cardLicense.GetString();
            if (card.TryGetProperty("language", out var cardLanguage))
            {
                if (cardLanguage.ValueKind == JsonValueKind.String) languages.Add(cardLanguage.GetString() ?? "");
                else if (cardLanguage.ValueKind == JsonValueKind.Array) languages.AddRange(cardLanguage.EnumerateArray().Where(l => l.ValueKind == JsonValueKind.String).Select(l => l.GetString() ?? ""));
            }
            if (card.TryGetProperty("base_model", out var baseValue))
                baseModel = baseValue.ValueKind == JsonValueKind.String ? baseValue.GetString()
                    : baseValue.ValueKind == JsonValueKind.Array ? baseValue.EnumerateArray().Select(b => b.ValueKind == JsonValueKind.String ? b.GetString() : null).FirstOrDefault(b => b is not null) : null;
        }
        languages.AddRange(tags.Where(LanguageCodes.Contains));
        long? parameters = null;
        string? architecture = null;
        int? context = null;
        if (item.TryGetProperty("gguf", out var gguf) && gguf.ValueKind == JsonValueKind.Object)
        {
            if (gguf.TryGetProperty("total", out var total) && total.TryGetInt64(out var count) && count is > 0 and < 10_000_000_000_000) parameters = count;
            if (gguf.TryGetProperty("architecture", out var arch) && arch.ValueKind == JsonValueKind.String) architecture = Clean(arch.GetString(), 40);
            if (gguf.TryGetProperty("context_length", out var ctx) && ctx.TryGetInt32(out var length) && length is > 0 and <= 10_000_000) context = length;
        }
        var variants = new List<HfFileVariant>();
        var projector = false;
        if (item.TryGetProperty("siblings", out var siblings) && siblings.ValueKind == JsonValueKind.Array)
            foreach (var sibling in siblings.EnumerateArray())
            {
                var name = sibling.TryGetProperty("rfilename", out var file) ? file.GetString() : null;
                if (name is null || !name.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) || name.Length > 300) continue;
                projector |= ModelVision.IsProjectorFile(System.IO.Path.GetFileName(name));
                if (variants.Count < 200) variants.Add(new HfFileVariant(name, Quantization(name), FileProblem(name) is null));
            }
        parameters = ReconcileParameters(parameters, ParametersFromName(id));
        var pipeline = item.TryGetProperty("pipeline_tag", out var pipelineValue) ? pipelineValue.GetString() : null;
        var lowerId = id.ToLowerInvariant();
        var chat = tags.Contains("conversational", StringComparer.Ordinal) || lowerId.Contains("instruct", StringComparison.Ordinal)
                   || lowerId.Contains("chat", StringComparison.Ordinal) || lowerId.Contains("-it-", StringComparison.Ordinal) || lowerId.EndsWith("-it-gguf", StringComparison.Ordinal);
        if (pipeline is not null and not ("text-generation" or "image-text-to-text" or "text2text-generation")) chat = false;
        return new HfRepositoryHit(id, Long(item, "downloads"), Long(item, "likes"), Clean(license, 60),
            item.TryGetProperty("gated", out var gated) && gated.ValueKind is JsonValueKind.String or JsonValueKind.True,
            item.TryGetProperty("lastModified", out var modified) && modified.TryGetDateTimeOffset(out var m) ? m : null, Clean(pipeline, 60))
        {
            Parameters = parameters, Architecture = architecture, ContextLength = context, Variants = variants,
            Languages = languages.Select(l => l.Trim().ToLowerInvariant()).Where(LanguageCodes.Contains).Distinct(StringComparer.Ordinal).Take(40).ToList(),
            BaseModel = baseModel is not null && RepositoryIdPattern().IsMatch(baseModel) ? baseModel : null, Chat = chat,
            Vision = VisionOf(pipeline, tags, projector, item.TryGetProperty("config", out var config) ? config : default), HasProjector = projector,
        };
    }

    /// <summary>Pipeline tags of models that take images and text and answer in text.</summary>
    private static readonly HashSet<string> ImagePipelines = new(StringComparer.OrdinalIgnoreCase) { "image-text-to-text", "visual-question-answering", "image-to-text" };

    /// <summary>
    /// Whether a repository's model accepts images, from what Hugging Face says about it: the pipeline tag (or a tag) <c>image-text-to-text</c>,
    /// a <c>vision_config</c> in its configuration, or a multimodal projector file (<c>mmproj</c>) among its files. True when one of them says so;
    /// otherwise null (unknown), never false: a text-generation tag does not prove that the model ignores images.
    /// </summary>
    public static bool? VisionOf(string? pipelineTag, IReadOnlyCollection<string> tags, bool hasProjector, JsonElement config = default)
    {
        if (pipelineTag is not null && ImagePipelines.Contains(pipelineTag)) return true;
        if (tags.Any(ImagePipelines.Contains)) return true;
        if (hasProjector) return true;
        if (config.ValueKind == JsonValueKind.Object && config.TryGetProperty("vision_config", out var vision) && vision.ValueKind == JsonValueKind.Object) return true;
        return null;
    }

    /// <summary>Two-letter language codes (tags like "llm" or "moe" are not languages).</summary>
    private static readonly HashSet<string> LanguageCodes = System.Globalization.CultureInfo.GetCultures(System.Globalization.CultureTypes.NeutralCultures)
        .Select(c => c.TwoLetterISOLanguageName).Where(c => c.Length == 2).ToHashSet(StringComparer.Ordinal);

    /// <summary>Whether a hit passes the filters that the Hub cannot apply.</summary>
    internal static bool Matches(HfRepositoryHit hit, HfSearchRequest request, long availableMemory)
    {
        if (request.Task == "chat" && !hit.Chat) return false;
        if (request.PermissiveOnly && !hit.Permissive) return false;
        var billions = hit.Parameters / 1e9;
        if (request.MinParametersB is { } min && (billions is null || billions < min - 1e-9)) return false;
        if (request.MaxParametersB is { } max && (billions is null || billions > max + 1e-9)) return false;
        var supported = hit.Variants.Where(v => v.Supported).ToList();
        if (hit.Variants.Count > 0 && supported.Count == 0) return false;
        if (request.Quantization is { Length: > 0 } quantization)
        {
            supported = supported.Where(v => string.Equals(v.Quantization, quantization, StringComparison.OrdinalIgnoreCase)).ToList();
            if (supported.Count == 0) return false;
        }
        if (request.FitsInMemory || request.MaxFileBytes is not null)
        {
            var smallest = supported.Select(v => EstimateFileBytes(hit.Parameters, v.Quantization)).Where(b => b is not null).Min();
            if (smallest is null) return false;
            if (request.MaxFileBytes is { } maxBytes && smallest > maxBytes) return false;
            if (request.FitsInMemory && Modules.Chat.Models.ChatModelResources.EstimateBytes(smallest.Value, 8192) > availableMemory) return false;
        }
        return true;
    }

    /// <summary>Approximate bits per weight of llama.cpp quantizations (file size ≈ parameters × bits / 8).</summary>
    public static double? BitsPerWeight(string? quantization) => quantization?.ToUpperInvariant().Replace("UD-", "", StringComparison.Ordinal) switch
    {
        "Q2_K" => 3.0, "Q2_K_L" => 3.3, "Q2_K_XL" => 3.4, "IQ2_XXS" => 2.1, "IQ2_XS" => 2.4, "IQ2_S" => 2.5, "IQ2_M" => 2.7,
        "IQ3_XXS" => 3.1, "IQ3_XS" => 3.3, "IQ3_S" => 3.5, "IQ3_M" => 3.7, "Q3_K_S" => 3.5, "Q3_K_M" => 3.9, "Q3_K_L" => 4.3, "Q3_K_XL" => 4.4,
        "IQ4_XS" => 4.3, "IQ4_NL" => 4.5, "Q4_0" => 4.5, "Q4_1" => 5.0, "Q4_K_S" => 4.6, "Q4_K_M" => 4.9, "Q4_K_L" => 5.1, "Q4_K_XL" => 5.1, "MXFP4" => 4.25,
        "Q5_0" => 5.5, "Q5_1" => 6.0, "Q5_K_S" => 5.5, "Q5_K_M" => 5.7, "Q5_K_L" => 5.9, "Q5_K_XL" => 5.9, "Q6_K" => 6.6, "Q6_K_L" => 6.8, "Q6_K_XL" => 6.8,
        "Q8_0" => 8.5, "Q8_K_XL" => 8.8, "F16" or "BF16" => 16, "F32" => 32,
        // Other suffixes of the k-quants (Q4_K_P, Q6_K_P, ...): about the size of the medium variant.
        { Length: > 4 } other when KQuantPattern().Match(other) is { Success: true } k => k.Groups["n"].Value switch
        {
            "2" => 3.0, "3" => 3.9, "4" => 4.9, "5" => 5.7, "6" => 6.6, "8" => 8.5, _ => null,
        },
        _ => null,
    };

    /// <summary>A draft, MTP (multi-token prediction), imatrix or projector file: a helper of the model, never the model itself.</summary>
    public static bool IsAuxiliary(string path)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(path);
        return name.Contains("mmproj", StringComparison.OrdinalIgnoreCase) || AuxiliaryPattern().IsMatch(name);
    }

    /// <summary>
    /// The parameter count of a repository: the Hub's metadata (<c>gguf.total</c> / <c>safetensors.total</c>) unless it disagrees with the size
    /// in the name ("27B") by more than a factor of two - the metadata then belongs to a helper file (a draft or MTP model, a projector) - else
    /// the name.
    /// </summary>
    public static long? ReconcileParameters(long? metadata, long? fromName) =>
        metadata is null ? fromName : fromName is null || Plausible(metadata, fromName.Value) ? metadata : fromName;

    /// <summary>Parameters derived from the real size of a main GGUF file (the largest single-file quantization with known bits per weight).</summary>
    public static long? ParametersFromFiles(IEnumerable<HfModelFile> files) =>
        files.Where(f => f.SizeBytes > 0 && FileProblem(f.Path) is null && BitsPerWeight(f.Quantization) is not null).OrderByDescending(f => f.SizeBytes)
            .Select(f => (long?)(f.SizeBytes * 8 / BitsPerWeight(f.Quantization)!.Value)).FirstOrDefault();

    /// <summary>Two parameter counts agree within a factor of two.</summary>
    private static bool Plausible(long? value, long reference) => value is { } v && v > 0 && reference > 0 && v <= reference * 2 && v * 2 >= reference;

    /// <summary>Estimated file size of a quantization of a model with <paramref name="parameters"/> parameters (null when unknown).</summary>
    public static long? EstimateFileBytes(long? parameters, string? quantization) =>
        parameters is { } p && BitsPerWeight(quantization) is { } bits ? (long)(p * bits / 8) : null;

    /// <summary>"Qwen3-4B" → 4e9, "SmolLM2-360M" → 3.6e8, "Mixtral-8x7B" → 5.6e10.</summary>
    public static long? ParametersFromName(string name)
    {
        var match = ParameterNamePattern().Match(name);
        if (!match.Success) return null;
        var value = double.Parse(match.Groups["n"].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture);
        if (match.Groups["x"].Success) value *= int.Parse(match.Groups["x"].Value, System.Globalization.CultureInfo.InvariantCulture);
        var unit = char.ToUpperInvariant(match.Groups["u"].Value[0]);
        return (long)(value * (unit == 'B' ? 1e9 : unit == 'M' ? 1e6 : 1e12));
    }

    private static string? Clean(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = new string(value.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return text.Length <= max ? text : text[..max];
    }

    /// <summary>Resolves <paramref name="revision"/> (branch, tag or commit; default main) and lists the repository's GGUF files.</summary>
    /// <exception cref="InvalidOperationException">Unknown or private repository; gated repository without access.</exception>
    public async Task<HfRepository> GetRepositoryAsync(string repository, string? revision, CancellationToken cancellationToken)
    {
        var id = NormalizeRepository(repository);
        revision = string.IsNullOrWhiteSpace(revision) ? "main" : revision.Trim();
        if (!RevisionPattern().IsMatch(revision) || revision.Contains("..", StringComparison.Ordinal)) throw new ArgumentException(ServiceMessages.ChatDownloadRepoInvalid);
        using var info = await GetJsonAsync($"api/models/{id}/revision/{Uri.EscapeDataString(revision)}", cancellationToken)
                         ?? throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadRepoNotFound, id));
        var root = info.RootElement;
        var commit = root.TryGetProperty("sha", out var sha) ? sha.GetString() : null;
        if (commit is null || !CommitPattern().IsMatch(commit)) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadRepoNotFound, id));
        var gated = root.TryGetProperty("gated", out var g) ? g.ValueKind switch { JsonValueKind.String => g.GetString(), JsonValueKind.True => "true", _ => null } : null;
        var tags = root.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Array ? t.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : [];
        var license = LicenseFromTags(tags);
        if (root.TryGetProperty("cardData", out var card) && card.ValueKind == JsonValueKind.Object && card.TryGetProperty("license", out var cardLicense)
            && cardLicense.ValueKind == JsonValueKind.String)
            license ??= cardLicense.GetString();

        using var tree = await GetJsonAsync($"api/models/{id}/tree/{commit}?recursive=true", cancellationToken, allowForbidden: true);
        var files = new List<HfModelFile>();
        var hasAccess = tree is not null;
        if (tree is not null)
        {
            foreach (var entry in tree.RootElement.EnumerateArray())
            {
                if (!entry.TryGetProperty("type", out var type) || type.GetString() != "file") continue;
                var path = entry.TryGetProperty("path", out var p) ? p.GetString() : null;
                if (path is null || !path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase)) continue;
                var size = Long(entry, "size");
                string? oid = null;
                if (entry.TryGetProperty("lfs", out var lfs) && lfs.ValueKind == JsonValueKind.Object)
                {
                    oid = lfs.TryGetProperty("oid", out var o) ? o.GetString() : null;
                    if (lfs.TryGetProperty("size", out var lfsSize) && lfsSize.TryGetInt64(out var s)) size = s;
                }
                var checksum = oid is not null && Sha256Pattern().IsMatch(oid) ? oid.ToLowerInvariant() : null;
                var problem = FileProblem(path);
                files.Add(new HfModelFile(path, size, checksum, Quantization(path), problem is null && checksum is not null, problem
                    ?? (checksum is null ? ServiceMessages.Format(ServiceMessages.ChatDownloadNoChecksum, path) : null)));
            }
        }
        var hit = ParseHit(root);
        var modelCard = hasAccess ? await ModelCardAsync(id, commit, cancellationToken) : null;
        return new HfRepository(id, commit, license, gated, files.OrderBy(f => f.SizeBytes).ToList(), hasAccess)
        {
            ModelCard = modelCard, Parameters = ParametersFromFiles(files) is { } fromFiles && !Plausible(hit?.Parameters, fromFiles) ? fromFiles : hit?.Parameters, Architecture = hit?.Architecture, ContextLength = hit?.ContextLength,
            Downloads = hit?.Downloads ?? 0, Likes = hit?.Likes ?? 0, LastModified = hit?.LastModified, Languages = hit?.Languages ?? [], BaseModel = hit?.BaseModel,
            Vision = hit?.Vision ?? (files.Any(f => ModelVision.IsProjectorFile(System.IO.Path.GetFileName(f.Path))) ? true : null),
            HasProjector = hit?.HasProjector == true || files.Any(f => ModelVision.IsProjectorFile(System.IO.Path.GetFileName(f.Path))),
        };
    }

    /// <summary>The first part of the repository's README.md at the commit (front matter removed, at most 64 KB read, about 3,000 characters kept).</summary>
    private async Task<string?> ModelCardAsync(string id, string commit, CancellationToken cancellationToken)
    {
        try
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(BaseUri, $"{id}/resolve/{commit}/README.md"));
            request.Headers.UserAgent.ParseAdd("ContextIndex-ModelAdmin/1");
            await AuthorizeAsync(request, cancellationToken);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var buffer = new byte[64 * 1024];
            var length = 0;
            int read;
            while (length < buffer.Length && (read = await stream.ReadAsync(buffer.AsMemory(length), cancellationToken)) > 0) length += read;
            return ModelCardExcerpt(System.Text.Encoding.UTF8.GetString(buffer, 0, length));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>README text without YAML front matter, HTML comments and raw HTML tags, cut at a paragraph near 3,000 characters.</summary>
    public static string? ModelCardExcerpt(string? readme)
    {
        if (string.IsNullOrWhiteSpace(readme)) return null;
        var text = readme.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (text.StartsWith("---\n", StringComparison.Ordinal) && text.IndexOf("\n---", 4, StringComparison.Ordinal) is var end and > 0)
            text = text[(text.IndexOf('\n', end + 1) is var after and > 0 ? after + 1 : end + 4)..];
        text = HtmlComment().Replace(text, "");
        text = ScriptOrStyle().Replace(text, "");
        text = HtmlTag().Replace(text, "");
        text = text.Trim();
        if (text.Length > 3000)
        {
            var cut = text.LastIndexOf("\n\n", 3000, StringComparison.Ordinal);
            text = text[..(cut > 1000 ? cut : 3000)].TrimEnd() + "\n\n…";
        }
        return text.Length == 0 ? null : text;
    }

    /// <summary>"org/name" from "org/name" or "https://huggingface.co/org/name[/...]".</summary>
    public static string NormalizeRepository(string? repository)
    {
        var value = (repository ?? "").Trim();
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            if (uri.Scheme != Uri.UriSchemeHttps || !string.Equals(uri.IdnHost, Host, StringComparison.OrdinalIgnoreCase) || !string.IsNullOrEmpty(uri.UserInfo))
                throw new ArgumentException(ServiceMessages.ChatDownloadRepoInvalid);
            var segments = uri.AbsolutePath.Trim('/').Split('/');
            if (segments.Length < 2) throw new ArgumentException(ServiceMessages.ChatDownloadRepoInvalid);
            value = segments[0] + "/" + segments[1];
        }
        if (!RepositoryIdPattern().IsMatch(value) || value.Contains("..", StringComparison.Ordinal)) throw new ArgumentException(ServiceMessages.ChatDownloadRepoInvalid);
        return value;
    }

    /// <summary>Parses a direct file link <c>https://huggingface.co/{org}/{repo}/(resolve|blob)/{revision}/{path}.gguf</c>.</summary>
    public static (string Repository, string Revision, string Path) ParseFileUrl(string? url)
    {
        if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.IdnHost, Host, StringComparison.OrdinalIgnoreCase) || !string.IsNullOrEmpty(uri.UserInfo) || !uri.IsDefaultPort)
            throw new ArgumentException(ServiceMessages.ChatDownloadUrlInvalid);
        var segments = uri.AbsolutePath.Trim('/').Split('/').Select(Uri.UnescapeDataString).ToArray();
        if (segments.Length < 5 || segments[2] is not ("resolve" or "blob")) throw new ArgumentException(ServiceMessages.ChatDownloadUrlInvalid);
        var repository = NormalizeRepository(segments[0] + "/" + segments[1]);
        var revision = segments[3];
        if (!RevisionPattern().IsMatch(revision)) throw new ArgumentException(ServiceMessages.ChatDownloadUrlInvalid);
        var path = string.Join('/', segments[4..]);
        ValidateRemotePath(path);
        return (repository, revision, path);
    }

    /// <summary>Every segment is a plain name (no traversal, no hidden or absolute parts) and the file is a .gguf file.</summary>
    public static void ValidateRemotePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 300) throw new ArgumentException(ServiceMessages.Format(ServiceMessages.ChatDownloadInvalidName, path));
        if (!path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException(ServiceMessages.ChatDownloadNotGguf);
        foreach (var segment in path.Split('/'))
            if (!SegmentPattern().IsMatch(segment) || segment is "." or "..")
                throw new ArgumentException(ServiceMessages.Format(ServiceMessages.ChatDownloadInvalidName, path));
    }

    /// <summary>Why a GGUF file cannot be used as a chat model (null when it can).</summary>
    public static string? FileProblem(string path)
    {
        var name = System.IO.Path.GetFileName(path);
        if (SplitPattern().IsMatch(name)) return ServiceMessages.ChatDownloadSplitUnsupported;
        if (name.Contains("mmproj", StringComparison.OrdinalIgnoreCase)) return ServiceMessages.ChatDownloadProjectorUnsupported;
        if (AuxiliaryPattern().IsMatch(System.IO.Path.GetFileNameWithoutExtension(name))) return ServiceMessages.ChatDownloadAuxiliaryUnsupported;
        try { ValidateRemotePath(path); }
        catch (ArgumentException ex) { return ex.Message; }
        return null;
    }

    public static string? Quantization(string path)
    {
        var match = QuantizationPattern().Match(System.IO.Path.GetFileNameWithoutExtension(path));
        return match.Success ? match.Value.ToUpperInvariant() : null;
    }

    public static string? LicenseFromTags(IEnumerable<string> tags) =>
        tags.FirstOrDefault(t => t.StartsWith("license:", StringComparison.Ordinal)) is { } tag ? tag["license:".Length..] : null;

    /// <summary>Adds the access token for requests to huggingface.co itself.</summary>
    public async Task AuthorizeAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is null || request.RequestUri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(request.RequestUri.IdnHost, Host, StringComparison.OrdinalIgnoreCase)) return;
        var token = await secrets.GetAsync(ChatSecrets.HuggingFaceToken, cancellationToken);
        if (!string.IsNullOrEmpty(token)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private async Task<JsonDocument?> GetJsonAsync(string relative, CancellationToken cancellationToken, bool allowForbidden = false)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(BaseUri, relative));
        request.Headers.UserAgent.ParseAdd("ContextIndex-ModelAdmin/1");
        request.Headers.Accept.ParseAdd("application/json");
        await AuthorizeAsync(request, cancellationToken);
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
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var buffer = new MemoryStream();
            var chunk = new byte[16384];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > MaxMetadataBytes) throw new InvalidDataException("The Hugging Face response is too large.");
                buffer.Write(chunk, 0, read);
            }
            buffer.Position = 0;
            return await JsonDocument.ParseAsync(buffer, default, cancellationToken);
        }
    }

    private static long Long(JsonElement element, string name) => element.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? number : 0;

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,95}/[A-Za-z0-9][A-Za-z0-9._-]{0,95}$", RegexOptions.CultureInvariant)]
    internal static partial Regex RepositoryIdPattern();

    /// <summary>Helper files by name: draft models, MTP (multi-token prediction, also "FastMTP") heads and imatrix data.</summary>
    [GeneratedRegex(@"(?:^|[-_.])(?:draft|imatrix|(?:fast)?mtp)(?:[-_.]|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AuxiliaryPattern();

    [GeneratedRegex(@"^(?:UD-)?Q(?<n>[2-8])_K_[A-Z]+$", RegexOptions.CultureInvariant)]
    private static partial Regex KQuantPattern();

    [GeneratedRegex(@"^[a-z]{2,3}$", RegexOptions.CultureInvariant)]
    private static partial Regex LanguagePattern();

    [GeneratedRegex(@"(?<![A-Za-z0-9.])(?:(?<x>\d{1,2})x)?(?<n>\d{1,4}(?:[.,]\d{1,2})?)(?<u>[BbMmTt])(?![A-Za-z0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex ParameterNamePattern();

    [GeneratedRegex(@"<!--[\s\S]*?-->", RegexOptions.CultureInvariant)]
    private static partial Regex HtmlComment();

    [GeneratedRegex(@"<(script|style)\b[^>]*>[\s\S]*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ScriptOrStyle();

    [GeneratedRegex(@"</?[A-Za-z][^>]{0,500}>", RegexOptions.CultureInvariant)]
    private static partial Regex HtmlTag();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._/-]{0,99}$", RegexOptions.CultureInvariant)]
    private static partial Regex RevisionPattern();

    [GeneratedRegex(@"^[0-9a-f]{40}$", RegexOptions.CultureInvariant)]
    internal static partial Regex CommitPattern();

    [GeneratedRegex(@"^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant)]
    internal static partial Regex Sha256Pattern();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._+-]{0,199}$", RegexOptions.CultureInvariant)]
    private static partial Regex SegmentPattern();

    [GeneratedRegex(@"-\d{5}-of-\d{5}\.gguf$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SplitPattern();

    [GeneratedRegex(@"(?<![A-Za-z0-9])(?:UD-)?(?:IQ\d_[A-Z]+|Q\d_K_[A-Z]+|Q\d_K|Q\d_\d|Q\d_0|BF16|F16|F32|MXFP4)(?![A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuantizationPattern();
}
