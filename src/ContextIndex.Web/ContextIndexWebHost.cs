// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using ContextIndex.Analyzers;
using ContextIndex.Api;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Hosting;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Infrastructure.Updates;
using ContextIndex.Mcp;
using ContextIndex.Modules.Identity;
using ContextIndex.Web.Components;
using ContextIndex.Web.Localization;
using ContextIndex.Web.Security;
using ContextIndex.Web.Security.OAuth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scalar.AspNetCore;

namespace ContextIndex.Web;

/// <summary>Composition root of the web host (also used by integration tests).</summary>
public static class ContextIndexWebHost
{
    public const string SmartScheme = "ContextIndex";

    /// <summary>
    /// The log levels of appsettings.json, also applied when that file is not loaded: the content root is the working
    /// directory, so "dotnet path/to/ContextIndex.Web.dll" started from another folder runs without it. Every EF Core
    /// command and every request was then logged at Information, and under load request threads queued behind the
    /// console logger (a quarter of all request time in a 20-user load test on a large index).
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string?> DefaultLogLevels = new Dictionary<string, string?>
    {
        ["Logging:LogLevel:Default"] = "Information",
        ["Logging:LogLevel:Microsoft.AspNetCore"] = "Warning",
        ["Logging:LogLevel:Microsoft.EntityFrameworkCore"] = "Warning",
    };

    /// <summary>Adds <see cref="DefaultLogLevels"/> as the lowest-precedence source (appsettings.json, environment variables and the command line override them).</summary>
    internal static void ApplyDefaultLogLevels(ConfigurationManager configuration) =>
        configuration.Sources.Insert(0, new MemoryConfigurationSource { InitialData = DefaultLogLevels });

    /// <summary>
    /// The application folder when the host runs as a Windows service (its working directory is C:\Windows\System32) or is started
    /// from another working directory (scheduled task, "dotnet path/to/ContextIndex.Web.dll" from elsewhere); otherwise ASP.NET Core's
    /// default (the working directory). Without this, appsettings.json and the static web assets of the application folder were
    /// silently ignored. An explicit content root (--contentRoot, ASPNETCORE_CONTENTROOT, DOTNET_CONTENTROOT) always wins.
    /// </summary>
    internal static string? DefaultContentRoot(string[] args, bool windowsService = false)
    {
        if (args.Any(a => a.StartsWith("--contentRoot", StringComparison.OrdinalIgnoreCase))
            || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_CONTENTROOT"))
            || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOTNET_CONTENTROOT")))
            return null;
        if (windowsService) return AppContext.BaseDirectory;
        if (File.Exists(Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json"))) return null;
        var appFolder = AppContext.BaseDirectory;
        return File.Exists(Path.Combine(appFolder, "appsettings.json")) ? appFolder : null;
    }

    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        Core.Text.RegexDefaults.Apply();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = DefaultContentRoot(args, ServiceHosting.RunsAsWindowsService()) });
        ApplyDefaultLogLevels(builder.Configuration);
        // Windows service and systemd lifetimes: no-ops in console runs, Docker, on macOS and in test hosts.
        ServiceHosting.AddServiceLifetimes(builder);
        configure?.Invoke(builder);
        using var startupLoggerFactory = LoggerFactory.Create(b => b.AddConsole(ServiceHosting.ConfigureStartupConsole));
        var startupLogger = startupLoggerFactory.CreateLogger("ContextIndex.Startup");
        IReadOnlyList<IDatabaseProviderModule> providers = DatabaseProviders.All;
        var composition = builder.Services.AddContextIndex(builder.Configuration, providers, ContextIndexHostKind.Web, startupLogger, builder.Environment.EnvironmentName);
        var options = composition.Options;
        builder.Services.AddSingleton(new DataDirectoryOrigin(
            ServiceDefinition.DataDirectoryConfigured(options.DataDirectory, Environment.GetEnvironmentVariable("CONTEXTINDEX_DATA")),
            ServiceDefinition.ContainsInstallation(composition.Paths.DataDirectory)));
        builder.Services.AddBuiltInAnalyzers();
        // Local GGUF chat models (llama.cpp): registered here, loaded only for the first generation of an enabled chat.
        builder.Services.AddLlamaCppChat();
        builder.Services.AddHttpContextAccessor();
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
            o.SerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
        });

        builder.Services.AddContextIndexDataProtection(composition.Paths.KeysDirectory, options);

        // ---------------------------------------------------------------- identity & authentication
        builder.Services.AddIdentity<ApplicationUser, IdentityRole>(o =>
            {
                AccountPolicy.Apply(o);
                o.User.RequireUniqueEmail = false;
                o.SignIn.RequireConfirmedAccount = false;
            })
            .AddEntityFrameworkStores<ContextIndexDbContext>()
            .AddDefaultTokenProviders();
        // Password reset links by e-mail are valid 30 minutes (and once: the reset changes the security stamp they are bound to).
        // Passkeys (docs/SECURITY.md, "Passkeys"): relying party id and origins from ContextIndex:Passkeys or the public address.
        builder.Services.Configure<IdentityPasskeyOptions>(o => PasskeyEnvironment.Configure(o, options));
        builder.Services.AddSingleton<PasskeyCeremonies>();
        // Sign-in links by e-mail are sent in the background (the answer of the request never depends on the account).
        builder.Services.AddHostedService<ContextIndex.Modules.Identity.SignIn.SignInLinkWorker>();
        builder.Services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = ContextIndex.Modules.Notifications.PasswordResetMailer.LinkLifetime);
        builder.Services.ConfigureApplicationCookie(o =>
        {
            o.Cookie.Name = "ContextIndex.Auth";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Lax;
            o.Cookie.SecurePolicy = options.DeploymentMode == DeploymentMode.Central && !options.AllowInsecureHttp
                ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
            o.ExpireTimeSpan = TimeSpan.FromHours(8);
            o.SlidingExpiration = true;
            o.LoginPath = "/account/login";
            o.LogoutPath = "/account/logout";
            o.AccessDeniedPath = "/account/denied";
            o.Events.OnRedirectToLogin = context => ApiAwareRedirect(context, StatusCodes.Status401Unauthorized);
            // External sessions end after their absolute lifetime (ContextIndex:Oidc:MaxSessionLifetime), then the security stamp check.
            o.Events.OnValidatePrincipal = SessionSecurity.ValidateCookieAsync;
            o.Events.OnRedirectToAccessDenied = context => ApiAwareRedirect(context, StatusCodes.Status403Forbidden);
            o.Events.OnSigningIn = context =>
            {
                if (context.Principal?.Identity is ClaimsIdentity identity && !identity.HasClaim(c => c.Type == ContextIndexClaims.AuthMethod))
                    identity.AddClaim(new Claim(ContextIndexClaims.AuthMethod, "cookie"));
                return Task.CompletedTask;
            };
        });
        builder.Services.AddScoped<ApiKeyAuthenticationHandler>();
        var authentication = builder.Services.AddAuthentication(o =>
            {
                // AddIdentity sets its own defaults; the policy scheme must win so API keys are evaluated.
                o.DefaultScheme = SmartScheme;
                o.DefaultAuthenticateScheme = SmartScheme;
                o.DefaultChallengeScheme = SmartScheme;
                o.DefaultForbidScheme = SmartScheme;
            })
            .AddPolicyScheme(SmartScheme, "ContextIndex", o =>
            {
                // API keys (X-Api-Key or "Bearer cix_...") for tools and MCP clients, other bearer tokens are OAuth access
                // tokens, cookies for the browser. Unauthenticated MCP requests are challenged with RFC 9728 metadata.
                o.ForwardDefaultSelector = context => SelectScheme(context, options);
            })
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyAuthentication.Scheme, null)
            // Client agent devices (Bearer cid_...): accepted only by the agent protocol under /api/agent/v1.
            .AddScheme<AuthenticationSchemeOptions, ContextIndex.Api.DeviceTokenAuthenticationHandler>(ContextIndex.Api.DeviceTokenAuthentication.Scheme, null);
        if (options.OAuth.Enabled) builder.Services.AddContextIndexOAuth(authentication, options);
        if (options.Oidc.Enabled)
        {
            if (string.IsNullOrWhiteSpace(options.Oidc.Authority) || string.IsNullOrWhiteSpace(options.Oidc.ClientId))
                throw new InvalidOperationException("ContextIndex:Oidc requires Authority and ClientId when enabled.");
            authentication.AddOpenIdConnect(ExternalLogin.Scheme, options.Oidc.DisplayName, o =>
            {
                o.Authority = options.Oidc.Authority;
                o.ClientId = options.Oidc.ClientId;
                o.ClientSecret = options.Oidc.ClientSecret;
                o.ResponseType = "code";
                o.UsePkce = true;
                o.SaveTokens = false;
                o.GetClaimsFromUserInfoEndpoint = true;
                o.SignInScheme = IdentityConstants.ExternalScheme;
                o.CallbackPath = "/signin-oidc";
                o.RequireHttpsMetadata = !builder.Environment.IsDevelopment() || options.Oidc.Authority!.StartsWith("https", StringComparison.OrdinalIgnoreCase);
                o.Scope.Clear();
                foreach (var scope in options.Oidc.Scopes) o.Scope.Add(scope);
                o.MapInboundClaims = false;
                o.TokenValidationParameters.NameClaimType = "name";
                // Claims returned only by the userinfo endpoint (common for groups) are otherwise dropped.
                o.ClaimActions.MapUniqueJsonKey("preferred_username", "preferred_username");
                o.ClaimActions.MapJsonKey(options.Oidc.GroupsClaim, options.Oidc.GroupsClaim);
                // Provider errors (access_denied, invalid state/nonce, unreachable provider) end on the sign-in page, not in a 500.
                o.Events.OnRemoteFailure = ExternalLogin.HandleRemoteFailureAsync;
                o.Events.OnAccessDenied = ExternalLogin.HandleAccessDeniedAsync;
            });
        }
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(Policies.KnowledgeRead, p => p.RequireAuthenticatedUser())
            // Interactive allow-lists browser sessions; API keys and any other bearer principals never pass it. Write, Manage and
            // Administrator also accept API keys with the write or admin scope on the HTTP API (the resolved AccessScope caps them at the
            // owner's current rights; AdministratorScopeFilter re-checks administrators against the database).
            .AddPolicy(Policies.Interactive, p => p.RequireAuthenticatedUser().RequireAssertion(c => SessionSecurity.IsCookieSession(c.User)))
            .AddPolicy(Policies.Write, p => p.RequireAuthenticatedUser().RequireAssertion(c =>
                SessionSecurity.IsCookieSession(c.User) || SessionSecurity.HasApiKeyScope(c.User, ApiKeyScopes.Write)))
            .AddPolicy(Policies.Manage, p => p.RequireAuthenticatedUser().RequireAssertion(c =>
                (SessionSecurity.IsCookieSession(c.User) && (c.User.IsInRole(Roles.Administrator) || c.User.IsInRole(Roles.Maintainer)))
                || SessionSecurity.HasApiKeyScope(c.User, ApiKeyScopes.Write)))
            .AddPolicy(Policies.Administrator, p => p.RequireAuthenticatedUser().RequireAssertion(c =>
                (SessionSecurity.IsCookieSession(c.User) && c.User.IsInRole(Roles.Administrator))
                || SessionSecurity.HasApiKeyScope(c.User, ApiKeyScopes.Admin)))
            // Client agent devices: only their own protocol (the handler refuses device tokens elsewhere; this policy refuses every other principal).
            .AddPolicy(Policies.AgentDevice, p => p.RequireAuthenticatedUser().RequireAssertion(c =>
                c.User.FindFirstValue(ContextIndexClaims.AuthMethod) == ContextIndex.Api.DeviceTokenAuthentication.AuthMethod));
        builder.Services.AddCascadingAuthenticationState();
        builder.Services.AddSessionRevalidation(builder.Configuration);
        builder.Services.AddScoped<UiSession>();
        builder.Services.AddScoped<ContextIndex.Web.Components.Shared.PluginTeaserNotifications>();
        // Audit actor of UI events (AuditContext): the circuit's signed-in user on the ui channel.
        builder.Services.AddScoped<Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler, AuditCircuitHandler>();
        builder.Services.AddScoped<ExternalLogin>();
        builder.Services.AddSingleton<SetupState>();
        builder.Services.AddSingleton<HostRestart>();
        builder.Services.AddSingleton<InAppUpdateHost>();
        builder.Services.AddSingleton<Infrastructure.Updates.Install.IInAppUpdateHost>(sp => sp.GetRequiredService<InAppUpdateHost>());
        builder.Services.AddSingleton<SetupDatabaseResults>();
        builder.Services.AddSingleton<SetupDrafts>();
        builder.Services.AddScoped<SetupModels>();
        builder.Services.AddSingleton<SetupEmailResults>();
        builder.Services.AddSingleton<SetupTokenAnnouncer>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<SetupTokenAnnouncer>());

        // ---------------------------------------------------------------- rate limiting
        builder.Services.AddContextIndexRateLimiting(builder.Configuration, options);
        builder.Services.AddSingleton<ContextIndex.Modules.Monitoring.IBudgetSource, RateLimitBudgetSource>();
        // Labels of the HTML/PDF diagnostics reports in the request's UI language.
        builder.Services.AddSingleton<ContextIndex.Modules.Monitoring.Diagnostics.IDiagnosticsReportLocalizer, DiagnosticsReportLocalizer>();

        // ---------------------------------------------------------------- MCP (Streamable HTTP, authenticated)
        builder.Services.AddScoped<IMcpAccessContext, HttpMcpAccessContext>();
        builder.Services.AddScoped<CitationLinkPreferences>();
        builder.Services.AddMcpServer(o =>
            {
                o.ServerInfo = new() { Name = McpRegistration.ServerName, Version = Core.Versioning.ProductInfo.Current.Version };
                o.ServerInstructions = McpRegistration.Instructions;
            })
            .WithHttpTransport(o => o.SessionMode = ModelContextProtocol.AspNetCore.HttpServerSessionMode.StatefulForInitializeClients)
            .WithTools<KnowledgeTools>(KnowledgeTools.NewToolSerializerOptions())
            .WithContextIndexToolCalls("http")
            // Tools of mcp-tools plugins (plugin API 1.3): none unless an administrator enabled a licensed provider.
            .WithPluginTools("http");

        // ---------------------------------------------------------------- UI, API docs, localization, health, telemetry
        // Plural-aware: counts in the resources select their form by the UI language's plural rules (docs/LOCALIZATION.md).
        builder.Services.AddUiLocalization();
        // Notifications are rendered in each recipient's UI language from the same resources (docs/NOTIFICATIONS.md).
        builder.Services.Replace(ServiceDescriptor.Singleton<ContextIndex.Modules.Notifications.INotificationTextLocalizer, ContextIndex.Web.Notifications.ResxNotificationTextLocalizer>());
        builder.Services.AddRazorComponents().AddInteractiveServerComponents();
        // Snackbars at the bottom: at the top right they covered the page header actions (Save, Index now, ...), and
        // hovering a covered button kept the snackbar open indefinitely.
        builder.Services.AddScoped<ContextIndex.Web.Components.UI.ToastService>();
        builder.Services.AddScoped<ContextIndex.Web.Components.UI.ConfirmService>();
        builder.Services.AddScoped<ContextIndex.Web.Components.UI.ShellState>();
        // Per circuit: the theme and UI language of an interactive session are counted once (anonymous usage statistics).
        builder.Services.AddScoped<ContextIndex.Web.Components.Layout.FeatureUsageSession>();
        builder.Services.AddScoped<ContextIndex.Web.Components.UI.PageVisibility>();
        // The one clock of the live model cards per circuit (ticks only while a card is shown, the tab is visible and a model is in use).
        builder.Services.AddScoped<ContextIndex.Web.Components.Shared.LiveUsage.LiveUsageTicker>();
        // Global search in the top bar (docs/design-system.md, "Global search").
        builder.Services.AddSingleton<ContextIndex.Web.QuickSearch.QuickSearchCatalog>();
        builder.Services.AddScoped<ContextIndex.Web.QuickSearch.QuickSearchService>();
        builder.Services.AddScoped<ContextIndex.Web.QuickSearch.IQuickSearchSource>(sp => sp.GetRequiredService<ContextIndex.Web.QuickSearch.QuickSearchService>());
        // Release notes from the embedded CHANGELOG.md and the per-user "What's new" indicator (/release-notes; no network).
        builder.Services.AddSingleton(sp => ContextIndex.Web.ReleaseNotes.ReleaseNotesCatalog.FromEmbeddedResource(
            sp.GetRequiredService<ILoggerFactory>().CreateLogger<ContextIndex.Web.ReleaseNotes.ReleaseNotesCatalog>()));
        builder.Services.AddScoped<ContextIndex.Web.ReleaseNotes.WhatsNewState>();
        // The license page (/license): the embedded LICENSE.md and THIRD-PARTY-NOTICES.md (no network, no file on disk).
        builder.Services.AddSingleton(sp => ContextIndex.Web.About.LicenseDocuments.FromEmbeddedResources(
            sp.GetRequiredService<ILoggerFactory>().CreateLogger<ContextIndex.Web.About.LicenseDocuments>()));
        // The user's background chat answers for the circuit (conversation list states, unseen badge of the navigation).
        builder.Services.AddScoped<ContextIndex.Web.Chat.ChatActivityState>();
        // The chat answers "what's new in this version?" from the same catalog (public to every signed-in user).
        builder.Services.AddSingleton<ContextIndex.Modules.Chat.Tools.IReleaseNotesSource>(sp => sp.GetRequiredService<ContextIndex.Web.ReleaseNotes.ReleaseNotesCatalog>());
        // The chat recognizes questions about the dashboard by its page and setting names, and answers them from the documentation.
        builder.Services.AddSingleton<ContextIndex.Modules.Chat.Tools.IDashboardNames, ContextIndex.Web.Chat.DashboardNames>();
        builder.Services.AddSingleton<ContextIndex.Web.ReleaseNotes.INewerReleaseSource, ContextIndex.Web.ReleaseNotes.UpdateServiceNewerReleaseSource>();
        builder.Services.AddOpenApi(o =>
        {
            // ASP.NET Core 11 defaults to OpenAPI 3.2; the published document stays OpenAPI 3.1 so that existing clients and code
            // generators keep working (docs/API.md).
            o.OpenApiVersion = Microsoft.OpenApi.OpenApiSpecVersion.OpenApi3_1;
            // Descriptions, defaults, allowed values and examples of every parameter and body, the authentication guide (OpenApiDocumentation).
            o.AddContextIndexDocumentation().AddContextIndexSecurity();
        });
        // HTTP API errors are RFC 7807 problem details in every environment (ApiProblems): binding failures throw, so the API
        // exception handler can name the offending field instead of answering an empty 400 (or, in Development, the developer page).
        // Every problem response gets type, title, status and detail (ApiProblems.Complete), also those of the framework.
        builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = context =>
            ApiProblems.Complete(context.ProblemDetails, context.HttpContext.Response.StatusCode));
        builder.Services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);
        builder.Services.AddHealthChecks().AddDbContextCheck<ContextIndexDbContext>("database");
        // OpenTelemetry export (docs/OBSERVABILITY.md): configured in Administration → Observability (or ContextIndex:Observability and the
        // OTEL_EXPORTER_OTLP_* variables) and rebuilt at runtime when the settings change; nothing is exported without an endpoint.
        builder.Services.AddSingleton<ContextIndex.Web.Observability.OtlpExportHealth>();
        builder.Services.AddSingleton<ContextIndex.Web.Observability.OtlpLogForwarder>();
        builder.Services.AddSingleton<ILoggerProvider>(sp => sp.GetRequiredService<ContextIndex.Web.Observability.OtlpLogForwarder>());
        builder.Services.AddSingleton<ContextIndex.Web.Observability.TelemetryExportManager>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<ContextIndex.Web.Observability.TelemetryExportManager>());
        builder.Services.AddHostedService<ContextIndex.Web.Observability.TelemetryGaugeRefresher>();
        builder.Services.AddScoped<ContextIndex.Web.Observability.ObservabilityAdministration>();
        builder.Services.AddScoped<ContextIndex.Web.Observability.ExportedSignalsService>();
        builder.Services.AddSingleton(sp => DevelopmentMail.Route(sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<IHostEnvironment>()));
#if DEBUG
        builder.Services.AddHostedService<DevelopmentMailServer>();
#endif
        // The persistent log store (JSON Lines under <data>/logs, Administration → Logs); the console and service logs stay as they are.
        builder.Services.AddSingleton<ContextIndex.Infrastructure.Logging.LogStore>();
        builder.Services.AddSingleton<ILoggerProvider>(sp => sp.GetRequiredService<ContextIndex.Infrastructure.Logging.LogStore>());
        // Security entries (audit events) reach the security log at Information even when the configured levels are higher.
        foreach (var category in ContextIndex.Infrastructure.Logging.LogStore.SecurityCategories)
            builder.Logging.AddFilter<ContextIndex.Infrastructure.Logging.LogStore>(category, LogLevel.Information);
        builder.Services.AddSingleton<ContextIndex.Infrastructure.Logging.LogStoreReader>();
        builder.Services.AddScoped<ContextIndex.Infrastructure.Logging.LogStoreService>();
        builder.Services.AddHostedService<ContextIndex.Web.Observability.LogStoreSettingsBinder>();
        if (options.DeploymentMode == DeploymentMode.Central)
        {
            builder.Services.Configure<ForwardedHeadersOptions>(o =>
            {
                o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
                RateLimiting.ConfigureTrustedProxies(o, builder.Configuration);
            });
        }
        else if (string.IsNullOrWhiteSpace(builder.Configuration["urls"]) && string.IsNullOrWhiteSpace(builder.Configuration["ASPNETCORE_URLS"])
                 && string.IsNullOrWhiteSpace(builder.Configuration["Kestrel:Endpoints:Http:Url"]))
        {
            // Local mode never listens on external interfaces unless explicitly configured.
            builder.WebHost.UseUrls("http://127.0.0.1:5184");
        }
        if (options.DeploymentMode == DeploymentMode.Local) builder.Services.RestrictLocalModeHosts();
        startupLogger.LogInformation("ContextIndex data directory: {Data}; database: {Provider} ({Source}); deployment mode: {Mode}",
            composition.Paths.DataDirectory, composition.Database.Provider, composition.Database.Source, options.DeploymentMode);
        if (OAuthUris.IssuerWouldComeFromHostHeader(options, builder.Configuration["AllowedHosts"]?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
            startupLogger.LogWarning("{Message}", OAuthUris.PublicBaseUrlRequired);

        var app = builder.Build();
        Configure(app, options);
        return app;
    }

    public static async Task InitializeAsync(WebApplication app)
    {
        LogServiceHosting(app);
        // An in-app installation (Updates/Install): bring its journal up to date before the databases are opened (after a rollback: restore
        // the SQLite database the new version upgraded), let the first start of a new version upgrade a PostgreSQL database whose backup the
        // administrator confirmed, record whether this version upgraded the database (it decides how a rollback works), and confirm the
        // installation once the host serves requests.
        var installer = app.Services.GetRequiredService<Infrastructure.Updates.Install.InAppUpdateService>();
        try
        {
            await installer.BeforeDatabaseAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            app.Logger.LogWarning(ex, "The state of the last in-app update could not be read");
        }
        var migration = await app.Services.GetRequiredService<DatabaseInitializer>()
            .InitializeAsync(SchemaOwner.WebHost, CancellationToken.None, installer.WebHostMigrationRequest());
        installer.DatabaseInitialized(migration);
        app.Lifetime.ApplicationStarted.Register(() => _ = installer.ConfirmStartedAsync());
        // The NPU support of this host serves the embedding provider and the NPU evaluator (Infrastructure/Npu).
        ContextIndex.Infrastructure.Npu.NpuServices.UseNpuSupport(app.Services);
        await RecoverChatAnswersAsync(app);
        await UpgradeOAuthClientsAsync(app);
        var options = app.Services.GetRequiredService<ContextIndexOptions>();
        if (options.DeploymentMode == DeploymentMode.Central && !options.AllowInsecureHttp)
        {
            var urls = app.Urls.Count > 0 ? app.Urls : (app.Configuration["urls"] ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
            if (urls.Any(u => u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !u.Contains("127.0.0.1", StringComparison.Ordinal) && !u.Contains("localhost", StringComparison.OrdinalIgnoreCase)))
                app.Logger.LogCritical("Central mode is serving plain HTTP on a non-loopback address. Use HTTPS or a TLS-terminating reverse proxy " +
                                       "(and set ContextIndex:AllowInsecureHttp=true only behind such a proxy).");
        }
    }

    /// <summary>
    /// Under a service manager: which one, and a warning when the data directory is the service account's default rather than a
    /// configured one (a new, empty installation the user may not expect). Logged before the database is created; warnings reach the
    /// Event Log and the journal.
    /// </summary>
    private static void LogServiceHosting(WebApplication app)
    {
        var manager = ServiceHosting.Current(app.Services);
        if (manager == ServiceManager.None) return;
        var paths = app.Services.GetRequiredService<DataPaths>();
        var origin = app.Services.GetRequiredService<DataDirectoryOrigin>();
        app.Logger.LogInformation("ContextIndex runs under the service manager ({ServiceManager}); data directory: {DataDirectory}", manager, paths.DataDirectory);
        if (ServiceDefinition.DataDirectoryNotice(manager, origin.Configured, paths.DataDirectory, origin.InstallationExisted) is { } notice)
            app.Logger.LogWarning("{DataDirectoryNotice}", notice);
    }

    /// <summary>
    /// OAuth clients registered before a scope existed get the scope permissions of every client (mcp:write since plugin API 1.3; the user
    /// still consents to it). A failure is logged and never blocks the start.
    /// </summary>
    private static async Task UpgradeOAuthClientsAsync(WebApplication app)
    {
        try
        {
            await using var scope = app.Services.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<OAuthClientService>() is { } clients && await clients.EnsureScopePermissionsAsync(CancellationToken.None) is > 0 and var count)
                app.Logger.LogInformation("{Count} OAuth clients got the scope permissions of this version", count);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            app.Logger.LogWarning(ex, "The scope permissions of the OAuth clients could not be upgraded");
        }
    }

    /// <summary>
    /// Answers that were being written when the previous process ended are stored as interrupted (their generation lived in that process),
    /// before any request is served. A failure is logged and never blocks the start.
    /// </summary>
    private static async Task RecoverChatAnswersAsync(WebApplication app)
    {
        try
        {
            await using var scope = app.Services.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<ContextIndex.Modules.Chat.ChatAnswerRecovery>() is { } recovery)
                await recovery.MarkInterruptedAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            app.Logger.LogWarning(ex, "Interrupted chat answers could not be recovered");
        }
    }

    private static void Configure(WebApplication app, ContextIndexOptions options)
    {
        // The channel (ui, api, mcp, oauth, health) as a label of the ASP.NET Core request metrics (http.server.request.duration).
        app.Use((context, next) =>
        {
            context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMetricsTagsFeature>()?.Tags
                .Add(new("contextindex.channel", ContextIndex.Web.Observability.RequestChannel.Of(context.Request.Path)));
            return next(context);
        });
        if (options.DeploymentMode == DeploymentMode.Central) app.UseForwardedHeaders();
        // The HTTP API answers with RFC 7807 problem details in every environment, Development included (the developer exception
        // page would echo stack traces, request headers and cookies): binding errors name the field (400/415), other exceptions
        // are logged and answered with a generic 500 (StatusProblemMiddleware below adds bodies to body-less error statuses).
        app.UseWhen(context => ApiProblems.IsApiPath(context.Request.Path), api =>
        {
            api.UseExceptionHandler(new ExceptionHandlerOptions
            {
                ExceptionHandler = ApiProblems.HandleExceptionAsync,
                SuppressDiagnosticsCallback = context => ApiProblems.IsClientError(context.Exception),
            });
        });
        if (!app.Environment.IsDevelopment())
        {
            // MCP and OAuth callers get an RFC 7807 problem response, UI requests the error page; exception details are
            // only logged (by the exception handler middleware).
            app.UseWhen(context => IsMachineEndpoint(context.Request.Path) && !ApiProblems.IsApiPath(context.Request.Path), machine => machine.UseExceptionHandler(new ExceptionHandlerOptions
            {
                ExceptionHandler = context => Results.Problem(SafeErrors.GenericMessage, statusCode: StatusCodes.Status500InternalServerError,
                    title: "Unexpected error").ExecuteAsync(context),
            }));
            // Bad requests of form endpoints keep their 4xx status on the error page.
            app.UseWhen(context => !IsMachineEndpoint(context.Request.Path), ui => ui.UseExceptionHandler(new ExceptionHandlerOptions
            {
                ExceptionHandlingPath = "/error", CreateScopeForErrors = true,
                StatusCodeSelector = exception => exception is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError,
            }));
            if (options.DeploymentMode == DeploymentMode.Central) app.UseHsts();
        }
        if (options.OAuth.Enabled) app.UseMiddleware<OAuthTransportSecurityMiddleware>();
        // Unknown UI URLs (and other body-less error statuses) render the localized error page instead of an empty
        // browser error; API, MCP and framework endpoints keep their plain status codes.
        app.UseStatusCodePagesWithReExecute("/error/{0}", createScopeForStatusCodePages: true);
        app.Use((context, next) =>
        {
            if (IsMachineEndpoint(context.Request.Path) && context.Features.Get<IStatusCodePagesFeature>() is { } statusCodePages)
                statusCodePages.Enabled = false;
            return next(context);
        });
        app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;
            // Sign-in and consent pages of an OAuth authorization request may finally redirect to the client's registered
            // redirect URI; browsers apply form-action to that redirect, so allow exactly that origin.
            var clientOrigin = options.OAuth.Enabled && HttpMethods.IsGet(context.Request.Method)
                               && (context.Request.Path.StartsWithSegments("/account/login") || context.Request.Path.StartsWithSegments(OAuthEndpoints.ConsentPath))
                ? await OAuthEndpoints.AuthorizationRedirectOriginAsync(context) : null;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            // Scripts and style sheets: see ContentSecurityPolicy.Header. Connections: this origin, including the WebSocket of the
            // interactive (Blazor) circuit on the same host.
            var nonce = ContentSecurityPolicy.CreateNonce(context);
            var host = context.Request.Host.ToUriComponent();
            headers.ContentSecurityPolicy = ContentSecurityPolicy.Header(nonce, host,
                (options.Oidc.Enabled && options.Oidc.Authority is { } authority ? authority : "") + (clientOrigin is null ? "" : " " + clientOrigin));
            if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/mcp")
                || context.Request.Path.StartsWithSegments("/connect"))
                headers.CacheControl = "no-store";
            await next();
        });
        app.UseRequestLocalization(o =>
        {
            // docs/LOCALIZATION.md: the culture cookie (/culture/set) selects one of the UI languages; English is the default. Only
            // the cookie: the framework's default providers also took ?culture= / ?ui-culture= and Accept-Language, so a browser's
            // language changed the UI (and the API's English service texts in it) without the user ever choosing one.
            o.RequestCultureProviders = [new CookieRequestCultureProvider()];
            o.DefaultRequestCulture = new RequestCulture(UiLanguages.DefaultCode);
            o.SupportedCultures = UiLanguages.FormattingCultures();
            o.SupportedUICultures = UiLanguages.UiCultures();
        });
        app.UseStaticFiles();
        // Request analytics of /api, /mcp and /connect (route templates only), before authentication and rate limiting so
        // rejected requests are counted.
        app.UseMiddleware<HttpTelemetryMiddleware>();
        // Feature usage of the anonymous usage statistics: successful API calls per route group (a counter per request, no database write).
        app.UseMiddleware<FeatureUsageMiddleware>();
        // Inside the telemetry middleware (which starts the response when the endpoint returns): body-less API error statuses
        // (401, 403, 404, 405, ...) get a problem body.
        app.UseWhen(context => ApiProblems.IsApiPath(context.Request.Path), api => api.UseMiddleware<StatusProblemMiddleware>());
        app.UseWhen(context => ApiProblems.IsApiPath(context.Request.Path) || context.Request.Path.StartsWithSegments("/mcp"),
            branch => branch.Use(async (context, next) =>
            {
                try
                {
                    await next();
                }
                catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge && !context.Response.HasStarted)
                {
                    await ApiProblems.FromBadRequest(context, ex).ExecuteAsync(context);
                }
                // REST model binding can return the status directly. MCP lets the transport exception propagate.
                if (context.Response.StatusCode == StatusCodes.Status413PayloadTooLarge)
                    app.Logger.LogWarning("Request body exceeded the size limit for {Endpoint}", context.GetEndpoint()?.DisplayName);
            }));
        app.UseMiddleware<SetupRedirectMiddleware>();
        // Sign-in/setup and OAuth endpoints are limited per client address before authentication (the OAuth server rejects
        // invalid token/authorization requests during authentication; guessing codes or refresh tokens must be limited too).
        app.UseWhen(RateLimiting.IsAnonymousPolicyEndpoint, limited => limited.UseContextIndexRateLimiter());
        app.UseAuthentication();
        // User, channel and project of the request on every log entry of the log store.
        app.UseMiddleware<ContextIndex.Web.Observability.RequestLogScopeMiddleware>();
        // The audit actor of the request (user, channel, credential, client address) for every audited action it performs.
        app.UseMiddleware<AuditContextMiddleware>();
        // After authentication so API/MCP limits are partitioned per API key / user (client address for anonymous requests).
        app.UseWhen(context => !RateLimiting.IsAnonymousPolicyEndpoint(context), limited => limited.UseContextIndexRateLimiter());
        app.UseAuthorization();
        app.Use(ContextIndex.Web.Api.McpSessionlessRequests.InvokeAsync);
        // Sessions that still have to save recovery codes reach only the recovery codes page (and sign-out).
        app.UseMiddleware<RecoveryCodeGateMiddleware>();
        // Sessions of accounts that must set up a second factor reach only its setup page (and sign-out).
        app.UseMiddleware<TwoFactorSetupGateMiddleware>();
        app.UseAntiforgery();

        app.MapStaticAssets();
        app.MapHealthChecks("/health").AllowAnonymous();
        // The server tray icon's own process (ContextIndex.Cli/Tray/ServerTrayMenu.cs) has no session and no API key: a tiny, anonymous
        // sibling of /health, not part of the documented HTTP API (OpenApiDocumentTests: "Public endpoints: only GET /api/v1/health"
        // covers /api/v1 only). No network request and no database read: the same cached, already-evaluated status the navigation badge
        // uses (UpdateService.Cached).
        app.MapGet("/health/tray", (UpdateService updates) =>
        {
            var status = updates.Cached;
            return Results.Ok(new TrayStatusResponse(status is { UpdateAvailable: true }, status?.Latest?.Version));
        }).AllowAnonymous().ExcludeFromDescription();
        app.MapOpenApi("/openapi/{documentName}.json").RequireAuthorization(Policies.KnowledgeRead);
        app.MapScalarApiReference("/api/docs", (o, http) =>
        {
            ConfigureApiReference(o, http);
            // The page's script tags carry the nonce of the response's Content-Security-Policy, and so do its style elements: Scalar
            // reads the nonce from <meta property="csp-nonce">, js/api-docs-csp.js sets it on the style elements Scalar's components
            // create without it. css/api-docs.css corrects Scalar's layout (markdown tables, right-to-left); a style sheet of this
            // origin needs no nonce.
            var nonce = ContentSecurityPolicy.Nonce(http);
            o.Nonce = nonce;
            var styles = $"<link rel=\"stylesheet\" href=\"{http.Request.PathBase}/css/api-docs.css\" />";
            o.HeadContent = nonce is null ? styles
                : $"<meta property=\"csp-nonce\" content=\"{nonce}\" /><script src=\"{http.Request.PathBase}/js/api-docs-csp.js\"></script>{styles}";
        }).RequireAuthorization(Policies.Interactive);
        app.MapContextIndexApi();
        ContextIndex.Web.Observability.ObservabilityEndpoints.MapObservabilityApi(app);
        if (options.RemoteMcp.Enabled)
        {
            app.MapMcp("/mcp").RequireAuthorization(Policies.KnowledgeRead).RequireRateLimiting("api");
        }
        app.MapAccountEndpoints();
        if (options.OAuth.Enabled) app.MapOAuthEndpoints();
        app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
    }

    /// <summary>
    /// The API reference (Scalar, signed-in users only). Scalar sends its requests with fetch from the same origin, so the browser
    /// attaches the HttpOnly session cookie by itself (the Cookie scheme needs no input; a value typed there would only become a
    /// Cookie header, which browsers drop). The authentication panel opens on the Bearer scheme for API keys; with the token
    /// left empty the request falls back to the session (see <see cref="SelectScheme"/>). Nothing is prefilled or persisted.
    /// Offline: no telemetry, no AI agent, no MCP integration, no developer toolbar and no web fonts (the page loads nothing from
    /// outside the server).
    /// The page follows the UI language of the culture cookie: Scalar's interface (right-to-left for Arabic) and the content
    /// of the document, which it loads as <c>/openapi/v1.json?lang=&lt;code&gt;</c> (<see cref="ApiReferenceLocalization"/>).
    /// </summary>
    internal static void ConfigureApiReference(ScalarOptions o, HttpContext context)
    {
        o.Title = "ContextIndex API";
        ApiReferenceLocalization.Apply(o, context, "/openapi/{documentName}.json");
        o.AddPreferredSecuritySchemes([OpenApiSecurity.BearerScheme]);
        o.DisableTelemetry().DisableAgent().DisableMcp().DisableDefaultFonts();
        // Scalar's developer toolbar (shown on localhost by default) offers Scalar's own services - "Deploy .NET", "Generate SDK",
        // "Developer Tools" - which are not part of ContextIndex and would leave the offline installation.
        o.ShowDeveloperTools = DeveloperToolsVisibility.Never;
        o.PersistentAuthentication = false;
    }

    private static Task ApiAwareRedirect(Microsoft.AspNetCore.Authentication.RedirectContext<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions> context, int status)
    {
        var path = context.Request.Path;
        if (path.StartsWithSegments("/api") || path.StartsWithSegments("/mcp") || path.StartsWithSegments("/openapi"))
        {
            context.Response.StatusCode = status;
            if (status == StatusCodes.Status401Unauthorized)
                context.Response.Headers.WWWAuthenticate = ApiKeyAuthentication.MissingCredentialsChallenge;
            return Task.CompletedTask;
        }
        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    }


    internal static string SelectScheme(HttpContext context, ContextIndexOptions options)
    {
        // Device tokens of the client agent never reach another handler (the OAuth handler would try them as access tokens).
        if (ContextIndex.Api.DeviceTokenAuthentication.ExtractToken(context.Request.Headers) is not null) return ContextIndex.Api.DeviceTokenAuthentication.Scheme;
        if (ApiKeyAuthenticationHandler.ExtractSecret(context.Request.Headers) is not null) return ApiKeyAuthentication.Scheme;
        if (!options.OAuth.Enabled) return IdentityConstants.ApplicationScheme;
        // "Bearer" without a token (an API client with an empty token field) is no credential: the session cookie still applies.
        if (context.Request.Headers.Authorization.ToString() is var authorization && authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(authorization["Bearer ".Length..]))
            return OAuthConstants.TokenScheme;
        if (context.Request.Path.StartsWithSegments(OAuthConstants.McpPath)
            && !context.Request.Cookies.Keys.Any(k => k.StartsWith("ContextIndex.Auth", StringComparison.Ordinal)))
            return OAuthConstants.McpScheme;
        return IdentityConstants.ApplicationScheme;
    }

    private static bool IsMachineEndpoint(PathString path) =>
        path.StartsWithSegments("/api") || path.StartsWithSegments("/mcp") || path.StartsWithSegments("/openapi")
        || path.StartsWithSegments("/_framework") || path.StartsWithSegments("/_blazor") || path.StartsWithSegments("/_content")
        || path.StartsWithSegments("/health") || path.StartsWithSegments("/.well-known") || path.StartsWithSegments("/connect");

}

/// <summary>Answer of <c>GET /health/tray</c> (the server tray icon's own process, never the documented HTTP API).</summary>
public sealed record TrayStatusResponse(bool UpdateAvailable, string? LatestVersion);

/// <summary>Database providers available in this host.</summary>
public static class DatabaseProviders
{
    public static IReadOnlyList<IDatabaseProviderModule> All { get; } = Discover();

    private static IReadOnlyList<IDatabaseProviderModule> Discover()
    {
        var list = new List<IDatabaseProviderModule> { new SqliteProviderModule() };
        // The PostgreSQL provider is loaded when its assembly is deployed with the host.
        var postgres = Type.GetType("ContextIndex.Infrastructure.PostgreSql.PostgreSqlProviderModule, ContextIndex.Infrastructure.PostgreSql", throwOnError: false);
        if (postgres is not null && Activator.CreateInstance(postgres) is IDatabaseProviderModule module) list.Add(module);
        return list;
    }
}
