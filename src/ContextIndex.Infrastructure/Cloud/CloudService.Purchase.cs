// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Licensing;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>
/// In-app purchases (contract §5) and the licence-key recovery (§4): Business (the default) or Professional, device seats, user seats for
/// plugins licensed per device and per user, CHF or USD, the administrator's e-mail prefilled in Stripe Checkout and confirmed, the warning
/// when this device already holds a seat of the plugin, polling until the payment arrived (then the installation is linked, the licences are
/// installed and the licence key is shown until dismissed). The licence key is never written to the audit log or the logs (masked).
/// </summary>
public sealed partial class CloudService
{
    /// <summary>The most device seats one purchase may ask for (the cloud's limit).</summary>
    public const int MaxPurchaseSeats = 100;
    /// <summary>The most user seats one purchase may ask for.</summary>
    public const int MaxUserSeats = 1000;

    internal static CloudPendingPurchase PendingInfo(CloudPendingPurchaseState p) =>
        new(p.PluginId, p.PluginName, p.Edition, p.Seats, p.UserSeats, p.Currency, p.Email, p.CheckoutUrl, p.StartedAt, p.StartedBy, p.ExpiresAt, p.Interval, p.DeviceAlreadyLicensed);

    /// <summary>
    /// Starts an in-app purchase: checks the edition, seats, user seats and currency against the signed catalog, warns when this device is
    /// already licensed, and asks the cloud for a Stripe Checkout (prefilled with the confirmed e-mail). Accounts mode needs a linked
    /// installation first. Audited (<c>cloud.purchase.started</c>).
    /// </summary>
    public async Task<CloudPurchaseResult> StartPurchaseAsync(AccessScope scope, string pluginId, CloudPurchaseRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var plugin = await CatalogPluginAsync(pluginId, cancellationToken);
        var name = plugin.Name ?? pluginId;
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        if (!plugin.IsTest && state.Status?.SalesOpen == false) throw ValidationException.For("pluginId", ServiceMessages.CloudSalesClosed);
        if (!plugin.ForSale || plugin.State == "retired") throw ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudNotForSale, name));
        // The paid Personal edition (one person, non-commercial use) only when the plugin's licensing settings give it a price (2026-12-11).
        var personalPaid = LicensingOf(plugin)?.Personal == "paid" && plugin.Audience != "business";
        var edition = string.IsNullOrWhiteSpace(request.Edition) ? LicenseEditions.Business
            : string.Equals(request.Edition.Trim(), LicenseEditions.Professional, StringComparison.OrdinalIgnoreCase) ? LicenseEditions.Professional
            : string.Equals(request.Edition.Trim(), LicenseEditions.Business, StringComparison.OrdinalIgnoreCase) ? LicenseEditions.Business
            : string.Equals(request.Edition.Trim(), LicenseEditions.Personal, StringComparison.OrdinalIgnoreCase) && personalPaid ? LicenseEditions.Personal : null;
        if (edition == LicenseEditions.Personal && !request.NonCommercial)
            throw ValidationException.For("nonCommercial", ServiceMessages.Format(ServiceMessages.CloudPersonalNonCommercialRequired, name));
        // The edition's device prices, shortest billing period first (monthly before every 3 / 6 months before yearly; 2026-11-29).
        var candidates = edition is null || (edition == LicenseEditions.Professional && plugin.Audience == "business") ? new List<CloudCatalogPrice>()
            : (plugin.Prices ?? []).Where(p => p.Edition == edition && p.PlanId is { Length: > 0 } && (p.SeatType ?? "device") == "device")
                .OrderBy(p => CloudBillingPeriod.ApproxDays(p.Interval, p.IntervalCount)).ToList();
        if (candidates.Count == 0) throw ValidationException.For("edition", ServiceMessages.Format(ServiceMessages.CloudEditionUnavailable, name, Clip(request.Edition, 40) ?? ""));
        var wantsPeriod = !string.IsNullOrWhiteSpace(request.Interval) || request.IntervalCount is not null;
        var price = !wantsPeriod ? candidates[0]
            : candidates.FirstOrDefault(p => CloudBillingPeriod.Same(p.Interval, p.IntervalCount, string.IsNullOrWhiteSpace(request.Interval) ? candidates[0].Interval : request.Interval,
                request.IntervalCount));
        if (price is null)
            throw ValidationException.For("interval", ServiceMessages.Format(ServiceMessages.CloudBillingPeriodUnavailable, name, edition!));
        var period = CloudBillingPeriod.Describe(price.Interval, price.IntervalCount);
        var maxSeats = Math.Clamp(price.MaxQuantity, 1, MaxPurchaseSeats);
        var seats = edition is LicenseEditions.Professional or LicenseEditions.Personal ? 1 : request.Seats;
        if (seats < 1 || seats > maxSeats) throw ValidationException.For("seats", ServiceMessages.Format(ServiceMessages.CloudPurchaseSeats, maxSeats));
        int? userSeats = null;
        if (plugin.Licensing == "device+users")
        {
            if (request.UserSeats is not { } users || users < 1 || users > MaxUserSeats)
                throw ValidationException.For("userSeats", ServiceMessages.Format(ServiceMessages.CloudUserSeatsRequired, name, MaxUserSeats));
            userSeats = users;
        }
        var currency = string.IsNullOrWhiteSpace(request.Currency) ? null : request.Currency.Trim().ToLowerInvariant();
        if (currency is not null && !(currency is "chf" or "usd" && (price.Amounts is null || price.Amounts.ContainsKey(currency))))
            throw ValidationException.For("currency", ServiceMessages.CloudCurrencyInvalid);
        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        if (email is null || email.Length > 254 || !email.Contains('@', StringComparison.Ordinal) || !request.EmailConfirmed)
            throw ValidationException.For("email", ServiceMessages.CloudPurchaseEmailRequired);
        var token = store.Unprotect(state.ProtectedToken);
        var accounts = state.Status is null || (state.Status.AccountMode != "none" && state.Status.PurchaseNeedsAccount);
        if (token is null && accounts) throw ValidationException.For("cloud", ServiceMessages.CloudPurchaseNeedsLink);
        var localWarning = await HoldsPaidSeatAsync(pluginId, cancellationToken);
        var instance = await identity.GetAsync(cancellationToken);
        var device = await DeviceFingerprintAsync(cancellationToken);
        var result = await client.PostAsync<CloudPurchaseStart>("api/v1/purchases",
            new
            {
                buildAttestation = build?.Attestation, planId = price.PlanId, seats, userSeats, instanceName = InstanceName(), instanceId = instance, email, currency, device,
                // The Personal edition's non-commercial confirmation (required above): recorded by the cloud with the order.
                nonCommercialUse = edition == LicenseEditions.Personal ? true : (bool?)null,
            }, token, cancellationToken);
        await RecordContactAsync(result, cancellationToken);
        var what = $"{edition} of {pluginId}: {seats} device seat(s)" + (userSeats is { } u ? $", {u} user seat(s)" : "") + $", plan {price.PlanId} (billed every {period}), currency {currency ?? "chosen at checkout"}, " +
                   $"licence e-mail {email} (confirmed)" + (edition == LicenseEditions.Personal ? ", non-commercial use confirmed" : "");
        if (!result.Succeeded || result.Value is not { PollToken.Length: > 0 } started || HttpsOrNull(started.CheckoutUrl) is not { } checkout)
        {
            Count("commerce.purchase.refused");
            if (result.Problem?.Code is { } refusal) Count("commerce.purchase.refused." + PurchaseBucket(refusal));
            await AuditAsync(scope, "cloud.purchase.started", pluginId, false, $"{what}: no checkout; {result.Code}" + Detail(result), cancellationToken);
            throw PurchaseFailure(result, name, maxSeats);
        }
        var now = Now;
        var interval = Math.Clamp(started.Interval, 1, 60);
        var pending = new CloudPendingPurchaseState
        {
            ProtectedPollToken = store.Protect(started.PollToken), PurchaseId = Clip(started.PurchaseId, 100) ?? "", PluginId = pluginId, PluginName = Clip(name, 200), Edition = edition!,
            PlanId = price.PlanId!, Seats = seats, UserSeats = userSeats, Currency = currency, Email = email, CheckoutUrl = checkout, StartedAt = now, StartedBy = scope.DisplayName,
            ExpiresAt = now.AddSeconds(Math.Clamp(started.ExpiresIn, 300, 7 * 86400)), Interval = interval, NextPollAt = now.AddSeconds(interval),
            DeviceAlreadyLicensed = started.DeviceAlreadyLicensed || localWarning,
        };
        var previous = state.PendingPurchase;
        await store.UpdateConnectionAsync(db, scope.DisplayName, s => s with { PendingPurchase = pending }, cancellationToken);
        Count("commerce.purchase.started");
        Count(edition switch { LicenseEditions.Professional => "commerce.purchase.started.professional", LicenseEditions.Personal => "commerce.purchase.started.personal", _ => "commerce.purchase.started.business" });
        if (userSeats is not null) Count("commerce.purchase.started.user-seats");
        Count("commerce.purchase.started.period." + CloudBillingPeriod.Bucket(price.Interval, price.IntervalCount));
        if (pending.DeviceAlreadyLicensed) Count("commerce.purchase.device-already-licensed");
        await AuditAsync(scope, "cloud.purchase.started", pluginId, true,
            $"{(previous is null ? "no purchase" : $"purchase {previous.PurchaseId} of {previous.PluginId} (replaced)")} → checkout {pending.PurchaseId} for {what}; " +
            $"open in the browser at {Host(checkout)}, valid until {pending.ExpiresAt:u}" + (pending.DeviceAlreadyLicensed ? "; this device already holds a seat (the new seat is for another device)" : ""),
            cancellationToken);
        return new CloudPurchaseResult(false, PendingInfo(pending), null, null, await OverviewAsync(cancellationToken));
    }

    /// <summary>
    /// Polls the purchase once (respecting the cloud's interval). After the payment: stores the instance token encrypted (the installation is
    /// linked), installs the account's licences and activates their seats, and keeps the licence key encrypted until it is dismissed.
    /// Audited when it ends (<c>cloud.purchase.completed</c>).
    /// </summary>
    public async Task<CloudPurchaseResult> PollPurchaseAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        if (state.PendingPurchase is not { } pending) throw ValidationException.For("purchase", ServiceMessages.CloudNoPendingPurchase);
        var now = Now;
        if (now >= pending.ExpiresAt) return await EndPurchaseAsync(scope, pending, "expired_token", cancellationToken);
        if (pending.NextPollAt is { } next && next > now) return await StillPendingAsync(pending, cancellationToken);
        var pollToken = store.Unprotect(pending.ProtectedPollToken);
        if (pollToken is null) return await EndPurchaseAsync(scope, pending, "unreadable", cancellationToken);
        var result = await client.PostAsync<CloudPurchaseToken>("api/v1/purchases/token", new { poll_token = pollToken, buildAttestation = build?.Attestation }, null, cancellationToken);
        if (result.Succeeded && result.Value is { AccessToken.Length: > 0 } paid)
        {
            var before = state.Linked ? $"linked to {state.AccountEmail ?? "(no e-mail)"}" : "not linked";
            var linked = await RecordContactAsync(result, cancellationToken, s => s with
            {
                PendingPurchase = null, ProtectedToken = store.Protect(paid.AccessToken), Scope = s.Linked ? s.Scope : null,
                AccountEmail = s.Linked ? s.AccountEmail : pending.Email, InstanceName = Clip(paid.Instance?.Name, 100) ?? s.InstanceName,
                LinkedAt = s.Linked ? s.LinkedAt : now, LinkedBy = s.Linked ? s.LinkedBy : scope.DisplayName,
            });
            var sync = await ApplyLicensesAsync(scope, linked, paid.Licenses ?? [], cancellationToken);
            var key = Clip(paid.LicenceKey, 200);
            await store.UpdateConnectionAsync(db, scope.DisplayName, s => s with
            {
                LastLicenseSyncAt = now, LastLicenseSyncResult = Summary(sync),
                CompletedPurchase = new CloudCompletedPurchaseState
                {
                    PluginId = pending.PluginId, PluginName = pending.PluginName, Edition = pending.Edition, Seats = pending.Seats, CompletedAt = now,
                    ProtectedLicenceKey = key is null ? null : store.Protect(key), Licenses = Summary(sync),
                },
            }, cancellationToken);
            Count("commerce.purchase.completed");
            await AuditAsync(scope, "cloud.purchase.completed", pending.PluginId, true,
                $"purchase {pending.PurchaseId}: {pending.Edition} of {pending.PluginId}, {pending.Seats} device seat(s)" + (pending.UserSeats is { } u ? $", {u} user seat(s)" : "") +
                $" paid → {before} → linked to the account {linked.AccountEmail ?? "(no e-mail)"}; licence key {MaskKey(key)}; licences: {Summary(sync)}" +
                (sync.Items.Count == 0 ? "" : "; " + string.Join("; ", sync.Items.Take(10).Select(i => $"{i.LicenseId}: {i.Outcome}" + (i.Message is null ? "" : " - " + i.Message)))),
                cancellationToken);
            return new CloudPurchaseResult(true, null, key, sync, await OverviewAsync(cancellationToken));
        }
        switch (result.Problem?.Code)
        {
            case "authorization_pending":
                await RecordContactAsync(result, cancellationToken, s => s with { PendingPurchase = pending with { NextPollAt = now.AddSeconds(pending.Interval) } });
                return await StillPendingAsync(pending, cancellationToken);
            case "slow_down":
                var interval = (int)Math.Clamp(result.Problem?.Number("interval") ?? pending.Interval + 5, 1, 120);
                var slower = pending with { Interval = interval, NextPollAt = now.AddSeconds(interval) };
                await RecordContactAsync(result, cancellationToken, s => s with { PendingPurchase = slower });
                return await StillPendingAsync(slower, cancellationToken);
            case "expired_token" or "invalid_grant":
                await RecordContactAsync(result, cancellationToken);
                return await EndPurchaseAsync(scope, pending, result.Problem!.Code, cancellationToken);
        }
        await RecordContactAsync(result, cancellationToken, s => s with { PendingPurchase = pending with { NextPollAt = now.AddSeconds(pending.Interval) } });
        throw Failure(result, "purchase");
    }

    private async Task<CloudPurchaseResult> StillPendingAsync(CloudPendingPurchaseState pending, CancellationToken cancellationToken)
    {
        // Waiting for the payment changes nothing worth an audit entry; the outcome is audited when the purchase ends.
        AuditContext.NotifyWritten();
        return new CloudPurchaseResult(false, PendingInfo(pending), null, null, await OverviewAsync(cancellationToken));
    }

    private async Task<CloudPurchaseResult> EndPurchaseAsync(AccessScope scope, CloudPendingPurchaseState pending, string code, CancellationToken cancellationToken)
    {
        await store.UpdateConnectionAsync(db, scope.DisplayName, s => s with { PendingPurchase = null }, cancellationToken);
        Count("commerce.purchase.expired");
        await AuditAsync(scope, "cloud.purchase.completed", pending.PluginId, false,
            $"purchase {pending.PurchaseId} of {pending.PluginId} (started {pending.StartedAt:u} by {pending.StartedBy}): {code}; not paid, nothing installed", cancellationToken);
        throw ValidationException.For("purchase", ServiceMessages.CloudPurchaseExpired);
    }

    /// <summary>Forgets a purchase in progress (the checkout page can be closed) and the shown licence key. Audited (<c>cloud.purchase.cleared</c>).</summary>
    public async Task<CloudOverview> ClearPurchaseAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        if (state.PendingPurchase is null && state.CompletedPurchase is null) return await OverviewAsync(cancellationToken);
        await store.UpdateConnectionAsync(db, scope.DisplayName, s => s with { PendingPurchase = null, CompletedPurchase = null }, cancellationToken);
        Count("commerce.purchase.cleared");
        await AuditAsync(scope, "cloud.purchase.cleared", state.PendingPurchase?.PluginId ?? state.CompletedPurchase!.PluginId, true,
            (state.PendingPurchase is { } p ? $"checkout {p.PurchaseId} of {p.PluginId} waiting for the payment → forgotten (a payment made later arrives with the next licence check of the linked account)" : "") +
            (state.CompletedPurchase is { } c ? $"{(state.PendingPurchase is null ? "" : "; ")}licence key of the purchase of {c.PluginId} ({MaskKey(store.Unprotect(c.ProtectedLicenceKey))}) shown → dismissed" : ""),
            cancellationToken);
        return await OverviewAsync(cancellationToken);
    }

    /// <summary>
    /// Links this installation again with the licence key and the e-mail used at checkout (a reinstallation without the account's sign-in),
    /// then installs the account's licences. Audited (<c>cloud.recovered</c>; the key masked).
    /// </summary>
    public async Task<CloudPurchaseResult> RecoverAsync(AccessScope scope, CloudRecoverRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var key = string.IsNullOrWhiteSpace(request.LicenceKey) ? null : request.LicenceKey.Trim();
        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        if (key is null || key.Length > 200 || email is null || email.Length > 254 || !email.Contains('@', StringComparison.Ordinal))
            throw ValidationException.For("licenceKey", ServiceMessages.CloudLicenceKeyRequired);
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var instance = await identity.GetAsync(cancellationToken);
        var result = await client.PostAsync<CloudRecovery>("api/v1/instances/recover", new { buildAttestation = build?.Attestation, licenceKey = key, email, instanceName = InstanceName(), instanceId = instance }, null,
            cancellationToken);
        await RecordContactAsync(result, cancellationToken);
        if (!result.Succeeded || result.Value is not { AccessToken.Length: > 0 } recovered)
        {
            Count("commerce.recover.failed");
            await AuditAsync(scope, "cloud.recovered", client.Host, false, $"licence key {MaskKey(key)} with the e-mail {email}: not linked; {result.Code}" + Detail(result), cancellationToken);
            throw result.Problem?.Code switch
            {
                CloudErrors.LicenceKeyUnknown => ValidationException.For("licenceKey", ServiceMessages.CloudLicenceKeyUnknown),
                _ => Failure(result, "licenceKey"),
            };
        }
        var now = Now;
        var before = state.Linked ? $"linked to {state.AccountEmail ?? "(no e-mail)"}" : "not linked";
        var linked = await store.UpdateConnectionAsync(db, scope.DisplayName, s => s with
        {
            ProtectedToken = store.Protect(recovered.AccessToken), Scope = null, AccountEmail = Clip(email, 254), InstanceName = Clip(recovered.Instance?.Name, 100) ?? InstanceName(),
            LinkedAt = now, LinkedBy = scope.DisplayName, PendingLink = null,
        }, cancellationToken);
        var sync = await ApplyLicensesAsync(scope, linked, recovered.Licenses ?? [], cancellationToken);
        await store.UpdateConnectionAsync(db, "system", s => s with { LastLicenseSyncAt = now, LastLicenseSyncResult = Summary(sync) }, cancellationToken);
        Count("commerce.recover.completed");
        await AuditAsync(scope, "cloud.recovered", client.Host, true,
            $"licence key {MaskKey(key)} with the e-mail {email}: {before} → linked to the account of {email}; licences: {Summary(sync)}", cancellationToken);
        return new CloudPurchaseResult(true, null, null, sync, await OverviewAsync(cancellationToken));
    }

    /// <summary>True when this installation holds a seat of a paid (not trial, not Personal) licence of the plugin.</summary>
    private async Task<bool> HoldsPaidSeatAsync(string pluginId, CancellationToken cancellationToken)
    {
        var info = await licenses.GetAsync(pluginId, cancellationToken);
        if (!info.Installed || info.Details?.Seats.ThisSeat is null) return false;
        var payload = await InstalledPayloadAsync(pluginId, cancellationToken);
        return payload is not null && !payload.IsTrial && !payload.IsFreeOfCharge;
    }

    private Exception PurchaseFailure(CloudResult<CloudPurchaseStart> result, string name, int maxSeats) => result.Problem?.Code switch
    {
        CloudErrors.AccountRequired => ValidationException.For("cloud", ServiceMessages.CloudPurchaseNeedsLink),
        CloudErrors.SalesClosed => ValidationException.For("pluginId", ServiceMessages.CloudSalesClosed),
        CloudErrors.PlanUnavailable => ValidationException.For("edition", ServiceMessages.Format(ServiceMessages.CloudNotForSale, name)),
        CloudErrors.ProfessionalSeatLimit => ValidationException.For("seats", ServiceMessages.Format(ServiceMessages.CloudPurchaseSeats, 1)),
        CloudErrors.UserSeatsRequired => ValidationException.For("userSeats", ServiceMessages.Format(ServiceMessages.CloudUserSeatsRequired, name, MaxUserSeats)),
        CloudErrors.CurrencyUnavailable => ValidationException.For("currency", ServiceMessages.CloudCurrencyInvalid),
        _ when result.Outcome == CloudOutcome.Succeeded => ValidationException.For("purchase", ServiceMessages.Format(ServiceMessages.CloudInvalidAnswer, result.Host)),
        _ => Failure(result, "purchase"),
    };

    private static string PurchaseBucket(string code) => code switch
    {
        CloudErrors.AccountRequired or CloudErrors.SalesClosed or CloudErrors.PlanUnavailable or CloudErrors.DocumentsMissing or CloudErrors.ProfessionalSeatLimit
            or CloudErrors.UserSeatsRequired or CloudErrors.CurrencyUnavailable or CloudErrors.RateLimited => code,
        _ => "other",
    };

    /// <summary>A licence key for the audit log: only its last four characters.</summary>
    internal static string MaskKey(string? key) =>
        key is not { Length: > 0 } ? "(none)" : key.Length <= 4 ? "****" : "****-" + key[^4..];
}
