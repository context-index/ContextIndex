# Data retention

| Dataset | Retention | Reason |
|---|---|---|
| `page_views` | 13 months | Year-over-year comparisons |
| `sessions` | 25 months | Attribution models |
| `orders`, `revenue_daily` | 10 years | Accounting obligations |
| `product_events` | 18 months | Product analytics |

Personal data (customer ids in event tables) is pseudonymized after 30 days. Deletion requests remove a customer from every dataset
within 14 days; the `erasure` job logs each removal.
