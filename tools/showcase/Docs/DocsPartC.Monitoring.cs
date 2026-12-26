// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Monitoring.Analytics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace ContextIndex.Showcase.Docs;

// Operations dashboard, system monitor, MCP, AI chat and API analytics, search quality.
public sealed partial class DocsPartC
{
    /// <summary>REST searches about the example projects: (query, project or null for all, mode).</summary>
    private static readonly (string Query, string? Project, string Mode)[] MonUsageSearches =
    [
        ("basket checkout integration event", "eshop", "hybrid"),
        ("How does the ordering service validate a new order?", "eshop", "semantic"),
        ("CatalogItem price change", "eshop", "keyword"),
        ("authorization code flow with PKCE", "openiddict-core", "hybrid"),
        ("token endpoint client authentication", "openiddict-core", "semantic"),
        ("refresh token rotation", "openiddict-core", "keyword"),
        ("MudDataGrid sorting and filtering", "mudblazor", "hybrid"),
        ("dark mode theme palette", "mudblazor", "semantic"),
        ("MudDialog options", "mudblazor", "keyword"),
        ("owner pets and visits", "spring-petclinic", "hybrid"),
        ("validation of the pet birth date", "spring-petclinic", "semantic"),
        ("OwnerController", "spring-petclinic", "keyword"),
        ("dependency injection with Depends", "fastapi", "hybrid"),
        ("protect an endpoint with OAuth2 and JWT tokens", "fastapi", "semantic"),
        ("BackgroundTasks", "fastapi", "keyword"),
        ("router group middleware", "gin", "hybrid"),
        ("bind a JSON request body", "gin", "semantic"),
        ("wildcard path parameters", "gin", "keyword"),
        ("request validation error response", null, "hybrid"),
        ("how is a user authenticated", null, "semantic"),
    ];

    /// <summary>Keyword searches for terms that none of the example projects contains (zero results on Search quality).</summary>
    private static readonly string[] MonZeroResultSearches = ["copybook", "VSAM dataset", "JCL", "copybook"];

    /// <summary>
    /// Real usage for the analytics pages, in four rounds 20 seconds apart (the minute charts of the last hour get several points):
    /// REST searches about the example projects with an API key in the three modes, keyword searches without results, a request
    /// for an unknown project (404) and requests with a key that does not exist (401), and MCP tool calls of two clients over
    /// <c>/mcp</c>, one of them for a file that does not exist (a failed call). Query text recording is turned on first, and stays on.
    /// </summary>
    private async Task SeedUsageAsync()
    {
        log("    usage: REST searches and MCP tool calls");
        // Query text is recorded (off by default) and stays on: Search quality reads the switch when it shows the most frequent
        // queries without results, so it must still be on when the page is captured.
        await host.WithScopeAsync(async sp =>
        {
            var store = sp.GetRequiredService<ISettingsStore>();
            var settings = await store.GetAsync();
            settings.RecordQueryText = true;
            await store.SaveAsync(settings, DocsScenario.AdminDisplayName);
        });
        var rest = await host.WithScopeAsync(sp => sp.GetRequiredService<ApiKeyService>().CreateAsync(scope, "Build pipeline (REST)", null, 90, null, CancellationToken.None));
        var agent = await host.WithScopeAsync(sp => sp.GetRequiredService<ApiKeyService>().CreateAsync(scope, "Coding agent (MCP)", null, 90, null, CancellationToken.None));
        var assistant = await host.WithScopeAsync(sp => sp.GetRequiredService<ApiKeyService>().CreateAsync(scope, "Docs assistant (MCP)", null, 90, null, CancellationToken.None));

        using var http = new HttpClient { BaseAddress = host.BaseUri };
        http.DefaultRequestHeaders.Add("X-Api-Key", rest.Secret);
        for (var round = 0; round < 4; round++)
        {
            if (round > 0) await Task.Delay(TimeSpan.FromSeconds(20));
            foreach (var (query, project, mode) in MonUsageSearches.Where((_, i) => round == 0 || i % 4 == round))
            {
                var url = $"/api/v1/search?q={Uri.EscapeDataString(query)}&mode={mode}" + (project is null ? "" : "&project=" + project);
                using var response = await http.GetAsync(url);
                if (!response.IsSuccessStatusCode) log($"      search '{query}': HTTP {(int)response.StatusCode}");
            }
            foreach (var query in MonZeroResultSearches.Where((_, i) => i % 2 == round % 2))
                (await http.GetAsync($"/api/v1/search?q={Uri.EscapeDataString(query)}&mode=keyword")).Dispose();
            (await http.GetAsync("/api/v1/projects")).Dispose();
            if (round % 2 == 1) (await http.GetAsync("/api/v1/projects/inventory-service")).Dispose();
            if (round == 3)
            {
                using var wrong = new HttpClient { BaseAddress = host.BaseUri };
                wrong.DefaultRequestHeaders.Add("X-Api-Key", "cix_this-key-does-not-exist");
                for (var i = 0; i < 3; i++) (await wrong.GetAsync("/api/v1/search?q=router")).Dispose();
            }

            await MonCallMcpAsync(agent.Secret, "coding-agent", round switch
            {
                0 =>
                [
                    ("get_project_information", new()),
                    ("search_knowledge", new() { ["query"] = "How does Gin match a request path to a route?", ["projectIds"] = new[] { "gin" } }),
                    ("find_entities", new() { ["name"] = "RouterGroup", ["projectIds"] = new[] { "gin" } }),
                    ("get_project_structure", new() { ["projectId"] = "eshop" }),
                ],
                1 =>
                [
                    ("search_knowledge", new() { ["query"] = "validate a token request with an authorization code" }),
                    ("find_entities", new() { ["name"] = "MudDataGrid" }),
                    ("get_architecture_map", new() { ["projectIds"] = new[] { "eshop" } }),
                    ("get_document", new() { ["projectId"] = "gin", ["path"] = "routergroup.go", ["maxLines"] = 80 }),
                ],
                2 =>
                [
                    ("analyze_impact", new() { ["entity"] = "Owner", ["projectIds"] = new[] { "spring-petclinic" } }),
                    ("search_knowledge", new() { ["query"] = "dependency injection with Depends", ["projectIds"] = new[] { "fastapi" } }),
                    // A real failure: a file that does not exist.
                    ("get_document", new() { ["projectId"] = "gin", ["path"] = "docs/routing.md" }),
                ],
                _ =>
                [
                    ("get_cross_project_map", new()),
                    ("get_indexing_status", new()),
                    ("search_knowledge", new() { ["query"] = "theme palette for dark mode", ["projectIds"] = new[] { "mudblazor" } }),
                ],
            });
            await MonCallMcpAsync(assistant.Secret, "docs-assistant",
            [
                ("search_knowledge", new() { ["query"] = round % 2 == 0 ? "OAuth2PasswordBearer" : "owner validation", ["mode"] = "keyword" }),
                ("get_project_information", new() { ["projectId"] = round % 2 == 0 ? "fastapi" : "spring-petclinic" }),
            ]);
        }
    }

    private async Task MonCallMcpAsync(string secret, string clientName, IReadOnlyList<(string Tool, Dictionary<string, object?> Arguments)> calls)
    {
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(host.BaseUri, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp, Name = clientName,
            AdditionalHeaders = new Dictionary<string, string> { ["X-Api-Key"] = secret },
        });
        // The clientInfo name is what "By client label" shows (self-reported by the client).
        await using var mcp = await McpClient.CreateAsync(transport, new McpClientOptions { ClientInfo = new Implementation { Name = clientName, Version = "1.0.0" } });
        foreach (var (tool, arguments) in calls)
        {
            try { await mcp.CallToolAsync(tool, arguments); }
            catch (Exception ex) { log($"      MCP {tool}: {ex.Message}"); }
        }
    }

    /// <summary>Ratings of the real chat answers of the models step, and reference queries evaluated against the live index.</summary>
    private async Task SeedMonitoringAsync()
    {
        await host.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IChatDb>();
            var chat = sp.GetRequiredService<ChatService>();
            var answers = await db.ChatMessages.AsNoTracking()
                .Where(m => m.Role == ChatRoles.Assistant && m.Status == ChatMessageStatus.Complete)
                .OrderBy(m => m.Id).Select(m => new { m.Id, m.ConversationId }).ToListAsync();
            for (var i = 0; i < answers.Count; i++)
            {
                var feedback = i == answers.Count - 1 && answers.Count > 2 ? ChatFeedback.Down : ChatFeedback.Up;
                try { await chat.SetFeedbackAsync(scope, answers[i].ConversationId, answers[i].Id, new ChatFeedbackRequest { Feedback = feedback }, CancellationToken.None); }
                catch (Exception ex) { log($"    chat feedback: {ex.Message}"); }
            }
            log($"    chat feedback on {answers.Count} answers");
        });

        await host.WithScopeAsync(async sp =>
        {
            var quality = sp.GetRequiredService<SearchQualityService>();
            ReferenceQueryRequest[] references =
            [
                new("How does the router match path parameters?", "tree.go", "gin", "hybrid"),
                new("How are dependencies declared with Depends resolved?", "dependencies/utils.py", "fastapi", "hybrid"),
                new("protect an endpoint with OAuth2 and JWT tokens", "docs/tutorial/security/", "fastapi", "semantic"),
                new("Where is a new owner validated and saved?", "src/main/java/org/springframework/samples/petclinic/owner/OwnerController.java", "spring-petclinic", "hybrid"),
                new("token request with an authorization code", "OpenIddict.Server/OpenIddictServerHandlers.Exchange.cs", "openiddict-core", "hybrid"),
                new("MudDataGrid sort and filter rows", "Components/DataGrid/MudDataGrid.razor.cs", "mudblazor", "keyword"),
                new("basket stored per buyer", "src/Basket.API/", "eshop", "semantic"),
            ];
            foreach (var reference in references) await quality.AddReferenceQueryAsync(scope, reference, CancellationToken.None);
            var summary = await quality.EvaluateAsync(scope, CancellationToken.None);
            log($"    reference queries: Hit@1 {summary.HitAt1Percent} %, Hit@10 {summary.HitAt10Percent} %");
        });
    }

    // ------------------------------------------------------------------ captures

    /// <summary>The n-th child of the captured element (tiles of a grid).</summary>
    private static string MonChild(int n) => $":scope > :nth-child({n})";

    /// <summary>The n-th field of an analytics filter form.</summary>
    private static string MonFilter(int n) => $"[data-testid=analytics-filters] > :nth-child({n})";

    private async Task CaptureMonitoringAsync(IPage page, DocsVariant variant)
    {
        await CaptureOperationsAsync(page, variant);
        await CaptureSystemMonitorAsync(page, variant);
        await CaptureApiAnalyticsAsync(page, variant);
        await CaptureMcpAnalyticsAsync(page, variant);
        await CaptureChatAnalyticsAsync(page, variant);
        await CaptureTokenAnalyticsAsync(page, variant);
        await CaptureSearchQualityAsync(page, variant);
    }

    private async Task CaptureOperationsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/operations");
        await page.Locator("[data-testid=operations-kpis]").WaitForAsync();
        await SettleAsync(page, 800);
        await PageAsync(page, variant, "operations/page", "/operations", new Regions
        {
            { "kpis", "[data-testid=operations-kpis]" },
            { "resources", "[data-testid=panel-resources]" },
            { "indexing", "[data-testid=panel-indexing]" },
            { "trends", "[data-testid=panel-trends]" },
            { "health", "[data-testid=panel-health]" },
            { "errors", "[data-testid=panel-errors]" },
            { "events", "[data-testid=panel-events]" },
            { "storage", "[data-testid=panel-storage]" },
        });
        await DetailAsync(page, variant, "operations/kpis", "[data-testid=operations-kpis]", new Regions
        {
            { "projects", MonChild(1) },
            { "documents", MonChild(2) },
            { "index-health", MonChild(3) },
            { "mcp", MonChild(4) },
            { "api", MonChild(5) },
            { "cpu-ram", MonChild(6) },
        }, pad: PanelPad);
        await DetailAsync(page, variant, "operations/health", "[data-testid=panel-health]");
    }

    private async Task CaptureSystemMonitorAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/monitoring/system?tab=overview");
        await page.Locator("[data-testid=resource-kpis]").WaitForAsync();
        // A few live samples for the charts of the last minutes.
        await SettleAsync(page, 3000);
        // The published overview continues into CPU. Take its live panel from the Processor tab.
        await page.Locator("[data-ui-id='monitoring.system.tab.processor']").ClickAsync();
        await using var cpu = await page.GetByTestId("monitor-cpu").EvaluateHandleAsync("e => e.cloneNode(true)");
        await page.Locator("[data-ui-id='monitoring.system.tab.overview']").ClickAsync();
        await page.Locator(".ci-mon-nav").EvaluateAsync("(nav, cpu) => { cpu.dataset.docsCpu = ''; nav.after(cpu); }", cpu);
        // Keep transient host-load warnings out of the overview and its six numbered regions.
        await PageStyles.AddAsync(page, "body:has([data-docs-cpu]) [data-testid=usage-warning] { display: none !important; }");
        var window = await shots.FitRowAsync(page, "[data-testid=time-range]", "[data-testid=pause-live]", "system-monitor/page");
        await PageAsync(page, variant, "system-monitor/page", "/monitoring/system", new Regions
        {
            { "range", "[data-testid=time-range]" },
            { "view", "[data-testid=view-mode]" },
            { "pause", "[data-testid=pause-live]" },
            { "status", "[data-testid=sample-time]" },
            { "kpis", "[data-testid=resource-kpis]" },
            { "sections", ".ci-mon-nav" },
        }, until: ".ci-mon-nav", below: 220, fade: true);
        await cpu.EvaluateAsync("e => e.remove()");
        await DocsShots.RestoreWindowAsync(page, window);

        // Pause the live view: the values stand still while the sections are captured.
        await page.Locator("[data-testid=pause-live]").ClickAsync();
        await SettleAsync(page, 300);
        await page.Locator("[data-ui-id='monitoring.system.tab.processor']").ClickAsync();
        await DetailAsync(page, variant, "system-monitor/cpu", "[data-testid=monitor-cpu]", new Regions
        {
            { "figures", ".ci-mon-figures" },
            { "share", "[data-testid=cpu-share]" },
            { "chart", "[data-testid=cpu-chart]" },
            { "cores", "[data-testid=core-grid], [data-testid=cores-unavailable]" },
            { "facts", "[data-testid=processor-facts]" },
        });
        await page.Locator("[data-ui-id='monitoring.system.tab.memory']").ClickAsync();
        await DetailAsync(page, variant, "system-monitor/memory", "[data-testid=monitor-memory]", new Regions
        {
            { "breakdown", "[data-testid=memory-breakdown]" },
            { "chart", "[data-testid=memory-chart]" },
            { "facts", "[data-testid=memory-facts]" },
        });
        await page.Locator("[data-ui-id='monitoring.system.tab.disk']").ClickAsync();
        await DetailAsync(page, variant, "system-monitor/disks", "[data-testid=monitor-disks]", new Regions
        {
            { "charts", ".ci-grid-2" },
            { "disks", "[data-testid=disk-table], [data-testid=disks-unavailable]" },
            { "volumes", "[data-testid=volume-table]" },
            { "facts", "[data-testid=disk-facts]" },
        });
        await page.Locator("[data-ui-id='monitoring.system.tab.overview']").ClickAsync();
        await DetailAsync(page, variant, "system-monitor/network", "[data-testid=monitor-network]", new Regions
        {
            { "unit", "[data-testid=network-unit]" },
            { "chart", "[data-testid=network-chart]" },
            { "interfaces", "[data-testid=network-table], [data-testid=network-unavailable]" },
        });
        // GPU: the first device's chart and its figures when this machine reports any, otherwise the reason (marked twice: same numbers).
        await page.Locator("[data-ui-id='monitoring.system.tab.gpu']").ClickAsync();
        await page.Locator("[data-testid=gpu-card], [data-testid=gpu-unavailable]").First.WaitForAsync();
        var gpu = await page.Locator("[data-testid=gpu-card]").CountAsync() > 0;
        await DetailAsync(page, variant, "system-monitor/gpu", "[data-testid=gpu-facts]", new Regions
        {
            { "chart", gpu ? "[data-testid=gpu-device-chart]" : "[data-testid=gpu-unavailable]" },
            { "adapter", gpu ? "[data-testid=gpu-card] .ci-mon-gpu-side" : "[data-testid=gpu-unavailable]" },
        });
        // WSL 2: the note under the GPUs (the samples report the environment wsl2 for this capture; live again for a few samples).
        DocsResourceProbe.GpuEnvironment = "wsl2";
        try
        {
            await page.Locator("[data-testid=pause-live]").ClickAsync();
            await page.Locator("[data-ui-id='monitoring.system.gpu.environment']").WaitForAsync();
            await page.Locator("[data-testid=pause-live]").ClickAsync();
            await SettleAsync(page, 300);
            await DetailAsync(page, variant, "system-monitor/gpu-wsl2", "[data-testid=gpu-facts]", new Regions
            {
                { "environment", "[data-ui-id='monitoring.system.gpu.environment']" },
            });
        }
        finally
        {
            DocsResourceProbe.GpuEnvironment = null;
        }
        await page.Locator("[data-ui-id='monitoring.system.tab.overview']").ClickAsync();
        await DetailAsync(page, variant, "system-monitor/sensors", "[data-testid=monitor-sensors]");
        await page.Locator("[data-ui-id='monitoring.system.tab.processor']").ClickAsync();
        await DetailAsync(page, variant, "system-monitor/process", "[data-testid=process-facts]", new Regions
        {
            { "charts", ".ci-grid-2" },
            { "facts", ".ci-facts" },
            { "cost", "div:has(> [data-testid=collection-cost])" },
        });
        await page.Locator("[data-ui-id='monitoring.system.tab.overview']").ClickAsync();
        await DetailAsync(page, variant, "system-monitor/tab-overview", "[role=tabpanel][aria-labelledby='monitoring.system-overview']");
        await page.Locator("[data-ui-id='monitoring.system.tab.processor']").ClickAsync();
        await DetailAsync(page, variant, "system-monitor/tab-processor", "[role=tabpanel][aria-labelledby='monitoring.system-processor']");
        await page.Locator("[data-ui-id='monitoring.system.tab.memory']").ClickAsync();
        await DetailAsync(page, variant, "system-monitor/tab-memory", "[role=tabpanel][aria-labelledby='monitoring.system-memory']");
        await page.Locator("[data-ui-id='monitoring.system.tab.gpu']").ClickAsync();
        await DetailAsync(page, variant, "system-monitor/tab-gpu", "[role=tabpanel][aria-labelledby='monitoring.system-gpu']");
        await page.Locator("[data-ui-id='monitoring.system.tab.disk']").ClickAsync();
        await DetailAsync(page, variant, "system-monitor/tab-disk", "[role=tabpanel][aria-labelledby='monitoring.system-disk']");
    }

    private async Task CaptureApiAnalyticsAsync(IPage page, DocsVariant variant)
    {
        // The last hour: one point per minute, the seeded rounds show as separate points.
        await GotoAsync(page, "/monitoring/api?range=1h");
        await page.Locator("[data-testid=request-analytics]").WaitForAsync();
        await SettleAsync(page, 600);
        await PageAsync(page, variant, "api-analytics/page", "/monitoring/api?range=1h", new Regions
        {
            { "actions", ".ci-page-header-actions" },
            { "filters", ".ci-card:has([data-testid=analytics-filters])" },
            { "period", "[data-testid=analytics-period]" },
            { "totals", "[data-testid=analytics-totals]" },
        }, until: "[data-testid=analytics-totals]", below: 140, fade: true);
        await DetailAsync(page, variant, "api-analytics/filters", ".ci-card:has([data-testid=analytics-filters])", new Regions
        {
            { "range", MonFilter(1) },
            { "channel", MonFilter(2) },
            { "group-by", MonFilter(3) },
            { "user", MonFilter(4) },
            { "project", MonFilter(5) },
            { "api-key", MonFilter(6) },
            { "auth-method", MonFilter(7) },
            { "client", MonFilter(8) },
            { "endpoint", MonFilter(9) },
            { "buttons", MonFilter(10) },
        });
        await DetailAsync(page, variant, "api-analytics/totals", "[data-testid=analytics-totals]", new Regions
        {
            { "requests", MonChild(1) },
            { "failures", MonChild(2) },
            { "latency", MonChild(3) },
            { "payload", MonChild(4) },
            { "rejected", MonChild(5) },
            { "timeouts", MonChild(6) },
            { "callers", MonChild(7) },
        }, pad: PanelPad);
        await DetailAsync(page, variant, "api-analytics/charts", "[data-testid=request-analytics] > .ci-grid-2", new Regions
        {
            { "trend", MonChild(1) },
            { "latency", MonChild(2) },
            { "status", MonChild(3) },
            { "slowest", MonChild(4) },
        }, pad: PanelPad);
        await DetailAsync(page, variant, "api-analytics/groups", "section:has(> .ci-section-body [data-testid=analytics-groups])");

        // The time range picker with the custom range open.
        await page.Locator("[data-testid=time-range-presets] button[role=radio]").Last.ClickAsync();
        await page.Locator("[data-testid=time-range-custom]").WaitForAsync();
        await SettleAsync(page, 300);
        await DetailAsync(page, variant, "api-analytics/custom-range", "[data-testid=time-range]", new Regions
        {
            { "presets", "[data-testid=time-range-presets]" },
            { "from", ".ci-field:has([data-testid=time-range-from])" },
            { "until", ".ci-field:has([data-testid=time-range-to])" },
            { "apply", ".ci-range-actions" },
            { "hint", ".ci-range-hint" },
        }, pad: CardPad);
    }

    private async Task CaptureMcpAnalyticsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/monitoring/mcp?range=1h");
        await page.Locator("[data-testid=request-analytics]").WaitForAsync();
        await SettleAsync(page, 600);
        await PageAsync(page, variant, "mcp-analytics/page", "/monitoring/mcp?range=1h", new Regions
        {
            { "filters", ".ci-card:has([data-testid=analytics-filters])" },
            { "sessions", "[data-testid=mcp-sessions]" },
            { "totals", "[data-testid=analytics-totals]" },
        }, until: "[data-testid=analytics-totals]", below: 140, fade: true);
        await DetailAsync(page, variant, "mcp-analytics/filters", ".ci-card:has([data-testid=analytics-filters])", new Regions
        {
            { "range", MonFilter(1) },
            { "group-by", MonFilter(2) },
            { "transport", MonFilter(3) },
            { "user", MonFilter(4) },
            { "project", MonFilter(5) },
            { "api-key", MonFilter(6) },
            { "auth-method", MonFilter(7) },
            { "client", MonFilter(8) },
            { "tool", MonFilter(9) },
            { "buttons", MonFilter(10) },
        });
        await DetailAsync(page, variant, "mcp-analytics/sessions", "[data-testid=mcp-sessions]", new Regions
        {
            { "stdio", MonChild(1) },
            { "http", MonChild(2) },
            { "endpoint", MonChild(3) },
            { "endpoint-latency", MonChild(4) },
        }, pad: PanelPad);
        await DetailAsync(page, variant, "mcp-analytics/totals", "[data-testid=analytics-totals]", new Regions
        {
            { "requests", MonChild(1) },
            { "failures", MonChild(2) },
            { "latency", MonChild(3) },
            { "payload", MonChild(4) },
            { "rejected", MonChild(5) },
            { "timeouts", MonChild(6) },
            { "callers", MonChild(7) },
            { "tokens", MonChild(8) },
        }, pad: PanelPad);
        await DetailAsync(page, variant, "mcp-analytics/tools", "section:has(> .ci-section-body [data-testid=analytics-groups])");
        await DetailAsync(page, variant, "mcp-analytics/breakdowns", ".ci-grid-2:has([data-testid=mcp-by-transport])", new Regions
        {
            { "transport", "[data-testid=mcp-by-transport]" },
            { "caller", "[data-testid=mcp-by-caller]" },
            { "client-label", "[data-testid=mcp-by-clientLabel]" },
            { "user", "[data-testid=mcp-by-user]" },
            { "project", "[data-testid=mcp-by-project]" },
        }, pad: PanelPad);
    }

    private async Task CaptureChatAnalyticsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/monitoring/chat");
        await page.Locator("[data-testid=chat-usage]").WaitForAsync();
        await SettleAsync(page, 600);
        await PageAsync(page, variant, "chat-analytics/page", "/monitoring/chat", new Regions
        {
            { "filters", "[data-testid=chat-analytics-filters]" },
            { "period", "[data-testid=chat-analytics-period]" },
            { "totals", "[data-testid=chat-usage-totals]" },
            { "chart", "[data-testid=chat-usage] > .ci-card" },
        }, until: "[data-testid=chat-usage] > .ci-card", below: 40, fade: true);
        await DetailAsync(page, variant, "chat-analytics/totals", "[data-testid=chat-usage-totals]", new Regions
        {
            { "conversations", MonChild(1) },
            { "questions", MonChild(2) },
            { "tokens", MonChild(3) },
            { "speed", MonChild(4) },
            { "answer-time", MonChild(5) },
            { "errors", MonChild(6) },
            { "feedback", MonChild(7) },
            { "tools", MonChild(8) },
            { "users", MonChild(9) },
        }, pad: PanelPad);
        await DetailAsync(page, variant, "chat-analytics/by-model", "[data-testid=chat-usage] > .ci-grid-2", pad: PanelPad);
        await DetailAsync(page, variant, "chat-analytics/by-user", "[data-testid=chat-usage-by-user]");
    }

    private async Task CaptureTokenAnalyticsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/monitoring/tokens");
        await page.Locator("[data-testid=token-analytics-totals]").WaitForAsync();
        await SettleAsync(page, 600);
        await PageAsync(page, variant, "token-analytics/page", "/monitoring/tokens", new Regions
        {
            { "header", ".ci-page-header-actions" },
            { "filters", "[data-testid=token-analytics-filters]" },
            { "period", "[data-testid=token-analytics-period]" },
            { "totals", "[data-testid=token-analytics-totals]" },
            { "chart", "[data-ui-id='monitoring.tokens.summary.per-day']" },
        }, until: "[data-ui-id='monitoring.tokens.summary.per-day']", below: 40, fade: true);
        await DetailAsync(page, variant, "token-analytics/totals", "[data-testid=token-analytics-totals]", new Regions
        {
            { "calls", MonChild(1) },
            { "returned", MonChild(2) },
            { "naive", MonChild(3) },
            { "saved", MonChild(4) },
        }, pad: PanelPad);
        await DetailAsync(page, variant, "token-analytics/by-channel", "[data-testid=token-analytics-channels]");
        await DetailAsync(page, variant, "token-analytics/collection", "[data-testid=token-analytics-overhead]");
        await page.Locator("[data-testid=token-analytics-math] summary").ClickAsync();
        await SettleAsync(page, 300);
        await DetailAsync(page, variant, "token-analytics/math", "[data-testid=token-analytics-math]");
        await page.Locator("[data-testid=token-analytics-stored] summary").ClickAsync();
        await SettleAsync(page, 300);
        await DetailAsync(page, variant, "token-analytics/stored", "[data-testid=token-analytics-stored]");

        // The delete dialog, opened and cancelled.
        var dialog = page.Locator("[data-testid=token-analytics-delete-dialog]");
        await page.Locator("[data-testid=token-analytics-delete]").ClickAsync();
        await dialog.WaitForAsync();
        await page.WaitForTimeoutAsync(400);
        await DetailAsync(page, variant, "token-analytics/delete", "[data-testid=token-analytics-delete-dialog]", new Regions
        {
            { "all", "label:has([data-testid=token-analytics-delete-all])" },
            { "delete", "[data-testid=token-analytics-delete-confirm]" },
        });
        await dialog.Locator(".ci-dialog-foot button").First.ClickAsync();
        await page.WaitForTimeoutAsync(300);
    }

    private async Task CaptureSearchQualityAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/monitoring/search");
        await page.Locator("[data-testid=search-quality-kpis]").WaitForAsync();
        await SettleAsync(page, 600);
        await PageAsync(page, variant, "search-quality/page", "/monitoring/search", new Regions
        {
            { "range", "[data-testid=time-range]" },
            { "kpis", "[data-testid=search-quality-kpis]" },
            { "per-day", "section:has([data-testid=search-days-chart])" },
            { "latency", "[data-testid=latency-by-mode]" },
            { "zero-results", "[data-testid=zero-result-queries]" },
            { "freshness", "[data-testid=freshness]" },
            { "reference", "[data-testid=reference-queries]" },
        });
        await DetailAsync(page, variant, "search-quality/kpis", "[data-testid=search-quality-kpis]", new Regions
        {
            { "searches", MonChild(1) },
            { "zero-results", MonChild(2) },
            { "low-confidence", MonChild(3) },
            { "degraded", MonChild(4) },
        }, pad: PanelPad);
        await DetailAsync(page, variant, "search-quality/reference", "[data-testid=reference-queries]", new Regions
        {
            { "evaluate", "[data-testid=evaluate-references]" },
            { "summary", "[data-testid=evaluation-summary]" },
            { "form", "[data-testid=reference-form]" },
            { "table", "[data-testid=reference-table]" },
        });
    }
}
