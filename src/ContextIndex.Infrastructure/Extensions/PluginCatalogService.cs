using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>One plugin of the signed catalog.</summary>
public sealed record PluginCatalogEntry(string Id, string Name, string Version, string? Description, string? Publisher, string? Url, string? Download, string? Sha256,
    IReadOnlyList<string> Capabilities, string? PluginApi, string? HostMinVersion, bool Premium)
{
    /// <summary>True when this ContextIndex offers the plugin API revision the entry needs.</summary>
    public bool Compatible => PluginApi is null || (System.Version.TryParse(PluginApi, out var api) && api.Major == PluginSdk.ApiVersion && api.Minor <= PluginSdk.ApiMinorVersion);

    /// <summary>Where the plugin runs (copied from its manifest by the catalog's publisher); null: not declared.</summary>
    public PluginRequirements? Requirements { get; init; }
    /// <summary>Free or paid; a free plugin that may become paid needs the free-plugin terms accepted before the download.</summary>
    public PluginPricing? Pricing { get; init; }
    /// <summary>The package size in bytes, when the catalog states it.</summary>
    public long? SizeBytes { get; init; }

    /// <summary>A free plugin that may become paid (<see cref="FreePluginTerms"/>).</summary>
    public bool FreeTermsRequired => FreePluginTerms.Required(Pricing);

    /// <summary>
    /// The store category (<see cref="PluginStoreCategories"/>): the catalog's <c>category</c> when it is a known one, otherwise derived from the
    /// capabilities (<see cref="PluginStoreCategories.FromCapabilities"/>). Null in documents stored before the field existed (see <see cref="StoreCategory"/>).
    /// </summary>
    public string? Category { get; init; }
    /// <summary>The long description of the store's detail view (plain text, paragraphs separated by blank lines; at most 8000 characters).</summary>
    public string? LongDescription { get; init; }
    /// <summary>The plugin's licence (an SPDX expression or a licence name, as the manifest's <c>license</c>).</summary>
    public string? License { get; init; }
    /// <summary>The permissions the plugin declares (copied from its manifest by the catalog's publisher; plugin API 1.6).</summary>
    public PluginPermissionDeclarations? Permissions { get; init; }
    /// <summary>The logo shown on the store card (PNG, JPEG or WebP; at most <see cref="PluginCatalogImages.MaxLogoBytes"/>).</summary>
    public PluginCatalogImage? Logo { get; init; }
    /// <summary>Up to <see cref="PluginCatalogImages.MaxScreenshots"/> screenshots of the detail view's gallery (with the logo at most 8 images).</summary>
    public IReadOnlyList<PluginCatalogImage> Screenshots { get; init; } = [];

    /// <summary>The store category, also for entries stored without one.</summary>
    public string StoreCategory => PluginStoreCategories.Resolve(Category, Capabilities);
}

/// <summary>
/// An image of a catalog entry (logo or screenshot). It is loaded by the server, never by the browser: only over https from the catalog's own
/// host or the host of the entry's package download, without redirects, and only when its SHA-256 is the one in the signed catalog
/// (<see cref="PluginCatalogImages"/>).
/// </summary>
/// <param name="Url">The https address.</param>
/// <param name="Sha256">The SHA-256 of the file (64 hex digits, required).</param>
/// <param name="Alt">The alternative text in English.</param>
/// <param name="AltTranslations">The alternative text in other languages (two-letter code → text), optional.</param>
/// <param name="Width">The width in pixels, optional (reserves the space before the image is loaded).</param>
/// <param name="Height">The height in pixels, optional.</param>
/// <param name="Theme"><c>light</c> or <c>dark</c>: the screenshot shows that theme (the gallery shows the variant of the current theme first); null: any.</param>
public sealed record PluginCatalogImage(string Url, string Sha256, string? Alt = null, IReadOnlyDictionary<string, string>? AltTranslations = null, int? Width = null,
    int? Height = null, string? Theme = null)
{
    /// <summary>The alternative text in <paramref name="language"/> (two-letter code), else English, else <paramref name="fallback"/>.</summary>
    public string AltText(string language, string fallback) =>
        AltTranslations?.GetValueOrDefault(language) is { Length: > 0 } translated ? translated : Alt is { Length: > 0 } english ? english : fallback;
}

/// <summary>
/// The categories of the plugin store's browse view. A catalog entry names one in <c>category</c>; an entry without one (or with an unknown
/// one) gets the category of its first capability that maps to one (<see cref="CapabilityMap"/>), else <see cref="Other"/>. Cloud store
/// entries take the category of the catalog entry with the same id, else <see cref="Appearance"/> for UI plugins and <see cref="Other"/>.
/// </summary>
public static class PluginStoreCategories
{
    public const string Acceleration = "acceleration";
    public const string Search = "search";
    public const string Appearance = "appearance";
    public const string Analytics = "analytics";
    public const string Connectors = "connectors";
    public const string Indexing = "indexing";
    public const string Languages = "languages";
    public const string Other = "other";

    /// <summary>The categories in the order of the filter chips.</summary>
    public static IReadOnlyList<string> All { get; } = [Acceleration, Search, Appearance, Analytics, Connectors, Indexing, Languages, Other];

    /// <summary>The fallback mapping: capability → category, in this order of precedence.</summary>
    public static IReadOnlyList<(string Capability, string Category)> CapabilityMap { get; } =
    [
        ("npu-acceleration", Acceleration), ("execution-providers", Acceleration), (PluginCapabilities.ModelPlacement, Acceleration),
        (PluginCapabilities.EmbeddingPlacement, Acceleration), ("embedding-cache", Acceleration),
        ("vector-search", Search), ("vector-space-builder", Search), ("search-reranker", Search), (PluginCapabilities.EmbeddingProvider, Search),
        ("branding", Appearance), ("ui-contributions", Appearance), ("top-bar-indicators", Appearance),
        ("indexing-analytics", Analytics), ("savings-report", Analytics), ("feature-map", Analytics),
        (PluginCapabilities.SourceConnector, Connectors), ("mcp-tools", Connectors), ("notification-types", Connectors),
        (PluginCapabilities.IndexingEngine, Indexing), ("indexing-schedule", Indexing), ("project-partitioning", Indexing), (PluginCapabilities.CorpusAnalyzer, Indexing),
        (PluginCapabilities.FragmentAnalyzer, Indexing), (PluginCapabilities.DiagramParser, Indexing), (PluginCapabilities.BinaryAnalyzer, Indexing),
        (PluginCapabilities.AttachmentText, Indexing),
        (PluginCapabilities.ContentAnalyzer, Languages),
    ];

    /// <summary>The known category of <paramref name="category"/> (lower case), or null.</summary>
    public static string? Normalize(string? category) =>
        category?.Trim().ToLowerInvariant() is { Length: > 0 } lower && All.Contains(lower, StringComparer.Ordinal) ? lower : null;

    /// <summary>The category of the first capability that maps to one, else <see cref="Other"/>.</summary>
    public static string FromCapabilities(IEnumerable<string>? capabilities)
    {
        var declared = (capabilities ?? []).ToHashSet(StringComparer.Ordinal);
        foreach (var (capability, category) in CapabilityMap)
            if (declared.Contains(capability)) return category;
        return Other;
    }

    /// <summary>The declared category when known, else the capability fallback.</summary>
    public static string Resolve(string? category, IEnumerable<string>? capabilities) => Normalize(category) ?? FromCapabilities(capabilities);
}

/// <summary>A catalog entry with its verdict for this machine (the store's list).</summary>
/// <param name="Platform">Whether it fits this machine's operating system, architecture and hardware, and why not.</param>
/// <param name="Installable">It can be installed from the catalog here (a download and its SHA-256 are published, it fits, plugin installs are on).</param>
/// <param name="InstalledVersion">The version installed here, null when none.</param>
/// <param name="Compatibility">Whether the plugin can be used with this ContextIndex and why not: first-party plugins (a catalog signed with a
/// first-party key) by the version lockstep, third-party plugins by the plugin API, both by the platform. Incompatible entries are listed, never hidden.</param>
public sealed record PluginCatalogItem(PluginCatalogEntry Entry, PluginPlatformVerdict Platform, bool Installable, string? NotInstallable, string? InstalledVersion,
    FreePluginTermsAcceptance? TermsAccepted, PluginCompatibilityInfo? Compatibility = null)
{
    /// <summary>The catalog is signed with a first-party key: its plugins are published by ContextIndex (the store's first-party badge).</summary>
    public bool FirstParty { get; init; }
}

/// <summary>An install from the catalog.</summary>
/// <param name="AcceptFreeTerms">The administrator confirmed the free-plugin terms (required for free plugins that may become paid).</param>
/// <param name="TermsVersion">The version of the terms that were shown (<see cref="FreePluginTerms.Version"/>).</param>
public sealed record PluginCatalogInstallRequest(bool AcceptFreeTerms, string? TermsVersion);

/// <summary>The catalog settings and the last verified catalog (document <c>extension-points.catalog</c>).</summary>
public sealed class PluginCatalogDocument
{
    public bool Enabled { get; set; }
    public string? Url { get; set; }
    public DateTimeOffset? FetchedAt { get; set; }
    public string? CatalogVersion { get; set; }
    public string? Publisher { get; set; }
    public string? Fingerprint { get; set; }
    public string? Error { get; set; }
    /// <summary>
    /// Why the last refresh failed: <c>unreachable</c> (the server could not download the catalog; <see cref="ErrorReason"/> says why),
    /// <c>signature</c> (not signed by a trusted publisher) or <c>format</c>; null after a successful refresh.
    /// </summary>
    public string? ErrorKind { get; set; }
    /// <summary>For <c>unreachable</c>: <see cref="StoreConnectivity"/> (dns, timeout, tls, connection, http-&lt;status&gt;, too-large, network).</summary>
    public string? ErrorReason { get; set; }
    public List<PluginCatalogEntry> Entries { get; set; } = [];
    /// <summary>The address is fixed by this server (<see cref="PluginCatalogLock"/>: the container image or the configuration); only on/off can be changed.</summary>
    public bool UrlLocked { get; set; }
    /// <summary><c>container</c> or <c>configuration</c> while <see cref="UrlLocked"/>.</summary>
    public string? UrlLockReason { get; set; }
}

/// <summary>A catalog setting change.</summary>
public sealed record PluginCatalogSettingsRequest(bool Enabled, string? Url);

/// <summary>
/// The plugin store's signed catalog (opt-in, off by default): an index of plugins published on a static HTTPS address (GitHub Pages) with a
/// detached signature in the package signature format. The index is shown only when it is signed by a publisher key trusted under
/// Administration → Plugins (the official key or one an administrator added). Fetching never installs anything: a plugin is installed and
/// approved as before. No request is made while the catalog is off.
/// </summary>
public sealed class PluginCatalogService(ExtensionStateStore state, IHttpClientFactory http, IServiceScopeFactory scopes, ILogger<PluginCatalogService> logger,
    ExtensionUsageMeter? meter = null, TimeProvider? time = null, PluginCatalogLock? catalogLock = null)
{
    public const string Document = "catalog";
    public const string CatalogId = "contextindex.plugin-catalog";
    public const string HttpClientName = "plugin-catalog";
    public const int MaxBytes = 1024 * 1024;
    public const string FormatName = "contextindex-plugin-catalog";
    public const string DownloadClientName = "plugin-download";

    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public async Task<PluginCatalogDocument> GetAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        return Effective(await state.GetAsync<PluginCatalogDocument>(Document, cancellationToken));
    }

    /// <summary>The fixed address of this server, if any (<see cref="PluginCatalogLock"/>).</summary>
    public PluginCatalogLock? Lock => catalogLock;

    /// <summary>
    /// The document as this server uses it: with a fixed address (<see cref="PluginCatalogLock"/>) its address is the fixed one, whatever was
    /// stored before (a stored catalog of another address is not shown), and it is on only when a fixed address exists. A copy; the stored
    /// document is not changed.
    /// </summary>
    private PluginCatalogDocument Effective(PluginCatalogDocument document)
    {
        if (catalogLock is not { Locked: true } fixedAddress) return document;
        var same = string.Equals(document.Url, fixedAddress.Url, StringComparison.Ordinal);
        return new PluginCatalogDocument
        {
            Enabled = document.Enabled && fixedAddress.Url is not null,
            Url = fixedAddress.Url,
            FetchedAt = same ? document.FetchedAt : null,
            CatalogVersion = same ? document.CatalogVersion : null,
            Publisher = same ? document.Publisher : null,
            Fingerprint = same ? document.Fingerprint : null,
            Error = same ? document.Error : null,
            ErrorKind = same ? document.ErrorKind : null,
            ErrorReason = same ? document.ErrorReason : null,
            Entries = same ? document.Entries : [],
            UrlLocked = true,
            UrlLockReason = fixedAddress.Reason,
        };
    }

    /// <summary>Switches the catalog on or off and sets its address (https only). Audited.</summary>
    public async Task<PluginCatalogDocument> SetAsync(AccessScope scope, PluginCatalogSettingsRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var url = string.IsNullOrWhiteSpace(request.Url) ? null : request.Url.Trim();
        if (catalogLock is { Locked: true } fixedAddress)
        {
            // The container image (or the configuration) fixes the address: it cannot be changed here, only the switch.
            if (url is not null && !string.Equals(url, fixedAddress.Url, StringComparison.Ordinal))
                throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]>
                {
                    ["url"] = [fixedAddress.Reason == "container"
                        ? $"The catalog address is fixed in this container image ({PluginCatalogLock.UrlKey}) and cannot be changed here; only switching the catalog on or off is allowed."
                        : $"The catalog address is set by the configuration ({PluginCatalogLock.UrlKey}) and cannot be changed here; only switching the catalog on or off is allowed."],
                });
            if (request.Enabled && fixedAddress.Url is null)
                throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]>
                {
                    ["url"] = [$"No catalog address is configured for this container: set {PluginCatalogLock.UrlKey} when starting it."],
                });
            url = fixedAddress.Url;
        }
        if (url is not null && (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || url.Length > 500))
            throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]> { ["url"] = ["The catalog address must be an https URL."] });
        if (request.Enabled && url is null)
            throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]> { ["url"] = ["The catalog address is required to switch it on."] });
        (bool Enabled, string? Url) before = default;
        await state.UpdateAsync<PluginCatalogDocument>(Document, scope.DisplayName, document =>
        {
            before = (document.Enabled, document.Url);
            if (document.Url != url) { document.Entries = []; document.FetchedAt = null; document.Error = null; document.Publisher = null; document.Fingerprint = null; }
            document.Enabled = request.Enabled;
            document.Url = url;
            return document;
        }, cancellationToken);
        if (before.Enabled != request.Enabled || before.Url != url)
        {
            using var services = scopes.CreateScope();
            await PluginAccess.AuditAsync(services.ServiceProvider.GetRequiredService<IAuditLog>(), scope, "plugin.catalog.settings-changed", "plugin catalog", true,
                AuditChanges.Describe(("enabled", before.Enabled, request.Enabled), ("url", before.Url, url)) ?? "", cancellationToken);
            meter?.Count("plugin-catalog." + (request.Enabled ? "enabled" : "disabled"));
        }
        return Effective(await state.GetAsync<PluginCatalogDocument>(Document, cancellationToken));
    }

    /// <summary>Fetches and verifies the catalog (only while it is on). Audited with the outcome.</summary>
    public async Task<PluginCatalogDocument> RefreshAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var current = Effective(await state.GetAsync<PluginCatalogDocument>(Document, cancellationToken));
        if (!current.Enabled || current.Url is null) throw new InvalidOperationException("The plugin catalog is off; switch it on first.");
        using var services = scopes.CreateScope();
        var trust = await services.ServiceProvider.GetRequiredService<PluginTrustStore>().LookupAsync(cancellationToken);
        var (entries, verification, version, error, errorKind, errorReason) = await FetchAsync(current.Url, trust, cancellationToken);
        await state.UpdateAsync<PluginCatalogDocument>(Document, scope.DisplayName, document =>
        {
            document.Url = current.Url;
            document.FetchedAt = clock.GetUtcNow();
            document.Error = error;
            document.ErrorKind = error is null ? null : errorKind;
            document.ErrorReason = error is null ? null : errorReason;
            if (error is null)
            {
                document.Entries = entries;
                document.CatalogVersion = version;
                document.Publisher = verification?.Publisher;
                document.Fingerprint = verification?.Fingerprint;
            }
            return document;
        }, cancellationToken);
        await PluginAccess.AuditAsync(services.ServiceProvider.GetRequiredService<IAuditLog>(), scope, "plugin.catalog.refreshed", current.Url, error is null,
            error ?? $"{entries.Count} plugins; catalog {version}; publisher {verification?.Publisher}", cancellationToken);
        meter?.Count("plugin-catalog.refreshed." + (error is null ? "ok" : "failed"));
        return Effective(await state.GetAsync<PluginCatalogDocument>(Document, cancellationToken));
    }

    /// <summary>The catalog's plugins with their verdict for this machine (compatible or not, and why), what is installed and whether each can be installed here.</summary>
    public async Task<IReadOnlyList<PluginCatalogItem>> ListAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var document = Effective(await state.GetAsync<PluginCatalogDocument>(Document, cancellationToken));
        using var services = scopes.CreateScope();
        var runtime = services.ServiceProvider.GetService<PluginRuntime>();
        var installAvailable = runtime?.Options.Enabled == true && runtime.Options.PackageInstallAvailable;
        var installed = InstalledVersions(runtime);
        var terms = services.ServiceProvider.GetService<FreePluginTermsStore>();
        var platform = PluginHostPlatformProvider.Current();
        // A catalog signed with a first-party key lists first-party plugins: released with every ContextIndex version under that same version.
        var firstParty = new PluginCompatibility(runtime?.Options ?? new Configuration.PluginOptions()).IsFirstParty(document.Fingerprint);
        var host = PluginCompatibility.CurrentHostVersion;
        var hostSemantic = Core.Versioning.SemanticVersion.Parse(host);
        return document.Entries.Select(entry =>
        {
            var verdict = PluginPlatformCompatibility.Evaluate(entry.Requirements, platform);
            var matching = firstParty
                ? document.Entries.FirstOrDefault(e => e.Id == entry.Id && e.Download is not null && PluginManifestReader.MatchesHostVersion(e.Version, hostSemantic))?.Version
                : null;
            var compatibility = PluginCompatibility.Evaluate(firstParty, entry.Version, entry.PluginApi, verdict, matching);
            var problem = !document.Enabled ? "The catalog is off."
                : !installAvailable ? "Installing plugin packages is off on this server (ContextIndex:Plugins:PackageInstallAvailable)."
                : entry.Download is null || entry.Sha256 is null ? "The catalog publishes no verified download for this plugin; install its package by upload."
                : !compatibility.Compatible ? compatibility.Message
                : null;
            return new PluginCatalogItem(entry, verdict, problem is null, problem, installed.GetValueOrDefault(entry.Id), terms?.Latest(entry.Id), compatibility)
            {
                FirstParty = firstParty,
            };
        }).ToList();
    }

    /// <summary>
    /// Downloads a plugin of the verified catalog, checks its SHA-256 against the signed catalog and installs it like an upload (it still needs
    /// an approval to run). A plugin that does not fit this machine is refused with the reason; a free plugin that may become paid needs the
    /// free-plugin terms accepted (<see cref="FreePluginTerms"/>) - before anything is downloaded. Audited (<c>plugin.catalog.installed</c>).
    /// </summary>
    public async Task<PluginInstallResult> InstallAsync(AccessScope scope, string pluginId, PluginCatalogInstallRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var items = await ListAsync(scope, cancellationToken);
        // A first-party catalog can list a plugin for several ContextIndex versions: the entry for this version is the one installed.
        var item = items.Where(i => string.Equals(i.Entry.Id, pluginId?.Trim(), StringComparison.Ordinal)).OrderByDescending(i => i.Installable)
                       .ThenByDescending(i => i.Compatibility?.Compatible == true).FirstOrDefault()
                   ?? throw new NotFoundException($"The catalog lists no plugin '{Clip(pluginId ?? "", 100)}'.");
        if (item.Compatibility is { Compatible: false } incompatible && item.Entry.Download is not null)
        {
            // Listed, but the download stays blocked: the same reason as the store's "not compatible" label and dialog.
            using var blocked = scopes.CreateScope();
            await PluginAccess.AuditAsync(blocked.ServiceProvider.GetRequiredService<IAuditLog>(), scope, "plugin.compatibility.blocked", $"{item.Entry.Id} {item.Entry.Version}",
                false, $"catalog install: {incompatible.Code}: {incompatible.Message}", cancellationToken);
            meter?.Count("plugin-compatibility.blocked." + incompatible.Code);
        }
        if (!item.Installable)
            throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]> { ["pluginId"] = [item.NotInstallable ?? "The plugin cannot be installed here."] });
        if (item.Entry.FreeTermsRequired && (!request.AcceptFreeTerms || request.TermsVersion != FreePluginTerms.Version))
            throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]> { ["acceptFreeTerms"] = [FreePluginTerms.Missing(item.Entry.Name)] });

        using var services = scopes.CreateScope();
        var runtime = services.ServiceProvider.GetRequiredService<PluginRuntime>();
        var policy = await services.ServiceProvider.GetRequiredService<PluginTrustStore>().GetPolicyAsync(cancellationToken);
        var maxBytes = policy.MaxPackageSizeMegabytes * 1024L * 1024;
        var staging = Path.Combine(runtime.PluginsDirectory, PluginPackageInstaller.StagingFolder);
        Directory.CreateDirectory(staging);
        var file = Path.Combine(staging, "catalog-" + Guid.NewGuid().ToString("N") + ".cipkg");
        var audit = services.ServiceProvider.GetRequiredService<IAuditLog>();
        var target = $"{item.Entry.Id} {item.Entry.Version}";
        try
        {
            string hash;
            try
            {
                hash = await DownloadAsync(item.Entry.Download!, file, maxBytes, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException or IOException)
            {
                await PluginAccess.AuditAsync(audit, scope, "plugin.catalog.installed", target, false, "Download failed: " + Clip(ex.Message), cancellationToken);
                meter?.Count("plugin-catalog.install.failed");
                throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]> { ["pluginId"] = ["The package could not be downloaded: " + Clip(ex.Message)] });
            }
            if (!string.Equals(hash, item.Entry.Sha256, StringComparison.Ordinal))
            {
                await PluginAccess.AuditAsync(audit, scope, "plugin.catalog.installed", target, false,
                    $"The downloaded package's SHA-256 {hash} is not the catalog's {item.Entry.Sha256}; nothing was installed.", cancellationToken);
                meter?.Count("plugin-catalog.install.failed");
                throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]> { ["pluginId"] = ["The downloaded package does not match the signed catalog (SHA-256); nothing was installed."] });
            }
            PluginInstallResult result;
            await using (var stream = File.OpenRead(file))
            {
                try
                {
                    result = await services.ServiceProvider.GetRequiredService<PluginPackageInstaller>().InstallAsync(scope, stream, Path.GetFileName(new Uri(item.Entry.Download!).AbsolutePath),
                        allowUnverifiedOverride: false, cancellationToken, request.AcceptFreeTerms ? request.TermsVersion : null, source: "catalog");
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
                {
                    await PluginAccess.AuditAsync(audit, scope, "plugin.catalog.installed", target, false, "Install failed: " + Clip(ex.Message), cancellationToken);
                    meter?.Count("plugin-catalog.install.failed");
                    throw;
                }
            }
            await PluginAccess.AuditAsync(audit, scope, "plugin.catalog.installed", target, true,
                $"{result.Outcome} from {item.Entry.Download} (sha256 {hash}, verified against catalog {(await state.GetAsync<PluginCatalogDocument>(Document, cancellationToken)).CatalogVersion})"
                + (item.Entry.FreeTermsRequired ? $"; free-plugin terms {FreePluginTerms.Version} accepted" : ""), cancellationToken);
            meter?.Count("plugin-catalog.install.ok");
            return result;
        }
        finally
        {
            try { if (File.Exists(file)) File.Delete(file); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private async Task<string> DownloadAsync(string url, string file, long maxBytes, CancellationToken cancellationToken)
    {
        var client = http.CreateClient(DownloadClientName);
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.RequestMessage?.RequestUri is { } final && final.Scheme != Uri.UriSchemeHttps) throw new InvalidDataException("The download was redirected to a non-https address.");
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is > 0 and var length && length > maxBytes) throw new InvalidDataException($"The package is larger than {maxBytes / (1024 * 1024)} MB.");
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var target = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            total += read;
            if (total > maxBytes) throw new InvalidDataException($"The package is larger than {maxBytes / (1024 * 1024)} MB.");
            sha.AppendData(buffer, 0, read);
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    private static Dictionary<string, string> InstalledVersions(PluginRuntime? runtime)
    {
        var versions = new Dictionary<string, string>(StringComparer.Ordinal);
        if (runtime is null) return versions;
        try
        {
            foreach (var package in runtime.Scan().Packages)
                if (package.Manifest is { Id: { } id, Version: { } version }) versions[id] = version;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { }
        return versions;
    }

    /// <summary>Downloads <c>&lt;url&gt;</c> and <c>&lt;url&gt;.sig</c>, verifies the signature with the trusted keys and parses the index.</summary>
    internal async Task<(List<PluginCatalogEntry> Entries, PackageSignatureVerification? Verification, string? Version, string? Error, string? ErrorKind,
        string? ErrorReason)> FetchAsync(string url,
        Func<string, TrustedPublisherKey?> trust, CancellationToken cancellationToken)
    {
        byte[] index, signature;
        try
        {
            var client = http.CreateClient(HttpClientName);
            index = await ReadBoundedAsync(client, url, cancellationToken);
            signature = await ReadBoundedAsync(client, url + ".sig", cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException)
        {
            logger.LogWarning("Fetching the plugin catalog failed: {Message}", ex.Message);
            return ([], null, null, "The catalog could not be downloaded: " + Clip(ex.Message), "unreachable", StoreConnectivity.Classify(ex));
        }
        CatalogIndex? parsed;
        try { parsed = JsonSerializer.Deserialize<CatalogIndex>(index, ExtensionStateStore.Json); }
        catch (JsonException ex)
        {
            logger.LogWarning("The plugin catalog at {Url} is not valid JSON: {Message}", url, ex.Message);
            return ([], null, null, "The catalog is not valid JSON.", "format", null);
        }
        if (parsed is null || parsed.Format != FormatName || parsed.FormatVersion != 1 || string.IsNullOrWhiteSpace(parsed.Version))
        {
            logger.LogWarning("The plugin catalog at {Url} has an unknown format ({Format} {FormatVersion}).", url, parsed?.Format, parsed?.FormatVersion);
            return ([], null, null, "The catalog has an unknown format.", "format", null);
        }
        var verification = PackageSigner.Verify(signature, new Dictionary<string, string>(StringComparer.Ordinal) { ["index.json"] = Convert.ToHexStringLower(SHA256.HashData(index)) },
            CatalogId, parsed.Version, trust);
        if (verification.State != PackageSignatureState.Trusted)
        {
            logger.LogWarning("The plugin catalog at {Url} is not signed by a trusted publisher ({State}): {Detail}", url, verification.State, verification.Detail);
            return ([], verification, parsed.Version, "The catalog is not signed by a trusted publisher: " + verification.Detail, "signature", null);
        }
        var entries = (parsed.Plugins ?? []).Where(p => p.Id is { Length: > 0 and <= 100 } && p.Name is { Length: > 0 } && p.Version is { Length: > 0 }).Take(500)
            .Select(p => new PluginCatalogEntry(p.Id!, Clip(p.Name!), Clip(p.Version!), p.Description is null ? null : Clip(p.Description, 2000), p.Publisher, Https(p.Url),
                Https(p.Download), p.Sha256 is { Length: 64 } hash && hash.All(Uri.IsHexDigit) ? hash.ToLowerInvariant() : null,
                (p.Capabilities ?? []).Where(PluginCapabilities.IsKnown).ToList(), p.PluginApi, p.HostMinVersion, p.Premium)
            {
                Requirements = PluginPlatformCompatibility.Validate(p.Requirements).Count == 0 ? p.Requirements : null,
                Pricing = p.Pricing is { Model: PluginPricingModels.Free or PluginPricingModels.Paid } ? p.Pricing : null,
                SizeBytes = p.Size is > 0 ? p.Size : null,
                Category = PluginStoreCategories.Normalize(p.StoreCategory) ?? PluginStoreCategories.Resolve(p.Category, p.Capabilities),
                LongDescription = p.LongDescription is { Length: > 0 } longText ? Clip(longText, 8000) : null,
                License = p.License is { Length: > 0 } license ? Clip(license, 100) : null,
                Permissions = p.Permissions is { IsEmpty: false } permissions && PluginPermissionRules.Validate(permissions).Count == 0 ? permissions : null,
                Logo = PluginCatalogImages.Parse(p.Logo ?? p.Icon),
                Screenshots = PluginCatalogImages.ParseScreenshots(p.Screenshots, hasLogo: PluginCatalogImages.Parse(p.Logo ?? p.Icon) is not null),
            })
            .ToList();
        logger.LogInformation("The plugin catalog at {Url} (version {Version}, publisher {Publisher}) lists {Count} plugins.", url, parsed.Version,
            verification.Publisher, entries.Count);
        return (entries, verification, parsed.Version, null, null, null);
    }

    private static async Task<byte[]> ReadBoundedAsync(HttpClient client, string url, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxBytes) throw new InvalidDataException($"The file is larger than {MaxBytes / 1024} KB.");
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    internal static string? Https(string? url) => url is not null && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? url : null;
    private static string Clip(string text, int max = 300) => text.Length > max ? text[..max] : text;

    private sealed record CatalogIndex(string? Format, int FormatVersion, string? Version, List<CatalogPlugin>? Plugins);

    /// <summary>
    /// One plugin of the index. Unknown fields are ignored (an older ContextIndex reads a newer catalog); an invalid optional field is dropped,
    /// the entry stays. <c>icon</c> is an alias of <c>logo</c>. The store category is <c>storeCategory</c> (the cloud catalog's <c>category</c> is
    /// its licensing category <c>feature</c>/<c>ui</c>); a known store category in <c>category</c> is accepted too.
    /// </summary>
    private sealed record CatalogPlugin(string? Id, string? Name, string? Version, string? Description, string? Publisher, string? Url, string? Download, string? Sha256,
        List<string>? Capabilities, string? PluginApi, string? HostMinVersion, bool Premium, PluginRequirements? Requirements = null, PluginPricing? Pricing = null,
        long? Size = null, string? Category = null, string? StoreCategory = null, string? LongDescription = null, string? License = null, PluginPermissionDeclarations? Permissions = null,
        PluginCatalogImages.CatalogImage? Logo = null, PluginCatalogImages.CatalogImage? Icon = null, List<PluginCatalogImages.CatalogImage>? Screenshots = null);
}
