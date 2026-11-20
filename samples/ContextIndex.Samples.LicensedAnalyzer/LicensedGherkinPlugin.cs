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
/// here - generated with <c>contextindex-plugin-dev keygen</c>; the tests compile the sample with a key generated at runtime.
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
public sealed partial class GherkinAnalyzer(LicenseGuard guard) : IContentAnalyzer
{
    [GeneratedRegex(@"^\s*Feature:\s*(.+?)\s*$")] private static partial Regex FeatureRegex();
    [GeneratedRegex(@"^\s*Scenario(?: Outline)?:\s*(.+?)\s*$")] private static partial Regex ScenarioRegex();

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
            if (FeatureRegex().Match(lines[i]) is { Success: true } feature)
            {
                featureKey = "feature:" + EntityKey.Normalize(feature.Groups[1].Value);
                analysis.Entities.Add(new ExtractedEntity
                {
                    Key = featureKey, Kind = "feature", Name = feature.Groups[1].Value, StartLine = i + 1, EndLine = i + 1, Certainty = context.FactCertainty,
                });
            }
            else if (ScenarioRegex().Match(lines[i]) is { Success: true } scenario)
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
