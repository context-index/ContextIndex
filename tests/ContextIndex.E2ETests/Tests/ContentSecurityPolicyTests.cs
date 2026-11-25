using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Collects every <c>securitypolicyviolation</c> event of the pages (Chromium reports blocked inline styles, style elements and scripts
/// there and on the console) and fails on any. The policy is strict for style elements (<c>style-src-elem 'self' 'nonce-…'</c>) and
/// scripts, so this proves that nothing the pages need is blocked.
/// </summary>
internal static class CspViolations
{
    public const string BindingName = "__ciCspViolation";

    /// <summary>Runs before any page script in every document: forwards each violation (capturing, so shadow DOM ones too).</summary>
    public const string InitScript = """
        document.addEventListener('securitypolicyviolation', e => {
            window.__ciCspViolation(JSON.stringify({
                directive: e.effectiveDirective, blocked: e.blockedURI, sample: e.sample, source: e.sourceFile, line: e.lineNumber,
                page: location.pathname + location.search,
            }));
        }, true);
        """;

    public static async Task<List<string>> AttachAsync(IBrowserContext context)
    {
        var violations = new List<string>();
        await context.ExposeBindingAsync(BindingName, (BindingSource _, string violation) =>
        {
            lock (violations) violations.Add(violation);
        });
        await context.AddInitScriptAsync(InitScript);
        return violations;
    }

    /// <summary>
    /// Fails on any violation. The only exception is a capability probe of the API reference: Scalar bundles Zod, which tries
    /// <c>Function('')</c> once to decide whether it may compile validators, catches the refusal and validates without them. The policy
    /// rightly blocks it (no <c>'unsafe-eval'</c>); nothing on the page depends on it.
    /// </summary>
    public static void AssertNone(List<string> violations)
    {
        lock (violations)
        {
            var unexpected = violations.Where(v => !IsScalarEvalProbe(v)).ToList();
            Assert.True(unexpected.Count == 0, "Content-Security-Policy violations:" + Environment.NewLine + string.Join(Environment.NewLine, unexpected));
        }
    }

    private static bool IsScalarEvalProbe(string violation)
    {
        using var json = JsonDocument.Parse(violation);
        var root = json.RootElement;
        return root.GetProperty("directive").GetString() == "script-src" && root.GetProperty("blocked").GetString() == "eval"
               && root.GetProperty("source").GetString() is { } source && new Uri(source).AbsolutePath == "/api/docs/scalar.js";
    }
}

public sealed partial class ContentSecurityPolicyTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    private List<string> violations = [];

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        violations = await CspViolations.AttachAsync(Context);
    }

    public static TheoryData<string, string> Pages => new()
    {
        { "/", "Overview" },
        { "/chat", "AI chat" },
        { "/graph", "Architecture & graph explorer" },
        { "/graph/architecture", "Architecture map" },
        { "/graph/files?project=shop", "File graph" },
        { "/graph/knowledge?focus=table%3Asales.orders", "Knowledge graph" },
        { "/search?q=orders", "Search" },
        { "/projects/shop", "Shop system" },
        { "/projects/shop/statistics", "Shop system: statistics & quality" },
        { "/indexing", "Indexing" },
        { "/admin/ai-models", "Local AI models" },
        { "/admin/models", "Embedding models" },
        { "/admin/database", "Database" },
        { "/admin/database-connections", "Database connections" },
        { "/admin/settings", "Settings" },
        { "/admin/updates", "Updates" },
        { "/monitoring/system", "System monitor" },
        { "/monitoring/api", "API analytics" },
        { "/operations", "Operations dashboard" },
        { "/developers", "Connect your coding agents" },
        { "/release-notes", "Release notes" },
        { "/license", "License" },
    };

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task Page_runs_without_content_security_policy_violations(string path, string heading)
    {
        var response = await Page.GotoAsync(path);
        await WaitForInteractiveAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 }).First).ToHaveTextAsync(heading);
        await WaitForLoadedAsync();
        // Let charts, the graph renderer and late components render.
        await Page.WaitForTimeoutAsync(1500);
        var csp = response!.Headers["content-security-policy"];
        Assert.Contains("style-src-elem 'self' 'nonce-", csp, StringComparison.Ordinal);
        Assert.DoesNotMatch(StyleElementUnsafeInline(), csp);
        CspViolations.AssertNone(violations);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_graph_explorer_renders_its_canvas_without_violations()
    {
        await GotoAsync("/graph/architecture");
        await Expect(Page.Locator("canvas").First).ToBeVisibleAsync(new() { Timeout = 30_000 });
        // Cytoscape's container rule comes from the application's style sheet, not from an injected <style> element.
        Assert.Equal("relative", await Page.Locator(".__________cytoscape_container").First.EvaluateAsync<string>("e => getComputedStyle(e).position"));
        await Page.WaitForTimeoutAsync(1000);
        CspViolations.AssertNone(violations);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_api_reference_renders_with_its_styles_and_without_violations()
    {
        var document = Page.WaitForResponseAsync(r => r.Url.Contains("/openapi/v1.json", StringComparison.Ordinal));
        await Page.GotoAsync("/api/docs/#tag/knowledge/GET/api/v1/projects");
        Assert.Equal(200, (await document).Status);
        var app = Page.Locator(".scalar-app").First;
        await Expect(app).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await Expect(Page.Locator("section[id$='tag/knowledge/GET/api/v1/projects'] h3").First)
            .ToHaveTextAsync("Accessible projects with statistics.", new() { Timeout = 30_000 });
        // Scalar's style sheets are applied (inserted with the page's nonce): its app shell is laid out, not unstyled.
        var styles = await Page.EvaluateAsync<JsonElement>("""
            () => ({
                elements: document.querySelectorAll('style').length,
                withoutNonce: [...document.querySelectorAll('style')].filter(s => !s.nonce || s.nonce === 'undefined').length,
                rules: [...document.styleSheets].reduce((n, s) => { try { return n + s.cssRules.length; } catch { return n; } }, 0),
                withoutSheet: [...document.querySelectorAll('style')].filter(s => !s.sheet).length,
            })
            """);
        Assert.True(styles.GetProperty("rules").GetInt32() > 100 && styles.GetProperty("withoutSheet").GetInt32() == 0, styles.ToString());
        Assert.True(styles.GetProperty("withoutNonce").GetInt32() == 0, styles.ToString());
        await Page.WaitForTimeoutAsync(1000);
        CspViolations.AssertNone(violations);
        Assert.Empty(UnexpectedConsoleErrors());
    }

    /// <summary>The sandboxed HTML report allows only its own style sheet, by hash: the browser applies it and reports nothing.</summary>
    [Fact]
    public async Task The_sandboxed_html_report_is_styled_by_its_hashed_style_sheet()
    {
        // The sandbox blocks every script in the report, also those Playwright injects (the violation listener, trace snapshots);
        // Chromium reports each on the console. A refused style sheet would be reported there too ("Refused to apply ...").
        AllowConsoleError("summary[.]html: Blocked script execution in .* because the document's frame is sandboxed");
        var response = await Page.GotoAsync("/api/v1/reports/summary.html");
        Assert.Equal(200, response!.Status);
        Assert.Contains("'sha256-", response.Headers["content-security-policy"], StringComparison.Ordinal);
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "ContextIndex knowledge report" })).ToBeVisibleAsync();
        Assert.Equal("1100px", await Page.Locator("body").EvaluateAsync<string>("b => getComputedStyle(b).maxWidth"));
        Assert.Equal("grid", await Page.Locator(".grid").First.EvaluateAsync<string>("e => getComputedStyle(e).display"));
        await Page.WaitForTimeoutAsync(500);
        var errors = UnexpectedConsoleErrors();
        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    [Fact]
    public async Task Error_and_sign_in_pages_run_without_violations()
    {
        await Page.GotoAsync("/error");
        await Expect(Page.GetByText("An unexpected error occurred")).ToBeVisibleAsync();
        await SwitchUserAsync(null, null);
        violations = await CspViolations.AttachAsync(Context);
        await Page.GotoAsync("/account/login");
        await Expect(Page.GetByLabel("User name")).ToBeVisibleAsync();
        await Page.WaitForTimeoutAsync(500);
        CspViolations.AssertNone(violations);
        Assert.Empty(UnexpectedConsoleErrors());
    }

    /// <summary>
    /// Blazor's default reconnection dialog inserts its own <c>&lt;style&gt;</c> element (in a shadow root) when the circuit's
    /// WebSocket drops. It cannot carry the nonce; the policy allows it by hash. The test drops the connection, checks that the dialog
    /// is styled and reports the hash the policy needs when the framework's style sheet changes.
    /// </summary>
    [Fact]
    public async Task The_reconnection_dialog_is_styled_when_the_connection_drops()
    {
        IWebSocketRoute? circuit = null;
        await Page.RouteWebSocketAsync(new Regex("/_blazor"), ws =>
        {
            circuit = ws;
            ws.ConnectToServer();
        });
        await GotoAsync("/");
        await EventuallyAsync(() => Task.FromResult(circuit is not null), found => found, "the circuit's WebSocket");
        await circuit!.CloseAsync(new() { Code = 1011, Reason = "test: connection lost" });

        var host = Page.Locator("#components-reconnect-modal");
        await Expect(host).ToBeAttachedAsync(new() { Timeout = 20_000 });
        var style = await host.EvaluateAsync<JsonElement>("""
            async h => {
                const sheet = h.shadowRoot && h.shadowRoot.querySelector('style');
                const text = sheet ? sheet.textContent : '';
                const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(text));
                const overlay = h.shadowRoot && h.shadowRoot.querySelector('.components-reconnect-overlay');
                return {
                    hash: btoa(String.fromCharCode(...new Uint8Array(digest))),
                    rules: sheet && sheet.sheet ? sheet.sheet.cssRules.length : -1,
                    position: overlay ? getComputedStyle(overlay).position : null,
                };
            }
            """);
        var hash = $"'sha256-{style.GetProperty("hash").GetString()}'";
        Assert.True(hash == ContextIndex.Web.Security.ContentSecurityPolicy.BlazorReconnectStyleHash,
            $"Blazor's reconnection style sheet changed: set ContentSecurityPolicy.BlazorReconnectStyleHash to {hash}.");
        Assert.True(style.GetProperty("rules").GetInt32() > 0, "the reconnection style sheet was not applied");
        Assert.Equal("fixed", style.GetProperty("position").GetString());
        // The circuit reconnects (the server kept it) and the dialog goes away again.
        await WaitForInteractiveAsync();
        CspViolations.AssertNone(violations);
        // The dropped connection itself is reported by Blazor on the console.
        AllowConsoleError("WebSocket|connection|reconnect|Connection disconnected");
        AllowFailedRequest("_blazor");
    }

    [GeneratedRegex(@"style-src-elem[^;]*'unsafe-inline'")]
    private static partial Regex StyleElementUnsafeInline();
}

/// <summary>The first-run setup page (statically rendered, its inline restart script and the pgvector guide) without violations.</summary>
public sealed class SetupContentSecurityPolicyTests(PgvectorGuideSetupFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<PgvectorGuideSetupFixture>(fixture, playwright), IClassFixture<PgvectorGuideSetupFixture>
{
    protected override (string User, string Password)? DefaultUser => null;

    [Fact]
    public async Task The_setup_page_and_its_pgvector_guide_run_without_violations()
    {
        var violations = await CspViolations.AttachAsync(Context);
        await Page.GotoAsync("/account/setup?database=postgresql");
        await Page.GetByLabel("Host name or IP address").FillAsync("127.0.0.1");
        await Page.GetByLabel("Provisioning user").FillAsync("postgres");
        await Page.GetByLabel("Password", new() { Exact = true }).FillAsync("E2e-Csp-Secret-31!");
        await Page.Locator("#pgSetupToken").FillAsync(Server.IssueSetupToken());
        await Page.GetByRole(AriaRole.Button, new() { Name = "Test connection" }).ClickAsync();
        var guide = Page.GetByTestId("pgvector-guide");
        await Expect(guide).ToBeVisibleAsync();
        await guide.Locator("summary").First.ClickAsync();
        await Expect(Page.GetByTestId("pgvector-windows-commands")).ToBeVisibleAsync();
        await Page.WaitForTimeoutAsync(500);
        CspViolations.AssertNone(violations);
        await AssertHealthyAsync();
    }
}

/// <summary>Administration → Database connections with the pgvector guide open, without violations.</summary>
public sealed class PgvectorGuideContentSecurityPolicyTests(PgvectorGuideServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<PgvectorGuideServerFixture>(fixture, playwright), IClassFixture<PgvectorGuideServerFixture>
{
    [Fact]
    public async Task The_database_connections_page_with_the_pgvector_guide_runs_without_violations()
    {
        var violations = await CspViolations.AttachAsync(Context);
        await GotoAsync("/admin/database-connections");
        await Page.Locator("#pg-host").FillAsync("127.0.0.1");
        await Page.Locator("#pg-username").FillAsync("postgres");
        await Page.Locator("#pg-password").FillAsync("E2e-Csp-Secret-37!");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Test connection", Exact = true }).ClickAsync();
        var guide = Page.GetByTestId("pgvector-guide");
        await Expect(guide).ToBeVisibleAsync();
        await guide.Locator("summary").First.ClickAsync();
        await guide.GetByRole(AriaRole.Tab).Filter(new() { HasText = "Ask an AI assistant" }).ClickAsync();
        await Expect(Page.GetByTestId("pgvector-ai-prompt")).ToBeVisibleAsync();
        await Page.WaitForTimeoutAsync(500);
        CspViolations.AssertNone(violations);
        await AssertHealthyAsync();
    }
}
