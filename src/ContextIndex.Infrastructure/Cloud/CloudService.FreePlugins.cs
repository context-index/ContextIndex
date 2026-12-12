// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Licensing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>
/// Free-plugin licences (owner decision 2026-12-03): a free plugin needs a licence for this computer, which the cloud issues without any
/// confirmation (licence kind <c>free</c>, edition Free, commercial use included). ContextIndex requests it automatically when an administrator
/// installs a free plugin (<see cref="IFreePluginLicenseRequester"/>), for free plugins installed before on the next maintenance pass while
/// online, and renews it automatically while online and while the plugin is installed and free. Offline an activated licence works like a paid
/// one (until its expiry plus grace). Every request is audited (<c>cloud.free-plugin-license.*</c>, old → new) and counted (counts only).
/// </summary>
public sealed partial class CloudService : IFreePluginLicenseRequester
{
    /// <summary>
    /// Requests (or renews) the free-plugin licence of an installed free plugin now ("Get the free licence"): installed and its seat activated
    /// online. Audited with the outcome.
    /// </summary>
    public async Task<CloudLicenseResult> RequestFreePluginLicenseAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        await EnsureInstalledFreeAsync(pluginId, cancellationToken);
        await EnsureStatementAsync(scope, pluginId, "cloud.free-plugin-license.requested", "free-plugin licence", cancellationToken);
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        return await FreePluginLicenseCoreAsync(scope, pluginId, await SeatEmailOrNullAsync(scope, state, cancellationToken), "administrator", cancellationToken);
    }

    /// <summary>An installed free plugin, else a validation error on <c>pluginId</c>.</summary>
    private async Task EnsureInstalledFreeAsync(string? pluginId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(pluginId) || !(await InstalledFreePluginsAsync(cancellationToken)).Contains(pluginId))
            throw ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudFreePluginLicenseNotFree, Clip(pluginId, 100) ?? ""));
    }

    /// <summary>
    /// The automatic request after an administrator installed a free plugin (no extra click); a failure is retried by the maintenance pass.
    /// Without a free-licence statement for the current licence terms nothing is requested (<see cref="StatementRequired"/>; the CLI and the
    /// upload dialog then ask for it).
    /// </summary>
    public async Task<string> RequestAfterInstallAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken)
    {
        if (!Enabled) return "off";
        try
        {
            // A paid plugin with a basic level gets the free licence only when the catalog offers that level for it.
            if (!(await InstalledFreePluginsAsync(cancellationToken)).Contains(pluginId)) return "not-offered";
            var state = await store.ReadConnectionAsync(db, cancellationToken);
            if (state.FreeLicenses.TryGetValue(pluginId, out var held) && held.Kind == CloudFreeLicenseKinds.Free && held.ExpiresAt > Now && held.LastError is null)
                return "held";
            if (MissingStatement(state, await CurrentTermsVersionAsync(state, cancellationToken)) is { } missing)
            {
                await HoldBackAsync(scope, state, pluginId, "install", missing, cancellationToken);
                return StatementRequired;
            }
            await FreePluginLicenseCoreAsync(scope, pluginId, await SeatEmailOrNullAsync(scope, state, cancellationToken), "install", cancellationToken);
            return "issued";
        }
        catch (Exception ex) when (ex is ValidationException or CloudUnavailableException or NotFoundException)
        {
            // A refusal or a missing connection is recorded with its code by the request itself; a licence that belongs to an account needs a seat e-mail.
            if (ex is ValidationException { Errors: var errors } && errors.ContainsKey("licenseEmail"))
                await RememberAttemptAsync(pluginId, "no-seat-email", "install", cancellationToken);
            logger.LogInformation("The free licence of {PluginId} could not be requested after the install (retried automatically): {Message}", pluginId, ex.Message);
            return "failed";
        }
    }

    /// <summary>
    /// The ids of the installed plugins that need the free licence, approved or not: the free plugins (manifest <c>pricing.model</c>
    /// <c>free</c>) and the paid plugins with a basic level (<c>pricing.basicLevel</c>) whose catalog entry offers the free licence of that level
    /// (<see cref="CloudCatalogLicensingModel.Levels"/>). A plugin without the manifest declaration never gets it: its code does not check the
    /// licence's features. Empty when plugins are off or the directory cannot be read.
    /// </summary>
    internal async Task<IReadOnlySet<string>> InstalledFreePluginsAsync(CancellationToken cancellationToken)
    {
        if (services.GetService<PluginRuntime>() is not { Options.Enabled: true } runtime) return new HashSet<string>(StringComparer.Ordinal);
        List<(string Id, PluginPricing Pricing)> manifests;
        try
        {
            manifests = runtime.Scan().Packages.Where(p => p.Manifest is { Id.Length: > 0, Pricing: not null }).Select(p => (p.Manifest!.Id!, p.Manifest.Pricing!)).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogInformation("The plugins directory could not be read for the free licences: {Message}", ex.Message);
            return new HashSet<string>(StringComparer.Ordinal);
        }
        var levels = manifests.Any(m => m.Pricing.BasicLevel) ? await BasicLevelOffersAsync(cancellationToken) : new HashSet<string>(StringComparer.Ordinal);
        return manifests.Where(m => m.Pricing.UsesFreeLicence(levels.Contains(m.Id))).Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The plugins whose catalog entry (of this version) offers the free licence of a basic level.</summary>
    private async Task<HashSet<string>> BasicLevelOffersAsync(CancellationToken cancellationToken)
    {
        var catalog = await VisibleCatalogAsync(cancellationToken);
        if (catalog.HostVersion != CloudClient.HostVersion) return new HashSet<string>(StringComparer.Ordinal);
        return catalog.Plugins.Where(p => p.Id is { Length: > 0 } && p.State != "retired" && p.FreeLicense?.Available == true && LicensingOf(p) is { HasLevels: true })
            .Select(p => p.Id!).ToHashSet(StringComparer.Ordinal);
    }

    private async Task<CloudLicenseResult> FreePluginLicenseCoreAsync(AccessScope scope, string pluginId, string? seatEmail, string trigger, CancellationToken cancellationToken)
    {
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var action = trigger == "renewal" ? "cloud.free-plugin-license.renewed" : "cloud.free-plugin-license.requested";
        // The free licence never replaces a better one (a trial, a paid licence): the free-licence state is dropped instead.
        if (await BetterLicenceInstalledAsync(pluginId, state.FreeLicenses.GetValueOrDefault(pluginId), cancellationToken) is { } better)
        {
            await DropFreeLicenceStateAsync(pluginId, cancellationToken);
            await AuditAsync(scope, action, pluginId, false, $"free-plugin licence of {pluginId} ({trigger}): not requested; the {better} stays installed", cancellationToken);
            throw ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudFreePluginLicenseNotNeeded, pluginId));
        }
        var instance = await identity.GetAsync(cancellationToken);
        var token = store.Unprotect(state.ProtectedToken);
        var how = How(trigger);
        var result = await client.PostAsync<CloudFreeLicense>("api/v1/free-plugin-licenses", new { pluginId, buildAttestation = build?.Attestation, instanceId = instance, declaration = DeclarationPayload(state) },
            token, cancellationToken);
        var now = Now;
        var previous = state.FreeLicenses.GetValueOrDefault(pluginId);
        await RecordContactAsync(result, cancellationToken, s =>
        {
            if (result.Succeeded) return s;
            var attempts = new Dictionary<string, CloudFreePluginAttempt>(s.FreePluginAttempts, StringComparer.Ordinal) { [pluginId] = new(now, result.Code, trigger) };
            s = s with { FreePluginAttempts = attempts };
            // A renewal of the free-plugin licence that failed: shown on the plugin's card. A Personal licence of the plugin keeps its own state.
            if (!s.FreeLicenses.TryGetValue(pluginId, out var free) || free.Kind != CloudFreeLicenseKinds.Free) return s;
            var code = result.Problem?.Code;
            free = free with
            {
                LastAttemptAt = now, LastError = result.Code,
                BecamePaid = code == CloudErrors.PluginBecamePaid || free.BecamePaid,
                StoreUrl = code == CloudErrors.PluginBecamePaid ? HttpsOrNull(result.Problem?.Text("storeUrl")) ?? free.StoreUrl : free.StoreUrl,
                PromotionCode = code == CloudErrors.PluginBecamePaid ? Clip(result.Problem?.Text("promotionCode"), 60) ?? free.PromotionCode : free.PromotionCode,
            };
            return s with { FreeLicenses = new Dictionary<string, CloudFreeLicenseState>(s.FreeLicenses, StringComparer.Ordinal) { [pluginId] = free } };
        });
        if (!result.Succeeded || result.Value is not { File.Length: > 0 } issued)
        {
            Count(trigger == "renewal" ? "commerce.free-plugin-license.renewal-failed" : "commerce.free-plugin-license.refused");
            if (result.Problem?.Code is { } refusal) Count("commerce.free-plugin-license.refused." + CodeBucket(refusal));
            await AuditAsync(scope, action, pluginId, false, $"free-plugin licence of {pluginId} ({how}): not issued; {result.Code}" + Detail(result) +
                                                             (previous is null ? "" : $"; the {previous.Kind} licence {previous.LicenseId} until {previous.ExpiresAt:u} stays"), cancellationToken);
            throw result.Problem?.Code == CloudErrors.PluginBecamePaid
                ? ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudFreePluginBecamePaid, pluginId))
                : result.Problem?.Code == CloudErrors.FreeLicenseOwned ? ValidationException.For("pluginId", ServiceMessages.CloudFreeLicenseOwned)
                : Failure(result, "pluginId");
        }
        var file = Decode(issued.File);
        var payload = LicenseVerifier.Peek(file).Payload;
        // No account involved (contract 8a): the licence carries the placeholder customer e-mail of this installation's anonymous record, and its seat
        // is activated for that e-mail; this installation confirms it with its hardware-bound seat, so no account e-mail is needed (a fresh install).
        // A licence that belongs to an account needs the e-mail of an account of this installation or, since a linked installation always gets its
        // free licence in the name of the linked account (downloads need the link), that account's e-mail, confirmed by the link.
        if (payload?.Customer?.Email is { } customer && LicenseEditions.IsAnonymousPersonalEmail(customer))
            seatEmail = seatEmail is null || LicenseEditions.IsAnonymousPersonalEmail(seatEmail) ? customer : seatEmail;
        else if (seatEmail is null || LicenseEditions.IsAnonymousPersonalEmail(seatEmail))
        {
            seatEmail = await SeatEmailOrNullAsync(scope, state, cancellationToken)
                        ?? (state.Linked && state.AccountEmail is { } account && string.Equals(account.Trim(), payload?.Customer?.Email?.Trim(), StringComparison.OrdinalIgnoreCase)
                            ? account.Trim() : null);
            if (seatEmail is null)
            {
                await AuditAsync(scope, action, pluginId, false, $"free-plugin licence {issued.LicenseId} of {pluginId} ({how}): issued for {payload?.Customer?.Email ?? "an account"}, " +
                                                                 "not installed; no account of this installation has a matching e-mail for the seat", cancellationToken);
                throw ValidationException.For("licenseEmail", ServiceMessages.CloudSeatEmailMissing);
            }
        }
        var (installed, activation) = await InstallAndActivateAsync(scope, pluginId, file, $"free-{Safe(pluginId)}.cilic", seatEmail, null, cancellationToken);
        var record = new CloudFreeLicenseState
        {
            Kind = CloudFreeLicenseKinds.Free, PluginId = pluginId, SubscriptionId = issued.SubscriptionId, LicenseId = issued.LicenseId, ExpiresAt = issued.ExpiresAt,
            RenewAfter = issued.RenewAfter ?? (payload is { ExpiresAt: { } expires } ? payload.IssuedAt + (expires - payload.IssuedAt) / 2 : null),
            SeatEmail = seatEmail, LastRenewalAt = now, LastAttemptAt = now, DeclarationSent = state.FreeLicenseDeclaration?.Key,
        };
        await store.UpdateConnectionAsync(db, scope.DisplayName, s => s with
        {
            DeclarationTermsVersionNow = issued.Declaration?.CurrentTermsVersion ?? s.DeclarationTermsVersionNow,
            FreeLicenses = new Dictionary<string, CloudFreeLicenseState>(s.FreeLicenses, StringComparer.Ordinal) { [pluginId] = record },
            FreePluginAttempts = new Dictionary<string, CloudFreePluginAttempt>(s.FreePluginAttempts.Where(a => a.Key != pluginId), StringComparer.Ordinal),
        }, cancellationToken);
        Count(issued.Renewed ? "commerce.free-plugin-license.renewed" : "commerce.free-plugin-license.issued");
        if (trigger is "install" or "start" or "upgrade") Count("commerce.free-plugin-license.automatic." + trigger);
        var grace = issued.GraceDays ?? payload?.GraceDays ?? 0;
        await AuditAsync(scope, action, pluginId, true,
            $"free-plugin licence {issued.LicenseId} of {pluginId} ({how}; {(issued.Renewed ? "renewed" : "new")}, commercial use included): " +
            $"{(previous is null ? "none" : $"{previous.Kind} {previous.LicenseId} until {previous.ExpiresAt:u}")} → free {issued.LicenseId} until {issued.ExpiresAt:u}" +
            $" (offline {grace} more day(s))" + (record.RenewAfter is { } renew ? $", renewed automatically after {renew:u} while online" : "") +
            (issued.PreviousKind is { } kind && kind != CloudFreeLicenseKinds.Free ? $"; the cloud turned the {kind} licence into the free-plugin licence" : "") +
            DeclarationAudit(state, previous, issued.Declaration) + $"; seat: {activation}", cancellationToken);
        return new CloudLicenseResult(pluginId, issued.LicenseId, issued.SubscriptionId, issued.Edition ?? LicenseEditions.Free, issued.ExpiresAt, record.RenewAfter,
            issued.Renewed, activation, installed);
    }

    /// <summary>
    /// The installed licence the free licence must not replace, described for the audit; null when the free licence may be installed: no
    /// usable licence, the held free one itself, or another free-of-charge licence (a free Personal licence, turned into the free-plugin
    /// licence). A usable trial or paid licence (Personal Plus included) is better: a scenario G free licence carries the basic level only.
    /// </summary>
    private async Task<string?> BetterLicenceInstalledAsync(string pluginId, CloudFreeLicenseState? held, CancellationToken cancellationToken)
    {
        if ((await licenses.GetAsync(pluginId, cancellationToken)) is not { Installed: true } info) return null;
        if (!(info.HostState is { } host ? PluginLicenseStates.IsUsable(host) : info.Status?.IsUsable == true)) return null;
        if (held is { Kind: CloudFreeLicenseKinds.Free } && info.LicenseId is { } id && string.Equals(id, held.LicenseId, StringComparison.Ordinal)) return null;
        if (await InstalledPayloadAsync(pluginId, cancellationToken) is not { } payload) return null;
        if (payload.IsFreeOfCharge && !payload.IsTrial) return null;
        return (payload.IsTrial ? "trial licence " : "licence ") + payload.LicenseId;
    }

    /// <summary>
    /// Forgets the held free licence of a plugin of the given kind (default: the free-plugin licence) when a trial or another licence replaced
    /// it: no renewal of it any more.
    /// </summary>
    private Task DropFreeLicenceStateAsync(string pluginId, CancellationToken cancellationToken, string kind = CloudFreeLicenseKinds.Free) =>
        store.UpdateConnectionAsync(db, "system", s => s.FreeLicenses.TryGetValue(pluginId, out var free) && free.Kind == kind
            ? s with { FreeLicenses = new Dictionary<string, CloudFreeLicenseState>(s.FreeLicenses.Where(f => f.Key != pluginId), StringComparer.Ordinal) }
            : s, cancellationToken);

    private static string How(string trigger) => trigger switch
    {
        "install" => "requested automatically after the install",
        "start" => "requested automatically (installed before, first pass while online)",
        "upgrade" => "requested automatically in place of the Personal licence",
        "renewal" => "renewed automatically while online",
        _ => "requested by an administrator",
    };

    private async Task RememberAttemptAsync(string pluginId, string error, string trigger, CancellationToken cancellationToken)
    {
        var now = Now;
        await store.UpdateConnectionAsync(db, "system", s => s with
        {
            FreePluginAttempts = new Dictionary<string, CloudFreePluginAttempt>(s.FreePluginAttempts, StringComparer.Ordinal) { [pluginId] = new(now, error, trigger) },
        }, cancellationToken);
    }

    /// <summary>
    /// The free plugins of the maintenance pass: renews the due free-plugin licences of installed free plugins, turns the Personal licence of
    /// an installed free plugin into a free-plugin licence, and requests the first licence of free plugins installed without one (installed
    /// before this change, or the request after the install failed). Throttled per plugin to the check interval after a failure.
    /// </summary>
    private async Task<(int Done, int Failed)> MaintainFreePluginsAsync(CloudConnectionState state, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var installed = await InstalledFreePluginsAsync(cancellationToken);
        if (installed.Count == 0) return (0, 0);
        var retryAfter = TimeSpan.FromMinutes(Math.Clamp(Settings.CheckIntervalMinutes, 5, 1440));
        int done = 0, failed = 0;
        // Why a NEW free licence may not be requested (no statement for the current licence terms); looked up once, when needed.
        string? missing = null;
        var missingKnown = false;
        foreach (var pluginId in installed.OrderBy(id => id, StringComparer.Ordinal))
        {
            state.FreeLicenses.TryGetValue(pluginId, out var held);
            string trigger;
            if (held is { Kind: CloudFreeLicenseKinds.Free })
            {
                // Due, or the free-licence declaration changed since its last request (the cloud records the new one).
                var due = (held.RenewAfter is { } after ? now >= after : now >= held.ExpiresAt - RenewalMargin)
                          || state.FreeLicenseDeclaration is { } declared && held.DeclarationSent != declared.Key;
                if (!due || held.BecamePaid) continue;
                if (held.LastAttemptAt is { } last && held.LastError is not null && now - last < retryAfter) continue;
                // A trial or another licence installed since (by hand, or a bought one): the free licence is not renewed over it.
                if (await BetterLicenceInstalledAsync(pluginId, held, cancellationToken) is { } better)
                {
                    await DropFreeLicenceStateAsync(pluginId, cancellationToken);
                    logger.LogInformation("The free licence of {PluginId} is not renewed: the {Licence} is installed", pluginId, better);
                    continue;
                }
                trigger = "renewal";
            }
            else
            {
                if (state.FreePluginAttempts.TryGetValue(pluginId, out var attempt) && attempt.Error != StatementRequired && now - attempt.At < retryAfter) continue;
                // A licence installed by hand (for example a paid one) that is usable: nothing to request.
                if (held is null && (await licenses.GetAsync(pluginId, cancellationToken)) is { Installed: true } info
                    && (info.HostState is { } host ? PluginLicenseStates.IsUsable(host) : info.Status?.IsUsable == true)) continue;
                if (held is not null && await BetterLicenceInstalledAsync(pluginId, held, cancellationToken) is not null) continue;
                trigger = held is null ? "start" : "upgrade";
                // A NEW free licence needs the free-licence statement for the current licence terms (owner answers 2 and 22); renewals above
                // go on without it (or with the statement made for older terms).
                if (!missingKnown)
                {
                    missing = MissingStatement(state, await CurrentTermsVersionAsync(state, cancellationToken));
                    missingKnown = true;
                }
                if (missing is not null)
                {
                    await HoldBackAsync(SystemScope, state, pluginId, trigger, missing, cancellationToken);
                    continue;
                }
            }
            try
            {
                await FreePluginLicenseCoreAsync(SystemScope, pluginId, held?.SeatEmail ?? await SeatEmailOrNullAsync(SystemScope, state, cancellationToken), trigger, cancellationToken);
                done++;
            }
            catch (Exception ex) when (ex is ValidationException or CloudUnavailableException or NotFoundException)
            {
                failed++;
                if (trigger != "renewal" && ex is ValidationException { Errors: var errors } && errors.ContainsKey("licenseEmail"))
                    await RememberAttemptAsync(pluginId, "no-seat-email", trigger, cancellationToken);
                logger.LogInformation("The free licence of {PluginId} ({Trigger}) failed: {Message}", pluginId, trigger, ex.Message);
            }
        }
        return (done, failed);
    }
}
