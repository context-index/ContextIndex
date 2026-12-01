<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# Fleet Tracking API

Go service for live vehicle positions, trips, geofences and maintenance alerts. Telemetry arrives over MQTT from the vehicle
gateways and is written to TimescaleDB; the REST API serves the dispatch console and the driver app.

```bash
go run ./cmd/fleet-api
```
