// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Projects;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>
/// The free-licence declaration (owner decisions 2026-12-12, card hO6yXA): before ContextIndex requests the first free licence of this
/// installation, an administrator states whether ContextIndex is used by a private person (for private purposes or for a project: work, a
/// client or a business) or by a company or other organisation. It is stored once per installation with the licence-terms version it was made
/// for, sent with every free licence request (renewals included) and recorded by the ContextIndex Cloud with the licence. It changes nothing:
/// free plugins stay free for any use. The user interface asks again when the licence terms change; renewals are never refused because of it.
/// Every change is audited (<c>cloud.free-license-declaration.changed</c>, old → new) and counted per class (counts only).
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
        var current = (await FindTermsAsync(scope, cancellationToken))?.Version;
        var termsVersion = Clip(request.TermsVersion?.Trim(), 40) is { Length: > 0 } shown ? shown : current;
        var before = (await store.ReadConnectionAsync(db, cancellationToken)).FreeLicenseDeclaration;
        var unchanged = before is not null && before.Use == use && before.TermsVersion == termsVersion;
        var record = unchanged ? before! : new CloudFreeLicenseDeclarationState { Use = use!, TermsVersion = termsVersion, DeclaredAt = Now, DeclaredBy = scope.DisplayName };
        var state = await store.UpdateConnectionAsync(db, scope.DisplayName, s => s with { FreeLicenseDeclaration = record }, cancellationToken);
        if (!unchanged)
        {
            Count("commerce.free-license-declaration." + use);
            if (before is not null) Count("commerce.free-license-declaration.changed");
            await AuditAsync(scope, "cloud.free-license-declaration.changed", "free-license-declaration", true,
                $"free-licence declaration: {DescribeDeclaration(before)} → {DescribeDeclaration(record)}; recorded with the free licences only (it changes nothing " +
                $"they allow), sent to the ContextIndex Cloud with the next free licence request of each plugin, renewals included", cancellationToken);
        }
        return DeclarationView(state, current ?? state.DeclarationTermsVersionNow);
    }

    /// <summary>Makes the declaration when the request carries one, then requests the free-plugin licence (API and CLI: one call).</summary>
    public async Task<CloudLicenseResult> RequestFreePluginLicenseAsync(AccessScope scope, string pluginId, CloudFreeLicenseDeclarationRequest? declaration,
        CancellationToken cancellationToken)
    {
        if (declaration is { Use: not null }) await SetFreeLicenseDeclarationAsync(scope, declaration, cancellationToken);
        return await RequestFreePluginLicenseAsync(scope, pluginId, cancellationToken);
    }

    internal static string DescribeDeclaration(CloudFreeLicenseDeclarationState? declaration) =>
        declaration is null ? "not stated" : $"{declaration.Use} (licence terms {declaration.TermsVersion ?? "–"})";

    private static string DescribeSent(string? key) =>
        key?.Split('|') is [var use, var terms] ? $"{use} (licence terms {(terms.Length > 0 ? terms : "–")})" : "not stated";

    /// <summary>The request member <c>declaration</c> (contract §8b); null = not stated.</summary>
    private static object? DeclarationPayload(CloudConnectionState state) =>
        state.FreeLicenseDeclaration is { } declaration ? new { use = declaration.Use, termsVersion = declaration.TermsVersion } : null;

    /// <summary>
    /// The first free licence of a plugin needs the declaration: requested by an administrator, after an install or at the start (a free plugin
    /// without a licence). Renewals and a Personal licence turned into a free-plugin licence never do (older installations keep working and are
    /// recorded as not stated until an administrator makes the statement).
    /// </summary>
    private async Task EnsureDeclaredAsync(AccessScope scope, CloudConnectionState state, string pluginId, string trigger, string action, CancellationToken cancellationToken)
    {
        if (state.FreeLicenseDeclaration is not null) return;
        var first = trigger == "administrator" || (trigger is "install" or "start" && !state.FreeLicenses.ContainsKey(pluginId));
        if (!first) return;
        Count("commerce.free-license-declaration.required");
        if (trigger != "administrator") await RememberAttemptAsync(pluginId, "declaration-required", trigger, cancellationToken);
        if (trigger is "administrator" or "install")
            await AuditAsync(scope, action, pluginId, false, $"free licence of {pluginId}: not requested; the free-licence declaration (person or company, private use or project) was not made yet", cancellationToken);
        throw ValidationException.For("declaration", ServiceMessages.CloudDeclarationRequired);
    }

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
        return new CloudFreeLicenseDeclaration(true, declaration?.Use, declaration?.TermsVersion, declaration?.DeclaredAt, declaration?.DeclaredBy, currentTerms, required,
            state.FreeLicenses.Count, declaration is null ? 0 : state.FreeLicenses.Values.Count(f => f.DeclarationSent == declaration.Key));
    }
}
