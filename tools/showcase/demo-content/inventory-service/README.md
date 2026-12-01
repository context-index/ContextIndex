<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# Inventory Service

Tracks on-hand and reserved stock per SKU and warehouse, holds stock for open orders and creates replenishment orders when a
SKU falls below its reorder point.

- API: `src/Inventory.Api` (`/v1/stock-levels`, `/v1/stock-reservations`, ...)
- Schema `inventory` in PostgreSQL, migrations in `db/migrations`
- Events consumed: `order.placed`, `order.canceled`, `shipment.dispatched`
