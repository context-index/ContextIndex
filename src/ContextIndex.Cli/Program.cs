using System.Text.Json;
using ContextIndex.Analyzers;
using ContextIndex.Cli;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Mcp;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.Pipeline;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

ContextIndex.Core.Text.RegexDefaults.Apply();
var parsed = CommandLine.Parse(args);
if (parsed.Command is null && parsed.Has("version")) return AdminCommands.PrintVersion(verbose: false);
if (parsed.Command is null or "help" or "--help" or "-h")
{
    Console.WriteLine(CommandLine.Usage);
    return parsed.Command is null ? 1 : 0;
}

// Unknown options and options without their value are errors (they used to be ignored silently).
if (CommandLine.Validate(parsed) is { } invalid) return Fail($"{invalid}\n\n{CommandLine.Usage}");

var configuration = new ConfigurationBuilder()
    .AddEnvironmentVariables()
    .AddInMemoryCollection(parsed.DataDirectory is null ? [] : [new KeyValuePair<string, string?>("ContextIndex:DataDirectory", parsed.DataDirectory)])
    .Build();

// Anonymous usage statistics (feature usage): the command's name only, counted by the commands that open the database.
CliFeatureUsage.Command = parsed.Command;

// Every audited action of a command is attributed to the operating-system user who ran the CLI (cli:<user>, channel cli).
using var cliActor = ContextIndex.Core.Auditing.AuditContext.Begin(ContextIndex.Core.Auditing.AuditActor.Cli(Environment.UserName));

try
{
    return parsed.Command switch
    {
        "mcp" => await RunMcpAsync(configuration),
        "index" => await WithServicesAsync(configuration, sp => IndexAsync(sp, parsed)),
        "search" => await WithServicesAsync(configuration, sp => SearchAsync(sp, parsed)),
        "projects" => await WithServicesAsync(configuration, sp => ProjectsAsync(sp, parsed)),
        "setup-admin" => await WithServicesAsync(configuration, sp => SetupAdminAsync(sp, parsed)),
        "setup-token" => await WithServicesAsync(configuration, sp => SetupTokenAsync(sp, parsed)),
        "reset-password" => await WithServicesAsync(configuration, sp => ResetPasswordAsync(sp, parsed)),
        "reset-sign-in-methods" => await WithServicesAsync(configuration, sp => ResetSignInMethodsAsync(sp, parsed)),
        "unlock" => await WithServicesAsync(configuration, sp => UnlockAsync(sp, parsed)),
        "models" => await WithServicesAsync(configuration, sp => ModelsAsync(sp, parsed)),
        "plugins" => await WithServicesAsync(configuration, sp => PluginCommands.RunAsync(sp, parsed)),
        "version" => AdminCommands.PrintVersion(verbose: true),
        // Schema administration runs without the startup check: it has to work on old, new and not yet initialized databases.
        "migrate" => await WithServicesAsync(configuration, sp => AdminCommands.MigrateAsync(sp, parsed), owner: null),
        "backup" => await WithServicesAsync(configuration, sp => AdminCommands.BackupAsync(sp, parsed), owner: null),
        "info" => await WithServicesAsync(configuration, InfoAsync),
        // Operating-system service registration of the web host: no database, no service container.
        "service" => ServiceCommands.Run(parsed),
        _ => Fail($"Unknown command '{parsed.Command}'.\n\n{CommandLine.Usage}"),
    };
}
catch (Exception ex) when (CliErrors.Describe(ex) is { } network)
{
    // An unreachable database server or download host, a timeout: one line and exit code 3 instead of a stack trace.
    return Fail(network.Message, network.ExitCode);
}
catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotFoundException or AccessDeniedException or ValidationException or IOException
                               or TimeoutException or InvalidDataException)
{
    return Fail(ex.Message);
}

static int Fail(string message, int exitCode = CliErrors.FailedExitCode)
{
    Console.Error.WriteLine("error: " + message);
    return exitCode;
}

static IServiceCollection AddCore(IServiceCollection services, IConfiguration configuration, ContextIndexHostKind kind)
{
    services.AddSingleton(configuration);
    // Warnings by default; more detail through configuration, e.g. Logging__LogLevel__ContextIndex=Information.
    services.AddLogging(b => b.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace).SetMinimumLevel(LogLevel.Warning)
        .AddConfiguration(configuration.GetSection("Logging")));
    services.AddIdentityCore<ApplicationUser>(AccountPolicy.Apply)
        .AddRoles<IdentityRole>().AddEntityFrameworkStores<ContextIndexDbContext>().AddDefaultTokenProviders();
    var composition = services.AddContextIndex(configuration, CliProviders.All, kind);
    // Same key ring and key encryption at rest (DPAPI/certificate) as the web host: keys created here must not be stored unencrypted.
    services.AddContextIndexDataProtection(composition.Paths.KeysDirectory, composition.Options);
    services.AddBuiltInAnalyzers();
    return services;
}

static async Task<int> WithServicesAsync(IConfiguration configuration, Func<IServiceProvider, Task<int>> action, SchemaOwner? owner = SchemaOwner.CliCommand)
{
    var services = new ServiceCollection();
    AddCore(services, configuration, ContextIndexHostKind.Cli);
    await using var provider = services.BuildServiceProvider();
    // Ordinary commands may create a new database but never upgrade an existing one (docs/UPGRADING.md).
    if (owner is { } schemaOwner) await provider.GetRequiredService<DatabaseInitializer>().InitializeAsync(schemaOwner, CancellationToken.None);
    try
    {
        return await action(provider);
    }
    finally
    {
        await CliFeatureUsage.StoreAsync(provider);
    }
}

static async Task<int> RunMcpAsync(IConfiguration configuration)
{
    // stdout carries the MCP protocol; all logging goes to stderr.
    var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true, Configuration = new ConfigurationManager() });
    builder.Configuration.AddConfiguration(configuration);
    AddCore(builder.Services, builder.Configuration, ContextIndexHostKind.McpStdio);
    builder.Services.AddContextIndexMcpStdio();
    using var host = builder.Build();
    // Stored with the tool calls by the feature usage flush service of this host (every five minutes and at the end).
    host.Services.GetRequiredService<ContextIndex.Core.Usage.FeatureUsageCounters>().Count(ContextIndex.Core.Usage.FeatureUsageKeys.Cli, "mcp");
    // The stdio MCP server is read-only: it never creates or upgrades a schema and refuses newer ones.
    await host.Services.GetRequiredService<DatabaseInitializer>().InitializeAsync(SchemaOwner.McpStdio, CancellationToken.None);
    await host.RunAsync();
    return 0;
}

static async Task<int> IndexAsync(IServiceProvider services, ParsedCommand parsed)
{
    var projectIds = parsed.Arguments.Count > 0 ? parsed.Arguments.ToList() : null;
    using var scope = services.CreateScope();
    var all = await scope.ServiceProvider.GetRequiredService<ProjectService>().ListAsync(AccessScope.LocalAdministrator("cli"));
    var targets = projectIds is null ? all.Where(p => p.Enabled).Select(p => p.Id).ToList() : projectIds;
    if (targets.Count == 0) return Fail("No projects to index. Create one with 'contextindex projects add'.");
    var exit = 0;
    foreach (var projectId in targets)
    {
        // Same cross-process lease as the web host's coordinator: never index a project twice at the same time.
        using var lease = ProjectIndexLease.TryAcquire(services.GetRequiredService<ContextIndex.Core.Settings.IDataPaths>(), projectId);
        if (lease is null)
        {
            Console.Error.WriteLine($"{projectId}: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.");
            exit = 1;
            continue;
        }
        using var runScope = services.CreateScope();
        var db = runScope.ServiceProvider.GetRequiredService<IIndexingDb>();
        var run = new IndexRun { ProjectId = projectId, Trigger = IndexTrigger.Cli, FullRebuild = parsed.Has("full"), Status = IndexRunStatus.Running, StartedAt = DateTimeOffset.UtcNow, RequestedBy = CliIdentity.ActorName };
        db.IndexRuns.Add(run);
        await db.SaveChangesAsync();
        await IndexRunAudit.WriteAsync(runScope.ServiceProvider, IndexRunAudit.Queued(run, merged: false));
        Console.WriteLine($"Indexing {projectId}...");
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        try
        {
            await runScope.ServiceProvider.GetRequiredService<IndexingPipeline>().ExecuteAsync(run, cts.Token);
        }
        catch (OperationCanceledException)
        {
            run.Status = IndexRunStatus.Cancelled;
        }
        run.FinishedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(CancellationToken.None);
        var finished = IndexRunAudit.Finished(run);
        finished.Actor = "";
        await IndexRunAudit.WriteAsync(runScope.ServiceProvider, finished);
        Console.WriteLine($"{projectId}: {run.Status} — {run.Summary ?? run.Error}");
        if (run.Status is not (IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors)) exit = 1;
    }
    return exit;
}

static async Task<int> SearchAsync(IServiceProvider services, ParsedCommand parsed)
{
    if (parsed.Arguments.Count == 0) return Fail("Usage: contextindex search <query> [--project id] [--mode hybrid|keyword|semantic]");
    using var scope = services.CreateScope();
    var result = await scope.ServiceProvider.GetRequiredService<SearchService>().SearchAsync(AccessScope.LocalReader("cli"), new SearchRequest
    {
        Query = string.Join(' ', parsed.Arguments), Mode = parsed.Value("mode") ?? SearchModes.Hybrid,
        Projects = parsed.Value("project") is { } p ? [p] : null, PageSize = int.TryParse(parsed.Value("limit"), out var l) ? l : 10,
    }, CancellationToken.None);
    foreach (var warning in result.Warnings) Console.Error.WriteLine("warning: " + warning);
    Console.WriteLine($"{result.TotalResults} result(s), mode {result.ModeUsed}, {result.ElapsedMs} ms");
    foreach (var r in result.Results)
    {
        Console.WriteLine($"\n[{r.Score:0.000}] {r.ProjectId}:{r.Source}/{r.Path}:{r.ExcerptStartLine}-{r.ExcerptEndLine}  ({r.MatchedBy}) {r.Title}");
        foreach (var line in r.Excerpt.Split('\n').Take(6)) Console.WriteLine("    " + line);
    }
    return 0;
}

static async Task<int> ProjectsAsync(IServiceProvider services, ParsedCommand parsed)
{
    using var scope = services.CreateScope();
    var projects = scope.ServiceProvider.GetRequiredService<ProjectService>();
    var admin = CliIdentity.Administrator;
    var sub = parsed.Arguments.FirstOrDefault() ?? "list";
    switch (sub)
    {
        case "list":
            foreach (var p in await projects.ListAsync(admin))
            {
                Console.WriteLine($"{p.Id}  {p.Name}  ({(p.Enabled ? "enabled" : "disabled")}, {p.IndexingMode})");
                foreach (var f in p.Folders)
                    Console.WriteLine($"    - {f.Name}: {f.Path} [{f.Kind}, git {f.GitMode}{(f.GitRef is null ? "" : " " + f.GitRef)}" +
                                      $"{(f.RemoteUrl is null ? "" : ", remote " + f.RemoteUrl)}]");
            }
            return 0;
        case "add":
            if (parsed.Arguments.Count < 2) return Fail("Usage: " + CommandLine.ProjectsAddUsage);
            var id = parsed.Arguments[1];
            var project = new Project
            {
                Id = id, Name = parsed.Value("name") ?? id,
                IndexingMode = Enum.TryParse<IndexingMode>(parsed.Value("schedule") ?? "Inherit", true, out var mode) ? mode : IndexingMode.Inherit,
                Folders = parsed.Values("folder").Select(FolderSpecification.Parse).ToList(),
            };
            await projects.CreateAsync(admin, project);
            Console.WriteLine($"Project '{id}' created with {project.Folders.Count} folder(s).");
            return 0;
        case "remove":
            if (parsed.Arguments.Count < 2) return Fail("Usage: contextindex projects remove <id>");
            await projects.DeleteAsync(admin, parsed.Arguments[1]);
            Console.WriteLine("Removed (index data deleted; source files untouched).");
            return 0;
        default:
            return Fail("Unknown projects sub-command. Use list, add or remove.");
    }
}

static async Task<int> SetupAdminAsync(IServiceProvider services, ParsedCommand parsed)
{
    using var scope = services.CreateScope();
    var setup = scope.ServiceProvider.GetRequiredService<SetupService>();
    if (!await setup.IsSetupRequiredAsync()) return Fail("An administrator already exists.");
    var user = parsed.Arguments.FirstOrDefault() ?? "admin";
    var password = Environment.GetEnvironmentVariable("CONTEXTINDEX_ADMIN_PASSWORD") ?? ReadPassword("Administrator password (min. 12 characters): ");
    var administrator = await setup.CreateAdministratorAsync(user, parsed.Value("display-name") ?? user, password, parsed.Value("email"));
    var codes = await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().GenerateAsync(administrator, CancellationToken.None, "cli",
        "printed by contextindex setup-admin");
    Console.WriteLine($"Administrator '{user}' created.");
    Console.WriteLine();
    Console.WriteLine("Recovery codes (shown only now - save them somewhere safe, e.g. a password manager or a printout):");
    Console.WriteLine();
    for (var i = 0; i < codes.Codes.Count; i++) Console.WriteLine($"  {i + 1,2}. {codes.Codes[i]}");
    Console.WriteLine();
    Console.WriteLine("If you forget your password, you can reset it only with one of these codes (each works once; sign-in page:");
    Console.WriteLine("'Use a recovery code'), by another administrator, or on the server with 'contextindex reset-password'.");
    Console.WriteLine("A reset link by e-mail exists only when e-mail (SMTP) is set up under Administration > Notifications.");
    return 0;
}

static async Task<int> SetupTokenAsync(IServiceProvider services, ParsedCommand parsed)
{
    using var scope = services.CreateScope();
    if (!await scope.ServiceProvider.GetRequiredService<SetupService>().IsSetupRequiredAsync())
        return Fail("Setup is complete: an administrator exists, so no setup token is needed or accepted.");
    var tokens = services.GetRequiredService<ISetupTokenStore>();
    if (!parsed.Has("new"))
    {
        var state = tokens.GetState();
        Console.WriteLine(state switch
        {
            { Exists: true, Expired: false, ExpiresAt: { } expires } => $"A setup token is valid until {expires.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}.",
            { Exists: true } => "The last setup token has expired.",
            _ => "No setup token has been issued yet.",
        });
        Console.WriteLine("Only its hash is stored. The server prints the token in its console and its log when it starts (journalctl -u contextindex,");
        Console.WriteLine("Windows Event Viewer > Application > ContextIndex, docker logs <container>). To issue a new one (the previous one stops");
        Console.WriteLine("working), run: contextindex setup-token --new   (as the account that runs the server, e.g. sudo -u contextindex ...)");
        return 0;
    }
    var hadToken = tokens.GetState().Exists;
    var token = tokens.Issue();
    await services.GetRequiredService<ContextIndex.Core.Auditing.IAuditLog>().WriteAsync(new ContextIndex.Core.Auditing.AuditEvent
    {
        Action = "setup.token-issued",
        Details = "issued by contextindex setup-token --new (previous token " + (hadToken ? "replaced" : "none") + "); printed on its console (the value is not recorded)",
    });
    var options = services.GetRequiredService<ContextIndexOptions>();
    var url = string.IsNullOrWhiteSpace(options.PublicBaseUrl) ? null : options.PublicBaseUrl.TrimEnd('/') + "/account/setup";
    Console.Write(ContextIndex.Infrastructure.Setup.SetupTokenBanner.Render(ContextIndex.Infrastructure.Setup.SetupTokenBanner.Lines(token, url),
        ContextIndex.Infrastructure.Setup.SetupTokenBanner.ConsoleSupportsColors()));
    return 0;
}

static async Task<int> UnlockAsync(IServiceProvider services, ParsedCommand parsed)
{
    if (parsed.Arguments.Count == 0) return Fail("Usage: contextindex unlock <user>");
    using var scope = services.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var user = await users.FindByNameAsync(parsed.Arguments[0]) ?? throw new NotFoundException("User not found.");
    await users.SetLockoutEndDateAsync(user, null);
    await users.ResetAccessFailedCountAsync(user);
    await AuditAsync(scope.ServiceProvider, "user.unlocked", user);
    Console.WriteLine($"User '{user.UserName}' unlocked.");
    return 0;
}

static async Task<int> ResetPasswordAsync(IServiceProvider services, ParsedCommand parsed)
{
    if (parsed.Arguments.Count == 0) return Fail("Usage: contextindex reset-password <user>");
    using var scope = services.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var user = await users.FindByNameAsync(parsed.Arguments[0]) ?? throw new NotFoundException("User not found.");
    var password = Environment.GetEnvironmentVariable("CONTEXTINDEX_ADMIN_PASSWORD") ?? ReadPassword("New password (min. 12 characters): ");
    var token = await users.GeneratePasswordResetTokenAsync(user);
    var result = await users.ResetPasswordAsync(user, token, password);
    if (!result.Succeeded) return Fail(string.Join(" ", result.Errors.Select(e => e.Description)));
    await users.SetLockoutEndDateAsync(user, null);
    await users.ResetAccessFailedCountAsync(user);
    // The last resort: the old recovery codes stop working and the user saves a new set at the next sign-in.
    await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().RequireNewCodesAsync(user, CancellationToken.None,
        "contextindex reset-password: new codes at the next sign-in; channel=cli", "cli");
    await users.UpdateSecurityStampAsync(user);
    await AuditAsync(scope.ServiceProvider, "user.password-reset", user);
    Console.WriteLine("Password reset; the account is unlocked and existing sessions are signed out.");
    if (user.ExternalProvider is null) Console.WriteLine("At the next sign-in the user saves a new set of recovery codes (the old ones no longer work).");
    return 0;
}

// The last resort when a user lost every second factor and the recovery codes (docs/SECURITY.md, "Sign-in methods").
static async Task<int> ResetSignInMethodsAsync(IServiceProvider services, ParsedCommand parsed)
{
    if (parsed.Arguments.Count == 0) return Fail("Usage: contextindex reset-sign-in-methods <user>");
    using var scope = services.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var user = await users.FindByNameAsync(parsed.Arguments[0]) ?? throw new NotFoundException("User not found.");
    if (user.ExternalProvider is not null) return Fail("The account signs in with an identity provider; its sign-in methods are managed there.");
    await scope.ServiceProvider.GetRequiredService<ContextIndex.Modules.Identity.SignIn.SignInMethodService>().ResetCoreAsync(user, "", null,
        "contextindex reset-sign-in-methods (command-line tool)", CancellationToken.None);
    Console.WriteLine($"The second factors and passkeys of '{user.UserName}' were removed; existing sessions are signed out.");
    Console.WriteLine("At the next sign-in the user saves a new set of recovery codes and sets up a second factor again if one is required.");
    return 0;
}

// Account changes made with direct access to the data directory are security-relevant too: record them in the audit log.
static Task AuditAsync(IServiceProvider services, string action, ApplicationUser user) =>
    services.GetRequiredService<ContextIndex.Core.Auditing.IAuditLog>().WriteAsync(new ContextIndex.Core.Auditing.AuditEvent
    {
        Action = action, Target = user.UserName, Details = "command-line tool",
    });

static async Task<int> ModelsAsync(IServiceProvider services, ParsedCommand parsed)
{
    var downloads = services.GetRequiredService<ModelDownloadService>();
    var sub = parsed.Arguments.FirstOrDefault() ?? "list";
    var modelId = parsed.Arguments.Skip(1).FirstOrDefault() ?? ModelCatalog.DefaultModelId;
    switch (sub)
    {
        case "list":
            foreach (var m in ModelCatalog.Models)
            {
                var state = downloads.GetState(m.Id);
                Console.WriteLine($"{m.Id}  {(state.Installed ? "installed" : "not installed")}  {m.TotalBytes / 1024 / 1024} MB  {m.DisplayName}  " +
                                  $"[{m.Recommendation}; {m.License}{(m.RequiresLicenseAcceptance ? ", needs --accept-license" : "")}]");
            }
            // Models installed from Hugging Face (Administration > Embedding models): listed with their source; installed through the web UI or the API.
            foreach (var hf in HfEmbeddingModels.Manifests)
                Console.WriteLine($"{hf.Id}  installed  {hf.TotalBytes / 1024 / 1024} MB  {hf.DisplayName}  " +
                                  $"[Hugging Face {hf.Repository}@{hf.Revision[..12]} {hf.OnnxPath}; {hf.Dimensions} dimensions; {hf.License}]");
            return 0;
        case "download":
            var model = ModelCatalog.Find(modelId) ?? throw new ArgumentException($"Unknown model '{modelId}'.");
            if (model.RequiresLicenseAcceptance && !parsed.Has("accept-license"))
                return Fail($"'{model.Id}' is licensed under the {model.License} ({model.LicenseUrl}). Read the terms and repeat with --accept-license to accept them.");
            if (model.RequiresLicenseAcceptance)
                await services.GetRequiredService<ContextIndex.Core.Auditing.IAuditLog>().WriteAsync(new ContextIndex.Core.Auditing.AuditEvent
                {
                    Action = "model.license-accepted", Target = model.Id, Details = $"{model.License} ({model.LicenseUrl}); command-line tool",
                });
            var last = -1;
            await downloads.DownloadAsync(model, CancellationToken.None, new Progress<double>(p =>
            {
                var pct = (int)(p * 100);
                if (pct / 5 != last / 5) { last = pct; Console.Error.Write($"\r{pct,3}%"); }
            }), licenseAccepted: true);
            Console.Error.WriteLine();
            Console.WriteLine($"Model '{model.Id}' installed and verified. A running server embeds pending chunks with its next indexing run.");
            return 0;
        case "delete":
            if (ModelCatalog.Find(modelId) is null) throw new ArgumentException($"Unknown model '{modelId}'.");
            var deleted = downloads.Delete(modelId);
            if (deleted)
                await services.GetRequiredService<ContextIndex.Core.Auditing.IAuditLog>().WriteAsync(new ContextIndex.Core.Auditing.AuditEvent
                {
                    Action = "model.deleted", Target = modelId, Details = "command-line tool",
                });
            Console.WriteLine(deleted ? $"Model '{modelId}' deleted. Its vectors are removed by maintenance once no profile uses it." : $"Model '{modelId}' is not installed.");
            return deleted ? 0 : 1;
        case "verify":
            var (valid, message) = await downloads.VerifyAsync(modelId, CancellationToken.None);
            Console.WriteLine(message);
            return valid ? 0 : 1;
        default:
            return Fail("Usage: contextindex models [list|download|verify|delete] [model] [--accept-license]");
    }
}

static async Task<int> InfoAsync(IServiceProvider services)
{
    var composition = services.GetRequiredService<EffectiveDatabase>();
    var paths = services.GetRequiredService<ContextIndex.Infrastructure.Configuration.DataPaths>();
    using var scope = services.CreateScope();
    var projects = await scope.ServiceProvider.GetRequiredService<ProjectService>().ListAsync(AccessScope.LocalAdministrator("cli"));
    var build = ContextIndex.Core.Versioning.ProductInfo.Current;
    var downloads = services.GetRequiredService<ModelDownloadService>();
    // JSON, the only format of info (--json says so explicitly): the facts of `version` (build time, runtime, plugin API) and of
    // `models list` as well, every property camelCase, and the version's '+' written as is (the default encoder escaped it).
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        version = build.Version, channel = build.Channel, commit = build.Commit,
        buildTime = build.BuildTimestamp?.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
        buildTimeApproximate = build.BuildTimestampApproximate,
        runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
        runtimeIdentifier = ContextIndex.Core.Versioning.ProductInfo.RuntimeIdentifier,
        pluginApi = ContextIndex.Core.Plugins.PluginSdk.ApiVersion,
        dataDirectory = paths.DataDirectory, database = composition.Provider.ToString(), databaseSource = composition.Source,
        connection = DatabaseBootstrap.Redact(composition.ConnectionString), projects = projects.Count,
        models = ModelCatalog.Available.Select(m => new { id = m.Id, displayName = m.DisplayName, installed = downloads.GetState(m.Id).Installed }),
    }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    return 0;
}

static string ReadPassword(string prompt)
{
    if (Console.IsInputRedirected) throw new InvalidOperationException("Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.");
    Console.Error.Write(prompt);
    var buffer = new System.Text.StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter) break;
        if (key.Key == ConsoleKey.Backspace) { if (buffer.Length > 0) buffer.Length--; continue; }
        if (!char.IsControl(key.KeyChar)) buffer.Append(key.KeyChar);
    }
    Console.Error.WriteLine();
    return buffer.ToString();
}
