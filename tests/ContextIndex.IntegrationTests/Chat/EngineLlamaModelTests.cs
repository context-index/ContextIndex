// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Text;
using ContextIndex.Engine;
using ContextIndex.Engine.Chat;
using ContextIndex.Engine.Resources;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Rag;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging.Abstractions;
using ChatOptions = ContextIndex.Modules.Chat.Models.ChatOptions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// Local models run by ContextIndex Engine (<see cref="EngineLlamaModel"/>): which models stay with the previous runtime, the mapping of devices
/// and requests, and (opt-in, with a real model) the same answers from both runtimes.
/// </summary>
public sealed class EngineLlamaModelTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ci-engine-llama-" + Guid.NewGuid().ToString("N"));

    public EngineLlamaModelTests() => Directory.CreateDirectory(directory);

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private string Model(params (string Token, int Type)[] tokens)
    {
        var path = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".gguf");
        File.WriteAllBytes(path, ChatGpuUnitTests.Gguf(("general.architecture", "llama"), ("llama.block_count", 2u),
            ("tokenizer.ggml.tokens", tokens.Select(t => t.Token).ToArray()), ("tokenizer.ggml.token_type", tokens.Select(t => t.Type).ToArray())));
        return path;
    }

    [Fact]
    public void A_text_model_on_one_device_is_suited()
    {
        // Type 4 (user defined) is how Qwen writes its marks: ordinary text for the engine.
        var path = Model(("a", 1), ("<|im_end|>", 3), ("<tool_call>", 4), ("</think>", 4));
        Assert.Null(EngineLlamaModel.Unsuited(new LlamaLoadOptions(path, 0, null, ContextLength: 4096)));
        Assert.Null(EngineLlamaModel.Unsuited(new LlamaLoadOptions(path, 12, "Vulkan0", ContextLength: 4096)));
    }

    [Fact]
    public void Models_the_engine_would_run_differently_stay_with_the_previous_runtime()
    {
        var path = Model(("a", 1), ("<|im_end|>", 3));
        var options = new LlamaLoadOptions(path, int.MaxValue, "Vulkan0", ContextLength: 4096);
        Assert.Null(EngineLlamaModel.Unsuited(options));
        Assert.NotNull(EngineLlamaModel.Unsuited(options with { SplitDevices = ["Vulkan0", "Vulkan1"] }));
        Assert.NotNull(EngineLlamaModel.Unsuited(options with { ReadsImages = true }));
        Assert.NotNull(EngineLlamaModel.Unsuited(options with { ContextLength = 0 }));
        Assert.NotNull(EngineLlamaModel.Unsuited(options with { Device = null }));
        Assert.NotNull(EngineLlamaModel.Unsuited(options with { Path = Path.Combine(directory, "missing.gguf") }));
        // Granite: <tools> is a control token, which the engine would change to ordinary text in the prompt of the tools.
        Assert.Contains("<tools>", EngineLlamaModel.Unsuited(options with { Path = Model(("a", 1), ("<tools>", 3), ("</tool_call>", 4)) }), StringComparison.Ordinal);
    }

    [Fact]
    public void Control_tokens_are_found_in_either_order_of_the_vocabulary_arrays()
    {
        byte[] file = ChatGpuUnitTests.Gguf(("tokenizer.ggml.token_type", new[] { 3, 1, 3 }), ("tokenizer.ggml.tokens", new[] { "<tools>", "<think>", "other" }));
        Assert.Equal(["<tools>"], GgufHeader.Read(new MemoryStream(file), EngineLlamaModel.PromptMarks)!.ControlTokens);
        Assert.Empty(GgufHeader.Read(new MemoryStream(file))!.ControlTokens);
    }

    [Fact]
    public void The_marks_are_those_the_prompt_rules_write()
    {
        var prompt = PromptBuilder.ToolPrompt([]) + PromptBuilder.ToolCallTurn("", ["{}"]) + PromptBuilder.ToolResponse([new ChatProjectData { Id = "D1", Tool = "search", Text = "text" }], "n");
        foreach (System.Text.RegularExpressions.Match mark in System.Text.RegularExpressions.Regex.Matches(prompt, "</?(?:tool\\w*|think)>"))
            Assert.Contains(mark.Value, EngineLlamaModel.PromptMarks);
        Assert.Contains("<tool_response>", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void A_device_is_found_by_its_place_only_when_both_lists_agree()
    {
        LlamaDevice[] devices =
        [
            new("Vulkan0", "RTX", "gpu", 0, 0), new("Vulkan1", "RTX", "gpu", 0, 0), new("Vulkan2", "Radeon", "igpu", 0, 0), new("CPU", "Ryzen", "cpu", 0, 0),
        ];
        GpuAdapter[] gpus = [new("one", "RTX"), new("two", "RTX"), new("three", "Radeon")];
        Assert.Equal("two", EngineLlamaModel.GpuId("Vulkan1", devices, gpus));
        Assert.Equal("three", EngineLlamaModel.GpuId("Vulkan2", devices, gpus));
        Assert.Null(EngineLlamaModel.GpuId("CPU", devices, gpus));
        Assert.Null(EngineLlamaModel.GpuId("CUDA0", devices, gpus));
        Assert.Null(EngineLlamaModel.GpuId("Vulkan0", devices, gpus[..2]));
        Assert.Null(EngineLlamaModel.GpuId("Vulkan0", devices, [gpus[2], gpus[1], gpus[0]]));
    }

    private static GenerationRequest Request(double temperature = 0.7) => new()
    {
        Model = new ChatModelRef("local", "m"), Settings = new ChatSettings(), Temperature = temperature, MaxOutputTokens = 50,
        Messages = [new("system", "rules"), new("user", "question"), new("assistant", "answer"), new("user", "again")],
    };

    [Fact]
    public void A_request_keeps_the_defaults_and_the_limits_of_the_previous_runtime()
    {
        var request = EngineLlamaModel.ToEngine(Request() with { Seed = 7 });
        Assert.Equal([ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.User], request.Messages.Select(m => m.Role));
        Assert.Equal((0.7, 0.9, 40, 0.05, 1.1, 7, 50), (request.Temperature, request.TopP, request.TopK, request.MinP, request.RepeatPenalty, request.Seed, request.MaxOutputTokens));
        Assert.True(request.IncludeReasoning);
        Assert.Null(request.Thinking);
        // Greedy (the self-test): the engine refuses values that would have no effect.
        var greedy = EngineLlamaModel.ToEngine(Request(0) with { TopK = 1, TopP = 0.5, RepeatPenalty = 1 });
        Assert.Equal((null, null, null, 1.0), (greedy.TopP, greedy.TopK, greedy.MinP, greedy.RepeatPenalty));
        // Values the engine refuses, as llama.cpp read them.
        var odd = EngineLlamaModel.ToEngine(Request() with { TopK = 0, TopP = 2, MinP = -1, RepeatPenalty = 0, Seed = uint.MaxValue });
        Assert.Equal((1.0, int.MaxValue, 0.0, 1.0, int.MaxValue), (odd.TopP, odd.TopK, odd.MinP, odd.RepeatPenalty, odd.Seed));
    }

    [Fact]
    public async Task Every_answer_has_its_own_threads()
    {
        var threads = new EngineLlamaModel.AnswerThreads();
        async Task<int?> AskAsync(int count)
        {
            threads.Current = count;
            await Task.Delay(20, TestContext.Current.CancellationToken);
            return threads.GetLimits(WorkKind.Chat).MaxThreads;
        }
        Assert.Equal([3, 5, 8], (await Task.WhenAll(AskAsync(3), AskAsync(5), AskAsync(8))).Select(t => t!.Value));
        Assert.Equal(LlamaCppChatBackend.DefaultThreads(), threads.GetLimits(WorkKind.Chat).MaxThreads);
    }

    private sealed class Store(string directory) : IChatModelStore
    {
        public string? Projector { get; set; }
        public string ModelsDirectory => directory;
        public IReadOnlyList<InstalledChatModel> List() =>
        [
            new InstalledChatModel
            {
                Id = "m", DisplayName = "m", FileName = "m.gguf", FilePath = Path.Combine(directory, "m.gguf"), SizeBytes = 1, Source = ChatModelSources.Catalog, Verified = true,
                ProjectorFileName = Projector,
            },
        ];
        public InstalledChatModel? Find(string id) => List().FirstOrDefault(m => m.Id == id);
    }

    [Fact]
    public async Task A_model_that_got_its_projector_later_is_loaded_again_to_read_images()
    {
        var store = new Store(directory);
        var runtime = new FakeLlamaRuntime { ReadsImages = options => options.ReadsImages };
        using var backend = new LlamaCppChatBackend(store, new ChatOptions(), NullLogger<LlamaCppChatBackend>.Instance, runtime,
            new FakeGpuProbe(GpuProbeResult.Unavailable(GpuFallbackReasons.NoLoader, "none")));
        var settings = new ChatSettings { Enabled = true, ContextLength = 8192, GpuAcceleration = GpuAccelerationModes.Off };
        async Task AskAsync()
        {
            await foreach (var _ in backend.GenerateAsync(Request() with { Settings = settings }, new GenerationStats(), CancellationToken.None)) { }
        }
        await AskAsync();
        await AskAsync();
        Assert.Equal((8192, false), (Assert.Single(runtime.Loads).ContextLength, runtime.Loads[0].ReadsImages));
        store.Projector = "mmproj.gguf";
        await AskAsync();
        await AskAsync();
        Assert.Equal([false, true], runtime.Loads.Select(l => l.ReadsImages));
    }

    private static readonly string? RealModel = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GGUF") is { Length: > 0 } path && File.Exists(path) ? path : null;
    private static readonly bool Cpu = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GPU_MODE") == "off";

    /// <summary>
    /// Opt-in: <c>CONTEXTINDEX_TEST_GGUF</c> is a text model, <c>CONTEXTINDEX_TEST_GPU_MODE=off</c> keeps the CPU (one mode per process),
    /// <c>CONTEXTINDEX_TEST_GGUF_PREVIOUS=1</c>: the model has to stay with the previous runtime, <c>CONTEXTINDEX_TEST_GGUF_ROUNDS</c> repeats the
    /// answers to compare the speed (the runtime that answers first changes).
    /// </summary>
    [Fact]
    public async Task Both_runtimes_give_the_same_answers_with_a_real_model()
    {
        Assert.SkipWhen(RealModel is null, "Set CONTEXTINDEX_TEST_GGUF to a GGUF text model.");
        var cancellation = TestContext.Current.CancellationToken;
        var output = TestContext.Current.TestOutputHelper!;
        var log = NullLogger.Instance;
        var engineRuntime = new LlamaNativeRuntime(null);
        var native = engineRuntime.Initialize(!Cpu, [], log);
        new LlamaNativeRuntime(null, useEngine: false).Initialize(!Cpu, [], log);
        var device = Cpu ? null : native.Devices.First(d => d.Type is "gpu" or "igpu").Name;
        var options = new LlamaLoadOptions(RealModel!, Cpu ? 0 : int.MaxValue, device, ContextLength: 4096);

        using var engine = await engineRuntime.LoadAsync(options, log, cancellation);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GGUF_PREVIOUS") == "1")
        {
            Assert.IsType<LlamaSession>(engine);
            return;
        }
        Assert.IsType<EngineLlamaModel>(engine);
        using var previous = await LlamaSession.LoadAsync(options, null, log, cancellation);
        Assert.Equal((previous.LayerCount, previous.GpuLayers, previous.Device), (engine.LayerCount, engine.GpuLayers, engine.Device));

        const string tools = "# Tools\n\nYou are provided with function signatures within <tools></tools> XML tags:\n<tools>\n" +
                             "{\"type\":\"function\",\"function\":{\"name\":\"search\",\"description\":\"Search the project\",\"parameters\":{\"type\":\"object\"," +
                             "\"properties\":{\"query\":{\"type\":\"string\"}},\"required\":[\"query\"]}}}\n</tools>\n\nFor each function call, return a json object " +
                             "within <tool_call></tool_call> XML tags.";
        ChatPromptMessage[][] prompts =
        [
            [new("system", "You answer briefly."), new("user", "List the planets of the solar system in order.")],
            [new("system", "You answer briefly."), new("user", "What is SQLite?"), new("assistant", "An embedded database."), new("user", "Name two limits. /no_think")],
            [new("system", tools), new("user", "Where is the order service defined? Use the search function. /no_think")],
        ];
        var rounds = int.TryParse(Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GGUF_ROUNDS"), out var given) ? given : 1;
        // The first answer on a device compiles its shaders.
        await AnswerAsync(previous, Request(0) with { Messages = prompts[0], MaxOutputTokens = 8 }, cancellation);
        await AnswerAsync(engine, Request(0) with { Messages = prompts[0], MaxOutputTokens = 8 }, cancellation);
        var rates = new List<(double Previous, double Engine)>();
        for (var round = 0; round < rounds; round++)
        foreach (var temperature in new[] { 0, 0.7 })
        foreach (var messages in prompts)
        {
            var request = Request(temperature) with { Messages = messages, MaxOutputTokens = 80, Seed = 1 };
            var early = rates.Count % 2 == 0 ? await AnswerAsync(previous, request, cancellation) : default;
            var b = await AnswerAsync(engine, request, cancellation);
            var a = rates.Count % 2 == 0 ? early : await AnswerAsync(previous, request, cancellation);
            rates.Add((a.Rate, b.Rate));
            output.WriteLine($"temperature {temperature}: previous {a.First:0} ms, {a.Rate:0.0} tokens/s; engine {b.First:0} ms, {b.Rate:0.0} tokens/s; {b.Text.ReplaceLineEndings(" ")}");
            Assert.Equal((a.Text, a.Reasoning, a.Calls), (b.Text, b.Reasoning, b.Calls));
            Assert.Equal((a.Stats.PromptTokens, a.Stats.CompletionTokens), (b.Stats.PromptTokens, b.Stats.CompletionTokens));
        }
        output.WriteLine($"temperature all: median tokens/s, previous {rates.Select(r => r.Previous).Order().ElementAt(rates.Count / 2):0.0}, engine {rates.Select(r => r.Engine).Order().ElementAt(rates.Count / 2):0.0}");
        // Several answers at once, each with its own state.
        var parallel = await Task.WhenAll(Enumerable.Range(0, 3).Select(i => AnswerAsync(engine, Request(0) with { Messages = prompts[i % 2], MaxOutputTokens = 40 }, cancellation)));
        Assert.Equal(parallel[0].Text, parallel[2].Text);
        // A prompt that does not fit is no failure of the device.
        await Assert.ThrowsAsync<ChatModelUnavailableException>(() => AnswerAsync(engine,
            Request(0) with { Messages = [new("user", string.Concat(Enumerable.Repeat("word and ", 5000)))] }, cancellation));
        // Stopping an answer ends it.
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AnswerAsync(engine, Request(0) with { Messages = [new("user", "Count to a thousand.")], MaxOutputTokens = 3000 }, stop.Token));
    }

    private static async Task<(string Text, string Reasoning, string Calls, GenerationStats Stats, double First, double Rate)> AnswerAsync(ILlamaModel model,
        GenerationRequest request, CancellationToken cancellationToken)
    {
        var stats = new GenerationStats();
        var splitter = new ModelOutputSplitter();
        var text = new StringBuilder();
        var reasoning = new StringBuilder();
        void Add(OutputPiece piece)
        {
            text.Append(piece.Visible);
            reasoning.Append(piece.Reasoning);
        }
        var watch = Stopwatch.StartNew();
        double first = 0;
        await foreach (var piece in model.GenerateAsync(model.ApplyTemplate(request.Messages), new LlamaGenerateOptions(4096, LlamaCppChatBackend.DefaultThreads(), !Cpu),
                           request, stats, cancellationToken))
        {
            if (first == 0) first = watch.Elapsed.TotalMilliseconds;
            Add(splitter.Push(piece));
        }
        var rate = (stats.CompletionTokens - 1) * 1000.0 / Math.Max(1, watch.Elapsed.TotalMilliseconds - first);
        Add(splitter.Flush());
        return (text.ToString().Trim(), reasoning.ToString().Trim(), string.Join('\n', splitter.ToolCalls), stats, first, rate);
    }
}
