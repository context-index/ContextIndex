<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# Payments Gateway architecture

```mermaid
flowchart LR
    Storefront --> API[Payments API]
    API --> Core[Payment intents and refunds]
    Core --> DB[(PostgreSQL payments)]
    Core --> Network[Card network adapter]
    DB --> Outbox[Outbox dispatcher]
    Outbox --> Merchants[Merchant webhooks]
    DB --> Ledger[Ledger and payouts]
```

## Request flow

1. The storefront creates a payment intent with an idempotency key (ADR-0007).
2. The customer confirms; the card network authorizes the amount.
3. The merchant captures; the capture, the ledger entries (ADR-0015) and the `payment_intent.captured` event (ADR-0012) are
   committed together.
4. Settled funds are paid out daily at 06:00 UTC per merchant and currency.

## Ownership

| Area | Team |
|---|---|
| API, intents, refunds | Payments platform |
| Ledger, payouts | Finance engineering |
| Disputes | Risk |
