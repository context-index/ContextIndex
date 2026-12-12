// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ContextIndex.Core.Versioning;

namespace ContextIndex.Core.Plugins;

/// <summary>
/// <c>contextindex-plugin.json</c>: the versioned description of a plugin package (docs/PLUGINS.md). The host validates it before any
/// plugin code runs and refuses packages that are incompatible with it. The manifest is part of the package files covered by the
/// administrator's approval (SHA-256), so changing it requires a new approval. It describes; it does not grant trust - an approval
/// is a decision about exact files, not a statement about the publisher.
/// </summary>
public sealed record PluginManifest
{
    /// <summary>Format version; this SDK reads <see cref="PluginSdk.ManifestSchemaVersion"/>.</summary>
    public int SchemaVersion { get; init; }
    /// <summary>Stable id: lower-case letters and digits separated by '.' or '-', e.g. <c>acme.proto-analyzer</c>. Must equal the plugin's <c>Id</c>.</summary>
    public string? Id { get; init; }
    public string? Name { get; init; }
    /// <summary>Plugin version (SemVer).</summary>
    public string? Version { get; init; }
    public string Builds { get; init; } = "official";
    public string? Description { get; init; }
    public PluginPublisher? Publisher { get; init; }
    /// <summary>SPDX license expression, e.g. <c>MIT</c> or <c>Apache-2.0 OR MIT</c>.</summary>
    public string? License { get; init; }
    /// <summary>Project or documentation URL (https).</summary>
    public string? Url { get; init; }
    /// <summary>Plugin API version the plugin was built for (<see cref="PluginSdk.ApiVersion"/> of its SDK).</summary>
    public int PluginApiVersion { get; init; }
    /// <summary>
    /// The additive revision of the plugin API the plugin needs (<see cref="PluginSdk.ApiMinorVersion"/>; 0 when omitted). Capabilities added
    /// in a revision require it (<see cref="PluginCapabilities.MinorVersionOf"/>).
    /// </summary>
    public int PluginApiMinorVersion { get; init; }
    /// <summary>Version of the SDK package it was built with (informational).</summary>
    public string? SdkVersion { get; init; }
    public PluginHostRange? Host { get; init; }
    /// <summary>
    /// The exact ContextIndex version the package was built for (SemVer without build metadata, e.g. <c>2.0.0</c> or <c>0.9.0-beta.1</c>; plugin API
    /// 1.6). First-party plugins are released with every ContextIndex version under that same version and set it; a host refuses a first-party
    /// package built for another version (<see cref="PluginManifestReader.MatchesHostVersion"/>). Third-party plugins may omit it: for them the
    /// plugin API version and <see cref="Host"/> decide.
    /// </summary>
    public string? HostVersion { get; init; }
    /// <summary>What the plugin registers (<see cref="PluginCapabilities"/>); registering anything else fails activation.</summary>
    public IReadOnlyList<string> Capabilities { get; init; } = [];
    /// <summary>Other plugins this one needs (informational; reported when missing).</summary>
    public IReadOnlyList<PluginDependency> Dependencies { get; init; } = [];
    /// <summary>Optional publisher-declared hashes of package files; when present they must match the files exactly.</summary>
    public IReadOnlyList<PluginManifestFile> Files { get; init; } = [];
    public PluginActivation? Activation { get; init; }
    /// <summary>
    /// Where the plugin can run (operating systems, architectures, the hardware it needs); null: anywhere. The plugin store shows every plugin
    /// as compatible or not with this machine, with the reason (<see cref="PluginPlatformCompatibility"/>).
    /// </summary>
    public PluginRequirements? Requirements { get; init; }
    /// <summary>Whether the plugin is free or paid (informational; the host never evaluates entitlements from it); null: not stated.</summary>
    public PluginPricing? Pricing { get; init; }
    /// <summary>
    /// What the plugin asks an administrator to allow (plugin API 1.6): network hosts, named credentials and other sensitive capabilities. The
    /// administrator approves them at install and again when an update asks for more; null: the plugin asks for nothing (and gets no network
    /// access through the host). An approval and policy layer, not a sandbox (<see cref="PluginPermissionDeclarations"/>).
    /// </summary>
    public PluginPermissionDeclarations? Permissions { get; init; }
    /// <summary>
    /// The plugin's own usage meters (plugin API 1.6, <see cref="IPluginHost.Usage"/>): meter names (<c>licence.valid</c>) and patterns for class
    /// suffixes (<c>mode.*</c>), at most <see cref="PluginUsageMeters.MaxDeclared"/> entries (<see cref="PluginUsageMeters.Validate"/>). The host
    /// drops every name that is not declared here. Empty: the plugin records no meters.
    /// </summary>
    public IReadOnlyList<string> UsageMeters { get; init; } = [];
    /// <summary>
    /// Free-form metadata for future use (for example catalog or distribution information). The host ignores it; it must not carry
    /// secrets (no license keys or tokens - the host never evaluates entitlements).
    /// </summary>
    public JsonElement? Extensions { get; init; }
}

public sealed record PluginPublisher(string? Name, string? Url);

/// <param name="MinVersion">Oldest host version (SemVer, inclusive).</param>
/// <param name="MaxVersion">First host version that is NOT supported (exclusive), optional.</param>
public sealed record PluginHostRange(string? MinVersion, string? MaxVersion);

public sealed record PluginDependency(string? Id, string? MinVersion);

public sealed record PluginManifestFile(string? Path, string? Sha256);

public sealed record PluginActivation(bool RequiresRestart);

/// <summary>Capability names used in manifests (they match the contribution kinds the host reports).</summary>
public static partial class PluginCapabilities
{
    public const string ContentAnalyzer = "content-analyzer";
    public const string CorpusAnalyzer = "corpus-analyzer";
    public const string DiagramParser = "diagram-parser";
    public const string FragmentAnalyzer = "fragment-analyzer";
    public const string SourceConnector = "source-connector";
    public const string EmbeddingProvider = "embedding-provider";
    /// <summary>Strategies for where local chat models run (<see cref="IModelPlacementStrategy"/>; plugin API 1.1).</summary>
    public const string ModelPlacement = "model-placement";
    /// <summary>Strategies for where local embedding models run, including replicas on several GPUs (<see cref="IEmbeddingPlacementStrategy"/>; plugin API 1.2).</summary>
    public const string EmbeddingPlacement = "embedding-placement";
    /// <summary>Embedding work schedulers and progress observers of indexing runs (<see cref="IEmbeddingWorkScheduler"/>; plugin API 1.3).</summary>
    public const string IndexingEngine = "indexing-engine";
    /// <summary>
    /// Content analyzers that read binary files (<see cref="IBinaryContentAnalyzer"/>; plugin API 1.5). Declared together with
    /// <see cref="ContentAnalyzer"/>: the analyzer is registered with <c>AddContentAnalyzer</c>.
    /// </summary>
    public const string BinaryAnalyzer = "binary-analyzer";
    /// <summary>Text contributors of attachments such as text recognition (<see cref="IAttachmentTextContributor"/>; plugin API 1.5), with <see cref="ContentAnalyzer"/>.</summary>
    public const string AttachmentText = "attachment-text";

    public static IReadOnlyList<string> All { get; } =
        [ContentAnalyzer, CorpusAnalyzer, DiagramParser, FragmentAnalyzer, SourceConnector, EmbeddingProvider, ModelPlacement, EmbeddingPlacement, IndexingEngine,
         BinaryAnalyzer, AttachmentText];

    /// <summary>The plugin API revision (<see cref="PluginSdk.ApiMinorVersion"/>) that introduced a capability.</summary>
    public static int MinorVersionOf(string capability) => capability switch
    {
        ModelPlacement => 1,
        EmbeddingPlacement => 2,
        IndexingEngine => 3,
        BinaryAnalyzer or AttachmentText => PluginApiRevisions.Attachments,
        _ => 0,
    };

    /// <summary>Capabilities that become services at startup: activating or removing them needs a restart.</summary>
    public static bool RequiresRestart(string capability) => capability is SourceConnector or EmbeddingProvider;
}

/// <summary>Parses and validates manifests (no plugin code involved).</summary>
public static partial class PluginManifestReader
{
    public const int MaxBytes = 64 * 1024;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        MaxDepth = 16,
    };

    /// <summary>Parses a manifest; returns null and the reason for unreadable documents.</summary>
    public static PluginManifest? Parse(ReadOnlySpan<byte> json, out string? error)
    {
        error = null;
        if (json.Length > MaxBytes)
        {
            error = $"The manifest is larger than {MaxBytes / 1024} KB.";
            return null;
        }
        try
        {
            var manifest = JsonSerializer.Deserialize<PluginManifest>(json, Json);
            if (manifest is null) error = "The manifest is empty.";
            return manifest;
        }
        catch (JsonException ex)
        {
            error = "The manifest is not valid JSON for schema version " + PluginSdk.ManifestSchemaVersion + ": " + ex.Message;
            return null;
        }
    }

    /// <summary>Structural validation (independent of the host). Returns human-readable problems; empty when valid.</summary>
    public static IReadOnlyList<string> Validate(PluginManifest manifest)
    {
        var errors = new List<string>();
        if (manifest.Builds is not ("official" or "any")) errors.Add("builds must be official or any.");
        if (manifest.SchemaVersion != PluginSdk.ManifestSchemaVersion)
            errors.Add($"schemaVersion must be {PluginSdk.ManifestSchemaVersion} (found {manifest.SchemaVersion}).");
        if (manifest.Id is null || manifest.Id.Length > 100 || !IdPattern().IsMatch(manifest.Id))
            errors.Add("id must be 1-100 lower-case letters and digits separated by '.' or '-'.");
        if (string.IsNullOrWhiteSpace(manifest.Name) || manifest.Name.Length > 200) errors.Add("name is required (at most 200 characters).");
        if (!SemanticVersion.TryParse(manifest.Version, out _)) errors.Add("version must be a semantic version (e.g. 1.2.0).");
        if (manifest.Description is { Length: > 2000 }) errors.Add("description is limited to 2000 characters.");
        if (manifest.Publisher is null || string.IsNullOrWhiteSpace(manifest.Publisher.Name) || manifest.Publisher.Name.Length > 200)
            errors.Add("publisher.name is required (at most 200 characters).");
        if (manifest.Publisher?.Url is { } publisherUrl && !IsHttpsUrl(publisherUrl)) errors.Add("publisher.url must be an https URL.");
        if (manifest.Url is { } url && !IsHttpsUrl(url)) errors.Add("url must be an https URL.");
        if (manifest.License is null || !IsSpdxExpression(manifest.License)) errors.Add("license must be an SPDX license expression (e.g. MIT).");
        if (manifest.PluginApiVersion < 1) errors.Add("pluginApiVersion is required (the SDK's PluginSdk.ApiVersion).");
        if (manifest.SdkVersion is not null && !SemanticVersion.TryParse(manifest.SdkVersion, out _)) errors.Add("sdkVersion must be a semantic version.");
        if (manifest.HostVersion is { } builtFor && !SemanticVersion.TryParse(builtFor, out _))
            errors.Add("hostVersion must be a semantic version (the exact ContextIndex version the package was built for, e.g. 2.0.0).");
        if (manifest.Host?.MinVersion is null || !SemanticVersion.TryParse(manifest.Host.MinVersion, out var min))
            errors.Add("host.minVersion is required (the oldest ContextIndex version the plugin supports).");
        else if (manifest.Host.MaxVersion is { } maxText && (!SemanticVersion.TryParse(maxText, out var max) || max <= min))
            errors.Add("host.maxVersion must be a semantic version greater than host.minVersion (exclusive upper bound).");
        if (manifest.Capabilities.Count == 0) errors.Add("capabilities must list what the plugin registers.");
        foreach (var capability in manifest.Capabilities.Where(c => !PluginCapabilities.IsKnown(c)))
            errors.Add($"Unknown capability '{Clip(capability)}' (known: {string.Join(", ", PluginCapabilities.Known)}).");
        if (manifest.Capabilities.Any(PluginCapabilities.RequiresRestart) && manifest.Activation?.RequiresRestart != true)
            errors.Add("activation.requiresRestart must be true for source-connector and embedding-provider plugins.");
        if (manifest.PluginApiMinorVersion < 0) errors.Add("pluginApiMinorVersion must not be negative.");
        foreach (var capability in manifest.Capabilities.Where(c => PluginCapabilities.IsKnown(c) && PluginCapabilities.RevisionOf(c) > manifest.PluginApiMinorVersion))
            errors.Add($"The capability '{capability}' needs plugin API {manifest.PluginApiVersion}.{PluginCapabilities.RevisionOf(capability)}: set pluginApiMinorVersion to {PluginCapabilities.RevisionOf(capability)} or higher.");
        foreach (var dependency in manifest.Dependencies)
        {
            if (dependency.Id is null || !IdPattern().IsMatch(dependency.Id)) errors.Add("dependencies[].id must be a plugin id.");
            if (dependency.MinVersion is not null && !SemanticVersion.TryParse(dependency.MinVersion, out _)) errors.Add("dependencies[].minVersion must be a semantic version.");
        }
        foreach (var file in manifest.Files)
        {
            if (file.Path is null || file.Path.Contains("..", StringComparison.Ordinal) || file.Path.StartsWith('/') || file.Path.Contains('\\', StringComparison.Ordinal))
                errors.Add("files[].path must be a relative '/'-separated path inside the package.");
            if (file.Sha256 is null || !Sha256Pattern().IsMatch(file.Sha256)) errors.Add("files[].sha256 must be 64 lower-case hex characters.");
        }
        if (manifest.Files.Count > 1000) errors.Add("files lists more than 1000 entries.");
        errors.AddRange(PluginPlatformCompatibility.Validate(manifest.Requirements));
        if (manifest.Pricing is { } pricing && !PluginPricingModels.All.Contains(pricing.Model ?? "", StringComparer.Ordinal))
            errors.Add($"pricing.model must be one of {string.Join(", ", PluginPricingModels.All)}.");
        if (manifest.Pricing is { BasicLevel: true } leveled)
        {
            if (leveled.Model != PluginPricingModels.Paid) errors.Add("pricing.basicLevel needs pricing.model paid.");
            if (SemanticVersion.TryParse(manifest.Host?.MinVersion, out var lowest) && !OnlyHostsFrom(lowest, SemanticVersion.Parse(PluginPricing.BasicLevelMinHostVersion)))
                errors.Add($"pricing.basicLevel needs host.minVersion {PluginPricing.BasicLevelMinHostVersion} or later: older hosts refuse a manifest with the member.");
            if (SemanticVersion.TryParse(manifest.HostVersion, out var packageHost) && packageHost < SemanticVersion.Parse(PluginPricing.BasicLevelMinHostVersion))
                errors.Add($"pricing.basicLevel needs hostVersion {PluginPricing.BasicLevelMinHostVersion} or later: the package is listed for the host it was built for.");
        }
        if (manifest.Permissions is { } permissions)
        {
            if (manifest.PluginApiMinorVersion < PluginApiRevisions.Permissions)
                errors.Add($"permissions need plugin API {manifest.PluginApiVersion}.{PluginApiRevisions.Permissions}: set pluginApiMinorVersion to {PluginApiRevisions.Permissions} or higher.");
            errors.AddRange(PluginPermissionRules.Validate(permissions));
        }
        if (manifest.UsageMeters is { Count: > 0 } meters)
        {
            if (manifest.PluginApiMinorVersion < PluginApiRevisions.UsageMeters)
                errors.Add($"usageMeters need plugin API {manifest.PluginApiVersion}.{PluginApiRevisions.UsageMeters}: set pluginApiMinorVersion to {PluginApiRevisions.UsageMeters} or higher.");
            errors.AddRange(PluginUsageMeters.Validate(meters));
        }
        return errors;
    }

    /// <summary>
    /// Whether the lower host bound <paramref name="min"/> refuses every host older than <paramref name="floor"/> (a prerelease): a bound
    /// without prerelease identifiers accepts the prereleases of its line (<see cref="CheckCompatibility(PluginManifest, SemanticVersion, bool, int)"/>),
    /// so <c>0.9.0</c> still accepts <c>0.9.0-beta.5</c> and only a later line or a prerelease bound from the floor on qualifies.
    /// </summary>
    private static bool OnlyHostsFrom(SemanticVersion min, SemanticVersion floor) =>
        min.IsPrerelease ? min >= floor : SemanticVersion.Parse($"{min.Major}.{min.Minor}.{min.Patch}") > SemanticVersion.Parse($"{floor.Major}.{floor.Minor}.{floor.Patch}");

    /// <summary>
    /// Whether a host can load the plugin (docs/PLUGINS.md, "Host version range"). The host range names release lines: a
    /// prerelease host (<c>0.9.0-beta.1</c>, <c>0.9.0-rc.1</c>) and a development host (<c>0.9.0-dev+sha</c>) belong to the line
    /// <c>0.9.0</c>, so against a bound without prerelease identifiers they compare by MAJOR.MINOR.PATCH: <c>minVersion "0.9.0"</c>
    /// accepts them, and <c>maxVersion "1.0.0"</c> (exclusive) rejects <c>1.0.0-rc.1</c>. A bound that is itself a prerelease
    /// (<c>"0.9.0-beta.2"</c>) is compared with full SemVer precedence against prerelease hosts; development hosts always compare
    /// by MAJOR.MINOR.PATCH (they build the head of their line).
    /// </summary>
    public static string? CheckCompatibility(PluginManifest manifest, SemanticVersion hostVersion, bool developmentHost, int hostApiVersion) =>
        CheckCompatibility(manifest, hostVersion, developmentHost, hostApiVersion, PluginSdk.ApiMinorVersion);

    /// <summary>
    /// <see cref="CheckCompatibility(PluginManifest, SemanticVersion, bool, int)"/> against a host that offers the plugin API revision
    /// <paramref name="hostApiMinorVersion"/>: a plugin that needs a newer revision is refused.
    /// </summary>
    public static string? CheckCompatibility(PluginManifest manifest, SemanticVersion hostVersion, bool developmentHost, int hostApiVersion, int hostApiMinorVersion)
    {
        if (manifest.PluginApiVersion != hostApiVersion)
            return $"The plugin was built for plugin API {manifest.PluginApiVersion}; this ContextIndex supports plugin API {hostApiVersion}.";
        if (manifest.PluginApiMinorVersion > hostApiMinorVersion)
            return $"The plugin needs plugin API {manifest.PluginApiVersion}.{manifest.PluginApiMinorVersion}; this ContextIndex supports plugin API {hostApiVersion}.{hostApiMinorVersion}.";
        if (manifest.Host?.MinVersion is { } minText && SemanticVersion.TryParse(minText, out var min) && HostFor(min) < min)
            return $"The plugin requires ContextIndex {min} or later (this is {hostVersion}).";
        if (manifest.Host?.MaxVersion is { } maxText && SemanticVersion.TryParse(maxText, out var max) && HostFor(max) >= max)
            return $"The plugin supports ContextIndex versions below {max} only (this is {hostVersion}).";
        return null;

        SemanticVersion HostFor(SemanticVersion bound) =>
            hostVersion.IsPrerelease && (developmentHost || !bound.IsPrerelease)
                ? SemanticVersion.Parse($"{hostVersion.Major}.{hostVersion.Minor}.{hostVersion.Patch}")
                : hostVersion;
    }

    /// <summary>
    /// Whether a package built for <paramref name="builtFor"/> (<see cref="PluginManifest.HostVersion"/>) belongs to the host version
    /// <paramref name="hostVersion"/>: the same SemVer, prerelease identifiers included (<c>0.9.0-beta.1</c> is not <c>0.9.0</c>), build metadata
    /// ignored. The rule of first-party plugins (version lockstep); a missing or unreadable version never matches.
    /// </summary>
    public static bool MatchesHostVersion(string? builtFor, SemanticVersion hostVersion) =>
        SemanticVersion.TryParse(builtFor, out var built) && built == hostVersion;

    /// <summary>Simple SPDX expression check: license ids (optionally with +), AND, OR, WITH and parentheses.</summary>
    public static bool IsSpdxExpression(string value)
    {
        if (value.Length is 0 or > 200) return false;
        var tokens = SpdxToken().Matches(value).Select(m => m.Value).ToList();
        if (string.Concat(tokens).Length != value.Replace(" ", "", StringComparison.Ordinal).Length) return false;
        var depth = 0;
        var expectOperand = true;
        foreach (var token in tokens)
        {
            switch (token)
            {
                case "(":
                    if (!expectOperand) return false;
                    depth++;
                    break;
                case ")":
                    if (expectOperand || --depth < 0) return false;
                    break;
                case "AND" or "OR" or "WITH":
                    if (expectOperand) return false;
                    expectOperand = true;
                    break;
                default:
                    if (!expectOperand) return false;
                    expectOperand = false;
                    break;
            }
        }
        return depth == 0 && !expectOperand;
    }

    private static bool IsHttpsUrl(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    private static string Clip(string value) => value.Length > 50 ? value[..50] : value;

    [GeneratedRegex("^[a-z0-9]+([.-][a-z0-9]+)*$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Sha256Pattern();

    [GeneratedRegex(@"\(|\)|[A-Za-z0-9][A-Za-z0-9.\-]*\+?")]
    private static partial Regex SpdxToken();
}
