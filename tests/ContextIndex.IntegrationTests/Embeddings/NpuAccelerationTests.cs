// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Resources;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Npu;
using ContextIndex.Core.Auditing;
using ContextIndex.IntegrationTests.Modules;
using ContextIndex.Modules.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using EngineOnnx = ContextIndex.Engine.Embeddings.Onnx;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The host side of NPU acceleration with a fake pack (any machine; no NPU plugin is needed): registering the pack's providers,
/// installing only on request, the plugin's licence states (missing, unlicensed, trial, trial ended), preparing a model in a worker (decided
/// from the time on the NPU and the vectors), the per-model support and plan. The plugin's own tests (Windows ML catalog, vendors, real NPUs)
/// live with its source. Not parallel: the NPU support and the resource-limit policy are process-wide.
/// </summary>
[Collection(PerformanceCollection.Name)]
public sealed class NpuAccelerationTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly AccessScope Admin = AccessScope.LocalAdministrator("test");
    private readonly string data = Path.Combine(Path.GetTempPath(), "ci-npu-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        NpuModelPreparationService.Shared = null;
        NpuExecutionProviders.Shared = null;
        ResourceLimits.Configure(ResourceLimitPolicy.Default);
        try { Directory.Delete(data, recursive: true); }
        catch (IOException) { }
    }

    [Fact]
    public void The_packs_providers_are_registered_only_when_asked_and_a_missing_one_only_on_request()
    {
        Assert.SkipWhen(NpuExecutionProviders.SystemUnsupported() is not null, "This system cannot run NPU execution providers.");
        var pack = new FakePack(Provider(Vitis, NpuPackProviderStates.Installed), Provider(Qnn, NpuPackProviderStates.NotInstalled));
        var registry = new FakeRegistry();
        var providers = Providers(pack, registry, new NpuOptions());
        var passive = providers.Detect(register: false);
        Assert.Equal([NpuProviderStates.Installed, NpuProviderStates.NotInstalled], passive.Providers.Select(p => p.State));
        Assert.True(passive.Providers[1].CanInstall);
        Assert.Empty(registry.Registered);
        Assert.Null(passive.Unavailable);

        var active = providers.Detect(register: true);
        Assert.Equal([(Vitis, @"C:\ep\VitisAIExecutionProvider.dll")], registry.Registered);
        Assert.Equal(NpuProviderStates.Ready, active.Providers[0].State);
        var device = Assert.Single(active.Devices);
        Assert.Equal(("npu:1022-17f0", "0x00000000_0x0002e416", "AMD (VitisAI)"), (device.Id, device.Luid, device.ProviderName));
        Assert.Empty(pack.Installed);

        providers.Install(Qnn, Ct);
        Assert.Equal([Qnn], pack.Installed);
        Assert.Contains((Qnn, @"C:\ep\QNNExecutionProvider.dll"), registry.Registered);
    }

    [Fact]
    public void A_registration_failure_is_reported_with_its_reason()
    {
        Assert.SkipWhen(NpuExecutionProviders.SystemUnsupported() is not null, "This system cannot run NPU execution providers.");
        var environment = Providers(new FakePack(Provider(Vitis, NpuPackProviderStates.Installed)), new FakeRegistry { Fail = true }, new NpuOptions()).Detect(register: true);
        Assert.Equal(NpuProviderStates.Failed, environment.Providers[0].State);
        Assert.Contains("Registering the provider", environment.Providers[0].Detail, StringComparison.Ordinal);
        Assert.Equal(NpuSupportReasons.ProviderFailed, environment.Unavailable);
    }

    [Fact]
    public void Switched_off_or_without_a_catalog_no_provider_is_offered()
    {
        var off = Providers(new FakePack(), new FakeRegistry(), new NpuOptions { Enabled = false }).Detect(register: true);
        Assert.Equal((false, NpuSupportReasons.Disabled), (off.Enabled, off.Unavailable));
        var none = Providers(new FakePack { Unavailable = "no-onnx-npu-provider" }, new FakeRegistry(), new NpuOptions()).Detect(register: true);
        if (NpuExecutionProviders.SystemUnsupported() is null) Assert.Equal(NpuSupportReasons.NoOnnxNpuProvider, none.Unavailable);
        Assert.Empty(none.Devices);
    }

    [Fact]
    public async Task Preparing_a_model_runs_the_worker_and_audits_start_and_end_and_the_support_follows_the_outcome()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The Windows ML catalog exists on Windows only.");
        await using var env = await TestEnvironment.CreateAsync();
        var paths = new DataPaths(data);
        InstallFakeModel(paths, ModelCatalog.Fp16ModelId);
        var runner = new FakeRunner(new NpuPrepareResult
        {
            Shapes = [new NpuShapeResult(8, 128, 150, 42, 190, 0.97, 0.9993), new NpuShapeResult(4, 256, 160, 70, 57, 0.96, 0.9991), new NpuShapeResult(2, 512, 170, 72, 28, 0.95, 0.999)],
            BatchDimension = "batch_size", SequenceDimension = "sequence_length",
        });
        var service = Service(env, paths, runner, out var providers);
        Assert.Equal(NpuSupportReasons.ModelNotPrepared, service.Evaluate(ModelCatalog.Fp16ModelId).Reason);

        var started = await service.PrepareAsync(Admin, ModelCatalog.Fp16ModelId, Ct);
        Assert.Equal(NpuPreparationStates.Preparing, started.State);
        var done = await WaitAsync(service, ModelCatalog.Fp16ModelId);
        Assert.Equal(NpuPreparationStates.Supported, done.State);
        Assert.Equal([new NpuShape(8, 128), new NpuShape(4, 256), new NpuShape(2, 512)], runner.Requests.Single().Shapes);
        Assert.Equal(3, runner.Requests.Single().CacheKeys.Distinct().Count());
        var support = service.Evaluate(ModelCatalog.Fp16ModelId);
        Assert.True(support.Supported, support.Detail);
        Assert.Contains("95 %", support.Detail, StringComparison.Ordinal);
        Assert.Single(await AuditAsync(env, "npu.model-preparation-started"));
        var audit = Assert.Single(await AuditAsync(env, "npu.model-prepared"));
        Assert.Contains("preparing -> supported", audit.Details, StringComparison.Ordinal);

        // The NPU is used only when its option is on, with the compiled shapes and their cache keys.
        ResourceLimits.Configure(ResourceLimitPolicy.Default);
        Assert.Null(service.SessionPlan(ModelCatalog.Fp16ModelId, 512, out _));
        ResourceLimits.Configure(ResourceLimitPolicy.Default with { UseNpu = true });
        var plan = service.SessionPlan(ModelCatalog.Fp16ModelId, 512, out var reason);
        Assert.NotNull(plan);
        Assert.Null(reason);
        Assert.Equal(runner.Requests.Single().CacheKeys, plan.CacheKeys);

        Assert.True(await service.RemovePreparationAsync(Admin, ModelCatalog.Fp16ModelId, Ct));
        Assert.Single(await AuditAsync(env, "npu.model-preparation-removed"));
        Assert.Equal(NpuSupportReasons.ModelNotPrepared, service.Evaluate(ModelCatalog.Fp16ModelId).Reason);
        Assert.NotNull(providers);
    }

    [Theory]
    [InlineData(0.2, 0.9999, NpuPreparationStates.Unsupported, "ran on the NPU")]
    [InlineData(0.97, 0.95, NpuPreparationStates.Unsupported, "differ too much")]
    [InlineData(0.97, 0.9995, NpuPreparationStates.Supported, null)]
    public void The_outcome_needs_most_of_the_time_on_the_NPU_and_vectors_like_the_CPU(double share, double cosine, string state, string? reason)
    {
        var decided = NpuModelPreparationService.Decide(Preparation(), new NpuPrepareResult { Shapes = [new NpuShapeResult(8, 128, 1, 1, 1, share, cosine)] });
        Assert.Equal(state, decided.State);
        if (reason is null) Assert.Null(decided.Reason);
        else Assert.Contains(reason, decided.Reason, StringComparison.Ordinal);
        Assert.Equal(NpuPreparationStates.Failed, NpuModelPreparationService.Decide(Preparation(), new NpuPrepareResult { Error = "the NPU compiler ended" }).State);
    }

    [Fact]
    public async Task Installing_a_provider_is_audited_and_a_failure_keeps_the_reason()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The Windows ML catalog exists on Windows only.");
        await using var env = await TestEnvironment.CreateAsync();
        var pack = new FakePack(Provider(Qnn, NpuPackProviderStates.NotInstalled)) { FailInstall = true };
        var service = Service(env, new DataPaths(data), new FakeRunner(new NpuPrepareResult()), out _, pack);
        var error = await Assert.ThrowsAsync<ContextIndex.Modules.Projects.ValidationException>(() => service.InstallProviderAsync(Admin, Qnn, Ct));
        Assert.Contains("offline", string.Join(" ", error.Errors.SelectMany(e => e.Value)), StringComparison.Ordinal);
        var audit = Assert.Single(await AuditAsync(env, "npu.provider-installed"));
        Assert.False(audit.Success);
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.InstallProviderAsync(AccessScope.Anonymous, Qnn, Ct));
        pack.FailInstall = false;
        var overview = await service.InstallProviderAsync(Admin, Qnn, Ct);
        Assert.Equal(NpuProviderStates.Ready, overview.Environment.Providers.Single().State);
        Assert.Single(await AuditAsync(env, "npu.provider-installed"), a => a.Success);
    }

    [Fact]
    public void Without_the_plugin_or_its_licence_the_NPU_is_offered_with_the_plugin_and_never_used()
    {
        Assert.SkipWhen(NpuExecutionProviders.SystemUnsupported() is not null, "This system cannot run NPU execution providers.");
        var none = new NpuExecutionProviders(() => null, new FakeRegistry(), new NpuOptions(), data).Detect(register: true);
        Assert.Equal(NpuSupportReasons.PluginRequired, none.Unavailable);
        Assert.Contains("npu-acceleration extension point", none.Detail, StringComparison.Ordinal);
        Assert.False(none.PluginActive);
        var registry = new FakeRegistry();
        var unlicensed = Providers(new FakePack(Provider(Vitis, NpuPackProviderStates.Installed)), registry,
            new NpuOptions(), licensed: false).Detect(register: true);
        Assert.Equal(NpuSupportReasons.PluginUnlicensed, unlicensed.Unavailable);
        Assert.Empty(registry.Registered);
        Assert.True(NpuSupportReasons.OffersPlugin(unlicensed.Unavailable));
    }

    [Fact]
    public void A_trial_licence_works_with_its_days_left_and_after_its_end_the_NPU_is_offered_again_with_the_reason()
    {
        Assert.SkipWhen(NpuExecutionProviders.SystemUnsupported() is not null, "This system cannot run NPU execution providers.");
        var pack = new FakePack(Provider(Vitis, NpuPackProviderStates.Installed));
        PluginLicenseStatus? status = new(PluginLicenseStates.Valid, "trial", DateTimeOffset.UtcNow, ValidUntil: DateTimeOffset.UtcNow.AddDays(2.5), Trial: true);
        var registry = new FakeRegistry();
        var providers = new NpuExecutionProviders(Pack(pack), registry, new NpuOptions(), data, license: () => status);
        var trial = providers.Detect(register: true);
        Assert.Null(trial.Unavailable);
        Assert.Equal((true, 3), (trial.PluginActive, trial.TrialDaysLeft));
        Assert.Single(trial.Devices);

        // The trial ended: the resolver offers no pack any more and the plugin refuses; the NPU is offered with "Trial ended".
        status = new(PluginLicenseStates.TrialEnded, "The trial ended.", DateTimeOffset.UtcNow, ValidUntil: DateTimeOffset.UtcNow.AddMinutes(-1), Trial: true);
        var ended = new NpuExecutionProviders(() => null, registry, new NpuOptions(), data, license: () => status).Detect(register: true);
        Assert.Equal(NpuSupportReasons.TrialEnded, ended.Unavailable);
        Assert.Contains("Trial ended", ended.Detail, StringComparison.Ordinal);
        Assert.True(NpuSupportReasons.OffersPlugin(ended.Unavailable));
        Assert.Null(ended.TrialDaysLeft);
    }

    [Fact]
    public void Models_that_cannot_run_on_an_NPU_in_principle_say_why()
    {
        Assert.Null(NpuModelPreparationService.Incompatible(ModelCatalog.Find(ModelCatalog.Fp16ModelId)));
        Assert.Contains("decoder", NpuModelPreparationService.Incompatible(ModelCatalog.Find(ModelCatalog.Qwen3EmbeddingId)), StringComparison.Ordinal);
        Assert.Contains("1024 tokens", NpuModelPreparationService.Incompatible(ModelCatalog.Find(ModelCatalog.BgeM3Id)), StringComparison.Ordinal);
        Assert.NotNull(NpuModelPreparationService.Incompatible(null));
    }

    [Fact]
    public void Shapes_cover_the_inputs_and_group_texts_by_the_smallest_shape_that_holds_them()
    {
        Assert.Equal([new NpuShape(8, 128), new NpuShape(4, 256), new NpuShape(2, 512)], NpuShapes.For(512));
        Assert.Equal([new NpuShape(8, 128), new NpuShape(5, 200)], NpuShapes.For(200));
        Assert.Empty(NpuShapes.For(8192));
        var calls = NpuShapes.Batches([10, 300, 120, 129, 500, 3, 4, 5, 6, 7, 8, 9, 11], NpuShapes.For(512));
        Assert.Equal(Enumerable.Range(0, 13), calls.SelectMany(c => c.Indexes).Order());
        Assert.All(calls, c => Assert.True(c.Indexes.Length <= c.Shape.Batch));
        Assert.Equal(new NpuShape(2, 512), calls[0].Shape);
        var rows = NpuSessions.Fill([[1, 2, 3]], new NpuShape(4, 2));
        Assert.Equal(4, rows.Length);
        Assert.All(rows, r => Assert.Equal([1, 2], r));
    }

    [Fact]
    public void The_profile_names_the_provider_share_of_the_kernel_time()
    {
        const string profile = """
            [{"cat":"Session","name":"model_run","dur":100},
             {"cat":"Node","name":"/Gather","dur":5,"args":{"provider":"CPUExecutionProvider"}},
             {"cat":"Node","name":"fused","dur":95,"args":{"provider":"VitisAIExecutionProvider"}}]
            """;
        Assert.Equal(0.95, NpuSessions.ProviderTimeShare(profile, Vitis)!.Value, 3);
        Assert.Equal(0, NpuSessions.ProviderTimeShare(profile, Qnn));
        Assert.Null(NpuSessions.ProviderTimeShare("[]", Qnn));
    }

    [Fact]
    public void The_cosine_of_the_preparation_is_the_engines_and_refuses_vectors_that_are_not_numbers()
    {
        var random = new Random(20261224);
        foreach (var size in new[] { 1, 384, 768, 1024 })
            for (var round = 0; round < 50; round++)
            {
                var a = Enumerable.Range(0, size).Select(_ => random.NextSingle() * 2 - 1).ToArray();
                var b = a.Select(v => v + random.NextSingle() * 0.2f - 0.1f).ToArray();
                Assert.Equal(BitConverter.DoubleToInt64Bits(PreviousCosine(a, b)), BitConverter.DoubleToInt64Bits(NpuPreparationWorker.Cosine(a, b)));
            }
        Assert.Equal(0, NpuPreparationWorker.Cosine([], []));
        Assert.Equal(0, NpuPreparationWorker.Cosine([1, 2], [1]));
        Assert.Equal(0, NpuPreparationWorker.Cosine([0, 0], [1, 1]));
        // The engine answers NaN here, and NaN is not below any limit: an NPU that computes nothing usable would count as supported.
        foreach (var broken in new[] { float.NaN, float.PositiveInfinity })
        {
            var cosine = NpuPreparationWorker.Cosine([broken, 1], [1, 1]);
            Assert.Equal(0, cosine);
            var decided = NpuModelPreparationService.Decide(Preparation(), new NpuPrepareResult { Shapes = [new NpuShapeResult(8, 128, 1, 1, 1, 0.97, cosine)] });
            Assert.Equal(NpuPreparationStates.Unsupported, decided.State);
        }
    }

    /// <summary>The arithmetic of the preparation before it used ContextIndex Engine.</summary>
    private static double PreviousCosine(float[] a, float[] b)
    {
        double dot = 0, na = 0, nb = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * (double)b[i];
            na += a[i] * (double)a[i];
            nb += b[i] * (double)b[i];
        }
        return na > 0 && nb > 0 ? dot / Math.Sqrt(na * nb) : 0;
    }

    /// <summary>
    /// What the engine's own preparation (<c>OnnxModelPreparation</c>) has in common with the product's: the limits. Its shapes hold fewer or more
    /// texts for some input lengths, so the product keeps its own (docs/design/ENGINE-ADOPTION.md, slice 6).
    /// </summary>
    [Fact]
    public void The_limits_are_the_engines_and_the_shapes_only_for_some_lengths()
    {
        var engine = new EngineOnnx.ModelPreparationOptions(data);
        Assert.Equal((engine.MinProviderShare, engine.MinCosine, engine.Timeout.TotalMinutes),
            (NpuModelPreparationService.MinNpuShare, NpuModelPreparationService.MinCosine, new NpuOptions().PrepareTimeoutMinutes));
        static bool Same(int tokens) => NpuShapes.For(tokens).Select(s => (s.Batch, s.Sequence))
            .SequenceEqual(EngineOnnx.EmbeddingInputShapes.For(tokens).Select(s => (s.Texts, s.Tokens)));
        Assert.Equal([.. Enumerable.Range(1, 128), .. Enumerable.Range(205, 52), .. Enumerable.Range(342, 171)], Enumerable.Range(1, 512).Where(Same));
        Assert.True(Same(513));
    }

    [Fact]
    public void The_worker_is_this_application_started_again()
    {
        var start = ProcessNpuPreparationRunner.StartInfo(Path.Combine(data, "request.json"));
        Assert.Equal(NpuPreparationWorker.Argument, start.ArgumentList[^2]);
        Assert.Equal(Path.Combine(data, "request.json"), start.ArgumentList[^1]);
    }

    private static NpuModelPreparationService Service(TestEnvironment env, DataPaths paths, INpuPreparationRunner runner, out NpuExecutionProviders providers, FakePack? pack = null)
    {
        pack ??= new FakePack(Provider(Vitis, NpuPackProviderStates.Installed));
        providers = new NpuExecutionProviders(Pack(pack), new FakeRegistry(), new NpuOptions(), paths.DataDirectory);
        return new NpuModelPreparationService(providers, new NpuModelStore(paths.DataDirectory), runner, paths, new ContextIndexOptions(),
            env.Services.GetRequiredService<IServiceScopeFactory>());
    }

    private const string Vitis = "VitisAIExecutionProvider";
    private const string Qnn = "QNNExecutionProvider";

    private NpuExecutionProviders Providers(FakePack pack, FakeRegistry registry, NpuOptions options, bool licensed = true)
    {
        pack.Licensed = licensed;
        return new(Pack(pack), registry, options, data);
    }

    private static Func<NpuPackHandle?> Pack(FakePack pack) => () => new NpuPackHandle(pack, "contextindex.npu-acceleration/npu", null);

    private static NpuPackProvider Provider(string name, string state) =>
        new(name, name == Qnn ? "Qualcomm" : "AMD", name == Qnn ? "Qualcomm (QNN)" : "AMD (VitisAI)", "windows-ml", state, "2.1000.81.0", true,
            state == NpuPackProviderStates.Ready ? $@"C:\ep\{name}.dll" : null, state == NpuPackProviderStates.NotInstalled, null);

    /// <summary>A pack (the npu-acceleration contract) with fixed providers: preparing makes installed ones ready, installing makes missing ones ready.</summary>
    private sealed class FakePack(params NpuPackProvider[] providers) : INpuAccelerationPack
    {
        private readonly List<NpuPackProvider> list = [.. providers];
        public string Id => "npu";
        public string DisplayName => "Fake NPU pack";
        public bool Licensed { get; set; } = true;
        public bool FailInstall { get; set; }
        public string? Unavailable { get; init; }
        public List<string> Installed { get; } = [];

        public Task<NpuPackDetection> DetectAsync(NpuPackRequest request, CancellationToken cancellationToken)
        {
            Refuse();
            var shown = list.Select(p => request.Prepare && p.State == NpuPackProviderStates.Installed ? Ready(p) : p).ToList();
            return Task.FromResult(new NpuPackDetection(shown, shown.Count == 0 ? Unavailable : null, null));
        }

        public Task<NpuPackDetection> InstallAsync(NpuPackRequest request, string provider, CancellationToken cancellationToken)
        {
            Refuse();
            if (FailInstall) throw new InvalidOperationException("the Microsoft Store is not reachable (offline)");
            var index = list.FindIndex(p => p.Name == provider);
            list[index] = Ready(list[index]);
            Installed.Add(provider);
            return DetectAsync(request, cancellationToken);
        }

        public Task<NpuSessionDescription> DescribeSessionAsync(NpuSessionRequest request, CancellationToken cancellationToken)
        {
            Refuse();
            return Task.FromResult(new NpuSessionDescription(new Dictionary<string, string> { ["cache_key"] = request.CacheKey }, new Dictionary<string, string>(), null));
        }

        private static NpuPackProvider Ready(NpuPackProvider p) => p with { State = NpuPackProviderStates.Ready, LibraryPath = $@"C:\ep\{p.Name}.dll", CanInstall = false };

        private void Refuse()
        {
            if (!Licensed) throw new PluginWorkRefusedException("NPU acceleration: no valid licence.");
        }
    }

    private static Task<List<AuditEvent>> AuditAsync(TestEnvironment env, string action) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync());

    private static void InstallFakeModel(DataPaths paths, string model)
    {
        var directory = Directory.CreateDirectory(Path.Combine(paths.ModelsDirectory, ModelCatalog.SafeDirectoryName(model))).FullName;
        File.WriteAllText(Path.Combine(directory, ModelCatalog.ModelFileName), "");
        File.WriteAllText(Path.Combine(directory, ModelCatalog.TokenizerFileName), "{}");
    }

    private static async Task<NpuModelPreparation> WaitAsync(NpuModelPreparationService service, string model, TimeSpan? limit = null)
    {
        var until = DateTime.UtcNow + (limit ?? TimeSpan.FromSeconds(30));
        while (DateTime.UtcNow < until)
        {
            var overview = await service.GetOverviewAsync(Admin, false, Ct);
            if (overview.Models.FirstOrDefault(m => m.Model == model)?.Preparation is { State: not NpuPreparationStates.Preparing } done) return done;
            await Task.Delay(200, Ct);
        }
        throw new TimeoutException("The preparation did not finish.");
    }

    private static NpuModelPreparation Preparation() => new()
    {
        Model = "m", Provider = Vitis, Device = "npu:1022-17f0", State = NpuPreparationStates.Preparing,
    };

    private sealed class FakeRegistry : IOrtEpRegistry
    {
        public bool Fail { get; init; }
        public string Provider { get; init; } = Vitis;
        public uint VendorId { get; init; } = 0x1022;
        public uint DeviceId { get; init; } = 0x17F0;
        public List<(string, string)> Registered { get; } = [];
        public string Version => "1.24.4";

        public void Register(string name, string libraryPath)
        {
            if (Fail) throw new InvalidOperationException("Error 1114");
            Registered.Add((name, libraryPath));
        }

        public IReadOnlyList<OrtEpDeviceInfo> Devices() => Registered.Select(r => new OrtEpDeviceInfo(r.Item1, "AMD", "NPU", r.Item1 == Provider ? VendorId : 0x1022,
            r.Item1 == Provider ? DeviceId : 0x17F0, "NPU Compute Accelerator Device", new Dictionary<string, string> { ["LUID"] = "189462" })).ToList();

        public void Append(SessionOptions options, string provider, uint vendorId, uint deviceId, IReadOnlyDictionary<string, string> providerOptions) =>
            throw new NotSupportedException();
    }

    private sealed class FakeRunner(NpuPrepareResult result) : INpuPreparationRunner
    {
        public List<NpuPrepareRequest> Requests { get; } = [];

        public Task<NpuPrepareResult> RunAsync(NpuPrepareRequest request, TimeSpan timeout, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(result);
        }
    }

}
