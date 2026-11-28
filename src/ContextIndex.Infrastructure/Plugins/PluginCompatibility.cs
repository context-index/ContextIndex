using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>Why a plugin (a package, a catalog entry, an installed plugin) can or cannot be used with this ContextIndex.</summary>
public static class PluginCompatibilityCodes
{
    public const string Compatible = "compatible";
    /// <summary>A first-party plugin built for another ContextIndex version (version lockstep).</summary>
    public const string HostVersionMismatch = "host-version-mismatch";
    /// <summary>A first-party package that does not state the ContextIndex version it was built for.</summary>
    public const string HostVersionMissing = "host-version-missing";
    /// <summary>A third-party plugin that needs another plugin API (major version or a newer revision).</summary>
    public const string PluginApi = "plugin-api";
    /// <summary>The operating system, the architecture or the hardware of this computer does not fit.</summary>
    public const string Platform = "platform";

    public static IReadOnlyList<string> All { get; } = [Compatible, HostVersionMismatch, HostVersionMissing, PluginApi, Platform];
}

/// <summary>
/// The compatibility verdict the store, the catalog, the installer and the plugin list show, the same over the UI, the HTTP API and the CLI.
/// </summary>
/// <param name="Compatible">The plugin can be downloaded, installed, licensed and run here.</param>
/// <param name="Code">A <see cref="PluginCompatibilityCodes"/> value.</param>
/// <param name="Message">What is wrong and what to do (null when compatible): "This plugin is not compatible: your ContextIndex version is X, the
/// plugin requires version Y. ..." with the next step (update ContextIndex, or download the matching version when one exists).</param>
/// <param name="HostVersion">The exact version of this ContextIndex (without build metadata).</param>
/// <param name="RequiredVersion">The ContextIndex version the plugin requires (first-party: the version its package was built for), or the plugin API it needs.</param>
/// <param name="FirstParty">A first-party plugin (signed with the official key or a configured first-party key): released with every ContextIndex
/// version under that same version.</param>
/// <param name="MatchingVersion">The version of the plugin that matches this ContextIndex and can be downloaded, null when none is offered.</param>
public sealed record PluginCompatibilityInfo(bool Compatible, string Code, string? Message, string HostVersion, string? RequiredVersion, bool FirstParty,
    string? MatchingVersion = null);

/// <summary>
/// The compatibility rules. <b>First-party plugins</b> (identified by the publisher key that signed them: the official key of an official build or a
/// key listed in <c>ContextIndex:Plugins:Signing:FirstPartyKeyFingerprints</c>) are released with every ContextIndex version under exactly that
/// version (manifest <c>hostVersion</c>, plugin API 1.6): only a package built for this exact version is accepted. <b>Third-party plugins</b> keep
/// the plugin API rule (<see cref="PluginManifestReader.CheckCompatibility(PluginManifest, SemanticVersion, bool, int)"/>) and their declared
/// platform requirements.
/// </summary>
public sealed class PluginCompatibility(PluginOptions options)
{
    /// <summary>The exact version of this ContextIndex as packages and catalogs name it (the product version without build metadata).</summary>
    public static string CurrentHostVersion => ProductInfo.Current.Semantic.Core;

    /// <summary>The fingerprints of the first-party publisher keys (normalized, lower-case hex).</summary>
    public IReadOnlySet<string> FirstPartyFingerprints
    {
        get
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (PluginTrustStore.OfficialKey is { } official) set.Add(official.Fingerprint);
            foreach (var configured in options.Signing.FirstPartyKeyFingerprints)
                if (PublisherKeys.NormalizeFingerprint(configured) is { } fingerprint) set.Add(fingerprint);
            return set;
        }
    }

    /// <summary>Whether a package signed with the key <paramref name="fingerprint"/> is a first-party plugin.</summary>
    public bool IsFirstParty(string? fingerprint) => fingerprint is not null && FirstPartyFingerprints.Contains(fingerprint);

    /// <summary>Whether a verified (or at least validly signed) package is a first-party plugin; invalid signatures never are.</summary>
    public bool IsFirstParty(PluginPackageVerificationInfo? verification) =>
        verification is { State: PluginPackageVerificationInfo.Trusted or PluginPackageVerificationInfo.Untrusted } && IsFirstParty(verification.Fingerprint);

    /// <summary>
    /// The version lockstep of a first-party plugin built for <paramref name="builtFor"/>: compatible only for exactly this ContextIndex version.
    /// <paramref name="matchingVersion"/> is the plugin version for this ContextIndex the store offers (null: none), which decides the advice.
    /// </summary>
    public static PluginCompatibilityInfo FirstParty(string? builtFor, string? matchingVersion = null, string? hostVersion = null)
    {
        var host = hostVersion ?? CurrentHostVersion;
        var hostSemantic = SemanticVersion.Parse(host);
        if (PluginManifestReader.MatchesHostVersion(builtFor, hostSemantic))
            return new PluginCompatibilityInfo(true, PluginCompatibilityCodes.Compatible, null, host, Clean(builtFor), true, matchingVersion);
        if (!SemanticVersion.TryParse(builtFor, out var built))
            return new PluginCompatibilityInfo(false, PluginCompatibilityCodes.HostVersionMissing, ServiceMessages.Format(ServiceMessages.PluginIncompatibleVersionMissing, host),
                host, null, true, matchingVersion);
        var required = built.Core;
        var newer = built > hostSemantic;
        var template = (newer, matchingVersion is not null) switch
        {
            (true, true) => ServiceMessages.PluginIncompatibleUpdateHostOrDownload,
            (true, false) => ServiceMessages.PluginIncompatibleUpdateHost,
            (false, true) => ServiceMessages.PluginIncompatibleDownload,
            (false, false) => ServiceMessages.PluginIncompatibleNotYet,
        };
        return new PluginCompatibilityInfo(false, PluginCompatibilityCodes.HostVersionMismatch, ServiceMessages.Format(template, host, required), host, required, true,
            matchingVersion);
    }

    /// <summary>The plugin API rule of third-party plugins: the API major version must be this host's, the revision at most this host's.</summary>
    /// <param name="pluginApi">"1.5" (catalog) or null (not stated: compatible).</param>
    public static PluginCompatibilityInfo? PluginApi(string? pluginApi, string? hostVersion = null)
    {
        if (pluginApi is null) return null;
        var compatible = Version.TryParse(pluginApi, out var api) && api.Major == PluginSdk.ApiVersion && api.Minor <= PluginSdk.ApiMinorVersion;
        if (compatible) return null;
        var host = hostVersion ?? CurrentHostVersion;
        return new PluginCompatibilityInfo(false, PluginCompatibilityCodes.PluginApi,
            ServiceMessages.Format(ServiceMessages.PluginIncompatiblePluginApi, host, PluginSdk.ApiVersionText, Clip(pluginApi)), host, Clip(pluginApi), false);
    }

    /// <summary>The verdict of a manifest's API rule (third-party packages): the reason of <see cref="PluginManifestReader.CheckCompatibility(PluginManifest, SemanticVersion, bool, int)"/>.</summary>
    public static PluginCompatibilityInfo? PluginApi(PluginManifest manifest) =>
        PluginApi($"{manifest.PluginApiVersion}.{manifest.PluginApiMinorVersion}");

    /// <summary>The platform requirements (operating system, architecture, hardware) against this computer.</summary>
    public static PluginCompatibilityInfo? Platform(PluginPlatformVerdict verdict, bool firstParty, string? hostVersion = null) =>
        verdict.Compatible
            ? null
            : new PluginCompatibilityInfo(false, PluginCompatibilityCodes.Platform, ServiceMessages.Format(ServiceMessages.PluginIncompatiblePlatform, string.Join(" ", verdict.Reasons)),
                hostVersion ?? CurrentHostVersion, null, firstParty);

    /// <summary>
    /// The verdict of a store or catalog entry: first-party entries by the version lockstep (<paramref name="version"/> is the package's host
    /// version, which is the plugin version), third-party entries by the plugin API, then the platform for both.
    /// </summary>
    public static PluginCompatibilityInfo Evaluate(bool firstParty, string? version, string? pluginApi, PluginPlatformVerdict platform, string? matchingVersion = null)
    {
        var host = CurrentHostVersion;
        var verdict = firstParty ? FirstParty(version, matchingVersion, host) : PluginApi(pluginApi, host);
        if (verdict is { Compatible: false }) return verdict;
        return Platform(platform, firstParty, host) ?? new PluginCompatibilityInfo(true, PluginCompatibilityCodes.Compatible, null, host,
            firstParty ? Clean(version) : null, firstParty, matchingVersion);
    }

    private static string? Clean(string? version) => SemanticVersion.TryParse(version, out var parsed) ? parsed.Core : null;

    private static string Clip(string value) => value.Length > 32 ? value[..32] : value;
}
