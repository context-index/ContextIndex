// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Monitoring.Observability;
using ContextIndex.Web.Observability;

namespace ContextIndex.IntegrationTests.Observability;

/// <summary>
/// Administration → Observability → "What is exported" (free, always visible, data-driven from <see cref="TelemetryCatalog"/> and the
/// registered instruments): <see cref="ExportedSignalsCatalog.Build"/> builds the correct signal states, per-group export state and metric
/// list from the settings, the export status and the registered instruments, without touching the live meter registry or a web host.
/// </summary>
public sealed class ExportedSignalsCatalogTests
{
    private static readonly TelemetryInstrument SearchQueries = new(ContextIndexTelemetry.MeterName, "contextindex.search.queries", "counter", "{query}", "Search queries.", "search.queries");
    private static readonly TelemetryInstrument ApiDuration = new(ContextIndexTelemetry.MeterName, "contextindex.api.request.duration", "histogram", "s", "API request duration.", "api.endpoints");

    private static TelemetryExportStatus Status(bool active, bool metrics = true, bool traces = true, bool logs = true, string? inactiveReason = null) =>
        new() { Active = active, Metrics = metrics, Traces = traces, Logs = logs, InactiveReason = inactiveReason };

    [Fact]
    public void Never_exported_and_the_catalogs_groups_are_always_listed_whether_the_export_runs_or_not()
    {
        var settings = new ObservabilitySettings();
        var active = ExportedSignalsCatalog.Build(settings, Status(active: true), [SearchQueries, ApiDuration]);
        var inactive = ExportedSignalsCatalog.Build(settings, Status(active: false, metrics: false, traces: false, logs: false, inactiveReason: "no-endpoint"), [SearchQueries, ApiDuration]);

        Assert.Equal(["file-contents", "prompts", "answers", "search-texts", "secrets"], active.NeverExported);
        Assert.Equal(active.NeverExported, inactive.NeverExported);
        // Every catalog group is listed in both cases, in the catalog's order, so a new group appears without a list to maintain.
        Assert.Equal(TelemetryCatalog.Groups.Select(g => g.Id), active.Groups.Select(g => g.Id));
        Assert.Equal(TelemetryCatalog.Groups.Select(g => g.Id), inactive.Groups.Select(g => g.Id));
        Assert.False(inactive.Signals.ExportActive);
        Assert.Equal("no-endpoint", inactive.Signals.InactiveReason);
    }

    [Fact]
    public void A_group_is_exported_only_while_the_export_runs_and_its_set_is_selected()
    {
        var settings = new ObservabilitySettings();
        settings.Metrics["search.queries"] = true;
        settings.Metrics["search.quality"] = false;

        var running = ExportedSignalsCatalog.Build(settings, Status(active: true), [SearchQueries]);
        var searchGroup = running.Groups.Single(g => g.Id == "search");
        Assert.True(searchGroup.Selected); // at least one set of the group is on
        Assert.True(searchGroup.Exported);
        var metric = Assert.Single(searchGroup.Metrics);
        Assert.Equal("contextindex.search.queries", metric.Name);
        Assert.True(metric.Exported);
        Assert.Equal(1, running.MetricCount);
        Assert.Equal(1, running.ExportedMetricCount);

        // The export is off: nothing is sent, even though the set stays selected.
        var stopped = ExportedSignalsCatalog.Build(settings, Status(active: false, metrics: false, traces: false, logs: false, inactiveReason: "disabled"), [SearchQueries]);
        var stoppedGroup = stopped.Groups.Single(g => g.Id == "search");
        Assert.True(stoppedGroup.Selected);
        Assert.False(stoppedGroup.Exported);
        Assert.False(Assert.Single(stoppedGroup.Metrics).Exported);
        Assert.Equal(0, stopped.ExportedMetricCount);

        // The set is deselected: the registered instrument still shows (so the administrator sees it exists), but not exported.
        settings.Metrics["search.queries"] = false;
        var deselected = ExportedSignalsCatalog.Build(settings, Status(active: true), [SearchQueries]);
        var deselectedGroup = deselected.Groups.Single(g => g.Id == "search");
        Assert.False(deselectedGroup.Selected);
        Assert.False(deselectedGroup.Exported);
    }

    [Fact]
    public void An_unregistered_groups_metrics_are_empty_not_missing()
    {
        var settings = new ObservabilitySettings();
        var result = ExportedSignalsCatalog.Build(settings, Status(active: true), [SearchQueries]);
        // "database" has no registered instrument in this snapshot: an empty metric list, not a missing group. Its sets are selected
        // by default, so the group still shows as exported (the export would send its metrics as soon as one is registered).
        var database = result.Groups.Single(g => g.Id == "database");
        Assert.Empty(database.Metrics);
        Assert.True(database.Selected);
        Assert.True(database.Exported);
    }

    [Theory]
    [InlineData(false, "Information", "off")]
    [InlineData(true, "Information", "all")]
    [InlineData(true, "Debug", "all")]
    [InlineData(true, "Warning", "partial")]
    [InlineData(true, "Error", "partial")]
    public void The_security_log_state_follows_whether_logs_are_exported_and_the_minimum_level(bool logsOn, string level, string expected)
    {
        var settings = new ObservabilitySettings { LogMinimumLevel = level };
        var result = ExportedSignalsCatalog.Build(settings, Status(active: true, logs: logsOn), []);
        Assert.Equal(expected, result.Signals.SecurityLog);
    }

    [Fact]
    public void Notes_only_list_what_the_currently_on_signals_can_actually_carry()
    {
        var settings = new ObservabilitySettings { IncludeUserNames = false };
        var metricsOnly = ExportedSignalsCatalog.Build(settings, Status(active: true, traces: false, logs: false), []);
        Assert.Equal(["metric-labels"], metricsOnly.Notes);

        settings.IncludeUserNames = true;
        var withUserNames = ExportedSignalsCatalog.Build(settings, Status(active: true, traces: false, logs: false), []);
        Assert.Equal(["metric-labels", "user-names"], withUserNames.Notes);

        var everything = ExportedSignalsCatalog.Build(settings, Status(active: true), []);
        Assert.Equal(["metric-labels", "user-names", "trace-urls", "log-records"], everything.Notes);

        var nothing = ExportedSignalsCatalog.Build(settings, Status(active: false, metrics: false, traces: false, logs: false, inactiveReason: "disabled"), []);
        Assert.Empty(nothing.Notes);
    }
}

/// <summary>
/// Access to the REST endpoint behind the page and the CLI command (<c>GET /api/v1/admin/observability/exported-signals</c>, administrator
/// only, every API key scope, never audited since it only reads).
/// </summary>
public sealed class ExportedSignalsEndpointTests(ExportedSignalsEndpointTests.Fixture fixture) : IClassFixture<ExportedSignalsEndpointTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string AdminKey { get; private set; } = "";
        public string ReadKey { get; private set; } = "";

        public async ValueTask InitializeAsync()
        {
            var adminId = await EnsureAdminAsync();
            AdminKey = await CreateScopedKeyAsync(adminId, [ApiKeyScopes.Admin]);
            var maintainerId = await CreateUserAsync("obs-reader", Roles.Maintainer);
            ReadKey = await CreateKeyAsync(maintainerId);
        }
    }

    [Fact]
    public async Task An_administrator_reads_the_exported_signals_with_the_live_groups_and_never_exported_list()
    {
        using var client = fixture.CreateKeyClient(fixture.AdminKey);
        var response = await client.GetAsync("/api/v1/admin/observability/exported-signals", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(body.TryGetProperty("signals", out _));
        var groups = body.GetProperty("groups").EnumerateArray().Select(g => g.GetProperty("id").GetString()).ToList();
        Assert.Equal(TelemetryCatalog.Groups.Select(g => g.Id), groups);
        var neverExported = body.GetProperty("neverExported").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Contains("file-contents", neverExported);
        Assert.Contains("prompts", neverExported);
        Assert.Contains("answers", neverExported);
        Assert.Contains("secrets", neverExported);
    }

    [Fact]
    public async Task A_non_administrator_api_key_is_refused()
    {
        using var client = fixture.CreateKeyClient(fixture.ReadKey);
        var response = await client.GetAsync("/api/v1/admin/observability/exported-signals", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task An_anonymous_request_is_unauthorized()
    {
        using var client = fixture.CreateClient();
        var response = await client.GetAsync("/api/v1/admin/observability/exported-signals", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
