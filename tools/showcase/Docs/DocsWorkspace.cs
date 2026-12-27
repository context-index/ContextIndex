// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// <c>--docs-steps workspace</c>: the screenshots of the user guide's Workspace part (the interface, Overview, Projects, Search, Knowledge
/// Explorer, Impact Analysis, the graph explorer, the AI chat, Release notes, Support). Runs on the working installation of the
/// <c>models</c> step (<c>--reuse-data</c>: the indexed example projects and the downloaded chat models), so it needs that data directory.
/// Before capturing it points the source folders at this work folder's clones (the data may come from another work folder), turns the
/// energy-saving schedules off (they would unload models in the middle of a capture), replaces the conversations with three real ones and
/// produces real API and MCP usage. <c>--only chat/,projects/</c> captures (and composes) only those groups.
/// </summary>
public sealed partial class DocsScenario
{
    /// <summary>The screenshot groups of this step (name prefixes), in capture order.</summary>
    public static readonly string[] WorkspaceGroups =
        ["interface/", "overview/", "projects/", "search/", "explorer/", "impact/", "graph/", "chat/", "release-notes/", "support/"];

    /// <summary>The three questions of the chat screenshots: the Gin question (project search), a general one, and one about the user's projects (the access request).</summary>
    internal sealed record ChatQuestions(string Gin, string General, string Consent);

    /// <summary>
    /// The questions in the language of the screenshot, so that the model answers in that language (the answer follows the language of the
    /// question). The consent question uses the wording that ProjectQuestionRouter.AsksAboutOwnProjects recognizes in every language
    /// (a possessive plural or "which projects do I have"), or the access request would not appear. The model decides how well it answers
    /// in a language: look at the answers of el and tr before publishing them.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, ChatQuestions> LocalizedChatQuestions = new Dictionary<string, ChatQuestions>
    {
        ["en"] = new("How does Gin match a request path to a route with path parameters such as /user/:name? Cite the files.", "Explain async and await in C# in three sentences.", "Which projects do I have?"),
        ["de"] = new("Wie ordnet Gin einen Anfragepfad einer Route mit Pfadparametern wie /user/:name zu? Nenne die Dateien.", "Erkläre async und await in C# in drei Sätzen.", "Welche Projekte habe ich?"),
        ["fr"] = new("Comment Gin associe-t-il le chemin d'une requête à une route avec des paramètres de chemin, comme /user/:name ? Cite les fichiers.", "Explique async et await en C# en trois phrases.", "Quels projets ai-je ?"),
        ["es"] = new("¿Cómo asocia Gin la ruta de una petición con una ruta que tiene parámetros de ruta, como /user/:name? Cita los archivos.", "Explica async y await en C# en tres frases.", "¿Cuáles son mis proyectos?"),
        ["it"] = new("Come fa Gin ad associare il percorso di una richiesta a una route con parametri di percorso, come /user/:name? Cita i file.", "Spiega async e await in C# in tre frasi.", "Quali sono i miei progetti?"),
        ["pt"] = new("Como é que o Gin associa o caminho de um pedido a uma rota com parâmetros de caminho, como /user/:name? Indique os ficheiros.", "Explique async e await em C# em três frases.", "Quais são os meus projetos?"),
        ["tr"] = new("Gin, bir istek yolunu /user/:name gibi yol parametreleri içeren bir rotayla nasıl eşleştirir? Dosyaları belirt.", "C#'ta async ve await'i üç cümleyle açıkla.", "Projelerim neler?"),
        ["el"] = new("Πώς το Gin αντιστοιχίζει τη διαδρομή ενός αιτήματος σε ένα route με παραμέτρους διαδρομής, όπως /user/:name; Ανάφερε τα αρχεία.", "Εξήγησε το async και το await στη C# με τρεις προτάσεις.", "Ποια είναι τα έργα μου;"),
        // No leading slash in Arabic: in right-to-left text it is drawn at the far end of the path.
        ["ar"] = new("كيف يطابق Gin مسار الطلب مع مسار يحتوي على معاملات مثل user/:name؟ اذكر الملفات.","اشرح async وawait في C# في ثلاث جمل.", "ما هي مشاريعي؟"),
    };

    private static ChatQuestions QuestionsFor(string language) => LocalizedChatQuestions.GetValueOrDefault(language) ?? LocalizedChatQuestions["en"];

    private const int CaptureGenerationSeconds = 900;

    private bool Wants(string group) =>
        options.Only is null || options.Only.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(o => o.TrimStart('='))
            .Any(o => group.StartsWith(o, StringComparison.Ordinal) || o.StartsWith(group, StringComparison.Ordinal));

    private async Task WorkspaceAsync(IBrowser browser)
    {
        var chatModels = options.ChatModels ?? DefaultChatModels;
        if (!Directory.Exists(Path.Combine(options.WorkDirectory, "data")))
            throw new InvalidOperationException("The workspace step needs the working installation of the models step (run --docs-steps models first, then --reuse-data).");
        log("Workspace (user guide): the working installation");
        // The whole step loads and uses the chat models: one generator process at a time (GpuLease).
        await using var gpu = new GpuLease(options.CacheDirectory, log, "workspace");
        await gpu.AcquireAsync();
        // The reranker of search/reranked: an example one, in use only during its own capture (DocsSearchReranker), offered by this host only.
        var configureEvery = DemoHost.ConfigureEvery;
        DemoHost.ConfigureEvery = services =>
        {
            configureEvery?.Invoke(services);
            DocsSearchReranker.Register(services);
        };
        DemoHost started;
        try
        {
            started = await StartAsync("data", new Dictionary<string, string>
            {
                ["ContextIndex:Chat:ModelsDirectory"] = Path.Combine(options.CacheDirectory, "chat-models"),
                // The Support page as shipped (the project's own links); the README images hide it.
                ["ContextIndex:Support:Enabled"] = "true",
            }, reuse: true);
        }
        finally { DemoHost.ConfigureEvery = configureEvery; }
        await using var host = started;
        var user = await host.EnsureAdministratorAsync(AdminUserName, AdminDisplayName, null);
        var scope = DemoHost.AdminScope with { UserId = user.Id, DisplayName = AdminDisplayName };

        await RepointFoldersAsync(host);
        var conversations = Wants("chat/") || Wants("overview/")
            ? await PrepareChatAsync(host, scope, chatModels)
            : null;
        await GenerateUsageAsync(host, scope);
        await AcknowledgeAlertsAsync(host, scope);
        var state = await SignInAsync(browser, host);

        async Task Group(string name, Func<Task> capture)
        {
            if (!Wants(name)) return;
            log($"  {name}");
            try { await capture(); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                log($"    {name} FAILED: {ex.GetType().Name}: {ex.Message}");
            }
        }

        await Group("interface/", () => InterfaceShotsAsync(browser, host, state));
        await Group("overview/", () => EachVariantAsync(browser, host, state, OverviewShotsAsync));
        await Group("projects/", () => EachVariantAsync(browser, host, state, ProjectShotsAsync));
        if (Wants("search/attachment") || Wants("search/attachment-link")) await FindAttachmentAsync(host, scope);
        if (Wants("search/document-load-more")) await FindLongDocumentAsync(host, scope);
        await Group("search/", () => EachVariantAsync(browser, host, state, SearchShotsAsync));
        await Group("search/reranked", () => SearchRerankedShotsAsync(browser, host, state));
        await Group("explorer/", () => EachVariantAsync(browser, host, state, ExplorerShotsAsync));
        await Group("impact/", () => EachVariantAsync(browser, host, state, ImpactShotsAsync));
        await Group("graph/", () => EachVariantAsync(browser, host, state, GraphShotsAsync));
        if (conversations is not null)
            await Group("chat/", () => ChatShotsAsync(browser, host, scope, state, chatModels, conversations));
        await Group("release-notes/", () => EachVariantAsync(browser, host, state, ReleaseNotesShotsAsync));
        await Group("support/", () => EachVariantAsync(browser, host, state, SupportShotsAsync));
    }

    // ------------------------------------------------------------------ preparation

    /// <summary>Points every source folder at the clone of this work folder (the data directory may come from another work folder).</summary>
    private async Task RepointFoldersAsync(DemoHost host)
    {
        await host.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IProjectsDb>();
            foreach (var folder in await db.SourceFolders.ToListAsync())
            {
                var path = folder.Path.Replace('/', '\\');
                var at = path.IndexOf("\\repos\\", StringComparison.OrdinalIgnoreCase);
                if (at < 0) continue;
                var target = Path.Combine(reposRoot, path[(at + "\\repos\\".Length)..]);
                if (string.Equals(folder.Path, target, StringComparison.OrdinalIgnoreCase)) continue;
                folder.Path = target;
            }
            await db.SaveChangesAsync();
        });
    }

    private sealed record WorkspaceConversations(Guid Gin, Guid General, Guid Consent);

    /// <summary>
    /// Chat settings for stable captures (no energy-saving schedule, longer answers so a waiting question can be captured), both models
    /// loaded, and three real conversations instead of the earlier ones: the Gin question with project search, a general question and
    /// a question about the user's projects in a general chat (the access request).
    /// </summary>
    private async Task<WorkspaceConversations> PrepareChatAsync(DemoHost host, AccessScope scope, IReadOnlyList<string> models)
    {
        var admin = host.Services.GetRequiredService<ChatAdministrationService>();
        var settings = (await admin.GetOverviewAsync(scope, CancellationToken.None)).Settings;
        settings = settings with
        {
            Enabled = true,
            DefaultModel = "local:" + models[0],
            ActiveModels = models.Select(m => "local:" + m).ToList(),
            MaxOutputTokens = 2048,
            GenerationTimeoutSeconds = CaptureGenerationSeconds,
            Runtime = settings.Runtime with { Schedules = [] },
        };
        await admin.SaveSettingsAsync(scope, new SaveChatSettingsRequest { Settings = settings }, CancellationToken.None);
        foreach (var model in models) await admin.LoadAsync(scope, "local:" + model, CancellationToken.None);
        await DeleteConversationsAsync(host, scope, new HashSet<Guid>());

        return await CreateConversationsAsync(host, scope);
    }

    /// <summary>Replaces every conversation with the three empty ones (also used for each language of the chat captures: they are asked in that language).</summary>
    private static Task<WorkspaceConversations> CreateConversationsAsync(DemoHost host, AccessScope scope) => host.WithScopeAsync(async sp =>
    {
        var chat = sp.GetRequiredService<ChatService>();
        await chat.DeleteAllAsync(scope, CancellationToken.None);
        var gin = await chat.CreateAsync(scope, new CreateConversationRequest
        {
            ScopeMode = ChatScopeModes.Project, ProjectIds = ["gin"], ProjectSearch = true,
        }, CancellationToken.None);
        var general = await chat.CreateAsync(scope, new CreateConversationRequest { ProjectSearch = false }, CancellationToken.None);
        var consent = await chat.CreateAsync(scope, new CreateConversationRequest { ProjectSearch = false }, CancellationToken.None);
        return new WorkspaceConversations(gin.Conversation.Id, general.Conversation.Id, consent.Conversation.Id);
    });

    /// <summary>Real usage of the example projects: REST searches and MCP tool calls with an API key (usage tab, search latency).</summary>
    private async Task GenerateUsageAsync(DemoHost host, AccessScope scope)
    {
        log("  usage: REST searches and MCP tool calls");
        var key = await host.WithScopeAsync(sp => sp.GetRequiredService<ApiKeyService>().CreateAsync(scope, "Coding agent (MCP)", null, 90, null, CancellationToken.None));
        using var http = new HttpClient { BaseAddress = host.BaseUri };
        http.DefaultRequestHeaders.Add("X-Api-Key", key.Secret);
        string[] queries =
        [
            "route matching with path parameters", "middleware chain abort", "token request validation authorization code", "MudDataGrid sorting",
            "dependency injection Depends", "owner repository find by last name", "basket checkout integration event", "request body validation",
        ];
        foreach (var (query, i) in queries.Select((q, i) => (q, i)))
        {
            var mode = (i % 3) switch { 0 => "keyword", 1 => "semantic", _ => "hybrid" };
            using var response = await http.GetAsync($"/api/v1/search?q={Uri.EscapeDataString(query)}&mode={mode}");
            if (!response.IsSuccessStatusCode) log($"    search '{query}': HTTP {(int)response.StatusCode}");
        }
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(host.BaseUri, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["X-Api-Key"] = key.Secret }, Name = "coding-agent",
        });
        await using var mcp = await McpClient.CreateAsync(transport);
        var calls = new (string Tool, Dictionary<string, object?> Arguments)[]
        {
            ("get_project_information", new()),
            ("search_knowledge", new() { ["query"] = "How does the router match path parameters?", ["projectIds"] = new[] { "gin" } }),
            ("search_knowledge", new() { ["query"] = "Owner validation", ["projectIds"] = new[] { "spring-petclinic" } }),
            ("search_knowledge", new() { ["query"] = "ordering API endpoints", ["projectIds"] = new[] { "eshop" } }),
            ("find_entities", new() { ["name"] = "Engine" }),
            ("find_entities", new() { ["name"] = "Owner" }),
            ("get_table_details", new() { ["table"] = "owners", ["projectIds"] = new[] { "spring-petclinic" } }),
            ("analyze_impact", new() { ["entity"] = "table:owners", ["projectIds"] = new[] { "spring-petclinic" } }),
            ("get_architecture_map", new() { ["projectIds"] = new[] { "eshop" } }),
            ("search_knowledge", new() { ["query"] = "background tasks", ["projectIds"] = new[] { "fastapi" } }),
        };
        foreach (var (tool, arguments) in calls)
        {
            try { await mcp.CallToolAsync(tool, arguments); }
            catch (Exception ex) { log($"    MCP {tool}: {ex.Message}"); }
        }
    }

    // ------------------------------------------------------------------ helpers

    private async Task EachVariantAsync(IBrowser browser, DemoHost host, string state, Func<IPage, DocsVariant, Task> action)
    {
        var contexts = new List<IBrowserContext>();
        try
        {
            var pages = new Dictionary<DocsVariant, IPage>();
            foreach (var variant in DocsVariant.All)
            {
                var context = await NewContextAsync(browser, host, variant, state);
                contexts.Add(context);
                pages[variant] = await context.NewPageAsync();
            }
            await ForAllAsync(pages, async (page, variant) =>
            {
                try { await action(page, variant); }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    log($"    [{variant}] {ex.GetType().Name}: {ex.Message.Split('\n')[0]}");
                }
            });
        }
        finally
        {
            foreach (var context in contexts) await context.DisposeAsync();
        }
    }

    /// <summary>The regions that exist on the page (inside <paramref name="within"/> when given): optional parts are only numbered when shown.</summary>
    private static async Task<Regions> PresentAsync(IPage page, Regions regions, string? within = null)
    {
        var present = new Regions();
        foreach (var (name, selector) in regions)
        {
            var locator = within is null ? page.Locator(selector) : page.Locator(within).First.Locator(selector);
            if (await locator.CountAsync() > 0 && await locator.First.IsVisibleAsync()) present.Add(name, selector);
        }
        return present;
    }

    /// <summary>
    /// A window tall enough that <paramref name="selector"/> is not clipped by a scroll box whose height follows the window (a dialog's
    /// body, the chat thread): longer translations (German, French, Italian) make such a box overflow where English fits. Grows the
    /// window by the overflow of the element's scrolling ancestors until none overflows (at most 2000 px); a window that needs nothing
    /// stays as it is. Returns the original size, for <see cref="RestoreWindowAsync"/>.
    /// </summary>
    private async Task<PageViewportSizeResult?> FitScrollBoxesAsync(IPage page, string selector, string name)
    {
        var original = page.ViewportSize;
        if (original is null) return null;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var overflow = await page.Locator(selector).First.EvaluateAsync<double>("""
                e => {
                    let most = 0;
                    for (let a = e.parentElement; a; a = a.parentElement) {
                        if (getComputedStyle(a).overflowY === 'visible') continue;
                        most = Math.max(most, a.scrollHeight - a.clientHeight);
                    }
                    return most;
                }
                """);
            var current = page.ViewportSize!;
            if (overflow <= 1 || current.Height >= 2000) break;
            var height = Math.Min(2000, current.Height + (int)Math.Ceiling(overflow) + 16);
            log($"    {name}: window {current.Height} -> {height} px high (a scroll box overflowed by {overflow:0} px)");
            await page.SetViewportSizeAsync(current.Width, height);
            await page.WaitForTimeoutAsync(400);
        }
        return original;
    }

    private static async Task RestoreWindowAsync(IPage page, PageViewportSizeResult? original)
    {
        if (original is not null && (page.ViewportSize?.Height != original.Height || page.ViewportSize?.Width != original.Width))
            await page.SetViewportSizeAsync(original.Width, original.Height);
    }

    /// <summary>
    /// A step that may not be available on every page state: logged and skipped instead of ending the group (logged as FAILED when the
    /// screenshot is <paramref name="required"/>: its state is produced by the generator, so it must appear).
    /// </summary>
    private async Task TryShotAsync(string name, DocsVariant variant, Func<Task> shot, bool required = false)
    {
        try { await shot(); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            log($"    {name} [{variant}] {(required ? "FAILED" : "skipped")}: {ex.GetType().Name}: {ex.Message.Split('\n')[0]}");
        }
    }

    private static Task ShowIndicatorAsync(IPage page) =>
        PageStyles.AddAsync(page, "[data-testid=resource-indicator] { visibility: visible !important; }");

    /// <summary>A fixed element covering the window: a detail view of exactly what a phone shows.</summary>
    private static async Task AddViewportFrameAsync(IPage page)
    {
        await page.EvaluateAsync("""
            () => {
                document.getElementById('ci-docs-viewport')?.remove();
                const frame = document.createElement('div');
                frame.id = 'ci-docs-viewport';
                frame.style.cssText = 'position:fixed;inset:0;pointer-events:none;z-index:2147483647;';
                document.body.appendChild(frame);
            }
            """);
    }

    private static async Task WaitGoneAsync(IPage page, string selector, int timeout = 30_000)
    {
        try { await page.Locator(selector).First.WaitForAsync(new() { State = WaitForSelectorState.Hidden, Timeout = timeout }); }
        catch (TimeoutException) { }
    }

    // ------------------------------------------------------------------ the interface

    private async Task InterfaceShotsAsync(IBrowser browser, DemoHost host, string state)
    {
        await EachVariantAsync(browser, host, state, async (page, variant) =>
        {
            await GotoAsync(page, "/");
            await page.Locator("[data-testid=kpis]").WaitForAsync();
            await SettleAsync(page, 900);
            await TryShotAsync("interface/shell", variant, () => shots.PageAsync(page, variant, "interface/shell", "/", new Regions
            {
                { "sidebar", "#ci-sidebar:has([data-ui-id='layout.sidebar'])" },
                { "topbar", ".ci-topbar" },
                { "content", "#ci-main" },
            }, until: "[data-testid=kpis]", below: 60, fade: true));

            await ShowIndicatorAsync(page);
            await TryShotAsync("interface/topbar", variant, async () => await shots.DetailAsync(page, variant, "interface/topbar", ".ci-topbar", await PresentAsync(page, new Regions
            {
                { "collapse", ".ci-topbar-collapse" },
                { "crumbs", "[data-testid=breadcrumbs]" },
                { "search", "[data-testid=global-search]" },
                { "indicator", "[data-testid=resource-indicator]" },
                { "bell", ".ci-bell" },
                { "language", "[data-testid=language-picker]" },
                { "theme", "[data-testid=theme-toggle]" },
                { "user", "[data-testid=user-menu]" },
            }, ".ci-topbar"), pad: 12));
            await SettleAsync(page, 100);

            await TryShotAsync("interface/sidenav", variant, async () =>
            {
                // The sidebar scrolls inside the window: a tall window shows all of it.
                await page.SetViewportSizeAsync(DocsShots.ViewportWidth, 2300);
                await page.WaitForTimeoutAsync(600);
                // Only the first section is open at first: the picture shows the entries of every section.
                var closed = page.Locator("[data-ui-id='layout.sidebar'] details:not([open]) > [data-ui-id='layout.sidebar.section-toggle']");
                while (await closed.CountAsync() > 0) await closed.First.ClickAsync();
                await page.Mouse.MoveAsync(DocsShots.ViewportWidth - 1, 1);
                await shots.DetailAsync(page, variant, "interface/sidenav", ".ci-shell-sidebar-inner", new Regions
            {
                { "brand", "[data-testid=brand-home]" },
                { "switcher", ".ci-sidenav-switcher" },
                { "workspace", ".ci-sidenav-nav > .ci-sidenav-section:nth-child(1)" },
                { "monitoring", ".ci-sidenav-nav > .ci-sidenav-section:nth-child(2)" },
                { "ai", ".ci-sidenav-nav > .ci-sidenav-section:nth-child(3)" },
                { "developers", ".ci-sidenav-nav > .ci-sidenav-section:nth-child(4)" },
                { "administration", ".ci-sidenav-nav > .ci-sidenav-section:nth-child(5)" },
                { "instance", "[data-testid=instance-card]" },
                { "madein", "[data-testid=made-in-switzerland]" },
            });
                // The other pictures show the sidebar as a new browser does.
                await page.EvaluateAsync("() => Object.keys(localStorage).filter(k => k.startsWith('ci-nav-')).forEach(k => localStorage.removeItem(k))");
                await page.SetViewportSizeAsync(DocsShots.ViewportWidth, DocsShots.ViewportHeight);
                await GotoAsync(page, "/");
                await page.Locator("[data-testid=kpis]").WaitForAsync();
                await ShowIndicatorAsync(page);
                await page.WaitForTimeoutAsync(400);
            });

            await TryShotAsync("interface/switcher", variant, async () =>
            {
                await page.Locator("[data-testid=project-switcher]").ClickAsync();
                await page.Locator(".ci-switcher-menu .ci-menu-list").WaitForAsync();
                await page.WaitForTimeoutAsync(300);
                await shots.DetailAsync(page, variant, "interface/switcher", ".ci-switcher-menu .ci-menu-list");
                await page.Keyboard.PressAsync("Escape");
                await page.WaitForTimeoutAsync(200);
            });

            await TryShotAsync("interface/language", variant, async () =>
            {
                await page.Locator("[data-testid=language-picker-trigger]").ClickAsync();
                await page.Locator(".ci-langpick-list").WaitForAsync();
                await page.WaitForTimeoutAsync(300);
                await shots.DetailAsync(page, variant, "interface/language", ".ci-langpick-list");
                await page.Locator("[data-testid=language-picker-trigger]").ClickAsync();
                await page.WaitForTimeoutAsync(200);
            });

            await TryShotAsync("interface/user-menu", variant, async () =>
            {
                await page.Locator("[data-testid=user-menu]").ClickAsync();
                var list = page.Locator(".ci-menu:has([data-testid=user-menu]) .ci-menu-list");
                await list.WaitForAsync();
                await page.WaitForTimeoutAsync(300);
                await shots.DetailAsync(page, variant, "interface/user-menu", ".ci-menu-list:has([data-ui-id='user-menu.performance-report'])",
                    new Regions { { "github", "[data-ui-id='user-menu.github']" } });
                await shots.DetailAsync(page, variant, "interface/build-state", "[data-ui-id='user-menu.build-state']");
                await page.Keyboard.PressAsync("Escape");
                await page.WaitForTimeoutAsync(200);
            });

            // The two activity lists of the top bar; whatever runs or ran during this capture is listed.
            await TryShotAsync("interface/model-downloads-menu", variant, async () =>
            {
                // Wide enough for the icon to be there also while nothing is listed (ActivityMenu.razor.css).
                var window = page.ViewportSize!;
                await page.SetViewportSizeAsync(1440, window.Height);
                await page.Locator("[data-testid=topbar-downloads]").ClickAsync();
                var list = page.Locator(".ci-menu-list:has([data-ui-id='layout.top-bar.downloads.panel'])");
                await list.WaitForAsync();
                await page.WaitForTimeoutAsync(300);
                await shots.DetailAsync(page, variant, "interface/model-downloads-menu", ".ci-menu-list:has([data-ui-id='layout.top-bar.downloads.panel'])",
                    new Regions { { "open", "[data-ui-id='layout.top-bar.downloads.panel.open-page']" } });
                await page.Keyboard.PressAsync("Escape");
                await page.SetViewportSizeAsync(window.Width, window.Height);
                await page.WaitForTimeoutAsync(200);
            });

            await TryShotAsync("interface/indexing-menu", variant, async () =>
            {
                // Wide enough for the icon to be there also while nothing is listed (ActivityMenu.razor.css).
                var window = page.ViewportSize!;
                await page.SetViewportSizeAsync(1440, window.Height);
                await page.Locator("[data-testid=topbar-indexing]").ClickAsync();
                var list = page.Locator(".ci-menu-list:has([data-ui-id='layout.top-bar.indexing.panel'])");
                await list.WaitForAsync();
                await page.WaitForTimeoutAsync(300);
                await shots.DetailAsync(page, variant, "interface/indexing-menu", ".ci-menu-list:has([data-ui-id='layout.top-bar.indexing.panel'])",
                    new Regions { { "open", "[data-ui-id='layout.top-bar.indexing.panel.open-page']" } });
                await page.Keyboard.PressAsync("Escape");
                await page.SetViewportSizeAsync(window.Width, window.Height);
                await page.WaitForTimeoutAsync(200);
            });

            await TryShotAsync("interface/notifications", variant, async () =>
            {
                await page.Locator("[data-testid=notification-bell]").ClickAsync();
                var drawer = page.Locator("[data-testid=notification-drawer]");
                await drawer.Locator(".ci-drawer-body").WaitForAsync();
                await page.WaitForTimeoutAsync(800);
                // The alerts of this run were acknowledged before capturing: "Show resolved" lists them with their outcome.
                if (await drawer.Locator("[data-testid=notification-item]").CountAsync() == 0)
                {
                    await drawer.Locator(".ci-drawer-body .ci-cluster-between [role=switch], .ci-drawer-body .ci-cluster-between input[type=checkbox]").First.ClickAsync(new() { Force = true });
                    await page.WaitForTimeoutAsync(1500);
                }
                await shots.DetailAsync(page, variant, "interface/notifications", "[data-testid=notification-drawer]", await PresentAsync(page, new Regions
                {
                    { "summary", ".ci-drawer-body .ci-cluster-between" },
                    { "item", "[data-testid=notification-item]" },
                    { "footer", ".ci-drawer-foot" },
                }, "[data-testid=notification-drawer]"));
                await page.Keyboard.PressAsync("Escape");
                await page.WaitForTimeoutAsync(300);
            });

            await TryShotAsync("interface/search", variant, async () =>
            {
                var input = page.Locator("[data-ci-gs-input]");
                await input.ClickAsync();
                await input.PressSequentiallyAsync("search", new() { Delay = 40 });
                await page.Locator("[data-testid=gs-group-code]").WaitForAsync(new() { Timeout = 30_000 });
                await WaitGoneAsync(page, "[data-testid=gs-searching]");
                // The whole list at once (the panel otherwise stops at 680 px and scrolls): every marked group is on the picture.
                await PageStyles.AddAsync(page, ".ci-gs-panel { max-height: none !important; }");
                await page.WaitForTimeoutAsync(500);
                await shots.PageAsync(page, variant, "interface/search", "/", await PresentAsync(page, new Regions
                {
                    { "field", ".ci-gs-box" },
                    { "pages", "[data-testid=gs-group-pages]" },
                    { "code", "[data-testid=gs-group-code]" },
                    { "entities", "[data-testid=gs-group-entities]" },
                    { "all", "[data-kind=seeall]" },
                    { "keys", ".ci-gs-foot" },
                }), until: "[data-testid=gs-panel]", below: 40);
                await page.Keyboard.PressAsync("Escape");
                await page.WaitForTimeoutAsync(300);
            });

            await TryShotAsync("interface/collapsed", variant, async () =>
            {
                await page.Locator(".ci-topbar-collapse").ClickAsync();
                await page.WaitForTimeoutAsync(600);
                await shots.PageAsync(page, variant, "interface/collapsed", "/", new Regions
                {
                    { "sidebar", "#ci-sidebar" },
                    { "toggle", ".ci-topbar-collapse" },
                }, until: "[data-testid=kpis]", below: 60, fade: true);
                await page.Locator(".ci-topbar-collapse").ClickAsync();
                await page.WaitForTimeoutAsync(300);
            });
        });

        // Phone layout: the window of a phone (390 × 844), the drawer closed and open.
        foreach (var variant in DocsVariant.All)
        {
            await using var context = await browser.NewContextAsync(new BrowserNewContextOptions
            {
                BaseURL = host.BaseUrl, StorageState = state, Locale = variant.Locale, TimezoneId = "Europe/Zurich",
                ColorScheme = variant.Theme == "dark" ? ColorScheme.Dark : ColorScheme.Light, ViewportSize = new ViewportSize { Width = 390, Height = 844 },
                DeviceScaleFactor = Capture.Scale, ReducedMotion = ReducedMotion.Reduce, IsMobile = true, HasTouch = true,
            });
            await variant.PrepareAsync(context, host.BaseUrl);
            var page = await context.NewPageAsync();
            await TryShotAsync("interface/phone", variant, async () =>
            {
                await GotoAsync(page, "/");
                await page.Locator("[data-testid=kpis]").WaitForAsync();
                await SettleAsync(page, 900);
                await AddViewportFrameAsync(page);
                await shots.DetailAsync(page, variant, "interface/phone", "#ci-docs-viewport");
                await page.Locator(".ci-topbar-drawer").ClickAsync();
                await page.WaitForTimeoutAsync(700);
                await AddViewportFrameAsync(page);
                await shots.DetailAsync(page, variant, "interface/phone-menu", "#ci-docs-viewport");
            });
        }
    }

    // ------------------------------------------------------------------ overview

    private async Task OverviewShotsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/");
        await page.Locator("[data-testid=recent-activity]").WaitForAsync();
        await SettleAsync(page, 900);
        await shots.PageAsync(page, variant, "overview/page", "/", await PresentAsync(page, new Regions
        {
            { "actions", ".ci-page-header-actions" },
            { "summary", "[data-testid=overview-summary]" },
            { "hero", "[data-testid=hero-search]" },
            { "kpis", "[data-testid=kpis]" },
            { "token-kpis", "[data-testid=token-kpis]" },
            { "throughput", "[data-testid=throughput]" },
            { "health", "[data-testid=system-health]" },
            { "projects", "[data-testid=overview-projects]" },
            { "attention", "[data-testid=needs-attention]" },
            { "activity", "[data-testid=recent-activity]" },
        }));
        await shots.DetailAsync(page, variant, "overview/health", "[data-ui-id='home.health']");
        await shots.DetailAsync(page, variant, "overview/token-kpis", "[data-ui-id='home.token-kpis']");
        await shots.DetailAsync(page, variant, "overview/auto-refresh", "[data-ui-id='home.header.auto-refresh']");
    }

    // ------------------------------------------------------------------ projects

    private async Task ProjectShotsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/projects");
        await page.Locator("[data-testid=project-list] tbody tr").First.WaitForAsync();
        await SettleAsync(page, 600);
        await TryShotAsync("projects/list", variant, async () => await shots.PageAsync(page, variant, "projects/list", "/projects", await PresentAsync(page, new Regions
        {
            { "actions", ".ci-page-header-actions" },
            { "filter", ".ci-project-filter" },
            { "table", "[data-testid=project-list] table" },
            { "row-actions", "[data-testid=project-list] tbody tr:first-child .ci-actions" },
        }), until: "[data-testid=project-list]", below: 40));

        // The wizard: every step, a failed "Next", a rejected folder.
        await TryShotAsync("projects/wizard", variant, async () =>
        {
            await GotoAsync(page, "/projects/new");
            await page.Locator("[data-testid=wizard-details]").WaitForAsync();
            await SettleAsync(page);
            await shots.PageAsync(page, variant, "projects/wizard-details", "/projects/new", new Regions
            {
                { "stepper", ".ci-stepper" },
                { "name", ".ci-field:has(#project-name)" },
                { "id", ".ci-field:has(#project-id)" },
                { "description", ".ci-field:has(#project-description)" },
                { "summary", ".ci-wizard-summary" },
                { "footer", ".ci-wizard-footer" },
            });
            await page.Locator(".ci-wizard-footer button").Last.ClickAsync();
            await page.Locator(".ci-validation-summary").WaitForAsync();
            await SettleAsync(page);
            await shots.PageAsync(page, variant, "projects/wizard-errors", "/projects/new", new Regions
            {
                { "summary", ".ci-validation-summary" },
                { "step", ".ci-stepper" },
                { "name", ".ci-field:has(#project-name)" },
                { "id", ".ci-field:has(#project-id)" },
            }, until: "[data-testid=wizard-details]", below: 40, fade: true);

            await page.Locator("#project-name").FillAsync("Gin (v1.12)");
            await page.Locator("#project-description").FillAsync("HTTP web framework written in Go.");
            await page.WaitForTimeoutAsync(300);
            await page.Locator(".ci-wizard-footer button").Last.ClickAsync();
            var code = page.Locator("[data-testid=folders-code] .ci-path-input").First;
            await code.WaitForAsync();
            await code.FillAsync(Path.Combine(reposRoot, "gin"));
            await code.BlurAsync();
            var docs = page.Locator("[data-testid=folders-documentation] .ci-path-input").First;
            await docs.FillAsync(Path.Combine(reposRoot, "gin", "documentation"));
            await docs.BlurAsync();
            await page.WaitForTimeoutAsync(1500);
            await SettleAsync(page);
            await shots.PageAsync(page, variant, "projects/wizard-sources", "/projects/new", new Regions
            {
                { "location", "#wizard-step > .ci-section:first-child" },
                { "code", "[data-testid=folders-code]" },
                { "docs", "[data-testid=folders-documentation]" },
                { "summary", ".ci-wizard-summary" },
            }, until: "[data-testid=folders-documentation]", below: 60, fade: true);
            await shots.DetailAsync(page, variant, "projects/wizard-folder", "[data-testid=folders-documentation] [data-testid=source-folder-row]", new Regions
            {
                { "path", ".ci-path-control" },
                { "state", ".ci-path-state" },
                { "message", ".ci-path-message" },
                { "name", ".ci-folder-row-name" },
            }, pad: 20);
            await shots.DetailAsync(page, variant, "projects/wizard-filetypes", "#wizard-step > .ci-section:last-of-type", pad: 0);

            await docs.FillAsync(Path.Combine(reposRoot, "gin", "docs"));
            await docs.BlurAsync();
            await page.WaitForTimeoutAsync(1200);
            // Browse: the folder dialog opened from the documentation folder (it lists the subfolders of gin/docs, folder names only).
            await page.Locator("[data-testid=folders-documentation] [data-testid=folder-browse]").First.ClickAsync();
            await page.Locator("[data-testid=folder-browse-dialog] [data-testid=folder-browse-location]").WaitForAsync();
            await page.WaitForTimeoutAsync(600);
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "projects/wizard-browse", "[data-testid=folders-documentation] [data-testid=folder-browse-dialog]", new Regions
            {
                { "location", "[data-testid=folder-browse-location]" },
                { "list", ".ci-fb-body" },
                { "choose", "[data-testid=folder-browse-choose]" },
            }, pad: 20);
            await page.Keyboard.PressAsync("Escape");
            await page.Locator("[data-testid=folder-browse-dialog] [data-testid=folder-browse-location]").WaitForAsync(new() { State = WaitForSelectorState.Detached });
            // One question per step: the schedule, the database, the embedding model. Each step change scrolls the step to its top and
            // focuses its heading (no outline after a click); the summary card names the choices kept so far.
            await page.Locator(".ci-wizard-footer button").Last.ClickAsync();
            await page.Locator("#wizard-step[data-step=schedule] [data-testid=project-schedule]").WaitForAsync();
            await SettleAsync(page);
            await shots.PageAsync(page, variant, "projects/wizard-schedule", "/projects/new", new Regions
            {
                { "stepper", ".ci-stepper" },
                { "schedule", "[data-testid=project-schedule]" },
                { "choices", "[data-testid=wizard-summary-choices]" },
                { "footer", ".ci-wizard-footer" },
            });
            await page.Locator(".ci-wizard-footer button").Last.ClickAsync();
            await page.Locator("#wizard-step[data-step=database] [data-testid=project-storage]").WaitForAsync();
            await SettleAsync(page);
            await shots.PageAsync(page, variant, "projects/wizard-database", "/projects/new", new Regions
            {
                { "database", "[data-testid=project-storage]" },
                { "choices", "[data-testid=wizard-summary-choices]" },
            });
            await page.Locator(".ci-wizard-footer button").Last.ClickAsync();
            await page.Locator("#wizard-step[data-step=embedding] [data-testid=project-embedding]").WaitForAsync();
            await SettleAsync(page);
            await shots.PageAsync(page, variant, "projects/wizard-embedding", "/projects/new", new Regions
            {
                { "embedding", "[data-testid=project-embedding] [data-testid=embedding-default-group]" },
                { "choices", "[data-testid=wizard-summary-choices]" },
            }, until: "[data-testid=project-embedding] [data-testid=embedding-default-group]", below: 160, fade: true);
            await page.Locator(".ci-wizard-footer button").Last.ClickAsync();
            await page.Locator("[data-testid=wizard-review]").WaitForAsync();
            await SettleAsync(page);
            await shots.PageAsync(page, variant, "projects/wizard-review", "/projects/new", new Regions
            {
                { "review", "[data-testid=wizard-review] .ci-review" },
                { "notes", "[data-testid=wizard-review] .ci-callout" },
                { "footer", ".ci-wizard-footer" },
            });
        });

        // The project page.
        await TryShotAsync("projects/detail", variant, async () =>
        {
            await GotoAsync(page, "/projects/fastapi?tab=overview");
            await page.Locator("[data-ui-id='projects.id.tab.overview']").WaitForAsync();
            await page.WaitForTimeoutAsync(2500);
            await SettleAsync(page);
            // These fields now live on three tabs. Compose their rendered controls below the overview tiles.
            async Task<IJSHandle> CloneSectionAsync(string tab, string selector)
            {
                await page.Locator($"[data-ui-id='projects.id.tab.{tab}']").ClickAsync();
                return await page.Locator(selector).EvaluateHandleAsync("e => e.cloneNode(true)");
            }

            await using var general = await CloneSectionAsync("settings", "section:has(#project-name)");
            await using var indexing = await CloneSectionAsync("indexing", ".ci-form-grid:has(#project-interval)");
            await using var embedding = await CloneSectionAsync("search", "[role=tabpanel] fieldset.ci-emb-picker");
            await page.Locator("[data-ui-id='projects.id.tab.overview']").ClickAsync();
            await page.Locator("[role=tabpanel] > .ci-grid").EvaluateAsync("""
                (tiles, [general, indexing, embedding]) => {
                    const body = general.querySelector('.ci-section-body');
                    body.append(indexing, embedding);
                    tiles.after(general);
                }
                """, new[] { general, indexing, embedding });
            await shots.PageAsync(page, variant, "projects/detail", "/projects/fastapi", new Regions
            {
                { "header", ".ci-page-header-text" },
                { "actions", ".ci-page-header-actions" },
                { "tiles", "[role=tabpanel] > .ci-grid" },
                { "general", "section:has(#project-name)" },
            }, until: "section:has(#project-name)", below: 40, fade: true);
            await general.EvaluateAsync("e => e.remove()");
            await page.Locator("[data-ui-id='projects.id.tab.sources']").ClickAsync();
            await shots.DetailAsync(page, variant, "projects/folder", "[data-testid=folder-editor]", new Regions
            {
                { "head", ".ci-folder-head" },
                { "path", ".ci-path" },
                { "browse", "[data-testid=folder-browse]" },
                { "name", ".ci-field:has([id$='-name'])" },
                { "kind", ".ci-form-grid:has([id$='-name']) > .ci-field:nth-child(2)" },
                { "git-mode", ".ci-form-grid:has([id$='-name']) > .ci-field:nth-child(3)" },
                { "git-ref", ".ci-field:has([id$='-gitref'])" },
                { "scope", ".ci-form-grid:has([id$='-name']) > .ci-field:nth-child(5)" },
                { "max-size", ".ci-field:has([id$='-maxfilesizekb'])" },
                { "extensions", ".ci-field:has([id$='-includeextensions'])" },
                { "gitignore", ".ci-check" },
                { "excludes", ".ci-field:has([id$='-excludepatterns'])" },
                { "git", "[data-testid=git-info]" },
            });
            await page.Locator("[data-ui-id='projects.id.tab.overview']").ClickAsync();
            await page.Locator("[data-ui-id='projects.id.tab.overview'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "projects/tab-overview", "[data-ui-id='projects.id'] [id='projects.id-panel']", pad: 8);
            await page.Locator("[data-ui-id='projects.id.tab.sources']").ClickAsync();
            await page.Locator("[data-ui-id='projects.id.tab.sources'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "projects/tab-sources", "[data-ui-id='projects.id'] [id='projects.id-panel']", pad: 8);
            await page.Locator("[data-ui-id='projects.id.tab.indexing']").ClickAsync();
            await page.Locator("[data-ui-id='projects.id.tab.indexing'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "projects/tab-indexing", "[data-ui-id='projects.id'] [id='projects.id-panel']", pad: 8);
            await page.Locator("[data-ui-id='projects.id.tab.search']").ClickAsync();
            await page.Locator("[data-ui-id='projects.id.tab.search'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "projects/tab-search", "[data-ui-id='projects.id'] [id='projects.id-panel']", pad: 8);
            await page.Locator("[data-ui-id='projects.id.tab.settings']").ClickAsync();
            await page.Locator("[data-ui-id='projects.id.tab.settings'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "projects/tab-settings", "[data-ui-id='projects.id'] [id='projects.id-panel']", pad: 8);
        });

        // Linked projects (an unsaved link) and the save bar with unsaved changes; the page is closed without saving.
        await TryShotAsync("projects/links", variant, async () =>
        {
            var other = await page.Context.NewPageAsync();
            try
            {
                await GotoAsync(other, "/projects/fastapi?tab=sources");
                await other.Locator("#project-links").WaitForAsync();
                await other.Locator("#project-links .ci-section-actions button").ClickAsync();
                await other.Locator("#project-links .ci-link-row").WaitForAsync();
                await SettleAsync(other);
                await shots.DetailAsync(other, variant, "projects/links", "#project-links", new Regions
                {
                    { "add", ".ci-section-actions" },
                    { "project", ".ci-link-row .ci-field:nth-child(1)" },
                    { "kind", ".ci-link-row .ci-field:nth-child(2)" },
                    { "remove", ".ci-link-row > button" },
                });
                await shots.DetailAsync(other, variant, "projects/savebar", "[data-ui-id='projects.id.save-bar']", pad: 12);
                await shots.DetailAsync(other, variant, "projects/savebar-dirty", ".ci-savebar", await PresentAsync(other, new Regions
                {
                    { "state", ".ci-badge" },
                    { "discard", ".ci-push" },
                    { "save", ":scope > button:last-child" },
                }, ".ci-savebar"), pad: 12);
            }
            finally
            {
                await other.CloseAsync(new() { RunBeforeUnload = false });
            }
        });

        // The knowledge database and "Change database".
        await TryShotAsync("projects/database", variant, async () =>
        {
            await GotoAsync(page, "/projects/gin?tab=settings");
            var panel = page.Locator("[data-testid=project-database]");
            await panel.Locator("[data-testid=project-database-facts]").WaitForAsync();
            await panel.Locator(".ci-section-actions button").First.ClickAsync();
            await page.WaitForTimeoutAsync(1500);
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "projects/database", "[data-testid=project-database]", await PresentAsync(page, new Regions
            {
                { "check", ".ci-section-actions button:first-child" },
                { "change", "[data-testid=change-database-button]" },
                { "provider", "[data-testid=project-database-facts] > div:nth-child(1)" },
                { "health", "[data-testid=project-database-facts] > div:nth-child(2)" },
                { "size", "[data-testid=project-database-facts] > div:nth-child(3)" },
                { "checked", "[data-testid=project-database-facts] > div:nth-child(4)" },
                { "indexing", "[data-testid=project-database-facts] > div:nth-child(5)" },
                { "migration", "[data-testid=project-database-facts] > div:nth-child(6)" },
                { "location", "[data-testid=project-database-facts] > div:nth-child(7)" },
            }, "[data-testid=project-database]"));
            await page.Locator("[data-testid=change-database-button]").ClickAsync();
            var dialog = page.Locator("[data-testid=change-database-dialog]");
            await dialog.Locator("[data-testid=check-target]").WaitForAsync();
            await dialog.Locator("[data-testid=check-target]").ClickAsync();
            await dialog.Locator("[data-testid=migration-plan]").WaitForAsync();
            await page.WaitForTimeoutAsync(500);
            var window = await FitScrollBoxesAsync(page, "[data-testid=change-database-dialog] label:has(input[type=checkbox])", "projects/change-database");
            await shots.DetailAsync(page, variant, "projects/change-database", "[data-testid=change-database-dialog]", await PresentAsync(page, new Regions
            {
                { "target", ".ci-radio-cards:nth-of-type(1)" },
                { "method", ".ci-radio-cards:nth-of-type(2)" },
                { "check", "[data-testid=check-target]" },
                { "plan", "[data-testid=migration-plan]" },
                { "blocker", ".ci-callout:not([data-testid=migration-warning])" },
                { "warning", "[data-testid=migration-warning]" },
                { "confirm", "label:has(input[type=checkbox])" },
            }, "[data-testid=change-database-dialog]"));
            await RestoreWindowAsync(page, window);
            await page.Keyboard.PressAsync("Escape");
        });

        await TryShotAsync("projects/structure", variant, async () =>
        {
            await GotoAsync(page, "/projects/eshop?tab=overview");
            await page.Locator("[data-testid=structure-subprojects]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "projects/structure", "[data-testid=project-structure]", await PresentAsync(page, new Regions
            {
                { "map", ".ci-section-actions" },
                { "summary", "[data-testid=project-structure-summary]" },
                { "container", "[data-testid=structure-container]" },
                { "subproject", "[data-testid=structure-subproject]" },
                { "toggle", "[data-testid=structure-toggle]" },
            }, "[data-testid=project-structure]"), focus: true);
        });

        // Statistics & quality with its three tabs.
        await TryShotAsync("projects/statistics", variant, async () =>
        {
            await GotoAsync(page, "/projects/eshop/statistics?tab=overview");
            await page.Locator("[data-testid=project-kpis]").WaitForAsync();
            await SettleAsync(page, 700);
            await shots.PageAsync(page, variant, "projects/statistics", "/projects/eshop/statistics", new Regions
            {
                { "actions", ".ci-page-header-actions" },
                { "kpis", "[data-testid=project-kpis]" },
                { "tabs", "[role=tablist]" },
                { "durations", "[data-testid=durations]" },
                { "estimate", "[data-testid=reindex-estimate]" },
                { "embedding", "[data-testid=embedding-info]" },
            }, until: "[data-testid=embedding-info]", below: 40, fade: true);
            await page.Locator("[data-ui-id='projects.id.statistics.tab.overview']").ClickAsync();
            await page.Locator("[data-ui-id='projects.id.statistics.tab.overview'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "projects/statistics-tab-overview", "[id='projects.id.statistics-panel']", pad: 8);
            await page.Locator("[data-ui-id='projects.id.statistics.tab.quality']").ClickAsync();
            await page.Locator("[data-ui-id='projects.id.statistics.tab.quality'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "projects/statistics-tab-quality", "[id='projects.id.statistics-panel']", pad: 8);
            await page.Locator("[data-ui-id='projects.id.statistics.tab.indexing']").ClickAsync();
            await page.Locator("[data-ui-id='projects.id.statistics.tab.indexing'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "projects/statistics-tab-indexing", "[id='projects.id.statistics-panel']", pad: 8);
            await page.Locator("[data-ui-id='projects.id.statistics.tab.usage']").ClickAsync();
            await page.Locator("[data-ui-id='projects.id.statistics.tab.usage'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "projects/statistics-tab-usage", "[id='projects.id.statistics-panel']", pad: 8);
            await GotoAsync(page, "/projects/eshop/statistics?tab=quality");
            await page.Locator("[data-testid=quality-report]").WaitForAsync(new() { Timeout = 60_000 });
            await SettleAsync(page, 500);
            await shots.DetailAsync(page, variant, "projects/quality", "[data-testid=quality-report]", new Regions
            {
                { "score", "[data-testid=quality-score]" },
                { "tiles", ".ci-kpis" },
            }, pad: 0, focus: true);
            // Skipped and limited files of the latest run, with the maximum file size of every folder (shown even when nothing was limited).
            await page.Locator("[data-testid=file-limits] [data-testid=file-limits-folders]").WaitForAsync(new() { Timeout = 30_000 });
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "projects/file-limits", "[data-testid=file-limits]", new Regions
            {
                { "reasons", "[data-testid=file-limits-reasons]" },
                { "folders", "[data-testid=file-limits-folders]" },
            }, focus: true);
            await GotoAsync(page, "/projects/eshop/statistics?tab=usage&range=24h");
            await page.Locator("[data-testid=project-usage] [data-testid=project-usage-range]").WaitForAsync();
            await page.WaitForTimeoutAsync(1500);
            await SettleAsync(page);
            await page.Locator("[data-testid=analytics-totals]").WaitForAsync(new() { Timeout = 30_000 });
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "projects/usage", "[data-testid=project-usage]", new Regions
            {
                { "range", "[data-testid=project-usage-range]" },
                { "totals", "[data-testid=analytics-totals]" },
                { "status", "[data-testid=status-distribution]" },
            }, focus: true);
            await page.Locator("[data-testid=project-usage-range] .ci-segment").Last.ClickAsync();
            await page.Locator("[data-testid=time-range-custom]").WaitForAsync();
            await page.WaitForTimeoutAsync(300);
            await shots.DetailAsync(page, variant, "projects/range-custom", "[data-testid=project-usage-range]", new Regions
            {
                { "presets", ".ci-segmented" },
                { "from", "[data-testid=time-range-from]" },
                { "until", "[data-testid=time-range-to]" },
                { "apply", ".ci-range-actions" },
                { "hint", ".ci-range-hint" },
            }, pad: 20);
        });
    }

    // ------------------------------------------------------------------ search

    private const string SearchQuery = "How does Gin match a route with path parameters?";

    private async Task SearchShotsAsync(IPage page, DocsVariant variant)
    {
        var url = "/search?q=" + Uri.EscapeDataString(SearchQuery);
        await GotoAsync(page, url);
        await page.Locator("[data-testid=search-result]").First.WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page, 700);
        await TryShotAsync("search/page", variant, async () => await shots.PageAsync(page, variant, "search/page", "/search", await PresentAsync(page, new Regions
        {
            { "query", ".ci-search-row" },
            { "mode", ".ci-search-panel .ci-cluster-lg:has(#mode-hint)" },
            { "scope", "[data-testid=search-scope]" },
            { "filters", ".ci-search-panel .ci-cluster:has([data-testid=search-projects-filter])" },
            { "tabs", ".ci-results-bar" },
            { "result", "[data-testid=search-result]" },
            { "related", "[data-testid=related-entities]" },
            { "legend", ".ci-legend-card" },
        }), until: ":nth-match([data-testid=search-result], 2)", below: 40, fade: true));
        await TryShotAsync("search/result", variant, () => shots.DetailAsync(page, variant, "search/result", "[data-testid=search-result]", new Regions
        {
            { "title", ".ci-result-titleline" },
            { "score", ".ci-result-score" },
            { "reference", ".ci-sourceref" },
            { "excerpt", ".ci-result-excerpt" },
            { "actions", ".ci-result-actions" },
        }));
        // search/reranked: SearchRerankedShotsAsync, after this group.
        await TryShotAsync("search/filters", variant, async () =>
        {
            await page.Locator("[data-testid=search-projects-filter]").ClickAsync();
            await page.Locator("[data-testid=search-filters]").WaitForAsync();
            await page.WaitForTimeoutAsync(300);
            await shots.DetailAsync(page, variant, "search/filters", "[data-testid=search-filters]", new Regions
            {
                { "projects", ".ci-fieldset:nth-of-type(1)" },
                { "kinds", ".ci-fieldset:nth-of-type(2)" },
                { "fields", ".ci-form-grid" },
                { "switches", ":scope > .ci-cluster-lg" },
                { "actions", ".ci-form-actions" },
            }, pad: 24);
        });
        await TryShotAsync("search/empty", variant, async () =>
        {
            await GotoAsync(page, "/search");
            await page.Locator("[data-testid=search-slash-hint]").WaitForAsync();
            await SettleAsync(page);
            await shots.PageAsync(page, variant, "search/empty", "/search", new Regions
            {
                { "panel", ".ci-search-panel" },
                { "hint", "[data-testid=search-slash-hint]" },
            });
        });
        await TryShotAsync("search/document", variant, async () =>
        {
            await GotoAsync(page, url);
            await page.Locator("[data-testid=search-result] .ci-result-actions a").First.ClickAsync();
            await page.Locator(".ci-doc-toolbar").WaitForAsync(new() { Timeout = 30_000 });
            await page.WaitForTimeoutAsync(1200);
            await SettleAsync(page);
            await shots.PageAsync(page, variant, "search/document", "/documents/…", await PresentAsync(page, new Regions
            {
                { "header", ".ci-page-header" },
                { "toolbar", ".ci-doc-toolbar" },
                { "facts", ".ci-doc-facts" },
                { "outline", ".ci-outline" },
            }), until: ".ci-doc-toolbar", below: 520, fade: true);
        });
        // The document page of an image of the FastAPI documentation (an attachment): the preview, the file card with open and
        // download, and the pages that show it.
        await TryShotAsync("search/attachment", variant, async () =>
        {
            if (attachmentDocument is not { } id)
                throw new InvalidOperationException("The FastAPI documentation has no image attachment that a page shows (index the example projects again).");
            await GotoAsync(page, $"/documents/{id}");
            await page.Locator("[data-testid=attachment-referenced-by]").WaitForAsync(new() { Timeout = 30_000 });
            await page.WaitForFunctionAsync("() => [...document.querySelectorAll('.ci-doc-attachment-image img')].every(i => i.complete && i.naturalWidth > 0)");
            await SettleAsync(page, 700);
            await shots.PageAsync(page, variant, "search/attachment", "/documents/…", new Regions
            {
                { "preview", "[data-ui-id='documents.id.attachment.preview']" },
                { "card", "[data-ui-id='documents.id.attachment.card']" },
                { "referenced-by", "[data-testid=attachment-referenced-by]" },
            }, until: "[data-testid=attachment-referenced-by]", below: 40, fade: true);
        });
        await TryShotAsync("search/attachment-link", variant, async () =>
        {
            if (attachmentDocument is not { } id)
                throw new InvalidOperationException("The FastAPI documentation has no image attachment that a page shows (index the example projects again).");
            await GotoAsync(page, $"/documents/{id}");
            await page.Locator("[data-ui-id='documents.id.attachment.download-link']").ClickAsync();
            await page.Locator("[data-testid=attachment-copy-link]").WaitForAsync(new() { Timeout = 30_000 });
            await SettleAsync(page, 500);
            await shots.DetailAsync(page, variant, "search/attachment-link", "[data-testid=document-attachment]");
        });
        await TryShotAsync("search/document-load-more", variant, async () =>
        {
            if (longDocument is not { } id)
                throw new InvalidOperationException("The example projects have no document longer than one window of 400 lines.");
            await GotoAsync(page, $"/documents/{id}");
            const string more = "div.ci-cluster[style*='justify-content:center'] > button";
            await page.Locator(more).ScrollIntoViewIfNeededAsync();
            await SettleAsync(page, 500);
            await shots.DetailAsync(page, variant, "search/document-load-more", more, pad: 24);
        });
    }

    /// <summary>A document of the FastAPI project with more lines than the document page loads at once.</summary>
    private long? longDocument;

    private async Task FindLongDocumentAsync(DemoHost host, AccessScope scope)
    {
        longDocument = await host.WithScopeAsync(async sp =>
        {
            var documents = sp.GetRequiredService<ContextIndex.Modules.Knowledge.Documents.DocumentService>();
            var list = await documents.ListAsync(scope, "fastapi", null, null, null, 0, 500, CancellationToken.None);
            return list.Where(d => d.LineCount > 500).OrderBy(d => d.Path, StringComparer.Ordinal).Select(d => (long?)d.DocumentId).FirstOrDefault();
        });
    }

    /// <summary>The document id of the attachment of <see cref="SearchShotsAsync"/>: the image of the FastAPI documentation that most pages show.</summary>
    private long? attachmentDocument;

    private async Task FindAttachmentAsync(DemoHost host, AccessScope scope)
    {
        attachmentDocument = await host.WithScopeAsync(async sp =>
        {
            var documents = sp.GetRequiredService<ContextIndex.Modules.Knowledge.Documents.DocumentService>();
            var attachments = sp.GetRequiredService<ContextIndex.Modules.Knowledge.Attachments.AttachmentService>();
            var images = await documents.ListAsync(scope, "fastapi", null, null, ContextIndex.Core.Indexing.AttachmentFormats.ImageKind, 0, 500, CancellationToken.None);
            (long Id, int References, string Path)? best = null;
            foreach (var image in images.OrderBy(i => i.Path, StringComparer.Ordinal))
            {
                var details = await attachments.GetAsync(scope, image.DocumentId, CancellationToken.None);
                if (details.ReferencedBy.Count > 0 && (best is null || details.ReferencedBy.Count > best.Value.References))
                    best = (image.DocumentId, details.ReferencedBy.Count, image.Path);
            }
            if (best is { } found) log($"  attachment: {found.Path} ({found.References} pages show it)");
            return best?.Id;
        });
    }

    /// <summary>
    /// The results reranked by a search reranker (extension point search-reranker): the indicator appears only while a reranker is selected for
    /// the searched projects. A pass of its own after the other search captures (the variants run in parallel): the example reranker
    /// (<see cref="DocsSearchReranker"/>) is in use for this pass only, so every other screenshot shows the fused order.
    /// </summary>
    private async Task SearchRerankedShotsAsync(IBrowser browser, DemoHost host, string state)
    {
        const string name = "search/reranked";
        if (!shots.Wanted(name)) return;
        DocsSearchReranker.Enabled = true;
        try
        {
            await EachVariantAsync(browser, host, state, (page, variant) => !variant.Takes(name) ? Task.CompletedTask : TryShotAsync(name, variant, async () =>
            {
                await GotoAsync(page, "/search?q=" + Uri.EscapeDataString(SearchQuery));
                await page.Locator("[data-ui-id='search.results.reranking'][data-ui-key=applied]").WaitForAsync(new() { Timeout = 60_000 });
                await SettleAsync(page, 700);
                await shots.DetailAsync(page, variant, name, ".ci-cluster:has([data-ui-id='search.results.reranking'])", new Regions
                {
                    { "summary", ".ci-results-summary" },
                    { "reranked", "[data-ui-id='search.results.reranking']" },
                }, pad: 16);
            }, required: true));
        }
        finally { DocsSearchReranker.Enabled = false; }
    }

    // ------------------------------------------------------------------ knowledge explorer

    private async Task ExplorerShotsAsync(IPage page, DocsVariant variant)
    {
        await TryShotAsync("explorer/page", variant, async () =>
        {
            await GotoAsync(page, "/explore?q=Owner&kind=class&project=spring-petclinic");
            await page.Locator("[data-testid=entity-table] tbody tr").First.WaitForAsync(new() { Timeout = 30_000 });
            await SettleAsync(page, 600);
            await shots.PageAsync(page, variant, "explorer/page", "/explore", new Regions
            {
                { "find", ".ci-explore-search" },
                { "impact", ".ci-page-grid > .ci-stack > .ci-section:nth-child(1)" },
                { "hierarchy", ".ci-page-grid > .ci-stack > .ci-section:nth-child(2)" },
                { "table", ".ci-page-grid > .ci-stack > .ci-section:nth-child(3)" },
                { "results", "[data-testid=entity-results]" },
            }, until: ":nth-match([data-testid=entity-table] tbody tr, 4)", below: 40, fade: true);
        });
        await TryShotAsync("explorer/entity", variant, async () =>
        {
            await GotoAsync(page, "/explore/entity?tab=relationships&key=" + Uri.EscapeDataString("type:org.springframework.samples.petclinic.owner.owner"));
            await page.Locator("[role=tablist]").WaitForAsync(new() { Timeout = 30_000 });
            await SettleAsync(page, 700);
            await shots.PageAsync(page, variant, "explorer/entity", "/explore/entity", new Regions
            {
                { "header", ".ci-page-header-text" },
                { "actions", ".ci-page-header-actions" },
                { "filters", ".ci-page > .ci-cluster-lg" },
                { "tabs", "[role=tablist]" },
                { "outgoing", "#outgoing" },
                { "incoming", "#incoming" },
                { "definitions", "[data-ui-id='explore.entity.tab.overview']" },
            }, until: "[role=tablist]", below: 640, fade: true);
            await page.Locator("[data-ui-id='explore.entity.tab.overview']").ClickAsync();
            await page.Locator("[data-ui-id='explore.entity.tab.overview'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "explorer/entity-tab-overview", "[id='explore.entity-panel']", pad: 8);
            await page.Locator("[data-ui-id='explore.entity.tab.relationships']").ClickAsync();
            await page.Locator("[data-ui-id='explore.entity.tab.relationships'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "explorer/entity-tab-relationships", "[id='explore.entity-panel']", pad: 8);
            await page.Locator("[data-ui-id='explore.entity.tab.trace']").ClickAsync();
            await page.Locator("[data-ui-id='explore.entity.tab.trace'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "explorer/entity-tab-trace", "[id='explore.entity-panel']", pad: 8);
            await page.Locator("[data-ui-id='explore.entity.tab.impact']").ClickAsync();
            await page.Locator("[data-ui-id='explore.entity.tab.impact'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "explorer/entity-tab-impact", "[id='explore.entity-panel']", pad: 8);
            await page.Locator("[data-ui-id='explore.entity.tab.diagram']").ClickAsync();
            await page.Locator("[data-ui-id='explore.entity.tab.diagram'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "explorer/entity-tab-diagram", "[id='explore.entity-panel']", pad: 8);
        });
        await TryShotAsync("explorer/table", variant, async () =>
        {
            await GotoAsync(page, "/explore/table?name=owners&tab=columns");
            await page.Locator(".ci-page-header").WaitForAsync();
            await page.WaitForTimeoutAsync(1500);
            await SettleAsync(page);
            await shots.PageAsync(page, variant, "explorer/table", "/explore/table", until: ".ci-page-header", below: 760, fade: true);
            await page.Locator("[data-ui-id='explore.table.tab.columns']").ClickAsync();
            await page.Locator("[data-ui-id='explore.table.tab.columns'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "explorer/table-tab-columns", "[id='explore.table-panel']", pad: 8);
            await page.Locator("[data-ui-id='explore.table.tab.relationships']").ClickAsync();
            await page.Locator("[data-ui-id='explore.table.tab.relationships'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "explorer/table-tab-relationships", "[id='explore.table-panel']", pad: 8);
            await page.Locator("[data-ui-id='explore.table.tab.definitions']").ClickAsync();
            await page.Locator("[data-ui-id='explore.table.tab.definitions'][aria-selected=true]").WaitForAsync();
            await SettleAsync(page);
            await shots.DetailAsync(page, variant, "explorer/table-tab-definitions", "[id='explore.table-panel']", pad: 8);
        });
        await TryShotAsync("explorer/hierarchy", variant, async () =>
        {
            await GotoAsync(page, "/explore/hierarchy?project=fastapi");
            await page.Locator(".ci-page-header").WaitForAsync();
            await page.WaitForTimeoutAsync(1500);
            await SettleAsync(page);
            await shots.PageAsync(page, variant, "explorer/hierarchy", "/explore/hierarchy", until: ".ci-page-header", below: 640, fade: true);
        });
    }

    // ------------------------------------------------------------------ impact analysis

    private async Task ImpactShotsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/impact?key=" + Uri.EscapeDataString("table:owners"));
        await page.Locator("[data-testid=impact-report]").WaitForAsync(new() { Timeout = 60_000 });
        await page.WaitForTimeoutAsync(1500);
        await SettleAsync(page, 500);
        await TryShotAsync("impact/page", variant, async () => await shots.PageAsync(page, variant, "impact/page", "/impact", await PresentAsync(page, new Regions
        {
            { "question", ".ci-page-header-text" },
            { "export", ".ci-page-header-actions" },
            { "parameters", ".ci-impact-params" },
            { "direction", ".ci-page > .ci-cluster:has(#graph-direction)" },
            { "graph", "[data-testid=graph-workbench]" },
            { "evidence", ".ci-workbench-evidence" },
        }), until: "[data-testid=graph-workbench]", below: 60, fade: true));
        await TryShotAsync("impact/report", variant, async () => await shots.DetailAsync(page, variant, "impact/report", "[data-testid=impact-report]", await PresentAsync(page, new Regions
        {
            { "completeness", ".ci-callout" },
            { "summary", ".ci-impact-summary" },
            { "confirmed", "[data-testid=impact-confirmed]" },
            { "possible", "[data-testid=impact-possible]" },
        }, "[data-testid=impact-report]"), focus: true));
    }

    // ------------------------------------------------------------------ graph explorer

    private async Task GraphShotsAsync(IPage page, DocsVariant variant)
    {
        await TryShotAsync("graph/landing", variant, async () =>
        {
            await GotoAsync(page, "/graph");
            await page.Locator("[data-testid=graph-landing]").WaitForAsync();
            await SettleAsync(page);
            await shots.PageAsync(page, variant, "graph/landing", "/graph", new Regions
            {
                { "architecture", ".gx-card:nth-child(1)" },
                { "files", ".gx-card:nth-child(2)" },
                { "knowledge", ".gx-card:nth-child(3)" },
                { "cross", ".gx-card:nth-child(4)" },
            });
        });

        async Task Canvas(string path)
        {
            await GotoAsync(page, path);
            await page.Locator("[data-testid=graph-canvas-host] canvas").First.WaitForAsync(new() { Timeout = 60_000 });
            await page.WaitForTimeoutAsync(3500);
            await SettleAsync(page, 500);
        }

        await TryShotAsync("graph/architecture", variant, async () =>
        {
            await Canvas("/graph/architecture?project=eshop");
            await shots.PageAsync(page, variant, "graph/architecture", "/graph/architecture", await PresentAsync(page, new Regions
            {
                { "views", "[data-testid=graph-view-tabs]" },
                { "parameters", "[data-testid=graph-parameters]" },
                { "toolbar", ".gx-toolbar" },
                { "filters", ".gx-filters" },
                { "canvas", "[data-testid=graph-canvas]" },
                { "evidence", ".gx-side" },
                { "legend", ".gx-legend" },
            }), until: ".gx-legend", below: 140);
            await shots.DetailAsync(page, variant, "graph/canvas-toolbar", ".gx-canvas-toolbar", new Regions
            {
                { "zoom-out", ":scope > button:nth-of-type(1)" },
                { "zoom", "[data-testid=graph-zoom]" },
                { "zoom-in", ":scope > button:nth-of-type(2)" },
                { "fit", "[data-testid=graph-fit]" },
                { "relayout", "[data-testid=graph-relayout]" },
                { "labels", ".gx-canvas-switch" },
                { "hint", ".gx-canvas-hint" },
            }, pad: 12);
            await shots.DetailAsync(page, variant, "graph/toolbar", ".gx-toolbar", new Regions
            {
                { "find", ".gx-find" },
                { "group", ".gx-groupby" },
                { "certainty", ".gx-certainty" },
                { "collapse", "[data-testid=graph-collapse-all]" },
                { "expand", "[data-testid=graph-expand-all]" },
                { "mermaid", "[data-testid=graph-mermaid]" },
                { "mode", ".gx-toolbar-actions [role=tablist]" },
            }, pad: 12);
            await page.Locator("[data-testid=graph-mermaid]").ClickAsync();
            await page.Locator("[data-testid=graph-mermaid-source]").WaitForAsync();
            await page.WaitForTimeoutAsync(400);
            await shots.DetailAsync(page, variant, "graph/mermaid", "[data-testid=graph-mermaid-dialog]");
            await page.Keyboard.PressAsync("Escape");
        });

        await TryShotAsync("graph/knowledge", variant, async () =>
        {
            await Canvas("/graph/knowledge?project=spring-petclinic&certainty=inferred&structure=true&focus=" + Uri.EscapeDataString("table:owners"));
            await shots.PageAsync(page, variant, "graph/knowledge", "/graph/knowledge", await PresentAsync(page, new Regions
            {
                { "parameters", "[data-testid=graph-parameters]" },
                { "completeness", "[data-testid=graph-completeness]" },
                { "canvas", "[data-testid=graph-canvas]" },
                { "evidence", ".gx-side" },
            }), until: ".gx-legend", below: 140);
            // The table view and the evidence of one node.
            log($"    [{variant}] graph/knowledge: table view");
            await page.Locator(".gx-toolbar-actions [role=tab]").Last.ClickAsync(new() { Force = true });
            await page.Locator("[data-testid=graph-table]").WaitForAsync();
            log($"    [{variant}] graph/knowledge: table shown");
            await page.Locator("[data-testid=graph-table] .gx-link").First.ClickAsync(new() { Timeout = 60_000 });
            await page.WaitForTimeoutAsync(1500);
            await SettleAsync(page);
            await shots.PageAsync(page, variant, "graph/table", "/graph/knowledge", await PresentAsync(page, new Regions
            {
                { "table", "[data-testid=graph-table]" },
                { "evidence", ".gx-side" },
            }), until: ".gx-side", below: 80, fade: true);
            await shots.DetailAsync(page, variant, "graph/evidence", ".gx-side", focus: true);
        });

        await TryShotAsync("graph/reset-expansions", variant, async () =>
        {
            await Canvas("/graph/knowledge?project=spring-petclinic&certainty=inferred&structure=true&focus=" + Uri.EscapeDataString("table:owners"));
            await page.Locator(".gx-toolbar-actions [role=tab]").Last.ClickAsync(new() { Force = true });
            await page.Locator("[data-testid=graph-table] .gx-link").First.ClickAsync(new() { Timeout = 60_000 });
            await page.Locator("[data-testid=evidence-expand-out]").ClickAsync(new() { Timeout = 30_000 });
            await page.Locator("[data-testid=graph-reset]").WaitForAsync(new() { Timeout = 60_000 });
            await SettleAsync(page, 800);
            await shots.DetailAsync(page, variant, "graph/reset-expansions", "[data-testid=graph-parameters]");
        });

        await TryShotAsync("graph/files", variant, async () =>
        {
            await Canvas("/graph/files?project=gin");
            await shots.PageAsync(page, variant, "graph/files", "/graph/files", await PresentAsync(page, new Regions
            {
                { "parameters", "[data-testid=graph-parameters]" },
                { "canvas", "[data-testid=graph-canvas]" },
                { "legend", ".gx-legend" },
            }), until: ".gx-legend", below: 140);
        });

        await TryShotAsync("graph/cross-project", variant, async () =>
        {
            await Canvas("/graph/cross-project");
            await shots.PageAsync(page, variant, "graph/cross-project", "/graph/cross-project", await PresentAsync(page, new Regions
            {
                { "parameters", "[data-testid=graph-parameters]" },
                { "canvas", "[data-testid=graph-canvas]" },
                { "footnote", "[data-testid=graph-footnote]" },
            }), until: "[data-testid=graph-footnote]", below: 40);
        });
    }

    // ------------------------------------------------------------------ AI chat

    private async Task ChatShotsAsync(IBrowser browser, DemoHost host, AccessScope scope, string state, IReadOnlyList<string> models,
        WorkspaceConversations initialConversations)
    {
        var admin = host.Services.GetRequiredService<ChatAdministrationService>();
        var defaultRef = "local:" + models[0];
        var secondRef = models.Count > 1 ? "local:" + models[1] : null;

        // The three conversations are asked in the real UI in the language of each variant (the answer follows the language of the question).
        // The variants run language by language: the first language uses the conversations of the preparation, every next one gets new ones
        // (the earlier ones are deleted: the conversation list shows three conversations, as in a real installation).
        var conversations = initialConversations;
        var keep = new HashSet<Guid>();
        string? askedIn = null;

        async Task AskInLanguageAsync(DocsVariant variant)
        {
            if (askedIn == variant.Language) return;
            if (askedIn is not null) conversations = await CreateConversationsAsync(host, scope);
            askedIn = variant.Language;
            var questions = QuestionsFor(variant.Language);

            await host.WithScopeAsync(sp => sp.GetRequiredService<ChatService>().UpdateMemoryAsync(scope, conversations.Gin, new UpdateMemoryRequest
            {
                Enabled = true,
                Memory = "- I work on the Gin router; prefer short answers with Go examples.\n- Always name the file and the function.",
            }, CancellationToken.None));

            await using var asking = await NewContextAsync(browser, host, variant, state);
            var page = await asking.NewPageAsync();
            foreach (var (id, question) in new[] { (conversations.Gin, questions.Gin), (conversations.General, questions.General), (conversations.Consent, questions.Consent) })
            {
                await GotoAsync(page, $"/chat/{id}");
                await page.GetByTestId("chat-input").FillAsync(question);
                await page.GetByTestId("chat-send").ClickAsync();
                var result = id == conversations.Gin
                    ? "[data-testid=chat-answer][data-status=complete]"
                    : "[data-testid=chat-answer][data-status=complete], [data-testid=chat-answer][data-status=no-evidence], [data-testid=chat-consent]";
                await page.Locator(result).Last.WaitForAsync(new() { Timeout = (CaptureGenerationSeconds + 60) * 1000 });
                await page.WaitForTimeoutAsync(800);
            }
            keep.Clear();
            keep.UnionWith([conversations.Gin, conversations.General, conversations.Consent]);
        }

        foreach (var variant in DocsVariant.All)
        {
            await AskInLanguageAsync(variant);
            await using var context = await NewContextAsync(browser, host, variant, state);
            var page = await context.NewPageAsync();

            await TryShotAsync("chat/page", variant, async () =>
            {
                await GotoAsync(page, $"/chat/{conversations.Gin}");
                await page.Locator("[data-testid=chat-answer]").First.WaitForAsync();
                await SettleAsync(page, 700);
                // The conversation from its start: the question below the header, not scrolled under it.
                await page.EvaluateAsync("() => { const s = document.querySelector('[data-testid=chat-scroll]'); if (s) { s.style.scrollBehavior = 'auto'; s.scrollTop = 0; } }");
                await page.WaitForTimeoutAsync(300);
                await shots.PageAsync(page, variant, "chat/page", "/chat", await PresentAsync(page, new Regions
                {
                    { "conversations", "[data-testid=chat-conversations]" },
                    { "header", "[data-testid=chat-header]" },
                    { "question", "[data-testid=chat-question]" },
                    { "answer", "[data-testid=chat-answer]" },
                    { "composer", "[data-testid=chat-composer]" },
                }));
                // The header's New chat button shows while the conversation list is hidden.
                await page.Locator("[data-testid=chat-sidebar-toggle]").ClickAsync();
                await page.Locator("[data-testid=chat-new-header]").WaitForAsync();
                await page.WaitForTimeoutAsync(400);
                await shots.DetailAsync(page, variant, "chat/header", "[data-testid=chat-header]", new Regions
                {
                    { "sidebar", "[data-testid=chat-sidebar-toggle]" },
                    { "new", "[data-testid=chat-new-header]" },
                    { "title", ".ci-chat-title-row" },
                    { "mode", "[data-testid=chat-mode-summary]" },
                    { "memory", "[data-testid=chat-memory-open]" },
                    { "export", "[data-testid=chat-export]" },
                    { "options", "[data-testid=chat-options-toggle]" },
                }, pad: 12);
                await page.Locator("[data-testid=chat-sidebar-toggle]").ClickAsync();
                await page.Locator("[data-testid=chat-conversations]").WaitForAsync();
                await page.WaitForTimeoutAsync(400);
                // The actions of a conversation show on hover (and keyboard focus): point at the active one.
                await page.Locator(".ci-chat-conversation.is-active").HoverAsync();
                await page.WaitForTimeoutAsync(300);
                await shots.DetailAsync(page, variant, "chat/sidebar", "[data-testid=chat-conversations]", await PresentAsync(page, new Regions
                {
                    { "new", "[data-testid=chat-new]" },
                    { "search", ".ci-chat-search" },
                    { "group", ".ci-chat-sidebar-title" },
                    { "conversation", ".ci-chat-conversation.is-active" },
                    { "actions", ".ci-chat-conversation.is-active .ci-chat-conversation-actions" },
                    { "footer", ".ci-chat-sidebar-foot" },
                }, "[data-testid=chat-conversations]"));
            });

            await TryShotAsync("chat/answer", variant, async () =>
            {
                await GotoAsync(page, $"/chat/{conversations.Gin}");
                await page.Locator("[data-testid=chat-answer][data-status=complete]").First.WaitForAsync();
                // The answer is taller than the window and scrolls inside the chat: a tall window shows all of it.
                await page.SetViewportSizeAsync(DocsShots.ViewportWidth, 2600);
                await page.WaitForTimeoutAsync(800);
                await page.Locator("[data-testid=chat-sources-button]").First.ClickAsync();
                await page.WaitForTimeoutAsync(700);
                // The row of answer actions sits right under the source cards and over the metrics, its buttons side by side: for this
                // capture only, a little more space above it, so the numbers of Copy answer and Regenerate get their lines (removed after).
                await PageStyles.AddAsync(page, "/* docs-room */ [data-testid=chat-answer] *:has(> [data-testid=chat-copy-answer]) { margin-top: 30px !important; }");
                await page.WaitForTimeoutAsync(300);
                await shots.DetailAsync(page, variant, "chat/answer", "[data-testid=chat-answer]", await PresentAsync(page, new Regions
                {
                    { "head", ".ci-chat-msg-head" },
                    { "tools", "[data-testid=chat-tool-calls]" },
                    { "body", "[data-testid=chat-answer-body]" },
                    { "from", "[data-testid=chat-attribution-summary]" },
                    { "cards", "[data-testid=chat-source-cards]" },
                    { "sources", "[data-testid=chat-sources-button]" },
                    { "copy", "[data-testid=chat-copy-answer]" },
                    { "regenerate", "[data-testid=chat-regenerate]" },
                    // The pair of thumbs, marked at its last one: there is room after it.
                    { "feedback", "[data-testid=chat-feedback-down]" },
                    { "metrics", "[data-testid=chat-metrics]" },
                }, "[data-testid=chat-answer]"));
                await page.EvaluateAsync("() => document.querySelectorAll('style').forEach(s => { if (s.textContent.startsWith('/* docs-room */')) s.remove(); })");
                await page.SetViewportSizeAsync(DocsShots.ViewportWidth, DocsShots.ViewportHeight);
                await page.WaitForTimeoutAsync(500);
                // The first source card: its item is first in the list, under the group title and the budget (a citation in the text can
                // select a source far down the list, which differs from run to run).
                await page.Locator("[data-testid=chat-source-card]").First.ClickAsync();
                await page.Locator("[data-testid=chat-evidence] [data-testid=chat-sources]").WaitForAsync();
                await page.WaitForTimeoutAsync(600);
                try
                {
                    // Longer languages (German) push the second item below the window: grow it until the marked item is on the picture.
                    var second = page.Locator(".ci-chat-source-item.is-selected + .ci-chat-source-item");
                    if (await second.CountAsync() > 0 && await second.First.BoundingBoxAsync() is { } box && box.Y + box.Height + 16 > DocsShots.ViewportHeight)
                    {
                        await page.SetViewportSizeAsync(DocsShots.ViewportWidth, (int)Math.Ceiling(box.Y + box.Height) + 16);
                        await page.WaitForTimeoutAsync(400);
                    }
                    await shots.DetailAsync(page, variant, "chat/sources", "[data-testid=chat-evidence]", await PresentAsync(page, new Regions
                    {
                        { "group", ".ci-chat-source-group-title" },
                        { "budget", ".ci-budget" },
                        { "selected", ".ci-chat-source-item.is-selected" },
                        { "item", ".ci-chat-source-item.is-selected + .ci-chat-source-item" },
                    }, "[data-testid=chat-evidence]"));
                }
                finally
                {
                    await page.Keyboard.PressAsync("Escape");
                    await page.SetViewportSizeAsync(DocsShots.ViewportWidth, DocsShots.ViewportHeight);
                    await page.WaitForTimeoutAsync(400);
                }
            });

            await TryShotAsync("chat/composer", variant, async () =>
            {
                await shots.DetailAsync(page, variant, "chat/composer", "[data-testid=chat-composer]", await PresentAsync(page, new Regions
                {
                    { "modes", ".ci-chat-modes" },
                    { "scope", "[data-testid=chat-scope-toggle]" },
                    { "think", "[data-testid=chat-toggle-reasoning]" },
                    { "model", "[data-testid=chat-model-picker]" },
                    { "input", ".ci-chat-composer-box" },
                    { "send", "[data-testid=chat-send]" },
                    { "summary", "[data-testid=chat-composer-summary]" },
                    { "hint", ".ci-chat-composer-hint" },
                }, "[data-testid=chat-composer]"));
                await page.Locator("[data-testid=chat-scope-toggle]").ClickAsync();
                await page.Locator("[data-testid=chat-scope]").WaitForAsync();
                await page.WaitForTimeoutAsync(300);
                await shots.DetailAsync(page, variant, "chat/scope", "[data-testid=chat-scope]", await PresentAsync(page, new Regions
                {
                    { "mode", ".ci-segmented" },
                    { "project", "[data-testid=chat-scope-project]" },
                    { "done", "[data-testid=chat-scope-done]" },
                }, "[data-testid=chat-scope]"), pad: 12);
                await page.Locator("[data-testid=chat-scope-done]").ClickAsync();
                await page.Locator("[data-testid=chat-model]").ClickAsync();
                await page.Locator("[data-testid=chat-model-popover]").WaitForAsync();
                await page.WaitForTimeoutAsync(400);
                await shots.DetailAsync(page, variant, "chat/picker", "[data-testid=chat-model-popover]", await PresentAsync(page, new Regions
                {
                    { "default", "[data-testid=chat-model-option][data-default=true]" },
                    { "dot", "[data-testid=chat-model-option][data-default=true] [data-testid=chat-model-dot]" },
                    { "slots", "[data-testid=chat-model-option][data-default=true] [data-testid=chat-model-slots]" },
                    { "other", "[data-testid=chat-model-option][data-default=false]" },
                }, "[data-testid=chat-model-popover]"));
                await page.Keyboard.PressAsync("Escape");
                await page.WaitForTimeoutAsync(300);
                // chat/picker-vision: ChatPickerVisionShotsAsync, after the other chat captures.
                await page.Locator("[data-testid=chat-toggle-reasoning]").ClickAsync(new() { Force = true });
                await page.Locator("[data-testid=chat-think-hint]").WaitForAsync();
                await page.WaitForTimeoutAsync(300);
                await shots.DetailAsync(page, variant, "chat/think-hint", "[data-testid=chat-composer]", new Regions
                {
                    { "think", "[data-testid=chat-toggle-reasoning]" },
                    { "hint", "[data-testid=chat-think-hint]" },
                });
                await page.Locator("[data-testid=chat-toggle-reasoning]").ClickAsync(new() { Force = true });
            });

            // No plugin takes attachments here, so "Add image" names the plugin that is needed.
            await TryShotAsync("chat/attachment-plugin", variant, async () =>
            {
                await page.Locator("[data-testid=chat-add-image]").ClickAsync();
                await page.Locator("[data-testid=chat-attachment-plugin-dialog]").WaitForAsync();
                await page.WaitForTimeoutAsync(400);
                await shots.DetailAsync(page, variant, "chat/attachment-plugin", "[data-testid=chat-attachment-plugin-dialog]");
                await page.Keyboard.PressAsync("Escape");
                await page.WaitForTimeoutAsync(300);
            });

            await TryShotAsync("chat/options", variant, async () =>
            {
                await page.Locator("[data-testid=chat-options-toggle]").ClickAsync();
                await page.Locator("[data-testid=chat-options] [data-testid=chat-options-save]").WaitForAsync();
                await page.WaitForTimeoutAsync(400);
                await shots.DetailAsync(page, variant, "chat/options", "[data-testid=chat-options]");
                await page.Keyboard.PressAsync("Escape");
                await page.WaitForTimeoutAsync(300);
                await page.Locator("[data-testid=chat-memory-open]").ClickAsync();
                await page.Locator("[data-testid=chat-memory-drawer] [data-testid=chat-memory-conversation]").WaitForAsync();
                await page.WaitForTimeoutAsync(400);
                await shots.DetailAsync(page, variant, "chat/memory", "[data-testid=chat-memory-drawer]");
                await page.Keyboard.PressAsync("Escape");
            });

            await TryShotAsync("chat/consent", variant, async () =>
            {
                await GotoAsync(page, $"/chat/{conversations.Consent}");
                await page.Locator("[data-testid=chat-consent]").WaitForAsync();
                await SettleAsync(page, 500);
                await shots.DetailAsync(page, variant, "chat/consent", "[data-testid=chat-consent-card]", await PresentAsync(page, new Regions
                {
                    { "title", "[data-testid=chat-consent-title]" },
                    { "reason", "[data-testid=chat-consent-reason]" },
                    { "access", "[data-testid=chat-consent-access]" },
                    { "projects", "[data-testid=chat-consent-projects]" },
                    { "safe", "[data-testid=chat-consent-safe]" },
                    { "actions", ".ci-chat-consent-actions" },
                }, "[data-testid=chat-consent-card]"), pad: 20);
            });

            await TryShotAsync("chat/welcome", variant, async () =>
            {
                await GotoAsync(page, "/chat");
                await page.Locator("[data-testid=chat-welcome]").WaitForAsync();
                await SettleAsync(page, 500);
                var window = await FitScrollBoxesAsync(page, ".ci-chat-suggestions", "chat/welcome");
                await shots.PageAsync(page, variant, "chat/welcome", "/chat", await PresentAsync(page, new Regions
                {
                    { "modes", ".ci-chat-mode-cards" },
                    { "suggestions", ".ci-chat-suggestions" },
                    { "composer", "[data-testid=chat-composer]" },
                }));
                await RestoreWindowAsync(page, window);
            });

            await TryShotAsync("chat/welcome-documentation", variant, async () =>
            {
                await GotoAsync(page, "/chat");
                await page.Locator("[data-testid=chat-mode-card][data-mode=documentation]").ClickAsync();
                await page.Locator("[data-testid=chat-toggle-documentation][aria-pressed=true]").WaitForAsync();
                await SettleAsync(page, 500);
                var window = await FitScrollBoxesAsync(page, ".ci-chat-suggestions", "chat/welcome-documentation");
                await shots.PageAsync(page, variant, "chat/welcome-documentation", "/chat", await PresentAsync(page, new Regions
                {
                    { "modes", ".ci-chat-mode-cards" },
                    { "suggestions", ".ci-chat-suggestions" },
                    { "composer", "[data-testid=chat-composer]" },
                }));
                await RestoreWindowAsync(page, window);
            });

            // A question that waits for a free chat slot (two long answers take both slots of the default model), the conversation list
            // while answers run in the background, and the picker of a busy model.
            await TryShotAsync("chat/queued", variant, async () =>
            {
                // One chat at a time for the default model during this step: one long answer takes the slot, the next question waits.
                await SetParallelAsync(admin, scope, defaultRef, 1);
                var blocker = await context.NewPageAsync();
                try
                {
                    // Both conversations on the default model (new conversations would preselect the model chosen last).
                    var (blockerId, questionId) = await host.WithScopeAsync(async sp =>
                    {
                        var chat = sp.GetRequiredService<ChatService>();
                        var first = await chat.CreateAsync(scope, new CreateConversationRequest { Model = defaultRef, ProjectSearch = false }, CancellationToken.None);
                        var second = await chat.CreateAsync(scope, new CreateConversationRequest
                        {
                            Model = defaultRef, ScopeMode = ChatScopeModes.Project, ProjectIds = ["gin"], ProjectSearch = true,
                        }, CancellationToken.None);
                        return (first.Conversation.Id, second.Conversation.Id);
                    });
                    await GotoAsync(blocker, $"/chat/{blockerId}");
                    await blocker.GetByTestId("chat-input").FillAsync(
                        "Write a detailed, step-by-step explanation of how HTTP routers use radix trees, with examples. At least 800 words.");
                    await blocker.GetByTestId("chat-send").ClickAsync();
                    log($"    [{variant}] blocker sent");
                    if (!await WaitForAsync(admin, scope, defaultRef, s => s.Running >= 1, TimeSpan.FromSeconds(120)))
                        throw new InvalidOperationException("the first answer did not start");
                    await GotoAsync(page, $"/chat/{questionId}");
                    await page.GetByTestId("chat-input").FillAsync("Which HTTP methods does Gin's RouterGroup support? Cite the files.");
                    await page.GetByTestId("chat-send").ClickAsync();
                    log($"    [{variant}] question sent");
                    await page.Locator("[data-testid=chat-queue-hint]").WaitForAsync(new() { Timeout = 60_000 });
                    await page.WaitForTimeoutAsync(800);
                    await PageStyles.AddAsync(page, "* { caret-color: transparent !important; } [data-testid=resource-indicator] { visibility: hidden !important; }");
                    await shots.DetailAsync(page, variant, "chat/queued", ".ci-chat-answer.is-streaming", await PresentAsync(page, new Regions
                    {
                        { "phase", "[data-testid=chat-phase]" },
                        { "hint", "[data-testid=chat-queue-hint]" },
                    }, ".ci-chat-answer.is-streaming"), pad: 20);
                    await shots.DetailAsync(page, variant, "chat/stop", "[data-testid=chat-composer]", new Regions
                    {
                        { "stop", "[data-testid=chat-stop]" },
                        { "state", ".ci-chat-composer-foot" },
                    });
                    // Leave the conversations at once: both answers continue in the background and the list shows their states.
                    await GotoAsync(page, "/chat");
                    try { await page.Locator("[data-testid=chat-conversation][data-state]").First.WaitForAsync(new() { Timeout = 10_000 }); }
                    catch (TimeoutException) { log($"    [{variant}] no conversation state shown"); }
                    await page.WaitForTimeoutAsync(500);
                    await shots.DetailAsync(page, variant, "chat/background", "[data-testid=chat-conversations]", await PresentAsync(page, new Regions
                    {
                        { "answering", "[data-testid=chat-conversation][data-state=generating]" },
                        { "queued", "[data-testid=chat-conversation][data-state=queued]" },
                    }, "[data-testid=chat-conversations]"));
                    await page.Locator("[data-testid=chat-model]").ClickAsync();
                    await page.Locator("[data-testid=chat-model-popover]").WaitForAsync();
                    await page.WaitForTimeoutAsync(1500);
                    await shots.DetailAsync(page, variant, "chat/picker-busy", "[data-testid=chat-model-popover]", await PresentAsync(page, new Regions
                    {
                        { "busy", "[data-testid=chat-model-option][data-default=true]" },
                        { "free", "[data-testid=chat-model-suggestion]" },
                    }, "[data-testid=chat-model-popover]"));
                    await page.Keyboard.PressAsync("Escape");
                    await blocker.CloseAsync();
                    await WaitForAsync(admin, scope, defaultRef, s => s.Running == 0 && s.Queued == 0, TimeSpan.FromSeconds(300));
                    await GotoAsync(page, "/chat");
                    await page.WaitForTimeoutAsync(1500);
                    await shots.DetailAsync(page, variant, "chat/unseen", "[data-testid=chat-conversations]", await PresentAsync(page, new Regions
                    {
                        { "unseen", "[data-testid=chat-conversation][data-state=unseen]" },
                    }, "[data-testid=chat-conversations]"));
                }
                finally
                {
                    if (!blocker.IsClosed) await blocker.CloseAsync();
                    await SetParallelAsync(admin, scope, defaultRef, 2);
                }
            });
            await DeleteConversationsAsync(host, scope, keep);

            // A model that is not loaded while automatic loading is off: the failed answer and the models to switch to.
            if (secondRef is not null)
                await TryShotAsync("chat/model-issue", variant, async () =>
                {
                    await SetAutoLoadAsync(admin, scope, secondRef, false);
                    await admin.EjectAsync(scope, new EjectModelRequest(secondRef, Force: true));
                    await Task.Delay(1500);
                    var id = await host.WithScopeAsync(async sp => (await sp.GetRequiredService<ChatService>().CreateAsync(scope,
                        new CreateConversationRequest { Model = secondRef, ProjectSearch = false }, CancellationToken.None)).Conversation.Id);
                    await GotoAsync(page, $"/chat/{id}");
                    await page.GetByTestId("chat-input").FillAsync("Hello! What can you do?");
                    await page.GetByTestId("chat-send").ClickAsync();
                    await page.Locator("[data-testid=chat-model-issue]").WaitForAsync(new() { Timeout = 60_000 });
                    await page.WaitForTimeoutAsync(600);
                    await shots.DetailAsync(page, variant, "chat/model-issue", "[data-testid=chat-log]", await PresentAsync(page, new Regions
                    {
                        { "status", "[data-testid=chat-answer] .ci-chat-msg-head" },
                        { "error", "[data-testid=chat-answer-error]" },
                        { "issue", "[data-testid=chat-model-issue] .ci-chat-issue-head" },
                        { "alternative", "[data-testid=chat-model-alternative]" },
                        { "admin", "[data-testid=chat-issue-admin]" },
                    }, "[data-testid=chat-log]"), focus: true);
                });
            if (secondRef is not null)
            {
                await SetAutoLoadAsync(admin, scope, secondRef, null);
                try { await admin.LoadAsync(scope, secondRef, CancellationToken.None); }
                catch (Exception ex) { log($"    reloading {secondRef}: {ex.Message}"); }
            }

            // A question about the dashboard: answered from the product documentation, with links to its pages.
            await TryShotAsync("chat/documentation", variant, async () =>
            {
                var id = await host.WithScopeAsync(async sp => (await sp.GetRequiredService<ChatService>().CreateAsync(scope,
                    new CreateConversationRequest { ProjectSearch = false }, CancellationToken.None)).Conversation.Id);
                await GotoAsync(page, $"/chat/{id}");
                await page.GetByTestId("chat-input").FillAsync("How do I add a project in the dashboard?");
                await page.GetByTestId("chat-send").ClickAsync();
                await page.Locator("[data-testid=chat-answer][data-status=complete]").Last.WaitForAsync(new() { Timeout = (CaptureGenerationSeconds + 60) * 1000 });
                await page.WaitForTimeoutAsync(800);
                // The chat scrolls to the end of a new answer: in a long one (French) the tool calls at its top leave the chat's scroll box.
                var window = await FitScrollBoxesAsync(page, "[data-testid=chat-answer]", "chat/documentation");
                await shots.DetailAsync(page, variant, "chat/documentation", "[data-testid=chat-answer]", await PresentAsync(page, new Regions
                {
                    { "tools", "[data-testid=chat-tool-calls]" },
                    { "from", "[data-testid=chat-attribution-summary]" },
                    { "pages", "[data-ui-id='chat.log.answer.documentation']" },
                }, "[data-testid=chat-answer]"));
                await RestoreWindowAsync(page, window);
            });
            await DeleteConversationsAsync(host, scope, keep);
        }
        await ChatPickerVisionShotsAsync(browser, host, admin, scope, state, conversations.Gin);
    }

    /// <summary>
    /// The picker filtered to models that read images: the filter is offered only when an activated model accepts images (a local model with
    /// its projector file next to it, or an endpoint model whose metadata says so); a model without that capability is never shown as one. The
    /// capture uses a stand-in that declares the capability itself: an OpenAI-compatible endpoint on this machine whose model metadata lists
    /// image input (<see cref="DocsVisionEndpoint"/>). A pass of its own after the other chat captures: the endpoint is enabled and its model
    /// activated for this pass only, then the chat settings are restored, so every other screenshot shows the chat without it.
    /// </summary>
    private async Task ChatPickerVisionShotsAsync(IBrowser browser, DemoHost host, ChatAdministrationService admin, AccessScope scope, string state, Guid conversation)
    {
        const string name = "chat/picker-vision";
        if (!shots.Wanted(name)) return;
        await using var endpoint = await DocsVisionEndpoint.StartAsync();
        var previous = (await admin.GetOverviewAsync(scope, CancellationToken.None)).Settings;
        await admin.SaveSettingsAsync(scope, new SaveChatSettingsRequest { Settings = endpoint.Offer(previous) }, CancellationToken.None);
        try
        {
            foreach (var variant in DocsVariant.All.Where(v => v.Takes(name)))
            {
                await using var context = await NewContextAsync(browser, host, variant, state);
                var page = await context.NewPageAsync();
                await TryShotAsync(name, variant, async () =>
                {
                    await GotoAsync(page, $"/chat/{conversation}");
                    await page.Locator("[data-testid=chat-model]").ClickAsync();
                    await page.Locator("[data-testid=chat-model-popover]").WaitForAsync();
                    var filter = page.Locator("[data-testid=chat-model-filter-vision]");
                    await filter.WaitForAsync(new() { Timeout = 30_000 });
                    await filter.ClickAsync();
                    await page.Locator($"[data-testid=chat-model-option][data-ref='{DocsVisionEndpoint.ModelRef}'] [data-testid=model-capability-vision]").WaitForAsync();
                    await page.WaitForTimeoutAsync(300);
                    await shots.DetailAsync(page, variant, name, "[data-testid=chat-model-popover]", await PresentAsync(page, new Regions
                    {
                        { "filter", "[data-testid=chat-model-filter-vision]" },
                        { "icon", "[data-testid=chat-model-option] [data-testid=model-capability-vision]" },
                    }, "[data-testid=chat-model-popover]"));
                }, required: true);
            }
        }
        finally
        {
            await admin.SaveSettingsAsync(scope, new SaveChatSettingsRequest { Settings = previous }, CancellationToken.None);
        }
    }

    private static async Task SetParallelAsync(ChatAdministrationService admin, AccessScope scope, string model, int parallel)
    {
        var settings = (await admin.GetOverviewAsync(scope, CancellationToken.None)).Settings;
        var overrides = new Dictionary<string, ModelRuntimeOverride>(settings.Runtime.Models, StringComparer.Ordinal);
        overrides[model] = (overrides.GetValueOrDefault(model) ?? new ModelRuntimeOverride()) with { MaxParallelChats = parallel };
        await admin.SaveSettingsAsync(scope, new SaveChatSettingsRequest { Settings = settings with { Runtime = settings.Runtime with { Models = overrides } } },
            CancellationToken.None);
    }

    private static async Task SetAutoLoadAsync(ChatAdministrationService admin, AccessScope scope, string model, bool? autoLoad)
    {
        var settings = (await admin.GetOverviewAsync(scope, CancellationToken.None)).Settings;
        var overrides = new Dictionary<string, ModelRuntimeOverride>(settings.Runtime.Models, StringComparer.Ordinal);
        overrides[model] = (overrides.GetValueOrDefault(model) ?? new ModelRuntimeOverride()) with { AutoLoad = autoLoad };
        await admin.SaveSettingsAsync(scope, new SaveChatSettingsRequest { Settings = settings with { Runtime = settings.Runtime with { Models = overrides } } },
            CancellationToken.None);
    }

    private static Task DeleteConversationsAsync(DemoHost host, AccessScope scope, IReadOnlySet<Guid> keep) => host.WithScopeAsync(async sp =>
    {
        // New conversations follow the default model again (asking with another model makes it the preselected one).
        var db = sp.GetRequiredService<ContextIndex.Modules.Chat.Conversations.IChatDb>();
        if (await db.ChatUserSettings.FirstOrDefaultAsync(u => u.UserId == scope.UserId) is { } user)
        {
            user.LastModel = null;
            await db.SaveChangesAsync();
        }
        var chat = sp.GetRequiredService<ChatService>();
        foreach (var conversation in await chat.ListAsync(scope, CancellationToken.None))
            if (!keep.Contains(conversation.Id))
                try { await chat.DeleteAsync(scope, conversation.Id, CancellationToken.None); }
                catch (InvalidOperationException) { }
    });

    // ------------------------------------------------------------------ release notes, support

    private async Task ReleaseNotesShotsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/release-notes");
        await page.Locator("[data-testid=rn-installed]").WaitForAsync();
        await SettleAsync(page, 500);
        await shots.PageAsync(page, variant, "release-notes/page", "/release-notes", await PresentAsync(page, new Regions
        {
            { "installed", "[data-testid=rn-installed]" },
            { "github", "[data-ui-id='release-notes.installed.github']" },
            { "all-release-notes", "[data-ui-id='release-notes.installed.all-release-notes']" },
            { "search", "[data-testid=rn-search]" },
            { "filters", "[data-testid=rn-filters]" },
            { "release", "[data-testid=rn-release]" },
        }), until: "[data-testid=rn-release]", below: 40, fade: true);
    }

    private async Task SupportShotsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/support");
        await page.Locator("[data-testid=support-page]").WaitForAsync();
        await SettleAsync(page, 800);
        await shots.PageAsync(page, variant, "support/page", "/support", await PresentAsync(page, new Regions
        {
            // The channels as shipped: Buy Me a Coffee and Stripe as QR cards, GitHub Sponsors as a button (PayPal is empty by default).
            { "qr", "[data-testid=support-qr-channels]" },
            { "direct", "[data-testid=support-direct]" },
            { "note", ".ci-support-ways > p" },
            { "sponsors", "[data-testid=support-sponsors]" },
        }));
    }
}
