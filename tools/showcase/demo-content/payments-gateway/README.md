# Payments Gateway

Accepts card and bank payments for every storefront, issues refunds, schedules merchant payouts and notifies merchants through signed
webhooks.

| Component | Path |
|---|---|
| HTTP API (minimal APIs, `/v1/...`) | `src/Payments.Api` |
| Domain and use cases | `src/Payments.Core` |
| EF Core persistence, idempotency store | `src/Payments.Infrastructure` |
| PostgreSQL migrations (schema `payments`) | `db/migrations` |

## Local development

```bash
docker compose up -d postgres
dotnet run --project src/Payments.Api
```

Every `POST` requires an `Idempotency-Key` header; see the payments handbook, ADR-0007.
