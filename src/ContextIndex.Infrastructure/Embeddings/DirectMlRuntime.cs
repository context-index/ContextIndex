// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>Where the DirectML library of this process comes from.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DirectMlSource>))]
public enum DirectMlSource
{
    /// <summary>No DirectML.dll was found (Windows 10 before version 1903).</summary>
    Missing = 0,
    /// <summary>The DirectML that ships with Windows (System32).</summary>
    System = 1,
    /// <summary>A DirectML.dll in the application's folder (placed there by hand; ContextIndex does not ship one).</summary>
    Application = 2,
    /// <summary>The DirectML redistributable installed by ContextIndex into the data directory (<see cref="DirectMlRedistributableService"/>).</summary>
    Installed = 3,
}

/// <summary>The DirectML library this process uses (or would load): its source, file, version and whether ONNX Runtime can work with it.</summary>
public sealed record DirectMlLibrary
{
    public DirectMlSource Source { get; init; }
    public string? Path { get; init; }
    /// <summary>The DirectML version ("1.15.6"); null for a missing file and for the old in-box builds that carry the Windows version (10.0.x).</summary>
    public string? Version { get; init; }
    /// <summary>The file version as written in the DLL ("1.15.6+260914-…", "10.0.19041.1").</summary>
    public string? FileVersion { get; init; }
    /// <summary>Recent enough for ONNX Runtime's DirectML execution provider (<see cref="DirectMlRuntime.MinimumVersion"/>).</summary>
    public bool Sufficient { get; init; }
    /// <summary>Already loaded into this process (a newer one can then only take effect after a restart).</summary>
    public bool Loaded { get; init; }
    /// <summary>The minimum version ("1.14.0").</summary>
    public string Minimum { get; init; } = DirectMlRuntime.MinimumVersion.ToString(3);
}

/// <summary>What a platform offers for GPU embeddings (the input of <see cref="EmbeddingGpuSupport.Evaluate"/>; facts, no detection).</summary>
/// <param name="Windows">The operating system is Windows.</param>
/// <param name="MacOs">The operating system is macOS.</param>
/// <param name="Architecture">The process architecture.</param>
/// <param name="DirectMlProvider">The loaded ONNX Runtime contains the DirectML execution provider (a Windows build, unless made with -p:ContextIndexDirectML=false).</param>
/// <param name="CoreMlProvider">The loaded ONNX Runtime contains the CoreML execution provider (the osx-arm64 runtime of Microsoft.ML.OnnxRuntime).</param>
/// <param name="DirectMl">The DirectML library that would be used (Windows).</param>
public sealed record EmbeddingPlatform(bool Windows, bool MacOs, Architecture Architecture, bool DirectMlProvider, bool CoreMlProvider, DirectMlLibrary? DirectMl)
{
    public bool Linux { get; init; }
}

/// <summary>Which execution provider can embed on a GPU on a platform, and why none can (pure; unit-tested).</summary>
public static class EmbeddingGpuSupport
{
    /// <summary>
    /// Windows: DirectML when the build contains it and the DirectML library is recent enough (Windows 11 brings one; Windows 10 needs the
    /// redistributable). macOS on Apple Silicon: CoreML. Linux x64 and ARM64: native WebGPU over Vulkan. Intel Macs: the CPU.
    /// </summary>
    /// <returns>The reason no GPU can be used (null: one can), and the backend the platform uses or would use.</returns>
    public static (string? Unsupported, EmbeddingGpuBackend? Backend) Evaluate(EmbeddingPlatform platform)
    {
        if (platform.Windows)
        {
            if (!platform.DirectMlProvider) return (EmbeddingHardwareReasons.NoDirectMl, null);
            return (platform.DirectMl is { Sufficient: true } ? null : EmbeddingHardwareReasons.DirectMlOutdated, EmbeddingGpuBackend.DirectML);
        }
        if (platform.MacOs && platform.Architecture == Architecture.Arm64)
            return (platform.CoreMlProvider ? null : EmbeddingHardwareReasons.NoCoreMl, EmbeddingGpuBackend.CoreML);
        if (platform.Linux && platform.Architecture is Architecture.X64 or Architecture.Arm64)
            return (null, EmbeddingGpuBackend.WebGPU);
        return (EmbeddingHardwareReasons.UnsupportedOs, null);
    }

    /// <summary>The execution providers of the loaded ONNX Runtime (empty when it cannot be loaded).</summary>
    public static IReadOnlyList<string> AvailableProviders { get; } = ReadProviders();

    public static bool DirectMlProvider => AvailableProviders.Contains("DmlExecutionProvider", StringComparer.Ordinal);

    public static bool CoreMlProvider => AvailableProviders.Contains("CoreMLExecutionProvider", StringComparer.Ordinal);

    /// <summary>This process's platform (the DirectML library is looked up on Windows builds with DirectML only).</summary>
    public static EmbeddingPlatform Current(string? installedDirectMl) => new(
        OperatingSystem.IsWindows(), OperatingSystem.IsMacOS(), RuntimeInformation.ProcessArchitecture, DirectMlProvider, CoreMlProvider,
        OperatingSystem.IsWindows() && DirectMlProvider ? DirectMlRuntime.Current(installedDirectMl) : null) { Linux = OperatingSystem.IsLinux() };

    private static IReadOnlyList<string> ReadProviders()
    {
        try
        {
            return OnnxTelemetry.DisableEvents().GetAvailableProviders();
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException or TypeInitializationException)
        {
            return [];
        }
    }
}

/// <summary>
/// The DirectML library of ONNX Runtime's DirectML build (Windows). ContextIndex does not ship DirectML.dll: ONNX Runtime loads it by name
/// when the first DirectML session is created (a delay-loaded import), so the one Windows provides in System32 is used, unless a module of
/// that name is already loaded into the process, which the loader then uses wherever it lies. That is how the DirectML redistributable
/// installed into the data directory takes effect: it is loaded by its full path before any DirectML session exists.
/// </summary>
/// <remarks>
/// The minimum version was measured with ONNX Runtime 1.24.4 (the last DirectML release of ONNX Runtime, built against DirectML 1.15.4) on
/// the catalog models (multilingual-e5-small int8 and fp16, embeddinggemma-300m): the redistributables 1.9.0, 1.10.0, 1.12.1 and 1.13.1
/// create the session but fail the first inference (LayerNormalization: E_INVALIDARG); 1.14.0, 1.14.1, 1.15.0 and Windows 11's in-box
/// 1.15.6 work. Windows 10 ships DirectML 1.0–1.1 (versioned like Windows, 10.0.x), Windows 11 21H2 1.4.
/// </remarks>
public static class DirectMlRuntime
{
    public const string FileName = "DirectML.dll";
    /// <summary>The oldest DirectML ONNX Runtime 1.24.4 works with (measured, see the remarks of <see cref="DirectMlRuntime"/>).</summary>
    public static readonly Version MinimumVersion = new(1, 14, 0);
    /// <summary>The redistributable ContextIndex offers to install: the version ONNX Runtime 1.24.4 is built against.</summary>
    public const string PackageId = "Microsoft.AI.DirectML";
    public const string PackageVersion = "1.15.4";
    /// <summary>The SHA-512 of microsoft.ai.directml.1.15.4.nupkg (Base64) as the nuget.org catalog lists it; checked in addition to the catalog for nuget.org.</summary>
    public const string PackageSha512 = "/edn9WkEq8kP1T9l2HKckYq39uPF4ezdR5kI/AK0U1zysIYPerKsubcx1suAm3LD1dTQKFP7j16gIqR7xE7yhQ==";
    /// <summary>The licence of the redistributable on nuget.org (the package's LICENSE.txt is shown before installing).</summary>
    public const string LicenseUrl = "https://www.nuget.org/packages/Microsoft.AI.DirectML/1.15.4/License";

    private static readonly Lock LoadLock = new();
    private static string? loadedInstalled;
    private static string? installedPath;

    /// <summary>The DirectML.dll of the redistributable installed into this process's data directory, when there is one (process-wide).</summary>
    public static string? InstalledPath
    {
        get => Volatile.Read(ref installedPath);
        set => Volatile.Write(ref installedPath, value);
    }

    /// <summary>
    /// DirectML's version from the DLL's file version: the redistributables and recent in-box builds carry 1.x.y; the old in-box builds of
    /// Windows 10 carry the Windows version (10.0.x) and are older than every redistributable (null).
    /// </summary>
    public static Version? VersionOf(int major, int minor, int build) => major == 1 && minor >= 0 && build >= 0 ? new Version(1, minor, build) : null;

    public static bool IsSufficient(Version? version) => version is not null && version >= MinimumVersion;

    /// <summary>The package folder of the DLL for an architecture (<c>bin/&lt;folder&gt;/DirectML.dll</c>); null where there is none.</summary>
    public static string? PackageFolder(Architecture architecture) => architecture switch
    {
        Architecture.X64 => "x64-win",
        Architecture.Arm64 => "arm64-win",
        Architecture.X86 => "x86-win",
        _ => null,
    };

    /// <summary>The file at <paramref name="path"/> described as a DirectML library of <paramref name="source"/>.</summary>
    public static DirectMlLibrary Describe(DirectMlSource source, string? path, bool loaded = false)
    {
        if (path is null || !File.Exists(path)) return new DirectMlLibrary { Source = DirectMlSource.Missing };
        var info = FileVersionInfo.GetVersionInfo(path);
        var version = VersionOf(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
        return new DirectMlLibrary
        {
            Source = source, Path = path, Version = version?.ToString(3), FileVersion = info.FileVersion ?? $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}",
            Sufficient = IsSufficient(version), Loaded = loaded,
        };
    }

    /// <summary>
    /// The DirectML library this process uses: the one already loaded; else, in the order ONNX Runtime would find it, the installed
    /// redistributable (<paramref name="installedPath"/>, loaded before DirectML is used), a DirectML.dll in the application's folder and
    /// the one of Windows (System32).
    /// </summary>
    public static DirectMlLibrary Current(string? installedPath)
    {
        if (!OperatingSystem.IsWindows()) return new DirectMlLibrary { Source = DirectMlSource.Missing };
        if (LoadedPath() is { } loaded) return Describe(SourceOf(loaded, installedPath), loaded, loaded: true);
        if (installedPath is not null && File.Exists(installedPath)) return Describe(DirectMlSource.Installed, installedPath);
        var local = Path.Combine(AppContext.BaseDirectory, FileName);
        if (File.Exists(local)) return Describe(DirectMlSource.Application, local);
        return Describe(DirectMlSource.System, Path.Combine(Environment.SystemDirectory, FileName));
    }

    private static DirectMlSource SourceOf(string loaded, string? installedPath)
    {
        if (installedPath is not null && string.Equals(Path.GetFullPath(loaded), Path.GetFullPath(installedPath), StringComparison.OrdinalIgnoreCase)) return DirectMlSource.Installed;
        if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(loaded)), Path.GetFullPath(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase)) return DirectMlSource.System;
        if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(loaded))?.TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase)) return DirectMlSource.Application;
        return DirectMlSource.Installed;
    }

    /// <summary>The full path of the DirectML.dll loaded into this process, else null.</summary>
    public static string? LoadedPath()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var process = Process.GetCurrentProcess();
            foreach (ProcessModule module in process.Modules)
            {
                using (module)
                {
                    if (string.Equals(module.ModuleName, FileName, StringComparison.OrdinalIgnoreCase)) return module.FileName;
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
        }
        return null;
    }

    /// <summary>
    /// Loads the installed redistributable by its full path, so that ONNX Runtime uses it instead of the one of Windows. Does nothing when it
    /// is loaded already; fails (with the reason) when another DirectML is loaded (it was used before the redistributable was installed: a
    /// restart is needed) or the file cannot be loaded.
    /// </summary>
    public static bool TryLoadInstalled(string path, out string? error)
    {
        error = null;
        if (!OperatingSystem.IsWindows()) { error = "DirectML exists only on Windows"; return false; }
        lock (LoadLock)
        {
            var full = Path.GetFullPath(path);
            if (loadedInstalled is not null && string.Equals(loadedInstalled, full, StringComparison.OrdinalIgnoreCase)) return true;
            if (LoadedPath() is { } other)
            {
                if (string.Equals(Path.GetFullPath(other), full, StringComparison.OrdinalIgnoreCase)) { loadedInstalled = full; return true; }
                error = $"another DirectML is loaded already ({other}); restart ContextIndex";
                return false;
            }
            if (!NativeLibrary.TryLoad(full, out _))
            {
                error = $"{full} could not be loaded";
                return false;
            }
            loadedInstalled = full;
            return true;
        }
    }
}
