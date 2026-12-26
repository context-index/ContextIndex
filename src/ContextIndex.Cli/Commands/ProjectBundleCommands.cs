// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.Cli.Framework;
using ContextIndex.Infrastructure.Portability;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary><c>contextindex projects export|import-check|import</c>: move a project to another server without indexing it again.</summary>
public static class ProjectBundleCommands
{
    private static readonly IReadOnlyList<CliOption> ImportOptions =
    [
        CliOption.Text("id", "id", "The id of the imported project (default: the id in the bundle)."),
        CliOption.Text("folder", "name=path", "The path of a source folder on the server (repeatable). Folders without a path are imported disabled.", repeatable: true),
    ];

    private static Core.Security.AccessScope Admin => CliIdentity.Administrator;

    public static IEnumerable<CliCommand> All()
    {
        yield return new("projects export", "<id>", "Export a project (documents, vectors and configuration) as a bundle for another server.", CliModes.Both,
            [Api.Output], "GET /api/v1/manage/projects/{id}/export", ["project.exported"], ExportAsync,
            Details: "The bundle holds the indexed text of every document: treat it like the source files.");
        yield return new("projects import-check", "<file>", "Check a project bundle: model, vector space, project id and source folders. Changes nothing.",
            CliModes.Both, ImportOptions, "POST /api/v1/manage/project-bundles/inspect", ["project.import-checked"], CheckAsync);
        yield return new("projects import", "<file>", "Import a project bundle without indexing or embedding it again.", CliModes.Both,
            [.. ImportOptions, CliOption.Flag("reembed", "Leave the bundled vectors out and embed with this server's default model (when they cannot be used here).")],
            "POST /api/v1/manage/project-bundles/import", ["project.imported", "project.import-failed"], ImportAsync,
            Details: "A catalog model that is missing is downloaded first with 'contextindex models download <model>' (add --accept-license when the model has a " +
                     "license to accept).");
    }

    private static async Task<int> ExportAsync(CliContext c)
    {
        var id = c.Argument(0, "project id").Trim().ToLowerInvariant();
        if (c.IsRemote) return await DownloadAsync(c, $"api/v1/manage/projects/{E(id)}/export", id + ProjectBundleFile.Extension);
        using var scope = c.CreateScope();
        using var export = await scope.ServiceProvider.GetRequiredService<ProjectPortabilityService>().ExportAsync(Admin, id, default);
        var output = c.Value("output");
        var target = output is null ? Path.GetFullPath(export.FileName) : Directory.Exists(output) ? Path.Combine(output, export.FileName) : Path.GetFullPath(output);
        File.Copy(export.File, target, overwrite: false);
        c.Line($"Saved {new FileInfo(target).Length:N0} bytes to {target}");
        return 0;
    }

    private static ProjectImportOptions Options(CliContext c)
    {
        var folders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var value in c.Values("folder"))
        {
            var split = value.IndexOf('=');
            if (split <= 0 || split == value.Length - 1) throw new CliException("--folder expects name=path.");
            var path = value[(split + 1)..];
            folders[value[..split]] = c.IsRemote ? path : Path.GetFullPath(path);
        }
        return new ProjectImportOptions { ProjectId = c.Value("id"), Folders = folders, Reembed = c.Has("reembed") };
    }

    private static string BundlePath(CliContext c)
    {
        var file = c.Argument(0, "bundle file");
        return File.Exists(file) ? Path.GetFullPath(file) : throw new CliException($"{file} does not exist.");
    }

    private static async Task<T> SendAsync<T>(CliContext c, string path, string file, ProjectImportOptions options)
    {
        await using var stream = File.OpenRead(file);
        using var form = new System.Net.Http.MultipartFormDataContent { { new System.Net.Http.StreamContent(stream), "bundle", Path.GetFileName(file) } };
        if (options.ProjectId is { } id) form.Add(new System.Net.Http.StringContent(id), "projectId");
        if (options.Reembed) form.Add(new System.Net.Http.StringContent("true"), "reembed");
        foreach (var (name, folder) in options.Folders) form.Add(new System.Net.Http.StringContent(name + "=" + folder), "folder");
        using var response = await c.Remote.SendRawAsync(HttpMethod.Post, path, form);
        return JsonSerializer.Deserialize<T>(await response.Content.ReadAsStringAsync(), CliOutput.Web)!;
    }

    private static async Task<int> CheckAsync(CliContext c)
    {
        var (file, options) = (BundlePath(c), Options(c));
        ProjectImportPlan plan;
        if (c.IsRemote) plan = await SendAsync<ProjectImportPlan>(c, "api/v1/manage/project-bundles/inspect", file, options);
        else
        {
            using var scope = c.CreateScope();
            plan = await scope.ServiceProvider.GetRequiredService<ProjectPortabilityService>().InspectAsync(Admin, file, options, default);
        }
        if (c.Json) c.Print(plan);
        else
        {
            c.Line($"Project '{plan.ProjectId}' ({plan.Counts.Documents} documents, {plan.Counts.Vectors} vectors), exported by {plan.ProductVersion}.");
            if (plan.ProjectExists) c.Line("A project with this id exists already: import with --id <new-id>.");
            c.Line(plan.ModelState switch
            {
                BundleModelStates.Compatible => $"Model {plan.ModelKey}: compatible, nothing is embedded again.",
                BundleModelStates.NoVectors => "The bundle has no vectors.",
                BundleModelStates.DownloadRequired => $"Model {plan.CatalogModelId} must be downloaded first: contextindex models download {plan.CatalogModelId}" +
                                                      (plan.LicenseAcceptanceRequired ? $" --accept-license ({plan.License}: {plan.LicenseUrl})" : ""),
                BundleModelStates.Unavailable => $"No embedding profile here has the vector space {plan.ModelKey}: configure one, or import with --reembed.",
                BundleModelStates.Mismatch => $"Model {plan.ModelKey} gives other vectors here (cosine {plan.MinCosine:0.0000}): import with --reembed.",
                _ => $"The vectors of {plan.ModelKey} cannot be compared here: import with --reembed.",
            });
            foreach (var folder in plan.Folders)
                c.Line($"Folder {folder.Name}: " + (folder.MappedPath is { } path ? "mapped to " + path : $"not mapped (was {folder.SourcePath}): use --folder {folder.Name}=<path>"));
        }
        return plan.Ready ? 0 : 1;
    }

    private static async Task<int> ImportAsync(CliContext c)
    {
        var (file, options) = (BundlePath(c), Options(c));
        ProjectImportResult result;
        if (c.IsRemote) result = await SendAsync<ProjectImportResult>(c, "api/v1/manage/project-bundles/import", file, options);
        else
        {
            using var scope = c.CreateScope();
            result = await scope.ServiceProvider.GetRequiredService<ProjectPortabilityService>().ImportAsync(Admin, file, options, default);
        }
        if (c.Json) c.Print(result);
        else
        {
            c.Line($"Project '{result.ProjectId}' imported: {result.Documents} documents, {result.Vectors} vectors.");
            if (!result.VectorsKept) c.Line($"The vectors were left out: the next indexing run embeds the chunks (contextindex index {result.ProjectId}).");
            if (result.UnmappedFolders.Count > 0)
                c.Line($"Not mapped (disabled): {string.Join(", ", result.UnmappedFolders)}. Map them with 'contextindex projects folders update'.");
        }
        return 0;
    }
}
