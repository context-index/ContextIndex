// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>
/// The client side of the ContextIndex Cloud (contract: docs/CLIENT-CONTRACT.md of the cloud): the release switch, linking this installation
/// to a cloud account (RFC 8628 device flow; the instance token is stored encrypted), the signed catalog of exactly this ContextIndex version
/// (verified with the cloud's licence key, not with the package publisher keys), free Personal licences (non-commercial confirmation, yearly
/// re-confirmation, automatic renewal while online), trials (hardware fingerprint without the installation id), the automatic install and
/// renewal of the account's licences with their online seat activation, and the seat chooser. Every state change is audited
/// (<c>cloud.*</c>, plus the licence actions of <see cref="PluginLicenseService"/>) and counted in the anonymous usage statistics
/// (<c>cloud.*</c> feature keys: counts only). With the release switch off every call is refused (<see cref="CloudUnavailableException"/>) and
/// no request is made.
/// </summary>
public sealed partial class CloudService(ContextIndexDbContext db, CloudStateStore store, CloudClient client, CloudConnectivity connectivity, ContextIndexOptions options,
    InstanceIdentity identity, PluginLicenseService licenses, ILicenseAccountProvider accounts, IServiceProvider services, IAuditLog audit,
    ILogger<CloudService> logger, ILicenseMachine? machine = null, FeatureUsageCounters? usage = null, TimeProvider? time = null, HostBuildState? build = null,
    AgentDeviceService? agentDevices = null) : ICloudOverviewReader, ICloudFreeLicenseReader, ICloudTermsReader, ICloudFreeLicenseDeclarations
{
    /// <summary>The actor of the background service's renewals.</summary>
    public static readonly AccessScope SystemScope = new()
    {
        IsAuthenticated = true, IsAdministrator = true, CanManageAll = true, ReadableProjects = null, ManageableProjects = null,
        DisplayName = "system", Channel = "system", UserId = null,
    };

    /// <summary>"Each device can be moved twice a year for free." (contract §1; the allowance is per seat).</summary>
    public const string TransfersNote = "Each device can be moved twice a year for free.";

    /// <summary>A free licence is renewed this long before it expires at the latest (when the cloud gave no <c>renewAfter</c>).</summary>
    public static readonly TimeSpan RenewalMargin = TimeSpan.FromDays(7);
    /// <summary>The account's licences are fetched this often (and whenever a licence is in its last 7 days or in grace).</summary>
    public static readonly TimeSpan LicenseSyncInterval = TimeSpan.FromHours(24);
    /// <summary>How soon opening the plugin store repeats a failed catalog download while there is no catalog of this version to list.</summary>
    public static readonly TimeSpan EmptyStoreRetryAge = TimeSpan.FromMinutes(1);
    /// <summary>The yearly confirmation is asked for proactively this long before <c>reconfirmAfter</c>.</summary>
    public static readonly TimeSpan ReconfirmNotice = TimeSpan.FromDays(30);

    private DateTimeOffset Now => (time ?? TimeProvider.System).GetUtcNow();
    private CommerceOptions Settings => options.Commerce;
    private MachineIdentity Machine => machine?.Identity ?? MachineIdentity.Local(null);

    /// <summary>The release switch (<c>ContextIndex:Commerce:Enabled</c>).</summary>
    public bool Enabled => Settings.Enabled;
    internal bool IsCatalogAuthority(Uri address) => address.Scheme == Uri.UriSchemeHttps && address.Authority == client.BaseUri.Authority;

    // ------------------------------------------------------------------------------------------------ overview and status

    /// <summary>The connection and the release switches. <paramref name="refresh"/> asks the cloud for its status first (a read: not audited).</summary>
    public async Task<CloudOverview> GetAsync(AccessScope scope, bool refresh, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        if (!Enabled) return CloudOverview.Disabled(CloudClient.HostVersion);
        if (refresh) await RefreshStatusAsync(cancellationToken);
        return await OverviewAsync(cancellationToken);
    }

    private async Task<CloudOverview> OverviewAsync(CancellationToken cancellationToken)
    {
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        connectivity.Seed(state.LastContactAt);
        var status = state.Status;
        var linkingAvailable = status is null || (status.AccountMode != "none" && status.DeviceFlow);
        var now = Now;
        return new CloudOverview(true, client.Host, CloudClient.HostVersion, status, state.StatusAt, state.Linked, state.AccountEmail, state.InstanceName, state.LinkedAt,
            state.LinkedBy, (state.Scope ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries), state.LicenseEmail,
            state.PendingLink is { } pending
                ? new CloudPendingLink(pending.UserCode, pending.VerificationUri, pending.VerificationUriComplete, pending.ExpiresAt, pending.Interval, pending.StartedAt, pending.StartedBy)
                : null,
            Max(state.LastContactAt, connectivity.LastContact), state.LastFailureAt, state.LastError, state.LastLicenseSyncAt, state.LastLicenseSyncResult,
            linkingAvailable, true, status?.TrialsOpen == true, status?.SalesOpen == true, Settings.LicenseKeys.Any(k => !string.IsNullOrWhiteSpace(k)),
            state.Linked && store.Unprotect(state.ProtectedToken) is null,
            state.FreeLicenses.Values.OrderBy(f => f.PluginId, StringComparer.Ordinal).Select(f => FreeInfo(f, now)).ToList(),
            state.PendingPurchase is { } purchase ? PendingInfo(purchase) : null,
            state.CompletedPurchase is { } done
                ? new CloudCompletedPurchase(done.PluginId, done.PluginName, done.Edition, done.Seats, done.CompletedAt, store.Unprotect(done.ProtectedLicenceKey), done.Licenses)
                : null,
            await SuggestedEmailAsync(state, cancellationToken), status is null || (status.AccountMode != "none" && status.PurchaseNeedsAccount),
            !state.CatalogAutoCheckOff);
    }

    private static DateTimeOffset? Max(DateTimeOffset? a, DateTimeOffset? b) => a is null ? b : b is null ? a : a > b ? a : b;

    internal static CloudFreeLicenseInfo FreeInfo(CloudFreeLicenseState f, DateTimeOffset now) =>
        new(f.PluginId, f.LicenseId, f.ExpiresAt, f.RenewAfter, (int)Math.Ceiling((f.ExpiresAt - now).TotalDays), f.ConfirmedAt, f.TermsVersion, f.ReconfirmAfter,
            f.ReconfirmAfter is { } reconfirm && reconfirm - now <= ReconfirmNotice, f.LastRenewalAt, f.LastAttemptAt, f.LastError, f.ConfirmationRequired, f.BecamePaid,
            f.StoreUrl, f.PromotionCode) { Kind = f.Kind };

    /// <summary>Asks the cloud for its remote switch (<c>GET /api/v1/status</c>) and stores it with the contact time; false when unreachable.</summary>
    private async Task<bool> RefreshStatusAsync(CancellationToken cancellationToken)
    {
        var result = await client.GetAsync<CloudStatus>("api/v1/status", null, cancellationToken);
        await RecordContactAsync(result, cancellationToken, state => result.Succeeded ? state with { Status = result.Value, StatusAt = Now, StatusSource = client.BaseUri.AbsoluteUri } : state);
        return result.Succeeded;
    }

    /// <summary>Records the outcome of a call (last contact or last failure) together with <paramref name="change"/>.</summary>
    private async Task<CloudConnectionState> RecordContactAsync<T>(CloudResult<T> result, CancellationToken cancellationToken,
        Func<CloudConnectionState, CloudConnectionState>? change = null)
    {
        var now = Now;
        return await store.UpdateConnectionAsync(db, "system", state =>
        {
            state = result.Outcome == CloudOutcome.Unreachable
                ? state with { LastFailureAt = now, LastError = result.Error }
                : state with { LastContactAt = now, LastError = result.Outcome == CloudOutcome.InvalidAnswer ? result.Error : null };
            return change?.Invoke(state) ?? state;
        }, cancellationToken);
    }

    private void EnsureEnabled()
    {
        if (!Enabled) throw new CloudUnavailableException(ServiceMessages.CloudDisabled);
    }

    // ------------------------------------------------------------------------------------------------ linking (device flow)

    /// <summary>Starts linking: asks the cloud for a device code; the administrator approves the shown user code in the browser. Audited.</summary>
    public async Task<CloudOverview> StartLinkAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        await RefreshStatusAsync(cancellationToken);
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        if (state.Status is { } status && (status.AccountMode == "none" || !status.DeviceFlow))
            throw ValidationException.For("cloud", ServiceMessages.CloudLinkingClosed);
        var instance = await identity.GetAsync(cancellationToken);
        var form = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["client_id"] = CloudProtocol.ClientId,
            ["instance_name"] = InstanceName(),
            ["instance_id"] = instance,
            ["product_version"] = CloudClient.HostVersion,
            ["scope"] = CloudProtocol.Scopes,
        };
        var result = await client.PostFormAsync<CloudDeviceCode>("api/v1/device/code", form, cancellationToken);
        if (!result.Succeeded || result.Value is not { DeviceCode.Length: > 0, UserCode.Length: > 0 } code)
        {
            await RecordContactAsync(result, cancellationToken);
            Count("commerce.link.failed");
            await AuditAsync(scope, "cloud.link-started", client.Host, false, $"no device code: {result.Code}" + Detail(result), cancellationToken);
            throw Failure(result, "cloud");
        }
        var now = Now;
        var pending = new CloudPendingLinkState
        {
            ProtectedDeviceCode = store.Protect(code.DeviceCode), UserCode = Clip(code.UserCode, 20) ?? "", VerificationUri = DeviceVerificationUrl(code.VerificationUri) ?? "",
            VerificationUriComplete = DeviceVerificationUrl(code.VerificationUriComplete), StartedAt = now, StartedBy = scope.DisplayName,
            ExpiresAt = now.AddSeconds(Math.Clamp(code.ExpiresIn, 60, 3600)), Interval = Math.Clamp(code.Interval, 1, 60), NextPollAt = now.AddSeconds(Math.Clamp(code.Interval, 1, 60)),
        };
        await RecordContactAsync(result, cancellationToken, s => s with { PendingLink = pending });
        Count("commerce.link.started");
        await AuditAsync(scope, "cloud.link-started", client.Host, true,
            $"device code issued: user code {pending.UserCode}, approve at {Host(pending.VerificationUri)} until {pending.ExpiresAt:u}; instance {instance} ({form["instance_name"]}); scopes {CloudProtocol.Scopes}",
            cancellationToken);
        return await OverviewAsync(cancellationToken);
    }

    /// <summary>
    /// Polls the device flow once (respecting the cloud's interval): still pending, linked (the instance token is stored encrypted, the
    /// account's licences are fetched), or refused/expired (the link is cleared). Audited when it ends.
    /// </summary>
    public async Task<CloudOverview> PollLinkAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        if (state.PendingLink is not { } pending) throw ValidationException.For("cloud", ServiceMessages.CloudNoPendingLink);
        var now = Now;
        if (now >= pending.ExpiresAt) return await EndLinkAsync(scope, pending, "expired_token", ServiceMessages.CloudLinkExpired, cancellationToken);
        if (pending.NextPollAt is { } next && next > now) return await PendingAsync(cancellationToken);
        var deviceCode = store.Unprotect(pending.ProtectedDeviceCode);
        if (deviceCode is null) return await EndLinkAsync(scope, pending, "unreadable", ServiceMessages.CloudLinkExpired, cancellationToken);
        var result = await client.PostFormAsync<CloudDeviceToken>("api/v1/device/token", new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["grant_type"] = CloudProtocol.DeviceGrantType, ["device_code"] = deviceCode, ["client_id"] = CloudProtocol.ClientId,
        }, cancellationToken);
        if (result.Succeeded && result.Value is { AccessToken.Length: > 0 } token)
        {
            var before = state.AccountEmail;
            var linked = await RecordContactAsync(result, cancellationToken, s => s with
            {
                PendingLink = null, ProtectedToken = store.Protect(token.AccessToken), Scope = Clip(token.Scope ?? CloudProtocol.LegacyDefaultScopes, 200),
                AccountEmail = Clip(token.Account?.Email, 254), InstanceName = Clip(token.Instance?.Name, 100), LinkedAt = now, LinkedBy = scope.DisplayName,
            });
            Count("commerce.link.completed");
            await AuditAsync(scope, "cloud.linked", client.Host, true,
                $"{(before is null ? "not linked" : "linked to " + before)} → linked to the account {linked.AccountEmail ?? "(no e-mail)"} as {linked.InstanceName ?? "(unnamed)"}; scopes {linked.Scope}; user code {pending.UserCode}",
                cancellationToken);
            try
            {
                if (HasScope(linked, "licenses")) await SyncLicensesCoreAsync(scope, cancellationToken);
            }
            catch (Exception ex) when (ex is ValidationException or CloudUnavailableException)
            {
                logger.LogInformation("Fetching the licences after linking failed: {Message}", ex.Message);
            }
            return await OverviewAsync(cancellationToken);
        }
        var error = result.Problem?.Code;
        switch (error)
        {
            case "authorization_pending":
                await RecordContactAsync(result, cancellationToken, s => s with { PendingLink = pending with { NextPollAt = now.AddSeconds(pending.Interval) } });
                return await PendingAsync(cancellationToken);
            case "slow_down":
                var interval = (int)Math.Clamp(result.Problem?.Number("interval") ?? pending.Interval + 5, 1, 120);
                await RecordContactAsync(result, cancellationToken, s => s with { PendingLink = pending with { Interval = interval, NextPollAt = now.AddSeconds(interval) } });
                return await PendingAsync(cancellationToken);
            case "access_denied":
                return await EndLinkAsync(scope, pending, error, ServiceMessages.CloudLinkDenied, cancellationToken);
            case "expired_token" or "invalid_grant":
                return await EndLinkAsync(scope, pending, error, ServiceMessages.CloudLinkExpired, cancellationToken);
        }
        // No connection or another answer: the link stays pending, the next poll tries again.
        await RecordContactAsync(result, cancellationToken, s => s with { PendingLink = pending with { NextPollAt = now.AddSeconds(pending.Interval) } });
        throw Failure(result, "cloud");
    }

    /// <summary>
    /// Still waiting for the approval: nothing worth an audit entry changed (only the time of the next poll), so the HTTP endpoint's fallback
    /// entry (<c>cloud.linked</c>) is not written for every poll; the outcome is audited when the link ends.
    /// </summary>
    private async Task<CloudOverview> PendingAsync(CancellationToken cancellationToken)
    {
        AuditContext.NotifyWritten();
        return await OverviewAsync(cancellationToken);
    }

    private async Task<CloudOverview> EndLinkAsync(AccessScope scope, CloudPendingLinkState pending, string code, string message, CancellationToken cancellationToken)
    {
        await store.UpdateConnectionAsync(db, scope.DisplayName, s => s with { PendingLink = null }, cancellationToken);
        Count(code == "access_denied" ? "commerce.link.denied" : "commerce.link.expired");
        await AuditAsync(scope, "cloud.link-failed", client.Host, false, $"user code {pending.UserCode} (started {pending.StartedAt:u} by {pending.StartedBy}): {code}; not linked", cancellationToken);
        throw ValidationException.For("cloud", message);
    }

    /// <summary>
    /// Unlinks this installation: tells the cloud (<c>DELETE /api/v1/me</c>; best effort, the local link is removed also offline) and removes the
    /// stored token, or cancels a link in progress. Installed licences stay. Audited with the old and the new state.
    /// </summary>
    public async Task<CloudOverview> UnlinkAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        if (!state.Linked && state.PendingLink is null) return await OverviewAsync(cancellationToken);
        var informed = "nothing to tell the cloud";
        if (store.Unprotect(state.ProtectedToken) is { } token)
        {
            var result = await client.DeleteAsync("api/v1/me", token, cancellationToken);
            await RecordContactAsync(result, cancellationToken);
            informed = result.Succeeded || result.Problem?.Status is 401 or 404 ? "the cloud removed the link" : $"the cloud could not be told ({result.Code}); remove the instance in the cloud account";
        }
        await store.UpdateConnectionAsync(db, scope.DisplayName, s => s with
        {
            ProtectedToken = null, Scope = null, AccountEmail = null, InstanceName = null, LinkedAt = null, LinkedBy = null, PendingLink = null,
        }, cancellationToken);
        Count("commerce.unlinked");
        await AuditAsync(scope, "cloud.unlinked", client.Host, true,
            $"{(state.Linked ? $"linked to {state.AccountEmail ?? "(no e-mail)"}" : $"link in progress (user code {state.PendingLink!.UserCode})")} → not linked; {informed}; installed licences are kept",
            cancellationToken);
        return await OverviewAsync(cancellationToken);
    }

    /// <summary>
    /// Sets the licence e-mail (an enabled account of this installation) and, when given, the automatic catalog check
    /// (<see cref="CloudSettingsRequest.CatalogAutoCheck"/>). Audited with the old and the new values.
    /// </summary>
    public async Task<CloudOverview> SetSettingsAsync(AccessScope scope, CloudSettingsRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var email = string.IsNullOrWhiteSpace(request.LicenseEmail) ? null : request.LicenseEmail.Trim();
        if (email is not null)
        {
            if (email.Length > 254 || !email.Contains('@', StringComparison.Ordinal)) throw ValidationException.For("licenseEmail", ServiceMessages.CloudSeatEmailMissing);
            var match = await accounts.MatchSeatAsync(email, cancellationToken);
            if (!match.Matched) throw ValidationException.For("licenseEmail", ServiceMessages.Format(ServiceMessages.CloudLicenseEmailNoAccount, email, match.Reason));
        }
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var autoCheck = request.CatalogAutoCheck ?? !state.CatalogAutoCheckOff;
        var autoCheckChanged = autoCheck == state.CatalogAutoCheckOff;
        if (string.Equals(state.LicenseEmail, email, StringComparison.OrdinalIgnoreCase) && !autoCheckChanged) return await OverviewAsync(cancellationToken);
        await store.UpdateConnectionAsync(db, scope.DisplayName, s => s with { LicenseEmail = email, CatalogAutoCheckOff = !autoCheck }, cancellationToken);
        Count("commerce.settings-changed");
        await AuditAsync(scope, "cloud.settings-changed", "cloud settings", true,
            AuditChanges.Describe(("licenseEmail", state.LicenseEmail, email), ("catalogAutoCheck", !state.CatalogAutoCheckOff, autoCheck))
            ?? $"licence e-mail {state.LicenseEmail ?? "(acting administrator)"} → {email ?? "(acting administrator)"}",
            cancellationToken);
        return await OverviewAsync(cancellationToken);
    }

    // ------------------------------------------------------------------------------------------------ catalog and store

    /// <summary>
    /// Fetches the signed catalog of exactly this ContextIndex version (<c>/catalog/v1/hosts/{version}/index.json</c> and <c>.sig</c>) and verifies
    /// it with the cloud's licence key (<see cref="CommerceOptions.LicenseKeys"/>). A catalog that does not verify is not stored. Audited.
    /// </summary>
    public async Task<CloudStore> RefreshCatalogAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        await RefreshCatalogCoreAsync(scope, background: false, cancellationToken);
        return await StoreAsync(cancellationToken);
    }

    /// <summary>
    /// The store when the plugin store opens: the signed catalog is fetched first (<see cref="RefreshCatalogAsync"/>) when none was fetched from
    /// this cloud for this version yet, or the last fetch is older than <see cref="Extensions.PluginCatalogService.StoreRefreshAge"/>; otherwise the
    /// stored one (no request). With the automatic check switched off: always the stored one. While there is nothing to list (every fetch for this
    /// version failed so far, for example on a new installation), opening tries again after <see cref="EmptyStoreRetryAge"/> already.
    /// </summary>
    public async Task<CloudStore> OpenStoreAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var stored = await store.ReadCatalogAsync(db, cancellationToken);
        var nothingToList = stored.CatalogVersion is null || stored.HostVersion != CloudClient.HostVersion;
        var age = nothingToList ? EmptyStoreRetryAge : Extensions.PluginCatalogService.StoreRefreshAge;
        if (await CatalogDueAsync(age, cancellationToken)) await RefreshCatalogCoreAsync(scope, background: false, cancellationToken);
        return await StoreAsync(cancellationToken);
    }

    /// <summary>
    /// True when the automatic check is on (<see cref="CloudSettingsRequest.CatalogAutoCheck"/>) and the catalog was never fetched, the last fetch
    /// is older than <paramref name="age"/>, or the last verified catalog is of another cloud or another ContextIndex version (after an update).
    /// A failed fetch is not repeated before <paramref name="age"/> has passed.
    /// </summary>
    private async Task<bool> CatalogDueAsync(TimeSpan age, CancellationToken cancellationToken)
    {
        if ((await store.ReadConnectionAsync(db, cancellationToken)).CatalogAutoCheckOff) return false;
        var catalog = await store.ReadCatalogAsync(db, cancellationToken);
        return catalog.FetchedAt is not { } fetched || Now - fetched >= age
            || (catalog.Error is null && (catalog.Source != client.BaseUri.AbsoluteUri || catalog.HostVersion != CloudClient.HostVersion));
    }

    /// <summary>
    /// Fetches and verifies the catalog. In the <paramref name="background"/> (the maintenance pass) a failure (offline, a catalog that does not
    /// verify) is skipped quietly: logged, the last verified catalog stays as it is and nothing is audited; a success is stored and audited as usual.
    /// </summary>
    private async Task RefreshCatalogCoreAsync(AccessScope scope, bool background, CancellationToken cancellationToken)
    {
        var version = CloudClient.HostVersion;
        var path = $"catalog/v1/hosts/{Uri.EscapeDataString(version)}/index.json";
        var index = await client.GetBytesAsync(path, cancellationToken);
        var signature = index.Succeeded ? await client.GetBytesAsync(path + ".sig", cancellationToken) : index;
        await RecordContactAsync(signature, cancellationToken);
        string? error = null;
        CloudCatalogIndex? parsed = null;
        string? fingerprint = null;
        if (!index.Succeeded || !signature.Succeeded) error = FailureMessage(index.Succeeded ? signature : index);
        else
        {
            (parsed, fingerprint, error) = VerifyCatalog(index.Value!, signature.Value!, version, Settings.LicenseKeys);
        }
        var now = Now;
        if (error is null)
        {
            var plugins = (parsed!.Plugins ?? []).Where(p => !p.IsTest && p.Id is { Length: > 0 and <= 100 } && p.Name is { Length: > 0 }).Take(500).ToList();
            await store.WriteCatalogAsync(db, new CloudCatalogState
            {
                Source = client.BaseUri.AbsoluteUri, HostVersion = version, CatalogVersion = parsed.Version, FetchedAt = now, GeneratedAt = parsed.GeneratedAt, Fingerprint = fingerprint, Commerce = parsed.Commerce,
                Deployment = parsed.Deployment,
                Plugins = plugins,
            }, scope.DisplayName, cancellationToken);
            if (parsed.Commerce is { } commerce)
            {
                // Never a partial status (device flow, account mode, ... unset would hide linking): without a status yet, ask for the full one first;
                // the signed catalog's switches are merged only into a full status.
                if ((await store.ReadConnectionAsync(db, cancellationToken)).Status is null) await RefreshStatusAsync(cancellationToken);
                await store.UpdateConnectionAsync(db, "system", s => s.Status is null ? s : s with
                {
                    Status = s.Status with { SalesOpen = commerce.SalesOpen, TrialsOpen = commerce.TrialsOpen, SignupOpen = commerce.SignupOpen },
                }, cancellationToken);
            }
            services.GetService<PluginRuntime>()?.Releases.Replace(PluginReleaseRecords.CloudSource, PluginReleaseRecords.FromCloud(new CloudCatalogState { Plugins = plugins }));
            Count("commerce.catalog.refreshed.ok");
            await AuditAsync(scope, "cloud.catalog-refreshed", client.Host, true,
                $"catalog {parsed.Version} for ContextIndex {version}: {plugins.Count} plugin(s); signed by the cloud key {PublisherKeys.FormatFingerprint(fingerprint!)}", cancellationToken);
        }
        else if (background)
        {
            Count("commerce.catalog.refreshed.failed");
            // Only the kind of failure: the details (the reachability, the verification) are recorded by the connection state and shown when an
            // administrator checks the catalog.
            logger.LogInformation("The periodic check of the ContextIndex Cloud catalog was skipped: {Reason}",
                index.Succeeded && signature.Succeeded ? "the catalog did not verify" : "the cloud could not be reached");
        }
        else
        {
            var previous = await store.ReadCatalogAsync(db, cancellationToken);
            await store.WriteCatalogAsync(db, previous with { Error = error, FetchedAt = now, HostVersion = previous.HostVersion ?? version }, scope.DisplayName, cancellationToken);
            Count("commerce.catalog.refreshed.failed");
            await AuditAsync(scope, "cloud.catalog-refreshed", client.Host, false, $"catalog for ContextIndex {version}: {error}; the last verified catalog is kept", cancellationToken);
        }
    }

    /// <summary>Verifies a catalog index with its detached signature and the trusted cloud keys; returns the parsed index or the problem.</summary>
    internal static (CloudCatalogIndex? Index, string? Fingerprint, string? Error) VerifyCatalog(byte[] index, byte[] signature, string hostVersion, IEnumerable<string> trustedKeys)
    {
        var keys = new Dictionary<string, TrustedPublisherKey>(StringComparer.Ordinal);
        foreach (var text in trustedKeys.Where(k => !string.IsNullOrWhiteSpace(k)))
        {
            try
            {
                var spki = PublisherKeys.ParsePublicKey(text);
                keys[PublisherKeys.Fingerprint(spki)] = new TrustedPublisherKey("ContextIndex", spki);
            }
            catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException) { }
        }
        if (keys.Count == 0) return (null, null, ServiceMessages.CloudCatalogNoKeys);
        CloudCatalogIndex? parsed;
        try { parsed = JsonSerializer.Deserialize<CloudCatalogIndex>(index, CloudProtocol.Json); }
        catch (JsonException ex) { return (null, null, ServiceMessages.Format(ServiceMessages.CloudCatalogInvalid, Clip(ex.Message, 200))); }
        if (parsed is null || parsed.Format != CloudProtocol.CatalogFormat || parsed.FormatVersion != 1 || string.IsNullOrWhiteSpace(parsed.Version))
            return (null, null, ServiceMessages.Format(ServiceMessages.CloudCatalogInvalid, "unknown format"));
        var verification = PackageSigner.Verify(signature, new Dictionary<string, string>(StringComparer.Ordinal) { ["index.json"] = Convert.ToHexStringLower(SHA256.HashData(index)) },
            CloudProtocol.CatalogId, parsed.Version, fingerprint => keys.GetValueOrDefault(fingerprint));
        if (verification.State != PackageSignatureState.Trusted) return (null, null, ServiceMessages.Format(ServiceMessages.CloudCatalogUntrusted, Clip(verification.Detail, 300)));
        if (parsed.HostVersion is { } forVersion && !string.Equals(forVersion, hostVersion, StringComparison.Ordinal))
            return (null, null, ServiceMessages.Format(ServiceMessages.CloudCatalogWrongVersion, Clip(forVersion, 64), hostVersion));
        return (parsed, verification.Fingerprint, null);
    }

    /// <summary>The store: the last verified catalog with what is installed and licensed here (no request).</summary>
    public async Task<CloudStore> GetStoreAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        return await StoreAsync(cancellationToken);
    }

    // Only the public catalog is stored. An account view is verified for this read and discarded.
    internal async Task<CloudCatalogState> VisibleCatalogAsync(CancellationToken cancellationToken)
    {
        var cached = await store.ReadCatalogAsync(db, cancellationToken);
        if (cached.Source is { } source && source != client.BaseUri.AbsoluteUri) cached = new CloudCatalogState();
        var publicCatalog = cached with { Plugins = cached.Plugins.Where(p => !p.IsTest).ToList() };
        var connection = await store.ReadConnectionAsync(db, cancellationToken);
        if (connection.StatusSource != client.BaseUri.AbsoluteUri || connection.Status?.Deployment != "staging" || store.Unprotect(connection.ProtectedToken) is not { } token)
            return publicCatalog;

        var version = CloudClient.HostVersion;
        var path = $"catalog/v1/hosts/{Uri.EscapeDataString(version)}/index.json";
        var index = await client.GetBytesAsync(path, cancellationToken, token);
        if (!index.Succeeded) return publicCatalog;
        var signature = await client.GetBytesAsync(path + ".sig", cancellationToken, token);
        if (!signature.Succeeded) return publicCatalog;
        var (verified, fingerprint, error) = VerifyCatalog(index.Value!, signature.Value!, version, Settings.LicenseKeys);
        if (error is not null || verified is null || verified.Deployment == "production") return publicCatalog;
        var current = await store.ReadConnectionAsync(db, cancellationToken);
        if (current.ProtectedToken != connection.ProtectedToken) return publicCatalog;
        return new CloudCatalogState
        {
            AccountScoped = true, Source = client.BaseUri.AbsoluteUri, HostVersion = version, CatalogVersion = verified.Version, Fingerprint = fingerprint,
            Commerce = verified.Commerce, GeneratedAt = verified.GeneratedAt, FetchedAt = Now,
            Plugins = (verified.Plugins ?? []).Where(p => p.Id is { Length: > 0 and <= 100 } && p.Name is { Length: > 0 }).Take(500).ToList(),
        };
    }

    private async Task<CloudStore> StoreAsync(CancellationToken cancellationToken)
    {
        var catalog = await VisibleCatalogAsync(cancellationToken);
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var version = CloudClient.HostVersion;
        // A catalog of another version (the product was updated) is not shown: the store needs the catalog of exactly this version.
        var plugins = catalog.HostVersion == version ? catalog.Plugins : [];
        var installed = InstalledVersions();
        var licenseInfos = await licenses.GetAllAsync(plugins.Select(p => p.Id!), cancellationToken);
        var commerce = catalog.Commerce ?? (state.Status is { } status ? new CloudCommerce(status.SalesOpen, status.TrialsOpen, status.SignupOpen) : null);
        // A price without taxExclusive (a cloud before 2026-11-28): the status's pricesExcludeTax decides, false when the status does not say either.
        var pricesExcludeTax = state.Status?.PricesExcludeTax == true;
        var now = Now;
        var items = plugins.Select(p =>
        {
            var info = licenseInfos.GetValueOrDefault(p.Id!);
            var compatibility = CompatibilityOf(p);
            var retired = p.State == "retired";
            var business = p.Audience == "business";
            // A free plugin gets the free-plugin licence automatically on install: never the Personal licence, even when the catalog lists one.
            var freePlugin = !retired && p.FreeLicense?.Available == true;
            // The plugin's licensing settings (2026-12-11): only what the entry offers is shown (an older cloud sends none: the members above decide).
            var licensing = LicensingOf(p);
            // The package of this version could be downloaded; the download itself needs the link to an account (its session is charged to the account).
            var packaged = !retired && p.Package?.ArtifactId is { Length: > 0 } && compatibility.Compatible;
            var personalMode = licensing?.Personal;
            var prices = (p.Prices ?? []).Where(x => x.Edition is { Length: > 0 }).Select(x => new CloudStorePrice(x.Edition!, x.Name, x.Interval, x.SeatType ?? "device",
                Math.Max(1, x.Seats), Math.Max(1, x.MaxQuantity),
                x.Amounts is { Count: > 0 } amounts ? amounts : new Dictionary<string, long> { [(x.Currency ?? "chf").ToLowerInvariant()] = x.Amount }, x.SaleAmounts, x.SaleEndsAt,
                Clip(x.PlanId, 100), x.TaxExclusive ?? pricesExcludeTax, CloudBillingPeriod.Count(x.IntervalCount), x.TrialDays is > 0 and <= 365 ? x.TrialDays : null))
                .Where(x => !(business && x.Edition is LicenseEditions.Professional or LicenseEditions.Personal))
                .Where(x => x.Edition != LicenseEditions.Personal || personalMode == "paid").ToList();
            return new CloudStoreItem(p.Id!, Clip(p.Name, 200)!, Clip(p.Version, 64) ?? "", Clip(p.Description, 2000), Clip(p.Publisher, 200), HttpsOrNull(p.Url),
                HttpsOrNull(p.StoreUrl), p.Category == "ui" ? "ui" : "feature", business ? "business" : "all", p.Licensing == "device+users" ? "device+users" : "device", retired,
                !retired && !business && p.Personal?.Available == true && !freePlugin && personalMode is null or "free", p.Personal?.LicenseDays,
                !retired && p.Trial?.Available == true && (p.IsTest || commerce?.TrialsOpen != false), p.Trial?.Days,
                !retired && p.ForSale && (p.IsTest || commerce?.SalesOpen != false), prices, p.Package?.SizeBytes is > 0 ? p.Package.SizeBytes : null,
                installed.GetValueOrDefault(p.Id!),
                info is { Installed: true } ? info.Lifecycle : null, info?.Details?.Edition, info?.ExpiresAt, info?.Details?.NonCommercial is not null,
                state.FreeLicenses.TryGetValue(p.Id!, out var free) ? FreeInfo(free, now) : null)
            {
                IsTest = p.IsTest,
                FreeLicenseAvailable = freePlugin,
                Compatibility = compatibility,
                Downloadable = packaged && state.Linked,
                DownloadNeedsLink = packaged && !state.Linked,
                Purchasable = !retired && p.ForSale && (p.IsTest || commerce?.SalesOpen != false) && compatibility.Compatible,
                Builds = p.Builds == "any" ? "any" : "official",
                PublishedAt = p.PublishedAt,
                StoreCategory = Extensions.PluginStoreCategories.Normalize(p.StoreCategory),
                LongDescription = Clip(p.LongDescription, 8000),
                License = Clip(p.License, 100),
                Logo = Extensions.PluginCatalogImages.Parse(p.Logo),
                Screenshots = Extensions.PluginCatalogImages.ParseScreenshots(p.Screenshots, Extensions.PluginCatalogImages.Parse(p.Logo) is not null),
                ImageHost = Uri.TryCreate(client.BaseUri.ToString(), UriKind.Absolute, out var cloudUri) ? cloudUri.IdnHost : null,
                LicensingModel = licensing,
                LicenseLevel = info is { Installed: true } ? CloudLicenseLevels.Of(info.Features, licensing) : null,
            };
        }).ToList();
        return new CloudStore(version, catalog.HostVersion == version ? catalog.CatalogVersion : null, catalog.FetchedAt, catalog.Fingerprint, catalog.Error, commerce, items);
    }

    /// <summary>The catalog's licensing settings of a plugin, checked and clipped (unknown values become their safe default); null from an older cloud.</summary>
    internal static CloudStoreLicensing? LicensingOf(CloudCatalogPlugin plugin)
    {
        if (plugin.LicensingModel is not { } model) return null;
        static IReadOnlyList<string>? Features(List<string>? list) =>
            list?.Where(f => f is { Length: > 0 and <= 100 }).Distinct(StringComparer.Ordinal).Take(100).ToList();
        var scenario = model.Scenario is { Length: 1 } s && s[0] is >= 'A' and <= 'G' ? s : "A";
        var personal = model.Personal is "none" or "free" or "paid" ? model.Personal : "none";
        var basic = model.Levels is null ? null : Features(model.Levels.Basic) ?? [];
        var advanced = model.Levels is null ? null : Features(model.Levels.Advanced) ?? [];
        return new CloudStoreLicensing(scenario, personal, model.SeatModel == "user" ? "user" : "device", model.FreeLicenseDays is > 0 and <= 365 ? model.FreeLicenseDays : null,
            model.LicensingChangesAt, basic, advanced);
    }

    private Dictionary<string, string> InstalledVersions()
    {
        var versions = new Dictionary<string, string>(StringComparer.Ordinal);
        if (services.GetService<PluginRuntime>() is not { } runtime) return versions;
        try
        {
            foreach (var package in runtime.Scan().Packages)
                if (package.Manifest is { Id: { } id, Version: { } version }) versions[id] = version;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { }
        return versions;
    }

    private async Task<CloudCatalogPlugin> CatalogPluginAsync(string pluginId, CancellationToken cancellationToken)
    {
        var catalog = await VisibleCatalogAsync(cancellationToken);
        var version = CloudClient.HostVersion;
        return (catalog.HostVersion == version ? catalog.Plugins : []).FirstOrDefault(p => string.Equals(p.Id, pluginId, StringComparison.Ordinal))
               ?? throw ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudPluginNotListed, Clip(pluginId, 100), version));
    }

    /// <summary>The current licence terms (<c>GET /api/v1/documents</c>, kind <c>licence-terms</c>): shown with the non-commercial confirmation.</summary>
    public async Task<CloudTerms> GetTermsAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var result = await client.GetAsync<CloudDocuments>("api/v1/documents", null, cancellationToken);
        await RecordContactAsync(result, cancellationToken);
        if (!result.Succeeded) throw Failure(result, "cloud");
        return Terms(result.Value) ?? throw ValidationException.For("cloud", ServiceMessages.Format(ServiceMessages.CloudInvalidAnswer, result.Host));
    }

    /// <summary>
    /// The licence terms the cloud has published now, with their https link (the free-plugin terms link them before an install); null - never an
    /// error - when the cloud is switched off or cannot be reached, or has published no licence terms yet.
    /// </summary>
    public async Task<CloudTerms?> FindTermsAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        if (!Enabled) return null;
        var result = await client.GetAsync<CloudDocuments>("api/v1/documents", null, cancellationToken);
        await RecordContactAsync(result, cancellationToken);
        return result.Succeeded && Terms(result.Value) is { Url: not null } terms ? terms : null;
    }

    private static CloudTerms? Terms(CloudDocuments? documents) =>
        documents?.Documents?.FirstOrDefault(d => d.Kind == CloudProtocol.LicenseTermsKind && d.Version is { Length: > 0 }) is { } terms
            ? new CloudTerms(Clip(terms.Version, 40)!, Clip(terms.Title, 200), HttpsOrNull(terms.Url), Clip(terms.Sha256, 64))
            : null;

    // ------------------------------------------------------------------------------------------------ free Personal licences

    /// <summary>The free licence of one plugin and whether the catalog offers one: a read of the stored state (no licence is requested).</summary>
    public async Task<CloudFreeLicenseStatus> GetFreeLicenseStatusAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        if (!Enabled) return CloudFreeLicenseStatus.Off;
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var catalog = await VisibleCatalogAsync(cancellationToken);
        bool? offered = null;
        if (catalog.FetchedAt is not null && catalog.HostVersion == CloudClient.HostVersion)
            offered = catalog.Plugins.FirstOrDefault(p => string.Equals(p.Id, pluginId, StringComparison.Ordinal)) is { } plugin && plugin.State != "retired"
                && (plugin.FreeLicense is { } freeLicense ? freeLicense.Available : plugin.Personal?.Available == true && plugin.Audience != "business");
        return new CloudFreeLicenseStatus(true, offered, state.FreeLicenses.TryGetValue(pluginId, out var free) ? FreeInfo(free, Now) : null)
        {
            Attempt = state.FreePluginAttempts.TryGetValue(pluginId, out var attempt) ? attempt : null,
        };
    }

    /// <summary>
    /// Requests (or renews) the free Personal licence of a plugin: no account and no payment, the non-commercial confirmation with the shown
    /// licence terms version is required. The licence is installed and its seat activated online (hardware-bound). Audited with the outcome.
    /// </summary>
    public async Task<CloudLicenseResult> RequestFreeLicenseAsync(AccessScope scope, string pluginId, CloudFreeLicenseRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var plugin = await CatalogPluginAsync(pluginId, cancellationToken);
        var name = plugin.Name ?? pluginId;
        await EnsureCompatibleAsync(scope, plugin, "free licence", cancellationToken);
        // A free plugin gets the free-plugin licence (requested automatically on install), never the Personal one.
        if (plugin.Personal?.Available != true || plugin.FreeLicense?.Available == true || plugin.Audience == "business" || plugin.State == "retired")
            throw ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudPersonalUnavailable, name));
        if (!request.NonCommercial) throw ValidationException.For("nonCommercial", ServiceMessages.Format(ServiceMessages.CloudNonCommercialRequired, name));
        if (string.IsNullOrWhiteSpace(request.TermsVersion) || request.TermsVersion.Length > 40)
            throw ValidationException.For("termsVersion", ServiceMessages.CloudTermsVersionRequired);
        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        if (email is not null && (email.Length > 254 || !email.Contains('@', StringComparison.Ordinal))) throw ValidationException.For("email", ServiceMessages.CloudTrialEmailRequired);
        // The free-licence statement: made with the request (use) or before, for the current licence terms (owner answer 22).
        if (request.Use is not null)
            await SetFreeLicenseDeclarationAsync(scope, new CloudFreeLicenseDeclarationRequest(request.Use, request.TermsVersion.Trim()), cancellationToken);
        await EnsureStatementAsync(scope, pluginId, "cloud.free-license.requested", "free Personal licence", cancellationToken);
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var seatEmail = await SeatEmailAsync(scope, state, null, cancellationToken);
        var result = await FreeLicenseCoreAsync(scope, plugin, request.TermsVersion.Trim(), email, seatEmail, automatic: false, cancellationToken);
        return result;
    }

    private async Task<CloudLicenseResult> FreeLicenseCoreAsync(AccessScope scope, CloudCatalogPlugin plugin, string termsVersion, string? email, string seatEmail,
        bool automatic, CancellationToken cancellationToken)
    {
        var pluginId = plugin.Id!;
        var name = plugin.Name ?? pluginId;
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var instance = await identity.GetAsync(cancellationToken);
        var token = store.Unprotect(state.ProtectedToken);
        var action = automatic ? "cloud.free-license.renewed" : "cloud.free-license.requested";
        var result = await client.PostAsync<CloudFreeLicense>("api/v1/free-licenses",
            new { pluginId, buildAttestation = build?.Attestation, instanceId = instance, nonCommercial = true, termsVersion, email = token is null ? email : null,
                declaration = DeclarationPayload(state) }, token, cancellationToken);
        var now = Now;
        await RecordContactAsync(result, cancellationToken, s =>
        {
            if (result.Succeeded || !s.FreeLicenses.TryGetValue(pluginId, out var free)) return s;
            var code = result.Problem?.Code;
            free = free with
            {
                LastAttemptAt = now, LastError = result.Code,
                ConfirmationRequired = code is CloudErrors.NonCommercialConfirmationRequired or CloudErrors.TermsOutdated || free.ConfirmationRequired,
                BecamePaid = code == CloudErrors.PluginBecamePaid || free.BecamePaid,
                StoreUrl = code == CloudErrors.PluginBecamePaid ? HttpsOrNull(result.Problem?.Text("storeUrl")) ?? free.StoreUrl : free.StoreUrl,
                PromotionCode = code == CloudErrors.PluginBecamePaid ? Clip(result.Problem?.Text("promotionCode"), 60) ?? free.PromotionCode : free.PromotionCode,
            };
            var copy = new Dictionary<string, CloudFreeLicenseState>(s.FreeLicenses, StringComparer.Ordinal) { [pluginId] = free };
            return s with { FreeLicenses = copy };
        });
        if (!result.Succeeded || result.Value is not { File.Length: > 0 } issued)
        {
            Count(automatic ? "commerce.free-license.renewal-failed" : "commerce.free-license.refused");
            if (result.Problem?.Code is { } refusal) Count("commerce.free-license.refused." + CodeBucket(refusal));
            await AuditAsync(scope, action, pluginId, false, $"free Personal licence of {pluginId}: not issued; {result.Code}" + Detail(result) +
                                                             $"; non-commercial use confirmed for the licence terms {termsVersion}", cancellationToken);
            throw FreeLicenseFailure(result, name);
        }
        var file = Decode(issued.File);
        var (installed, activation) = await InstallAndActivateAsync(scope, pluginId, file, $"personal-{pluginId}.cilic", seatEmail, null, cancellationToken);
        var payload = LicenseVerifier.Peek(file).Payload;
        var nonCommercial = issued.NonCommercial ?? (payload?.NonCommercial is { } n ? new CloudNonCommercial(n.ConfirmedAt, n.TermsVersion, n.ReconfirmAfter) : null);
        var record = new CloudFreeLicenseState
        {
            PluginId = pluginId, SubscriptionId = issued.SubscriptionId, LicenseId = issued.LicenseId, ExpiresAt = issued.ExpiresAt,
            RenewAfter = issued.RenewAfter ?? (payload is { ExpiresAt: { } expires } ? payload.IssuedAt + (expires - payload.IssuedAt) / 2 : null),
            ConfirmedAt = nonCommercial?.ConfirmedAt, TermsVersion = nonCommercial?.TermsVersion ?? termsVersion, ReconfirmAfter = nonCommercial?.ReconfirmAfter,
            SeatEmail = seatEmail, LastRenewalAt = now, LastAttemptAt = now, DeclarationSent = state.FreeLicenseDeclaration?.Key,
        };
        var previous = state.FreeLicenses.GetValueOrDefault(pluginId);
        await store.UpdateConnectionAsync(db, scope.DisplayName, s => s with
        {
            DeclarationTermsVersionNow = issued.Declaration?.CurrentTermsVersion ?? s.DeclarationTermsVersionNow,
            FreeLicenses = new Dictionary<string, CloudFreeLicenseState>(s.FreeLicenses, StringComparer.Ordinal) { [pluginId] = record },
        }, cancellationToken);
        Count(issued.Renewed ? "commerce.free-license.renewed" : "commerce.free-license.issued");
        if (!automatic) Count("commerce.free-license.non-commercial-confirmed");
        await AuditAsync(scope, action, pluginId, true,
            $"free Personal licence {issued.LicenseId} of {pluginId} ({(issued.Renewed ? "renewed" : "new")}): " +
            $"{(previous is null ? "none" : $"{previous.LicenseId} until {previous.ExpiresAt:u}")} → {issued.LicenseId} until {issued.ExpiresAt:u}" +
            (record.RenewAfter is { } renew ? $", renewed automatically after {renew:u} while online" : "") +
            $"; non-commercial use confirmed at {(record.ConfirmedAt ?? now):u} for the licence terms {record.TermsVersion}" +
            (record.ReconfirmAfter is { } again ? $", next confirmation after {again:u}" : "") + DeclarationAudit(state, previous, issued.Declaration) +
            $"; seat: {activation}", cancellationToken);
        return new CloudLicenseResult(pluginId, issued.LicenseId, issued.SubscriptionId, issued.Edition ?? LicenseEditions.Personal, issued.ExpiresAt, record.RenewAfter,
            issued.Renewed, activation, installed);
    }

    private Exception FreeLicenseFailure(CloudResult<CloudFreeLicense> result, string name)
    {
        var problem = result.Problem;
        return problem?.Code switch
        {
            CloudErrors.NonCommercialConfirmationRequired when problem.Flag("reconfirm") == true =>
                ValidationException.For("nonCommercial", ServiceMessages.Format(ServiceMessages.CloudReconfirmRequired, name, Clip(problem.Text("termsVersion"), 40) ?? "")),
            CloudErrors.NonCommercialConfirmationRequired => ValidationException.For("nonCommercial", ServiceMessages.Format(ServiceMessages.CloudNonCommercialRequired, name)),
            CloudErrors.TermsOutdated => ValidationException.For("termsVersion", ServiceMessages.Format(ServiceMessages.CloudTermsOutdated, Clip(problem.Text("termsVersion"), 40) ?? "")),
            CloudErrors.FreeLicenseOwned => ValidationException.For("email", ServiceMessages.CloudFreeLicenseOwned),
            CloudErrors.PluginBecamePaid => ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudPluginBecamePaid, name)),
            _ => Failure(result, "pluginId"),
        };
    }

    // ------------------------------------------------------------------------------------------------ trials

    /// <summary>
    /// Starts a trial of a plugin (its length is the cloud's: 30 days for paid UI plugins, else 3): the machine hashes of the trial policy, the
    /// trial fingerprint without the installation id (a reinstallation is recognized) and the optional device fingerprint are sent; component
    /// hashes only, never hardware values. The trial licence is installed and its seat activated. Audited with the outcome.
    /// </summary>
    public async Task<CloudLicenseResult> StartTrialAsync(AccessScope scope, string pluginId, CloudTrialRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var plugin = await CatalogPluginAsync(pluginId, cancellationToken);
        var name = plugin.Name ?? pluginId;
        await EnsureCompatibleAsync(scope, plugin, "trial", cancellationToken);
        if (plugin.Trial?.Available != true || plugin.State == "retired") throw ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudTrialUnavailable, name));
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var token = store.Unprotect(state.ProtectedToken);
        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        var seatEmail = await SeatEmailAsync(scope, state, null, cancellationToken);
        if (token is null)
        {
            // Not linked: the trial belongs to the administrator's e-mail (the given one, else the licence e-mail or the acting administrator's).
            email ??= seatEmail;
            if (email.Length > 254 || !email.Contains('@', StringComparison.Ordinal)) throw ValidationException.For("email", ServiceMessages.CloudTrialEmailRequired);
        }
        var instance = await identity.GetAsync(cancellationToken);
        var policyResult = await client.GetAsync<CloudTrialPolicy>($"api/v1/trials/policy?pluginId={Uri.EscapeDataString(pluginId)}", token, cancellationToken);
        await RecordContactAsync(policyResult, cancellationToken);
        if (!policyResult.Succeeded || policyResult.Value is not { Hardware.Salt.Length: > 0 } policy)
        {
            Count("commerce.trial.refused");
            await AuditAsync(scope, "cloud.trial.started", pluginId, false, $"trial of {pluginId}: no trial policy; {policyResult.Code}" + Detail(policyResult), cancellationToken);
            throw TrialFailure(policyResult.As<CloudTrialLicense>(), name);
        }
        var hardware = new LicenseHardwarePolicy { Match = policy.Hardware.Match, Salt = policy.Hardware.Salt, Iterations = policy.Hardware.Iterations };
        if (hardware.Validate() is { } problem) throw ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudInvalidAnswer, policyResult.Host) + " " + problem);
        var identityHere = Machine;
        var machineHashes = identityHere.Fingerprint(hardware, instance);
        var trialMachine = identityHere.IndependentFingerprint(MachineFingerprint.TrialTag, hardware.Salt, hardware.Iterations);
        var device = await DeviceFingerprintAsync(cancellationToken);
        var result = await client.PostAsync<CloudTrialLicense>("api/v1/trials",
            new { pluginId, buildAttestation = build?.Attestation, instanceId = instance, machine = machineHashes, trialMachine, device, email = token is null ? email : null }, token, cancellationToken);
        await RecordContactAsync(result, cancellationToken);
        var components = string.Join(", ", machineHashes.Keys.Order(StringComparer.Ordinal));
        if (!result.Succeeded || result.Value is not { File.Length: > 0 } trial)
        {
            Count("commerce.trial.refused");
            if (result.Problem?.Code is { } refusal) Count("commerce.trial.refused." + CodeBucket(refusal));
            await AuditAsync(scope, "cloud.trial.started", pluginId, false,
                $"trial of {pluginId}: not started; {result.Code}" + Detail(result) + $"; hardware hashes sent for {components} (no values)", cancellationToken);
            throw TrialFailure(result, name);
        }
        var file = Decode(trial.File);
        // One seat per plugin per device: a free licence installed here (scenario G: the basic level) releases its seat for the trial.
        if (await InstalledPayloadAsync(pluginId, cancellationToken) is { IsFreeOfCharge: true, IsTrial: false } free)
            await ReleaseSeatAsync(scope, pluginId, "replaced by the trial licence " + trial.LicenseId + " (was " + free.LicenseId + ")", cancellationToken);
        var (installed, activation) = await InstallAndActivateAsync(scope, pluginId, file, $"trial-{pluginId}.cilic", seatEmail, null, cancellationToken);
        // The trial replaced a held free-plugin licence (scenario G: the basic level): that licence is no longer renewed over the trial.
        await DropFreeLicenceStateAsync(pluginId, cancellationToken);
        Count("commerce.trial.started");
        if (plugin.Category == "ui") Count("commerce.trial.started.ui");
        await AuditAsync(scope, "cloud.trial.started", pluginId, true,
            $"no trial → trial licence {trial.LicenseId} of {pluginId} until {trial.ExpiresAt:u} ({policy.Days} day(s)); hardware hashes sent for {components} " +
            $"(trial fingerprint without the installation id{(device is null ? "" : ", device fingerprint")}; no values); seat: {activation}", cancellationToken);
        return new CloudLicenseResult(pluginId, trial.LicenseId, trial.SubscriptionId, LicenseEditions.Trial, trial.ExpiresAt, null, false, activation, installed);
    }

    private Exception TrialFailure(CloudResult<CloudTrialLicense> result, string name)
    {
        var problem = result.Problem;
        return problem?.Code switch
        {
            CloudErrors.TrialsClosed => ValidationException.For("pluginId", ServiceMessages.CloudTrialsClosed),
            CloudErrors.TrialUnavailable => ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudTrialUnavailable, name)),
            CloudErrors.TrialAlreadyUsed => ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudTrialAlreadyUsed, name)),
            CloudErrors.TrialRefused => ValidationException.For("pluginId", ServiceMessages.CloudTrialRefused),
            CloudErrors.TrialRateLimited => ValidationException.For("pluginId", ServiceMessages.CloudTrialRateLimited),
            CloudErrors.EmailDomainBlocked => ValidationException.For("email", ServiceMessages.CloudEmailDomainBlocked),
            CloudErrors.PaymentMethodRequired => ValidationException.For("pluginId",
                ServiceMessages.Format(ServiceMessages.CloudTrialPaymentRequired, name, HttpsOrNull(problem.Text("purchaseUrl")) ?? client.Host)),
            _ => Failure(result, "pluginId"),
        };
    }

    /// <summary>The device fingerprint of contract §2 (optional abuse signal): null when the policy cannot be read.</summary>
    private async Task<IReadOnlyDictionary<string, string>?> DeviceFingerprintAsync(CancellationToken cancellationToken)
    {
        var policy = await client.GetAsync<CloudDevicePolicy>("api/v1/device-policy", null, cancellationToken);
        if (!policy.Succeeded || policy.Value is not { Salt.Length: > 0 } device) return null;
        return Machine.IndependentFingerprint(MachineFingerprint.DeviceTag, device.Salt, device.Iterations);
    }

    // ------------------------------------------------------------------------------------------------ the account's licences

    /// <summary>
    /// Fetches the current licence of every subscription of the linked account (<c>GET /api/v1/licenses</c>), installs new and renewed licences
    /// (replacing the older licence of the same subscription; a paid licence also replaces a free Personal or trial licence of the plugin) and
    /// activates their seats online. Audited (<c>cloud.licenses-synced</c> and the licence actions).
    /// </summary>
    public async Task<CloudLicenseSync> SyncLicensesAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        return await SyncLicensesCoreAsync(scope, cancellationToken);
    }

    private async Task<CloudLicenseSync> SyncLicensesCoreAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var token = Token(state, "licenses");
        var result = build?.Attestation is { } attestation
            ? await client.PostAsync<CloudLicenses>("api/v1/licenses", new { buildAttestation = attestation }, token, cancellationToken)
            : await client.GetAsync<CloudLicenses>("api/v1/licenses", token, cancellationToken);
        var now = Now;
        if (!result.Succeeded)
        {
            await RecordContactAsync(result, cancellationToken, s => s with { LastLicenseSyncAt = now, LastLicenseSyncResult = result.Code });
            Count("commerce.licenses.sync-failed");
            await AuditAsync(scope, "cloud.licenses-synced", client.Host, false, $"the licences of {state.AccountEmail ?? "the account"} were not fetched: {result.Code}" + Detail(result),
                cancellationToken);
            throw Failure(result, "cloud");
        }
        await RecordContactAsync(result, cancellationToken);
        var sync = await ApplyLicensesAsync(scope, state, result.Value!.Licenses ?? [], cancellationToken);
        var items = sync.Items;
        var summary = Summary(sync);
        await store.UpdateConnectionAsync(db, "system", s => s with { LastLicenseSyncAt = now, LastLicenseSyncResult = summary }, cancellationToken);
        Count("commerce.licenses.synced");
        if (sync.Installed > 0) Count("commerce.licenses.installed");
        if (sync.Renewed > 0) Count("commerce.licenses.renewed");
        if (sync.Failed > 0) Count("commerce.licenses.failed");
        await AuditAsync(scope, "cloud.licenses-synced", client.Host, sync.Failed == 0,
            $"licences of {state.AccountEmail ?? "the account"}: {summary}" + (items.Count == 0 ? "" : "; " + string.Join("; ", items.Take(20).Select(i =>
                $"{i.LicenseId} ({string.Join(", ", i.PluginIds)}): {i.Outcome}" + (i.Message is null ? "" : " - " + i.Message)))), cancellationToken);
        return sync;
    }

    /// <summary>Installs (or renews) the given licences of the account and activates their seats; the counts per outcome.</summary>
    private async Task<CloudLicenseSync> ApplyLicensesAsync(AccessScope scope, CloudConnectionState state, IEnumerable<CloudLicense> received, CancellationToken cancellationToken)
    {
        var seatEmail = await SeatEmailAsync(scope, state, null, cancellationToken);
        var list = received.Take(200).ToList();
        await RememberBillingAsync(list, cancellationToken);
        var items = new List<CloudLicenseSyncItem>();
        foreach (var license in list)
            items.Add(await ApplyLicenseAsync(scope, license, seatEmail, cancellationToken));
        return new CloudLicenseSync(Now, items.Count, items.Count(i => i.Outcome == "installed"), items.Count(i => i.Outcome == "renewed"),
            items.Count(i => i.Outcome == "unchanged"), items.Count(i => i.Outcome == "skipped"), items.Count(i => i.Outcome == "failed"), items);
    }

    /// <summary>
    /// Keeps the billing period the cloud reported with each licence (interval × count, renews, renewal date; 2026-11-29) for the subscriptions list.
    /// A licence without it (an older cloud, a trial, a free licence) leaves no entry; subscriptions the cloud no longer lists are forgotten.
    /// </summary>
    private async Task RememberBillingAsync(IReadOnlyList<CloudLicense> received, CancellationToken cancellationToken)
    {
        var now = Now;
        var billing = new Dictionary<string, CloudBillingState>(StringComparer.Ordinal);
        foreach (var license in received)
        {
            if (Clip(license.SubscriptionId, 100) is not { Length: > 0 } subscription || CloudBillingPeriod.Interval(Clip(license.Interval, 20)) is not { } interval) continue;
            billing[subscription] = new CloudBillingState
            {
                Interval = interval, IntervalCount = CloudBillingPeriod.Count(license.IntervalCount), Renews = license.Renews,
                RenewsAt = license.Renews == true ? license.RenewsAt : null, ReportedAt = now,
            };
        }
        await store.UpdateConnectionAsync(db, "system", s => s.Billing.Count == 0 && billing.Count == 0 ? s : s with { Billing = billing }, cancellationToken);
    }

    private static string Summary(CloudLicenseSync sync) =>
        $"received {sync.Received}, installed {sync.Installed}, renewed {sync.Renewed}, unchanged {sync.Unchanged}, skipped {sync.Skipped}, failed {sync.Failed}";

    private async Task<CloudLicenseSyncItem> ApplyLicenseAsync(AccessScope scope, CloudLicense license, string seatEmail, CancellationToken cancellationToken)
    {
        byte[] file;
        try { file = Convert.FromBase64String(license.File); }
        catch (FormatException) { file = []; }
        var payload = file.Length == 0 ? null : LicenseVerifier.Peek(file).Payload;
        var ids = payload?.CoveredPluginIds ?? license.PluginIds;
        CloudLicenseSyncItem Item(string outcome, string? message = null) =>
            new(Clip(license.LicenseId, 100) ?? "", Clip(license.SubscriptionId, 100) ?? "", ids, payload?.Edition, payload?.ExpiresAt ?? license.ExpiresAt, outcome, message);
        if (payload is null || !payload.IsFormat2) return Item("failed", ServiceMessages.CloudLicenseInvalidFile);
        if (payload.ExpiresAt is { } expires && expires.AddDays(payload.GraceDays) < Now) return Item("skipped", "expired");
        var pluginId = payload.CoveredPluginIds[0];
        var current = await licenses.GetAsync(pluginId, cancellationToken);
        var currentPayload = current.Installed ? await InstalledPayloadAsync(pluginId, cancellationToken) : null;
        var renewal = false;
        if (currentPayload is not null)
        {
            if (currentPayload.LicenseId == payload.LicenseId)
            {
                // Installed already; activate the seat when this machine holds none (for example after a hardware change was transferred).
                if (current.Details?.Seats.ThisSeat is not null || current.Details?.Hardware is { Changed: true }) return Item("unchanged");
                var seatOnly = await ActivateAsync(scope, pluginId, seatEmail, null, cancellationToken);
                return Item("unchanged", "seat: " + seatOnly);
            }
            if (currentPayload.Subscription == payload.Subscription)
            {
                if (payload.IssuedAt < currentPayload.IssuedAt) return Item("skipped", "a newer licence of the subscription is installed");
                renewal = true;
            }
            else if (!(currentPayload.IsFreeOfCharge || currentPayload.IsTrial) || payload.IsFreeOfCharge || payload.IsTrial)
            {
                // Another subscription's licence is installed: only a paid licence replaces a free (Personal or free-plugin) or a trial licence.
                return Item("skipped", $"the licence {currentPayload.LicenseId} of another subscription is installed");
            }
            else
            {
                // One seat per plugin per device: release the free or trial seat before the paid seat is activated.
                await ReleaseSeatAsync(scope, pluginId, "replaced by the paid licence " + payload.LicenseId, cancellationToken);
            }
        }
        try
        {
            var (_, activation) = await InstallAndActivateAsync(scope, pluginId, file, $"cloud-{Safe(payload.LicenseId)}.cilic", seatEmail, null, cancellationToken);
            if (!renewal)
                await store.UpdateConnectionAsync(db, "system", s => s.FreeLicenses.ContainsKey(pluginId) && !payload.IsFreeOfCharge
                    ? s with { FreeLicenses = new Dictionary<string, CloudFreeLicenseState>(s.FreeLicenses.Where(f => f.Key != pluginId), StringComparer.Ordinal) }
                    : s, cancellationToken);
            return Item(renewal ? "renewed" : "installed", "seat: " + activation);
        }
        catch (ValidationException ex)
        {
            return Item("failed", string.Join(" ", ex.Errors.SelectMany(e => e.Value)));
        }
    }

    private async Task<LicensePayload?> InstalledPayloadAsync(string pluginId, CancellationToken cancellationToken)
    {
        var row = await db.PluginLicenses.AsNoTracking().Where(l => l.PluginId == pluginId && l.RemovedAt == null).OrderByDescending(l => l.UploadedAt)
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : LicenseVerifier.Peek(Encoding.UTF8.GetBytes(row.Content)).Payload;
    }

    private async Task ReleaseSeatAsync(AccessScope scope, string pluginId, string reason, CancellationToken cancellationToken)
    {
        try
        {
            await licenses.DeactivateSeatAsync(scope, pluginId, new SeatDeactivationBody(null, reason, true), cancellationToken);
        }
        catch (Exception ex) when (ex is ValidationException or NotFoundException)
        {
            logger.LogInformation("Releasing the seat of {PluginId} before the new licence failed: {Message}", LogText.OneLine(pluginId), ex.Message);
        }
    }

    /// <summary>The seats of the installed cloud licence of a plugin (<c>GET /api/v1/subscriptions/{id}/seats</c>): the seat chooser.</summary>
    public async Task<CloudSeatChoice> ListSeatsAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var payload = await InstalledPayloadAsync(pluginId, cancellationToken) ?? throw new NotFoundException("No license is installed for this plugin.");
        if (!IsCloudLicense(payload)) throw ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudLicenseNotFromCloud, Clip(pluginId, 100)));
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var token = Token(state, "licenses");
        var result = await client.GetAsync<CloudSeats>($"api/v1/subscriptions/{Uri.EscapeDataString(payload.Subscription)}/seats", token, cancellationToken);
        await RecordContactAsync(result, cancellationToken);
        if (!result.Succeeded || result.Value is null) throw Failure(result, "seat");
        Count("commerce.seats.listed");
        return new CloudSeatChoice(pluginId, payload.Subscription, result.Value.Seats.OrderBy(s => s.Seat).ToList(), result.Value.UserSeats, TransfersNote);
    }

    /// <summary>True when the licence's seats are activated against this cloud (its service address is the cloud's).</summary>
    public bool IsCloudLicense(LicensePayload payload) =>
        payload.ServiceUrl is { } service && Uri.TryCreate(service, UriKind.Absolute, out var uri) && string.Equals(uri.Host, client.Host, StringComparison.OrdinalIgnoreCase);

    // ------------------------------------------------------------------------------------------------ background maintenance

    /// <summary>
    /// One pass of the background service (system actor): requests and renews the free-plugin licences of the installed free plugins
    /// (<see cref="MaintainFreePluginsAsync"/>), renews the free Personal licences that are due (after <c>renewAfter</c>, at the latest
    /// 7 days before the expiry), fetches the account's licences once a day or when one is in its last 7 days or in grace, and refreshes the
    /// status daily, checks the signed catalog daily (and at once after an update to another version; offline quietly skipped, the last verified
    /// catalog stays), and raises the notices of announced licensing changes of the free plugins
    /// (<see cref="NotifyLicensingChangesAsync"/>). Offline everything is skipped quietly; the plugin keeps working until its licence (plus grace) ends.
    /// </summary>
    public async Task<CloudMaintenance> RunMaintenanceAsync(CancellationToken cancellationToken)
    {
        if (!Enabled) return new CloudMaintenance(0, 0, false, false);
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        connectivity.Seed(state.LastContactAt);
        var now = Now;
        var statusRefreshed = false;
        if (state.StatusAt is null || now - state.StatusAt >= LicenseSyncInterval) statusRefreshed = await RefreshStatusAsync(cancellationToken);
        // The periodic catalog check (daily; at once after an update to another version; not while the administrator switched it off);
        // offline it is skipped quietly.
        if (await CatalogDueAsync(LicenseSyncInterval, cancellationToken))
        {
            try
            {
                await RefreshCatalogCoreAsync(SystemScope, background: true, cancellationToken);
            }
            catch (Exception ex) when (ex is ValidationException or CloudUnavailableException)
            {
                logger.LogInformation("The periodic check of the ContextIndex Cloud catalog failed: {Message}", ex.Message);
            }
        }
        // Free plugins first: their free-plugin licences (renewal, the first request, a Personal licence turned into one).
        var (freeDone, freeFailed) = await MaintainFreePluginsAsync(state, now, cancellationToken);
        int renewed = freeDone, failed = freeFailed;
        state = await store.ReadConnectionAsync(db, cancellationToken);
        foreach (var free in state.FreeLicenses.Values.Where(f => f.Kind != CloudFreeLicenseKinds.Free).ToList())
        {
            var due = free.RenewAfter is { } after ? now >= after : now >= free.ExpiresAt - RenewalMargin;
            if (!due || free.BecamePaid || free.ConfirmationRequired && free.LastAttemptAt is { } tried && now - tried < LicenseSyncInterval) continue;
            if (free.LastAttemptAt is { } last && free.LastError is not null && now - last < TimeSpan.FromMinutes(Math.Clamp(Settings.CheckIntervalMinutes, 5, 1440))) continue;
            // A trial or a bought licence installed since (scenario C: a paid plugin with a free Personal licence): the free Personal licence is
            // not renewed over it and is forgotten, like the free-plugin licence (MaintainFreePluginsAsync).
            if (await BetterLicenceInstalledAsync(free.PluginId, free, cancellationToken) is { } better)
            {
                await DropFreeLicenceStateAsync(free.PluginId, cancellationToken, free.Kind);
                logger.LogInformation("The free licence of {PluginId} is not renewed: the {Licence} is installed", free.PluginId, better);
                continue;
            }
            try
            {
                var plugin = new CloudCatalogPlugin { Id = free.PluginId, Name = free.PluginId };
                await FreeLicenseCoreAsync(SystemScope, plugin, free.TermsVersion ?? "", null, free.SeatEmail ?? await SeatEmailAsync(SystemScope, state, null, cancellationToken),
                    automatic: true, cancellationToken);
                renewed++;
            }
            catch (Exception ex) when (ex is ValidationException or CloudUnavailableException or NotFoundException)
            {
                failed++;
                logger.LogInformation("Renewing the free licence of {PluginId} failed: {Message}", free.PluginId, ex.Message);
            }
        }
        var synced = false;
        if (state.Linked && HasScope(state, "licenses") && await LicenseSyncDueAsync(state, now, cancellationToken))
        {
            try
            {
                await SyncLicensesCoreAsync(SystemScope, cancellationToken);
                synced = true;
            }
            catch (Exception ex) when (ex is ValidationException or CloudUnavailableException)
            {
                logger.LogInformation("Fetching the licences of the ContextIndex Cloud account failed: {Message}", ex.Message);
            }
        }
        if (state.Linked) await ResumeDownloadsAsync(cancellationToken);
        var newPlugins = await AnnounceNewPluginsAsync(state, now, cancellationToken);
        await NotifyStatementMissingAsync(cancellationToken);
        var licensingChanges = await NotifyLicensingChangesAsync(now, cancellationToken);
        if (state.Linked && HasExplicitScope(state, "devices")) await ReportDevicesAsync(state, cancellationToken);
        return new CloudMaintenance(renewed, failed, synced, statusRefreshed, newPlugins, licensingChanges);
    }

    /// <summary>
    /// Cloud dashboard: client agent devices (owner decision, beta.9). The cloud cannot call this server back (most run with no
    /// reachable public address), so this server reports its device list on every maintenance pass (name, operating system, last-seen
    /// time, online/offline only -- the client contract's "devices" scope) and applies, then acknowledges, any management action
    /// (rename, revoke) the account owner or an admin member queued on the cloud dashboard. The device's own enrollment, rename and
    /// revocation code and its audit trail (shared with the server's own "Client agent" administration page) are reused as-is.
    /// </summary>
    private async Task ReportDevicesAsync(CloudConnectionState state, CancellationToken cancellationToken)
    {
        if (agentDevices is null) return;
        var token = store.Unprotect(state.ProtectedToken);
        if (token is null) return;
        var list = await agentDevices.ListForCloudReportAsync(cancellationToken);
        var body = new CloudDeviceReportRequest(list
            .Select(d => new CloudDeviceReportItem(d.Id.ToString(), d.Name, d.OperatingSystem, d.LastSeenAt, d.Online, d.EnrolledAt, d.Revoked))
            .ToList());
        var result = await client.PostAsync<CloudDeviceReportAnswer>("api/v1/instances/devices", body, token, cancellationToken);
        await RecordContactAsync(result, cancellationToken);
        if (!result.Succeeded) return;
        usage?.Count(FeatureUsageKeys.Feature, ClientAgentUsage.CloudDevicesReported);
        var actions = result.Value?.Actions;
        if (actions is not { Count: > 0 }) return;
        var acks = new List<CloudDeviceActionResult>();
        foreach (var action in actions)
        {
            try
            {
                if (string.Equals(action.Action, "rename", StringComparison.Ordinal)) await agentDevices.CloudRenameDeviceAsync(action.DeviceId, action.Name, cancellationToken);
                else if (string.Equals(action.Action, "revoke", StringComparison.Ordinal)) await agentDevices.CloudRevokeDeviceAsync(action.DeviceId, cancellationToken);
                else continue;
                acks.Add(new CloudDeviceActionResult(action.Id, "done"));
            }
            catch (Exception ex) when (ex is ValidationException or NotFoundException)
            {
                acks.Add(new CloudDeviceActionResult(action.Id, "failed", ex.Message));
            }
        }
        await client.PostAsync<object>("api/v1/instances/devices/ack", new CloudDeviceAckRequest(acks), token, cancellationToken);
    }

    private async Task<bool> LicenseSyncDueAsync(CloudConnectionState state, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (state.LastLicenseSyncAt is not { } last || now - last >= LicenseSyncInterval) return true;
        // Within the last 7 days or in grace: fetch every pass (hourly) until the renewed licence arrives.
        if (now - last < TimeSpan.FromMinutes(Math.Clamp(Settings.CheckIntervalMinutes, 5, 1440))) return false;
        var rows = await db.PluginLicenses.AsNoTracking().Where(l => l.RemovedAt == null).Select(l => l.Content).ToListAsync(cancellationToken);
        return rows.Select(r => LicenseVerifier.Peek(Encoding.UTF8.GetBytes(r)).Payload).OfType<LicensePayload>()
            .Any(p => IsCloudLicense(p) && !p.IsFreeOfCharge && p.ExpiresAt is { } expires && expires - now <= RenewalMargin);
    }

    // ------------------------------------------------------------------------------------------------ helpers

    /// <summary>Installs a licence file and activates this machine's seat online; returns the licence and what happened to the seat.</summary>
    private async Task<(PluginLicenseInfo Info, string Activation)> InstallAndActivateAsync(AccessScope scope, string pluginId, byte[] file, string fileName, string seatEmail,
        int? seat, CancellationToken cancellationToken)
    {
        var payload = LicenseVerifier.Peek(file).Payload ?? throw ValidationException.For("license", ServiceMessages.CloudLicenseInvalidFile);
        if (!payload.Covers(pluginId))
            throw ValidationException.For("license", ServiceMessages.Format(ServiceMessages.CloudLicenseOtherPlugin, string.Join(", ", payload.CoveredPluginIds), pluginId));
        await licenses.UploadAsync(scope, pluginId, file, fileName, cancellationToken);
        var activation = await ActivateAsync(scope, pluginId, seatEmail, seat, cancellationToken);
        return (await licenses.GetAsync(pluginId, cancellationToken), activation);
    }

    private async Task<string> ActivateAsync(AccessScope scope, string pluginId, string seatEmail, int? seat, CancellationToken cancellationToken)
    {
        try
        {
            var info = await licenses.ActivateOnlineAsync(scope, pluginId, new SeatActivationBody(seatEmail, seat), cancellationToken);
            return info.Details?.Seats.ThisSeat is { } held ? $"seat {held.Seat} activated on this machine for {seatEmail}" : "activated";
        }
        catch (ValidationException ex)
        {
            return "not activated: " + string.Join(" ", ex.Errors.SelectMany(e => e.Value));
        }
    }

    /// <summary>The e-mail the seat is activated for: the given one, the licence e-mail, the acting administrator's, or the first enabled administrator's.</summary>
    private async Task<string> SeatEmailAsync(AccessScope scope, CloudConnectionState state, string? preferred, CancellationToken cancellationToken)
    {
        var candidates = new List<string?> { preferred, state.LicenseEmail, await ScopeEmailAsync(scope, cancellationToken) };
        candidates.AddRange(await (from u in db.Users.AsNoTracking()
                                   join ur in db.UserRoles.AsNoTracking() on u.Id equals ur.UserId
                                   join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                                   where r.Name == Roles.Administrator && u.IsEnabled && u.Email != null
                                   orderby u.UserName
                                   select u.Email).Take(5).ToListAsync(cancellationToken));
        foreach (var candidate in candidates.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
            if ((await accounts.MatchSeatAsync(candidate, cancellationToken)).Matched) return candidate;
        throw ValidationException.For("licenseEmail", ServiceMessages.CloudSeatEmailMissing);
    }

    /// <summary>The e-mail Checkout is prefilled with: the licence e-mail, else the first enabled administrator's (null when there is none).</summary>
    private Task<string?> SuggestedEmailAsync(CloudConnectionState state, CancellationToken cancellationToken) => SeatEmailOrNullAsync(SystemScope, state, cancellationToken);

    /// <summary><see cref="SeatEmailAsync"/>, or null when no account of this installation has a matching e-mail.</summary>
    private async Task<string?> SeatEmailOrNullAsync(AccessScope scope, CloudConnectionState state, CancellationToken cancellationToken)
    {
        try { return await SeatEmailAsync(scope, state, null, cancellationToken); }
        catch (ValidationException) { return null; }
    }

    private async Task<string?> ScopeEmailAsync(AccessScope scope, CancellationToken cancellationToken) =>
        scope.UserId is { Length: > 0 } id && id != "local"
            ? await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.Email).FirstOrDefaultAsync(cancellationToken)
            : null;

    private string Token(CloudConnectionState state, string requiredScope)
    {
        if (!state.Linked) throw ValidationException.For("cloud", ServiceMessages.CloudNotLinked);
        var token = store.Unprotect(state.ProtectedToken) ?? throw ValidationException.For("cloud", ServiceMessages.CloudTokenUnreadable);
        if (!HasScope(state, requiredScope)) throw ValidationException.For("cloud", ServiceMessages.Format(ServiceMessages.CloudInsufficientScope, requiredScope));
        return token;
    }

    private static bool HasScope(CloudConnectionState state, string scope) =>
        state.Scope is null || state.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(scope, StringComparer.Ordinal);

    /// <summary>
    /// Like <see cref="HasScope"/> but never fail-open on a missing scope string (purchase-token and licence-key recovery links never
    /// record one; an older device-flow cloud that never named its scopes falls back to <see cref="CloudProtocol.LegacyDefaultScopes"/>,
    /// also missing here): for a scope with real privacy stakes (client agent devices), "we do not know what was granted" must mean
    /// "not granted", never "assume everything".
    /// </summary>
    private static bool HasExplicitScope(CloudConnectionState state, string scope) =>
        state.Scope is not null && state.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(scope, StringComparer.Ordinal);

    private Exception Failure<T>(CloudResult<T> result, string field) => ValidationException.For(field, FailureMessage(result));

    internal static string FailureMessage<T>(CloudResult<T> result) => result.Outcome switch
    {
        CloudOutcome.Unreachable => ServiceMessages.Format(ServiceMessages.CloudUnreachable, result.Host),
        CloudOutcome.InvalidAnswer => ServiceMessages.Format(ServiceMessages.CloudInvalidAnswer, result.Host),
        _ when result.Problem?.Status == 401 => ServiceMessages.CloudTokenRejected,
        _ when result.Problem?.Code == CloudErrors.InsufficientScope => ServiceMessages.Format(ServiceMessages.CloudInsufficientScope, Clip(result.Problem.Detail, 100) ?? ""),
        _ => ServiceMessages.Format(ServiceMessages.CloudRefused, result.Host, result.Code, Clip(result.Problem?.Detail ?? result.Problem?.Title ?? result.Code, 300)),
    };

    private static string Detail<T>(CloudResult<T> result) =>
        (result.HttpStatus is { } status ? $" (HTTP {status})" : "") + (result.Problem?.Detail is { } detail ? " - " + Clip(detail, 300) : "") +
        (result.Error is { } error ? " - " + Clip(error, 300) : "");

    /// <summary>A problem code as a usage-statistics key part (known codes only; everything else is <c>other</c>).</summary>
    private static string CodeBucket(string code) => code switch
    {
        CloudErrors.NonCommercialConfirmationRequired or CloudErrors.TermsOutdated or CloudErrors.FreeLicenseOwned or CloudErrors.PluginBecamePaid
            or CloudErrors.TrialsClosed or CloudErrors.TrialUnavailable or CloudErrors.TrialAlreadyUsed or CloudErrors.TrialRefused or CloudErrors.TrialRateLimited
            or CloudErrors.PaymentMethodRequired or CloudErrors.EmailDomainBlocked or CloudErrors.HardwareInvalid => code,
        _ => "other",
    };

    private static byte[] Decode(string base64)
    {
        try { return Convert.FromBase64String(base64); }
        catch (FormatException) { throw ValidationException.For("license", ServiceMessages.CloudLicenseInvalidFile); }
    }

    private Task AuditAsync(AccessScope scope, string action, string target, bool success, string details, CancellationToken cancellationToken) =>
        PluginAccess.AuditAsync(audit, scope, action, target, success, details, cancellationToken);

    /// <summary>
    /// Whether a plugin of the cloud catalog can be used here: the cloud's plugins are first-party, so the plugin API its package needs must be
    /// present and the signed catalog must not block its version (revoked, withdrawn, below the minimum version); it is tested with this
    /// ContextIndex when it was built for it or verified with it. Its declared operating systems and architectures must fit this computer.
    /// </summary>
    internal static PluginCompatibilityInfo CompatibilityOf(CloudCatalogPlugin plugin)
    {
        var platform = PluginPlatformCompatibility.Evaluate(Requirements(plugin.Compatibility), PluginHostPlatformProvider.Current());
        return PluginCompatibility.Evaluate(firstParty: true, plugin.Package?.Version ?? plugin.Version, plugin.PluginApi, platform,
            release: PluginReleaseInfo.From(plugin.Id, plugin.MinimumVersion, plugin.Versions));
    }

    /// <summary>The catalog's <c>compatibility {os, arch}</c> (strings or lists) as plugin requirements; null when nothing is declared.</summary>
    internal static PluginRequirements? Requirements(JsonElement? compatibility)
    {
        if (compatibility is not { ValueKind: JsonValueKind.Object } element) return null;
        var os = Values(element, "os");
        var arch = Values(element, "arch");
        if (os is null && arch is null) return null;
        var requirements = new PluginRequirements(os, arch, null, null, null);
        return PluginPlatformCompatibility.Validate(requirements).Count == 0 ? requirements : null;

        static IReadOnlyList<string>? Values(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value)) return null;
            var list = value.ValueKind switch
            {
                JsonValueKind.String => [value.GetString()!],
                JsonValueKind.Array => value.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!).ToList(),
                _ => new List<string>(),
            };
            return list.Count == 0 ? null : list.Take(10).ToList();
        }
    }

    /// <summary>Refuses a licence or download action for a plugin that is not compatible (listed with its reason, never hidden). Audited.</summary>
    internal static async Task EnsureCompatibleAsync(IAuditLog audit, FeatureUsageCounters? usage, AccessScope scope, CloudCatalogPlugin plugin, string action,
        CancellationToken cancellationToken)
    {
        var compatibility = CompatibilityOf(plugin);
        if (compatibility.Compatible) return;
        await PluginAccess.AuditAsync(audit, scope, "plugin.compatibility.blocked", $"{plugin.Id} {plugin.Package?.Version ?? plugin.Version}", false,
            $"{action}: {compatibility.Code}: {compatibility.Message}", cancellationToken);
        usage?.Count(FeatureUsageKeys.Feature, "plugin-compatibility.blocked." + compatibility.Code);
        throw ValidationException.For("pluginId", compatibility.Message!);
    }

    private Task EnsureCompatibleAsync(AccessScope scope, CloudCatalogPlugin plugin, string action, CancellationToken cancellationToken) =>
        EnsureCompatibleAsync(audit, usage, scope, plugin, action, cancellationToken);

    private void Count(string name) => usage?.Count(FeatureUsageKeys.Feature, name);

    private static string InstanceName()
    {
        var name = "ContextIndex on " + Environment.MachineName;
        return name.Length > 100 ? name[..100] : name;
    }

    private static string Host(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : "the cloud";

    private static string? HttpsOrNull(string? url) =>
        url is { Length: <= 500 } && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? url : null;

    private string? DeviceVerificationUrl(string? url) =>
        url is { Length: <= 500 } && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? url : null;

    private static string Safe(string value)
    {
        var text = new string(value.Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_').ToArray());
        return text.Length == 0 ? "license" : text.Length > 40 ? text[..40] : text;
    }

    internal static string? Clip(string? text, int max = 300)
    {
        if (text is null) return null;
        var clean = new string(text.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return clean.Length > max ? clean[..max] : clean;
    }
}
