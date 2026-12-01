<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# Telemetry ingestion

Vehicle gateways publish one GPS fix every 5 seconds while the engine runs (topic `fleet/<vehicle-id>/telemetry`). The ingester
batches fixes per vehicle for up to one second and writes them to `fleet.telemetry_points` with a single `COPY`.

- Points older than 90 days are compressed; older than two years are deleted.
- Speeding alerts are raised when three consecutive points exceed the road's limit by more than 10 km/h.
- Geofence events are computed in the database (`ST_DWithin`) and published as `geofence.entered` / `geofence.exited`.
