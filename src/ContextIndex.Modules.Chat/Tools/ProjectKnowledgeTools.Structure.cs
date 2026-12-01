// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Chat.Rag;
using ContextIndex.Modules.Knowledge.Projects;

namespace ContextIndex.Modules.Chat.Tools;

/// <summary>The project structure tool of the chat (<see cref="ChatTools.ProjectStructure"/>): sub-projects, dependencies, entry points, tests, folders.</summary>
public sealed partial class ProjectKnowledgeTools
{
    private const int MaxStructureLines = 80;

    /// <summary>The definition offered to models that call tools themselves.</summary>
    internal static ChatToolDefinition StructureDefinition()
    {
        var json = new JsonObject
        {
            ["type"] = "function",
            ["function"] = new JsonObject
            {
                ["name"] = ChatTools.ProjectStructure,
                ["description"] = "The structure of one project: its sub-projects (projects of a .NET solution, workspace packages, modules, crates) with type, framework, " +
                                  "path and files, which sub-project depends on which, entry points, test projects, solutions/workspaces and the top folders. " +
                                  "Use it for 'does X have sub-projects', 'which projects are in the solution', 'what depends on Y', 'how is X organized'.",
                ["parameters"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject
                    {
                        ["project"] = new JsonObject { ["type"] = "string", ["description"] = "Project id or name." },
                        ["name"] = new JsonObject { ["type"] = "string", ["description"] = "Optional sub-project to focus on (what it depends on and what depends on it)." },
                    },
                    ["required"] = new JsonArray("project"),
                },
            },
        };
        return new ChatToolDefinition(ChatTools.ProjectStructure, json.ToJsonString(new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    private async Task<ToolResult> StructureAsync(AccessScope scope, IReadOnlyList<ProjectInScope> projects, JsonObject args, CancellationToken cancellationToken)
    {
        var project = ProjectArgument(projects, args, required: true)!;
        var focus = String(args, "name")?.Trim();
        if (focus is { Length: > 120 }) throw new ToolException("The sub-project name is too long (at most 120 characters).");
        var service = new ProjectStructureService(projectsDb, reader);
        var response = await service.GetAsync(scope, new ProjectStructureRequest { ProjectId = project.Id, Depth = 2, MaxNodes = 60 }, cancellationToken);
        var structure = response.Projects.FirstOrDefault() ?? throw new ToolException($"The structure of {project.Name} is not available.");
        var text = StructureText(structure, focus);
        return new ToolResult(ChatTools.ProjectStructure, text)
        {
            ProjectId = project.Id, ProjectName = project.Name, ProjectIds = [project.Id], ResultCount = structure.SubProjectCount,
            Subject = string.IsNullOrWhiteSpace(focus) ? null : focus,
        };
    }

    /// <summary>The structure as compact text; the answer to "does it have sub-projects" comes first (small models take the first fact).</summary>
    internal static string StructureText(ProjectStructure structure, string? focus)
    {
        var text = new StringBuilder();
        var lines = 0;
        void Line(string value)
        {
            if (lines++ < MaxStructureLines) text.Append(value).Append('\n');
        }
        Line($"Project: {structure.ProjectName} (id: {structure.ProjectId})");
        var ecosystems = structure.SubProjects.Select(s => s.Ecosystem).Distinct(StringComparer.Ordinal).ToList();
        if (structure.SubProjectCount == 0)
            Line("Summary: no sub-projects were found in the indexed build manifests (no solution, project or package files such as .sln, .csproj, package.json, " +
                 "pubspec.yaml, go.mod, Cargo.toml, pom.xml, settings.gradle or pyproject.toml are indexed). The project is one code base; its folders are listed below.");
        else
        {
            var summary = new StringBuilder();
            summary.Append(CultureInfo.InvariantCulture, $"Summary: yes, {structure.SubProjectCount} sub-projects ({string.Join(", ", ecosystems.Select(Ecosystem))})");
            if (structure.Solutions.Count > 0)
                summary.Append(" in ").Append(string.Join(", ", structure.Solutions.Take(4).Select(s => $"{s.Kind} {s.Name} ({s.Members.Count} members)")));
            summary.Append(CultureInfo.InvariantCulture, $"; entry points: {(structure.EntryPoints.Count == 0 ? "none found" : string.Join(", ", structure.EntryPoints.Take(8).Select(e => $"{e.Name} ({e.Type})")))}");
            summary.Append(CultureInfo.InvariantCulture, $"; test projects: {(structure.TestProjects.Count == 0 ? "none" : string.Join(", ", structure.TestProjects.Take(8)))}");
            Line(summary.ToString());
        }
        if (!string.IsNullOrWhiteSpace(focus))
        {
            var match = structure.SubProjects.FirstOrDefault(s => string.Equals(s.Name, focus, StringComparison.OrdinalIgnoreCase))
                        ?? structure.SubProjects.FirstOrDefault(s => s.Name.Contains(focus, StringComparison.OrdinalIgnoreCase));
            if (match is null) Line($"No sub-project named \"{focus}\" was found.");
            else
                Line($"Sub-project {match.Name}: depends on {(match.DependsOn.Count == 0 ? "no other sub-project" : string.Join(", ", match.DependsOn))}; " +
                     $"used by (what depends on it): {(match.UsedBy.Count == 0 ? "no other sub-project" : string.Join(", ", match.UsedBy))}");
        }
        foreach (var container in structure.Solutions.Take(6))
            Line($"{(container.Kind == "solution" ? "Solution" : "Workspace")} {container.Name} ({container.Manifest}): {string.Join(", ", container.Members.Take(30))}{(container.Members.Count > 30 ? ", ..." : "")}");
        if (structure.SubProjects.Count > 0) Line("Sub-projects:");
        foreach (var sub in structure.SubProjects.Take(40))
        {
            var facts = new List<string> { sub.Type };
            if (sub.Frameworks is { } frameworks) facts.Add(frameworks);
            facts.Add(sub.Path);
            facts.Add(sub.Files.ToString(CultureInfo.InvariantCulture) + " files");
            var line = new StringBuilder($"- {sub.Name} ({string.Join(", ", facts)})");
            if (sub.DependsOn.Count > 0) line.Append(" depends on: ").Append(string.Join(", ", sub.DependsOn.Take(12)));
            if (sub.UsedBy.Count > 0) line.Append("; used by: ").Append(string.Join(", ", sub.UsedBy.Take(12)));
            if (sub.PackageCount > 0) line.Append(CultureInfo.InvariantCulture, $"; {sub.PackageCount} packages");
            Line(line.ToString());
        }
        if (structure.SubProjects.Count > 40) Line($"... {structure.SubProjects.Count - 40} more sub-projects.");
        var top = structure.FolderTree.Where(f => f.Depth <= 1).Take(25).ToList();
        if (top.Count > 0)
            Line("Folders (indexed files): " + string.Join("; ", top.Select(f => $"{f.Path} {f.Files.ToString(CultureInfo.InvariantCulture)}" + (f.SubProject is { } s ? $" [{s}]" : ""))));
        if (structure.SourceFolders.Count > 0)
            Line("Source folders configured in ContextIndex: " + string.Join(", ", structure.SourceFolders.Select(f => $"{f.Name} ({f.Kind}{(f.Enabled ? "" : ", disabled")})")));
        foreach (var note in structure.Notes.Take(3)) Line("Note: " + note);
        if (lines > MaxStructureLines) text.Append(CultureInfo.InvariantCulture, $"({lines - MaxStructureLines} more lines not shown.)\n");
        return text.ToString().TrimEnd();
    }

    private static string Ecosystem(string id) => id switch
    {
        "dotnet" => ".NET",
        "npm" => "npm",
        "dart" => "Dart/Flutter",
        "go" => "Go",
        "rust" => "Rust",
        "maven" => "Maven",
        "gradle" => "Gradle",
        "python" => "Python",
        _ => id,
    };
}
