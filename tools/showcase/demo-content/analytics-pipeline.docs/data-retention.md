<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# Data retention

| Dataset | Retention | Reason |
|---|---|---|
| `page_views` | 13 months | Year-over-year comparisons |
| `sessions` | 25 months | Attribution models |
| `orders`, `revenue_daily` | 10 years | Accounting obligations |
| `product_events` | 18 months | Product analytics |

Personal data (customer ids in event tables) is pseudonymized after 30 days. Deletion requests remove a customer from every dataset
within 14 days; the `erasure` job logs each removal.
