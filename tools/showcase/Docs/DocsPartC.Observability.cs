// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Logging;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Monitoring.Notifications;
using ContextIndex.Modules.Monitoring.Observability;
using ContextIndex.Modules.Notifications;
using ContextIndex.Web.Observability;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Showcase.Docs;

// Observability, Logs, the e-mail layout, the feature usage switch of Usage statistics and the supported languages of Plugins
// (docs-site/docs/administration/observability.mdx, logs.mdx, notifications.mdx#e-mail-layout, usage-statistics.mdx#the-switches,
// plugins.mdx#supported-languages).
//
// State, through the real services:
// - the OpenTelemetry export to a local OTLP receiver on 127.0.0.1:4317 (gRPC, a minimal Kestrel endpoint of this tool that accepts
//   every export: the export and "Test connection" really succeed), with one header (a placeholder value), and to 127.0.0.1:4999 where
//   nothing listens (a real "Export failing" with the exporter's own error). After the captures the export is switched off again;
//   endpoint and header stay saved;
// - the log store of the copied installation (indexing, chats, the sign-ins and the failed sign-in of the administration seed), plus one
//   example error with a real exception (a refused connection to 127.0.0.1:4999), logged through the app's own logging inside a trace
//   with two information entries, so the entry drawer shows an exception and "Show related entries";
// - usage statistics with feature usage on (no receiver is configured in a development build: nothing is sent), and a history of three
//   sent reports for "Last sent report" (real report bodies of this installation, staged answers);
// - the e-mail layout: a fresh host whose e-mail channel points at LocalMailbox (in memory, nothing leaves the machine); the real alert
//   "Embedding model … unavailable" (warning) is raised and delivered by e-mail to one administrator per language of the run; the received
//   HTML is shown in the browser as the recipient sees it.
public sealed partial class DocsPartC
{
    /// <summary>Where the OTLP receiver of this tool listens (the standard gRPC port, another free one when it is taken).</summary>
    private const int OtlpPort = 4317;

    /// <summary>A loopback port where nothing listens: the export to it fails for real.</summary>
    private const int UnreachableOtlpPort = 4999;

    /// <summary>The header saved with the export (a placeholder, never a real credential).</summary>
    private const string OtlpExampleHeaders = "Authorization=Bearer example-otlp-token";

    /// <summary>The message of the example error entry (it says what it is).</summary>

    private LocalOtlpReceiver? otlpReceiver;

    private async Task SeedObservabilityAsync()
    {
        log("  observability: local OTLP receiver, usage statistics with feature usage");
        otlpReceiver = await LocalOtlpReceiver.StartAsync(OtlpPort, log);
        // 4317 taken (another generator process running at the same time): the pages show the standard port all the same.
        if (otlpReceiver.Port != OtlpPort) shots.Paths.ShowAs($"127.0.0.1:{otlpReceiver.Port}", $"127.0.0.1:{OtlpPort}");

        // The logs need no staged entry: the seeded sign-ins leave real warnings; the error entry of logs/entry comes from a failed
        // download on a host of its own (CaptureLogEntryAsync).
        await host.Services.GetRequiredService<LogStore>().FlushAsync();

        // Both switches of Usage statistics on (they are on by default; a development build has no receiver, nothing is sent).
        await host.WithScopeAsync(async sp =>
        {
            var usage = sp.GetRequiredService<UsageStatisticsService>();
            var status = await usage.GetStatusAsync(CancellationToken.None);
            if (!status.Enabled) status = await usage.SetEnabledAsync(true, scope.DisplayName, scope.UserId, UsageAuditChannels.Ui, CancellationToken.None);
            if (!status.FeatureUsage) await usage.SetFeatureUsageAsync(true, scope.DisplayName, scope.UserId, UsageAuditChannels.Ui, CancellationToken.None);
        });
        await SeedSentUsageReportsAsync();
    }

    /// <summary>
    /// "Last sent report": a development build has no receiver, so the history of the last sends is written directly: three reports built
    /// by the product's own report code (the real preview with a report id), the newest accepted, one earlier send without an answer and
    /// one accepted the day before. Only the answers are staged; the payloads are real reports of this installation.
    /// </summary>
    private async Task SeedSentUsageReportsAsync()
    {
        await host.WithScopeAsync(async sp =>
        {
            var usage = sp.GetRequiredService<UsageStatisticsService>();
            var db = sp.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>();
            if (await db.UsageSentReports.AnyAsync()) return;
            var preview = await usage.PreviewAsync(CancellationToken.None);
            var now = DateTimeOffset.UtcNow;
            (TimeSpan Ago, string Outcome, int Status, string? Code, string Channel)[] sends =
            [
                (TimeSpan.FromHours(26), UsageSentReportOutcomes.Accepted, 200, null, UsageAuditChannels.System),
                (TimeSpan.FromHours(2), UsageSentReportOutcomes.Transient, 0, "network", UsageAuditChannels.System),
                (TimeSpan.FromMinutes(5), UsageSentReportOutcomes.Accepted, 200, null, UsageAuditChannels.Ui),
            ];
            string? retried = null;
            foreach (var (ago, outcome, status, code, channel) in sends)
            {
                // The send after the missing answer repeats the same report id (the receiver counts it once).
                var batchId = retried ?? Guid.NewGuid().ToString();
                retried = outcome == UsageSentReportOutcomes.Transient ? batchId : null;
                var body = UsageReportJson.Serialize(preview with
                {
                    BatchId = batchId, CreatedAt = (now - ago).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
                });
                db.UsageSentReports.Add(new UsageSentReport
                {
                    SentAt = now - ago, BatchId = batchId, Schema = preview.Schema, Buckets = preview.Buckets.Count,
                    Payload = System.Text.Encoding.UTF8.GetString(body), PayloadBytes = body.Length, Outcome = outcome, StatusCode = status, Code = code,
                    Channel = channel,
                });
            }
            await db.SaveChangesAsync();
        });
    }

    /// <summary>Stops the local OTLP receiver (after the last capture of the admin step; harmless when it never started).</summary>
    private async Task StopObservabilityAsync()
    {
        if (otlpReceiver is null) return;
        shots.Paths.Hide($"127.0.0.1:{otlpReceiver.Port}");
        await otlpReceiver.DisposeAsync();
        otlpReceiver = null;
    }

    private async Task CaptureObservabilityAsync(IPage page, DocsVariant variant)
    {
        await CaptureObservabilityPageAsync(page, variant);
        await CaptureLogsAsync(page, variant);
        await CaptureFeatureUsageAsync(page, variant);
        await CapturePluginMetersAsync(page, variant);
        await CaptureSupportedLanguagesAsync(page, variant);
    }

    // ------------------------------------------------------------------ Administration → Observability

    private async Task SaveExportAsync(int port, bool enabled, string? headers)
    {
        await host.WithScopeAsync(async sp =>
        {
            var admin = sp.GetRequiredService<ObservabilityAdministration>();
            var settings = (await admin.GetAsync(scope, CancellationToken.None)).Settings.Clone();
            settings.ExportEnabled = enabled;
            settings.Endpoint = $"http://127.0.0.1:{port}";
            settings.Protocol = OtlpProtocols.Grpc;
            settings.ExportIntervalSeconds = 10;
            settings.MetricsEnabled = true;
            settings.TracesEnabled = true;
            await admin.SaveAsync(scope, new ObservabilitySaveRequest(settings, headers), CancellationToken.None);
        });
    }

    /// <summary>Waits until the export status satisfies <paramref name="condition"/> (the exporter reports every export).</summary>
    private async Task<bool> WaitForExportAsync(Func<TelemetryExportStatus, bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var view = await host.WithScopeAsync(sp => sp.GetRequiredService<ObservabilityAdministration>().GetAsync(scope, CancellationToken.None));
            if (condition(view.Export)) return true;
            await Task.Delay(500);
        }
        return false;
    }

    private async Task CaptureObservabilityPageAsync(IPage page, DocsVariant variant)
    {
        var receiverPort = otlpReceiver?.Port ?? OtlpPort;

        // 1. A real failure: nothing listens on port 4999.
        await SaveExportAsync(UnreachableOtlpPort, true, OtlpExampleHeaders);
        if (!await WaitForExportAsync(s => s is { Active: true, LastErrorAt: not null }, TimeSpan.FromSeconds(60)))
            log($"    observability [{variant}]: the export to port {UnreachableOtlpPort} reported no error within a minute");
        await GotoAsync(page, "/admin/observability?tab=status");
        await page.Locator("[data-ui-id='admin.observability.tab.status'][aria-selected=true]").WaitForAsync();
        await PageAsync(page, variant, "observability/tab-status", "/admin/observability?tab=status");
        await GotoAsync(page, "/admin/observability?tab=export");
        await page.Locator("[data-ui-id='admin.observability.tab.export'][aria-selected=true]").WaitForAsync();
        await page.Locator("[data-ui-id='admin.observability.export.enabled']").ClickAsync();
        await DetailAsync(page, variant, "observability/save-bar", "[data-ui-id='admin.observability.save-bar']");
        await page.Locator("[data-ui-id='admin.observability.save-bar.discard']").ClickAsync();
        await page.Locator("[data-ui-id='admin.observability.save-bar']").WaitForAsync(new() { State = WaitForSelectorState.Detached });
        await PageAsync(page, variant, "observability/tab-export", "/admin/observability?tab=export");
        await GotoAsync(page, "/admin/observability?tab=exported");
        await page.Locator("[data-ui-id='admin.observability.tab.exported'][aria-selected=true]").WaitForAsync();
        await PageAsync(page, variant, "observability/tab-exported", "/admin/observability?tab=exported");
        await GotoAsync(page, "/admin/observability?tab=grafana");
        await page.Locator("[data-ui-id='admin.observability.tab.grafana'][aria-selected=true]").WaitForAsync();
        await PageAsync(page, variant, "observability/tab-grafana", "/admin/observability?tab=grafana");
        await GotoAsync(page, "/admin/observability?tab=status");
        await page.Locator("[data-testid=obs-export-state]").First.WaitForAsync();
        await SettleAsync(page);
        const string exportCard = "[data-testid=obs-status] > section:nth-child(1)";
        await DetailAsync(page, variant, "observability/status-failing", exportCard, new Regions
        {
            { "state", "[data-testid=obs-export-state]" },
            { "endpoint", "union:.obs-facts > dt:nth-of-type(1), .obs-facts > dd:nth-of-type(1)" },
            { "source", "union:.obs-facts > dt:nth-of-type(3), .obs-facts > dd:nth-of-type(3)" },
            { "last-success", "union:.obs-facts > dt:nth-of-type(5), .obs-facts > dd:nth-of-type(5)" },
            { "last-error", ".ci-callout" },
        });

        // 2. The export to the local receiver: it succeeds; the stale failure warning of the bell is resolved at once.
        await SaveExportAsync(receiverPort, true, null);
        host.Services.GetRequiredService<NotificationCenter>().Resolve("system:observability.export_failing");
        if (!await WaitForExportAsync(s => s is { Active: true, LastSuccessAt: not null }, TimeSpan.FromSeconds(60)))
            log($"    observability [{variant}]: no successful export to 127.0.0.1:{receiverPort} within a minute");
        await GotoAsync(page, "/admin/observability");
        await page.Locator("[data-testid=obs-form]").WaitForAsync();
        await SettleAsync(page);
        await PageAsync(page, variant, "observability/page", "/admin/observability", new Regions
        {
            { "export-status", exportCard },
            { "log-status", "[data-testid=obs-status] > section:nth-child(2)" },
            // The tab row as a whole: beside the Export tab alone (between two other tabs, under the subtitle) no place is free.
            { "tabs", ".ci-tabset > [role=tablist]" },
        }, until: "[data-testid=obs-status]", below: 120, fade: true);

        // Test connection with the saved settings (and the saved header): every selected signal reaches the receiver.
        await page.Locator("[data-ui-id='admin.observability.tab.export']").ClickAsync();
        await page.Locator("[data-testid=obs-test]").ClickAsync();
        await page.Locator("[data-testid=obs-test-result]").WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page);
        await DetailAsync(page, variant, "observability/export", "section:has(#obs-export-enabled)", new Regions
        {
            { "enabled", "label.ci-check:has(#obs-export-enabled)" },
            { "endpoint", ".ci-field:has(#obs-endpoint)" },
            { "protocol", ".ci-field:has(#obs-protocol)" },
            { "interval", ".ci-field:has(#obs-interval)" },
            { "headers", "div.ci-stack-sm:has(#obs-headers)" },
            { "test", "[data-testid=obs-test]" },
            { "result", "[data-testid=obs-test-result]" },
        });

        // Metrics: a group switched as a whole (HTTP requests) and the opened HTTP API endpoints group (Per API key is off by default:
        // "1 of 2", opened by itself).
        await DetailAsync(page, variant, "observability/metrics", "section:has(#obs-metrics-enabled)", new Regions
        {
            { "enabled", "label.ci-check:has(#obs-metrics-enabled)" },
            { "group", ".obs-group:has(#obs-group-http) > .obs-group-head" },
            { "sets", ".obs-group:has(#obs-group-api) .obs-sets" },
            { "count", ".obs-group:has(#obs-group-api) .obs-group-count" },
        }, focus: true);

        // The local log store, after "Check folder" for the (default) folder.
        await page.Locator("[data-ui-id='admin.observability.tab.status']").ClickAsync();
        await page.Locator("[data-testid=obs-check-folder]").ClickAsync();
        await page.Locator("[data-testid=obs-folder-result]").WaitForAsync();
        await SettleAsync(page);
        await DetailAsync(page, variant, "observability/log-store", "section:has(#obs-store-enabled)", new Regions
        {
            { "enabled", "label.ci-check:has(#obs-store-enabled)" },
            { "folder", ".ci-field:has(#obs-store-folder)" },
            { "level", ".ci-field:has(#obs-store-level)" },
            { "rotate", ".ci-field:has(#obs-store-file-size)" },
            { "disk-warning", ".ci-field:has(#obs-store-disk-warning)" },
            { "check-folder", "union:[data-testid=obs-check-folder], [data-testid=obs-folder-result]" },
            { "app-retention", "union:h3:has(+ [data-testid=obs-retention-app]), [data-testid=obs-retention-app]" },
            { "security-retention", "union:h3:has(+ [data-testid=obs-retention-security]), [data-testid=obs-retention-security]" },
        });

        // What is exported (free, always shown): the signals that are on and what never leaves the server, built from the registered
        // meters. Captured while the export runs, so the signals read as "Sent".
        await page.Locator("[data-ui-id='admin.observability.tab.exported']").ClickAsync();
        await page.Locator("[data-testid=obs-exported-signals]").ScrollIntoViewIfNeededAsync();
        await SettleAsync(page, 300);
        await DetailAsync(page, variant, "observability/exported", "[data-testid=obs-exported]", new Regions
        {
            { "signals", "[data-testid=obs-exported-signals]" },
            { "never-exported", "[data-testid=obs-never-exported]" },
            { "group", "[data-testid=obs-exported-groups] [data-testid=obs-exported-group]:nth-child(1)" },
        }, focus: true);

        // Nothing is exported during the rest of the run; endpoint and header stay saved.
        await SaveExportAsync(receiverPort, false, null);
    }

    // ------------------------------------------------------------------ Administration → Logs

    private async Task SearchLogsAsync(IPage page, string? level, string? text)
    {
        await page.Locator("#logs-level").SelectOptionAsync(level ?? "");
        await page.Locator("#logs-text").FillAsync(text ?? "");
        await page.Locator("[data-testid=logs-search]").ClickAsync();
        await page.WaitForTimeoutAsync(300);
        await page.Locator("[data-testid=logs-count]").WaitForAsync();
        await SettleAsync(page);
    }

    private async Task CaptureLogsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/logs");
        await page.Locator("[data-testid=logs-count]").WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page);

        // The page with a short list: the warnings of the last 24 hours (the full list holds hundreds of entries). The errors only when
        // there are fewer than 3 warnings and at least as many errors: never an empty list (a long one is cut below).
        await SearchLogsAsync(page, "Warning", null);
        var rows = await page.Locator("[data-testid=logs-row]").CountAsync();
        if (rows < 3)
        {
            await SearchLogsAsync(page, "Error", null);
            var errors = await page.Locator("[data-testid=logs-row]").CountAsync();
            if (errors >= rows) rows = errors;
            else
            {
                await SearchLogsAsync(page, "Warning", null);
                rows = await page.Locator("[data-testid=logs-row]").CountAsync();
            }
        }
        if (rows > 14)
        {
            // Still long: the list is shown up to its 12th entry for this capture (the footer with the count stays on the picture).
            log($"    logs/page [{variant}]: {rows} entries; the capture shows the first 12");
            await AddStyleAsync(page, "[data-testid=logs-row]:nth-child(n+13) { display: none !important; }");
        }
        await PageAsync(page, variant, "logs/page", "/admin/logs", new Regions
        {
            { "actions", ".ci-page-header-actions" },
            { "tabs", ".ci-tabs:has(#logs-tab-app)" },
            { "filters", "[data-testid=logs-filters]" },
            { "table", "[data-testid=logs-table]" },
            { "footer", ".ci-section-foot:has([data-testid=logs-count])" },
        }, until: ".ci-section-foot:has([data-testid=logs-count])", below: 40);

        // The filters with More filters opened.
        await GotoAsync(page, "/admin/logs");
        await page.Locator("[data-testid=logs-count]").WaitForAsync(new() { Timeout = 60_000 });
        await page.Locator("details.logs-more > summary").ClickAsync();
        await SettleAsync(page, 300);
        await DetailAsync(page, variant, "logs/filters", ".ci-card:has([data-testid=logs-filters])", new Regions
        {
            { "text", ".ci-field:has(#logs-text)" },
            { "level", ".ci-field:has(#logs-level)" },
            { "time", ".ci-field:has(#logs-range)" },
            { "more", "union:details.logs-more > summary, .ci-field:has(#logs-category), .ci-field:has(#logs-trace), .ci-field:has(#logs-user), .ci-field:has(#logs-project)" },
            { "channel", ".ci-field:has(#logs-channel)" },
            { "buttons", ".ci-cluster:has([data-testid=logs-search])" },
        });

        // The entry drawer (logs/entry) comes from a host of its own with a real failed download (CaptureLogEntryAsync).

        // Send by e-mail (not sent).
        await GotoAsync(page, "/admin/logs");
        await page.Locator("[data-testid=logs-count]").WaitForAsync(new() { Timeout = 60_000 });
        await page.Locator("[data-testid=logs-email]").ClickAsync();
        var mail = page.Locator("[data-testid=logs-email-dialog]");
        await mail.WaitForAsync();
        await page.Locator("#logs-email-to").FillAsync("admin@example.org");
        await SettleAsync(page, 300);
        await DetailAsync(page, variant, "logs/email-dialog", "[data-testid=logs-email-dialog]", new Regions
        {
            { "to", ".ci-field:has(#logs-email-to)" },
            { "content", ".ci-segmented" },
            { "send", "[data-testid=logs-email-send]" },
        });
        await mail.Locator(".ci-dialog-foot button").First.ClickAsync();
        await page.WaitForTimeoutAsync(300);

        // Delete: files before the proposed day, DELETE typed; the dialog is cancelled (nothing is deleted).
        await page.Locator("[data-testid=logs-delete]").ClickAsync();
        var delete = page.Locator("[data-testid=logs-delete-dialog]");
        await delete.WaitForAsync();
        await page.Locator("#logs-delete-confirm").FillAsync(LogStoreService.DeleteConfirmation);
        await SettleAsync(page, 300);
        await DetailAsync(page, variant, "logs/delete-dialog", "[data-testid=logs-delete-dialog]", new Regions
        {
            { "range", ".ci-segmented" },
            { "before", ".ci-field:has(#logs-delete-before)" },
            { "confirm", ".ci-field:has(#logs-delete-confirm)" },
            { "delete", "[data-testid=logs-delete-confirm-button]" },
        });
        await delete.Locator(".ci-dialog-foot button").First.ClickAsync();
        await page.WaitForTimeoutAsync(300);

        // The security log after Verify integrity.
        await page.Locator("#logs-tab-security").ClickAsync();
        await page.Locator("[data-testid=logs-verify]").WaitForAsync();
        await page.Locator("[data-testid=logs-count]").WaitForAsync();
        await page.Locator("[data-testid=logs-verify]").ClickAsync();
        await page.Locator("[data-testid=logs-chain-result]").WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page);
        var shown = Math.Min(await page.Locator("[data-testid=logs-row]").CountAsync(), 6);
        await PageAsync(page, variant, "logs/security", "/admin/logs", new Regions
        {
            { "tab", "#logs-tab-security" },
            { "verify", "[data-testid=logs-verify]" },
            { "result", "[data-testid=logs-chain-result]" },
        }, until: shown > 0 ? $"[data-testid=logs-row] >> nth={shown - 1}" : "[data-testid=logs-table]", below: 40, fade: shown > 0);
    }

    // ------------------------------------------------------------------ Usage statistics: the two switches

    private async Task CaptureFeatureUsageAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/usage-statistics");
        if (await page.Locator("[data-testid=usage-statistics-page]").CountAsync() == 0) return;
        await page.Locator("[data-testid=usage-status]").WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page);
        await DetailAsync(page, variant, "usage-statistics/feature-usage", "[data-testid=usage-statistics-page]", new Regions
        {
            { "enable", "label.ci-check:has([data-testid=usage-enabled])" },
            { "feature-usage", "label.ci-check:has([data-testid=usage-feature-usage])" },
            { "feature-since", "[data-testid=usage-status] > div:has([data-testid=usage-feature-since])" },
        }, pad: PanelPad, focus: true);
    }

    // ------------------------------------------------------------------ Usage statistics: plugin meters of the next report (plugin API 1.6)

    private async Task CapturePluginMetersAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/usage-statistics");
        if (await page.Locator("[data-testid=usage-statistics-page]").CountAsync() == 0) return;
        var meters = page.Locator("[data-ui-id='admin.usage-statistics.preview.plugin-meters']");
        try { await meters.WaitForAsync(new() { Timeout = 60_000 }); }
        catch (TimeoutException) { log($"    usage-statistics/plugin-meters [{variant}]: the preview did not load"); return; }
        await SettleAsync(page);
        await DetailAsync(page, variant, "usage-statistics/plugin-meters", "[data-ui-id='admin.usage-statistics.preview.plugin-meters']", new Regions
        {
            // The table of the meters, or the note that there are none (or that the feature usage is not included).
            { "meters", ":scope > :last-child" },
        }, pad: PanelPad, focus: true);
    }

    // ------------------------------------------------------------------ Plugins: supported languages

    private async Task CaptureSupportedLanguagesAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/settings#supported-languages");
        await page.Locator("[data-testid=supported-languages] [data-testid=supported-language]").First.WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page);
        // A language analyzed with Tree-sitter (the table's first one), else the first row when Tree-sitter is not active here.
        var row = await page.Locator("[data-testid=supported-languages] tr:has(td[data-tree-sitter=Active])").CountAsync() > 0
            ? "tr:has(td[data-tree-sitter=Active])"
            : "tr:has([data-testid=supported-language])";
        if (!row.Contains("Active", StringComparison.Ordinal)) log($"    plugins/languages [{variant}]: no language with active Tree-sitter analysis on this machine");
        await DetailAsync(page, variant, "plugins/languages", "[data-testid=supported-languages]", new Regions
        {
            { "tree-sitter-status", "[data-testid=tree-sitter-status]" },
            { "level", $"{row} [data-testid=language-level]" },
            { "analyzer", $"{row} > td:nth-child(3)" },
            { "features", $"{row} [data-testid=language-features]" },
            { "extensions", $"{row} > td:nth-child(5)" },
        }, focus: true);
    }

    // ------------------------------------------------------------------ Notifications: the e-mail layout

    /// <summary>Display names of the administrators who receive the notification e-mail in their language.</summary>
    private static readonly Dictionary<string, string> MailAdministratorNames = new(StringComparer.Ordinal)
    {
        ["de"] = "Systemadministrator", ["fr"] = "Administrateur système", ["es"] = "Administrador del sistema",
        ["it"] = "Amministratore di sistema", ["pt"] = "Administrador do sistema", ["tr"] = "Sistem yöneticisi",
        ["el"] = "Διαχειριστής συστήματος", ["ar"] = "مسؤول النظام",
    };

    /// <summary>
    /// The e-mail layout (<c>notifications/email-layout</c>): a short-lived host with its own data directory whose e-mail channel points at
    /// <see cref="LocalMailbox"/>. The alert "Embedding model … unavailable" (warning) is raised through the monitoring notifications and
    /// delivered by the real dispatcher to one administrator per language of the run, each reading it in that language; each received HTML message is shown in
    /// the browser (logo inline as in the message) in the light and the dark scheme. Call it after the admin host is disposed, like
    /// <see cref="CaptureCentralAsync"/>.
    /// </summary>
    public async Task CaptureEmailLayoutAsync(IBrowser browser)
    {
        var data = Path.Combine(options.WorkDirectory, "data-mail");
        if (Directory.Exists(data)) DemoSeeder.DeleteDirectory(data);
        log("E-mail layout (fresh data directory data-mail, e-mail to the local mailbox)");
        await using var mailbox = new LocalMailbox();
        await using var mailHost = await DemoHost.StartAsync(Path.Combine(options.RepositoryRoot, "src", "ContextIndex.Web"), data, DocsResourceProbe.Register, new Dictionary<string, string>
        {
            ["ContextIndex:Monitoring:InstanceName"] = InstanceName,
            ["ContextIndex:RateLimiting:AuthPermitLimit"] = "1000",
        });
        var user = await mailHost.EnsureAdministratorAsync(DocsScenario.AdminUserName, DocsScenario.AdminDisplayName, "admin@example.org");
        var mailScope = DemoHost.AdminScope with { UserId = user.Id, DisplayName = DocsScenario.AdminDisplayName };
        // One administrator per language of the run, reading the notifications in that language (English: the administrator).
        string AddressOf(string language) => language == "en" ? "admin@example.org" : $"admin-{language}@example.org";
        var languages = DocsVariant.All.Select(v => v.Language).Distinct().ToArray();
        await mailHost.WithScopeAsync(async sp =>
        {
            foreach (var language in languages.Where(l => l != "en"))
            {
                var reader = await sp.GetRequiredService<UserService>().CreateAsync(mailScope, $"admin-{language}", MailAdministratorNames[language],
                    AddressOf(language), AdminSeedPassword, Roles.Administrator, CancellationToken.None);
                await sp.GetRequiredService<MyNotificationsService>().SetLanguageAsync(reader.Id, language, CancellationToken.None);
            }
            await sp.GetRequiredService<MyNotificationsService>().SetLanguageAsync(user.Id, "en", CancellationToken.None);

            var notifications = sp.GetRequiredService<NotificationAdminService>();
            var settings = (await notifications.GetAsync(mailScope, CancellationToken.None)).Settings.Clone();
            settings.PublicBaseUrl = "https://contextindex.example.org";
            settings.Email.Enabled = true;
            settings.Email.Host = "127.0.0.1";
            settings.Email.Port = mailbox.Port;
            settings.Email.Security = SmtpSecurityModes.None;
            settings.Email.UserName = null;
            settings.Email.FromAddress = "contextindex@example.org";
            settings.Email.FromName = "ContextIndex";
            settings.Types[NotificationEventTypes.EmbeddingUnavailable] = new TypePolicy { Channels = [NotificationChannels.InApp, NotificationChannels.Email] };
            await notifications.SaveAsync(mailScope, new NotificationSettingsUpdate { Settings = settings }, CancellationToken.None);

            // The alert as the alert evaluator raises it when the embedding model of a profile is not available.
            await sp.GetRequiredService<NotificationService>().RaiseAsync("system:embedding:default", NotificationKinds.EmbeddingUnavailable, "warning",
                "Embedding model 'multilingual-e5-small' unavailable",
                "Model files for 'multilingual-e5-small' are not installed. Semantic search falls back to keyword search and new chunks are not embedded.",
                null, ["multilingual-e5-small"], CancellationToken.None);
        });

        // The dispatcher runs every few seconds.
        LocalMailbox.Received? Find(string address) => mailbox.Messages.FirstOrDefault(m =>
            m.To.Any(t => t.Contains(address, StringComparison.OrdinalIgnoreCase)) && LocalMailbox.HtmlOf(m).Contains("ci-container", StringComparison.Ordinal));
        var deadline = DateTime.UtcNow.AddSeconds(90);
        while (languages.Any(l => Find(AddressOf(l)) is null) && DateTime.UtcNow < deadline) await Task.Delay(500);

        foreach (var variant in DocsVariant.All)
        {
            var message = Find(AddressOf(variant.Language));
            if (message is null)
            {
                Fail($"notifications/email-layout [{variant}]", new TimeoutException("no notification e-mail arrived in the local mailbox"));
                continue;
            }
            // The logo is an inline (cid:) image of the message: shown from the same bytes.
            var html = LocalMailbox.HtmlOf(message).Replace("cid:" + ContextIndex.Modules.Notifications.Channels.EmailLayout.LogoContentId,
                "data:image/png;base64," + Convert.ToBase64String(ContextIndex.Modules.Notifications.Channels.EmailLayout.Logo), StringComparison.Ordinal);
            await using var context = await browser.NewContextAsync(new BrowserNewContextOptions
            {
                Locale = variant.Locale,
                TimezoneId = "Europe/Zurich",
                ColorScheme = variant.Theme == "dark" ? ColorScheme.Dark : ColorScheme.Light,
                ViewportSize = new ViewportSize { Width = DocsShots.ViewportWidth, Height = DocsShots.ViewportHeight },
                DeviceScaleFactor = Capture.Scale,
                ReducedMotion = ReducedMotion.Reduce,
            });
            var page = await context.NewPageAsync();
            await page.SetContentAsync(html);
            await page.EvaluateAsync("() => document.fonts.ready");
            await page.WaitForTimeoutAsync(300);
            await DetailAsync(page, variant, "notifications/email-layout", "table.ci-container", new Regions
            {
                { "header", ":scope > tbody > tr:first-child > td" },
                { "severity", "union:td.ci-card > div:first-child, td.ci-card td.ci-pad > p:first-child" },
                { "body", "union:td.ci-card td.ci-pad > p.ci-text, td.ci-card table.ci-facts" },
                { "button", "table.ci-button-table td:has(> a.ci-button-link)" },
                { "footer", "td.ci-rule" },
            }, pad: 24);
        }
        shots.Save();
    }

    /// <summary>
    /// A minimal OTLP/gRPC receiver on a loopback port (HTTP/2 without TLS): it answers every export with an empty, successful gRPC
    /// response, so the export and "Test connection" of Administration → Observability succeed without a collector.
    /// </summary>
    private sealed class LocalOtlpReceiver : IAsyncDisposable
    {
        private readonly WebApplication app;
        private int requests;

        private LocalOtlpReceiver(WebApplication app, int port)
        {
            this.app = app;
            Port = port;
        }

        public int Port { get; }

        public int Requests => requests;

        public static async Task<LocalOtlpReceiver> StartAsync(int preferredPort, Action<string> log)
        {
            foreach (var port in new[] { preferredPort, 0 })
            {
                var builder = WebApplication.CreateSlimBuilder();
                builder.Logging.ClearProviders();
                builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, port, listen => listen.Protocols = HttpProtocols.Http2));
                var app = builder.Build();
                LocalOtlpReceiver? receiver = null;
                app.Run(async context =>
                {
                    if (receiver is not null) Interlocked.Increment(ref receiver.requests);
                    await context.Request.Body.CopyToAsync(Stream.Null);
                    context.Response.StatusCode = StatusCodes.Status200OK;
                    context.Response.ContentType = "application/grpc";
                    // One gRPC frame with an empty Export…ServiceResponse: not compressed, length 0.
                    await context.Response.Body.WriteAsync(new byte[5]);
                    context.Response.AppendTrailer("grpc-status", "0");
                });
                try
                {
                    await app.StartAsync();
                }
                catch (IOException ex)
                {
                    log($"    OTLP receiver: port {port} is taken ({ex.Message.Split('\n')[0]}); using another one");
                    await app.DisposeAsync();
                    continue;
                }
                var address = app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
                    .Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()?.Addresses.FirstOrDefault();
                var actual = address is not null && Uri.TryCreate(address, UriKind.Absolute, out var uri) ? uri.Port : port;
                receiver = new LocalOtlpReceiver(app, actual);
                log($"    OTLP receiver on 127.0.0.1:{actual} (gRPC)");
                return receiver;
            }
            throw new InvalidOperationException("The local OTLP receiver could not start.");
        }

        public async ValueTask DisposeAsync()
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}
