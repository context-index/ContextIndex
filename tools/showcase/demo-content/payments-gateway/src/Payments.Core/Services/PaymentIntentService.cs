// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Payments.Core.Domain;
using Payments.Core.Webhooks;
using Microsoft.Extensions.Logging;

namespace Payments.Core.Services;

/// <summary>
/// Creates, confirms and captures payment intents. Every mutating call carries an idempotency key (ADR-0007): a retried request
/// with the same key returns the stored result instead of charging the customer twice.
/// </summary>
public sealed class PaymentIntentService(
    IPaymentIntentRepository repository,
    IIdempotencyKeyStore idempotency,
    ICardNetworkClient network,
    IOutbox outbox,
    TimeProvider clock,
    ILogger<PaymentIntentService> logger)
{
    public async Task<PaymentIntent> CreateAsync(CreatePaymentIntentRequest request, string idempotencyKey, CancellationToken cancellationToken)
    {
        if (request.Amount <= 0) throw new ValidationException("amount", "Amount must be greater than zero.");
        if (request.Currency.Length != 3) throw new ValidationException("currency", "Currency must be an ISO 4217 code.");

        // A retry with the same key and the same request body returns the first result; a different body is a client error.
        var replay = await idempotency.TryGetAsync<PaymentIntent>(request.MerchantId, idempotencyKey, request, cancellationToken);
        if (replay is not null)
        {
            logger.LogInformation("Replayed payment intent {Id} for idempotency key {Key}", replay.Id, idempotencyKey);
            return replay;
        }

        var intent = new PaymentIntent
        {
            Id = Guid.CreateVersion7(clock.GetUtcNow()),
            MerchantId = request.MerchantId,
            CustomerId = request.CustomerId,
            Amount = request.Amount,
            Currency = request.Currency.ToUpperInvariant(),
            Status = PaymentIntentStatus.RequiresConfirmation,
            IdempotencyKey = idempotencyKey,
        };
        await repository.AddAsync(intent, cancellationToken);
        await idempotency.StoreAsync(request.MerchantId, idempotencyKey, request, intent, cancellationToken);
        return intent;
    }

    public async Task<PaymentIntent> CaptureAsync(Guid id, string idempotencyKey, CancellationToken cancellationToken)
    {
        var intent = await repository.FindAsync(id, cancellationToken) ?? throw new NotFoundException($"Payment intent {id} not found.");
        if (intent.Status == PaymentIntentStatus.Captured) return intent;
        if (intent.Status != PaymentIntentStatus.Authorized)
            throw new ConflictException($"Payment intent {id} is {intent.Status}; only authorized payments can be captured.");

        var result = await network.CaptureAsync(intent.Id, intent.Amount, intent.Currency, idempotencyKey, cancellationToken);
        intent.TransitionTo(result.Approved ? PaymentIntentStatus.Captured : PaymentIntentStatus.Failed);
        intent.CapturedAt = result.Approved ? clock.GetUtcNow() : null;

        // The state change and the webhook event are written in one transaction (transactional outbox, ADR-0012).
        await repository.UpdateAsync(intent, outbox.Enqueue("payment_intent." + (result.Approved ? "captured" : "failed"), intent), cancellationToken);
        return intent;
    }
}
