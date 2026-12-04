// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.Updates;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// Local stand-ins for the two outbound services the new feature pages talk to, so the documentation needs no network: the Hugging Face
/// Hub (search, repository metadata, file listing and file downloads with ranges) and the GitHub release feed of the update check. They
/// replace the primary handler of the product's own named HTTP clients (<see cref="HuggingFaceClient.HttpClientName"/>,
/// <see cref="GitHubReleaseClient.HttpClientName"/>); everything above the handler (parsing, compatibility checks, checksums, the
/// download, the trial inference, the security flag of a release) is the product's real code.
/// <para>
/// The Hub holds four repositories:
/// <list type="bullet">
/// <item><c>Xenova/multilingual-e5-small</c>: the ONNX conversion of the catalog's default model, served from the files of the model cache
/// (the int8 graph and the real tokenizer), with the configuration of the original model; compatible, so it can be checked and
/// installed for real.</item>
/// <item><c>intfloat/multilingual-e5-small</c>: the base model, only its sentence-transformers configuration (mean pooling, normalized,
/// 512 tokens), which the check reads for the conversion.</item>
/// <item><c>example-org/e5-small-onnx-no-tokenizer</c>: an example repository (named as such) with the same graph but without a
/// tokenizer: the check refuses it.</item>
/// <item><c>example-org/Example-Chat-4B-Instruct-GGUF</c>: an example chat repository (named as such) for the chat model search; its files
/// are never downloaded.</item>
/// </list>
/// The release feed lists one newer release whose notes have a Security section; its notes say that it is an example of this feed.
/// </para>
/// </summary>
public sealed class DocsStandIns
{
    public const string CompatibleRepository = "Xenova/multilingual-e5-small";
    public const string CompatibleFile = "onnx/model_quantized.onnx";
    public const string BaseRepository = "intfloat/multilingual-e5-small";
    public const string IncompatibleRepository = "example-org/e5-small-onnx-no-tokenizer";
    public const string SearchQuery = "e5-small";
    /// <summary>The example GGUF repository of the chat model search (named as such), and its recommended file.</summary>
    public const string ChatRepository = "example-org/Example-Chat-4B-Instruct-GGUF";
    public const string ChatSearchQuery = "Example-Chat";
    private const long ChatParameters = 4_020_000_000;

    /// <summary>The repository of the update check (the product's GitHub repository).</summary>
    public const string ReleaseRepository = "context-index/ContextIndex";
    public const string ReleaseVersion = "0.9.1";

    private readonly Dictionary<string, Repo> repos = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> hashes = new(StringComparer.Ordinal);

    private sealed record Repo(string Id, string Sha, string License, string Pipeline, string Library, string[] Tags, string? BaseModel,
        Dictionary<string, Func<Stream>> Files, Dictionary<string, long> Sizes);

    public DocsStandIns(string cacheDirectory)
    {
        var model = Path.Combine(cacheDirectory, "models", "multilingual-e5-small");
        var onnx = Path.Combine(model, "model.onnx");
        var tokenizer = Path.Combine(model, "tokenizer.json");
        Available = File.Exists(onnx) && File.Exists(tokenizer);

        var config = Json(new JsonObject
        {
            ["architectures"] = new JsonArray("BertModel"), ["model_type"] = "bert", ["hidden_size"] = 384, ["num_hidden_layers"] = 12,
            ["num_attention_heads"] = 12, ["intermediate_size"] = 1536, ["max_position_embeddings"] = 512, ["vocab_size"] = 250037,
        });
        var tokenizerConfig = Json(new JsonObject { ["model_max_length"] = 512, ["tokenizer_class"] = "XLMRobertaTokenizer" });
        string[] languages = ["multilingual", "af", "ar", "bg", "de", "el", "en", "es", "fr", "it", "ja", "pt", "ru", "tr", "zh"];

        Add(CompatibleRepository, "mit", "feature-extraction", "transformers.js",
            ["transformers.js", "onnx", "bert", "feature-extraction", .. languages, "license:mit", "base_model:" + BaseRepository], BaseRepository,
            new()
            {
                ["config.json"] = Text(config),
                ["tokenizer_config.json"] = Text(tokenizerConfig),
                ["tokenizer.json"] = () => File.OpenRead(tokenizer),
                [CompatibleFile] = () => File.OpenRead(onnx),
            });
        Add(BaseRepository, "mit", "sentence-similarity", "sentence-transformers",
            ["sentence-transformers", "pytorch", "onnx", "bert", "sentence-similarity", .. languages, "license:mit"], null,
            new()
            {
                ["config.json"] = Text(config),
                ["modules.json"] = Text(Json(new JsonArray(
                    new JsonObject { ["idx"] = 0, ["name"] = "0", ["path"] = "", ["type"] = "sentence_transformers.models.Transformer" },
                    new JsonObject { ["idx"] = 1, ["name"] = "1", ["path"] = "1_Pooling", ["type"] = "sentence_transformers.models.Pooling" },
                    new JsonObject { ["idx"] = 2, ["name"] = "2", ["path"] = "2_Normalize", ["type"] = "sentence_transformers.models.Normalize" }))),
                ["1_Pooling/config.json"] = Text(Json(new JsonObject
                {
                    ["word_embedding_dimension"] = 384, ["pooling_mode_cls_token"] = false, ["pooling_mode_mean_tokens"] = true,
                    ["pooling_mode_max_tokens"] = false, ["pooling_mode_mean_sqrt_len_tokens"] = false,
                })),
                ["sentence_bert_config.json"] = Text(Json(new JsonObject { ["max_seq_length"] = 512, ["do_lower_case"] = false })),
            });
        AddChatRepository();
        Add(IncompatibleRepository, "mit", "feature-extraction", "transformers.js",
            ["transformers.js", "onnx", "bert", "feature-extraction", .. languages, "license:mit", "base_model:" + BaseRepository], BaseRepository,
            new()
            {
                ["config.json"] = Text(config),
                [CompatibleFile] = () => File.OpenRead(onnx),
            });
    }

    /// <summary>The example chat repository: its listed file sizes are those of a 4 B model; nothing of it is ever downloaded.</summary>
    private void AddChatRepository()
    {
        var files = new Dictionary<string, long>(StringComparer.Ordinal)
        {
            ["Example-Chat-4B-Instruct-Q4_K_M.gguf"] = 2_497_280_256,
            ["Example-Chat-4B-Instruct-Q8_0.gguf"] = 4_280_405_600,
        };
        Add(ChatRepository, "apache-2.0", "text-generation", "gguf", ["gguf", "conversational", "en", "license:apache-2.0"], null,
            files.Keys.ToDictionary(f => f, f => Text("example " + f), StringComparer.Ordinal));
        foreach (var (file, size) in files) repos[ChatRepository].Sizes[file] = size;
    }

    /// <summary>False when the model cache lacks the default model's files (the Hugging Face shots are then skipped).</summary>
    public bool Available { get; }

    /// <summary>Puts the stand-ins in place of the real services' network access, in a documentation host.</summary>
    public void Register(IServiceCollection services)
    {
        services.AddHttpClient(HuggingFaceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new Handler(this));
        services.AddHttpClient(GitHubReleaseClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new Handler(this));
    }

    private void Add(string id, string license, string pipeline, string library, string[] tags, string? baseModel, Dictionary<string, Func<Stream>> files)
    {
        var sizes = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var (path, open) in files)
        {
            using var stream = open();
            sizes[path] = stream.Length;
        }
        var sha = Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes("docs-stand-in:" + id)));
        repos[id] = new Repo(id, sha, license, pipeline, library, tags, baseModel, files, sizes);
    }

    private static string Json(JsonNode node) => node.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

    private static Func<Stream> Text(string content) => () => new MemoryStream(Encoding.UTF8.GetBytes(content));

    private string Sha256(Repo repo, string path) => hashes.GetOrAdd(repo.Id + "/" + path, _ =>
    {
        using var stream = repo.Files[path]();
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    });

    // ---------------------------------------------------------------- Hub responses

    private JsonObject Hit(Repo repo, bool revision)
    {
        var hit = new JsonObject
        {
            ["_id"] = repo.Sha[..24], ["id"] = repo.Id, ["modelId"] = repo.Id, ["private"] = false, ["gated"] = false,
            ["pipeline_tag"] = repo.Pipeline, ["library_name"] = repo.Library, ["lastModified"] = "2026-10-01T00:00:00.000Z",
            ["tags"] = new JsonArray(repo.Tags.Select(t => (JsonNode)t).ToArray()),
            ["siblings"] = new JsonArray(repo.Files.Keys.Order(StringComparer.Ordinal).Select(p => (JsonNode)new JsonObject { ["rfilename"] = p }).ToArray()),
            ["config"] = new JsonObject { ["model_type"] = "bert", ["architectures"] = new JsonArray("BertModel") },
            ["cardData"] = repo.BaseModel is null
                ? new JsonObject { ["license"] = repo.License }
                : new JsonObject { ["license"] = repo.License, ["base_model"] = repo.BaseModel },
        };
        if (repo.Id == ChatRepository)
            hit["gguf"] = new JsonObject { ["total"] = ChatParameters, ["architecture"] = "llama", ["context_length"] = 32768 };
        if (revision) hit["sha"] = repo.Sha;
        return hit;
    }

    private JsonArray Tree(Repo repo) => new(repo.Files.Keys.Order(StringComparer.Ordinal).Select(path => (JsonNode)new JsonObject
    {
        ["type"] = "file", ["path"] = path, ["size"] = repo.Sizes[path], ["oid"] = repo.Sha,
        ["lfs"] = new JsonObject { ["oid"] = Sha256(repo, path), ["size"] = repo.Sizes[path], ["pointerSize"] = 134 },
    }).ToArray());

    private HttpResponseMessage Hub(HttpRequestMessage request)
    {
        var uri = request.RequestUri!;
        var path = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        if (path == "api/models")
        {
            var search = query["search"] ?? "";
            var pipeline = query["pipeline_tag"];
            var hits = repos.Values
                .Where(r => query.GetValues("filter")?.Contains("onnx") != true || r.Files.Keys.Any(f => f.EndsWith(".onnx", StringComparison.Ordinal)))
                .Where(r => pipeline is null || r.Pipeline == pipeline)
                .Where(r => search.Length == 0 || r.Id.Contains(search, StringComparison.OrdinalIgnoreCase))
                .Select(r => (JsonNode)Hit(r, revision: true)).ToArray();
            return JsonResponse(new JsonArray(hits).ToJsonString());
        }
        var parts = path.Split('/');
        if (parts.Length >= 5 && parts[0] == "api" && parts[1] == "models" && repos.TryGetValue(parts[2] + "/" + parts[3], out var repo))
        {
            if (parts[4] == "revision") return JsonResponse(Hit(repo, revision: true).ToJsonString());
            if (parts[4] == "tree") return JsonResponse(Tree(repo).ToJsonString());
        }
        if (parts.Length >= 5 && parts[2] == "resolve" && repos.TryGetValue(parts[0] + "/" + parts[1], out repo))
        {
            var file = string.Join('/', parts.Skip(4));
            if (repo.Files.TryGetValue(file, out var open)) return FileResponse(open, repo.Sizes[file], request.Headers.Range);
        }
        return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"error\":\"Repository not found\"}") };
    }

    private static HttpResponseMessage FileResponse(Func<Stream> open, long size, RangeHeaderValue? range)
    {
        if (range?.Ranges.FirstOrDefault() is not { } r)
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(open()) { Headers = { ContentLength = size } } };
        var from = r.From ?? 0;
        var to = Math.Min(r.To ?? size - 1, size - 1);
        if (from >= size) return new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable);
        var bytes = new byte[to - from + 1];
        using (var stream = open())
        {
            stream.Seek(from, SeekOrigin.Begin);
            stream.ReadExactly(bytes);
        }
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentRange = new ContentRangeHeaderValue(from, to, size);
        return new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = content };
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    // ---------------------------------------------------------------- release feed

    private static HttpResponseMessage Releases(HttpRequestMessage request)
    {
        if (!request.RequestUri!.AbsolutePath.EndsWith("/releases", StringComparison.Ordinal))
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        var body = new StringBuilder()
            .Append("This is an example release of the documentation generator's local release feed, not a published release.\n\n")
            .Append("### Security\n\n")
            .Append("- Example entry: the notes of a release that fixes a security issue have a Security section, as this one.\n\n")
            .Append("### Fixed\n\n")
            .Append("- Example entry.\n").ToString();
        var release = new JsonObject
        {
            ["tag_name"] = "v" + ReleaseVersion, ["name"] = "ContextIndex " + ReleaseVersion, ["draft"] = false, ["prerelease"] = false,
            ["published_at"] = "2026-11-24T08:00:00Z", ["html_url"] = $"https://github.com/{ReleaseRepository}/releases/tag/v{ReleaseVersion}",
            ["body"] = body, ["assets"] = new JsonArray(),
        };
        var response = JsonResponse(new JsonArray(release).ToJsonString());
        response.Headers.ETag = new EntityTagHeaderValue("\"docs-release-feed\"");
        return response;
    }

    private sealed class Handler(DocsStandIns standIns) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var host = request.RequestUri?.Host ?? "";
            var response = host.Equals("huggingface.co", StringComparison.OrdinalIgnoreCase) ? standIns.Hub(request)
                : host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase) ? Releases(request)
                : new HttpResponseMessage(HttpStatusCode.NotFound);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }
}
