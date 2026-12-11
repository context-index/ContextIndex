// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;

namespace ContextIndex.Modules.Chat.Tools;

/// <summary>Questions about a project's structure: sub-projects, solutions, workspaces, modules, layers and what depends on what.</summary>
public static partial class ProjectQuestionRouter
{
    /// <summary>The question asks how a project is organized ("has advanced-calculator sub projects?", "welche Projekte sind in der Solution?").</summary>
    internal static bool AsksForStructure(string lower) => StructureIntent().IsMatch(lower) || DependsOnName(lower) is not null;

    /// <summary>One structure call per project the question is about (all projects in scope when it names none).</summary>
    internal static IEnumerable<PlannedToolCall> StructureCalls(string lower, IReadOnlyList<ProjectInScope> targets, IReadOnlyList<ProjectInScope> projects)
    {
        if (!AsksForStructure(lower)) yield break;
        var name = DependsOnName(lower);
        // "what depends on Shop" names a project of the scope: its structure, without a sub-project focus.
        var namedProject = name is null ? null : ProjectKnowledgeTools.Resolve(projects, name);
        foreach (var project in (targets.Count > 0 ? targets : projects).Take(MaxProjects))
            yield return name is null || namedProject is not null
                ? Call(ChatTools.ProjectStructure, ("project", project.Id))
                : Call(ChatTools.ProjectStructure, ("project", project.Id), ("name", name));
    }

    /// <summary>The sub-project of "what depends on X" / "was hängt von X ab" / "qu'est-ce qui dépend de X", or null.</summary>
    internal static string? DependsOnName(string lower)
    {
        var match = DependsOnIntent().Match(lower);
        if (!match.Success) return null;
        var name = match.Groups["name"].Value.Trim('.', ',', '?', '!', ':', ';', '"', '\'', '`', '(', ')');
        return name.Length is >= 2 and <= 120 ? name : null;
    }

    [GeneratedRegex(@"\bsub[\s-]?projects?\b|\bsubprojects?\b|\b(?:in|of|into)\s+(?:the|this|my|its|a)\s+solution\b|\bsolution\s+(?:files?|folders?|projects?|contains?|has|have)\b|\.slnx?\b|\b(?:projects?|modules?|packages?|crates?|apps?)\s+(?:in|of)\s+(?:the\s+|this\s+|my\s+)?(?:solution|workspace|monorepo|mono-repo)\b|\bworkspaces?\b|\bmonorepo\b|\b(?:project|code|folder|solution|repo|repository|codebase)\s+structure\b|\bstructure\s+of\b|\bhow\s+is\s+[\w.\-]+\s+(?:organi[sz]ed|structured)\b|\b(?:which|what)\s+(?:modules|layers|packages|crates)\b|\blayers\b|\bproject\s+references?\b|\bdependents\b" +
                    @"|\bunterprojekt\w*|\bteilprojekt\w*|\bprojektmappe\w*|\bin\s+der\s+solution\b|\bmodule\b|\bschichten\b|\bprojektstruktur\b|\b(?:struktur|aufbau)\s+(?:von|des|der)\b|\bwie\s+ist\s+[\w.\-]+\s+(?:aufgebaut|strukturiert|organisiert)\b" +
                    @"|\bsous[\s-]projets?\b|\bdans\s+la\s+solution\b|\bmodules\b|\bstructure\s+du\s+projet\b|\bcouches\b" +
                    @"|\bsub[\s-]?proyectos?\b|\ben\s+la\s+soluci[oó]n\b|\bm[oó]dulos\b|\bestructura\s+del\s+proyecto\b|\bcapas\b" +
                    @"|\bsotto[\s-]?progett[io]\b|\bnella\s+soluzione\b|\bmoduli\b|\bstruttura\s+del\s+progetto\b|\blivelli\b" +
                    @"|\bsub[\s-]?projetos?\b|\bna\s+solu[cç][aã]o\b|\bestrutura\s+do\s+projeto\b|\bcamadas\b" +
                    @"|\balt[\s-]?proje\w*|\bmodül\w*|\bproje\s+yapısı\b|\bkatman\w*" +
                    @"|υποέργ\w*|δομή\s+του\s+έργου|ενότητ\w*|επίπεδα" +
                    @"|مشاريع\s+فرعية|مشروع\s+فرعي|المشاريع\s+الفرعية|هيكل\s+المشروع|بنية\s+المشروع|وحدات|طبقات",
        RegexOptions.CultureInvariant, 1000)]
    private static partial Regex StructureIntent();

    [GeneratedRegex(@"(?:\bdepends?\s+on|\bdépend(?:ent)?\s+de|\bdepende(?:n)?\s+de|\bdipend(?:e|ono)\s+da|\bhängt\s+von|\bhängen\s+von|\bbaut\s+auf|εξαρτ\w*\s+από|(?:يعتمد|تعتمد)\s+على)\s+(?<name>[\p{L}\p{N}_.\-/@:]+)",
        RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex DependsOnIntent();
}
