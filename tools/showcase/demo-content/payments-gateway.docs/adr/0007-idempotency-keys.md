<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# ADR-0007: Idempotency keys for payment requests

- Status: Accepted
- Deciders: Payments platform team
- Date: 2025-09-18

## Context

Mobile clients and merchant servers retry requests after timeouts. Before this decision a retried `POST /v1/payment-intents`
could create a second payment intent, and in rare cases the customer was charged twice. Support handled 41 duplicate-charge
tickets in Q2.

## Decision

To prevent duplicate payment requests, every mutating endpoint requires an `Idempotency-Key` header (a client-generated
UUID). Retries are safe: the gateway answers a repeated request from its idempotency store.

- The gateway stores the first response per merchant and key for **24 hours** in `payments.idempotency_keys`
  (`IdempotencyKeyStore`).
- A retry with the same key and the same request body returns the stored response with status `200` and the header
  `Idempotent-Replayed: true`. No second call reaches the card network.
- Reusing a key with a *different* body is rejected with `422 Unprocessable Content` (the request is fingerprinted with SHA-256).
- Concurrent duplicates are serialized by the primary key `(merchant_id, key)`; the loser reads the winner's result.
- Captures pass the key on to the card network, which deduplicates on its side as well.

## Consequences

- Duplicate charges caused by retries are no longer possible.
- The table grows by about 1.2 million rows per day; the cleanup job deletes expired rows every hour.
- SDKs generate keys automatically; merchants integrating by hand must send the header.

## Alternatives considered

- **Deduplicate by amount and customer within a time window** – rejected: legitimate repeat purchases would be blocked.
- **Client-side locking only** – rejected: does not cover server-to-server retries by merchants.
