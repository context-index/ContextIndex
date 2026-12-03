// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Npu;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.IntegrationTests.Extensions;

/// <summary>
/// The <c>execution-providers</c> point with several acceleration packs at once (contract 2): each pack serves its vendor's GPUs, the provider
/// is chosen per GPU (audited), the host registers the pack's library with its own ONNX Runtime once and appends the GPU's device, installs
/// need the vendor licences accepted (audited with the outcome), and a provider that cannot run on a GPU falls back with the reason.
/// </summary>
public sealed class AccelerationHostTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DxgiAdapter Nvidia = new(0, "NVIDIA RTX", 0x10DE, 0x2C59, "0x00000000_0x00016cc4", 16L << 30, 0, false, "32.0.15.9184");
    private static readonly DxgiAdapter Radeon = new(1, "AMD Radeon", 0x1002, 0x150E, "0x00000000_0x00028dca", 288L << 20, 8L << 30, false, "32.0.13062.3005");

    private static async Task<(TestEnvironment Env, FakeExtensionResolver Resolver, FakeRegistry Registry)> CreateAsync(IEmbeddingGpuDetector? detector = null)
    {
        var resolver = new FakeExtensionResolver();
        var registry = new FakeRegistry();
        var env = await TestEnvironment.CreateAsync(configureServices: s =>
        {
            s.AddSingleton<IExtensionPointResolver>(resolver);
            s.AddSingleton<IOrtEpRegistry>(registry);
            s.AddSingleton<IEmbeddingGpuDetector>(detector ?? new FixedDetector(Nvidia, Radeon));
        });
        return (env, resolver, registry);
    }

    private static ExecutionProviderHost Host(TestEnvironment env, FakeExtensionResolver resolver) =>
        new(resolver, new FixedDetector(Nvidia, Radeon), NullLogger<ExecutionProviderHost>.Instance, env.Services.GetService<ExtensionUsageMeter>(), env.Services);

    private static async Task<List<AuditEvent>> AuditAsync(TestEnvironment env, string action) =>
        await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action).ToListAsync(Ct));

    private static EmbeddingGpu Gpu(ExecutionDevice device, DxgiAdapter adapter) => new()
    {
        StableId = device.Id, Name = adapter.Name, AdapterIndex = adapter.Index, VendorId = adapter.VendorId, Luid = adapter.Luid,
        Kind = GpuDeviceKind.Discrete, Backend = EmbeddingGpuBackend.DirectML,
    };

    [Fact]
    public async Task Several_packs_serve_their_GPUs_with_a_per_device_choice_licenced_installs_and_fallbacks()
    {
        var (env, resolver, registry) = await CreateAsync();
        await using (env)
        {
            var library = Path.Combine(env.Root, "cuda", "onnxruntime_providers_cuda.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(library)!);
            File.WriteAllText(library, "");
            var nvidia = new GpuPack("nvidia", 0x10DE, ["cuda", "tensorrt-rtx"], library);
            var amd = new GpuPack("amd", 0x1002, ["migraphx"], null);
            resolver.Add(PluginExtensionPoints.ExecutionProviders, nvidia, plugin: "acme.nvidia");
            resolver.Add(PluginExtensionPoints.ExecutionProviders, amd, plugin: "acme.amd");
            var host = Host(env, resolver);

            var report = await host.DescribeAsync(Ct);
            Assert.Equal(2, report.Packs.Count);
            var nvidiaDevice = report.Devices.Single(d => d.VendorId == 0x10DE);
            var amdDevice = report.Devices.Single(d => d.VendorId == 0x1002);
            Assert.Contains(report.Choices, c => c.DeviceId == nvidiaDevice.Id && c.EffectiveKey == "acme.nvidia/nvidia" && c.EffectiveProvider == "cuda");
            Assert.Contains(report.Choices, c => c.DeviceId == amdDevice.Id && c.EffectiveKey == "acme.amd/amd" && c.EffectiveProvider == "migraphx");

            // Automatic: the pack that can use the GPU; its library is registered once with the host's ONNX Runtime.
            using (var options = new SessionOptions())
                Assert.Equal("cuda", host.ConfigureEmbeddingSession(options, Gpu(nvidiaDevice, Nvidia), "model"));
            using (var options = new SessionOptions())
                Assert.Equal("cuda", host.ConfigureEmbeddingSession(options, Gpu(nvidiaDevice, Nvidia), "model"));
            Assert.Equal([("CUDAExecutionProvider", library)], registry.Registered);
            Assert.Equal(2, registry.Appended.Count(a => a.Provider == "CUDAExecutionProvider" && a.VendorId == 0x10DE));
            using (var options = new SessionOptions())
                Assert.Equal("migraphx", host.ConfigureEmbeddingSession(options, Gpu(amdDevice, Radeon), "model"));

            // Another provider for the NVIDIA GPU, then the built-in one: audited with old -> new.
            report = await host.SelectDeviceAsync(TestEnvironment.Admin, new ExecutionProviderDeviceRequest(nvidiaDevice.Id, "acme.nvidia/nvidia#tensorrt-rtx"), Ct);
            Assert.Equal("tensorrt-rtx", report.Choices.Single(c => c.DeviceId == nvidiaDevice.Id).EffectiveProvider);
            using (var options = new SessionOptions())
                Assert.Equal("tensorrt-rtx", host.ConfigureEmbeddingSession(options, Gpu(nvidiaDevice, Nvidia), "model"));
            await host.SelectDeviceAsync(TestEnvironment.Admin, new ExecutionProviderDeviceRequest(nvidiaDevice.Id, ExecutionProviderSelections.BuiltIn), Ct);
            using (var options = new SessionOptions())
                Assert.Null(host.ConfigureEmbeddingSession(options, Gpu(nvidiaDevice, Nvidia), "model"));
            var changes = await AuditAsync(env, "execution-provider.device-selection-changed");
            Assert.Equal(2, changes.Count);
            Assert.Contains(changes, a => a.Details!.Contains("auto", StringComparison.Ordinal) && a.Details.Contains("tensorrt-rtx", StringComparison.Ordinal));

            await Assert.ThrowsAsync<ValidationException>(() => host.SelectDeviceAsync(TestEnvironment.Admin, new ExecutionProviderDeviceRequest(nvidiaDevice.Id, "acme.nvidia/nvidia#rocm"), Ct));
            await Assert.ThrowsAsync<ValidationException>(() => host.SelectDeviceAsync(TestEnvironment.Admin, new ExecutionProviderDeviceRequest("no-such-gpu", "auto"), Ct));
            await Assert.ThrowsAsync<ValidationException>(() => host.SelectDeviceAsync(TestEnvironment.Admin, new ExecutionProviderDeviceRequest(nvidiaDevice.Id, "acme.intel/intel#openvino"), Ct));
            await Assert.ThrowsAsync<AccessDeniedException>(() => host.SelectDeviceAsync(AccessScope.Anonymous, new ExecutionProviderDeviceRequest(nvidiaDevice.Id, "auto"), Ct));

            // Installs: the vendor licences first; the acceptance and the outcome are audited.
            await Assert.ThrowsAsync<ValidationException>(() => host.InstallAsync(TestEnvironment.Admin, new ExecutionProviderInstallRequestBody("acme.nvidia/nvidia", "runtime", false), Ct));
            var started = await host.InstallAsync(TestEnvironment.Admin, new ExecutionProviderInstallRequestBody("acme.nvidia/nvidia", "runtime", true), Ct);
            Assert.Equal("running", started.State);
            await WaitUntilAsync(() => host.InstallStatus("acme.nvidia/nvidia", "runtime")?.State == "succeeded");
            Assert.Equal(1, nvidia.Installs);
            Assert.Contains(nvidia.Progress, p => p.Stage == "Downloading");
            var accepted = Assert.Single(await AuditAsync(env, "execution-provider.license-accepted"));
            Assert.Contains("Vendor EULA <https://example.org/eula>", accepted.Details, StringComparison.Ordinal);
            await WaitUntilAsync(() => AuditAsync(env, "execution-provider.component-installed").GetAwaiter().GetResult().Count == 1);
            Assert.True((await AuditAsync(env, "execution-provider.component-installed")).Single().Success);
            await Assert.ThrowsAsync<ValidationException>(() => host.InstallAsync(TestEnvironment.Admin, new ExecutionProviderInstallRequestBody("acme.nvidia/nvidia", "nothing", true), Ct));

            // A provider that cannot run on a GPU: reported once, the built-in provider is used from then on, the page says why.
            host.ReportSessionFailure(Gpu(amdDevice, Radeon), "migraphx", "HIP failure 101: invalid device ordinal");
            Assert.Contains(resolver.Fallbacks, f => f.Key == "acme.amd/amd" && f.Reason.Contains("HIP failure", StringComparison.Ordinal));
            using (var options = new SessionOptions())
                Assert.Null(host.ConfigureEmbeddingSession(options, Gpu(amdDevice, Radeon), "model"));
            Assert.Contains("could not run on this GPU", host.Describe().Choices.Single(c => c.DeviceId == amdDevice.Id).Reason, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_pack_that_throws_or_names_a_missing_library_leaves_the_built_in_provider()
    {
        var (env, resolver, registry) = await CreateAsync();
        await using (env)
        {
            resolver.Add(PluginExtensionPoints.ExecutionProviders, new GpuPack("nvidia", 0x10DE, ["cuda"], Path.Combine(env.Root, "missing.dll")), plugin: "acme.nvidia");
            var host = Host(env, resolver);
            var device = host.Describe().Devices.Single(d => d.VendorId == 0x10DE);
            using var options = new SessionOptions();
            Assert.Null(host.ConfigureEmbeddingSession(options, Gpu(device, Nvidia), "model"));
            Assert.Contains(resolver.Fallbacks, f => f.Reason.Contains("does not exist", StringComparison.Ordinal));
            Assert.Empty(registry.Registered);

            resolver.Clear(PluginExtensionPoints.ExecutionProviders);
            resolver.Add(PluginExtensionPoints.ExecutionProviders, new GpuPack("nvidia", 0x10DE, ["cuda"], null) { Throw = true }, plugin: "acme.nvidia");
            await host.InvalidateAsync();
            Assert.Null(host.ConfigureEmbeddingSession(options, Gpu(device, Nvidia), "model"));
            Assert.Contains(resolver.Fallbacks, f => f.Reason.StartsWith("Detection failed", StringComparison.Ordinal));
            Assert.Contains("detection failed", host.Describe().Packs.Single().Problems.Single(), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A pack's failure reaches the fallback reason (log, audit trail, administration page) with the exception's message, not only its type, so
    /// that "Choosing the chat backend failed: InvalidOperationException" cannot hide a missing library; a message is one line, clipped, and
    /// redacted (a URL with credentials, a bearer token).
    /// </summary>
    [Fact]
    public async Task A_failing_pack_reports_the_message_of_its_exception_without_secrets()
    {
        var (env, resolver, _) = await CreateAsync();
        await using (env)
        {
            resolver.Add(PluginExtensionPoints.ExecutionProviders, new GpuPack("nvidia", 0x10DE, ["cuda"], null) { Throw = true }, plugin: "acme.nvidia");
            var host = Host(env, resolver);
            var device = host.Describe().Devices.Single(d => d.VendorId == 0x10DE);
            using var options = new SessionOptions();
            Assert.Null(host.ConfigureEmbeddingSession(options, Gpu(device, Nvidia), "model"));
            Assert.Contains(resolver.Fallbacks, f => f.Reason == "Detection failed: InvalidOperationException: broken");

            resolver.Clear(PluginExtensionPoints.ExecutionProviders);
            resolver.Add(PluginExtensionPoints.ExecutionProviders, new GpuPack("nvidia", 0x10DE, ["cuda"], null) { ThrowChat = true }, plugin: "acme.nvidia");
            await host.InvalidateAsync();
            Assert.Null(host.SelectChatBackend());
            var reason = Assert.Single(resolver.Fallbacks, f => f.Reason.StartsWith("Choosing the chat backend failed", StringComparison.Ordinal)).Reason;
            Assert.StartsWith("Choosing the chat backend failed: InvalidOperationException: libggml-cpu.so is missing", reason, StringComparison.Ordinal);
            Assert.DoesNotContain("\n", reason, StringComparison.Ordinal);
            Assert.DoesNotContain("hunter2", reason, StringComparison.Ordinal);
            Assert.DoesNotContain("0123456789abcdef0123456789abcdef", reason, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_failure_text_is_the_type_alone_for_an_empty_message_and_at_most_200_characters_of_the_message()
    {
        Assert.Equal("InvalidOperationException", ExecutionProviderHost.Failure(new InvalidOperationException("")));
        var long200 = ExecutionProviderHost.Failure(new InvalidOperationException(new string('x', 500)));
        Assert.Equal("InvalidOperationException: ".Length + 200, long200.Length);
        Assert.Equal("NotSupportedException: a b", ExecutionProviderHost.Failure(new NotSupportedException("a\r\nb")));
    }

    /// <summary>
    /// WSL 2 (faked report: /dev/dxg, the Windows driver's libcuda.so and nvidia-smi, no DRM card, no Vulkan device): the host lists the NVIDIA
    /// GPU for the packs, tells them the environment, refuses to install a component the pack marks not installable, and audits the offer that
    /// became unavailable once (with the reason), and again when it changes.
    /// </summary>
    [Fact]
    public async Task In_WSL_2_the_host_lists_the_NVIDIA_GPU_passes_the_environment_and_audits_the_unavailable_offer()
    {
        // No real DXGI adapter in play here (Linux has none): the embedding hardware probe gets an empty detector too, else its own DI
        // registration (the other tests' Nvidia + Radeon) would leak into the listed devices.
        var (env, resolver, _) = await CreateAsync(new FixedDetector());
        await using (env)
        {
            var gpu = new LinuxNvidiaGpu(0, "NVIDIA GeForce RTX 5080 Laptop GPU", "5f2c0d1e9a8b7c6d5e4f3a2b1c0d9e8f", "0000:01:00.0", 16303L << 20, null, null, "591.84", "nvidia-smi");
            var report = new LinuxGpuReport(GpuEnvironments.Wsl2, true, "591.84", "/usr/lib/wsl/lib/libcuda.so.1", [gpu], ["dxg", "libcuda", "nvidia-smi"]);
            var pack = new EnvironmentPack();
            resolver.Add(PluginExtensionPoints.ExecutionProviders, pack, plugin: "acme.nvidia");
            var host = new ExecutionProviderHost(resolver, new FixedDetector(), NullLogger<ExecutionProviderHost>.Instance, env.Services.GetService<ExtensionUsageMeter>(),
                env.Services) { LinuxReport = () => report };

            var described = await host.DescribeAsync(Ct);
            Assert.Equal(ExecutionEnvironments.Wsl2, described.Environment);
            var device = Assert.Single(described.Devices);
            Assert.Equal(("nvidia:5f2c0d1e9a8b7c6d5e4f3a2b1c0d9e8f", "NVIDIA", 0x10DEu, "591.84"), (device.Id, device.Vendor, device.VendorId, device.DriverVersion));
            Assert.Equal(ExecutionEnvironments.Wsl2, pack.Environment);
            Assert.Equal(ExecutionProviderStates.Unavailable, described.Packs.Single().Offers.Single().State);

            // The pack's component is not installable here: the host refuses before the pack is asked (no download starts).
            var refused = await Assert.ThrowsAsync<ValidationException>(() =>
                host.InstallAsync(TestEnvironment.Admin, new ExecutionProviderInstallRequestBody("acme.nvidia/nvidia", "runtime", true), Ct));
            Assert.Contains("cannot be installed here", refused.Errors["component"].Single(), StringComparison.Ordinal);
            Assert.Equal(0, pack.Installs);

            // Audited once while the state stays (later detections of the same state write nothing), with the environment and the reason.
            await WaitUntilAsync(() => AuditAsync(env, "execution-provider.offer-state-changed").GetAwaiter().GetResult().Count == 1);
            await host.InvalidateAsync();
            host.Describe();
            await Task.Delay(200, Ct);
            var audited = Assert.Single(await AuditAsync(env, "execution-provider.offer-state-changed"));
            Assert.Equal(("system", "acme.nvidia/nvidia#cuda gpu " + device.Id), (audited.Actor, audited.Target));
            Assert.Contains("unknown", audited.Details, StringComparison.Ordinal);
            Assert.Contains("unavailable", audited.Details, StringComparison.Ordinal);
            Assert.Contains("environment wsl2", audited.Details, StringComparison.Ordinal);
            Assert.Contains("CUDA cannot be used in WSL 2", audited.Details, StringComparison.Ordinal);

            // Native Linux (another report): a provider that can be installed is not audited when first seen; its change to unavailable is (old -> new).
            var native = report with { Environment = GpuEnvironments.Native };
            var nativeHost = new ExecutionProviderHost(resolver, new FixedDetector(), NullLogger<ExecutionProviderHost>.Instance, null, env.Services) { LinuxReport = () => native };
            var nativeReport = nativeHost.Describe();
            Assert.Equal(ExecutionEnvironments.Native, nativeReport.Environment);
            Assert.Equal(ExecutionProviderStates.NotInstalled, nativeReport.Packs.Single().Offers.Single().State);
            await Task.Delay(200, Ct);
            Assert.Single(await AuditAsync(env, "execution-provider.offer-state-changed"));
            pack.Unavailable = true;
            await nativeHost.InvalidateAsync();
            nativeHost.Describe();
            await WaitUntilAsync(() => AuditAsync(env, "execution-provider.offer-state-changed").GetAwaiter().GetResult().Count == 2);
            Assert.Contains(await AuditAsync(env, "execution-provider.offer-state-changed"),
                a => a.Details!.Contains("not-installed", StringComparison.Ordinal) && a.Details.Contains("environment native", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Linux_NVIDIA_GPUs_of_the_report_are_added_only_when_no_listed_device_is_an_NVIDIA_GPU()
    {
        var gpu = new LinuxNvidiaGpu(0, "NVIDIA L4", null, "0000:00:03.0", 24L << 30, null, null, "580.95.05", "procfs");
        var report = new LinuxGpuReport(GpuEnvironments.Native, true, "580.95.05", null, [gpu], ["procfs"]);
        var added = Assert.Single(ExecutionProviderHost.WithLinuxNvidia([], report));
        Assert.Equal(("nvidia:0", 24L << 30, -1), (added.Id, added.MemoryBytes, added.AdapterIndex));
        var vulkan = new ExecutionDevice("vk:10de-27b8-0", "NVIDIA L4", "NVIDIA", -1, 24L << 30, false) { VendorId = 0x10DE };
        Assert.Equal([vulkan], ExecutionProviderHost.WithLinuxNvidia([vulkan], report));
        var amd = new ExecutionDevice("vk:1002-150e-0", "AMD Radeon", "AMD", -1, 0, true) { VendorId = 0x1002 };
        Assert.Equal(2, ExecutionProviderHost.WithLinuxNvidia([amd], report).Count);
        Assert.Equal([amd], ExecutionProviderHost.WithLinuxNvidia([amd], null));
        Assert.Equal([amd], ExecutionProviderHost.WithLinuxNvidia([amd], LinuxGpuReport.None));
    }

    /// <summary>An NVIDIA pack that is unavailable in WSL 2 (and when told so), with a runtime it cannot install there.</summary>
    private sealed class EnvironmentPack : IExecutionProviderPack
    {
        public string? Environment;
        public bool Unavailable;
        public int Installs;
        public string Id => "nvidia";
        public string DisplayName => "nvidia pack";
        public int ContractVersion => 2;
        public IReadOnlyList<string> Providers => ["cuda"];

        public ExecutionProviderDetection Detect(ExecutionProviderDetectionRequest request)
        {
            Environment = request.Environment;
            var wsl = request.Environment == ExecutionEnvironments.Wsl2 || Unavailable;
            var detail = wsl ? "CUDA cannot be used in WSL 2: ONNX Runtime finds no GPU there." : null;
            var mine = request.Devices.Where(d => d.VendorId == 0x10DE).ToList();
            return new ExecutionProviderDetection(new Dictionary<string, string>(), detail is null ? [] : [detail])
            {
                Offers = mine.Select(d => new ExecutionProviderOffer(d.Id, "cuda", "CUDA", wsl ? ExecutionProviderStates.Unavailable : ExecutionProviderStates.NotInstalled, [], detail)).ToList(),
                Components = [new ExecutionProviderComponent("runtime", "CUDA runtime", "download", wsl ? ExecutionProviderStates.Unavailable : ExecutionProviderStates.NotInstalled,
                    "13.0", wsl ? 0 : 729L << 20, [new ExecutionProviderLicense("Vendor EULA", "https://example.org/eula")], true, CanInstall: !wsl, detail)],
            };
        }

        public ExecutionProviderResult ConfigureEmbeddingSession(EmbeddingSessionRequest request) => ExecutionProviderResult.Declined;

        public Task<ExecutionProviderDetection> InstallAsync(ExecutionProviderInstallRequest request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Installs);
            return Task.FromResult(Detect(request.Detection));
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("Timed out.");
            await Task.Delay(20, Ct);
        }
    }

    /// <summary>A contract-2 pack for one vendor: every provider ready for its GPUs, one installable component with a licence.</summary>
    private sealed class GpuPack(string id, uint vendor, IReadOnlyList<string> providers, string? library) : IExecutionProviderPack
    {
        public bool Throw { get; init; }
        public bool ThrowChat { get; init; }
        public int Installs;
        public List<ExecutionProviderInstallProgress> Progress { get; } = [];
        public string Id => id;
        public string DisplayName => id + " pack";
        public int ContractVersion => 2;
        public IReadOnlyList<string> Providers => providers;

        public ExecutionProviderDetection Detect(ExecutionProviderDetectionRequest request)
        {
            if (Throw) throw new InvalidOperationException("broken");
            var mine = request.Devices.Where(d => d.VendorId == vendor).ToList();
            return new ExecutionProviderDetection(mine.ToDictionary(d => d.Id, _ => providers[0]), [])
            {
                Offers = mine.SelectMany(d => providers.Select(p => new ExecutionProviderOffer(d.Id, p, p, ExecutionProviderStates.Ready, [], null))).ToList(),
                Components = [new ExecutionProviderComponent("runtime", "Vendor runtime", "download", ExecutionProviderStates.NotInstalled, "1.0", 1024,
                    [new ExecutionProviderLicense("Vendor EULA", "https://example.org/eula")], RequiresLicenseAcceptance: true, CanInstall: true, null)],
                Libraries = library is null ? [] : [new ExecutionProviderLibrary("CUDAExecutionProvider", library)],
            };
        }

        public ExecutionProviderResult ConfigureEmbeddingSession(EmbeddingSessionRequest request) => ExecutionProviderResult.Declined;

        public ChatNativeBackend? SelectChatBackend(ChatBackendRequest request) =>
            ThrowChat ? throw new InvalidOperationException("libggml-cpu.so is missing\r\nfrom https://user:hunter2@example.org/pack with Bearer 0123456789abcdef0123456789abcdef") : null;

        public ExecutionProviderSessionPlan? PlanEmbeddingSession(EmbeddingSessionRequest request) =>
            request.Device.VendorId != vendor ? null
                : new ExecutionProviderSessionPlan(request.Provider ?? providers[0], request.Provider == "tensorrt-rtx" ? "NvTensorRTRTXExecutionProvider"
                    : vendor == 0x10DE ? "CUDAExecutionProvider" : "MIGraphXExecutionProvider", new Dictionary<string, string>());

        public Task<ExecutionProviderDetection> InstallAsync(ExecutionProviderInstallRequest request, CancellationToken cancellationToken)
        {
            Assert.True(request.LicenseAccepted);
            Interlocked.Increment(ref Installs);
            var progress = new ExecutionProviderInstallProgress("Downloading", 512, 1024);
            Progress.Add(progress);
            request.Progress?.Report(progress);
            return Task.FromResult(Detect(request.Detection));
        }
    }

    private sealed class FixedDetector(params DxgiAdapter[] adapters) : IEmbeddingGpuDetector
    {
        public string? GpuUnsupported() => null;
        public IReadOnlyList<DxgiAdapter> Adapters() => adapters;
    }

    /// <summary>The ONNX Runtime registry: records registrations and appended GPU devices; MIGraphX and TensorRT for RTX count as present.</summary>
    private sealed class FakeRegistry : IOrtEpRegistry
    {
        public List<(string Provider, string Path)> Registered { get; } = [];
        public List<(string Provider, uint VendorId)> Appended { get; } = [];
        public string Version => "1.24.4";

        public void Register(string name, string libraryPath)
        {
            if (Registered.Any(r => r.Provider == name)) return;
            Registered.Add((name, libraryPath));
        }

        public IReadOnlyList<OrtEpDeviceInfo> Devices() =>
        [
            new("MIGraphXExecutionProvider", "AMD", "GPU", 0x1002, 0x150E, "AMD Radeon", new Dictionary<string, string>()),
            new("NvTensorRTRTXExecutionProvider", "NVIDIA", "GPU", 0x10DE, 0x2C59, "NVIDIA RTX", new Dictionary<string, string>()),
        ];

        public void Append(SessionOptions options, string provider, uint vendorId, uint deviceId, IReadOnlyDictionary<string, string> providerOptions) => throw new NotSupportedException();

        public void AppendGpu(SessionOptions options, string provider, uint vendorId, uint deviceId, string? luid, IReadOnlyDictionary<string, string> providerOptions) =>
            Appended.Add((provider, vendorId));
    }
}
