using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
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
}

/// <summary>A catalog entry with its verdict for this machine (the store's list).</summary>
/// <param name="Platform">Whether it fits this machine's operating system, architecture and hardware, and why not.</param>
/// <param name="Installable">It can be installed from the catalog here (a download and its SHA-256 are published, it fits, plugin installs are on).</param>
/// <param name="InstalledVersion">The version installed here, null when none.</param>
/// <param name="Compatibility">Whether the plugin can be used with this ContextIndex and why not: first-party plugins (a catalog signed with a
/// first-party key) by the version lockstep, third-party plugins by the plugin API, both by the platform. Incompatible entries are listed, never hidden.</param>
public sealed record PluginCatalogItem(PluginCatalogEntry Entry, PluginPlatformVerdict Platform, bool Installable, string? NotInstallable, string? InstalledVersion,
    FreePluginTermsAcceptance? TermsAccepted, PluginCompatibilityInfo? Compatibility = null);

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
    public List<PluginCatalogEntry> Entries { get; set; } = [];
    /// <summary>The on/off switch is set by <c>ContextIndex:Plugins:Catalog:Enabled</c> and cannot be changed here (filled on every read).</summary>
    public bool EnabledLocked { get; set; }
    /// <summary>
    /// The address cannot be changed here (filled on every read): it is set by <c>ContextIndex:Plugins:Catalog:Url</c>, or ContextIndex runs in
    /// the official container, where the address comes only from the configuration (or the built-in official address once one exists).
    /// </summary>
    public bool UrlLocked { get; set; }
    /// <summary>Why the address is locked: <c>configuration</c> or <c>container</c>; null when administrators may change it.</summary>
    public string? UrlLockReason { get; set; }
    /// <summary>
    /// Development: <c>http://127.0.0.1</c>, <c>http://localhost</c> and <c>http://[::1]</c> addresses are accepted (the Development environment or
    /// <c>ContextIndex:Plugins:Catalog:AllowLoopbackHttp</c>, never in the container; filled on every read). Otherwise only https.
    /// </summary>
    public bool LoopbackHttpAllowed { get; set; }
}

/// <summary>Why a catalog setting cannot be changed by administrators (<see cref="PluginCatalogLockedException"/>).</summary>
public static class PluginCatalogLockReasons
{
    /// <summary>Set by <c>ContextIndex:Plugins:Catalog:*</c>.</summary>
    public const string Configuration = "configuration";
    /// <summary>ContextIndex runs in the official container (<c>DOTNET_RUNNING_IN_CONTAINER=true</c>): the address comes only from the configuration.</summary>
    public const string Container = "container";
}

/// <summary>
/// A change of a catalog setting that administrators cannot change here (HTTP 409 with the problem code <see cref="Code"/>, the
/// <c>setting</c> and the <c>reason</c>).
/// </summary>
public sealed class PluginCatalogLockedException(string setting, string reason, string message) : InvalidOperationException(message)
{
    public const string Code = "plugin-catalog-locked";
    /// <summary><c>enabled</c> or <c>url</c>.</summary>
    public string Setting { get; } = setting;
    /// <summary><see cref="PluginCatalogLockReasons"/>.</summary>
    public string Reason { get; } = reason;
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
    ExtensionUsageMeter? meter = null, TimeProvider? time = null, Configuration.PluginOptions? options = null, IHostEnvironment? environment = null,
    Microsoft.Extensions.Configuration.IConfiguration? configuration = null)
{
    public const string Document = "catalog";
    public const string CatalogId = "contextindex.plugin-catalog";
    public const string HttpClientName = "plugin-catalog";
    public const int MaxBytes = 1024 * 1024;
    public const string FormatName = "contextindex-plugin-catalog";
    public const string DownloadClientName = "plugin-download";

    /// <summary>The actor of the settings written from the configuration.</summary>
    public const string ConfigurationActor = "configuration";
    public const string EnabledKey = "ContextIndex:Plugins:Catalog:Enabled";
    public const string UrlKey = "ContextIndex:Plugins:Catalog:Url";
    public const string LoopbackKey = "ContextIndex:Plugins:Catalog:AllowLoopbackHttp";
    /// <summary>The environment variable of the official container images.</summary>
    public const string ContainerVariable = "DOTNET_RUNNING_IN_CONTAINER";
    /// <summary>
    /// The built-in official catalog address the container uses when <c>ContextIndex:Plugins:Catalog:Url</c> is not set. None yet: until the
    /// official catalog is published, a container has no catalog address unless the configuration sets one.
    /// </summary>
    public const string? OfficialUrl = null;

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly SemaphoreSlim seedGate = new(1, 1);
    private volatile bool seeded;

    private Configuration.PluginCatalogOptions Configured => options?.Catalog ?? new Configuration.PluginCatalogOptions();
    private string? ConfiguredUrl => string.IsNullOrWhiteSpace(Configured.Url) ? null : Configured.Url.Trim();

    /// <summary>True in the official container (<c>DOTNET_RUNNING_IN_CONTAINER=true</c>, from the configuration or the process environment).</summary>
    public bool InContainer => string.Equals(configuration?[ContainerVariable] ?? Environment.GetEnvironmentVariable(ContainerVariable), "true",
        StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// <c>http://127.0.0.1</c>, <c>http://localhost</c> and <c>http://[::1]</c> are accepted (development only): in the Development environment or
    /// with <c>ContextIndex:Plugins:Catalog:AllowLoopbackHttp</c>, never in the container. Production accepts https only.
    /// </summary>
    public bool LoopbackHttpAllowed => !InContainer && (Configured.AllowLoopbackHttp || environment?.IsDevelopment() == true);

    /// <summary>The address administrators cannot change, and why (null: they can).</summary>
    private string? UrlLockReason => ConfiguredUrl is not null ? PluginCatalogLockReasons.Configuration
        : InContainer ? PluginCatalogLockReasons.Container : null;

    /// <summary>The locked address: the configured one, in the container else the built-in official address (none yet).</summary>
    private string? LockedUrl => ConfiguredUrl ?? (InContainer ? OfficialUrl : null);

    /// <summary>True for an https address, or a loopback http address while <see cref="LoopbackHttpAllowed"/>.</summary>
    public bool IsAllowedAddress(Uri uri) => uri.IsAbsoluteUri && string.IsNullOrEmpty(uri.UserInfo)
        && (uri.Scheme == Uri.UriSchemeHttps || (LoopbackHttpAllowed && IsLoopbackHttp(uri)));

    /// <summary>An http address on 127.0.0.1, localhost or [::1] (no user information).</summary>
    public static bool IsLoopbackHttp(Uri uri) =>
        uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttp && string.IsNullOrEmpty(uri.UserInfo)
        && (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || uri.Host == "127.0.0.1"
            || (System.Net.IPAddress.TryParse(uri.DnsSafeHost, out var address) && address.Equals(System.Net.IPAddress.IPv6Loopback)));

    private string AddressRule => LoopbackHttpAllowed
        ? "The catalog address must be an https URL (or http on 127.0.0.1, localhost or [::1] for development)."
        : "The catalog address must be an https URL.";

    /// <summary>Null when <paramref name="url"/> is an accepted catalog address, else the reason.</summary>
    private string? AddressProblem(string url) =>
        !Uri.TryCreate(url, UriKind.Absolute, out var uri) || !IsAllowedAddress(uri) || url.Length > 500 ? AddressRule : null;

    private static string LockMessage(string setting, string reason) => reason == PluginCatalogLockReasons.Container
        ? $"ContextIndex runs in the official container: the catalog address comes only from the configuration ({UrlKey}) and cannot be changed here. " +
          "Switching the catalog on or off stays allowed."
        : $"Set by the configuration ({(setting == "enabled" ? EnabledKey : UrlKey)}): change it there and restart ContextIndex.";

    public async Task<PluginCatalogDocument> GetAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        return await LoadAsync(cancellationToken);
    }

    /// <summary>
    /// The stored document with the configuration applied: a configured value (and in the container the address of the configuration or
    /// the built-in official address) that differs from the stored one is written into the database first (once per process; audited as
    /// <c>plugin.catalog.settings-configured</c> by the actor <c>configuration</c>), and the flags say which values are locked and why.
    /// </summary>
    private async Task<PluginCatalogDocument> LoadAsync(CancellationToken cancellationToken)
    {
        var configured = Configured;
        var urlLock = UrlLockReason;
        var url = LockedUrl;
        if (!seeded && (configured.Enabled is not null || urlLock is not null))
        {
            await seedGate.WaitAsync(cancellationToken);
            try
            {
                if (!seeded)
                {
                    (bool Enabled, string? Url) before = default;
                    var changed = false;
                    await state.UpdateAsync<PluginCatalogDocument>(Document, ConfigurationActor, document =>
                    {
                        before = (document.Enabled, document.Url);
                        var address = urlLock is null ? document.Url : url;
                        // Without an address the catalog cannot be on (a container whose configuration sets none).
                        var enabled = (configured.Enabled ?? document.Enabled) && address is not null;
                        if (enabled == document.Enabled && address == document.Url) return document;
                        changed = true;
                        if (document.Url != address) { document.Entries = []; document.FetchedAt = null; document.Error = null; document.Publisher = null; document.Fingerprint = null; }
                        document.Enabled = enabled;
                        document.Url = address;
                        return document;
                    }, cancellationToken);
                    if (changed)
                    {
                        var after = await state.GetAsync<PluginCatalogDocument>(Document, cancellationToken);
                        var sources = string.Join(", ", new[]
                        {
                            configured.Enabled is null ? null : EnabledKey, ConfiguredUrl is null ? null : UrlKey,
                            urlLock == PluginCatalogLockReasons.Container && ConfiguredUrl is null ? "container: built-in official address" : null,
                        }.OfType<string>());
                        using var services = scopes.CreateScope();
                        await services.ServiceProvider.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
                        {
                            Actor = ConfigurationActor, Action = "plugin.catalog.settings-configured", Target = "plugin catalog", Success = true,
                            Details = PluginAccess.Limit((AuditChanges.Describe(("enabled", before.Enabled, after.Enabled), ("url", before.Url, after.Url)) ?? "")
                                + $" (from {sources})", 2000),
                        }, cancellationToken);
                        meter?.Count("plugin-catalog.configured");
                    }
                    seeded = true;
                }
            }
            finally
            {
                seedGate.Release();
            }
        }
        var current = await state.GetAsync<PluginCatalogDocument>(Document, cancellationToken);
        current.EnabledLocked = configured.Enabled is not null;
        current.UrlLocked = urlLock is not null;
        current.UrlLockReason = urlLock;
        current.LoopbackHttpAllowed = LoopbackHttpAllowed;
        if (ConfiguredUrl is { } configuredUrl && AddressProblem(configuredUrl) is { } problem) current.Error = $"{UrlKey}: {problem}";
        return current;
    }

    /// <summary>
    /// Switches the catalog on or off and sets its address (https only; loopback http for development, never in the container). Audited.
    /// A locked value (set by the configuration; the address in the container) cannot be changed: <see cref="PluginCatalogLockedException"/>
    /// (409, problem code <c>plugin-catalog-locked</c>; the refused attempt is audited). An empty address keeps a locked address.
    /// </summary>
    public async Task<PluginCatalogDocument> SetAsync(AccessScope scope, PluginCatalogSettingsRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var url = string.IsNullOrWhiteSpace(request.Url) ? null : request.Url.Trim();
        var current = await LoadAsync(cancellationToken);
        PluginCatalogLockedException? refused = null;
        if (current.EnabledLocked && request.Enabled != current.Enabled)
            refused = new PluginCatalogLockedException("enabled", PluginCatalogLockReasons.Configuration, LockMessage("enabled", PluginCatalogLockReasons.Configuration));
        else if (current.UrlLocked && url is not null && url != current.Url)
            refused = new PluginCatalogLockedException("url", current.UrlLockReason!, LockMessage("url", current.UrlLockReason!));
        if (refused is not null)
        {
            using var audit = scopes.CreateScope();
            await PluginAccess.AuditAsync(audit.ServiceProvider.GetRequiredService<IAuditLog>(), scope, "plugin.catalog.settings-changed", "plugin catalog", false,
                $"refused: {refused.Setting} is locked ({refused.Reason})" + (refused.Setting == "url" ? $"; requested url {Clip(url ?? "", 200)}" : ""), cancellationToken);
            meter?.Count("plugin-catalog.locked." + refused.Reason);
            throw refused;
        }
        if (current.UrlLocked) url = current.Url;
        if (url is not null && !current.UrlLocked && AddressProblem(url) is { } problem)
            throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]> { ["url"] = [problem] });
        if (request.Enabled && url is null)
            throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]>
            {
                ["url"] = [current.UrlLockReason == PluginCatalogLockReasons.Container
                    ? $"ContextIndex runs in the official container: set the catalog address with {UrlKey}."
                    : "The catalog address is required to switch it on."],
            });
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
            if (url is not null && Uri.TryCreate(url, UriKind.Absolute, out var address) && IsLoopbackHttp(address)) meter?.Count("plugin-catalog.loopback-http");
        }
        return await LoadAsync(cancellationToken);
    }

    /// <summary>Fetches and verifies the catalog (only while it is on). Audited with the outcome.</summary>
    public async Task<PluginCatalogDocument> RefreshAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var current = await LoadAsync(cancellationToken);
        if (!current.Enabled || current.Url is null) throw new InvalidOperationException("The plugin catalog is off; switch it on first.");
        if (AddressProblem(current.Url) is { } addressProblem) throw new InvalidOperationException(addressProblem);
        using var services = scopes.CreateScope();
        var trust = await services.ServiceProvider.GetRequiredService<PluginTrustStore>().LookupAsync(cancellationToken);
        var (entries, verification, version, error) = await FetchAsync(current.Url, trust, cancellationToken);
        await state.UpdateAsync<PluginCatalogDocument>(Document, scope.DisplayName, document =>
        {
            document.FetchedAt = clock.GetUtcNow();
            document.Error = error;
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
        return await LoadAsync(cancellationToken);
    }

    /// <summary>The catalog's plugins with their verdict for this machine (compatible or not, and why), what is installed and whether each can be installed here.</summary>
    public async Task<IReadOnlyList<PluginCatalogItem>> ListAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var document = await LoadAsync(cancellationToken);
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
            return new PluginCatalogItem(entry, verdict, problem is null, problem, installed.GetValueOrDefault(entry.Id), terms?.Latest(entry.Id), compatibility);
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
        var requested = new Uri(url, UriKind.Absolute);
        if (!IsAllowedAddress(requested)) throw new InvalidDataException("The download address is not https.");
        var client = http.CreateClient(DownloadClientName);
        using var response = await client.GetAsync(requested, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        EnsureNotRedirectedToHttp(requested, response);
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
    internal async Task<(List<PluginCatalogEntry> Entries, PackageSignatureVerification? Verification, string? Version, string? Error)> FetchAsync(string url,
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
            return ([], null, null, "The catalog could not be downloaded: " + Clip(ex.Message));
        }
        CatalogIndex? parsed;
        try { parsed = JsonSerializer.Deserialize<CatalogIndex>(index, ExtensionStateStore.Json); }
        catch (JsonException) { return ([], null, null, "The catalog is not valid JSON."); }
        if (parsed is null || parsed.Format != FormatName || parsed.FormatVersion != 1 || string.IsNullOrWhiteSpace(parsed.Version))
            return ([], null, null, "The catalog has an unknown format.");
        var verification = PackageSigner.Verify(signature, new Dictionary<string, string>(StringComparer.Ordinal) { ["index.json"] = Convert.ToHexStringLower(SHA256.HashData(index)) },
            CatalogId, parsed.Version, trust);
        if (verification.State != PackageSignatureState.Trusted)
            return ([], verification, parsed.Version, "The catalog is not signed by a trusted publisher: " + verification.Detail);
        var entries = (parsed.Plugins ?? []).Where(p => p.Id is { Length: > 0 and <= 100 } && p.Name is { Length: > 0 } && p.Version is { Length: > 0 }).Take(500)
            .Select(p => new PluginCatalogEntry(p.Id!, Clip(p.Name!), Clip(p.Version!), p.Description is null ? null : Clip(p.Description, 2000), p.Publisher, Allowed(p.Url),
                Allowed(p.Download), p.Sha256 is { Length: 64 } hash && hash.All(Uri.IsHexDigit) ? hash.ToLowerInvariant() : null,
                (p.Capabilities ?? []).Where(PluginCapabilities.IsKnown).ToList(), p.PluginApi, p.HostMinVersion, p.Premium)
            {
                Requirements = PluginPlatformCompatibility.Validate(p.Requirements).Count == 0 ? p.Requirements : null,
                Pricing = p.Pricing is { Model: PluginPricingModels.Free or PluginPricingModels.Paid } ? p.Pricing : null,
                SizeBytes = p.Size is > 0 ? p.Size : null,
            })
            .ToList();
        return (entries, verification, parsed.Version, null);
    }

    private async Task<byte[]> ReadBoundedAsync(HttpClient client, string url, CancellationToken cancellationToken)
    {
        var requested = new Uri(url, UriKind.Absolute);
        if (!IsAllowedAddress(requested)) throw new InvalidDataException("The catalog address is not https.");
        using var response = await client.GetAsync(requested, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        EnsureNotRedirectedToHttp(requested, response);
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

    /// <summary>
    /// A redirect never ends on http: the final address must be https, or the very loopback http address that was asked for (development).
    /// </summary>
    private void EnsureNotRedirectedToHttp(Uri requested, HttpResponseMessage response)
    {
        if (response.RequestMessage?.RequestUri is not { } final) return;
        if (final.Scheme == Uri.UriSchemeHttps) return;
        if (LoopbackHttpAllowed && IsLoopbackHttp(final) && final == requested) return;
        meter?.Count("plugin-catalog.redirect-refused");
        throw new InvalidDataException("The download was redirected to a non-https address.");
    }

    private string? Allowed(string? url) => url is not null && Uri.TryCreate(url, UriKind.Absolute, out var uri) && IsAllowedAddress(uri) ? url : null;
    private static string Clip(string text, int max = 300) => text.Length > max ? text[..max] : text;

    private sealed record CatalogIndex(string? Format, int FormatVersion, string? Version, List<CatalogPlugin>? Plugins);

    private sealed record CatalogPlugin(string? Id, string? Name, string? Version, string? Description, string? Publisher, string? Url, string? Download, string? Sha256,
        List<string>? Capabilities, string? PluginApi, string? HostMinVersion, bool Premium, PluginRequirements? Requirements = null, PluginPricing? Pricing = null,
        long? Size = null);
}
