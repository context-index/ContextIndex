// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>
/// The account provider <c>cloud</c> (contract §13.6): the local accounts of this installation, plus the e-mail of the linked ContextIndex
/// Cloud account - a licence bought with that account matches although no local account has its e-mail. While the release switch is off it
/// is exactly the local provider (id <c>local</c>). Seat e-mails always match local accounts.
/// </summary>
public sealed class CloudLicenseAccountProvider(LocalLicenseAccountProvider local, ContextIndexDbContext db, CloudStateStore store, ContextIndexOptions options)
    : ILicenseAccountProvider
{
    public const string ProviderId = "cloud";

    public string Id => options.Commerce.Enabled ? ProviderId : local.Id;

    public async Task<LicenseAccountMatch> MatchCustomerAsync(string email, PluginLicenseOptions licenseOptions, CancellationToken cancellationToken)
    {
        var match = await local.MatchCustomerAsync(email, licenseOptions, cancellationToken);
        if (match.Matched || !options.Commerce.Enabled) return match;
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        return state.Linked && state.AccountEmail is { } account && string.Equals(account.Trim(), email.Trim(), StringComparison.OrdinalIgnoreCase)
            ? new LicenseAccountMatch(true, account, $"Matches the linked ContextIndex Cloud account {account}.")
            : match;
    }

    public Task<LicenseAccountMatch> MatchSeatAsync(string email, CancellationToken cancellationToken) => local.MatchSeatAsync(email, cancellationToken);
}
