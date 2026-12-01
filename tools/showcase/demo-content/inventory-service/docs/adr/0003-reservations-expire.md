<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# ADR-0003: Stock reservations expire after 30 minutes

- Status: Accepted
- Date: 2025-06-10

## Context

Abandoned checkouts kept stock reserved indefinitely. During promotions, popular SKUs showed as sold out while hundreds of units
were held by carts nobody would pay for.

## Decision

A `StockReservation` has an `ExpiresAt` 30 minutes after creation. The order service extends it once when payment starts. A
background job releases expired reservations every minute and writes a `StockMovement` with cause `Adjustment`.

## Consequences

- Available stock (`OnHand - Reserved`) recovers automatically.
- A customer who pays after 30 minutes may find the item gone; checkout shows a clear message and keeps the cart.
