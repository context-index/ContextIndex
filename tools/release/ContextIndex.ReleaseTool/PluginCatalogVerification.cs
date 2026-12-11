// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Core.Versioning;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.ReleaseTool;

/// <summary>
/// The release side of the real compatibility of first-party plugins. The release job runs the contract and smoke tests of the previous
/// first-party plugin versions (at least N-1 and N-2) against the new ContextIndex (<c>scripts/release/verify-plugin-compatibility.sh</c>, which
/// writes a verification file), then <see cref="Merge"/> adds the new ContextIndex version to <c>versions[].verifiedHosts</c> of every passed
/// plugin version in the catalog index, and <see cref="Sign"/> signs the index (<c>index.json.sig</c>, the detached package signature over the
/// SHA-256 of <c>index.json</c> with the catalog id and version). ContextIndex trusts <c>verifiedHosts</c> only from a catalog whose signature
/// verifies, never from a package.
/// </summary>
public static class PluginCatalogVerification
{
    public const string CatalogId = "contextindex.plugin-catalog";
    public const string ResultsFormat = "contextindex-plugin-verification";

    /// <summary>
    /// Adds <c>host</c> of the verification file to <c>verifiedHosts</c> of every plugin version that passed (a missing version record is
    /// created; failed versions are left as they are). Returns the changed index and what was added ("id version").
    /// </summary>
    public static (JsonObject Index, IReadOnlyList<string> Added) Merge(JsonObject index, JsonObject results)
    {
        if (results["format"]?.GetValue<string>() != ResultsFormat) throw new FormatException($"The verification file is not in the format {ResultsFormat}.");
        var host = results["host"]?.GetValue<string>();
        if (!SemanticVersion.TryParse(host, out var hostVersion)) throw new FormatException("The verification file names no valid ContextIndex version (host).");
        var plugins = index["plugins"] as JsonArray ?? throw new FormatException("The catalog index has no plugins.");
        var added = new List<string>();
        foreach (var result in (results["results"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (result["passed"]?.GetValue<bool>() != true) continue;
            var id = result["id"]?.GetValue<string>();
            var version = result["version"]?.GetValue<string>();
            if (id is null || !SemanticVersion.TryParse(version, out var pluginVersion)) continue;
            var plugin = plugins.OfType<JsonObject>().FirstOrDefault(p => p["id"]?.GetValue<string>() == id);
            if (plugin is null) continue;
            var versions = plugin["versions"] as JsonArray ?? (JsonArray)(plugin["versions"] = new JsonArray());
            var record = versions.OfType<JsonObject>().FirstOrDefault(v => SemanticVersion.TryParse(v["version"]?.GetValue<string>(), out var listed) && listed == pluginVersion);
            if (record is null) versions.Add(record = new JsonObject { ["version"] = pluginVersion.Core });
            var hosts = record["verifiedHosts"] as JsonArray ?? (JsonArray)(record["verifiedHosts"] = new JsonArray());
            if (hosts.Any(h => h?.GetValue<string>() == hostVersion.Core)) continue;
            hosts.Add(hostVersion.Core);
            added.Add($"{id} {pluginVersion.Core}");
        }
        return (index, added);
    }

    /// <summary>The detached signature of the catalog index (the file next to it is <c>index.json.sig</c>).</summary>
    public static byte[] Sign(byte[] index, string publisher, string privateKeyPem, string? password = null)
    {
        var version = JsonNode.Parse(index)?["version"]?.GetValue<string>() ?? throw new FormatException("The catalog index has no version.");
        return PackageSigner.Sign(new Dictionary<string, string>(StringComparer.Ordinal) { ["index.json"] = Convert.ToHexStringLower(SHA256.HashData(index)) },
            CatalogId, version, publisher, privateKeyPem, password);
    }

    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
}
