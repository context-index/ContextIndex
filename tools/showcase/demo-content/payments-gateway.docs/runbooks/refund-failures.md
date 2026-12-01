# Runbook: refunds stuck in Pending

**Alert:** `payments_refunds_pending_over_1h > 25`

## Check

1. Open the Refunds dashboard and filter by acquirer. If one acquirer dominates, check its status page.
2. Query the oldest pending refunds:

   ```sql
   select id, payment_intent_id, amount, created_at
   from payments.refunds
   where status = 'pending' and created_at < now() - interval '1 hour'
   order by created_at
   limit 50;
   ```

3. Look for `RefundService` warnings with the refund id in the logs.

## Fix

- Acquirer outage: nothing to do; the retry job resubmits refunds every 15 minutes with the original idempotency key.
- `insufficient_merchant_balance`: the merchant's available balance is negative. Escalate to finance; do **not** retry manually.
- Refund larger than the captured amount: a client bug. Cancel the refund and contact the merchant.

## Escalation

Payments on-call, then the acquirer's technical support (contract details in the vendor sheet).
