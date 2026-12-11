// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;
using ContextIndex.Plugins.Licensing;

namespace ContextIndex.Samples.LicensedAnalyzer;

/// <summary>
/// A sample of a licensed (closed-source) plugin. License enforcement lives inside the plugin: the publisher's public key is
/// compiled in, the license file the administrator uploads is verified against it, against this ContextIndex installation and
/// against a clock that cannot be turned back. Without a usable license the analyzer refuses new work
/// (<see cref="PluginWorkRefusedException"/>); results already in the index are kept.
/// <para>
/// This repository builds the sample WITHOUT a publisher key (every license is then invalid). Publishers put their own public key
/// here; the tests compile the sample with a key generated at runtime.
/// Real plugins should additionally obfuscate their release build and must not rely on this check alone (docs/LICENSING.md).
/// </para>
/// </summary>
public sealed class LicensedGherkinPlugin : IContextIndexPlugin
{
    /// <summary>The publisher's public key (Base64 SubjectPublicKeyInfo from publisher.public.txt). Public - never put a private key here.</summary>
    internal const string PublisherPublicKey = "";

    /// <summary>Plugin-specific secret for the clock high-water mark (not a key that unlocks anything; obfuscate it in real plugins).</summary>
    private static readonly byte[] ClockSecret = "sample-licensed-gherkin/clock/9f2c41d7e8a3"u8.ToArray();

    public string Id => "sample-licensed-gherkin";
    public string DisplayName => "Gherkin features (licensed sample plugin)";
    public string Version => "1.0.0";

    public void Register(IPluginRegistration registration)
    {
        // The guard only keeps the host reference; it checks the license lazily, on the first analysis (host services are not
        // available during Register at startup).
        var guard = new LicenseGuard(registration.Host, new LicenseGuardOptions
        {
            PluginId = Id,
            PublisherPublicKeys = [PublisherPublicKey],
            ClockSecret = ClockSecret,
        });
        registration.AddContentAnalyzer(new GherkinAnalyzer(guard));
    }
}

/// <summary>Features and scenarios of Gherkin <c>.feature</c> files - deliberately small, the point of the sample is the license check.</summary>
public sealed class GherkinAnalyzer(LicenseGuard guard) : IContentAnalyzer
{
    // Plain (not source-generated) expressions keep the sample compilable without generators (the tests compile it with Roslyn).
    private static readonly Regex Feature = new(@"^\s*Feature:\s*(.+?)\s*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex Scenario = new(@"^\s*Scenario(?: Outline)?:\s*(.+?)\s*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public string Id => "gherkin";
    public string DisplayName => "Gherkin features";
    public string Version => "1.0.0";
    public int Priority => 100;

    public bool CanAnalyze(SourceFileDescriptor file) => file.Extension.Equals(".feature", StringComparison.OrdinalIgnoreCase);

    public async Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
    {
        // Throws PluginWorkRefusedException when the license is missing, invalid, expired (after the grace period), bound to another
        // installation or when clock tampering is suspected.
        await guard.EnsureLicensedAsync(cancellationToken: cancellationToken);
        var analysis = new DocumentAnalysis { Title = Path.GetFileName(file.RelativePath) };
        var lines = TextUtilities.SplitLines(file.Content);
        string? featureKey = null;
        for (var i = 0; i < lines.Length; i++)
        {
            if (Feature.Match(lines[i]) is { Success: true } feature)
            {
                featureKey = "feature:" + EntityKey.Normalize(feature.Groups[1].Value);
                analysis.Entities.Add(new ExtractedEntity
                {
                    Key = featureKey, Kind = "feature", Name = feature.Groups[1].Value, StartLine = i + 1, EndLine = i + 1, Certainty = context.FactCertainty,
                });
            }
            else if (Scenario.Match(lines[i]) is { Success: true } scenario)
            {
                analysis.Entities.Add(new ExtractedEntity
                {
                    Key = "scenario:" + EntityKey.Normalize((featureKey ?? "") + "/" + scenario.Groups[1].Value), Kind = "scenario", Name = scenario.Groups[1].Value,
                    StartLine = i + 1, EndLine = i + 1, Certainty = context.FactCertainty, ContainerKey = featureKey,
                });
            }
        }
        analysis.Chunks = ChunkBuilder.ByParagraphs(lines, null, context.ChunkTargetCharacters, context.ChunkMaxCharacters);
        return analysis;
    }
}
