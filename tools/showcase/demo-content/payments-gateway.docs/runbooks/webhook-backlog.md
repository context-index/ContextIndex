<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# Runbook: webhook backlog growing

**Alert:** `payments_outbox_pending > 5000 for 10m`

1. Check the dispatcher pods: `kubectl -n payments get pods -l app=webhook-dispatcher`.
2. Find endpoints with many failed deliveries:

   ```sql
   select endpoint_id, count(*) as failures, max(next_attempt_at)
   from payments.webhook_deliveries
   where response_status >= 500 and created_at > now() - interval '1 hour'
   group by endpoint_id
   order by failures desc
   limit 10;
   ```

3. A single slow merchant endpoint cannot block others (deliveries run per endpoint with a 10 s timeout). If the backlog is spread
   over all endpoints, scale the dispatcher: `kubectl -n payments scale deploy/webhook-dispatcher --replicas=6`.
