// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ContextIndex.Core.Indexing;

/// <summary>A host reason recognized in its English text: its stable code and the values the text holds.</summary>
public sealed record EmbeddingPoolReason(string Code, IReadOnlyList<string> Arguments);

/// <summary>
/// The reasons the host gives for not using a device in an embedding device pool (a device's unusable reason, why it was left out or failed
/// in a run), with their stable codes. The English text is what schedulers, logs, the run history, the API and the CLI see; the web UI reads
/// the code and the values out of it and shows its own translation. Texts of plugins and of runtimes or drivers have no code.
/// </summary>
public static class EmbeddingPoolReasons
{
    public const string NpuOptionOff = "npu-option-off";
    public const string NpuModelNotPrepared = "npu-model-not-prepared";
    public const string NpuNotPrepared = "npu-not-prepared";
    public const string ModelNotInCatalog = "model-not-in-catalog";
    public const string NpuUnavailable = "npu-unavailable";
    public const string NpuShapesTooShort = "npu-shapes-too-short";
    public const string NpuChanged = "npu-changed";
    public const string NpuNoSupport = "npu-no-support";
    public const string NpuNotEnabled = "npu-not-enabled";
    public const string NpuOther = "npu-other";
    public const string NpuLoadFailed = "npu-load-failed";
    public const string NpuNotLoaded = "npu-not-loaded";
    public const string GpuMemory = "gpu-memory";
    public const string GpuNotLoaded = "gpu-not-loaded";
    public const string CoreMlNeedsMacOs = "coreml-needs-macos";
    public const string CoreMlMissing = "coreml-missing";
    public const string DirectMlNeedsWindows = "directml-needs-windows";
    public const string DirectMlMissing = "directml-missing";
    public const string NoPackSession = "no-pack-session";
    public const string NotFound = "not-found";
    public const string NotAvailable = "not-available";
    public const string CannotRunModel = "cannot-run-model";
    public const string LeftOut = "left-out";
    public const string PoolFull = "pool-full";
    public const string LoadFailed = "load-failed";
    public const string ProbeFailed = "probe-failed";
    public const string NotCompared = "not-compared";
    public const string VectorsDiffer = "vectors-differ";
    public const string VectorsDifferCosine = "vectors-differ-cosine";
    public const string DeviceFailed = "device-failed";
    public const string PausedSwitchingSpace = "paused-switching-space";
    public const string PausedDrifted = "paused-drifted";
    public const string PausedOtherVectors = "paused-other-vectors";

    /// <summary>Values inside a paused reason: what changed on the device, and a cosine that was not measured.</summary>
    public const string ChangeMachine = "change-machine";
    public const string ChangeOs = "change-os";
    public const string ChangeDriver = "change-driver";
    public const string ChangeRuntime = "change-runtime";
    public const string ChangeProbe = "change-probe";
    public const string ChangeVectors = "change-vectors";
    public const string NotMeasured = "not-measured";

    private static readonly FrozenDictionary<string, string> Templates = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [NpuOptionOff] = "the NPU option is off for this model (Resource limits: Use the NPU)",
        [NpuModelNotPrepared] = "the model is not prepared for this NPU",
        [NpuNotPrepared] = "the model has not been prepared for the NPU",
        [ModelNotInCatalog] = "the model is not in the catalog",
        [NpuUnavailable] = "the NPU it was prepared for is not available in this process",
        [NpuShapesTooShort] = "the profile embeds up to {0} tokens; the NPU shapes were compiled for {1}",
        [NpuChanged] = "the model file, the NPU or its execution provider changed since the preparation",
        [NpuNoSupport] = "this host has no NPU support",
        [NpuNotEnabled] = "the NPU is not enabled for this model",
        [NpuOther] = "the model was prepared for another NPU ({0})",
        [NpuLoadFailed] = "loading the model on the NPU failed: {0}",
        [NpuNotLoaded] = "the model could not be loaded on the NPU",
        [GpuMemory] = "the model needs more memory than the GPU has",
        [GpuNotLoaded] = "the model could not be loaded on the GPU",
        [CoreMlNeedsMacOs] = "CoreML is only available on macOS",
        [CoreMlMissing] = "this build's ONNX Runtime has no CoreML execution provider",
        [DirectMlNeedsWindows] = "DirectML is only available on Windows",
        [DirectMlMissing] = "this build does not include DirectML (it was built with -p:ContextIndexDirectML=false)",
        [NoPackSession] = "no acceleration pack configured a session for this GPU",
        [NotFound] = "not found on this computer",
        [NotAvailable] = "the device is not available",
        [CannotRunModel] = "the device cannot run the model",
        [LeftOut] = "left out by the scheduler",
        [PoolFull] = "a device pool has at most {0} devices",
        [LoadFailed] = "loading the model failed: {0}",
        [ProbeFailed] = "the probe texts could not be embedded on the device",
        [NotCompared] = "its vectors could not be compared with the vector space's device ({0})",
        [VectorsDiffer] = "its vectors differ from the vector space's",
        [VectorsDifferCosine] = "its vectors differ from the vector space's (minimum cosine {0} < {1})",
        [DeviceFailed] = "{0} failed: {1}",
        [PausedSwitchingSpace] = "Embedding paused: the vector space of '{0}' is being switched to {1}; the chunks are embedded again there.",
        [PausedDrifted] = "Embedding paused: {0} now produces other vectors than this vector space holds ({1}; minimum cosine {2}). " +
                          "Re-embed on this device or choose another fallback policy on the Hardware tab.",
        [PausedOtherVectors] = "Embedding paused: {0} would produce other vectors than {1}, which made this vector space (minimum cosine {2}); " +
                               "embedding resumes when that device is back.",
        [ChangeMachine] = "the data folder runs on another machine",
        [ChangeOs] = "the operating system was updated",
        [ChangeDriver] = "the GPU driver changed",
        [ChangeRuntime] = "ONNX Runtime was updated",
        [ChangeProbe] = "the probe texts changed",
        [ChangeVectors] = "the device's vectors changed",
        [NotMeasured] = "not measured",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, string> Fixed = Templates.Where(t => !t.Value.Contains('{'))
        .ToFrozenDictionary(t => t.Value, t => t.Key, StringComparer.Ordinal);

    /// <summary>The texts with values, as patterns (the device failure needs the device's name and is matched apart).</summary>
    private static readonly (string Code, Regex Whole, Regex Clipped)[] Patterns = Templates.Where(t => t.Value.Contains('{') && t.Key != DeviceFailed)
        .Select(t => (t.Key, Pattern(t.Value, clipped: false), Pattern(t.Value, clipped: true))).ToArray();

    /// <summary>Every code.</summary>
    public static IEnumerable<string> Codes => Templates.Keys;

    /// <summary>The English text of a code.</summary>
    public static string Describe(string code, params object?[] arguments) =>
        Templates.TryGetValue(code, out var template) ? string.Format(CultureInfo.InvariantCulture, template, arguments) : code;

    /// <summary>The code of a reason's text (null: none, or a text without a code).</summary>
    /// <param name="reason">The English text, also one the run history cut short.</param>
    /// <param name="deviceName">The device the reason is about: a failure while it worked starts with its name.</param>
    public static string? CodeOf(string? reason, string? deviceName = null) => Parse(reason, deviceName)?.Code;

    /// <summary>The code and values of a reason's text; see <see cref="CodeOf"/>.</summary>
    public static EmbeddingPoolReason? Parse(string? reason, string? deviceName = null)
    {
        if (string.IsNullOrEmpty(reason)) return null;
        if (Fixed.TryGetValue(reason, out var code)) return new EmbeddingPoolReason(code, []);
        // The run history keeps one line of at most 300 characters: a long text loses its end.
        var clipped = reason.EndsWith('…');
        foreach (var (candidate, whole, cut) in Patterns)
        {
            var match = whole.Match(reason);
            if (!match.Success && clipped) match = cut.Match(reason);
            if (match.Success) return new EmbeddingPoolReason(candidate, [.. match.Groups.Values.Skip(1).Select(g => g.Value)]);
        }
        const string failed = " failed: ";
        if (deviceName is { Length: > 0 } && reason.StartsWith(deviceName, StringComparison.Ordinal)
            && reason.IndexOf(failed, deviceName.Length, StringComparison.Ordinal) is var at and >= 0)
            return new EmbeddingPoolReason(DeviceFailed, [reason[..at], reason[(at + failed.Length)..]]);
        return null;
    }

    /// <summary>A template as a pattern; <paramref name="clipped"/>: the text after the last value may be cut off.</summary>
    private static Regex Pattern(string template, bool clipped)
    {
        var parts = Regex.Split(template, @"\{\d\}");
        var pattern = new StringBuilder("^").Append(Regex.Escape(parts[0]));
        for (var i = 1; i < parts.Length; i++)
        {
            var last = i == parts.Length - 1;
            pattern.Append(last && parts[i].Length == 0 ? "(.*)" : "(.*?)");
            pattern.Append(Regex.Escape(last && clipped && parts[i].Length > 0 ? parts[i][..1] : parts[i]));
        }
        if (!clipped) pattern.Append('$');
        return new Regex(pattern.ToString(), RegexOptions.CultureInvariant | RegexOptions.Singleline, TimeSpan.FromSeconds(1));
    }
}
