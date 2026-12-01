// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Infrastructure.Cloud;

/// <summary>
/// The release switch of everything commercial (configuration section <c>ContextIndex:Commerce</c>): the ContextIndex Cloud connection,
/// the store of the cloud's signed catalog, trials, free Personal licences and the automatic licence install and renewal. The shipped web host enables commerce:
/// with <see cref="Enabled"/> false the product looks and behaves exactly as without the cloud (no request is made, no section is shown,
/// the endpoints answer <c>409 commerce-disabled</c>). When it is on, the cloud's own remote switch (<c>GET /api/v1/status</c>:
/// <c>salesOpen</c>, <c>trialsOpen</c>, <c>signupOpen</c>) decides in addition what is offered.
/// </summary>
public sealed class CommerceOptions
{
    /// <summary>The build/release switch (<c>ContextIndex:Commerce:Enabled</c>; set to false for offline installations).</summary>
    public bool Enabled { get; set; }

    /// <summary>HTTPS base address of the ContextIndex Cloud (the client contract, docs/CLIENT-CONTRACT.md of the cloud).</summary>
    public string CloudUrl { get; set; } = "https://account.contextindex.ch";

    /// <summary>
    /// The cloud's licence-signing public keys (Base64 SubjectPublicKeyInfo or PEM) the signed catalog is verified with: a trust anchor of
    /// its own, separate from the plugin-package publisher keys of Administration → Plugins. Empty: the catalog is never trusted.
    /// </summary>
    public List<string> LicenseKeys { get; set; } = [];

    /// <summary>Time limit of one request to the cloud (5-120 seconds).</summary>
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>How often the background service checks the licences (renewals, free licences, grace); 5-1440 minutes.</summary>
    public int CheckIntervalMinutes { get; set; } = 60;
}
