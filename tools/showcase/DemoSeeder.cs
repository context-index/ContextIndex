// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Net.Http.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Identity;
using ContextIndex.Showcase.Corpus;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;

namespace ContextIndex.Showcase;

/// <summary>
/// Seeds the demo installation: Git repositories with generated and handwritten sources, projects (with links), the embedding
/// model, a few rounds of commits and incremental index runs (the dashboard's throughput history), and real usage through the REST
/// API and the MCP endpoint with an API key (search requests, latency, MCP tool calls).
/// </summary>
public sealed class DemoSeeder(DemoHost host, ShowcaseOptions options, Action<string> log)
{
    public const string EmbeddingModel = "multilingual-e5-small";

    private static readonly (string Name, string Email)[] Authors =
    [
        ("Alex Morgan", "alex.morgan@example.com"),
        ("Priya Raman", "priya.raman@example.com"),
        ("Jonas Weber", "jonas.weber@example.com"),
        ("Lena Novak", "lena.novak@example.com"),
        ("Samuel Okafor", "samuel.okafor@example.com"),
    ];

    private static readonly Dictionary<string, string[]> Links = new()
    {
        ["customer-portal"] = ["payments-gateway", "design-system"],
        ["mobile-banking-app"] = ["payments-gateway"],
        ["analytics-pipeline"] = ["payments-gateway", "inventory-service"],
        ["inventory-service"] = ["payments-gateway"],
    };

    public string SourcesRoot => Path.Combine(options.WorkDirectory, "sources");

    public async Task SeedAsync()
    {
        await host.EnsureAdministratorAsync();
        await InstallEmbeddingModelAsync();

        log("Writing demo repositories");
        if (Directory.Exists(SourcesRoot)) DeleteDirectory(SourcesRoot);
        foreach (var project in DemoProjects.All) WriteRepositories(project);

        log("Creating projects");
        // Linked projects must exist first: create the projects without links, then add the links.
        foreach (var project in DemoProjects.All) await host.CreateProjectAsync(ToProject(project));
        await host.WithScopeAsync(async sp =>
        {
            var service = sp.GetRequiredService<ContextIndex.Modules.Projects.ProjectService>();
            foreach (var (id, targets) in Links)
            {
                var project = (await service.GetAsync(DemoHost.AdminScope, id, CancellationToken.None))!;
                project.Links = targets.Select(t => new ProjectLink { ProjectId = id, LinkedProjectId = t, Kind = ProjectLinkKind.DependsOn }).ToList();
                await service.UpdateAsync(DemoHost.AdminScope, project, CancellationToken.None);
            }
        });

        log("Indexing (initial runs)");
        foreach (var project in DemoProjects.All) await IndexAsync(project.Id);

        // Small follow-up commits and incremental runs: the throughput chart and the activity list show a working history.
        for (var round = 1; round <= 2; round++)
        {
            log($"Commit round {round} and incremental runs");
            foreach (var project in DemoProjects.All.Where((_, i) => (i + round) % 3 != 0))
            {
                Evolve(project, round);
                await IndexAsync(project.Id);
            }
        }

        await GenerateUsageAsync();
    }

    private async Task IndexAsync(string projectId)
    {
        var run = await host.IndexAndWaitAsync(projectId, TimeSpan.FromMinutes(15));
        log($"  {projectId}: {run.Status}, {run.FilesAdded + run.FilesChanged} files, {run.ChunksEmbedded} chunks embedded");
        if (run.Status is not (IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors))
            throw new InvalidOperationException($"Indexing {projectId} ended with {run.Status}: {run.Error}");
    }

    // ------------------------------------------------------------------ embedding model

    public async Task InstallEmbeddingModelAsync()
    {
        if (options.HashEmbeddings)
        {
            log("Using deterministic hash embeddings (--hash-embeddings)");
            await host.WithScopeAsync(async sp =>
            {
                var profiles = sp.GetRequiredService<IEmbeddingProfileStore>();
                var profile = (await profiles.GetDefaultAsync())!;
                profile.Provider = HashEmbeddingProviderFactory.Id;
                profile.Model = "hash";
                profile.Dimensions = 64;
                profile.Revision = null;
                profile.QueryPrefix = profile.PassagePrefix = null;
                await profiles.SaveAsync(profile);
                sp.GetRequiredService<IEmbeddingService>().Invalidate();
            });
            return;
        }

        var paths = host.Services.GetRequiredService<IDataPaths>();
        var model = ModelCatalog.Find(EmbeddingModel) ?? throw new InvalidOperationException($"{EmbeddingModel} is not in the model catalog.");
        var folder = ModelCatalog.SafeDirectoryName(model.Id);
        var installed = Path.Combine(paths.ModelsDirectory, folder);
        var cache = Path.Combine(options.CacheDirectory, "models", folder);
        if (Directory.Exists(cache) && model.Files.All(f => File.Exists(Path.Combine(cache, f.LocalName))))
        {
            log($"Embedding model {model.Id} from the cache");
            CopyDirectory(cache, installed);
        }
        else
        {
            log($"Downloading embedding model {model.Id} ({model.TotalBytes / 1_000_000} MB, once; cached in {options.CacheDirectory})");
            await host.Services.GetRequiredService<ModelDownloadService>().DownloadAsync(model, CancellationToken.None, licenseAccepted: true);
            CopyDirectory(installed, cache);
        }
        host.Services.GetRequiredService<IEmbeddingService>().Invalidate();
    }

    // ------------------------------------------------------------------ repositories

    private string RepositoryPath(DemoProject project) => Path.Combine(SourcesRoot, project.Id);
    private string HandbookPath(DemoProject project) => Path.Combine(SourcesRoot, project.Id + "-handbook");

    private void WriteRepositories(DemoProject project)
    {
        var repo = RepositoryPath(project);
        DemoSourceWriter.Write(project, repo);
        CopyDirectory(Path.Combine(options.ToolDirectory, "demo-content", project.Id), repo);
        InitRepository(repo, project.Branch);
        if (project.SeparateDocsFolder)
        {
            var handbook = HandbookPath(project);
            CopyDirectory(Path.Combine(options.ToolDirectory, "demo-content", project.Id + ".docs"), handbook);
            InitRepository(handbook, "main");
        }
    }

    private Project ToProject(DemoProject p)
    {
        // Code (the repository) and documentation (the separate handbook repository, or the repository's docs folder).
        var folders = new List<SourceFolder>
        {
            new() { Name = "code", Path = RepositoryPath(p), Kind = SourceKind.Code, GitMode = GitMode.Auto },
            new()
            {
                Name = "docs", Path = p.SeparateDocsFolder ? HandbookPath(p) : Path.Combine(RepositoryPath(p), "docs"),
                Kind = SourceKind.Documentation, GitMode = GitMode.Auto,
            },
        };
        return new Project
        {
            Id = p.Id, Name = p.Name, Description = p.Description, IndexingMode = IndexingMode.Manual,
            Folders = folders,
        };
    }

    private void InitRepository(string path, string branch)
    {
        Git(path, "init", "-q", "-b", branch);
        Git(path, "add", "-A");
        Commit(path, "Initial import", 0, daysAgo: 21);
    }

    /// <summary>A small, plausible change per project and round, committed by one of the demo authors.</summary>
    private void Evolve(DemoProject project, int round)
    {
        var repo = RepositoryPath(project);
        var type = project.Types[(round * 3 + project.Id.Length) % project.Types.Count];
        var notes = Path.Combine(repo, "docs", "changelog.md");
        Directory.CreateDirectory(Path.GetDirectoryName(notes)!);
        File.AppendAllText(notes, round == 1
            ? $"# Changelog\n\n## {project.Branch} – sprint 41\n\n- {type.Name}: validation messages name the field.\n"
            : $"\n## {project.Branch} – sprint 42\n\n- {type.Name}: list endpoints return the newest entries first.\n");
        foreach (var file in Directory.EnumerateFiles(repo, "*" + type.Name + "*", SearchOption.AllDirectories).Take(round + 1))
            File.AppendAllText(file, Comment(file, round == 1 ? "Reviewed for the sprint 41 release." : "Covered by the sprint 42 regression suite."));
        Git(repo, "add", "-A");
        Commit(repo, round == 1 ? $"{type.Name}: clearer validation messages" : $"{type.Name}: newest entries first", round, daysAgo: 7 - round * 3);
    }

    private static string Comment(string file, string text) => Path.GetExtension(file) switch
    {
        ".sql" => $"\n-- {text}\n",
        ".py" or ".yml" or ".yaml" or ".toml" => $"\n# {text}\n",
        ".md" => $"\n<!-- {text} -->\n",
        ".css" => $"\n/* {text} */\n",
        _ => $"\n// {text}\n",
    };

    private static void Commit(string path, string message, int authorIndex, int daysAgo)
    {
        var (name, email) = Authors[(authorIndex + path.Length) % Authors.Length];
        var date = DateTimeOffset.UtcNow.AddDays(-Math.Max(daysAgo, 0)).AddHours(-3).ToString("yyyy-MM-ddTHH:mm:sszzz");
        Git(path, new Dictionary<string, string> { ["GIT_AUTHOR_DATE"] = date, ["GIT_COMMITTER_DATE"] = date },
            "-c", $"user.name={name}", "-c", $"user.email={email}", "-c", "commit.gpgsign=false", "commit", "-q", "-m", message);
    }

    private static void Git(string path, params string[] args) => Git(path, new Dictionary<string, string>(), args);

    private static void Git(string path, Dictionary<string, string> environment, params string[] args)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = path, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        foreach (var (key, value) in environment) start.Environment[key] = value;
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', args)} failed in {path}: {error.Result}");
    }

    // ------------------------------------------------------------------ usage (REST search, MCP)

    private static readonly string[] SearchQueries =
    [
        "How are duplicate payment requests prevented?", "idempotency key retention", "webhook signature verification", "refund stuck in pending",
        "transactional outbox", "ledger entries for a refund", "payout schedule", "dispute evidence due date",
        "stock reservation expiry", "reorder point replenishment", "cycle count variance", "warehouse time zone",
        "invoice status paid", "useSubscriptions hook", "support ticket priority", "OIDC session cookie",
        "telemetry ingestion batching", "geofence enter exit events", "speeding alert rule", "maintenance task due",
        "data retention page views", "net revenue definition", "cohort retention", "pseudonymized customer ids",
        "focus ring token", "Dialog focus trap", "Button variants", "contrast WCAG AA",
        "offline mode cached transactions", "transfer status rejected", "card frozen", "biometric sign-in",
        "PaymentIntentService CaptureAsync", "payment_intents table", "StockLevel reserved quantity", "TelemetryPoint speed",
    ];

    private async Task GenerateUsageAsync()
    {
        log("Generating usage (REST searches and MCP tool calls)");
        var user = await host.EnsureAdministratorAsync();
        var key = await host.WithScopeAsync(sp => sp.GetRequiredService<ApiKeyService>().CreateAsync(
            AccessScope.LocalAdministrator("showcase") with { UserId = user.Id, DisplayName = user.DisplayName }, "Coding agent (MCP)", null, 90, null,
            CancellationToken.None));

        using var http = new HttpClient { BaseAddress = host.BaseUri };
        http.DefaultRequestHeaders.Add("X-Api-Key", key.Secret);
        foreach (var (query, i) in SearchQueries.Select((q, i) => (q, i)))
        {
            var mode = (i % 4) switch { 0 => "keyword", 1 => "semantic", _ => "hybrid" };
            using var response = await http.GetAsync($"/api/v1/search?q={Uri.EscapeDataString(query)}&mode={mode}");
            if (!response.IsSuccessStatusCode) log($"  search '{query}': HTTP {(int)response.StatusCode}");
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
            ("search_knowledge", new() { ["query"] = "How does the gateway prevent duplicate charges?" }),
            ("search_knowledge", new() { ["query"] = "webhook retry backoff" }),
            ("search_knowledge", new() { ["query"] = "stock reservation expiry", ["projectIds"] = new[] { "inventory-service" } }),
            ("find_entities", new() { ["name"] = "PaymentIntent" }),
            ("find_entities", new() { ["name"] = "StockReservation" }),
            ("get_table_details", new() { ["table"] = "payment_intents", ["projectIds"] = new[] { "payments-gateway" } }),
            ("analyze_impact", new() { ["entity"] = "payment_intents", ["projectIds"] = new[] { "payments-gateway" } }),
            ("get_architecture_map", new() { ["projectIds"] = new[] { "payments-gateway" } }),
            ("get_cross_project_map", new()),
            ("search_knowledge", new() { ["query"] = "speeding alert rule" }),
            ("search_knowledge", new() { ["query"] = "design token for focus ring" }),
            ("get_table_details", new() { ["table"] = "stock_reservations", ["projectIds"] = new[] { "inventory-service" } }),
            ("search_knowledge", new() { ["query"] = "offline mode cached transactions" }),
        };
        foreach (var (tool, arguments) in calls)
        {
            try { await mcp.CallToolAsync(tool, arguments); }
            catch (Exception ex) { log($"  MCP {tool}: {ex.Message}"); }
        }
    }

    // ------------------------------------------------------------------ files

    public static void CopyDirectory(string source, string target)
    {
        if (!Directory.Exists(source)) return;
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, true);
        }
    }

    public static void DeleteDirectory(string path)
    {
        // Git marks object files read-only.
        foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(path, true);
    }
}
