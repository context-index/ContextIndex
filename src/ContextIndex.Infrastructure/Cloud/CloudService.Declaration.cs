// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>
/// The free-licence declaration (owner decisions 2026-12-12, card hO6yXA): before ContextIndex requests the first free licence of this
/// installation, an administrator states whether ContextIndex is used by a private person (for private purposes or for a project: work, a
/// client or a business) or by a company or other organisation. It is stored once per installation with the licence-terms version it was made
/// for, sent with every free licence request (renewals included) and recorded by the ContextIndex Cloud with the licence. It changes nothing:
/// free plugins stay free for any use. Every path collects it (owner answer 22, 2026-12-12): the user interface asks before it requests a free
/// licence, the CLI asks on the terminal (or takes <c>--use</c>), the HTTP API refuses a request without it (400, <c>use</c>), and the automatic
/// paths never request a NEW free licence without it (renewals of licences requested before it existed go on, recorded as not stated). The
/// ContextIndex Cloud itself stays lenient. After an update from 0.9.0-beta.5 with free licences but no statement, the administrators get a
/// notification once per licence-terms version (owner answer 23). Every change is audited (<c>cloud.free-license-declaration.changed</c>, old → new)
/// and counted per class (counts only).
/// </summary>
public sealed partial class CloudService
{
    /// <summary>The declaration of this installation, whether it must be made (again) and how many free licences carry it.</summary>
    public async Task<CloudFreeLicenseDeclaration> GetFreeLicenseDeclarationAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        if (!Enabled) return CloudFreeLicenseDeclaration.Off;
        var current = (await FindTermsAsync(scope, cancellationToken))?.Version;
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        return DeclarationView(state, current ?? state.DeclarationTermsVersionNow);
    }

    /// <summary>
    /// Makes or changes the declaration (<see cref="CloudFreeLicenseUses"/>) for the shown licence-terms version (default: the current one). The
    /// free licences of this installation are requested again with it at the next maintenance pass while online, so the cloud records it.
    /// </summary>
    public async Task<CloudFreeLicenseDeclaration> SetFreeLicenseDeclarationAsync(AccessScope scope, CloudFreeLicenseDeclarationRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var use = request.Use?.Trim().ToLowerInvariant();
        if (!CloudFreeLicenseUses.IsValid(use)) throw ValidationException.For("use", ServiceMessages.CloudDeclarationUseInvalid);
        var stored = await store.ReadConnectionAsync(db, cancellationToken);
        // Offline: the version the cloud reported with the last free licence.
        var current = (await FindTermsAsync(scope, cancellationToken))?.Version ?? stored.DeclarationTermsVersionNow;
        var termsVersion = Clip(request.TermsVersion?.Trim(), 40) is { Length: > 0 } shown ? shown : current;
        var before = stored.FreeLicenseDeclaration;
        var unchanged = before is not null && before.Use == use && before.TermsVersion == termsVersion;
        var record = unchanged ? before! : new CloudFreeLicenseDeclarationState { Use = use!, TermsVersion = termsVersion, DeclaredAt = Now, DeclaredBy = scope.DisplayName };
        // Free plugins held back for want of a statement are requested at the next maintenance pass (no wait for the retry interval).
        var state = await store.UpdateConnectionAsync(db, scope.DisplayName, s => s with
        {
            FreeLicenseDeclaration = record,
            FreePluginAttempts = new Dictionary<string, CloudFreePluginAttempt>(s.FreePluginAttempts.Where(a => a.Value.Error != StatementRequired), StringComparer.Ordinal),
        }, cancellationToken);
        if (!unchanged)
        {
            Count("commerce.free-license-declaration." + use);
            if (before is not null) Count("commerce.free-license-declaration.changed");
            await AuditAsync(scope, "cloud.free-license-declaration.changed", "free-license-declaration", true,
                $"free-licence declaration: {DescribeDeclaration(before)} → {DescribeDeclaration(record)}; recorded with the free licences only (it changes nothing " +
                $"they allow), sent to the ContextIndex Cloud with the next free licence request of each plugin, renewals included", cancellationToken);
        }
        return DeclarationView(state, current);
    }

    /// <summary>
    /// Makes the declaration when the request carries one, then requests the free-plugin licence (API and CLI: one call). Refused (400,
    /// <c>use</c>) when neither the request carries it nor one is stored for the current licence terms. The plugin is checked first: an
    /// invalid plugin id stores nothing.
    /// </summary>
    public async Task<CloudLicenseResult> RequestFreePluginLicenseAsync(AccessScope scope, string pluginId, CloudFreeLicenseDeclarationRequest? declaration,
        CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        await EnsureInstalledFreeAsync(pluginId, cancellationToken);
        if (declaration is { Use: not null }) await SetFreeLicenseDeclarationAsync(scope, declaration, cancellationToken);
        return await RequestFreePluginLicenseAsync(scope, pluginId, cancellationToken);
    }

    /// <summary>The attempt code of a free plugin whose first licence was not requested because no statement was made (shown on its card).</summary>
    public const string StatementRequired = "statement-required";

    /// <summary>
    /// An administrator's request (HTTP API, CLI, user interface) needs the statement for the current licence terms (owner answer 22): without
    /// it nothing is sent to the cloud, the refusal is audited and counted, and a 400 with the field <c>use</c> tells how to make it.
    /// </summary>
    private async Task EnsureStatementAsync(AccessScope scope, string pluginId, string action, string what, CancellationToken cancellationToken)
    {
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var current = (await FindTermsAsync(scope, cancellationToken))?.Version ?? state.DeclarationTermsVersionNow;
        if (MissingStatement(state, current) is not { } missing) return;
        Count("commerce.free-license-declaration.refused");
        await AuditAsync(scope, action, Clip(pluginId, 100) ?? "", false, $"{what} of {Clip(pluginId, 100)}: not requested; {missing}. Nothing was sent to the ContextIndex Cloud; " +
                                                                          "state who uses ContextIndex with use (HTTP API), --use (CLI) or on the ContextIndex Cloud page", cancellationToken);
        throw ValidationException.For("use", ServiceMessages.CloudDeclarationRequired);
    }

    /// <summary>
    /// An automatic request of a NEW free-plugin licence (after the install, the first pass while online, a Personal licence turned into one)
    /// without a statement: not sent (owner answer 22). Recorded as the plugin's attempt (shown on its card) and audited once per plugin; the
    /// next maintenance pass after the statement requests it.
    /// </summary>
    private async Task HoldBackAsync(AccessScope scope, CloudConnectionState state, string pluginId, string trigger, string missing, CancellationToken cancellationToken)
    {
        if (state.FreePluginAttempts.TryGetValue(pluginId, out var last) && last.Error == StatementRequired) return;
        await RememberAttemptAsync(pluginId, StatementRequired, trigger, cancellationToken);
        Count("commerce.free-license-declaration.held-back");
        await AuditAsync(scope, "cloud.free-plugin-license.requested", pluginId, false,
            $"free-plugin licence of {pluginId} ({How(trigger)}): not requested; {missing}. It is requested automatically once an " +
            "administrator states who uses ContextIndex (ContextIndex Cloud page, --use or PUT free-license-declaration)", cancellationToken);
    }

    /// <summary>The licence terms the cloud has published now; offline the version it reported with the last free licence.</summary>
    private async Task<string?> CurrentTermsVersionAsync(CloudConnectionState state, CancellationToken cancellationToken) =>
        (await FindTermsAsync(SystemScope, cancellationToken))?.Version ?? state.DeclarationTermsVersionNow;

    /// <summary>
    /// Why no NEW free licence may be requested (owner answers 2 and 22): no statement, or one made for older licence terms than
    /// <paramref name="current"/>; null when the stored statement is for the current terms.
    /// </summary>
    private static string? MissingStatement(CloudConnectionState state, string? current) =>
        state.FreeLicenseDeclaration is null ? "no free-licence statement was made yet"
        : DeclarationView(state, current).Required ? $"the free-licence statement was made for older licence terms (current: {current})"
        : null;

    /// <summary>
    /// Owner answers 2 and 23: an installation holds free licences but no statement for the current licence terms (updated from 0.9.0-beta.5,
    /// or the licence terms changed since the statement). The administrators get the notification <c>plugin.free_license_statement</c> once per
    /// licence-terms version, with a link to the statement on the ContextIndex Cloud page.
    /// </summary>
    private async Task NotifyStatementMissingAsync(CancellationToken cancellationToken)
    {
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        if (state.FreeLicenses.Count == 0) return;
        var terms = state.DeclarationTermsVersionNow ?? (await FindTermsAsync(SystemScope, cancellationToken))?.Version ?? "";
        if (state.FreeLicenseDeclaration is { } made && (terms.Length == 0 || made.TermsVersion == terms)) return;
        if (state.DeclarationNotifiedFor == terms) return;
        if (services.GetService<INotificationPublisher>() is { } publisher)
        {
            var count = state.FreeLicenses.Count.ToString(CultureInfo.InvariantCulture);
            await publisher.PublishAsync(new NotificationEvent
            {
                Type = NotificationEventTypes.FreeLicenseStatementMissing,
                Severity = NotificationSeverity.Warning,
                Title = "State who uses ContextIndex",
                Body = $"This installation holds {count} free licence(s) but no free-licence declaration for the current licence terms yet. State whether a private " +
                       "person or an organisation uses ContextIndex; it is only recorded and changes nothing the free licences allow.",
                Arguments = [count, terms],
                Link = StatementLink,
                DedupKey = $"{NotificationEventTypes.FreeLicenseStatementMissing}|{terms}",
                DedupWindow = TimeSpan.FromDays(400),
                OccurredAt = Now,
            }, cancellationToken);
        }
        Count("commerce.free-license-declaration.notified");
        await store.UpdateConnectionAsync(db, "system", s => s with { DeclarationNotifiedFor = terms }, cancellationToken);
    }

    /// <summary>The statement on the ContextIndex Cloud page (the panel above the free licences).</summary>
    public const string StatementLink = Extensions.PluginStoreLinks.Store + "#plugin-cloud-declaration";

    internal static string DescribeDeclaration(CloudFreeLicenseDeclarationState? declaration) =>
        declaration is null ? "not stated" : $"{declaration.Use} (licence terms {declaration.TermsVersion ?? "–"})";

    private static string DescribeSent(string? key) =>
        key?.Split('|') is [var use, var terms] ? $"{use} (licence terms {(terms.Length > 0 ? terms : "–")})" : "not stated";

    /// <summary>The request member <c>declaration</c> (contract §8b); null = not stated.</summary>
    private static object? DeclarationPayload(CloudConnectionState state) =>
        state.FreeLicenseDeclaration is { } declaration ? new { use = declaration.Use, termsVersion = declaration.TermsVersion } : null;

    /// <summary>The audit text of the declaration sent with a licence request (old → new when it changed since the licence's last request).</summary>
    private static string DeclarationAudit(CloudConnectionState state, CloudFreeLicenseState? previous, CloudDeclarationAnswer? answer)
    {
        var sent = state.FreeLicenseDeclaration;
        var text = $"; declaration: {DescribeDeclaration(sent)}";
        if (previous is not null && previous.DeclarationSent != sent?.Key)
            text = $"; declaration: {DescribeSent(previous.DeclarationSent)} → {DescribeDeclaration(sent)}";
        if (answer is { Current: false, CurrentTermsVersion: { } now } && sent is not null)
            text += $" (made for older licence terms; the current version is {now}: an administrator is asked again)";
        return text;
    }

    private static CloudFreeLicenseDeclaration DeclarationView(CloudConnectionState state, string? currentTerms)
    {
        var declaration = state.FreeLicenseDeclaration;
        var required = declaration is null || (currentTerms is not null && declaration.TermsVersion != currentTerms);
        // The free licences still kept (one that became paid is not requested again); how many were last requested with the current statement.
        var kept = state.FreeLicenses.Values.Where(f => !f.BecamePaid).ToList();
        return new CloudFreeLicenseDeclaration(true, declaration?.Use, declaration?.TermsVersion, declaration?.DeclaredAt, declaration?.DeclaredBy, currentTerms, required,
            kept.Count, declaration is null ? 0 : kept.Count(f => f.DeclarationSent == declaration.Key));
    }
}
