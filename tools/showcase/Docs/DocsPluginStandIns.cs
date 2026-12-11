// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// Documentation stand-ins for the plugin compatibility screenshots of the main host, where no plugin package is installed and the catalog
/// address does not resolve. Each puts its state in place only around its own capture and restores the host's state afterwards (the stored
/// catalog document, the plugin options, the plugins directory), so every other screenshot is unchanged. The pages, the services and the
/// compatibility rules are the product's real code; the plugins are named as examples and signed with a key of this run, which counts as a
/// first-party key (<c>ContextIndex:Plugins:Signing:FirstPartyKeyFingerprints</c>) only while a stand-in is on.
/// <list type="bullet">
/// <item><see cref="WithUntestedPluginAsync"/>: an installed first-party plugin built for an older ContextIndex (plugins/host-version).</item>
/// <item><see cref="WithCatalogAsync"/>: a verified first-party catalog with a plugin not tested with this ContextIndex version and one that
/// needs a newer plugin API (plugins/store-untested, plugins/incompatible-dialog).</item>
/// <item><see cref="WithLockedCatalogAsync"/>: the catalog switched on with its address by the configuration
/// (<c>ContextIndex:Plugins:Catalog:Enabled</c> and <c>:Url</c>, read by the catalog service from the plugin options; plugins/catalog-locked).</item>
/// </list>
/// </summary>
public sealed class DocsPluginStandIns(IServiceProvider services)
{
    /// <summary>The catalog address of the stand-ins (the reserved <c>.example</c> domain: never resolved).</summary>
    public const string CatalogUrl = "https://catalog.example/index.json";
    private const string Publisher = "ContextIndex";
    private const string Actor = "documentation stand-in";

    private readonly PublisherKeyPair key = PublisherKeys.Generate();

    private static SemanticVersion Host => SemanticVersion.Parse(PluginCompatibility.CurrentHostVersion);
    // ponytail: a host x.0.0 gets (x-1).0.0; a 0.0.0 host would need another rule.
    private static string Older => Host.Minor > 0 ? $"{Host.Major}.{Host.Minor - 1}.0" : $"{Host.Major - 1}.0.0";

    /// <summary>
    /// "Example code metrics", built for the previous minor ContextIndex version: placed in the plugins directory as an installed package (not
    /// approved, so never loaded); the plugin page lists it as compatible but untested.
    /// </summary>
    public Task WithUntestedPluginAsync(Func<Task> capture)
    {
        const string id = "example.code-metrics";
        var folder = Path.Combine(services.GetRequiredService<PluginRuntime>().PluginsDirectory, id);
        return WithAsync(async () =>
        {
            Directory.CreateDirectory(folder);
            // The sample analyzer's assembly (an entry point the scanner recognises) with the manifest of the example, signed as a package.
            File.Copy(Path.Combine(AppContext.BaseDirectory, "ContextIndex.Samples.ProtoAnalyzer.dll"), Path.Combine(folder, "ContextIndex.Samples.ProtoAnalyzer.dll"), true);
            await File.WriteAllTextAsync(Path.Combine(folder, PluginPackageArchive.ManifestFileName), new JsonObject
            {
                ["schemaVersion"] = PluginSdk.ManifestSchemaVersion, ["builds"] = "any", ["id"] = id, ["name"] = "Example code metrics",
                ["version"] = Older, ["hostVersion"] = Older, ["description"] = "Example plugin of the documentation.",
                ["publisher"] = new JsonObject { ["name"] = Publisher }, ["license"] = "MIT", ["pluginApiVersion"] = PluginSdk.ApiVersion,
                ["host"] = new JsonObject { ["minVersion"] = Older }, ["capabilities"] = new JsonArray("content-analyzer"),
                ["activation"] = new JsonObject { ["requiresRestart"] = false },
            }.ToJsonString());
            var files = PluginPackageArchive.HashDirectory(folder).ToDictionary(f => f.Path, f => f.Sha256, StringComparer.Ordinal);
            await File.WriteAllBytesAsync(Path.Combine(folder, PluginPackageArchive.SignatureFileName),
                PackageSigner.Sign(files, id, Older, Publisher, key.PrivateKeyPem));
            await capture();
        }, package: folder);
    }

    /// <summary>
    /// The catalog on, verified just now (no refresh when the store opens) and signed with the first-party key: "Example search insights",
    /// built for the previous minor version (compatible, untested), and "Example graph export", which needs the next plugin API revision.
    /// </summary>
    public Task WithCatalogAsync(Func<Task> capture) => WithAsync(capture, new PluginCatalogDocument
    {
        Enabled = true, Url = CatalogUrl, FetchedAt = DateTimeOffset.UtcNow, CatalogVersion = "1", Publisher = Publisher, Fingerprint = key.Fingerprint,
        Entries =
        [
            Entry("example.search-insights", "Example search insights", Older, PluginSdk.ApiVersionText, PluginStoreCategories.Analytics,
                "Example plugin of the documentation: which searches find nothing and which files answer most questions."),
            Entry("example.graph-export", "Example graph export", $"{Host.Major}.{Host.Minor + 1}.0", $"{PluginSdk.ApiVersion}.{PluginSdk.ApiMinorVersion + 1}",
                PluginStoreCategories.Connectors, "Example plugin of the documentation: exports the symbol graph of a project for other tools."),
        ],
    });

    /// <summary>The catalog on with its address, both set by the configuration (nothing loaded yet): the settings are read-only.</summary>
    public Task WithLockedCatalogAsync(Func<Task> capture) =>
        WithAsync(capture, new PluginCatalogDocument { Enabled = true, Url = CatalogUrl }, new PluginCatalogOptions { Enabled = true, Url = CatalogUrl });

    private static PluginCatalogEntry Entry(string id, string name, string version, string pluginApi, string category, string description) =>
        new(id, name, version, description, Publisher, null, $"https://catalog.example/{id}-{version}.cipkg", new string('0', 64), [], pluginApi, null, false)
        {
            Category = category,
        };

    /// <summary>
    /// Runs <paramref name="capture"/> with the stand-in key counted as first-party, and with the given catalog document and catalog options; the
    /// option objects are swapped (not changed in place: the server reads them on other threads), and everything is put back afterwards.
    /// </summary>
    private async Task WithAsync(Func<Task> capture, PluginCatalogDocument? catalog = null, PluginCatalogOptions? configured = null, string? package = null)
    {
        var options = services.GetRequiredService<PluginOptions>();
        var state = services.GetRequiredService<ExtensionStateStore>();
        var (catalogOptions, firstParty) = (options.Catalog, options.Signing.FirstPartyKeyFingerprints);
        string? stored = null;
        if (catalog is not null) (stored, _) = await state.UpdateAsync<PluginCatalogDocument>(PluginCatalogService.Document, Actor, _ => catalog, CancellationToken.None);
        options.Catalog = configured ?? catalogOptions;
        options.Signing.FirstPartyKeyFingerprints = [.. firstParty, key.Fingerprint];
        try
        {
            await capture();
        }
        finally
        {
            options.Catalog = catalogOptions;
            options.Signing.FirstPartyKeyFingerprints = firstParty;
            if (package is not null && Directory.Exists(package)) DemoSeeder.DeleteDirectory(package);
            if (catalog is not null)
                await state.UpdateAsync<PluginCatalogDocument>(PluginCatalogService.Document, Actor,
                    _ => stored is null ? new() : JsonSerializer.Deserialize<PluginCatalogDocument>(stored, JsonSerializerOptions.Web), CancellationToken.None);
        }
    }
}
