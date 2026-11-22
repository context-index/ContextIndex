# ADR-0015: Double-entry ledger for all money movements

- Status: Accepted
- Date: 2026-01-22

## Context

Balances were computed from payment and refund tables. Payout differences of a few cents per merchant took finance hours to
explain each month.

## Decision

Every money movement creates balanced `LedgerEntry` rows (debits equal credits) in the same transaction as the state change:
capture, refund, dispute, fee and payout. Merchant balances are sums over the ledger; nothing updates a balance column.

| Event | Debit | Credit |
|---|---|---|
| Capture | `customer_funds` | `merchant_pending` |
| Settlement | `merchant_pending` | `merchant_available` |
| Refund | `merchant_available` | `customer_funds` |
| Payout | `merchant_available` | `bank_clearing` |

## Consequences

- Finance can reconcile every payout line by line.
- Ledger rows are append-only; corrections are compensating entries.
