// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// Which ONNX Runtime core a build carries (Directory.Build.props, <c>ContextIndexOnnxGpuCore</c>): Linux x64 gets the core and provider-bridge
/// library of the CUDA-capable build (an NVIDIA pack's CUDA provider only works with a core of that build; with the CPU package's core the
/// server dies with SIGSEGV in the first CUDA session), every other platform keeps its own build. The evaluation tests run MSBuild on the real
/// project files; the runtime tests check the native files this build carries and run a CPU session through them, so a machine without an
/// NVIDIA GPU (and without any CUDA library) is shown to work with the GPU-capable core.
/// </summary>
public sealed class OnnxRuntimeCoreTests
{
    private static readonly string Root = PluginLoaderTests.FindRepositoryRoot()!;

    /// <summary>The ONNX Runtime packages a build for a runtime identifier restores, and the value of the flavour switches.</summary>
    private static (string GpuCore, string DirectMl, string[] Packages) Evaluate(params string[] properties)
    {
        var project = Path.Combine(Root, "src", "ContextIndex.Infrastructure", "ContextIndex.Infrastructure.csproj");
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "msbuild", project, "-nologo", "-getProperty:ContextIndexOnnxGpuCore,ContextIndexDirectML", "-getItem:PackageReference" })
            start.ArgumentList.Add(argument);
        foreach (var property in properties) start.ArgumentList.Add("-p:" + property);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        Assert.True(process.WaitForExit(120_000), "dotnet msbuild did not finish.");
        Assert.True(process.ExitCode == 0, "dotnet msbuild failed: " + error.Result + output.Result);
        using var json = JsonDocument.Parse(output.Result);
        var props = json.RootElement.GetProperty("Properties");
        var packages = json.RootElement.GetProperty("Items").GetProperty("PackageReference").EnumerateArray()
            .Select(p => p.GetProperty("Identity").GetString()!).Where(id => id.StartsWith("Microsoft.ML.OnnxRuntime", StringComparison.Ordinal)
                && !id.EndsWith(".EP.WebGpu", StringComparison.Ordinal) && id != "Microsoft.AI.DirectML").Order(StringComparer.Ordinal).ToArray();
        return (props.GetProperty("ContextIndexOnnxGpuCore").GetString()!, props.GetProperty("ContextIndexDirectML").GetString()!, packages);
    }

    private const string Cpu = "Microsoft.ML.OnnxRuntime";
    private const string GpuLinux = "Microsoft.ML.OnnxRuntime.Gpu.Linux";
    private const string DirectMl = "Microsoft.ML.OnnxRuntime.DirectML";

    [Theory]
    // A runtime identifier build: the explicit value of the release scripts and the Dockerfile, and the default without it.
    [InlineData("RuntimeIdentifier=linux-x64", "true", "false", GpuLinux)]
    [InlineData("RuntimeIdentifier=linux-x64;ContextIndexDirectML=false;ContextIndexOnnxGpuCore=true", "true", "false", GpuLinux)]
    [InlineData("RuntimeIdentifier=linux-x64;ContextIndexOnnxGpuCore=false", "false", "false", Cpu)]
    [InlineData("RuntimeIdentifier=linux-x64;ContextIndexDirectML=true", "false", "true", DirectMl)]
    [InlineData("RuntimeIdentifier=linux-x64;_IsPacking=true", "false", "false", Cpu)]
    [InlineData("RuntimeIdentifier=linux-arm64", "false", "false", Cpu)]
    [InlineData("RuntimeIdentifier=linux-arm64;ContextIndexOnnxGpuCore=false", "false", "false", Cpu)]
    [InlineData("RuntimeIdentifier=osx-arm64", "false", "false", Cpu)]
    [InlineData("RuntimeIdentifier=osx-x64", "false", "false", Cpu)]
    [InlineData("RuntimeIdentifier=win-arm64", "false", "true", DirectMl)]
    [InlineData("RuntimeIdentifier=win-arm64;ContextIndexDirectML=false", "false", "false", Cpu)]
    [InlineData("RuntimeIdentifier=win-x64", "false", "true", DirectMl)]
    [InlineData("RuntimeIdentifier=win-x64;ContextIndexDirectML=false", "false", "false", Cpu)]
    [InlineData("RuntimeIdentifier=win-x64;ContextIndexDirectML=false;ContextIndexOnnxGpuCore=false", "false", "false", Cpu)]
    public void The_runtime_identifier_selects_the_ONNX_Runtime_core(string properties, string gpuCore, string directMl, string package)
    {
        var (core, ml, packages) = Evaluate(properties.Split(';'));
        Assert.Equal(gpuCore, core);
        Assert.Equal(directMl, ml);
        // The managed API package comes with the native package as its dependency (the same version, pinned below).
        Assert.Equal([package], packages);
    }

    [Fact]
    public void A_build_without_a_runtime_identifier_follows_the_machine_it_runs_on()
    {
        var (core, directMl, packages) = Evaluate();
        var linuxX64 = RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && RuntimeInformation.OSArchitecture == Architecture.X64;
        // Windows: DirectML; Linux x64: the CUDA-capable core (the same files as the release archive); everything else: the CPU package.
        Assert.Equal(linuxX64 ? "true" : "false", core);
        Assert.Equal(RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "true" : "false", directMl);
        Assert.Equal([RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? DirectMl : linuxX64 ? GpuLinux : Cpu], packages);
    }

    [Fact]
    public void The_CPU_package_and_the_GPU_core_package_have_one_version_because_the_core_and_the_bridge_library_of_a_release_belong_together()
    {
        var props = File.ReadAllText(Path.Combine(Root, "Directory.Packages.props"));
        string VersionOf(string id) => System.Text.RegularExpressions.Regex.Match(props, "<PackageVersion Include=\"" + System.Text.RegularExpressions.Regex.Escape(id) + "\" Version=\"([^\"]+)\"").Groups[1].Value;
        var cpu = VersionOf(Cpu);
        Assert.Equal("$(OnnxRuntimeVersion)", cpu);
        Assert.Equal(cpu, VersionOf(GpuLinux));
        Assert.Matches(@"<OnnxRuntimeVersion>\d+\.\d+\.\d+</OnnxRuntimeVersion>", props);
    }

    /// <summary>
    /// macOS on Intel: ONNX Runtime 1.24 dropped the osx-x64 build, so a build for osx-x64 (and a development build on an Intel Mac, and only
    /// those) takes the last release with it, through the central package version, so that the managed binding of every project in the build
    /// matches the native library.
    /// </summary>
    [Theory]
    [InlineData("osx-x64", true)]
    [InlineData("osx-arm64", false)]
    [InlineData("win-arm64", false)]
    [InlineData("linux-arm64", false)]
    [InlineData("", false)]
    public void Only_a_build_for_Intel_Macs_takes_the_last_ONNX_Runtime_with_osx_x64_files(string runtimeIdentifier, bool legacy)
    {
        var project = Path.Combine(Root, "src", "ContextIndex.Infrastructure", "ContextIndex.Infrastructure.csproj");
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "msbuild", project, "-nologo", "-getProperty:OnnxRuntimeVersion,OnnxRuntimeOsxX64Version", "-getItem:PackageVersion",
                     "-p:RuntimeIdentifier=" + runtimeIdentifier, "-p:ContextIndexDirectML=false", "-p:ContextIndexOnnxGpuCore=false" })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        Assert.True(process.WaitForExit(120_000), "dotnet msbuild did not finish.");
        Assert.True(process.ExitCode == 0, "dotnet msbuild failed: " + error.Result + output.Result);
        using var json = JsonDocument.Parse(output.Result);
        var props = json.RootElement.GetProperty("Properties");
        var current = props.GetProperty("OnnxRuntimeVersion").GetString();
        var osxX64 = props.GetProperty("OnnxRuntimeOsxX64Version").GetString();
        Assert.Equal("1.23.2", osxX64);
        Assert.NotEqual(current, osxX64);
        var versions = json.RootElement.GetProperty("Items").GetProperty("PackageVersion").EnumerateArray()
            .Where(p => p.GetProperty("Identity").GetString() == Cpu).Select(p => p.GetProperty("Version").GetString()).ToArray();
        // A build without a runtime identifier follows the machine: only an Intel Mac takes the older release.
        if (runtimeIdentifier.Length == 0) legacy = OperatingSystem.IsMacOS() && RuntimeInformation.OSArchitecture == Architecture.X64;
        Assert.Equal([legacy ? osxX64 : current], versions);
    }

    /// <summary>Whether this build restored the GPU-core package (its name is in the dependency file of the test host).</summary>
    private static bool BuiltWithGpuCore()
    {
        var deps = Path.Combine(AppContext.BaseDirectory, "ContextIndex.IntegrationTests.deps.json");
        return File.Exists(deps) && File.ReadAllText(deps).Contains(GpuLinux + "/", StringComparison.Ordinal);
    }

    /// <summary>The ONNX Runtime core library this process loaded (the session below loads it), or null when it cannot be found.</summary>
    private static string? LoadedCore() => Process.GetCurrentProcess().Modules.Cast<ProcessModule>()
        .Select(m => m.FileName).FirstOrDefault(f => Path.GetFileName(f) is "libonnxruntime.so" or "onnxruntime.dll" or "libonnxruntime.dylib");

    /// <summary>A CPU session of the smallest model there is (y = Identity(x), a float vector of two), whatever core the platform loads.</summary>
    [Fact]
    public void A_CPU_session_runs_through_the_core_of_this_build_without_any_CUDA_library()
    {
        using var options = new SessionOptions();
        using var session = new InferenceSession(IdentityModel(), options);
        using var results = session.Run([NamedOnnxValue.CreateFromTensor("x", new DenseTensor<float>(new float[] { 1.5f, -2f }, [2]))]);
        Assert.Equal([1.5f, -2f], results.Single().AsTensor<float>().ToArray());
        Assert.Contains("CPUExecutionProvider", OrtEnv.Instance().GetAvailableProviders());
    }

    /// <summary>
    /// The files of Linux x64: the core exports the CUDA bridge when (and only when) the GPU-core package was restored, the core and its
    /// provider-bridge library sit side by side, and neither the CUDA nor the TensorRT provider of the package was copied (the NVIDIA pack
    /// downloads its provider).
    /// </summary>
    [Fact]
    public void On_Linux_x64_the_core_exports_the_CUDA_bridge_and_ships_no_provider()
    {
        Assert.SkipUnless(RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && RuntimeInformation.OSArchitecture == Architecture.X64, "Linux x64 only.");
        using (var session = new InferenceSession(IdentityModel())) Assert.NotNull(session);
        var core = LoadedCore();
        Assert.NotNull(core);
        Assert.True(NativeLibrary.TryLoad(core!, out var handle));
        try
        {
            var exportsCuda = NativeLibrary.TryGetExport(handle, "OrtSessionOptionsAppendExecutionProvider_CUDA", out _);
            Assert.Equal(BuiltWithGpuCore(), exportsCuda);
            Assert.True(NativeLibrary.TryGetExport(handle, "OrtSessionOptionsAppendExecutionProvider_CPU", out _));
        }
        finally { NativeLibrary.Free(handle); }
        var folder = Path.GetDirectoryName(core)!;
        Assert.True(File.Exists(Path.Combine(folder, "libonnxruntime_providers_shared.so")), "the provider-bridge library of the core is missing next to it");
        foreach (var name in new[] { "libonnxruntime_providers_cuda.so", "libonnxruntime_providers_tensorrt.so", "libcudart.so.13", "libcublas.so.13", "libcudnn.so.9" })
            Assert.False(File.Exists(Path.Combine(folder, name)), name + " must not be shipped.");
    }

    // The model, encoded by hand (ONNX is Protocol Buffers): ir_version 8, opset 13, one node (Identity, x -> y) and float[2] inputs and outputs.
    private static byte[] IdentityModel()
    {
        static byte[] Field(int number, byte[] payload) => [(byte)(number << 3 | 2), (byte)payload.Length, .. payload];
        static byte[] Varint(int number, int value) => [(byte)(number << 3), (byte)value];
        static byte[] Text(int number, string text) => Field(number, System.Text.Encoding.ASCII.GetBytes(text));
        static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(p => p)];
        byte[] Value(string name) => Join(Text(1, name), Field(2, Field(1, Join(Varint(1, 1), Field(2, Field(1, Varint(1, 2)))))));
        var node = Join(Text(1, "x"), Text(2, "y"), Text(4, "Identity"));
        var graph = Join(Field(1, node), Text(2, "identity"), Field(11, Value("x")), Field(12, Value("y")));
        return Join(Varint(1, 8), Field(8, Join(Text(1, ""), Varint(2, 13))), Field(7, graph));
    }
}
