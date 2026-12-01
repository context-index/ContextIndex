# Fleet Tracking API

Go service for live vehicle positions, trips, geofences and maintenance alerts. Telemetry arrives over MQTT from the vehicle
gateways and is written to TimescaleDB; the REST API serves the dispatch console and the driver app.

```bash
go run ./cmd/fleet-api
```
