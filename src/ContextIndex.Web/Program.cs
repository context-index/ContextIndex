using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using ContextIndex.Application;
using ContextIndex.Infrastructure;
using ContextIndex.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls(builder.Configuration["Urls"] ?? "http://127.0.0.1:5184");
var dataPath = Path.GetFullPath(builder.Configuration["DataDirectory"] ?? "./data");
Directory.CreateDirectory(dataPath);
var initialStorage = Environment.GetEnvironmentVariable("CONTEXTINDEX_STORAGE")
    ?? StorageConfiguration.Read(dataPath).Provider;
builder.Services.AddContextIndex(Path.Combine(dataPath, "contextindex.db"), initialStorage);
builder.Services.AddSingleton(new ProjectRegistry(Path.Combine(dataPath, "projects.json")));
builder.Services.AddSingleton(new LocalAccounts(Path.Combine(dataPath, "admin.json")));
builder.Services.AddSingleton<IndexCoordinator>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<IndexCoordinator>());
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "ContextIndex.Session";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = false;
        o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
    });
// External OIDC is optional: local-only installations work with cookies and no identity server.
var oidcAuthority = Environment.GetEnvironmentVariable("CONTEXTINDEX_OIDC_AUTHORITY");
var oidcClientId = Environment.GetEnvironmentVariable("CONTEXTINDEX_OIDC_CLIENT_ID");
var oidcConfigured = !string.IsNullOrWhiteSpace(oidcAuthority) && !string.IsNullOrWhiteSpace(oidcClientId);
if (oidcConfigured)
{
    if (!Uri.TryCreate(oidcAuthority, UriKind.Absolute, out var authority) || authority.Scheme != "https")
        throw new InvalidOperationException("OIDC authority must use HTTPS.");
    builder.Services.AddAuthentication().AddOpenIdConnect(OpenIdConnectDefaults.AuthenticationScheme, o =>
    {
        o.Authority = oidcAuthority;
        o.ClientId = oidcClientId;
        o.ClientSecret = Environment.GetEnvironmentVariable("CONTEXTINDEX_OIDC_CLIENT_SECRET");
        o.ResponseType = "code";
        o.UsePkce = true;
        o.SaveTokens = false;
        o.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        o.CallbackPath = "/signin-oidc";
        o.RequireHttpsMetadata = true;
        // Fail closed: SSO users are not automatically workspace administrators.
        // Explicitly allow provider subject IDs before accepting external identities.
        o.Events.OnTokenValidated = context =>
        {
            var allowed = (Environment.GetEnvironmentVariable("CONTEXTINDEX_OIDC_ALLOWED_SUBJECTS") ?? "")
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var subject = context.Principal?.FindFirst("sub")?.Value
                ?? context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(subject) || !allowed.Contains(subject, StringComparer.Ordinal))
                context.Fail("This SSO identity has not been approved for ContextIndex.");
            return Task.CompletedTask;
        };
    });
}
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(5),
            QueueLimit = 0, AutoReplenishment = true }));
});
var app = builder.Build();
await app.Services.GetRequiredService<IKnowledgeStore>().InitializeAsync();
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; object-src 'none'; frame-ancestors 'none'; base-uri 'none'";
    if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.Headers["Cache-Control"] = "no-store";
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
// API-key auth is optional, only for developer clients accessing the protected HTTP API.
// Stdio MCP is local and does not use this credential. For remote HTTP, HTTPS is mandatory.
app.Use(async (ctx, next) =>
{
    var key = app.Configuration["CONTEXTINDEX_API_KEY"] ?? Environment.GetEnvironmentVariable("CONTEXTINDEX_API_KEY");
    var provided = ctx.Request.Headers["X-ContextIndex-Key"].ToString();
    if (ctx.User.Identity?.IsAuthenticated != true && !string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(provided)
        && (ctx.Request.IsHttps || ctx.Connection.RemoteIpAddress is { } address && System.Net.IPAddress.IsLoopback(address)))
    {
        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        var actual = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
        if (CryptographicOperations.FixedTimeEquals(expected, actual))
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "api-client")], "ApiKey"));
    }
    await next();
});
app.UseAuthorization();
app.MapGet("/api/health", () => Results.Ok(new { status = "ok", product = "ContextIndex" }));
app.MapGet("/api/session", (HttpContext ctx, LocalAccounts accounts) => Results.Ok(new
{
    configured = accounts.Exists,
    authenticated = ctx.User.Identity?.IsAuthenticated == true,
    loopback = IsLoopback(ctx)
}));
app.MapPost("/api/setup", async (PasswordRequest request, HttpContext ctx, LocalAccounts accounts, CancellationToken ct) =>
{
    if (!IsLoopback(ctx)) return Results.StatusCode(403);
    if (!CheckOrigin(ctx)) return Results.StatusCode(403);
    if (accounts.Exists) return Results.Conflict(new { error = "Administrator already configured." });
    if (request.Password is null || request.Password.Length < 12) return Results.BadRequest(new { error = "Minimum password length is 12." });
    var created = await accounts.CreateFirstAsync(request.Password, ct);
    if (!created) return Results.Conflict();
    await SignIn(ctx);
    return Results.Ok(new { configured = true });
}).RequireRateLimiting("auth");
app.MapPost("/api/login", async (PasswordRequest request, HttpContext ctx, LocalAccounts accounts, CancellationToken ct) =>
{
    if (!CheckOrigin(ctx)) return Results.StatusCode(403);
    if (request.Password is null || !await accounts.VerifyAsync(request.Password, ct))
    {
        await Task.Delay(400, ct);
        return Results.Unauthorized();
    }
    await SignIn(ctx);
    return Results.Ok(new { authenticated = true });
}).RequireRateLimiting("auth");
app.MapGet("/api/oidc/status", () => Results.Ok(new { enabled = oidcConfigured }));
app.MapGet("/api/oidc/login", () =>
{
    if (!oidcConfigured) return (IResult)Results.NotFound();
    return Results.Challenge(new Microsoft.AspNetCore.Authentication.AuthenticationProperties { RedirectUri = "/" },
        [OpenIdConnectDefaults.AuthenticationScheme]);
});
app.MapPost("/api/logout", async (HttpContext ctx) =>
{
    if (!CheckOrigin(ctx)) return Results.StatusCode(403);
    await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Ok();
}).RequireAuthorization();

var api = app.MapGroup("/api").RequireAuthorization();
api.AddEndpointFilter(async (context, next) =>
{
    // API keys are intended for developer read-only retrieval, never administration.
    // In particular, possession of a key must NOT grant access to project registration,
    // folder paths, storage configuration, or indexing commands.
    if (context.HttpContext.User.Identity?.AuthenticationType == "ApiKey")
    {
        var path = context.HttpContext.Request.Path.Value ?? "";
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "/api/search", "/api/document", "/api/entities", "/api/relations",
            "/api/impact", "/api/impact/mermaid", "/api/hierarchy",
            "/api/stats/projects", "/api/openapi.json"
        };
        if (context.HttpContext.Request.Method != "GET" || !allowed.Contains(path))
            return Results.StatusCode(StatusCodes.Status403Forbidden);
    }
    if (context.HttpContext.Request.Method is "POST" or "PUT" or "PATCH" or "DELETE"
        && !CheckOrigin(context.HttpContext)) return Results.StatusCode(403);
    return await next(context);
});
api.MapGet("/settings/storage", () => Results.Ok(new {
    provider = initialStorage,
    postgresConfigured = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CONTEXTINDEX_POSTGRES_CONNECTION")),
    available = new[] { "sqlite", "postgres" },
    requiresRestart = true
}));
api.MapPut("/settings/storage", (StorageSelection selection) =>
{
    try
    {
        StorageConfiguration.Validate(selection.Provider);
        if (selection.Provider == "postgres" && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CONTEXTINDEX_POSTGRES_CONNECTION")))
            return Results.BadRequest(new { error = "Set CONTEXTINDEX_POSTGRES_CONNECTION on the server before selecting PostgreSQL." });
        StorageConfiguration.Save(dataPath, selection.Provider);
        return Results.Ok(new { selected = selection.Provider, active = initialStorage, restartRequired = selection.Provider != initialStorage,
            note = "Existing index contents are not migrated. Reindex source folders after switching." });
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
api.MapGet("/stats", async (IKnowledgeStore db, ProjectRegistry projects, IndexCoordinator jobs, CancellationToken ct) =>
{
    var state = await projects.ReadAsync(ct);
    return Results.Ok(new { documents = await db.DocumentCountAsync(ct), projects = state.Projects.Count,
        folders = state.Projects.Sum(x => x.Folders.Count), indexing = jobs.Snapshot });
});
api.MapGet("/stats/projects", async (IKnowledgeStore db, CancellationToken ct) =>
    Results.Ok(db is IIndexStatistics stats ? await stats.ReadProjectStatisticsAsync(ct) : []));
api.MapGet("/search", async (string q, string? project, bool? allProjects, int? limit, string? mode,
    IKnowledgeStore db, ProjectRegistry registry, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(q)) return Results.BadRequest(new { error = "Query is required." });
    if (string.IsNullOrWhiteSpace(project) && allProjects != true)
        return Results.BadRequest(new { error = "Specify project or explicitly set allProjects=true." });
    if (mode is not null && mode is not ("keyword" or "semantic" or "hybrid"))
        return Results.BadRequest(new { error = "mode must be keyword, semantic or hybrid" });
    var selected = mode ?? "hybrid";
    var count = Math.Clamp(limit ?? 10, 1, 50);
    Task<IReadOnlyList<ContextIndex.Domain.SearchHit>> Search(string? scope, int max) => db is ISearchModeStore capable
        ? capable.SearchWithModeAsync(q, scope, max, selected, ct) : db.SearchAsync(q, scope, max, ct);
    var primary = await Search(project, count);
    if (allProjects == true || string.IsNullOrWhiteSpace(project) || primary.Count >= count)
        return Results.Ok(primary);
    var state = await registry.ReadAsync(ct);
    var related = state.Projects.FirstOrDefault(p => p.Id == project)?.RelatedProjects ?? [];
    var results = primary.ToList();
    foreach (var link in related.Distinct(StringComparer.Ordinal).Take(20))
    {
        if (!state.Projects.Any(p => p.Id == link && p.Enabled)) continue;
        var additional = await Search(link, count - results.Count);
        results.AddRange(additional.Select(x => x with { Source = "related:" + x.Source }));
        if (results.Count >= count) break;
    }
    return Results.Ok(results);
});
api.MapGet("/hierarchy", async (string project, IKnowledgeStore db, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(project)) return Results.BadRequest(new { error = "project required" });
    if (db is not IHierarchyStore hierarchy) return Results.Problem("Hierarchy adapter unavailable", statusCode: 501);
    return Results.Ok(DocumentationHierarchy.Build(await hierarchy.ListHierarchyAsync(project, ct)));
});
api.MapGet("/document", async (string id, int? start, int? end, IKnowledgeStore db, CancellationToken ct) =>
{
    var doc = await db.FindDocumentAsync(id, ct);
    if (doc is null) return Results.NotFound();
    var lines = doc.Content.Replace("\r\n", "\n").Split('\n');
    var from = Math.Clamp(start ?? 1, 1, lines.Length);
    var to = Math.Clamp(end ?? Math.Min(from + 44, lines.Length), from, lines.Length);
    return Results.Ok(new { doc.Id, doc.ProjectId, doc.Path, doc.Title, startLine = from,
        endLine = to, content = string.Join('\n', lines[(from - 1)..to]) });
});
api.MapGet("/entities", async (string name, string? project, IKnowledgeStore db, CancellationToken ct) =>
    Results.Ok(await db.FindEntitiesAsync(name, project, ct)));
api.MapGet("/relations", async (string entityId, IKnowledgeStore db, CancellationToken ct) =>
    Results.Ok(await db.FindRelationsAsync(entityId, ct)));
api.MapGet("/impact", async (string entityId, int? depth, bool? includeCandidates, int? limit,
    RelationExplorer explorer, CancellationToken ct) =>
{
    try { return Results.Ok(await explorer.TraceAsync(entityId, depth ?? 2, includeCandidates ?? false, limit ?? 20, ct)); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
api.MapGet("/projects/{id}/git", async (string id, ProjectRegistry registry, CancellationToken ct) =>
{
    var state = await registry.ReadAsync(ct);
    var project = state.Projects.FirstOrDefault(p => p.Id == id);
    if (project is null) return Results.NotFound();
    var snapshots = new List<GitSnapshot>();
    foreach (var folder in project.Folders.Where(x => x.Enabled))
        snapshots.Add(await GitInspector.InspectAsync(folder.Path, ct));
    return Results.Ok(new { projectId = id, repositories = snapshots });
});
api.MapGet("/reports/summary.pdf", async (IKnowledgeStore db, ProjectRegistry registry, CancellationToken ct) =>
{
    var state = await registry.ReadAsync(ct);
    var count = await db.DocumentCountAsync(ct);
    var rows = new List<string> { $"Indexed documents: {count}", $"Projects: {state.Projects.Count}", "" };
    rows.AddRange(state.Projects.Select(p => $"{p.Name} | {p.Folders.Count} folders | {(p.Enabled ? "Enabled" : "Disabled")}"));
    return Results.File(PdfSummary.Create("ContextIndex", rows), "application/pdf", "ContextIndex-summary.pdf");
});
api.MapGet("/impact/mermaid", async (string entityId, int? depth, bool? includeCandidates, int? limit,
    RelationExplorer explorer, CancellationToken ct) =>
{
    try
    {
        var graph=await explorer.TraceAsync(entityId, depth ?? 2, includeCandidates ?? false, limit ?? 20, ct);
        return Results.Text(RelationDiagramFormatter.ToMermaid(graph),"text/plain; charset=utf-8");
    }
    catch (ArgumentException ex) { return Results.BadRequest(new {error=ex.Message}); }
});
api.MapGet("/projects", async (ProjectRegistry registry, CancellationToken ct) =>
    Results.Ok(await registry.ReadAsync(ct)));
api.MapPost("/projects", async (ManagedProject project, ProjectRegistry registry, CancellationToken ct) =>
{
    try
    {
        ProjectRegistry.ValidateId(project.Id);
        if (string.IsNullOrWhiteSpace(project.Name) || project.Name.Length > 120) return Results.BadRequest(new { error = "Invalid project name" });
        if (project.Folders is null || project.Folders.Count > 64) return Results.BadRequest(new { error = "Invalid folder count" });
        if (project.RelatedProjects is { Count: > 20 }) return Results.BadRequest(new { error = "Too many related projects" });
        foreach (var linkedId in project.RelatedProjects ?? []) ProjectRegistry.ValidateId(linkedId);
        var folders = project.Folders.Select(ProjectRegistry.ValidateFolder).ToList();
        if (folders.Select(f => f.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != folders.Count)
            return Results.BadRequest(new { error = "Folder IDs must be unique per project" });
        await registry.UpdateAsync(state =>
        {
            if (state.Projects.Any(p => p.Id.Equals(project.Id, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Project ID already exists.");
            state.Projects.Add(project with { Folders = folders });
            return state;
        }, ct);
        return Results.Created($"/api/projects/{Uri.EscapeDataString(project.Id)}", new { project.Id });
    }
    catch (Exception ex) when (ex is ArgumentException or DirectoryNotFoundException or InvalidOperationException)
    { return Results.BadRequest(new { error = ex.Message }); }
});
api.MapPut("/projects/{id}", async (string id, ManagedProject project, ProjectRegistry registry, CancellationToken ct) =>
{
    try
    {
        ProjectRegistry.ValidateId(id);
        if (!id.Equals(project.Id, StringComparison.Ordinal)) return Results.BadRequest(new { error = "Project ID cannot change" });
        if (string.IsNullOrWhiteSpace(project.Name) || project.Name.Length > 120 || project.Folders is null || project.Folders.Count > 64)
            return Results.BadRequest(new { error = "Invalid name or folder count" });
        var folders = project.Folders.Select(ProjectRegistry.ValidateFolder).ToList();
        if (project.RelatedProjects is { Count: > 20 }) return Results.BadRequest(new { error = "Too many related projects" });
        foreach (var linkedId in project.RelatedProjects ?? []) ProjectRegistry.ValidateId(linkedId);
        if (folders.Select(f => f.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != folders.Count)
            return Results.BadRequest(new { error = "Duplicate folder ID" });
        var found = false;
        await registry.UpdateAsync(state =>
        {
            var idx = state.Projects.FindIndex(p => p.Id == id);
            if (idx < 0) return state;
            found = true; state.Projects[idx] = project with { Folders = folders }; return state;
        }, ct);
        return found ? Results.Ok() : Results.NotFound();
    }
    catch (Exception ex) when (ex is ArgumentException or DirectoryNotFoundException)
    { return Results.BadRequest(new { error = ex.Message }); }
});
api.MapDelete("/projects/{id}", async (string id, ProjectRegistry registry, CancellationToken ct) =>
{
    // Does not delete original files or existing index entries.
    var removed = false;
    await registry.UpdateAsync(state => { removed = state.Projects.RemoveAll(p => p.Id == id) > 0; return state; }, ct);
    return removed ? Results.Ok(new { removed = id, sourceFilesUntouched = true }) : Results.NotFound();
});
api.MapPut("/settings", async (RegistrySettings settings, ProjectRegistry registry, CancellationToken ct) =>
{
    try
    {
        var valid = ProjectRegistry.ValidateSettings(settings);
        await registry.UpdateAsync(state => state with { Settings = valid }, ct);
        return Results.Ok(valid);
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
api.MapPost("/index", async (IndexRequest? request, IndexCoordinator jobs, CancellationToken ct) =>
{
    try { return Results.Ok(await jobs.RunAsync(request?.ProjectId, ct)); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
    catch (KeyNotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
});
api.MapGet("/openapi.json", (IWebHostEnvironment env) =>
    Results.File(Path.Combine(env.ContentRootPath, "api", "openapi.json"), "application/json"));
api.MapGet("/reports/summary.html", async (IKnowledgeStore db, ProjectRegistry registry, CancellationToken ct) =>
{
    var state = await registry.ReadAsync(ct);
    var count = await db.DocumentCountAsync(ct);
    var rows = string.Join("", state.Projects.Select(p => $"<tr><td>{System.Net.WebUtility.HtmlEncode(p.Name)}</td><td>{p.Folders.Count}</td><td>{(p.Enabled ? "Active" : "Paused")}</td></tr>"));
    var html = $"<!doctype html><html lang='en'><meta charset='utf-8'><title>ContextIndex report</title><style>body{{font:16px system-ui;max-width:900px;margin:50px auto;color:#182c43}}table{{width:100%;border-collapse:collapse}}td,th{{border-bottom:1px solid #ddd;padding:12px;text-align:left}}</style><h1>ContextIndex</h1><p>Knowledge index report · {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm} UTC</p><h2>{count} indexed documents · {state.Projects.Count} projects</h2><table><tr><th>Project</th><th>Folders</th><th>Status</th></tr>{rows}</table></html>";
    return Results.Content(html, "text/html");
});
app.Run();

static bool IsLoopback(HttpContext ctx) => ctx.Connection.RemoteIpAddress is { } ip && System.Net.IPAddress.IsLoopback(ip);
static bool CheckOrigin(HttpContext ctx)
{
    if (!ctx.Request.Headers.TryGetValue("Origin", out var origins))
    {
        // Permit API-key clients without Origin. Cookie-authenticated browser mutations must have an Origin.
        return ctx.User.Identity?.AuthenticationType == "ApiKey";
    }
    if (!Uri.TryCreate(origins.ToString(), UriKind.Absolute, out var origin)) return false;
    return string.Equals(origin.Host, ctx.Request.Host.Host, StringComparison.OrdinalIgnoreCase)
        && origin.Port == (ctx.Request.Host.Port ?? (ctx.Request.IsHttps ? 443 : 80))
        && origin.Scheme == ctx.Request.Scheme;
}
static async Task SignIn(HttpContext ctx)
{
    var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "local-admin"),
        new Claim(ClaimTypes.Name, "Administrator")], CookieAuthenticationDefaults.AuthenticationScheme));
    await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
}
public sealed record PasswordRequest(string? Password);
public sealed record IndexRequest(string? ProjectId);
