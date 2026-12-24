// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using ContextIndex.Core.Projects;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Knowledge.Projects;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// <c>contextindex projects ...</c>: the project pages (create, settings, folders, links, schedule, embedding model, database, Git, structure)
/// in local mode (directly on the data directory; a running server on it is signalled) and remote mode (the HTTP API).
/// </summary>
public static class ProjectCommands
{
    private static readonly CliOption Name = CliOption.Text("name", "text", "The display name.");
    private static readonly CliOption Description = CliOption.Text("description", "text", "The description.");
    private static readonly CliOption Schedule = CliOption.Text("schedule", "mode", "Indexing: Manual, Interval, Watch or Inherit (the system default).");
    private static readonly CliOption Interval = CliOption.Text("interval-minutes", "n", "Interval schedule: minutes between runs (1-10080).");
    private static readonly CliOption GpuLimit = CliOption.Text("gpu-limit", "percent|inherit",
        "GPU limit of this project's indexing runs, 10-100 % (100 = no limit; above 80 % prints a warning); inherit uses the Embedding or system limit.");
    private static readonly CliOption CpuLimit = CliOption.Text("cpu-limit", "percent|inherit",
        "CPU limit of this project's indexing runs, 10-100 % (lowers its workers; the Indexing CPU limit still applies); inherit uses the feature limit.");
    private static readonly CliOption MaxFileSize = CliOption.Text("max-file-size", "size|inherit",
        "Maximum size of an indexed file: 512KB, 256MB, 2GB or a number of KB (1 KB to 4 GB; above 50 MB prints a warning); inherit uses the server default.");
    private static readonly CliOption EmbeddingProfile = CliOption.Text("embedding-profile", "id", "The embedding profile (\"default\" follows the system default).");
    private static readonly CliOption EmbeddingModel = CliOption.Text("embedding-model", "id", "An installed catalog embedding model (its preset profile is created when needed).");
    private static readonly CliOption Folder = CliOption.Text("folder", "spec", "A source folder: " + FolderSpecification.Syntax + ". Without kind= the kind is chosen from the files.", repeatable: true);

    public static IEnumerable<CliCommand> All()
    {
        yield return new("projects list", "", "List the projects with their folders.", CliModes.Both, [], "GET /api/v1/manage/projects", [], ListAsync);
        yield return new("projects show", "<id>", "Show a project's configuration (folders, links, schedule, embedding profile).", CliModes.Both, [],
            "GET /api/v1/manage/projects/{id}", [], ShowAsync);
        yield return Api.Get("projects stats", "<id>", "Statistics of a project (documents, chunks, entities, last indexing).", "GET /api/v1/projects/{projectId}",
            c => $"api/v1/projects/{E(c.Argument(0, "project id"))}");
        yield return new("projects add", "<id>", "Create a project (and its knowledge database).", CliModes.Both,
        [
            Name, Description, Schedule, Interval, Folder,
            CliOption.Text("storage", "provider", "The project database: sqlite, postgresql or shared (default: the installation default)."),
            CliOption.Flag("sqlite-fallback", "Use SQLite when PostgreSQL cannot provision the database (confirmed and audited)."),
            EmbeddingProfile, EmbeddingModel, CliOption.Flag("index", "Queue (remote) or run (local: use 'contextindex index') the first indexing run."),
        ], "POST /api/v1/manage/projects", ["project.created", "project.storage.provisioned"], AddAsync,
            Details: "Folder kind: kind=code, kind=documentation or kind=mixed; without it the folder's files decide (mostly code, mostly documentation, or " +
                     "a real share of both: mixed; a remote mirror: mixed). A folder that cannot be read here needs kind=.");
        yield return new("projects update", "<id>", "Change a project's name, description, schedule, enabled state or embedding model.", CliModes.Both,
            [Name, Description, Schedule, Interval, CliOption.Text("enabled", "true|false", "Enable or disable the project."), EmbeddingProfile, EmbeddingModel,
                GpuLimit, CpuLimit, MaxFileSize],
            "PUT /api/v1/manage/projects/{id}", ["project.updated"], UpdateAsync);
        yield return new("projects enable", "<id>", "Enable a project (indexed by its schedule and searchable).", CliModes.Both, [], "PUT /api/v1/manage/projects/{id}",
            ["project.updated"], c => ModifyAsync(c, p => p.Enabled = true, null));
        yield return new("projects disable", "<id>", "Disable a project (not indexed; its documents are not searched).", CliModes.Both, [], "PUT /api/v1/manage/projects/{id}",
            ["project.updated"], c => ModifyAsync(c, p => p.Enabled = false, null));
        yield return new("projects remove", "<id>", "Delete a project, its databases and its index data (source files are never touched).", CliModes.Both,
            [
                CliOption.Flag("no-wait", "Remote: return once the server has started the deletion (check it with 'projects deletion')."),
                CliOption.Text("timeout", "minutes", $"Remote: how long to wait for the deletion (default {DefaultRemoveWaitMinutes}); it continues on the server after that."),
            ],
            "DELETE /api/v1/manage/projects/{id}", ["project.deletion-requested", "project.deleted"], RemoveAsync, Confirm: true,
            Details: "Sends exactly one DELETE; the server deletes in the background (cancels indexing, removes the SQLite files or PostgreSQL databases, " +
                     "then the project) and the command waits by polling the deletion status. Interrupting the command never interrupts the deletion. " +
                     "Running it again joins a running deletion or retries a failed one.");
        yield return new("projects deletion", "<id>", "The state of a project deletion (pending, running, failed with the reason, or completed).", CliModes.Both, [],
            "GET /api/v1/manage/projects/{id}/deletion", [], DeletionAsync);
        yield return new("projects folders list", "<id>", "List a project's source folders.", CliModes.Both, [], "GET /api/v1/manage/projects/{id}", [], FoldersListAsync);
        yield return new("projects folders add", "<id>", "Add source folders to a project.", CliModes.Both, [Folder], "PUT /api/v1/manage/projects/{id}",
            ["project.updated"], FoldersAddAsync);
        yield return new("projects folders update", "<id> <folder>", "Change a source folder (path, kind, Git, scope, file rules).", CliModes.Both,
        [
            CliOption.Text("path", "path", "The folder path (as the server sees it)."), CliOption.Text("kind", "kind", "documentation, code or mixed."),
            CliOption.Text("enabled", "true|false", "Enable or disable the folder."), CliOption.Text("git", "mode", "Auto, WorkingTree, Ref, RemoteMirror or None."),
            CliOption.Text("ref", "ref", "A branch, tag or commit (Ref and RemoteMirror)."), CliOption.Text("remote", "url", "The repository of a remote mirror."),
            CliOption.Text("scope", "scope", "local or approved."),
            CliOption.Text("include-extension", "ext", "Index only these extensions (repeatable or comma-separated; \"default\" clears).", repeatable: true),
            CliOption.Text("exclude", "pattern", "Exclude files matching this .gitignore-style pattern (repeatable; \"none\" clears).", repeatable: true),
            CliOption.Text("gitignore", "true|false", "Respect .gitignore files."),
            CliOption.Text("max-file-size-kb", "n", "Skip files larger than this many KB (0: the project's or the server's limit)."),
            CliOption.Text("max-file-size", "size|inherit", "Maximum size of an indexed file of this folder: 512KB, 256MB, 2GB (1 KB to 4 GB); inherit uses the project's or the server's limit."),
        ], "PUT /api/v1/manage/projects/{id}", ["project.updated"], FoldersUpdateAsync);
        yield return new("projects file-limits", "<id>", "Files the latest run (or --run) skipped or indexed with a limit, and each folder's maximum file size.", CliModes.Both,
            [CliOption.Text("run", "run-id", "A given run instead of the project's latest finished run.")],
            "GET /api/v1/monitoring/projects/{projectId}/file-limits", [], FileLimitsAsync,
            Details: "Reasons: size (larger than the limit: raise it with 'projects file-size-limit'), binary, generated, encoding, analyzer (structure recorded " +
                     "in part) and embedding (chunks beyond the per-file embedding limit stay keyword-only). Remote with --run: " +
                     "GET /api/v1/monitoring/indexing/runs/{runId}/file-limits.");
        yield return new("projects file-size-limit", "<id> <size|inherit>", "Set the maximum file size of the project or of one folder (--folder).", CliModes.Both,
            [CliOption.Text("folder", "name", "The source folder (default: the project's own limit).")],
            "PUT /api/v1/manage/projects/{id}/file-size-limit", ["project.file-size-limit-changed"], FileSizeLimitAsync,
            Details: "Sizes: 512KB, 256MB, 2GB or a number of KB, 1 KB to 4 GB; inherit: a folder uses the project's limit, the project the server default " +
                     "(256 MB unless changed). Above 50 MB a warning is printed: indexing time, disk space and embedding cost grow with the size. The change " +
                     "queues a run (server) that indexes the files the old limit skipped; locally, run 'contextindex index <id>'.");
        yield return new("projects folders remove", "<id> <folder>", "Remove a source folder and its index data (the files stay).", CliModes.Both, [],
            "PUT /api/v1/manage/projects/{id}", ["project.updated"], FoldersRemoveAsync, Confirm: true);
        yield return new("projects links list", "<id>", "List a project's links to other projects.", CliModes.Both, [], "GET /api/v1/manage/projects/{id}", [], LinksListAsync);
        yield return new("projects links add", "<id> <target>", "Link a project to another (both must be manageable).", CliModes.Both,
            [CliOption.Text("kind", "kind", "DependsOn (default), SharesDatabase or Related.")], "PUT /api/v1/manage/projects/{id}", ["project.updated"], LinksAddAsync);
        yield return new("projects links remove", "<id> <target>", "Remove a link.", CliModes.Both, [], "PUT /api/v1/manage/projects/{id}", ["project.updated"],
            LinksRemoveAsync);
        yield return new("projects git", "<id>", "Git branch, commit, worktrees and uncommitted changes of the project's folders.", CliModes.Both, [],
            "GET /api/v1/manage/projects/{id}/git", [], GitAsync);
        yield return new("projects structure", "<id>", "Sub-projects (solutions, packages, modules) with dependencies, entry points, tests and the folder tree.",
            CliModes.Both, [CliOption.Text("depth", "n", "Folder tree depth (default 2, 0 omits it)."), CliOption.Flag("packages", "List external packages.")],
            "GET /api/v1/projects/{projectId}/structure", [], StructureAsync);

        // Embedding models of projects (Administration → AI models → Projects).
        yield return Api.Get("projects embedding list", "", "The embedding model of every project and the choices.", "GET /api/v1/admin/project-embeddings",
            c => RemoteApi.Query("api/v1/admin/project-embeddings", ("search", c.Value("search"))), ["projectId", "projectName", "profileId", "isDefault", "pendingChunks"],
            [CliOption.Text("search", "text", "Filter by project, profile, provider or model.")]);
        yield return Api.Send("projects embedding preview", "", "Preview changing the embedding model of projects (chunks to re-embed, time, storage). Changes nothing.",
            "POST /api/v1/admin/project-embeddings/preview", [], _ => "api/v1/admin/project-embeddings/preview", EmbeddingChange, EmbeddingChangeOptions);
        yield return Api.Send("projects embedding change", "", "Change the embedding model of selected or all projects and queue re-embedding.",
            "POST /api/v1/admin/project-embeddings/change", ["project.embedding-changed", "project.embedding-bulk-changed"], _ => "api/v1/admin/project-embeddings/change",
            EmbeddingChange, EmbeddingChangeOptions,
            confirm: c => c.Has("all") ? "Change the embedding model of ALL projects?" : $"Change the embedding model of {string.Join(", ", c.Values("project"))}?");

        // The project database (the Database panel of a project).
        yield return Api.Get("projects storage show", "<id>", "The project's database: provider, health, size, migration.", "GET /api/v1/manage/projects/{projectId}/storage",
            c => $"api/v1/manage/projects/{E(c.Argument(0, "project id"))}/storage");
        yield return Api.Send("projects storage check", "<id>", "Check the connection of the project's database.", "POST /api/v1/manage/projects/{projectId}/storage/check", [],
            c => $"api/v1/manage/projects/{E(c.Argument(0, "project id"))}/storage/check");
        yield return Api.Send("projects storage plan", "<id>", "Plan moving the project to another database (checks the target; changes nothing).",
            "POST /api/v1/manage/projects/{projectId}/storage/plan", [], c => $"api/v1/manage/projects/{E(c.Argument(0, "project id"))}/storage/plan",
            c => Body(c, ("targetProvider", "target", OptionKind.Text), ("method", "method", OptionKind.Text)), StorageOptions);
        yield return Api.Send("projects storage change", "<id>", "Move the project to another database (copy or re-index); you type the project id to confirm.",
            "POST /api/v1/manage/projects/{projectId}/storage/change", ["project.storage.change-started"],
            c => $"api/v1/manage/projects/{E(c.Argument(0, "project id"))}/storage/change",
            c => Body(c, ("targetProvider", "target", OptionKind.Text), ("method", "method", OptionKind.Text)).Also(b =>
            {
                b["confirmed"] = true;
                b["confirmProjectName"] = TypedConfirmation(c, c.Argument(0, "project id"));
            }), StorageOptions);
        yield return Api.Send("projects storage revert", "<id>", "Switch the project back to its previous database.", "POST /api/v1/manage/projects/{projectId}/storage/revert",
            ["project.storage.reverted"], c => $"api/v1/manage/projects/{E(c.Argument(0, "project id"))}/storage/revert",
            c => new JsonObject { ["storageId"] = c.Value("storage-id"), ["confirmProjectName"] = TypedConfirmation(c, c.Argument(0, "project id")) },
            [CliOption.Text("storage-id", "id", "The retired database to reactivate (default: the latest).")]);
        yield return Api.Send("projects storage purge-shared-copy", "<id>", "Remove the project's copy in the shared database.",
            "POST /api/v1/manage/projects/{projectId}/storage/purge-shared-copy", ["project.storage.shared-copy-removed"],
            c => $"api/v1/manage/projects/{E(c.Argument(0, "project id"))}/storage/purge-shared-copy",
            c => new JsonObject { ["confirmProjectName"] = TypedConfirmation(c, c.Argument(0, "project id")) });

        // The search index of ContextIndex Engine beside the project's own tables (off by default).
        yield return Api.Get("projects storage engine-index show", "<id>", "The project's search index of ContextIndex Engine: state, builds, last rebuild.",
            "GET /api/v1/manage/projects/{projectId}/storage/engine-index", c => $"api/v1/manage/projects/{E(c.Argument(0, "project id"))}/storage/engine-index");
        yield return Api.Send("projects storage engine-index rebuild", "<id>", "Build the search index from the stored content and check it (searches do not change yet).",
            "POST /api/v1/manage/projects/{projectId}/storage/engine-index/rebuild", ["project.storage.engine-index-rebuild-started"],
            c => $"api/v1/manage/projects/{E(c.Argument(0, "project id"))}/storage/engine-index/rebuild");
        yield return Api.Send("projects storage engine-index confirm", "<id>", "Let searches of the project use the rebuilt search index.",
            "POST /api/v1/manage/projects/{projectId}/storage/engine-index/confirm", ["project.storage.engine-index-confirmed"],
            c => $"api/v1/manage/projects/{E(c.Argument(0, "project id"))}/storage/engine-index/confirm",
            confirm: c => $"Let searches of project {c.Argument(0, "project id")} use the rebuilt search index?");
        yield return Api.Send("projects storage engine-index revert", "<id>", "Let searches use the project's own tables again and delete the search index.",
            "POST /api/v1/manage/projects/{projectId}/storage/engine-index/revert", ["project.storage.engine-index-reverted"],
            c => $"api/v1/manage/projects/{E(c.Argument(0, "project id"))}/storage/engine-index/revert",
            confirm: c => $"Delete the search index of project {c.Argument(0, "project id")} and search its own tables again?");
    }

    private static readonly CliOption[] StorageOptions =
    [
        CliOption.Text("target", "provider", "sqlite, postgresql or shared."), CliOption.Text("method", "method", "copy (default) or reindex."), CliGlobalOptions.Yes,
    ];

    private static readonly CliOption[] EmbeddingChangeOptions =
    [
        CliOption.Text("project", "id", "A project to change (repeatable).", repeatable: true), CliOption.Flag("all", "Every project (needs the typed confirmation CHANGE ALL)."),
        CliOption.Flag("keep-own-profiles", "With --all: only projects that follow the default."), CliOption.Text("profile", "id", "The target profile."),
        CliOption.Text("model", "id", "The target catalog model."), CliOption.Flag("use-default", "Follow the system default."),
        CliOption.Text("reembed", "true|false", "Queue re-embedding runs (default true)."),
    ];

    private static JsonNode EmbeddingChange(CliContext c)
    {
        var body = Body(c, ("projectIds", "project", OptionKind.List), ("allProjects", "all", OptionKind.Flag), ("keepOwnProfiles", "keep-own-profiles", OptionKind.Flag),
            ("profileId", "profile", OptionKind.Text), ("embeddingModel", "model", OptionKind.Text), ("useDefault", "use-default", OptionKind.Flag),
            ("reembed", "reembed", OptionKind.Bool));
        if (c.Has("all") && c.Command.Name.EndsWith("change", StringComparison.Ordinal))
            body["confirmation"] = c.Has("yes") ? "CHANGE ALL" : TypedConfirmation(c, "CHANGE ALL");
        return body;
    }

    /// <summary>A typed confirmation like the dialog's (the project id, CHANGE ALL, DELETE); --yes types it.</summary>
    public static string TypedConfirmation(CliContext c, string expected)
    {
        if (c.Has("yes")) return expected;
        if (c.InputRedirected) throw new CliException($"Type '{expected}' to confirm: repeat with --yes (no terminal to ask on).");
        c.Error.Write($"This cannot be undone easily. Type '{expected}' to confirm: ");
        var typed = c.In.ReadLine()?.Trim();
        if (typed != expected) throw new CliException("Not confirmed.", CliExitCodes.Negative);
        return expected;
    }

    private static JsonObject Also(this JsonObject body, Action<JsonObject> change)
    {
        change(body);
        return body;
    }

    private static Core.Security.AccessScope Admin => CliIdentity.Administrator;

    private static async Task<int> ListAsync(CliContext c)
    {
        var projects = await LoadAllAsync(c);
        if (c.Json) { c.Print(projects); return 0; }
        foreach (var p in projects)
        {
            c.Line($"{p.Id}  {p.Name}  ({(p.Enabled ? "enabled" : "disabled")}, {p.IndexingMode})");
            foreach (var f in p.Folders)
                c.Line($"    - {f.Name}: {f.Path} [{f.Kind}, git {f.GitMode}{(f.GitRef is null ? "" : " " + f.GitRef)}{(f.RemoteUrl is null ? "" : ", remote " + f.RemoteUrl)}]");
        }
        if (projects.Count == 0) c.Line("No projects. Create one with 'contextindex projects add'.");
        return 0;
    }

    private static async Task<IReadOnlyList<Project>> LoadAllAsync(CliContext c)
    {
        if (c.IsRemote)
            return (await c.Remote.GetAsync("api/v1/manage/projects"))?.Deserialize<List<Project>>(CliOutput.Web) ?? [];
        using var scope = c.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ProjectService>().ListAsync(Admin);
    }

    public static async Task<Project> LoadAsync(CliContext c, string id)
    {
        id = id.Trim().ToLowerInvariant();
        if (c.IsRemote)
            return (await c.Remote.GetAsync($"api/v1/manage/projects/{E(id)}"))?.Deserialize<Project>(CliOutput.Web) ?? throw new CliException("Project not found.");
        using var scope = c.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ProjectService>().GetAsync(Admin, id) ?? throw new CliException($"Project '{id}' not found.");
    }

    private static async Task<Project> SaveAsync(CliContext c, Project project, string? embeddingModel)
    {
        if (c.IsRemote)
        {
            var saved = await c.Remote.PutAsync(RemoteApi.Query($"api/v1/manage/projects/{E(project.Id)}", ("embeddingModel", embeddingModel)),
                JsonSerializer.SerializeToNode(project, CliOutput.Web));
            return saved?.Deserialize<Project>(CliOutput.Web) ?? project;
        }
        using var scope = c.CreateScope();
        if (embeddingModel is not null)
            project.EmbeddingProfileId = await scope.ServiceProvider.GetRequiredService<ProjectEmbeddingService>().ResolveSelectionAsync(Admin, null, embeddingModel, default);
        return await scope.ServiceProvider.GetRequiredService<ProjectService>().UpdateAsync(Admin, project);
    }

    private static async Task<int> ModifyAsync(CliContext c, Action<Project> change, string? embeddingModel, string? done = null)
    {
        var project = await LoadAsync(c, c.Argument(0, "project id"));
        change(project);
        var saved = await SaveAsync(c, project, embeddingModel);
        if (c.Json) c.Print(saved);
        else c.Line(done ?? $"Project '{saved.Id}' updated.");
        return 0;
    }

    private static async Task<int> ShowAsync(CliContext c)
    {
        var project = await LoadAsync(c, c.Argument(0, "project id"));
        c.PrintNode(JsonSerializer.SerializeToNode(project, CliOutput.Web));
        return 0;
    }

    private static void ApplySettings(CliContext c, Project project)
    {
        if (c.Value("name") is { } name) project.Name = name;
        if (c.Value("description") is { } description) project.Description = description.Length == 0 ? null : description;
        if (c.Value("schedule") is { } schedule)
            project.IndexingMode = Enum.TryParse<IndexingMode>(schedule, true, out var mode) && Enum.IsDefined(mode) && !schedule.Any(char.IsAsciiDigit)
                ? mode : throw new CliException($"--schedule must be Manual, Interval, Watch or Inherit, not '{schedule}'.");
        if (c.IntValue("interval-minutes") is { } minutes) project.IntervalMinutes = minutes;
        if (c.BoolValue("enabled") is { } enabled) project.Enabled = enabled;
        if (c.Value("embedding-profile") is { } profile) project.EmbeddingProfileId = profile is "default" or "" ? null : profile;
        if (c.Value("gpu-limit") is { } gpu) project.GpuLimitPercent = Limit(gpu, "--gpu-limit");
        if (c.Value("cpu-limit") is { } cpu) project.CpuLimitPercent = Limit(cpu, "--cpu-limit");
        if (c.Value("max-file-size") is { } maxSize)
        {
            project.MaxFileSizeKb = FileSize(maxSize, "--max-file-size");
            WarnAboutFileSize(c, project.MaxFileSizeKb);
        }
        foreach (var warning in Core.Resources.ResourceLimits.Warnings(project.GpuLimitPercent, project.CpuLimitPercent))
            if (c.Has(warning.Setting == "GpuLimitPercent" ? "gpu-limit" : "cpu-limit")) c.Error.WriteLine("warning: " + warning.Message);
    }

    /// <summary>A maximum file size: 512KB, 256MB, 2GB or a number of KB (1 KB to 4 GB), or inherit/default (null).</summary>
    internal static int? FileSize(string value, string option)
    {
        var text = value.Trim().Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        if (text.Length == 0 || text is "INHERIT" or "DEFAULT") return null;
        var factor = 1L;
        foreach (var (suffix, multiplier) in new[] { ("GB", 1024L * 1024), ("G", 1024L * 1024), ("MB", 1024L), ("M", 1024L), ("KB", 1L), ("K", 1L) })
        {
            if (!text.EndsWith(suffix, StringComparison.Ordinal)) continue;
            factor = multiplier;
            text = text[..^suffix.Length];
            break;
        }
        if (!double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number) || number <= 0)
            throw new CliException($"{option} must be a size such as 512KB, 256MB or 2GB (or inherit), not '{value}'.");
        var kb = Math.Round(number * factor);
        return kb >= Core.Indexing.FileSizeLimits.MinKb && kb <= Core.Indexing.FileSizeLimits.CeilingKb
            ? (int)kb : throw new CliException($"{option} must be between 1 KB and 4 GB, not '{value}'.");
    }

    private static void WarnAboutFileSize(CliContext c, int? kb)
    {
        if (kb > Core.Indexing.FileSizeLimits.WarningKb)
            c.Error.WriteLine($"warning: a maximum file size of {Core.Indexing.FileSizeLimits.Format(kb.Value)} is above 50 MB: very large files take longer to index, " +
                              "need more disk space (about 2.5 times their text) and many more chunks to embed (chunks beyond the per-file embedding limit stay keyword-only).");
    }

    private static async Task<int> FileLimitsAsync(CliContext c)
    {
        var id = c.Argument(0, "project id").Trim().ToLowerInvariant();
        var run = c.Value("run");
        Modules.Monitoring.Diagnostics.FileLimitReport report;
        if (c.IsRemote)
        {
            var path = run is null ? $"api/v1/monitoring/projects/{E(id)}/file-limits" : $"api/v1/monitoring/indexing/runs/{E(run)}/file-limits";
            report = (await c.Remote.GetAsync(path))?.Deserialize<Modules.Monitoring.Diagnostics.FileLimitReport>(CliOutput.Web)
                     ?? throw new CliException("The server returned no report.");
        }
        else
        {
            using var scope = c.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<Modules.Monitoring.Diagnostics.FileLimitService>();
            report = run is null ? await service.GetForProjectAsync(Admin, id, default)
                : await service.GetForRunAsync(Admin, Guid.TryParse(run, out var runId) ? runId : throw new CliException("--run must be a run id."), default);
        }
        if (c.Json) { c.Print(report); return 0; }
        foreach (var folder in report.Folders)
            c.Line($"{folder.Folder}: max {Core.Indexing.FileSizeLimits.Format(folder.LimitKb)} ({folder.Source})" +
                   (folder.SkippedFiles > 0 ? $", {folder.SkippedFiles} file(s) skipped for their size (largest {Core.Indexing.FileSizeLimits.FormatBytes(folder.LargestSkippedBytes)}" +
                       (folder.SuggestedLimitKb is { } suggested ? $"; raise to {Core.Indexing.FileSizeLimits.Format(suggested)}" : "") + ")" : ""));
        if (report.RunId is null) { c.Line("No finished run yet."); return 0; }
        c.Line($"Run {report.RunId}: " + (report.ByReason.Count == 0 ? "no file was skipped or limited." : string.Join(", ", report.ByReason.Select(r => $"{r.Count} {r.Name}"))));
        foreach (var item in report.Items)
            c.Line($"  [{item.Reason}] {item.Folder}/{item.Path}" + (item.SizeBytes is { } size ? $" ({Core.Indexing.FileSizeLimits.FormatBytes(size)})" : "") + ": " + item.Message);
        if (report.ItemsTruncated) c.Line($"  (the first {report.Items.Count} are listed)");
        return 0;
    }

    private static async Task<int> FileSizeLimitAsync(CliContext c)
    {
        var id = c.Argument(0, "project id").Trim().ToLowerInvariant();
        var size = FileSize(c.Argument(1, "size"), "size");
        WarnAboutFileSize(c, size);
        var folderName = c.Value("folder");
        Project saved;
        if (c.IsRemote)
        {
            var body = JsonSerializer.SerializeToNode(new { folder = folderName, maxFileSizeKb = size }, CliOutput.Web);
            saved = (await c.Remote.PutAsync($"api/v1/manage/projects/{E(id)}/file-size-limit", body))?.Deserialize<Project>(CliOutput.Web)
                    ?? throw new CliException("The server returned no project.");
        }
        else
        {
            using var scope = c.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<ProjectService>();
            Guid? folderId = null;
            if (folderName is not null)
            {
                var project = await service.GetAsync(Admin, id) ?? throw new CliException($"Project '{id}' was not found.");
                folderId = FindFolder(project, folderName).Id;
            }
            saved = await service.SetFileSizeLimitAsync(Admin, id, folderId, size);
        }
        if (c.Json) c.Print(saved);
        else c.Line($"Maximum file size of {(folderName is null ? $"project '{saved.Id}'" : $"folder '{folderName}'")}: " +
                    (size is { } kb ? Core.Indexing.FileSizeLimits.Format(kb) : "inherited") + ".");
        return 0;
    }

    /// <summary>A project limit option: 10-100 (a trailing % is accepted) or inherit/default (null).</summary>
    internal static int? Limit(string value, string option)
    {
        var text = value.Trim().TrimEnd('%').Trim();
        if (text.Length == 0 || text.Equals("inherit", StringComparison.OrdinalIgnoreCase) || text.Equals("default", StringComparison.OrdinalIgnoreCase)) return null;
        return int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var percent)
               && percent is >= Core.Resources.ResourceLimits.MinPercent and <= Core.Resources.ResourceLimits.MaxPercent
            ? percent : throw new CliException($"{option} must be 10-100 (percent) or inherit, not '{value}'.");
    }

    private static async Task<int> AddAsync(CliContext c)
    {
        var id = c.Argument(0, "project id");
        var project = new Project { Id = id, Name = c.Value("name") ?? id };
        ApplySettings(c, project);
        project.Folders = c.Values("folder").Select(spec => FolderSpecification.ParseDetectingKind(spec, note => c.Error.WriteLine("note: " + note))).ToList();
        Project created;
        if (c.IsRemote)
        {
            var path = RemoteApi.Query("api/v1/manage/projects", ("storage", c.Has("sqlite-fallback") ? "sqlite" : c.Value("storage")),
                ("fallbackConfirmed", c.Has("sqlite-fallback") ? true : null), ("fallbackReason", c.Has("sqlite-fallback") ? "confirmed with contextindex --sqlite-fallback" : null),
                ("embeddingModel", c.Value("embedding-model")));
            created = (await c.Remote.PostAsync(path, JsonSerializer.SerializeToNode(project, CliOutput.Web)))?.Deserialize<Project>(CliOutput.Web) ?? project;
            if (c.Has("index")) await c.Remote.PostAsync($"api/v1/manage/projects/{E(created.Id)}/index", new JsonObject { ["fullRebuild"] = false });
        }
        else
        {
            using var scope = c.CreateScope();
            if (c.Value("embedding-model") is { } model)
                project.EmbeddingProfileId = await scope.ServiceProvider.GetRequiredService<ProjectEmbeddingService>().ResolveSelectionAsync(Admin, project.EmbeddingProfileId, model, default);
            var storage = c.Value("storage") is null && !c.Has("sqlite-fallback") ? null : new Core.Storage.ProjectStorageRequest
            {
                Provider = c.Has("sqlite-fallback") ? "sqlite" : c.Value("storage"), FallbackConfirmed = c.Has("sqlite-fallback"),
                FallbackReason = c.Has("sqlite-fallback") ? "confirmed with contextindex --sqlite-fallback" : null,
            };
            created = await scope.ServiceProvider.GetRequiredService<ProjectService>().CreateAsync(Admin, project, storage);
            if (c.Has("index")) c.Error.WriteLine($"note: local mode does not queue runs; index now with 'contextindex index {created.Id}'.");
        }
        if (c.Json) c.Print(created);
        else c.Line($"Project '{created.Id}' created with {created.Folders.Count} folder(s)." + (c.IsRemote && c.Has("index") ? " Indexing queued." : ""));
        return 0;
    }

    private static Task<int> UpdateAsync(CliContext c)
    {
        if (!new[] { "name", "description", "schedule", "interval-minutes", "enabled", "embedding-profile", "embedding-model", "gpu-limit", "cpu-limit" }.Any(c.Has))
            throw new CliException("Nothing to change. Options: --name, --description, --schedule, --interval-minutes, --enabled, --embedding-profile, --embedding-model, --gpu-limit, --cpu-limit.");
        return ModifyAsync(c, p => ApplySettings(c, p), c.Value("embedding-model"));
    }

    /// <summary>How long <c>projects remove</c> waits for a deletion by default (it continues on the server after that).</summary>
    private const int DefaultRemoveWaitMinutes = 30;

    private static async Task<int> RemoveAsync(CliContext c)
    {
        var id = c.Argument(0, "project id").Trim().ToLowerInvariant();
        c.Confirm($"Delete project '{id}', its databases and its index data (the source files stay)?");
        ProjectDeletionStatus status;
        if (c.IsRemote)
        {
            // Exactly one DELETE: the server runs the deletion in the background and answers within seconds (204 done, 202 running,
            // 409 failed); waiting longer only polls its status, so a slow deletion or an impatient client never sends it twice.
            using (var response = await c.Remote.SendRawAsync(HttpMethod.Delete, $"api/v1/manage/projects/{E(id)}?wait=10", null))
            {
                var text = await response.Content.ReadAsStringAsync();
                status = text.Length > 0 && JsonSerializer.Deserialize<ProjectDeletionStatus>(text, CliOutput.Web) is { } accepted ? accepted : await DeletionStatusAsync(c, id);
            }
            if (!status.Done && !c.Has("no-wait"))
            {
                var limit = TimeSpan.FromMinutes(c.IntValue("timeout") ?? DefaultRemoveWaitMinutes);
                var started = DateTimeOffset.UtcNow;
                if (!c.Json) c.Error.WriteLine($"Deleting project '{id}' on the server (cancelling its indexing, removing its databases) ...");
                while (status.State is ProjectDeletionStates.Pending or ProjectDeletionStates.Running && DateTimeOffset.UtcNow - started < limit)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2));
                    status = await DeletionStatusAsync(c, id);
                }
            }
        }
        else
        {
            using var scope = c.CreateScope();
            status = await scope.ServiceProvider.GetRequiredService<ProjectService>().DeleteAndWaitAsync(Admin, id, Timeout.InfiniteTimeSpan);
        }
        if (c.Json) c.Print(status);
        switch (status.State)
        {
            case ProjectDeletionStates.Completed:
                if (!c.Json) c.Line($"Project '{id}' deleted ({status.Summary ?? "index data removed"}). Source files untouched.");
                return 0;
            case ProjectDeletionStates.Failed:
                throw new CliException($"Deleting project '{id}' failed: {status.Error} The project stays hidden; run 'contextindex projects remove {id}' again to retry " +
                                       "(the server also retries at its next start).");
            default:
                if (!c.Json)
                    c.Line($"The deletion of project '{id}' continues on the server ({status.State}). Check it with 'contextindex projects deletion {id}'.");
                return c.Has("no-wait") ? 0 : CliExitCodes.Negative;
        }
    }

    private static async Task<ProjectDeletionStatus> DeletionStatusAsync(CliContext c, string id) =>
        (await c.Remote.GetAsync($"api/v1/manage/projects/{E(id)}/deletion"))?.Deserialize<ProjectDeletionStatus>(CliOutput.Web)
        ?? throw new CliException($"The server returned no deletion status for '{id}'.");

    private static async Task<int> DeletionAsync(CliContext c)
    {
        var id = c.Argument(0, "project id").Trim().ToLowerInvariant();
        ProjectDeletionStatus? status;
        if (c.IsRemote) status = await DeletionStatusAsync(c, id);
        else
        {
            using var scope = c.CreateScope();
            status = await scope.ServiceProvider.GetRequiredService<ProjectService>().GetDeletionAsync(Admin, id)
                     ?? throw new CliException($"Project '{id}' was never deleted.");
        }
        if (c.Json) { c.Print(status); return 0; }
        c.Line($"{status.ProjectId} ({status.ProjectName}): {status.State}, requested by {status.RequestedBy} at {status.RequestedAt:u}, attempts {status.Attempts}" +
               (status.CompletedAt is { } done ? $", completed {done:u}" : ""));
        if (status.Summary is { } summary) c.Line("  " + summary);
        if (status.Error is { } error) c.Line("  error: " + error);
        return 0;
    }

    private static async Task<int> FoldersListAsync(CliContext c)
    {
        var project = await LoadAsync(c, c.Argument(0, "project id"));
        c.PrintNode(JsonSerializer.SerializeToNode(project.Folders, CliOutput.Web), "name", "path", "kind", "enabled", "gitMode", "gitRef", "remoteUrl", "scope");
        return 0;
    }

    private static Task<int> FoldersAddAsync(CliContext c)
    {
        var specs = c.Values("folder");
        if (specs.Count == 0) throw new CliException("Give at least one --folder " + FolderSpecification.Syntax + ".");
        var added = specs.Select(spec => FolderSpecification.ParseDetectingKind(spec, note => c.Error.WriteLine("note: " + note))).ToList();
        return ModifyAsync(c, p => p.Folders.AddRange(added), null, $"{added.Count} folder(s) added.");
    }

    private static SourceFolder FindFolder(Project project, string name) =>
        project.Folders.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))
        ?? throw new CliException($"Project '{project.Id}' has no folder '{name}'. Its folders: {string.Join(", ", project.Folders.Select(f => f.Name))}.");

    private static Task<int> FoldersUpdateAsync(CliContext c)
    {
        var name = c.Argument(1, "folder name");
        return ModifyAsync(c, p =>
        {
            var folder = FindFolder(p, name);
            if (c.Value("path") is { } path) folder.Path = path;
            if (c.Value("kind") is { } kind) folder.Kind = ParseEnum<SourceKind>("kind", kind);
            if (c.BoolValue("enabled") is { } enabled) folder.Enabled = enabled;
            if (c.Value("git") is { } git) folder.GitMode = ParseEnum("git", git, ProjectValidation.UserSelectableGitModes);
            if (c.Value("ref") is { } gitRef) folder.GitRef = gitRef.Length == 0 ? null : gitRef;
            if (c.Value("remote") is { } remote) folder.RemoteUrl = remote.Length == 0 ? null : remote;
            if (c.Value("scope") is { } scope) folder.Scope = ParseEnum<KnowledgeScope>("scope", scope);
            if (c.Values("include-extension") is { Count: > 0 } extensions)
                folder.IncludeExtensions = extensions.Contains("default") ? [] : extensions.SelectMany(e => e.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    .Select(e => e.StartsWith('.') ? e : "." + e).ToList();
            if (c.Values("exclude") is { Count: > 0 } excludes) folder.ExcludePatterns = excludes.Contains("none") ? [] : excludes.ToList();
            if (c.BoolValue("gitignore") is { } gitignore) folder.RespectGitIgnore = gitignore;
            if (c.IntValue("max-file-size-kb") is { } size) folder.MaxFileSizeKb = size;
            if (c.Value("max-file-size") is { } maxSize)
            {
                folder.MaxFileSizeKb = FileSize(maxSize, "--max-file-size") ?? Core.Indexing.FileSizeLimits.Inherit;
                WarnAboutFileSize(c, folder.MaxFileSizeKb);
            }
        }, null, $"Folder '{name}' updated.");
    }

    private static Task<int> FoldersRemoveAsync(CliContext c)
    {
        var name = c.Argument(1, "folder name");
        c.Confirm($"Remove folder '{name}' from project '{c.Argument(0, "project id")}' and its index data (the files stay)?");
        return ModifyAsync(c, p => p.Folders.Remove(FindFolder(p, name)), null, $"Folder '{name}' removed.");
    }

    private static async Task<int> LinksListAsync(CliContext c)
    {
        var project = await LoadAsync(c, c.Argument(0, "project id"));
        c.PrintNode(JsonSerializer.SerializeToNode(project.Links, CliOutput.Web), "linkedProjectId", "kind");
        return 0;
    }

    private static Task<int> LinksAddAsync(CliContext c)
    {
        var target = c.Argument(1, "linked project id").Trim().ToLowerInvariant();
        var kind = c.Value("kind") is { } k ? ParseEnum<ProjectLinkKind>("kind", k) : ProjectLinkKind.DependsOn;
        return ModifyAsync(c, p =>
        {
            p.Links.RemoveAll(l => l.LinkedProjectId == target);
            p.Links.Add(new ProjectLink { ProjectId = p.Id, LinkedProjectId = target, Kind = kind });
        }, null, $"Link to '{target}' ({kind}) saved.");
    }

    private static Task<int> LinksRemoveAsync(CliContext c)
    {
        var target = c.Argument(1, "linked project id").Trim().ToLowerInvariant();
        return ModifyAsync(c, p =>
        {
            if (p.Links.RemoveAll(l => l.LinkedProjectId == target) == 0) throw new CliException($"Project '{p.Id}' has no link to '{target}'.");
        }, null, $"Link to '{target}' removed.");
    }

    private static async Task<int> GitAsync(CliContext c)
    {
        var id = c.Argument(0, "project id");
        if (c.IsRemote) { c.PrintNode(await c.Remote.GetAsync($"api/v1/manage/projects/{E(id)}/git")); return 0; }
        var project = await LoadAsync(c, id);
        var git = c.Services.GetRequiredService<IGitInspector>();
        var infos = new List<GitFolderInfo>();
        foreach (var folder in project.Folders.Where(f => f.GitMode != GitMode.RemoteMirror)) infos.Add(await git.InspectAsync(folder.Path, default));
        c.PrintNode(JsonSerializer.SerializeToNode(infos, CliOutput.Web));
        return 0;
    }

    private static async Task<int> StructureAsync(CliContext c)
    {
        var id = c.Argument(0, "project id");
        if (c.IsRemote)
        {
            c.PrintNode(await c.Remote.GetAsync(RemoteApi.Query($"api/v1/projects/{E(id)}/structure", ("depth", c.IntValue("depth")),
                ("includePackages", c.Has("packages") ? true : null))));
            return 0;
        }
        using var scope = c.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<ProjectStructureService>().GetAsync(Core.Security.AccessScope.LocalReader("cli"),
            new ProjectStructureRequest { ProjectId = id, Depth = c.IntValue("depth"), IncludePackages = c.Has("packages") }, default);
        c.PrintNode(JsonSerializer.SerializeToNode(result, CliOutput.Web));
        return 0;
    }

    // allowed: the values a user may choose (default: every defined value); internal values are neither accepted nor listed.
    public static T ParseEnum<T>(string option, string value, IReadOnlyList<T>? allowed = null) where T : struct, Enum
    {
        var choices = allowed ?? Enum.GetValues<T>();
        return !value.Any(char.IsAsciiDigit) && Enum.TryParse<T>(value, ignoreCase: true, out var parsed) && choices.Contains(parsed)
            ? parsed
            : throw new CliException($"--{option} must be one of {string.Join(", ", choices)}, not '{value}'.");
    }
}
