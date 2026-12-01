<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# ADR-0012: Transactional outbox for webhook events

- Status: Accepted
- Date: 2025-11-04

## Context

Webhook events were published to the message broker after the database commit. When the process stopped between the two steps,
merchants never learned about captured payments, and the reconciliation report showed missing `payment_intent.captured` events.

## Decision

State changes and their events are written in **one database transaction**: the use case inserts a row into
`payments.outbox_events`. The `WebhookDispatcher` reads pending rows, delivers them to every enabled `WebhookEndpoint` and marks
them dispatched.

- Payloads are signed with HMAC-SHA256 (`Payments-Signature: t=<unix time>,v1=<hex>`); merchants verify the timestamp to reject
  replays older than five minutes.
- Failed deliveries are retried after 1 min, 5 min, 30 min, 2 h, 8 h and 24 h. After the last attempt the endpoint is disabled
  and the merchant receives an email.
- Delivery is *at least once*: merchants deduplicate by the event id.

## Consequences

- No event is lost when a node stops after the commit.
- Events can arrive out of order across aggregates; within one payment intent the dispatcher keeps the order.
