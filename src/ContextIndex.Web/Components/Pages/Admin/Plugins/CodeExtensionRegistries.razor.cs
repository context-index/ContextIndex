// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Code;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class CodeExtensionRegistries
{
    private string query = "";

    private bool Matches(params IEnumerable<string> terms) =>
        terms.Any(term => term.Contains(this.query.Trim(), StringComparison.OrdinalIgnoreCase));

    private IReadOnlyList<AnalyzerDescriptor> FilteredAnalyzers => this.analyzers.Where(a => Matches(a.DisplayName, a.Id, a.Type, a.Origin)).ToList();
    private IReadOnlyList<LanguageAnalysis> FilteredLanguages => this.languages.Where(l => Matches(l.Language.DisplayName, l.Language.Id)
        || Matches(l.Language.Extensions) || Matches(l.Language.FileNames) || Matches(l.Analyzers)).ToList();

    private IReadOnlyList<AnalyzerDescriptor> analyzers = [];

    private IReadOnlyList<LanguageAnalysis> languages = [];
    private bool treeSitterEnabled;
    private IReadOnlyList<string> treeSitterLoaded = [];
    private IReadOnlyDictionary<string, string> treeSitterFailed = new Dictionary<string, string>();

    private string TreeSitterSummary => !treeSitterEnabled ? "disabled" : treeSitterFailed.Count == 0 ? "active" : "unavailable";

    private static Tone LevelTone(CodeAnalysisLevel level) => level switch
    {
        CodeAnalysisLevel.Compiler or CodeAnalysisLevel.Parser => Tone.Success,
        CodeAnalysisLevel.Syntax => Tone.Accent,
        CodeAnalysisLevel.Structural => Tone.Info,
        _ => Tone.Neutral,
    };

    protected override void OnInitialized()
    {
        base.OnInitialized();
        Load();
    }
    protected override Task OnPluginsChangedAsync()
    {
        Load();
        return Task.CompletedTask;
    }

    private void Load()
    {
        // Plugin analyzers first (what an administrator approved is on the first page, however many built-in analyzers there are), then by type and id.
        analyzers = Registry.Describe().OrderBy(a => a.Origin == "built-in").ThenBy(a => a.Type, StringComparer.Ordinal).ThenBy(a => a.Id, StringComparer.Ordinal).ToList();
        // The level that applies on this machine: Tree-sitter languages fall back to the structural analyzer when the native library,
        // a grammar or the switch keeps Tree-sitter from running.
        treeSitterEnabled = CodeAnalysisCatalog.TreeSitterEnabled;
        (treeSitterLoaded, treeSitterFailed) = CodeAnalysisCatalog.TreeSitterGrammarStatus();
        languages = CodeAnalysisCatalog.Describe();
    }
}
