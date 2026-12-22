// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// Whether a chat model accepts images, from every source and never guessed: the projector file (mmproj) next to a local GGUF model, the
/// catalog's field, Hugging Face (pipeline tag, tags, a projector file, vision_config), Ollama's <c>/api/show</c> capabilities (asked once per
/// model version) and the model metadata of OpenAI-compatible endpoints; unknown when nothing says so.
/// </summary>
public sealed class ModelVisionTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ci-vision-" + Guid.NewGuid().ToString("N"));

    public ModelVisionTests() => Directory.CreateDirectory(root);

    public void Dispose()
    {
        try { Directory.Delete(root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // ------------------------------------------------------------------ local models: the projector file

    private ChatModelStore Store()
    {
        var options = new ContextIndexOptions();
        options.Chat.ModelsDirectory = Path.Combine(root, "chat-models");
        Directory.CreateDirectory(options.Chat.ModelsDirectory);
        return new ChatModelStore(new DataPaths(Path.Combine(root, "data")), options, NullLogger<ChatModelStore>.Instance);
    }

    private static void File(string directory, string name, int bytes)
    {
        Directory.CreateDirectory(directory);
        System.IO.File.WriteAllBytes(Path.Combine(directory, name), new byte[bytes]);
    }

    [Fact]
    public void A_local_model_reads_images_only_with_its_projector_file_next_to_it()
    {
        var store = Store();
        var vision = Path.Combine(store.ModelsDirectory, "my-vision-model");
        // The projector is larger than the model here: it must still never be taken for the model itself.
        File(vision, "my-vision-model-Q4_K_M.gguf", 1000);
        File(vision, "mmproj-my-vision-model-f16.gguf", 4000);
        File(Path.Combine(store.ModelsDirectory, "text-only"), "text-only-Q4_K_M.gguf", 1000);

        var withProjector = store.Find("my-vision-model")!;
        Assert.Equal("my-vision-model-Q4_K_M.gguf", withProjector.FileName);
        Assert.Equal("mmproj-my-vision-model-f16.gguf", withProjector.ProjectorFileName);
        Assert.True(withProjector.Vision);
        Assert.Equal(VisionSources.Projector, withProjector.VisionSource);

        var textOnly = store.Find("text-only")!;
        Assert.Null(textOnly.ProjectorFileName);
        Assert.False(textOnly.Vision);
        Assert.Equal(VisionSources.Projector, textOnly.VisionSource);

        // The listing of the store says the same (the local backend's options are built from it).
        Assert.Equal(new bool?[] { true, false }, store.List().OrderBy(m => m.Id == "text-only").Select(m => m.Vision));
    }

    [Fact]
    public void A_folder_with_only_a_projector_holds_no_model()
    {
        var store = Store();
        File(Path.Combine(store.ModelsDirectory, "projector-only"), "mmproj-model-f16.gguf", 1000);
        Assert.Null(store.Find("projector-only"));
        Assert.Empty(store.List());
    }

    [Fact]
    public void With_several_projectors_the_one_named_like_the_model_is_taken()
    {
        var store = Store();
        var folder = Path.Combine(store.ModelsDirectory, "gemma");
        File(folder, "gemma-3-4b-it-Q4_K_M.gguf", 1000);
        File(folder, "mmproj-other-f16.gguf", 900);
        File(folder, "gemma-3-4b-it-mmproj-f16.gguf", 800);
        Assert.Equal("gemma-3-4b-it-mmproj-f16.gguf", store.Find("gemma")!.ProjectorFileName);
    }

    [Theory]
    [InlineData("mmproj-model-f16.gguf", true)]
    [InlineData("gemma-3-4b-it-MMPROJ-Q8_0.gguf", true)]
    [InlineData("mmproj-model-f16.bin", false)]
    [InlineData("qwen3-4b-Q4_K_M.gguf", false)]
    public void Projector_files_are_recognized_by_name(string name, bool projector) => Assert.Equal(projector, ModelVision.IsProjectorFile(name));

    // ------------------------------------------------------------------ the catalog

    [Fact]
    public void The_catalog_says_which_models_read_images_and_an_installation_without_projector_says_it_is_missing()
    {
        var gemma = ChatModelCatalog.Find("gemma-3-4b-it-q4km")!;
        Assert.True(gemma.Vision);
        Assert.Equal(new ModelVision(true, VisionSources.Catalog), ModelVision.OfCatalog(gemma));
        // Every built-in entry states it (true or false); only operator entries may leave it unknown.
        Assert.All(ChatModelCatalog.Models, m => Assert.NotNull(m.Vision));
        Assert.Equal(new[] { "gemma-3-4b-it-q4km", "qwen3-vl-2b-instruct-q4km", "qwen3-vl-8b-instruct-q4km" }, ChatModelCatalog.Models.Where(m => m.Vision == true).Select(m => m.Id));
        Assert.Equal(ModelVision.Unknown, ModelVision.OfCatalog(gemma with { Vision = null }));

        var installed = new InstalledChatModel
        {
            Id = gemma.Id, DisplayName = gemma.DisplayName, FileName = gemma.FileName, FilePath = gemma.FileName, SizeBytes = gemma.SizeBytes,
            Source = ChatModelSources.Catalog, CatalogId = gemma.Id,
        };
        Assert.True(ModelVision.NeedsProjector(gemma, installed));
        Assert.False(installed.Vision);
        Assert.False(ModelVision.NeedsProjector(gemma, installed with { ProjectorFileName = "mmproj-model-f16.gguf" }));
        Assert.True((installed with { ProjectorFileName = "mmproj-model-f16.gguf" }).Vision);
        Assert.False(ModelVision.NeedsProjector(gemma, null));
        Assert.False(ModelVision.NeedsProjector(ChatModelCatalog.Find("qwen3-4b-q4km")!, installed));
    }

    // ------------------------------------------------------------------ Hugging Face

    private static HfRepositoryHit Hit(string json) => HuggingFaceClient.ParseHit(JsonDocument.Parse(json).RootElement)!;

    [Fact]
    public void Hugging_Face_says_yes_by_pipeline_tag_tags_projector_file_or_vision_config_and_never_no()
    {
        var pipeline = Hit("""{"id":"acme/Vision-4B-GGUF","pipeline_tag":"image-text-to-text","siblings":[{"rfilename":"vision-4b-Q4_K_M.gguf"}]}""");
        Assert.True(pipeline.Vision);
        Assert.Equal(VisionSources.HuggingFace, pipeline.VisionSource);
        Assert.False(pipeline.HasProjector);

        var projector = Hit("""{"id":"acme/Gemma-GGUF","pipeline_tag":"text-generation","siblings":[{"rfilename":"gemma-Q4_K_M.gguf"},{"rfilename":"mmproj-gemma-f16.gguf"}]}""");
        Assert.True(projector.Vision);
        Assert.True(projector.HasProjector);
        // The projector file is a helper: never offered as a model file.
        Assert.DoesNotContain(projector.Variants, v => v.Supported && v.Path.Contains("mmproj", StringComparison.Ordinal));

        Assert.True(Hit("""{"id":"acme/Tagged-GGUF","tags":["gguf","image-text-to-text"]}""").Vision);
        Assert.True(Hit("""{"id":"acme/Config-GGUF","config":{"model_type":"llava","vision_config":{"hidden_size":1024}}}""").Vision);

        var text = Hit("""{"id":"acme/Text-4B-GGUF","pipeline_tag":"text-generation","tags":["gguf","conversational"],"siblings":[{"rfilename":"text-4b-Q4_K_M.gguf"}]}""");
        Assert.Null(text.Vision);
        Assert.Null(text.VisionSource);
    }

    // ------------------------------------------------------------------ Ollama

    [Theory]
    [InlineData("""{"capabilities":["completion","vision"]}""", true)]
    [InlineData("""{"capabilities":["completion","tools"]}""", false)]
    [InlineData("""{"projector_info":{"clip.has_vision_encoder":true}}""", true)]
    [InlineData("""{"details":{"families":["llama","clip"]}}""", true)]
    [InlineData("""{"details":{"families":["mllama"]}}""", true)]
    [InlineData("""{"details":{"families":["qwen3"]}}""", null)]
    [InlineData("""{"details":"odd"}""", null)]
    [InlineData("""{}""", null)]
    public void Ollama_show_capabilities_decide(string json, bool? expected)
    {
        var vision = OllamaChatBackend.VisionOfShow(JsonNode.Parse(json)!.AsObject());
        Assert.Equal(expected, vision.Accepts);
        Assert.Equal(expected is null ? null : VisionSources.Ollama, vision.Source);
    }

    [Fact]
    public async Task Ollama_models_get_their_vision_from_api_show_asked_once_per_model_version()
    {
        var hub = new FakeEndpoint(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/tags" => """{"models":[{"name":"gemma3:4b","digest":"aaa","modified_at":"2026-11-01T00:00:00Z"},{"name":"qwen3:4b","digest":"bbb"},{"name":"old:1b","digest":"ccc"}]}""",
            "/api/show" when Body(request).Contains("gemma3", StringComparison.Ordinal) => """{"capabilities":["completion","vision"]}""",
            "/api/show" when Body(request).Contains("qwen3", StringComparison.Ordinal) => """{"capabilities":["completion","tools","thinking"]}""",
            "/api/show" => null,
            _ => null,
        });
        var backend = new OllamaChatBackend(new Factory(hub), NullLogger<OllamaChatBackend>.Instance);
        var settings = new ChatSettings { Enabled = true, Ollama = new EndpointSettings { Enabled = true, Endpoint = "http://127.0.0.1:11434" } };

        var first = await backend.ListModelsAsync(settings, CancellationToken.None);
        Assert.Equal((true, VisionSources.Ollama), Vision(first, "ollama:gemma3:4b"));
        Assert.Equal((false, VisionSources.Ollama), Vision(first, "ollama:qwen3:4b"));
        // /api/show failed: unknown, not "no".
        Assert.Equal(((bool?)null, (string?)null), Vision(first, "ollama:old:1b"));
        Assert.All(first, o => Assert.True(o.Available));

        var shows = hub.Count("/api/show");
        var second = await backend.ListModelsAsync(settings, CancellationToken.None);
        Assert.Equal((true, VisionSources.Ollama), Vision(second, "ollama:gemma3:4b"));
        // Only the model whose answer failed is asked again; the others come from the cache.
        Assert.Equal(shows + 1, hub.Count("/api/show"));

        // A configured list limits the requests to the offered models; a missing one is unavailable and unknown.
        var limited = settings with { Ollama = settings.Ollama with { Models = ["gemma3:4b", "llava:7b"] } };
        var offered = await backend.ListModelsAsync(limited, CancellationToken.None);
        Assert.Equal(new[] { "ollama:gemma3:4b", "ollama:llava:7b" }, offered.Select(o => o.Ref));
        Assert.True(offered[0].Vision);
        Assert.False(offered[1].Available);
        Assert.Null(offered[1].Vision);
    }

    [Fact]
    public async Task An_unreachable_endpoint_claims_nothing()
    {
        var hub = new FakeEndpoint(_ => throw new HttpRequestException("refused"));
        var backend = new OllamaChatBackend(new Factory(hub), NullLogger<OllamaChatBackend>.Instance);
        var settings = new ChatSettings { Enabled = true, Ollama = new EndpointSettings { Enabled = true, Endpoint = "http://127.0.0.1:11434", Models = ["gemma3:4b"] } };
        var option = Assert.Single(await backend.ListModelsAsync(settings, CancellationToken.None));
        Assert.False(option.Available);
        Assert.Null(option.Vision);
        Assert.Null(option.VisionSource);
    }

    // ------------------------------------------------------------------ OpenAI-compatible endpoints

    [Theory]
    [InlineData("""{"id":"a","architecture":{"input_modalities":["text","image"]}}""", true)]
    [InlineData("""{"id":"a","architecture":{"input_modalities":["text"]}}""", false)]
    [InlineData("""{"id":"a","architecture":"llama"}""", null)]
    [InlineData("""{"id":"a","input_modalities":["image","text"]}""", true)]
    [InlineData("""{"id":"a","modalities":{"input":["text"]}}""", false)]
    [InlineData("""{"id":"a","supports_vision":false}""", false)]
    [InlineData("""{"id":"a","capabilities":{"vision":true}}""", true)]
    [InlineData("""{"id":"a","capabilities":["completion","multimodal"]}""", true)]
    [InlineData("""{"id":"a","capabilities":["completion"]}""", null)]
    [InlineData("""{"id":"a","type":"vlm"}""", true)]
    [InlineData("""{"id":"a","object":"model","owned_by":"llamacpp"}""", null)]
    public void OpenAI_compatible_model_metadata_decides_where_the_server_reports_it(string json, bool? expected)
    {
        var vision = OpenAiCompatibleChatBackend.VisionOfModel(JsonNode.Parse(json)!.AsObject());
        Assert.Equal(expected, vision.Accepts);
        Assert.Equal(expected is null ? null : VisionSources.Endpoint, vision.Source);
    }

    [Fact]
    public async Task OpenAI_compatible_listings_return_the_field()
    {
        var hub = new FakeEndpoint(request => request.RequestUri!.AbsolutePath == "/v1/models"
            ? """{"data":[{"id":"vision-model","architecture":{"input_modalities":["text","image"]}},{"id":"plain-model","object":"model"}]}"""
            : null);
        var backend = new OpenAiCompatibleChatBackend(new Factory(hub), new NoSecrets(), NullLogger<OpenAiCompatibleChatBackend>.Instance);
        var settings = new ChatSettings { Enabled = true, OpenAiCompatible = new EndpointSettings { Enabled = true, Endpoint = "http://127.0.0.1:8080" } };
        var options = await backend.ListModelsAsync(settings, CancellationToken.None);
        Assert.Equal((true, VisionSources.Endpoint), Vision(options, "openai:vision-model"));
        Assert.Equal(((bool?)null, (string?)null), Vision(options, "openai:plain-model"));
    }

    // ------------------------------------------------------------------ helpers

    private static (bool? Vision, string? Source) Vision(IEnumerable<ChatModelOption> options, string reference)
    {
        var option = options.Single(o => o.Ref == reference);
        return (option.Vision, option.VisionSource);
    }

    private static string Body(HttpRequestMessage request) => request.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? "";

    /// <summary>An HTTP endpoint that answers from a function (null: 404) and counts the requests per path.</summary>
    private sealed class FakeEndpoint(Func<HttpRequestMessage, string?> answer) : HttpMessageHandler
    {
        private readonly List<string> paths = [];

        public int Count(string path)
        {
            lock (paths) return paths.Count(p => p == path);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (paths) paths.Add(request.RequestUri!.AbsolutePath);
            var body = answer(request);
            return Task.FromResult(body is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class NoSecrets : IChatSecretStore
    {
        public Task<string?> GetAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
        public Task<bool> HasAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task SetAsync(string name, string? value, string actor, string? actorId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
