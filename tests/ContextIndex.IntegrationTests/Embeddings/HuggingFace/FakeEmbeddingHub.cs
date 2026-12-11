// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace ContextIndex.IntegrationTests.Embeddings.HuggingFace;

/// <summary>
/// A simulated Hugging Face Hub for embedding models: the search API (recorded answers), revision and tree of a repository with a real tiny
/// ONNX model (inline weights, external weights, and one with a wrong output), its sentence-transformers files and a WordPiece tokenizer;
/// /resolve/ redirects LFS files to a CDN host (with X-Linked-ETag) and small files to a relative cache path, ranges are honoured. Only the
/// network is replaced: the client, the checks, the download service and ONNX Runtime are the production code.
/// </summary>
public sealed class FakeEmbeddingHub : HttpMessageHandler
{
    public const string Repository = "acme/tiny-embed";
    /// <summary>An ONNX conversion without sentence-transformers files that names <see cref="Repository"/> as its base model.</summary>
    public const string ExportRepository = "acme/tiny-embed-onnx";
    public const string Commit = "abcdefabcdefabcdefabcdefabcdefabcdefabcd";
    public const string Cdn = "us.aws.cdn.hf.co";

    public ConcurrentQueue<HttpRequestMessage> Requests { get; } = new();
    public string License { get; set; } = "mit";
    public bool Gated { get; set; }
    public bool CorruptModel { get; set; }
    public bool SupportRanges { get; set; } = true;
    /// <summary>Where LFS files redirect (default: the allowed CDN).</summary>
    public string CdnBase { get; set; } = "https://" + Cdn + "/xet-bridge-us/";
    /// <summary>The vector size 1_Pooling/config.json declares (the model has 8: another value makes the trial inference fail).</summary>
    public int DeclaredDimensions { get; set; } = 8;
    /// <summary>Bytes of model.onnx served before the transfer stalls (0: all).</summary>
    public int StopAfter { get; set; }
    public TaskCompletionSource StopReached { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void ResetStop()
    {
        StopAfter = 0;
        StopReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public static readonly byte[] Model = TinyOnnx.Build(new TinyOnnx.Options { PaddingBytes = 64 * 1024 }).Model;
    public static readonly (byte[] Model, byte[]? Data) External = TinyOnnx.Build(new TinyOnnx.Options { ExternalDataFile = "model_ext.onnx_data" });
    public static readonly byte[] Logits = TinyOnnx.Build(new TinyOnnx.Options { OutputName = "logits" }).Model;
    public static readonly byte[] Tokenizer = Encoding.UTF8.GetBytes(TokenizerJson);

    private Dictionary<string, byte[]> Files => new(StringComparer.Ordinal)
    {
        ["onnx/model.onnx"] = Model,
        ["onnx/model_ext.onnx"] = External.Model,
        ["onnx/model_ext.onnx_data"] = External.Data!,
        ["onnx/model_logits.onnx"] = Logits,
        ["tokenizer.json"] = Tokenizer,
        ["modules.json"] = """[{"idx":0,"name":"0","path":"","type":"sentence_transformers.models.Transformer"},{"idx":1,"name":"1","path":"1_Pooling","type":"sentence_transformers.models.Pooling"},{"idx":2,"name":"2","path":"2_Normalize","type":"sentence_transformers.models.Normalize"}]"""u8.ToArray(),
        ["1_Pooling/config.json"] = Encoding.UTF8.GetBytes($$"""{"word_embedding_dimension": {{DeclaredDimensions}}, "pooling_mode_cls_token": false, "pooling_mode_mean_tokens": true, "pooling_mode_max_tokens": false}"""),
        ["sentence_bert_config.json"] = """{"max_seq_length": 128, "do_lower_case": false}"""u8.ToArray(),
        ["config_sentence_transformers.json"] = """{"prompts": {"query": "query: ", "document": "passage: "}, "default_prompt_name": null}"""u8.ToArray(),
        ["config.json"] = """{"model_type": "bert", "hidden_size": 8, "max_position_embeddings": 512}"""u8.ToArray(),
    };

    private Dictionary<string, byte[]> FilesOf(string repository) => repository == ExportRepository
        ? Files.Where(f => f.Key is "onnx/model.onnx" or "tokenizer.json" or "config.json").ToDictionary(f => f.Key, f => f.Value, StringComparer.Ordinal)
        : Files;

    /// <summary>Files stored in LFS (SHA-256 object ids); the others are plain git files (blob SHA-1).</summary>
    private static bool Lfs(string path) => path.EndsWith(".onnx", StringComparison.Ordinal) || path.EndsWith("_data", StringComparison.Ordinal);

    public static string Sha256(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    public static string GitSha1(byte[] data) =>
        Convert.ToHexStringLower(SHA1.HashData([.. Encoding.ASCII.GetBytes($"blob {data.Length}\0"), .. data]));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Enqueue(request);
        var uri = request.RequestUri!;
        var path = Uri.UnescapeDataString(uri.AbsolutePath);
        if (uri.Host == "huggingface.co" && path == "/api/models")
        {
            var filters = System.Web.HttpUtility.ParseQueryString(uri.Query);
            var pipeline = filters["pipeline_tag"];
            if (pipeline == "feature-extraction" && filters["search"] == "tiny" && filters.GetValues("filter")?.Contains("onnx") != true)
                return Json($$"""[{"id":"acme/tiny-decoder","sha":"{{Commit}}","siblings":[{"rfilename":"onnx/decoder_model.onnx"}]}]""");
            var recorded = Path.Combine(AppContext.BaseDirectory, "TestData", "huggingface", $"search-{pipeline}.json");
            if (File.Exists(recorded)) return Json(File.ReadAllText(recorded));
            // Without the recorded answers (the browser tests): this repository as the only hit of the sentence-similarity pipeline.
            if (pipeline != "sentence-similarity") return Json("[]");
            var files = string.Join(",", Files.Keys.Select(k => $$"""{"rfilename":"{{k}}"}"""));
            return Json($$"""
                [{"id":"{{Repository}}","downloads":1234,"likes":56,"lastModified":"2026-10-01T10:00:00.000Z","gated":false,"pipeline_tag":"sentence-similarity",
                  "library_name":"sentence-transformers","tags":["sentence-transformers","onnx","bert","sentence-similarity","en","de","license:{{License}}"],
                  "config":{"model_type":"bert"},"safetensors":{"total":256},"siblings":[{{files}}]}]
                """);
        }
        foreach (var repository in new[] { Repository, ExportRepository })
        {
            var files = FilesOf(repository);
            if (uri.Host == "huggingface.co" && (path == $"/api/models/{repository}/revision/main" || path == $"/api/models/{repository}/revision/{Commit}"))
            {
                var siblings = string.Join(",", files.Keys.Select(k => $$"""{"rfilename":"{{k}}"}"""));
                var export = repository == ExportRepository;
                return Json($$"""
                    {"id":"{{repository}}","sha":"{{Commit}}","gated":{{(Gated ? "\"manual\"" : "false")}},"pipeline_tag":"{{(export ? "feature-extraction" : "sentence-similarity")}}",
                     "library_name":"{{(export ? "transformers.js" : "sentence-transformers")}}","downloads":1234,"likes":56,"lastModified":"2026-10-01T10:00:00.000Z",
                     "tags":["onnx","bert","en","de"{{(export ? $",\"base_model:{Repository}\"" : $",\"license:{License}\"")}}],
                     "config":{"model_type":"bert"},"siblings":[{{siblings}}]}
                    """);
            }
            if (uri.Host == "huggingface.co" && path == $"/api/models/{repository}/tree/{Commit}")
            {
                if (Gated && request.Headers.Authorization is null) return new HttpResponseMessage(HttpStatusCode.Forbidden);
                var entries = files.Select(f => Lfs(f.Key)
                    ? $$"""{"type":"file","oid":"{{GitSha1(f.Value)}}","size":{{f.Value.Length}},"lfs":{"oid":"{{Sha256(f.Value)}}","size":{{f.Value.Length}},"pointerSize":133},"path":"{{f.Key}}"}"""
                    : $$"""{"type":"file","oid":"{{GitSha1(f.Value)}}","size":{{f.Value.Length}},"path":"{{f.Key}}"}""");
                return Json("[" + string.Join(",", entries.Append("""{"type":"directory","oid":"0000000000000000000000000000000000000000","size":0,"path":"onnx"}""")) + "]");
            }
            var prefix = $"/{repository}/resolve/{Commit}/";
            if (uri.Host == "huggingface.co" && path.StartsWith(prefix, StringComparison.Ordinal))
            {
                var file = path[prefix.Length..];
                if (!files.TryGetValue(file, out var data)) return new HttpResponseMessage(HttpStatusCode.NotFound);
                if (Gated && request.Headers.Authorization is null) return new HttpResponseMessage(HttpStatusCode.Unauthorized);
                if (Lfs(file))
                {
                    var redirect = new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri(CdnBase + Sha256(data)) } };
                    redirect.Headers.TryAddWithoutValidation("X-Linked-ETag", $"\"{Sha256(data)}\"");
                    return redirect;
                }
                return new HttpResponseMessage(HttpStatusCode.TemporaryRedirect)
                {
                    Headers = { Location = new Uri("/api/resolve-cache/models/" + repository + "/" + Commit + "/" + Uri.EscapeDataString(file), UriKind.Relative) },
                };
            }
            var cache = $"/api/resolve-cache/models/{repository}/{Commit}/";
            if (uri.Host == "huggingface.co" && path.StartsWith(cache, StringComparison.Ordinal))
                return files.TryGetValue(path[cache.Length..], out var data) ? Serve(request, data, stall: false) : new HttpResponseMessage(HttpStatusCode.NotFound);
        }
        if (uri.Host == Cdn)
        {
            var sha = path[(path.LastIndexOf('/') + 1)..];
            var match = Files.FirstOrDefault(f => Sha256(f.Value) == sha);
            if (match.Value is null) return new HttpResponseMessage(HttpStatusCode.NotFound);
            var data = CorruptModel && match.Key == "onnx/model.onnx" ? match.Value.Select((b, i) => i == match.Value.Length / 2 ? (byte)(b ^ 0xFF) : b).ToArray() : match.Value;
            return await Task.FromResult(Serve(request, data, stall: match.Key == "onnx/model.onnx"));
        }
        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private HttpResponseMessage Serve(HttpRequestMessage request, byte[] data, bool stall)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK);
        long from = 0, to = data.Length - 1;
        if (SupportRanges && request.Headers.Range?.Ranges.FirstOrDefault() is { From: { } start } range)
        {
            from = start;
            to = Math.Min(range.To ?? data.Length - 1, data.Length - 1);
            response.StatusCode = HttpStatusCode.PartialContent;
        }
        var slice = data[(int)from..(int)(to + 1)];
        // Only downloads stall (open ranges or none); the check's bounded range requests are served.
        if (stall && StopAfter > 0 && StopAfter < slice.Length && request.Headers.Range?.Ranges.FirstOrDefault()?.To is null)
        {
            response.Content = new StreamContent(new StallingStream(slice, StopAfter, StopReached));
            response.Content.Headers.ContentLength = slice.Length;
        }
        else response.Content = new ByteArrayContent(slice);
        if (response.StatusCode == HttpStatusCode.PartialContent) response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, to, data.Length);
        return response;
    }

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>Serves <c>limit</c> bytes, then blocks until the read is cancelled.</summary>
    private sealed class StallingStream(byte[] data, int limit, TaskCompletionSource reached) : Stream
    {
        private int position;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => data.Length;
        public override long Position { get => position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (position >= limit)
            {
                reached.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            var count = Math.Min(buffer.Length, limit - position);
            data.AsMemory(position, count).CopyTo(buffer);
            position += count;
            return count;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>A WordPiece tokenizer whose ids fit the tiny model's 32-entry embedding table.</summary>
    public const string TokenizerJson = """
        {
          "version": "1.0", "truncation": null, "padding": null,
          "added_tokens": [
            { "id": 0, "content": "[PAD]", "special": true }, { "id": 1, "content": "[UNK]", "special": true },
            { "id": 2, "content": "[CLS]", "special": true }, { "id": 3, "content": "[SEP]", "special": true } ],
          "normalizer": { "type": "BertNormalizer", "clean_text": true, "handle_chinese_chars": true, "strip_accents": null, "lowercase": true },
          "pre_tokenizer": { "type": "BertPreTokenizer" },
          "post_processor": { "type": "TemplateProcessing",
            "single": [ { "SpecialToken": { "id": "[CLS]", "type_id": 0 } }, { "Sequence": { "id": "A", "type_id": 0 } }, { "SpecialToken": { "id": "[SEP]", "type_id": 0 } } ],
            "special_tokens": { "[CLS]": { "id": "[CLS]", "ids": [2], "tokens": ["[CLS]"] }, "[SEP]": { "id": "[SEP]", "ids": [3], "tokens": ["[SEP]"] } } },
          "model": { "type": "WordPiece", "unk_token": "[UNK]", "continuing_subword_prefix": "##", "max_input_chars_per_word": 100,
            "vocab": { "[PAD]": 0, "[UNK]": 1, "[CLS]": 2, "[SEP]": 3, "order": 4, "##s": 5, "cancel": 6, "##led": 7, "the": 8, "was": 9, ".": 10, "/": 11,
                       "bestellung": 12, "storniert": 13, "contextindex": 14, "trial": 15, ":": 16, "query": 17, "passage": 18 } }
        }
        """;
}
