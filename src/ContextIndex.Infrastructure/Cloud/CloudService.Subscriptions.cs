// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Licensing;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>
/// The paid subscriptions of this server (contract §6, §9, §10): the licence with its 7-day grace period, the free device moves of this
/// device's seat (2 per seat per 12 months, as the cloud reports them at activation) and refund requests within the voluntary 3-day window
/// (every request is reviewed by the owner; with automatic refunds the licence is removed at once). Audited (<c>cloud.refund.requested</c>).
/// </summary>
public sealed partial class CloudService
{
    /// <summary>The voluntary refund window after the first payment (contract §10).</summary>
    public const int RefundWindowDays = 3;
    /// <summary>The grace period of subscription licences (contract §6; the licence's own <c>graceDays</c> decides).</summary>
    public const int DefaultGraceDays = 7;
    /// <summary>Free device moves per seat per 12 months (contract §1).</summary>
    public const int FreeMovesPerYear = 2;

    /// <summary>The paid subscriptions installed on this server (no request).</summary>
    public async Task<CloudSubscriptions> GetSubscriptionsAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var catalog = await store.ReadCatalogAsync(db, cancellationToken);
        var transfers = await licenses.GetTransfersAsync(cancellationToken);
        var now = Now;
        var list = new List<CloudSubscriptionInfo>();
        foreach (var (pluginId, payload) in await PaidLicensesAsync(cancellationToken))
        {
            var graceEnds = payload.ExpiresAt?.AddDays(payload.GraceDays);
            var refund = state.Refunds.GetValueOrDefault(payload.Subscription);
            var moves = transfers.GetValueOrDefault(payload.Subscription);
            var billing = state.Billing.GetValueOrDefault(payload.Subscription);
            list.Add(new CloudSubscriptionInfo(pluginId, catalog.Plugins.FirstOrDefault(p => p.Id == pluginId)?.Name, payload.Subscription, payload.LicenseId, payload.Edition,
                payload.Seats?.Count ?? 1, payload.UserSeats, payload.ExpiresAt, payload.GraceDays, graceEnds, payload.ExpiresAt < now && graceEnds >= now, moves?.Remaining,
                moves?.PeriodEndsAt, payload.PreviousLicenseId is null ? payload.IssuedAt.AddDays(RefundWindowDays) : refund?.WindowEndsAt,
                state.Linked && refund is null, refund is null ? null : new CloudRefundInfo(refund.RefundId, refund.Status, refund.WithinWindow, refund.WindowEndsAt, refund.RequestedAt,
                    refund.RequestedBy), billing?.Interval, billing?.IntervalCount ?? 1, billing?.Renews, billing?.Renews == true ? billing.RenewsAt ?? payload.ExpiresAt : null));
        }
        return new CloudSubscriptions(list.OrderBy(s => s.PluginId, StringComparer.Ordinal).ToList(), RefundWindowDays, DefaultGraceDays, FreeMovesPerYear, TransfersNote);
    }

    /// <summary>The installed paid cloud licences (not Personal, not trial), newest per plugin.</summary>
    private async Task<List<(string PluginId, LicensePayload Payload)>> PaidLicensesAsync(CancellationToken cancellationToken)
    {
        var rows = await db.PluginLicenses.AsNoTracking().Where(l => l.RemovedAt == null).OrderByDescending(l => l.UploadedAt)
            .Select(l => new { l.PluginId, l.Content }).ToListAsync(cancellationToken);
        return rows.GroupBy(r => r.PluginId, StringComparer.Ordinal).Select(g => (g.Key, LicenseVerifier.Peek(Encoding.UTF8.GetBytes(g.First().Content)).Payload))
            .Where(x => x.Payload is { IsFormat2: true, IsFreeOfCharge: false, IsTrial: false } p && IsCloudLicense(p))
            .Select(x => (x.Key, x.Payload!)).ToList();
    }

    /// <summary>
    /// Requests a refund of the plugin's subscription (<c>POST /api/v1/refunds</c>): normally <c>pending-review</c> (the plugin keeps working
    /// until the licence is revoked; the answer comes by e-mail); <c>refunded</c> with automatic refunds (the licence is removed now). Audited.
    /// </summary>
    public async Task<CloudSubscriptions> RequestRefundAsync(AccessScope scope, string pluginId, CloudRefundRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var paid = (await PaidLicensesAsync(cancellationToken)).Where(p => p.PluginId == pluginId).Select(p => p.Payload).FirstOrDefault()
                   ?? throw ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudRefundNotPaid, Clip(pluginId, 100) ?? ""));
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var token = Token(state, "purchases");
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : Clip(request.Reason, 1000);
        var device = await DeviceFingerprintAsync(cancellationToken);
        var result = await client.PostAsync<CloudRefundAnswer>("api/v1/refunds", new { subscriptionId = paid.Subscription, reason, device }, token, cancellationToken);
        await RecordContactAsync(result, cancellationToken);
        var what = $"subscription {paid.Subscription} ({paid.Edition} of {pluginId}, licence {paid.LicenseId})" + (reason is null ? "" : $"; reason: {reason}");
        if (!result.Succeeded || result.Value is not { RefundId.Length: > 0 } answer)
        {
            Count("commerce.refund.refused");
            await AuditAsync(scope, "cloud.refund.requested", pluginId, false, $"refund of {what}: not requested; {result.Code}" + Detail(result), cancellationToken);
            throw result.Problem?.Code switch
            {
                CloudErrors.RefundUnavailable => ValidationException.For("refund", ServiceMessages.CloudRefundUnavailable),
                CloudErrors.RefundAlreadyRequested => ValidationException.For("refund", ServiceMessages.CloudRefundAlreadyRequested),
                _ when result.Succeeded => ValidationException.For("refund", ServiceMessages.Format(ServiceMessages.CloudInvalidAnswer, result.Host)),
                _ => Failure(result, "refund"),
            };
        }
        var refunded = answer.Status == "refunded";
        var record = new CloudRefundState
        {
            RefundId = Clip(answer.RefundId, 100)!, PluginId = pluginId, Status = refunded ? "refunded" : "pending-review", WithinWindow = answer.WithinWindow,
            WindowEndsAt = answer.WindowEndsAt, RequestedAt = Now, RequestedBy = scope.DisplayName,
        };
        await store.UpdateConnectionAsync(db, scope.DisplayName, s =>
            s with { Refunds = new Dictionary<string, CloudRefundState>(s.Refunds, StringComparer.Ordinal) { [paid.Subscription] = record } }, cancellationToken);
        var removed = "";
        if (refunded)
        {
            // Refunded now: the subscription ended and the licence is revoked; the paid feature is removed (the seat is released first).
            await ReleaseSeatAsync(scope, pluginId, "refunded", cancellationToken);
            try
            {
                await licenses.RemoveAsync(scope, pluginId, cancellationToken);
                removed = "; the licence was removed";
            }
            catch (Exception ex) when (ex is ValidationException or NotFoundException)
            {
                removed = "; the licence could not be removed: " + ex.Message;
            }
        }
        Count(refunded ? "commerce.refund.refunded" : "commerce.refund.requested");
        if (answer.WithinWindow) Count("commerce.refund.within-window");
        await AuditAsync(scope, "cloud.refund.requested", pluginId, true,
            $"refund of {what}: none → {record.Status} (refund {record.RefundId}" + (answer.ReviewId is { } review ? $", review {Clip(review, 100)}" : "") +
            $"; {(answer.WithinWindow ? "within" : "outside")} the {RefundWindowDays}-day window" + (answer.WindowEndsAt is { } until ? $" ending {until:u}" : "") + ")" + removed,
            cancellationToken);
        return await GetSubscriptionsAsync(scope, cancellationToken);
    }
}
