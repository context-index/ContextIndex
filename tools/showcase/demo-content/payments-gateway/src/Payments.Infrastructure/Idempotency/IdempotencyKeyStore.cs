// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text.Json;
using Payments.Core.Services;
using Payments.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Payments.Infrastructure.Idempotency;

/// <summary>
/// Stores the response of every mutating request per merchant and idempotency key for 24 hours (ADR-0007). The request body is
/// fingerprinted with SHA-256: reusing a key with a different body is rejected with 422 instead of returning an unrelated result.
/// </summary>
public sealed class IdempotencyKeyStore(PaymentsDbContext db, TimeProvider clock) : IIdempotencyKeyStore
{
    public static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    public async Task<T?> TryGetAsync<T>(Guid merchantId, string key, object request, CancellationToken cancellationToken) where T : class
    {
        var entry = await db.IdempotencyKeys.AsNoTracking()
            .FirstOrDefaultAsync(k => k.MerchantId == merchantId && k.Key == key && k.ExpiresAt > clock.GetUtcNow(), cancellationToken);
        if (entry is null) return null;
        if (entry.RequestFingerprint != Fingerprint(request))
            throw new IdempotencyKeyReusedException(key);
        return JsonSerializer.Deserialize<T>(entry.ResponseJson);
    }

    public async Task StoreAsync(Guid merchantId, string key, object request, object response, CancellationToken cancellationToken)
    {
        db.IdempotencyKeys.Add(new IdempotencyKey
        {
            MerchantId = merchantId,
            Key = key,
            RequestFingerprint = Fingerprint(request),
            ResponseJson = JsonSerializer.Serialize(response),
            ExpiresAt = clock.GetUtcNow() + Retention,
        });
        // The unique index (merchant_id, key) turns a concurrent duplicate into a DbUpdateException; the caller retries the read.
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string Fingerprint(object request) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
}
