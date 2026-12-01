// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The <c>embedding-placement</c> SDK contract (plugin API 1.2) and its host (fake strategies: replicas, licence gating, time limit, failures,
/// invalid plans), the session pool under concurrent use, and the DirectML graph adaptation (a synthetic one-node graph run on the CPU before
/// and after the rewrite).
/// </summary>
public sealed class EmbeddingPlacementAndPoolTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly EmbeddingGpu A = new()
    {
        StableId = "uuid:a", Name = "GPU A", AdapterIndex = 0, Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE, DedicatedMemoryBytes = 16L << 30,
    };

    private static readonly EmbeddingGpu B = new()
    {
        StableId = "uuid:b", Name = "GPU B", AdapterIndex = 1, Kind = GpuDeviceKind.Discrete, VendorId = 0x1002, DedicatedMemoryBytes = 16L << 30,
    };

    private static readonly EmbeddingHardwareEnvironment TwoGpus = new() { Gpus = [A, B] };

    [Fact]
    public void The_sdk_declares_plugin_api_1_2_with_the_embedding_placement_capability()
    {
        // 1.2 introduced embedding placement; later additive revisions (1.3: license format 2) keep it.
        Assert.True(PluginSdk.ApiMinorVersion >= 2);
        Assert.Equal(2, PluginCapabilities.MinorVersionOf(PluginCapabilities.EmbeddingPlacement));
        Assert.Contains(PluginCapabilities.EmbeddingPlacement, PluginCapabilities.All);
        Assert.Equal(2, PluginCapabilities.MinorVersionOf(PluginCapabilities.EmbeddingPlacement));
        Assert.Equal(1, PluginCapabilities.MinorVersionOf(PluginCapabilities.ModelPlacement));
        // Hosts before 1.2 refuse the registration (the default interface member).
        IPluginRegistration old = new OldRegistration();
        Assert.Throws<NotSupportedException>(() => old.AddEmbeddingPlacementStrategy(new Strategy(_ => PlacementPlan.Single(PlacementTarget.Cpu()))));
    }

    [Fact]
    public void The_validator_accepts_replicas_and_refuses_splits_duplicates_and_unknown_devices()
    {
        var request = Request();
        Assert.Empty(EmbeddingPlacementPlanValidator.Validate(PlacementPlan.Replicas([PlacementTarget.Device("uuid:a"), PlacementTarget.Device("uuid:b")]), request));
        Assert.Empty(EmbeddingPlacementPlanValidator.Validate(PlacementPlan.Single(PlacementTarget.Cpu()), request));
        Assert.NotEmpty(EmbeddingPlacementPlanValidator.Validate(PlacementPlan.Single(PlacementTarget.LayerSplit("uuid:a", new DeviceShare("uuid:a", 1), new DeviceShare("uuid:b", 1))), request));
        Assert.NotEmpty(EmbeddingPlacementPlanValidator.Validate(PlacementPlan.Replicas([PlacementTarget.Device("uuid:a"), PlacementTarget.Device("uuid:a")]), request));
        Assert.NotEmpty(EmbeddingPlacementPlanValidator.Validate(PlacementPlan.Single(PlacementTarget.Device("uuid:zz")), request));
        Assert.NotEmpty(EmbeddingPlacementPlanValidator.Validate(PlacementPlan.Replicas([PlacementTarget.Cpu(), PlacementTarget.Device("uuid:a")]), request));
        Assert.NotEmpty(EmbeddingPlacementPlanValidator.Validate(PlacementPlan.Single(PlacementTarget.Device("uuid:a")), request with { GpuEnabled = false }));
        Assert.NotEmpty(EmbeddingPlacementPlanValidator.Validate(null, request));
        Assert.NotEmpty(EmbeddingPlacementPlanValidator.Validate(PlacementPlan.Replicas(Enumerable.Range(0, 9).Select(_ => PlacementTarget.Device("uuid:a"))), request));
    }

    private static EmbeddingPlacementRequest Request() => new()
    {
        Model = new EmbeddingPlacementModel("embeddinggemma-300m-fp32", "EmbeddingGemma", "fp32", 1_235_000_000, 768, 1024, "onnx:x@1"),
        Devices = [new PlacementDevice("uuid:a", "GPU A", "discrete", "NVIDIA", 16L << 30, 16L << 30, 0, true), new PlacementDevice("uuid:b", "GPU B", "discrete", "AMD", 16L << 30, 16L << 30, 0, true)],
    };

    private static EmbeddingProfile Profile() => new() { Id = "p", Provider = "onnx", Model = ModelCatalog.EmbeddingGemmaFp32Id, Revision = "5090578d9565", Dimensions = 768 };

    private static EmbeddingHardwareSettings WithStrategy(string id) =>
        new() { Placement = new Dictionary<string, EmbeddingPlacementSetting> { ["p"] = new() { Strategy = id, Settings = new Dictionary<string, string> { ["k"] = "v" } } } };

    private static EmbeddingDevicePlan Core() => EmbeddingHardwareResolver.Resolve(TwoGpus, new EmbeddingHardwareSettings(), "p", ModelCatalog.EmbeddingGemmaFp32Id);

    [Fact]
    public async Task A_licensed_strategy_places_replicas_on_several_gpus_and_receives_the_request()
    {
        EmbeddingPlacementRequest? seen = null;
        var strategy = new Strategy(r => { seen = r; return PlacementPlan.Replicas([PlacementTarget.Device("uuid:b"), PlacementTarget.Device("uuid:a")]); });
        var host = Host(strategy, new PluginLicenseStatus(PluginLicenseStates.Valid, null, DateTimeOffset.UnixEpoch));
        var plan = await host.ApplyAsync(Core(), Profile(), TwoGpus, WithStrategy(strategy.Id) with { SessionsPerGpu = 3 }, null, [new EmbeddingPlacementSpeed("uuid:a", 50, true)], Ct);
        Assert.Null(plan.StrategyFallback);
        Assert.Equal(strategy.Id, plan.Strategy);
        Assert.Same(B, plan.Gpu);
        Assert.Equal(3, plan.Sessions);
        var replica = Assert.Single(plan.Replicas);
        Assert.Same(A, replica.Gpu);
        Assert.Equal("gpu:1x3+gpu:0x3", plan.PlacementKey);
        Assert.NotNull(seen);
        Assert.Equal(EmbeddingPlacementApi.Version, seen!.ApiVersion);
        Assert.Equal("fp32", seen.Model.Precision);
        Assert.Equal(2, seen.Devices.Count);
        Assert.Equal("v", seen.Settings["k"]);
        Assert.Equal(3, seen.SessionsPerDevice);
        Assert.Equal(50, Assert.Single(seen.Speeds).ChunksPerSecond);
        Assert.Equal(3, seen.Consistency.Count);
    }

    [Fact]
    public async Task Every_failure_of_a_strategy_falls_back_to_the_built_in_placement_with_the_reason()
    {
        var core = Core();
        async Task<string?> Reason(Strategy? strategy, PluginLicenseStatus? license = null, string id = "acme.gpu/replicas")
        {
            var plan = await Host(strategy, license).ApplyAsync(core, Profile(), TwoGpus, WithStrategy(id), null, [], Ct);
            if (plan.StrategyFallback is not null) Assert.Same(core.Gpu, plan.Gpu);
            return plan.StrategyFallback?.Reason;
        }
        Assert.Equal(PlacementFallbackReasons.Unavailable, await Reason(null));
        Assert.Equal(PlacementFallbackReasons.Unlicensed, await Reason(new Strategy(_ => PlacementPlan.Single(PlacementTarget.Cpu())),
            new PluginLicenseStatus(PluginLicenseStates.Expired, null, DateTimeOffset.UnixEpoch)));
        Assert.Equal(PlacementFallbackReasons.Unlicensed, await Reason(new Strategy(_ => throw new PluginWorkRefusedException("no licence"))));
        Assert.Equal(PlacementFallbackReasons.Failed, await Reason(new Strategy(_ => throw new InvalidOperationException("boom"))));
        Assert.Equal(PlacementFallbackReasons.Invalid, await Reason(new Strategy(_ => PlacementPlan.Single(PlacementTarget.Device("uuid:nope")))));
        Assert.Equal(PlacementFallbackReasons.TimedOut, await Reason(new Strategy(_ => { Thread.Sleep(EmbeddingPlacementApi.PlanTimeout + TimeSpan.FromSeconds(1)); return PlacementPlan.Single(PlacementTarget.Cpu()); })));
        // The built-in strategy is no plugin call at all.
        Assert.Null(await Reason(null, id: EmbeddingPlacementHost.CoreStrategyId));
    }

    private static EmbeddingPlacementHost Host(Strategy? strategy, PluginLicenseStatus? license = null) =>
        new(new Source(strategy is null ? [] : [new EmbeddingPlacementRegistration("acme", "Acme GPUs", strategy, null, license is not null, () => license)]),
            NullLogger<EmbeddingPlacementHost>.Instance);

    private sealed class Source(IReadOnlyList<EmbeddingPlacementRegistration> strategies) : IEmbeddingPlacementStrategySource
    {
        public IReadOnlyList<EmbeddingPlacementRegistration> Strategies => strategies;
    }

    private sealed class Strategy(Func<EmbeddingPlacementRequest, PlacementPlan> plan) : IEmbeddingPlacementStrategy
    {
        public string Id => "acme.gpu/replicas";
        public string DisplayName => "Acme replicas";
        public int ContractVersion => EmbeddingPlacementApi.Version;
        public IReadOnlyList<PlacementSettingField> SettingsSchema => [];
        public Task<PlacementPlan> PlanAsync(EmbeddingPlacementRequest request, PlacementContext context, CancellationToken cancellationToken) => Task.FromResult(plan(request));
    }

    private sealed class OldRegistration : IPluginRegistration
    {
        public void AddContentAnalyzer(IContentAnalyzer analyzer) { }
        public void AddCorpusAnalyzer(ICorpusAnalyzer analyzer) { }
        public void AddDiagramParser(IDiagramParser parser) { }
        public void AddFragmentAnalyzer(IFragmentLanguageAnalyzer analyzer) { }
        public void AddSourceConnector(ISourceConnector connector) { }
        public void AddEmbeddingProviderFactory(IEmbeddingProviderFactory factory) { }
    }

    // ----------------------------------------------------------------------------------------------- session pool

    [Fact]
    public async Task The_session_pool_never_leases_a_session_twice_and_serves_concurrent_callers()
    {
        // The pool only hands out leases; real sessions are not needed to check the bookkeeping (null sessions, never run).
        var replicas = new[]
        {
            new EmbeddingGpuReplica(A, [null!, null!, null!], 8192, true),
            new EmbeddingGpuReplica(B, [null!], 2048, false),
        };
        var pool = new EmbeddingSessionPool(replicas);
        Assert.Equal(4, pool.Count);
        Assert.Equal(2048, pool.BatchTokens);
        var inUse = 0;
        var maxInUse = 0;
        var leased = new System.Collections.Concurrent.ConcurrentDictionary<object, byte>(ReferenceEqualityComparer.Instance);
        var tasks = Enumerable.Range(0, 16).Select(worker => Task.Run(() =>
        {
            for (var i = 0; i < 200; i++)
            {
                var lease = pool.Rent(Ct);
                Assert.True(leased.TryAdd(lease, 0), "A session was leased twice at once.");
                var now = Interlocked.Increment(ref inUse);
                InterlockedMax(ref maxInUse, now);
                Thread.SpinWait(50);
                Interlocked.Decrement(ref inUse);
                Assert.True(leased.TryRemove(lease, out _));
                pool.Return(lease);
            }
        }, Ct)).ToArray();
        await Task.WhenAll(tasks);
        Assert.InRange(maxInUse, 1, 4);
        // A cancelled wait gives up without taking a session.
        var all = Enumerable.Range(0, 4).Select(_ => pool.Rent(Ct)).ToList();
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        Assert.ThrowsAny<OperationCanceledException>(() => pool.Rent(cancel.Token));
        foreach (var lease in all) pool.Return(lease);
        Assert.NotNull(pool.Rent(Ct));
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        while ((current = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, current) != current) { }
    }

    // ----------------------------------------------------------------------------------------------- DirectML graph adaptation

    [Theory]
    [InlineData("tanh")]
    [InlineData("none")]
    public void Gelu_is_written_out_as_elementary_operators_with_the_same_result(string approximate)
    {
        var original = GeluModel(approximate);
        var rewritten = OnnxGraphAdapter.DecomposeGelu(original, out var replaced);
        Assert.NotNull(rewritten);
        Assert.Equal(1, replaced);
        var input = Enumerable.Range(0, 64).Select(i => (i - 32) / 6f).ToArray();
        var expected = Run(original, input);
        var actual = Run(rewritten!, input);
        for (var i = 0; i < input.Length; i++) Assert.Equal(expected[i], actual[i], 5);
        // Nothing to rewrite: null (the original file is used).
        Assert.Null(OnnxGraphAdapter.DecomposeGelu(rewritten, out var none));
        Assert.Equal(0, none);
        Assert.Null(OnnxGraphAdapter.DecomposeGelu("not a model"u8, out _));
    }

    [Fact]
    public void The_adapted_graph_is_written_next_to_the_model_and_refreshed_when_the_model_changes()
    {
        var dir = Directory.CreateTempSubdirectory("ci-graph-");
        try
        {
            var model = Path.Combine(dir.FullName, "model.onnx");
            File.WriteAllBytes(model, GeluModel("tanh"));
            var adapted = OnnxGraphAdapter.PathForDirectMl(model);
            Assert.Equal(Path.Combine(dir.FullName, OnnxGraphAdapter.DirectMlFileName), adapted);
            Assert.True(File.Exists(adapted));
            File.WriteAllBytes(model, Encoding.ASCII.GetBytes("no graph"));
            File.SetLastWriteTimeUtc(model, DateTime.UtcNow.AddMinutes(1));
            Assert.Equal(model, OnnxGraphAdapter.PathForDirectMl(model));
            Assert.False(File.Exists(adapted));
        }
        finally
        {
            dir.Delete(true);
        }
    }

    private static float[] Run(byte[] model, float[] input)
    {
        using var session = new InferenceSession(model);
        using var value = OrtValue.CreateTensorValueFromMemory(input, [1, input.Length]);
        using var outputs = session.Run(new RunOptions(), ["x"], [value], ["y"]);
        return outputs[0].GetTensorDataAsSpan<float>().ToArray();
    }

    /// <summary>A one-node ONNX model (opset 20): y = Gelu(x, approximate), x and y float32 [1, N].</summary>
    internal static byte[] GeluModel(string approximate)
    {
        static byte[] Message(Action<Writer> write) { var w = new Writer(); write(w); return w.ToArray(); }
        var tensorType = Message(t =>
        {
            t.Varint(1, 1);
            t.Bytes(2, Message(shape => { shape.Bytes(1, Message(d => d.Varint(1, 1))); shape.Bytes(1, Message(d => d.String(2, "n"))); }));
        });
        byte[] ValueInfo(string name) => Message(v => { v.String(1, name); v.Bytes(2, Message(t => t.Bytes(1, tensorType))); });
        var node = Message(n =>
        {
            n.String(1, "x");
            n.String(2, "y");
            n.String(3, "act/Gelu");
            n.String(4, "Gelu");
            n.Bytes(5, Message(a => { a.String(1, "approximate"); a.String(4, approximate); a.Varint(20, 3); }));
        });
        var graph = Message(g => { g.Bytes(1, node); g.String(2, "gelu"); g.Bytes(11, ValueInfo("x")); g.Bytes(12, ValueInfo("y")); });
        return Message(m =>
        {
            m.Varint(1, 9);
            m.Bytes(7, graph);
            m.Bytes(8, Message(o => { o.String(1, ""); o.Varint(2, 20); }));
        });
    }

    private sealed class Writer
    {
        private readonly MemoryStream stream = new();

        public void Varint(int field, ulong value) { Raw(((ulong)field << 3) | 0); Raw(value); }

        public void Bytes(int field, byte[] value) { Raw(((ulong)field << 3) | 2); Raw((ulong)value.Length); stream.Write(value); }

        public void String(int field, string value) => Bytes(field, Encoding.UTF8.GetBytes(value));

        public byte[] ToArray() => stream.ToArray();

        private void Raw(ulong value)
        {
            while (value >= 0x80) { stream.WriteByte((byte)(value | 0x80)); value >>= 7; }
            stream.WriteByte((byte)value);
        }
    }
}
