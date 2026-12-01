<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# Replenishment

A SKU is replenished when `OnHand - Reserved` drops below its reorder point. The reorder quantity covers the supplier's lead time
plus seven days of average demand. Replenishment orders start as `Draft`; buyers confirm them in the back office, the service
sends them to the supplier and marks them `Received` when the goods-in scan is complete.
