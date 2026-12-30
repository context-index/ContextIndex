// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.Tests.Shared;

/// <summary>
/// A local ContextIndex Cloud for tests: the client contract of the cloud repository (docs/CLIENT-CONTRACT.md: status, device flow, me, documents,
/// the signed catalog per host version, free Personal licences, trials, device policy, the account's licences, the seat chooser) and the licence
/// service (<c>/license/v1/activations</c>, <c>/deactivations</c>, protocol 1) behind the cloud's HTTP clients - no network. Licences, seat
/// certificates and the catalog are signed with <see cref="Key"/> (the cloud's licence-signing key). Every call is recorded; tests take it
/// offline, approve or deny the link, and script refusals.
/// </summary>
public sealed class FakeCloud : HttpMessageHandler
{
    public const string Origin = "https://cloud.example.test";
    public const string ServiceUrl = Origin + "/license";

    public sealed record Call(string Method, string Path, string Query, IReadOnlyDictionary<string, string> Headers, byte[] Body)
    {
        public string Text => Encoding.UTF8.GetString(Body);
    }

    /// <summary>A plugin of the catalog (<paramref name="Description"/>: the store text, by default "<c>Name</c> for tests.").</summary>
    /// <param name="PackageVersion">The version of its package (default: the host version: first-party plugins are released with every ContextIndex version).</param>
    /// <param name="Versions">The signed release records (<c>versions[]</c>: version, verifiedHosts, status).</param>
    /// <param name="MinimumVersion">The lowest plugin version that may run (signed catalog).</param>
    /// <param name="Os">The only operating system it supports (catalog <c>compatibility.os</c>), null: every system.</param>
    /// <param name="Premium">False: listed like the free first-party plugins of a release catalog (<c>premium: false</c>, no prices).</param>
    /// <param name="StoreCategory">The catalog's <c>storeCategory</c> (null: none).</param>
    /// <param name="Capabilities">The catalog's <c>capabilities</c> (null: <c>analyzers</c>).</param>
    public sealed record Plugin(string Id, string Name, bool Personal = true, int? TrialDays = 3, string Category = "feature", string State = "active",
        string Audience = "all", bool ForSale = false, string? Description = null, string Licensing = "device", DateTimeOffset? PublishedAt = null,
        string? PackageVersion = null, string? Os = null, object? Teaser = null, object? Screenshots = null, object? Versions = null, string? MinimumVersion = null,
        bool FreePlugin = false, bool Premium = true, string? StoreCategory = null, string[]? Capabilities = null);

    private readonly Dictionary<string, byte[]> imageFiles = new(StringComparer.Ordinal);

    public object AddScreenshot(string theme, byte[] png)
    {
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(png));
        var path = "/catalog/images/" + sha256 + ".png";
        this.imageFiles[path] = png;
        return new { url = Origin + path, sha256, theme };
    }

    public static object DemoTeaser(string anchor) => new
    {
        extends = new[] { anchor },
        translations = new Dictionary<string, object>
        {
            ["en"] = new { info = "Explore search results.", features = new[] { "Compare matches" } },
            ["de"] = new { info = "Erkunde die Suchergebnisse.", features = new[] { "Treffer vergleichen" } },
            ["ar"] = new { info = "استكشف نتائج البحث.", features = new[] { "مقارنة النتائج" } },
            ["el"] = new { info = "Εξερευνήστε τα αποτελέσματα αναζήτησης.", features = new[] { "Σύγκριση αποτελεσμάτων" } },
            ["es"] = new { info = "Explora los resultados de búsqueda.", features = new[] { "Comparar coincidencias" } },
            ["fr"] = new { info = "Explorez les résultats de recherche.", features = new[] { "Comparer les résultats" } },
            ["it"] = new { info = "Esplora i risultati di ricerca.", features = new[] { "Confronta le corrispondenze" } },
            ["pt"] = new { info = "Explore os resultados da pesquisa.", features = new[] { "Comparar resultados" } },
            ["tr"] = new { info = "Arama sonuçlarını inceleyin.", features = new[] { "Eşleşmeleri karşılaştırın" } },
        },
    };

    /// <summary>An in-app purchase (POST /api/v1/purchases) and whether it was paid.</summary>
    public sealed record Purchase(string Id, string PollToken, string PluginId, string Edition, int Seats, int? UserSeats, string? Email, string? Currency, string? InstanceId,
        bool DeviceAlreadyLicensed, bool Paid = false, bool Consumed = false, string? SubscriptionId = null, string? PlanId = null);

    private sealed record Holder(string Subscription, int Seat, string InstanceId, string CertificateId, bool Active);

    private sealed record Free(string Subscription, DateTimeOffset ConfirmedAt, string TermsVersion, DateTimeOffset ReconfirmAfter, LicenseHardwarePolicy Hardware, int Issued);

    private readonly object gate = new();
    private readonly List<Holder> holders = [];
    private readonly Dictionary<string, Free> free = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LicenseHardwarePolicy> hardware = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> answers = new(StringComparer.Ordinal);
    private readonly HashSet<string> trials = new(StringComparer.Ordinal);
    private int approval; // 0 pending, 1 approved, -1 denied
    private string? deviceCode;

    public FakeCloud(string hostVersion, TimeProvider? time = null)
    {
        HostVersion = hostVersion;
        Time = time ?? TimeProvider.System;
    }

    /// <summary>The cloud's licence-signing key (licences, seat certificates, catalog).</summary>
    public PublisherKeyPair Key { get; } = PublisherKeys.Generate();

    public string HostVersion { get; set; }
    /// <summary>The catalog's generation time (fixed, so the index and its signature are fetched as the same bytes).</summary>
    public DateTimeOffset CatalogGeneratedAt { get; } = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
    public TimeProvider Time { get; set; }
    public DateTimeOffset Now => Time.GetUtcNow();
    public List<Call> Calls { get; } = [];
    public bool Offline { get; set; }
    public bool SalesOpen { get; set; }
    /// <summary>The status field <c>deployment</c> (null: production; <c>staging</c> for the test deployment).</summary>
    public string? Deployment { get; set; }
    public bool TrialsOpen { get; set; } = true;
    /// <summary>The status field <c>managedPayments</c> (Stripe Managed Payments, contract §2, 2026-11-28); null leaves it out like an older cloud.</summary>
    public bool? ManagedPayments { get; set; }
    /// <summary>The status field <c>pricesExcludeTax</c>; null leaves it out like an older cloud.</summary>
    public bool? PricesExcludeTax { get; set; }
    /// <summary><c>taxExclusive</c> of every catalog price and download-credit pack; null leaves it out like an older cloud.</summary>
    public bool? TaxExclusive { get; set; }
    /// <summary>
    /// Billing periods of 3 and 6 months (2026-11-29): the catalog also sells Professional every 3 months (<c>price_pro3_</c>), Business every 3
    /// (<c>price_biz3_</c>) and every 6 months (<c>price_biz6_</c>), every price carries <c>intervalCount</c>, and the licence list names the
    /// billing period of each subscription. Off: the catalog and the licences look like an older cloud (monthly only, no <c>intervalCount</c>).
    /// </summary>
    public bool BillingPeriods { get; set; }
    /// <summary>The billing period the licence list reports per subscription id (filled by <see cref="CompletePurchase"/> with <see cref="BillingPeriods"/>).</summary>
    public Dictionary<string, (string Interval, int Count, bool Renews)> Billing { get; } = new(StringComparer.Ordinal);
    public string AccountMode { get; set; } = "accounts";
    public string TermsVersion { get; set; } = "2026-11";
    /// <summary>Whether a licence-terms document is published (<c>GET /api/v1/documents</c> lists it); off: an empty list.</summary>
    public bool TermsPublished { get; set; } = true;
    public string AccountEmail { get; set; } = "owner@example.org";
    /// <summary>
    /// The free-licence declaration recorded per free licence (contract §8b; plugin id | instance id → use and terms version): recorded only, a
    /// request without the member keeps an earlier statement or records <c>not-stated</c>.
    /// </summary>
    public Dictionary<string, (string Use, string? TermsVersion)> Declarations { get; } = new(StringComparer.Ordinal);
    /// <summary>
    /// The account's store favourites (the proposed <c>GET</c>/<c>PUT /api/v1/account/favourites</c>); not offered by the real cloud yet, so off by
    /// default (404 like an unknown route).
    /// </summary>
    public bool FavouritesSupported { get; set; }
    public List<FavouriteMark> Favourites { get; } = [];

    public sealed record FavouriteMark(string PluginId, bool Favourite, DateTimeOffset ChangedAt);
    /// <summary>The name the cloud gives the linked instance.</summary>
    public string InstanceName { get; set; } = "ContextIndex test";
    public string Token { get; } = "cit_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
    public int FreeLicenseDays { get; set; } = 30;
    /// <summary>The validity of a free-plugin licence (licence kind free) and its offline grace (the paid licences' grace).</summary>
    public int FreePluginLicenseDays { get; set; } = 14;
    public int FreePluginGraceDays { get; set; } = 7;
    /// <summary>A cloud without the free-plugin licence endpoint (an older deployment): <c>404</c>.</summary>
    public bool NoFreePluginLicenses { get; set; }
    /// <summary>The kind of each installation's free licence record (<c>plugin|instance</c> → personal or free).</summary>
    public Dictionary<string, string> FreeKinds { get; } = new(StringComparer.Ordinal);
    /// <summary>Plugins whose free licence was withdrawn (<c>plugin-became-paid</c>).</summary>
    public HashSet<string> BecamePaid { get; } = new(StringComparer.Ordinal);

    /// <summary>The catalog's <c>licensingModel</c> per plugin id (licensing settings per plugin, 2026-12-11); a plugin without one has none, like an older cloud.</summary>
    public Dictionary<string, object> LicensingModels { get; } = new(StringComparer.Ordinal);
    /// <summary>Paid plugins with a free basic level: the free licence (edition Free) carries these features only (catalog <c>freeLicense.features</c>).</summary>
    public Dictionary<string, string[]> BasicLevels { get; } = new(StringComparer.Ordinal);

    /// <summary>Plugins that also list a paid Personal price (<c>edition: Personal</c>).</summary>
    public HashSet<string> PersonalPrices { get; } = new(StringComparer.Ordinal);
    /// <summary>The next free-licence request asks for the yearly re-confirmation (until confirmed with the current terms).</summary>
    public bool RequireReconfirm { get; set; }
    /// <summary>The next answers of the device token endpoint, before the approval state (for example <c>slow_down</c>).</summary>
    public Queue<string> ScriptedTokenErrors { get; } = new();
    /// <summary>Signs the catalog with this key instead of <see cref="Key"/> (a key the client must not trust).</summary>
    public PublisherKeyPair? CatalogKeyOverride { get; set; }
    public bool Tester { get; set; }
    public bool MalformedPublicCatalog { get; set; }
    public bool TamperCatalog { get; set; }
    public List<Plugin> Plugins { get; } = [];
    /// <summary>The account's licences (GET /api/v1/licenses).</summary>
    public List<byte[]> AccountLicenses { get; } = [];
    /// <summary>
    /// The packages the store sells (plugin id → .cipkg bytes): the catalog lists their size and SHA-256, a download session
    /// (<c>POST /api/v1/downloads/sessions</c>, artifact <c>art_{plugin id}</c>) hands out storage links in parts of <see cref="PartSize"/> bytes.
    /// </summary>
    public Dictionary<string, byte[]> Packages { get; } = new(StringComparer.Ordinal);
    public int PartSize { get; set; } = 64 * 1024;
    /// <summary>The account may not download these plugins (<c>not-entitled</c>).</summary>
    public HashSet<string> NotEntitled { get; } = new(StringComparer.Ordinal);
    /// <summary>The storage serves modified bytes (the client must refuse them).</summary>
    public bool TamperDownloads { get; set; }

    /// <summary>The in-app purchases in the order they were started.</summary>
    public List<Purchase> Purchases { get; } = [];
    /// <summary>The licence key of every paid purchase (key → e-mail used at checkout), for the licence-key recovery.</summary>
    public Dictionary<string, string> LicenceKeys { get; } = new(StringComparer.Ordinal);

    /// <summary>Simulates the payment of the newest purchase in Stripe Checkout: the account gets the licence (seats, user seats) and a licence key.</summary>
    public string CompletePurchase(int days = 30)
    {
        lock (gate)
        {
            var index = Purchases.FindLastIndex(p => !p.Paid);
            var purchase = Purchases[index];
            var license = IssueAccountLicense(purchase.PluginId, purchase.Edition == LicenseEditions.Personal ? LicenseEditions.PersonalPlus : purchase.Edition, purchase.Seats, days,
                userSeats: purchase.UserSeats);
            var subscription = LicenseVerifier.Peek(license).Payload!.Subscription;
            Purchases[index] = purchase with { Paid = true, SubscriptionId = subscription };
            if (BillingPeriods) Billing[subscription] = ("month", PeriodOf(purchase.PlanId), true);
            var key = "CIK-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
            LicenceKeys[key] = purchase.Email ?? AccountEmail;
            lastLicenceKey = key;
            return key;
        }
    }

    private string? lastLicenceKey;

    // ------------------------------------------------------------------------------------------------ downloads (contract §11)

    public const string StorageOrigin = "https://storage.example.test";

    /// <summary>A private artifact: its content is split into parts of <see cref="PartSize"/> bytes.</summary>
    public sealed record Artifact(string Id, string PluginId, string Kind, string Version, byte[] Content, int PartSize, string Status = "live");

    private sealed record DownloadSession(string Id, string Key, string ArtifactId, DateTimeOffset CreatedAt);

    public List<Artifact> Artifacts { get; } = [];

    /// <summary>The explicit <see cref="Artifacts"/> and the packages of <see cref="Packages"/> (<c>art_{plugin id}</c>, in parts of <see cref="PartSize"/> bytes).</summary>
    private IEnumerable<Artifact> AllArtifacts() =>
        Artifacts.Concat(Plugins.Where(p => Packages.ContainsKey(p.Id) && Artifacts.All(a => a.Id != "art_" + p.Id))
            .Select(p => new Artifact("art_" + p.Id, p.Id, "plugin-package", p.PackageVersion ?? HostVersion, Packages[p.Id], PartSize)));

    private Artifact? ArtifactOf(string? id) => AllArtifacts().FirstOrDefault(a => a.Id == id);
    public long QuotaBytes { get; set; } = 10_000_000;
    public long UsedBytes { get; set; }
    public long CreditBytes { get; set; }
    /// <summary>How long a presigned part link is valid.</summary>
    public TimeSpan LinkLifetime { get; set; } = TimeSpan.FromMinutes(10);
    /// <summary>The next part download breaks after this many bytes (a dropped connection; -1: never).</summary>
    public int BreakNextPartAfter { get; set; } = -1;
    /// <summary>The first download of every part answers 403 (an expired presigned link): the client renews the links.</summary>
    public bool RefuseFirstLinkUse { get; set; }
    /// <summary>Sessions created (charged) and links renewed.</summary>
    public int SessionsCreated { get; private set; }
    public int LinksRenewed { get; private set; }
    public List<string> RangeRequests { get; } = [];
    private readonly Dictionary<string, DownloadSession> sessions = new(StringComparer.Ordinal);
    private readonly HashSet<string> usedLinks = new(StringComparer.Ordinal);

    /// <summary>The owner turned automatic refunds on: a request inside the window is refunded at once (200 refunded).</summary>
    public bool AutomaticRefunds { get; set; }
    /// <summary>Refund requests per subscription id.</summary>
    public Dictionary<string, string> Refunds { get; } = new(StringComparer.Ordinal);

    public void ApproveLink() => approval = 1;
    public void DenyLink() => approval = -1;

    public int ActiveSeats(string subscription) { lock (gate) return holders.Count(h => h.Subscription == subscription && h.Active); }

    /// <summary>Issues a licence of the account (Professional, Business, ...) with online activation against this cloud.</summary>
    public byte[] IssueAccountLicense(string pluginId, string edition = LicenseEditions.Professional, int seats = 1, int days = 30, string? subscriptionId = null,
        int graceDays = 7, string? previousLicenseId = null, int? userSeats = null, DateTimeOffset? issuedAt = null)
    {
        var subscription = subscriptionId ?? "SUB-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6));
        var at = issuedAt ?? Now.AddMinutes(-1);
        var license = Issue(new LicensePayload
        {
            FormatVersion = 2, LicenseId = "LIC-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)), PluginIds = [pluginId], Customer = new LicenseCustomer(AccountEmail),
            Licensee = AccountEmail, IssuedAt = at, ExpiresAt = at.AddDays(days), GraceDays = graceDays, Features = [pluginId], Edition = edition,
            Seats = new LicenseSeats { Count = seats }, SubscriptionId = subscription, PreviousLicenseId = previousLicenseId, UserSeats = userSeats,
        });
        AccountLicenses.RemoveAll(l => LicenseVerifier.Peek(l).Payload!.Subscription == subscription);
        AccountLicenses.Add(license);
        return license;
    }

    private byte[] Issue(LicensePayload payload)
    {
        LicenseHardwarePolicy policy;
        lock (gate)
        {
            if (!hardware.TryGetValue(payload.Subscription, out policy!))
                hardware[payload.Subscription] = policy = LicenseHardwarePolicy.Create(iterations: LicenseHardwarePolicy.MinIterations);
        }
        var file = LicenseIssuer.Issue(payload with { ServiceUrl = ServiceUrl, Hardware = policy }, Key.PrivateKeyPem);
        lock (gate) issuedExpiry[payload.LicenseId] = payload.ExpiresAt?.AddDays(payload.GraceDays) ?? Now.AddYears(1);
        return file;
    }

    // ------------------------------------------------------------------------------------------------ HTTP

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
        if (request.Content?.Headers.ContentType is { } type) headers["Content-Type"] = type.ToString();
        var uri = request.RequestUri!;
        lock (gate) Calls.Add(new Call(request.Method.Method, uri.AbsolutePath, uri.Query, headers, body));
        if (Offline) throw new HttpRequestException("No such host is known. (cloud.example.test:443)");
        if (uri.Scheme != Uri.UriSchemeHttps) return Problem(400, "request-invalid", "HTTPS only.");
        if (uri.Host == new Uri(StorageOrigin).Host) lock (gate) return Storage(uri, request.Headers.Range);
        var path = uri.AbsolutePath;
        var method = request.Method.Method;
        var authorized = headers.TryGetValue("Authorization", out var auth) && auth == "Bearer " + Token;
        lock (gate)
        {
            return (method, path) switch
            {
                ("GET", "/api/v1/status") => Json(With(new
                {
                    salesOpen = SalesOpen, trialsOpen = TrialsOpen, signupOpen = true, deployment = Deployment, accountMode = AccountMode, catalogSource = "local", licenseProtocol = "1",
                    deviceFlow = AccountMode == "accounts", purchaseNeedsAccount = AccountMode == "accounts", freeLicenseNeedsAccount = false,
                }, ("managedPayments", ManagedPayments), ("pricesExcludeTax", PricesExcludeTax))),
                ("POST", "/api/v1/device/code") => DeviceCode(body),
                ("POST", "/api/v1/device/token") => DeviceToken(body),
                ("DELETE", "/api/v1/me") => authorized ? new HttpResponseMessage(HttpStatusCode.NoContent) : Problem(401, "unauthorized", "Unknown token."),
                ("GET", "/api/v1/documents") => Json(new
                {
                    documents = TermsPublished
                        ? new[] { new { kind = "licence-terms", version = TermsVersion, title = "Licence terms", sha256 = new string('a', 64), url = Origin + "/documents/licence-terms/" + TermsVersion } }
                        : [],
                }),
                ("GET", "/api/v1/device-policy") => Json(new { salt = "device-salt-0123456789", iterations = 100_000, match = 2, derivation = "pbkdf2-sha256" }),
                ("GET", _) when this.imageFiles.TryGetValue(path, out var png) => Raw(png, type: "image/png"),
                ("GET", _) when path == $"/catalog/v1/hosts/{HostVersion}/index.json" => CatalogResponse(CatalogIndex(authorized && Tester), authorized && Tester),
                ("GET", _) when path == $"/catalog/v1/hosts/{HostVersion}/index.json.sig" => CatalogResponse(CatalogSignature(authorized && Tester), authorized && Tester),
                ("GET", _) when path.StartsWith("/catalog/v1/hosts/", StringComparison.Ordinal) => Problem(404, "not-found", "No catalog for this version."),
                ("POST", "/api/v1/free-licenses") => FreeLicense(body, authorized),
                ("POST", "/api/v1/free-plugin-licenses") when !NoFreePluginLicenses => FreePluginLicense(body, authorized),
                ("GET", "/api/v1/trials/policy") => TrialPolicy(uri.Query),
                ("POST", "/api/v1/trials") => Trial(body, authorized),
                ("GET" or "POST", "/api/v1/licenses") => authorized ? Json(new { licenses = LicensesJson() }) : Problem(401, "unauthorized", "An instance token is required."),
                ("GET", _) when path.StartsWith("/api/v1/subscriptions/", StringComparison.Ordinal) && path.EndsWith("/seats", StringComparison.Ordinal) =>
                    authorized ? Seats(path.Split('/')[4]) : Problem(401, "unauthorized", "An instance token is required."),
                ("POST", "/api/v1/purchases") => PurchaseStart(body, authorized),
                ("POST", "/api/v1/purchases/token") => PurchaseToken(body),
                ("POST", "/api/v1/instances/recover") => Recover(body),
                ("POST", "/api/v1/instances/devices") => authorized ? DevicesReport(body) : Problem(401, "unauthorized", "An instance token is required."),
                ("POST", "/api/v1/instances/devices/ack") => authorized ? DevicesAck(body) : Problem(401, "unauthorized", "An instance token is required."),
                ("GET", "/api/v1/catalog/new") => NewPlugins(uri.Query),
                ("GET", "/api/v1/artifacts") => Json(new
                {
                    artifacts = AllArtifacts().Where(a => authorized && Tester || MalformedPublicCatalog || a.Status != "test" && !Plugins.Any(p => p.Id == a.PluginId && p.State == "test")).Where(a => a.PluginId == Query(uri.Query, "pluginId") && (a.Kind != "plugin-package" || a.Version == Query(uri.Query, "hostVersion"))
                                                     && (Query(uri.Query, "kind") is not { } k || a.Kind == k))
                        .Select(a => new { id = a.Id, version = a.Version, kind = a.Kind, status = a.Status, access = "licensed", total_bytes = (long)a.Content.Length, os = (string?)null, arch = (string?)null,
                            release_notes = "Notes.", published_at = CatalogGeneratedAt }),
                }),
                ("GET", "/api/v1/downloads/quota") => authorized
                    ? Json(new
                    {
                        quotas = new[] { new { subscriptionId = "SUB-1", cycleStart = Now.AddDays(-10), cycleEnd = Now.AddDays(20), quotaBytes = QuotaBytes, usedBytes = UsedBytes, creditBytes = CreditBytes, creditUsedBytes = 0L } },
                        topUps = TopUps(),
                    })
                    : Problem(401, "unauthorized", "An instance token is required."),
                ("POST", "/api/v1/downloads/sessions") => authorized ? StartSession(body, headers) : Problem(401, "unauthorized", "An instance token is required."),
                ("POST", _) when path.StartsWith("/api/v1/downloads/sessions/", StringComparison.Ordinal) && path.EndsWith("/links", StringComparison.Ordinal) =>
                    authorized ? RenewLinks(path.Split('/')[5]) : Problem(401, "unauthorized", "An instance token is required."),
                ("POST", "/api/v1/refunds") => authorized ? Refund(body) : Problem(401, "unauthorized", "An instance token is required."),
                ("GET", "/api/v1/account/favourites") when FavouritesSupported => authorized
                    ? Json(new { favourites = Favourites.Select(f => new { pluginId = f.PluginId, favourite = f.Favourite, changedAt = f.ChangedAt }) })
                    : Problem(401, "unauthorized", "An instance token is required."),
                ("PUT", "/api/v1/account/favourites") when FavouritesSupported => authorized ? PutFavourites(body) : Problem(401, "unauthorized", "An instance token is required."),
                ("POST", "/license/v1/activations") => Activate(body, headers),
                ("POST", "/license/v1/deactivations") => Deactivate(body),
                _ => Problem(404, "not-found", $"{method} {path} is not part of the fake cloud."),
            };
        }
    }

    private object[] LicensesJson() =>
        AccountLicenses.Select(l => LicenseVerifier.Peek(l).Payload!).Zip(AccountLicenses).Select(x =>
        {
            var node = JsonSerializer.SerializeToNode(new
            {
                licenseId = x.First.LicenseId, subscriptionId = x.First.Subscription, pluginIds = x.First.CoveredPluginIds, trial = x.First.IsTrial,
                issuedAt = x.First.IssuedAt, expiresAt = x.First.ExpiresAt, status = "active", file = Convert.ToBase64String(x.Second),
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.AsObject();
            if (Billing.TryGetValue(x.First.Subscription, out var b))
            {
                node["interval"] = b.Interval;
                node["intervalCount"] = b.Count;
                node["renews"] = b.Renews;
                node["renewsAt"] = b.Renews ? x.First.ExpiresAt : null;
            }
            return (object)node;
        }).ToArray();

    /// <summary>The months of a plan of the fake catalog (<c>price_pro3_</c>, <c>price_biz3_</c> = 3, <c>price_biz6_</c> = 6, else 1).</summary>
    private static int PeriodOf(string? planId) =>
        planId is null ? 1 : planId.StartsWith("price_biz6_", StringComparison.Ordinal) ? 6 : planId.StartsWith("price_pro3_", StringComparison.Ordinal) || planId.StartsWith("price_biz3_", StringComparison.Ordinal) ? 3 : 1;

    // ------------------------------------------------------------------------------------------------ purchases and the licence-key recovery

    private HttpResponseMessage PurchaseStart(byte[] body, bool authorized)
    {
        if (AccountMode == "accounts" && !authorized) return Problem(401, "account-required", "Paid plugins need a ContextIndex Cloud account: link this instance first.");
        if (!SalesOpen) return Problem(403, "sales-closed", "Purchases are not available.");
        var json = JsonNode.Parse(body)!;
        var planId = json["planId"]?.GetValue<string>() ?? "";
        var plugin = Plugins.FirstOrDefault(p => planId == "price_pro_" + p.Id || planId == "price_biz_" + p.Id
            || (PersonalPrices.Contains(p.Id) && planId == "price_personal_" + p.Id)
            || (BillingPeriods && (planId == "price_pro3_" + p.Id || planId == "price_biz3_" + p.Id || planId == "price_biz6_" + p.Id)));
        if (plugin is null || !plugin.ForSale || plugin.State != "active") return Problem(404, "plan-unavailable", "Unknown plan.");
        var edition = planId.StartsWith("price_pro", StringComparison.Ordinal) ? LicenseEditions.Professional
            : planId.StartsWith("price_personal_", StringComparison.Ordinal) ? LicenseEditions.Personal : LicenseEditions.Business;
        // Like the cloud: the licence of a bought Personal edition carries the edition Personal Plus (a paid licence on every host).
        var seats = json["seats"]?.GetValue<int>() ?? 1;
        if (edition is LicenseEditions.Professional or LicenseEditions.Personal && seats != 1) return Problem(400, "professional-seat-limit", "Professional has one seat.");
        if (edition == LicenseEditions.Personal && json["nonCommercialUse"]?.GetValue<bool>() != true)
            return Problem(409, "non-commercial-use-not-confirmed", "Confirm that you buy the Personal licence for your own non-commercial use as one person.");
        var userSeats = json["userSeats"]?.GetValue<int?>();
        if (plugin.Licensing == "device+users" && userSeats is null) return Problem(400, "user-seats-required", "The number of users is required.");
        var instanceId = json["instanceId"]?.GetValue<string>();
        var already = instanceId is not null && holders.Any(h => h.Active && h.InstanceId == instanceId && PluginsOf(h.Subscription).Contains(plugin.Id));
        var id = "pur_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6));
        var poll = "pt_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        Purchases.Add(new Purchase(id, poll, plugin.Id, edition, seats, userSeats, json["email"]?.GetValue<string>(), json["currency"]?.GetValue<string>(), instanceId, already,
            PlanId: planId));
        return Json(new { purchase_id = id, poll_token = poll, checkout_url = "https://checkout.example.test/c/" + id, interval = 1, expires_in = 86400, deviceAlreadyLicensed = already }, 201);
    }

    private HttpResponseMessage PurchaseToken(byte[] body)
    {
        var poll = JsonNode.Parse(body)?["poll_token"]?.GetValue<string>();
        var index = Purchases.FindIndex(p => p.PollToken == poll);
        if (index < 0) return OAuth(400, "invalid_grant", "Unknown poll token.");
        var purchase = Purchases[index];
        if (purchase.Consumed) return OAuth(400, "invalid_grant", "Already consumed.");
        if (!purchase.Paid) return OAuth(400, "authorization_pending", "Waiting for the payment.");
        Purchases[index] = purchase with { Consumed = true };
        return Json(new
        {
            access_token = Token, token_type = "Bearer", instance = new { id = "ins_123", name = "ContextIndex test" },
            licence_key = lastLicenceKey, licenses = LicensesJson(),
        });
    }

    private HttpResponseMessage Recover(byte[] body)
    {
        var json = JsonNode.Parse(body)!;
        var key = json["licenceKey"]?.GetValue<string>() ?? "";
        var email = json["email"]?.GetValue<string>() ?? "";
        if (!LicenceKeys.TryGetValue(key, out var owner) || !string.Equals(owner, email, StringComparison.OrdinalIgnoreCase))
            return Problem(404, "licence-key-unknown", "No licence matches this key and e-mail address.");
        return Json(new { access_token = Token, token_type = "Bearer", instance = new { id = "ins_123", name = json["instanceName"]?.GetValue<string>() }, licenses = LicensesJson() }, 201);
    }

    /// <summary>Every device report this server sent (beta.9: the cloud dashboard's client agent devices), newest last.</summary>
    public List<JsonNode> ReceivedDeviceReports { get; } = [];
    /// <summary>The actions (rename, revoke) the fake cloud hands back on the next device report; the test fills this in.</summary>
    public List<object> PendingDeviceActions { get; set; } = [];
    /// <summary>Every ack this server sent for a queued device action.</summary>
    public List<(string ActionId, string Result, string? Detail)> DeviceAckResults { get; } = [];

    private HttpResponseMessage DevicesReport(byte[] body)
    {
        var json = JsonNode.Parse(body)!;
        ReceivedDeviceReports.Add(json["devices"]!.DeepClone());
        return Json(new { actions = PendingDeviceActions });
    }

    private HttpResponseMessage DevicesAck(byte[] body)
    {
        var json = JsonNode.Parse(body)!;
        foreach (var r in json["results"]?.AsArray() ?? [])
            DeviceAckResults.Add((r!["actionId"]!.GetValue<string>(), r["result"]!.GetValue<string>(), r["detail"]?.GetValue<string>()));
        return Json(new { ok = true });
    }

    private static string? Query(string query, string name) =>
        query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)).Where(p => p[0] == name)
            .Select(p => Uri.UnescapeDataString(p.Length > 1 ? p[1] : "")).FirstOrDefault();

    private object[] TopUps() =>
        [With(new { planId = "topup_10gb", name = "10 GB download credit", bytes = 10_000_000_000L, amount = 500L, currency = "chf",
               amounts = new Dictionary<string, long> { ["chf"] = 500, ["usd"] = 550 }, buyUrl = Origin + "/buy/topup_10gb" }, ("taxExclusive", TaxExclusive))];

    /// <summary><paramref name="value"/> with the optional members that are set (a member left out stands for an older cloud).</summary>
    private static JsonObject With(object value, params (string Name, bool? Value)[] optional)
    {
        var node = JsonSerializer.SerializeToNode(value, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.AsObject();
        foreach (var (name, set) in optional)
            if (set is { } flag) node[name] = flag;
        return node;
    }

    private HttpResponseMessage StartSession(byte[] body, IReadOnlyDictionary<string, string> headers)
    {
        var key = headers.GetValueOrDefault("Idempotency-Key") ?? "";
        if (key.Length < 8) return Problem(400, "request-invalid", "Idempotency-Key is required.");
        if (headers.GetValueOrDefault("ContextIndex-Version") is not { } version) return Problem(400, "host-version-required", "The host version is required.");
        var artifactId = JsonNode.Parse(body)?["artifactId"]?.GetValue<string>();
        var artifact = ArtifactOf(artifactId);
        if (artifact is null) return Problem(404, "artifact-unknown", "Unknown download.");
        if (artifact.Kind == "plugin-package" && artifact.Version != version)
            return Problem(409, "version-mismatch", "Another version.", new { packageVersion = artifact.Version, hostVersion = version });
        if (NotEntitled.Contains(artifact.PluginId)) return Problem(403, "not-entitled", "No licence allows this download.");
        if (sessions.Values.FirstOrDefault(x => x.Key == key) is { } same) return SessionAnswer(same, artifact, 200, 0, 0);
        var size = (long)artifact.Content.Length;
        var fromQuota = Math.Min(size, Math.Max(0, QuotaBytes - UsedBytes));
        var fromCredit = size - fromQuota;
        if (fromCredit > CreditBytes)
            return Problem(402, "quota-exceeded", "The download quota is used up.", new
            {
                kind = artifact.Kind, quotaBytes = QuotaBytes, usedBytes = UsedBytes, creditBytes = CreditBytes, neededBytes = size, cycleEnd = Now.AddDays(20), topUps = TopUps(),
            });
        UsedBytes += fromQuota;
        CreditBytes -= fromCredit;
        SessionsCreated++;
        var session = new DownloadSession("dls_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)), key, artifact.Id, Now);
        sessions[session.Id] = session;
        return SessionAnswer(session, artifact, 201, fromQuota, fromCredit);
    }

    private HttpResponseMessage RenewLinks(string sessionId)
    {
        if (!sessions.TryGetValue(sessionId, out var session)) return Problem(404, "not-found", "Unknown session.");
        if (Now - session.CreatedAt > TimeSpan.FromHours(72)) return Problem(410, "session-expired", "The session expired.");
        LinksRenewed++;
        return SessionAnswer(session, ArtifactOf(session.ArtifactId)!, 200, 0, 0);
    }

    private HttpResponseMessage SessionAnswer(DownloadSession session, Artifact artifact, int status, long cycle, long credit)
    {
        var expires = Now + LinkLifetime;
        var parts = Parts(artifact).Select((p, i) => new
        {
            index = i, size = (long)p.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(p)),
            url = $"{StorageOrigin}/s/{session.Id}/{i}?exp={expires.ToUnixTimeSeconds()}&sig={Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6))}", expiresAt = expires,
        }).ToList();
        return Json(new
        {
            sessionId = session.Id, artifactId = artifact.Id, authorizedBytes = (long)artifact.Content.Length, charged = new { cycleBytes = cycle, creditBytes = credit },
            expiresAt = session.CreatedAt.AddHours(72), parts,
        }, status);
    }

    private static List<byte[]> Parts(Artifact artifact) =>
        Enumerable.Range(0, (artifact.Content.Length + artifact.PartSize - 1) / artifact.PartSize)
            .Select(i => artifact.Content.Skip(i * artifact.PartSize).Take(artifact.PartSize).ToArray()).ToList();

    private HttpResponseMessage Storage(Uri uri, RangeHeaderValue? range)
    {
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length != 3 || !sessions.TryGetValue(segments[1], out var session)) return new HttpResponseMessage(HttpStatusCode.NotFound);
        if (long.TryParse(Query(uri.Query, "exp"), out var exp) && DateTimeOffset.FromUnixTimeSeconds(exp) < Now) return new HttpResponseMessage(HttpStatusCode.Forbidden);
        if (RefuseFirstLinkUse && usedLinks.Add(segments[1] + "/" + segments[2])) return new HttpResponseMessage(HttpStatusCode.Forbidden);
        var part = Parts(ArtifactOf(session.ArtifactId)!)[int.Parse(segments[2], System.Globalization.CultureInfo.InvariantCulture)];
        var from = range?.Ranges.FirstOrDefault()?.From ?? 0;
        if (range is not null) RangeRequests.Add($"{segments[2]}:{from}-");
        if (from >= part.Length) return new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable);
        var bytes = part[(int)from..];
        if (TamperDownloads && bytes.Length > 0) bytes[^1] ^= 0xFF;
        Stream stream = new MemoryStream(bytes);
        if (BreakNextPartAfter >= 0)
        {
            stream = new BreakingStream(bytes, BreakNextPartAfter);
            BreakNextPartAfter = -1;
        }
        return new HttpResponseMessage(range is null ? HttpStatusCode.OK : HttpStatusCode.PartialContent) { Content = new StreamContent(stream) };
    }

    /// <summary>A response body that drops the connection after some bytes.</summary>
    private sealed class BreakingStream(byte[] data, int breakAfter) : MemoryStream(data)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (Position >= breakAfter) throw new IOException("The connection was reset.");
            return base.Read(buffer, offset, (int)Math.Min(count, breakAfter - Position));
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position >= breakAfter) throw new IOException("The connection was reset.");
            return base.ReadAsync(buffer[..(int)Math.Min(buffer.Length, breakAfter - Position)], cancellationToken);
        }
    }

    private HttpResponseMessage Refund(byte[] body)
    {
        var subscription = JsonNode.Parse(body)?["subscriptionId"]?.GetValue<string>() ?? "";
        var license = AccountLicenses.Select(l => LicenseVerifier.Peek(l).Payload!).Where(p => p.Subscription == subscription).MinBy(p => p.IssuedAt);
        if (license is null) return Problem(404, "refund-unavailable", "Unknown subscription.");
        if (Refunds.ContainsKey(subscription)) return Problem(409, "refund-already-requested", "A refund was already requested.");
        var windowEnds = license.IssuedAt.AddDays(3);
        var within = Now <= windowEnds;
        var id = "ref_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6));
        var refunded = AutomaticRefunds && within;
        Refunds[subscription] = refunded ? "refunded" : "pending-review";
        if (refunded) AccountLicenses.RemoveAll(l => LicenseVerifier.Peek(l).Payload!.Subscription == subscription);
        return refunded
            ? Json(new { refundId = id, status = "refunded", withinWindow = true, windowEndsAt = windowEnds })
            : Json(new { refundId = id, status = "pending-review", withinWindow = within, windowEndsAt = windowEnds, reviewId = "rev_" + id[4..] }, 202);
    }

    // ------------------------------------------------------------------------------------------------ device flow

    private HttpResponseMessage DeviceCode(byte[] body)
    {
        var form = Form(body);
        if (AccountMode != "accounts") return OAuth(400, "unsupported_grant_type", "Account linking is not enabled.");
        if (!form.ContainsKey("instance_name") || !form.ContainsKey("instance_id")) return OAuth(400, "invalid_request", "instance_name and instance_id are required.");
        deviceCode = "dc_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        approval = 0;
        return Json(new
        {
            device_code = deviceCode, user_code = "BCDF-GHJK", verification_uri = Origin + "/device", verification_uri_complete = Origin + "/device?code=BCDF-GHJK",
            expires_in = 900, interval = 1,
        });
    }

    private HttpResponseMessage DeviceToken(byte[] body)
    {
        var form = Form(body);
        if (form.GetValueOrDefault("grant_type") != "urn:ietf:params:oauth:grant-type:device_code") return OAuth(400, "unsupported_grant_type", "Wrong grant type.");
        if (deviceCode is null || form.GetValueOrDefault("device_code") != deviceCode) return OAuth(400, "invalid_grant", "Unknown device code.");
        if (ScriptedTokenErrors.TryDequeue(out var scripted)) return OAuth(400, scripted, "Scripted.", scripted == "slow_down" ? new { interval = 2 } : null);
        return approval switch
        {
            0 => OAuth(400, "authorization_pending", "Waiting for the approval."),
            -1 => OAuth(400, "access_denied", "The user refused."),
            _ => ConsumeDeviceCode(),
        };
    }

    private HttpResponseMessage ConsumeDeviceCode()
    {
        deviceCode = null;
        return Json(new
        {
            access_token = Token, token_type = "Bearer", scope = "licenses trials downloads purchases devices",
            instance = new { id = "ins_123", name = InstanceName }, account = new { email = AccountEmail },
        });
    }

    // ------------------------------------------------------------------------------------------------ catalog

    private DateTimeOffset PublishedAtOf(Plugin p) => p.PublishedAt ?? CatalogGeneratedAt.AddDays(-10);

    /// <summary><c>GET /api/v1/catalog/new?since=</c>: the active plugins published after <c>since</c> (the notification <c>plugin.new</c>).</summary>
    private HttpResponseMessage NewPlugins(string query)
    {
        if (!DateTimeOffset.TryParse(Query(query, "since"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var since))
            return Problem(400, "request-invalid", "since must be an ISO 8601 time.");
        return Json(new
        {
            since,
            plugins = Plugins.Where(p => p.State == "active" && PublishedAtOf(p) > since)
                .Select(p => new { id = p.Id, name = p.Name, version = HostVersion, description = p.Description ?? p.Name + " for tests.", state = p.State, publishedAt = PublishedAtOf(p) }),
        });
    }

    public byte[] CatalogIndex(bool tester = false)
    {
        var index = new
        {
            format = "contextindex-plugin-catalog", formatVersion = 1, version = "20261127T120000Z", hostVersion = HostVersion, deployment = Deployment ?? "production", generatedAt = CatalogGeneratedAt,
            commerce = new { salesOpen = SalesOpen, trialsOpen = TrialsOpen, signupOpen = true },
            plugins = Plugins.Where(p => tester || MalformedPublicCatalog || p.State != "test").Select(p => new
            {
                id = p.Id, name = p.Name, version = p.PackageVersion ?? HostVersion, description = p.Description ?? p.Name + " for tests.", publisher = "ContextIndex", url = (string?)null, download = (string?)null,
                sha256 = new string('b', 64), capabilities = p.Capabilities ?? ["analyzers"], pluginApi = "1.5", hostMinVersion = (string?)null, premium = p.Premium,
                storeCategory = p.StoreCategory,
                state = p.State, audience = p.Audience, licensing = p.Licensing, category = p.Category, forSale = p.ForSale && SalesOpen, publishedAt = PublishedAtOf(p),
                trial = new { available = p.TrialDays is not null && TrialsOpen && p.State == "active", days = p.TrialDays },
                personal = new { available = p.Personal && !BecamePaid.Contains(p.Id) && p.State == "active", nonCommercialOnly = true, licenseDays = FreeLicenseDays },
                freeLicense = NoFreePluginLicenses ? null : (object)new { available = (p.FreePlugin || BasicLevels.ContainsKey(p.Id)) && !BecamePaid.Contains(p.Id) && p.State == "active", commercialUse = true, licenseDays = FreePluginLicenseDays, graceDays = FreePluginGraceDays, features = BasicLevels.GetValueOrDefault(p.Id) },
                compatibility = p.Os is null ? (object)new { } : new { os = new[] { p.Os } },
                prices = new[]
                {
                    new { planId = "price_pro_" + p.Id, name = p.Name + " Professional", edition = "Professional", audience = "professional", lookupKey = "x.professional.monthly",
                          seatType = "device", kind = "subscription", interval = "month", amount = 900L, currency = "chf",
                          amounts = new Dictionary<string, long> { ["chf"] = 900, ["usd"] = 1000 }, seats = 1, maxQuantity = 1 },
                    new { planId = "price_biz_" + p.Id, name = p.Name + " Business", edition = "Business", audience = "business", lookupKey = "x.business.monthly",
                          seatType = "device", kind = "subscription", interval = "month", amount = 1900L, currency = "chf",
                          amounts = new Dictionary<string, long> { ["chf"] = 1900, ["usd"] = 2100 }, seats = 1, maxQuantity = 100 },
                }.Where(_ => p.Premium).ToArray(),
                teaser = p.Teaser,
                screenshots = p.Screenshots,
                versions = p.Versions,
                minimumVersion = p.MinimumVersion,
                storeUrl = Origin + "/store/" + p.Id,
                package = Packages.TryGetValue(p.Id, out var bytes)
                    ? (object)new { artifactId = "art_" + p.Id, status = "live", version = p.PackageVersion ?? HostVersion, sizeBytes = (long)bytes.Length, parts = PartsOf(bytes).Select(x => new { size = x.Size, sha256 = x.Sha256 }).ToArray() }
                    : new { artifactId = "art_" + p.Id, version = p.PackageVersion ?? HostVersion, sizeBytes = 123456L, parts = new[] { new { size = 123456L, sha256 = new string('b', 64) } } },
            }),
        };
        var node = JsonSerializer.SerializeToNode(index, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        if (BillingPeriods)
            foreach (var plugin in node["plugins"]!.AsArray())
            {
                var id = plugin!["id"]!.GetValue<string>();
                var prices = plugin["prices"]!.AsArray();
                foreach (var monthly in prices) monthly!["intervalCount"] = 1;
                JsonNode Extra(string planId, string edition, string audience, string lookupKey, int count, long chf, long usd, int maxQuantity) => JsonSerializer.SerializeToNode(new
                {
                    planId = planId + id, name = $"{plugin["name"]!.GetValue<string>()} {edition} ({count} months)", edition, audience, lookupKey, seatType = "device", kind = "subscription",
                    interval = "month", intervalCount = count, amount = chf, currency = "chf", amounts = new Dictionary<string, long> { ["chf"] = chf, ["usd"] = usd }, seats = 1, maxQuantity,
                }, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
                prices.Add(Extra("price_pro3_", "Professional", "professional", "x.professional.quarterly", 3, 2500, 2700, 1));
                prices.Add(Extra("price_biz3_", "Business", "business", "x.business.quarterly", 3, 5100, 5600, 100));
                prices.Add(Extra("price_biz6_", "Business", "business", "x.business.halfyearly", 6, 9000, 9900, 100));
            }
        foreach (var plugin in node["plugins"]!.AsArray())
        {
            var id = plugin!["id"]!.GetValue<string>();
            if (LicensingModels.TryGetValue(id, out var model)) plugin["licensingModel"] = JsonSerializer.SerializeToNode(model, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (PersonalPrices.Contains(id))
                plugin["prices"]!.AsArray().Add(JsonSerializer.SerializeToNode(new
                {
                    planId = "price_personal_" + id, name = plugin["name"]!.GetValue<string>() + " Personal", edition = "Personal", audience = "personal", lookupKey = "x.personal.monthly",
                    seatType = "device", kind = "subscription", interval = "month", amount = 300L, currency = "chf", amounts = new Dictionary<string, long> { ["chf"] = 300, ["usd"] = 350 },
                    seats = 1, maxQuantity = 1, trialDays = 7,
                }, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        }
        if (TaxExclusive is { } taxExclusive)
            foreach (var price in node["plugins"]!.AsArray().SelectMany(p => p!["prices"]!.AsArray())) price!["taxExclusive"] = taxExclusive;
        var bytes = Encoding.UTF8.GetBytes(node.ToJsonString());
        return TamperCatalog ? [.. bytes, (byte)' '] : bytes;
    }

    public byte[] CatalogSignature(bool tester = false)
    {
        var index = TamperCatalog ? CatalogIndex(tester)[..^1] : CatalogIndex(tester);
        return PackageSigner.Sign(new Dictionary<string, string> { ["index.json"] = Convert.ToHexStringLower(SHA256.HashData(index)) },
            "contextindex.plugin-catalog", "20261127T120000Z", "ContextIndex", (CatalogKeyOverride ?? Key).PrivateKeyPem);
    }

    // ------------------------------------------------------------------------------------------------ downloads (contract §11)

    private IEnumerable<(int Index, long Size, string Sha256, int Offset)> PartsOf(byte[] bytes)
    {
        for (int offset = 0, index = 0; offset < bytes.Length; offset += PartSize, index++)
        {
            var length = Math.Min(PartSize, bytes.Length - offset);
            yield return (index, length, Convert.ToHexStringLower(SHA256.HashData(bytes.AsSpan(offset, length))), offset);
        }
    }

    // ------------------------------------------------------------------------------------------------ free licences and trials

    /// <summary>Records the request's <c>declaration</c> member (contract §8b) and returns the answer member.</summary>
    private object RecordDeclaration(JsonNode json, string key)
    {
        if (json["declaration"] is JsonObject declared && declared["use"]?.GetValue<string>() is { } use)
            Declarations[key] = (use, declared["termsVersion"]?.GetValue<string>() ?? TermsVersion);
        else if (!Declarations.ContainsKey(key)) Declarations[key] = ("not-stated", null);
        var (recorded, terms) = Declarations[key];
        return new { use = recorded, termsVersion = terms, declaredAt = Now, current = recorded != "not-stated" && terms == TermsVersion, currentTermsVersion = TermsVersion };
    }

    private HttpResponseMessage FreeLicense(byte[] body, bool authorized)
    {
        var json = JsonNode.Parse(body)!;
        var pluginId = json["pluginId"]?.GetValue<string>() ?? "";
        var instanceId = json["instanceId"]?.GetValue<string>() ?? "";
        var plugin = Plugins.FirstOrDefault(p => p.Id == pluginId);
        if (plugin is null) return Problem(404, "plugin-unknown", "Unknown plugin.");
        var key = pluginId + "|" + instanceId.ToLowerInvariant();
        free.TryGetValue(key, out var existing);
        if (BecamePaid.Contains(pluginId))
            return Problem(409, "plugin-became-paid", "The plugin is paid now.", new { storeUrl = Origin + "/store/" + pluginId, promotionCode = "WELCOME20" });
        var confirmed = json["nonCommercial"]?.GetValue<bool>() == true;
        var terms = json["termsVersion"]?.GetValue<string>();
        if (!confirmed) return Problem(409, "non-commercial-confirmation-required", "Confirm the non-commercial use.", new { termsVersion = TermsVersion, termsUrl = Origin + "/t", reconfirm = false });
        if (terms != TermsVersion) return Problem(409, "terms-outdated", "The licence terms changed.", new { termsVersion = TermsVersion, termsUrl = Origin + "/t" });
        if (RequireReconfirm)
        {
            RequireReconfirm = false;
            return Problem(409, "non-commercial-confirmation-required", "Confirm again (yearly).", new { termsVersion = TermsVersion, termsUrl = Origin + "/t", reconfirm = true });
        }
        var now = Now;
        var subscription = existing?.Subscription ?? "SUB-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6));
        var record = existing is null || existing.ReconfirmAfter <= now
            ? new Free(subscription, now, TermsVersion, now.AddYears(1), LicenseHardwarePolicy.Create(iterations: LicenseHardwarePolicy.MinIterations), 0)
            : existing;
        record = record with { Issued = record.Issued + 1 };
        free[key] = record;
        FreeKinds[key] = "personal";
        hardware[subscription] = record.Hardware;
        var license = Issue(new LicensePayload
        {
            FormatVersion = 2, LicenseId = "LIC-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)), PluginIds = [pluginId],
            Customer = new LicenseCustomer($"installation-{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8))}@{LicenseEditions.AnonymousPersonalDomain}"),
            Licensee = "ContextIndex Personal (non-commercial)", IssuedAt = now.AddSeconds(-5), ExpiresAt = now.AddDays(FreeLicenseDays), GraceDays = 0, Features = [pluginId],
            Edition = LicenseEditions.Personal, Seats = new LicenseSeats(), SubscriptionId = subscription,
            NonCommercial = new LicenseNonCommercial(record.ConfirmedAt, record.TermsVersion, record.ReconfirmAfter),
        });
        var payload = LicenseVerifier.Peek(license).Payload!;
        return Json(new
        {
            licenseId = payload.LicenseId, subscriptionId = subscription, edition = "Personal", expiresAt = payload.ExpiresAt, renewAfter = now.AddDays(FreeLicenseDays / 2.0),
            renewed = existing is not null,
            nonCommercial = new { confirmedAt = record.ConfirmedAt, termsVersion = record.TermsVersion, reconfirmAfter = record.ReconfirmAfter },
            declaration = RecordDeclaration(json, key),
            renewal = new { automatic = true, needsInternet = true }, file = Convert.ToBase64String(license),
        }, existing is null ? 201 : 200);
    }

    /// <summary>The free-plugin licence (licence kind free): free plugins only, no confirmation, edition Free, commercial use included.</summary>
    private HttpResponseMessage FreePluginLicense(byte[] body, bool authorized)
    {
        var json = JsonNode.Parse(body)!;
        var pluginId = json["pluginId"]?.GetValue<string>() ?? "";
        var instanceId = json["instanceId"]?.GetValue<string>() ?? "";
        var plugin = Plugins.FirstOrDefault(p => p.Id == pluginId);
        if (plugin is null) return Problem(404, "plugin-unavailable", "This plugin is not available.");
        var basic = BasicLevels.GetValueOrDefault(pluginId);
        if (!(plugin.FreePlugin || basic is not null) || BecamePaid.Contains(pluginId))
            return Problem(409, "plugin-became-paid", "The plugin is not free (any more).", new { storeUrl = Origin + "/store/" + pluginId, promotionCode = "WELCOME20" });
        var key = pluginId + "|" + instanceId.ToLowerInvariant();
        free.TryGetValue(key, out var existing);
        var previousKind = existing is null ? null : FreeKinds.GetValueOrDefault(key, "personal");
        var now = Now;
        var subscription = existing?.Subscription ?? "SUB-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6));
        var record = (existing ?? new Free(subscription, now, TermsVersion, now.AddYears(1), LicenseHardwarePolicy.Create(iterations: LicenseHardwarePolicy.MinIterations), 0));
        record = record with { Issued = record.Issued + 1 };
        free[key] = record;
        FreeKinds[key] = "free";
        hardware[subscription] = record.Hardware;
        var license = Issue(new LicensePayload
        {
            FormatVersion = 2, LicenseId = "LIC-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)), PluginIds = [pluginId],
            // Like the real cloud: a linked installation (instance token) gets the licence of its account; without one, the anonymous installation record.
            Customer = new LicenseCustomer(authorized ? AccountEmail : $"installation-{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8))}@{LicenseEditions.AnonymousPersonalDomain}"),
            Licensee = "ContextIndex free plugin", IssuedAt = now.AddSeconds(-5), ExpiresAt = now.AddDays(FreePluginLicenseDays), GraceDays = FreePluginGraceDays,
            Features = basic ?? [pluginId], Edition = LicenseEditions.Free, Seats = new LicenseSeats(), SubscriptionId = subscription,
        });
        var payload = LicenseVerifier.Peek(license).Payload!;
        return Json(new
        {
            licenseId = payload.LicenseId, subscriptionId = subscription, edition = "Free", kind = "free", commercialUse = true, expiresAt = payload.ExpiresAt,
            renewAfter = now.AddDays(FreePluginLicenseDays / 2.0), graceDays = FreePluginGraceDays, renewed = existing is not null, previousKind,
            declaration = RecordDeclaration(json, key), renewal = new { automatic = true, needsInternet = true }, file = Convert.ToBase64String(license),
        }, existing is null ? 201 : 200);
    }

    private HttpResponseMessage TrialPolicy(string query)
    {
        var pluginId = Uri.UnescapeDataString(query.TrimStart('?').Split('&').Select(p => p.Split('=')).Where(p => p[0] == "pluginId").Select(p => p[1]).FirstOrDefault() ?? "");
        var plugin = Plugins.FirstOrDefault(p => p.Id == pluginId);
        if (plugin?.TrialDays is not { } days) return Problem(404, "trial-unavailable", "No trial.");
        return Json(new { pluginId, days, hardware = new { match = 2, salt = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(pluginId))[..16]), iterations = 100_000 } });
    }

    private HttpResponseMessage Trial(byte[] body, bool authorized)
    {
        if (!TrialsOpen) return Problem(403, "trials-closed", "Trials are not available.");
        var json = JsonNode.Parse(body)!;
        var pluginId = json["pluginId"]?.GetValue<string>() ?? "";
        var plugin = Plugins.FirstOrDefault(p => p.Id == pluginId);
        if (plugin?.TrialDays is not { } days) return Problem(404, "trial-unavailable", "No trial.");
        if (!authorized && json["email"]?.GetValue<string>() is not { Length: > 0 }) return Problem(400, "request-invalid", "email or an instance token is required.");
        if (json["machine"] is not JsonObject || json["trialMachine"] is not JsonObject trialMachine) return Problem(400, "hardware-invalid", "Machine hashes are required.");
        var fingerprint = pluginId + "|" + string.Join(",", trialMachine.OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value));
        if (!trials.Add(fingerprint)) return Problem(409, "trial-already-used", "This computer already had a trial of this plugin.");
        var subscription = "SUB-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6));
        var now = Now;
        // With an instance token the trial belongs to the linked account, otherwise to the account of the given e-mail.
        var owner = authorized ? AccountEmail : json["email"]!.GetValue<string>();
        var license = Issue(new LicensePayload
        {
            FormatVersion = 2, LicenseId = "TRIAL-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)), PluginIds = [pluginId], Customer = new LicenseCustomer(owner),
            Licensee = owner, IssuedAt = now.AddSeconds(-5), ExpiresAt = now.AddDays(days), GraceDays = 0, Features = [pluginId], Edition = LicenseEditions.Trial, Trial = true,
            Seats = new LicenseSeats(), SubscriptionId = subscription,
        });
        var payload = LicenseVerifier.Peek(license).Payload!;
        return Json(new { licenseId = payload.LicenseId, subscriptionId = subscription, expiresAt = payload.ExpiresAt, file = Convert.ToBase64String(license) }, 201);
    }

    private HttpResponseMessage Seats(string subscription)
    {
        var license = AccountLicenses.Select(l => LicenseVerifier.Peek(l).Payload!).FirstOrDefault(p => p.Subscription == subscription);
        if (license is null) return Problem(404, "not-found", "Unknown subscription.");
        var seats = Enumerable.Range(1, license.Seats!.Count).Select(n =>
        {
            var holder = holders.FirstOrDefault(h => h.Subscription == subscription && h.Seat == n && h.Active);
            return new { seat = n, free = holder is null, thisInstance = holder is not null, since = holder is null ? (DateTimeOffset?)null : Now.AddDays(-1) };
        });
        return Json(new { subscriptionId = subscription, seats, userSeats = license.UserSeats });
    }

    // ------------------------------------------------------------------------------------------------ licence service (protocol 1)

    private HttpResponseMessage Activate(byte[] body, IReadOnlyDictionary<string, string> headers)
    {
        if (headers.GetValueOrDefault(LicenseServiceProtocol.ProtocolHeader) != LicenseServiceProtocol.Version) return Problem(426, "protocol-unsupported", "Protocol 1.");
        var key = headers.GetValueOrDefault(LicenseServiceProtocol.IdempotencyHeader) ?? "";
        if (answers.TryGetValue(key, out var earlier)) return Raw(earlier);
        var read = SeatFiles.ReadRequest(body);
        if (!read.Valid || read.Payload is not { } r) return Problem(400, "request-invalid", read.Message);
        if (read.Integrity != "installation") return Problem(400, "signature-invalid", "A signed request is required.");
        if (r.Machine is null) return Problem(400, "hardware-invalid", "The machine hashes are required.");
        var subscription = r.SubscriptionId;
        var license = AccountLicenses.Select(l => LicenseVerifier.Peek(l).Payload!).FirstOrDefault(p => p.Subscription == subscription);
        var seatCount = license?.Seats?.Count ?? 1;
        // One seat per plugin per device: another subscription's active seat for the same plugin on this installation.
        var others = holders.Where(h => h.Active && h.InstanceId == r.InstanceId && h.Subscription != subscription).ToList();
        if (others.Count > 0 && r.Purpose == SeatActivationPurposes.Activation && others.Any(h => PluginsOf(h.Subscription).Intersect(r.PluginIds).Any()))
            return Problem(409, "seat-unavailable", $"This device already has an active licence for {r.PluginIds[0]}; use the other seat on another device.");
        var own = holders.FirstOrDefault(h => h.Active && h.Subscription == subscription && h.InstanceId == r.InstanceId);
        int seat;
        if (own is not null)
        {
            seat = own.Seat;
            holders[holders.IndexOf(own)] = own with { Active = false };
        }
        else
        {
            var taken = holders.Where(h => h.Active && h.Subscription == subscription).Select(h => h.Seat).ToHashSet();
            if (r.Seat is { } wanted)
            {
                if (wanted > seatCount || taken.Contains(wanted)) return Problem(409, "seat-reserved", $"Seat {wanted} is active on another installation.");
                seat = wanted;
            }
            else
            {
                seat = Enumerable.Range(1, seatCount).FirstOrDefault(n => !taken.Contains(n));
                if (seat == 0) return Problem(409, "seat-unavailable", "All seats are in use.");
            }
        }
        var expires = license?.ExpiresAt?.AddDays(license.GraceDays) ?? Now.AddDays(FreeLicenseDays);
        var certificate = new SeatCertificate
        {
            CertificateId = "CERT-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)), LicenseId = r.LicenseId, SubscriptionId = subscription, PluginIds = r.PluginIds,
            Seat = seat, Email = r.Email, InstanceId = r.InstanceId, HostFingerprint = r.HostFingerprint, InstallationKeyFingerprint = r.InstallationKeyFingerprint, RequestId = r.RequestId,
            IssuedAt = Now.AddSeconds(-5), ValidUntil = license is null ? ValidUntilOf(r) : expires, Machine = r.Machine,
        };
        var file = SeatFiles.IssueCertificate(certificate, Key.PrivateKeyPem);
        holders.Add(new Holder(subscription, seat, r.InstanceId, certificate.CertificateId, true));
        var answer = LicenseServiceProtocol.Write(new SeatActivationResponse { Certificate = Convert.ToBase64String(file), TransfersRemaining = 2 });
        answers[key] = answer;
        return Raw(answer);
    }

    /// <summary>The validity of a free or trial licence's certificate: the expiry of the newest licence of the request's licence id.</summary>
    private DateTimeOffset? ValidUntilOf(SeatActivationRequest request) => issuedExpiry.TryGetValue(request.LicenseId, out var until) ? until : Now.AddDays(FreeLicenseDays);

    private readonly Dictionary<string, DateTimeOffset> issuedExpiry = new(StringComparer.Ordinal);

    private IEnumerable<string> PluginsOf(string subscription) =>
        AccountLicenses.Select(l => LicenseVerifier.Peek(l).Payload!).FirstOrDefault(p => p.Subscription == subscription)?.CoveredPluginIds
        ?? free.Where(f => f.Value.Subscription == subscription).Select(f => f.Key.Split('|')[0]);

    private HttpResponseMessage Deactivate(byte[] body)
    {
        var read = SeatFiles.ReadReceipt(body);
        if (!read.Valid || read.Payload is not { } r) return Problem(400, "receipt-invalid", read.Message);
        var held = holders.FirstOrDefault(h => h.Active && h.InstanceId == r.InstanceId && h.Subscription == r.SubscriptionId);
        if (held is not null) holders[holders.IndexOf(held)] = held with { Active = false };
        return Raw(LicenseServiceProtocol.Write(new SeatDeactivationResponse { Status = held is null ? "already-released" : "released" }));
    }

    // ------------------------------------------------------------------------------------------------ helpers

    private static Dictionary<string, string> Form(byte[] body) =>
        Encoding.UTF8.GetString(body).Split('&', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0].Replace('+', ' ')), p => p.Length > 1 ? Uri.UnescapeDataString(p[1].Replace('+', ' ')) : "", StringComparer.Ordinal);

    private HttpResponseMessage PutFavourites(byte[] body)
    {
        using var document = System.Text.Json.JsonDocument.Parse(body);
        Favourites.Clear();
        foreach (var mark in document.RootElement.GetProperty("favourites").EnumerateArray())
            Favourites.Add(new FavouriteMark(mark.GetProperty("pluginId").GetString()!, mark.GetProperty("favourite").GetBoolean(), mark.GetProperty("changedAt").GetDateTimeOffset()));
        return Json(new { favourites = Favourites.Select(f => new { pluginId = f.PluginId, favourite = f.Favourite, changedAt = f.ChangedAt }) });
    }

    private static HttpResponseMessage Json(object value, int status = 200) =>
        Raw(JsonSerializer.SerializeToUtf8Bytes(value, new JsonSerializerOptions(JsonSerializerDefaults.Web)), status);

    private static HttpResponseMessage CatalogResponse(byte[] bytes, bool tester)
    {
        var response = Raw(bytes);
        response.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { Private = tester, NoStore = tester, Public = !tester };
        return response;
    }

    private static HttpResponseMessage Raw(byte[] body, int status = 200, string type = "application/json") =>
        new((HttpStatusCode)status) { Content = new ByteArrayContent(body) { Headers = { ContentType = new MediaTypeHeaderValue(type) } } };

    private static HttpResponseMessage Problem(int status, string code, string detail, object? extra = null)
    {
        var node = JsonSerializer.SerializeToNode(new { type = "about:blank", title = code, status, code, detail })!.AsObject();
        if (extra is not null)
            foreach (var (name, value) in JsonSerializer.SerializeToNode(extra, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.AsObject().ToList())
                node[name] = value?.DeepClone();
        return Raw(Encoding.UTF8.GetBytes(node.ToJsonString()), status, "application/problem+json");
    }

    private static HttpResponseMessage OAuth(int status, string error, string description, object? extra = null)
    {
        var node = new JsonObject { ["error"] = error, ["error_description"] = description };
        if (extra is not null)
            foreach (var (name, value) in JsonSerializer.SerializeToNode(extra)!.AsObject().ToList()) node[name] = value?.DeepClone();
        return Raw(Encoding.UTF8.GetBytes(node.ToJsonString()), status);
    }
}
