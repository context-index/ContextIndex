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
