// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.Modules.Knowledge.Attachments;
using Microsoft.AspNetCore.DataProtection;

namespace ContextIndex.Infrastructure.Attachments;

/// <summary>
/// Tokens of attachment download links: the claims (project, document, indexed content hash, user, inline) protected with the server's data
/// protection key ring (encrypted and authenticated) and an expiry (time-limited protector), so a token cannot be read, changed or used after it
/// expired. A process without the key ring (tests) uses an ephemeral key.
/// </summary>
public sealed class DataProtectionAttachmentLinkProtector(IDataProtectionProvider? provider = null) : IAttachmentLinkProtector
{
    private const string Purpose = "ContextIndex.Attachments.DownloadLink.v1";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly ITimeLimitedDataProtector protector =
        (provider ?? new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider()).CreateProtector(Purpose).ToTimeLimitedDataProtector();

    public string Protect(AttachmentLinkClaims claims, DateTimeOffset expiresAt) =>
        protector.Protect(JsonSerializer.Serialize(claims, Json), expiresAt);

    public AttachmentLinkClaims? Unprotect(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 4096) return null;
        try
        {
            return JsonSerializer.Deserialize<AttachmentLinkClaims>(protector.Unprotect(token, out _), Json);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException)
        {
            return null;
        }
    }
}
