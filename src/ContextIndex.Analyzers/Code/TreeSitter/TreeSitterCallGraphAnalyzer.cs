// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// Calls between the files of a source folder for the Tree-sitter languages (<see cref="TreeSitterLanguages"/>): a corpus analyzer, because
/// only the whole folder shows whether a target exists. It parses every file, collects the keys, re-exports (<c>__init__.py</c>,
/// <c>index.ts</c>), base types and field types of all declarations, and then resolves each file's call sites against them
/// (<see cref="CallResolver"/>): a relation is only written when its target exists, so the call graph adds no unresolved relations.
/// Calls within a file come from <see cref="TreeSitterCodeAnalyzer"/>.
/// </summary>
public sealed class TreeSitterCallGraphAnalyzer : ICorpusAnalyzer
{
    public const string AnalyzerId = "tree-sitter-calls";

    private const int MaxExportDepth = 4;

    public string Id => AnalyzerId;
    public string DisplayName => "Call graph (Tree-sitter: TypeScript, JavaScript, Vue, Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, shell, Haskell, Julia)";
    public string Version => "1.1.0";

    public bool CanAnalyze(SourceFileDescriptor file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return TreeSitterCodeAnalyzer.Claims(file.RelativePath);
    }

    public Task<IReadOnlyDictionary<string, DocumentAnalysis>> AnalyzeAsync(CorpusContext context, IReadOnlyList<SourceFile> files, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(files);
        var parsed = new List<FileSymbols>(files.Count);
        var results = new Dictionary<string, DocumentAnalysis>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var documentKey = context.DocumentKeyFor(file.RelativePath);
            // Files analyzed by this indexing run: their symbols are reused (same content instance), the others are parsed here.
            if (TreeSitterCodeAnalyzer.SymbolCache.TryGetValue(file.Content, out var cached) && cached.Path == file.RelativePath && cached.DocumentKey == documentKey)
            {
                parsed.Add(cached);
                continue;
            }
            if (TreeSitterCodeAnalyzer.FallbackCache.TryGetValue(file.Content, out _)) continue; // analyzed structurally in this run
            var fileContext = new AnalysisContext
            {
                ProjectId = context.ProjectId, SourceName = context.SourceName, SourceKind = context.SourceKind,
                DocumentKey = documentKey, FactCertainty = context.FactCertainty, Services = context.Services, LinkedProjects = context.LinkedProjects,
            };
            try
            {
                if (ParsedFile.Parse(file.RelativePath, file.Content, fileContext, structureOnly: true, cancellationToken, out _) is { } one) parsed.Add(one.Symbols);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The file analysis reports the failure (and falls back); this file just adds no calls.
                var failed = new DocumentAnalysis();
                failed.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Info, "Call graph skipped this file: " + ex.Message, null, AnalyzerId));
                results[file.RelativePath] = failed;
            }
        }

        var resolvers = parsed.Select(p => new CallResolver(p)).ToList();
        var targets = new FolderTargets(parsed, resolvers);
        for (var i = 0; i < parsed.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var file = parsed[i];
            var local = file.EntityKeys;
            var analysis = new DocumentAnalysis();
            foreach (var call in resolvers[i].Resolve(targets, key => !local.Contains(key)))
                analysis.Relations.Add(ParsedFile.Relation(call, context.FactCertainty, file.Language));
            analysis.Deduplicate();
            results[file.Path] = analysis;
        }
        return Task.FromResult<IReadOnlyDictionary<string, DocumentAnalysis>>(results);
    }

    /// <summary>Keys, modules, re-exports, bases and field types of all files of the folder.</summary>
    private sealed class FolderTargets : ICallTargets
    {
        private readonly HashSet<string> keys = new(StringComparer.Ordinal);
        private readonly HashSet<string> modules = new(StringComparer.Ordinal);
        /// <summary>Module ids by their last segment (Go import paths are matched by their trailing directories).</summary>
        private readonly Dictionary<string, List<string>> modulesByLastSegment = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, ImportBinding>> exports = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<string>> wildcards = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<string>> bases = new(StringComparer.Ordinal);
        private readonly Dictionary<(string Type, string Field), List<string>> fields = new();
        private readonly Dictionary<string, List<string>> moduleIdCache = new(StringComparer.Ordinal);
        private readonly Dictionary<(string Module, string Member), List<string>> memberPathCache = new();

        public FolderTargets(List<FileSymbols> files, List<CallResolver> resolvers)
        {
            for (var i = 0; i < files.Count; i++)
            {
                var file = files[i];
                var resolver = resolvers[i];
                keys.UnionWith(file.EntityKeys);
                var module = file.ModuleId;
                if (modules.Add(module))
                {
                    var last = module[(module.LastIndexOf('.') + 1)..];
                    if (!modulesByLastSegment.TryGetValue(last, out var list)) modulesByLastSegment[last] = list = [];
                    list.Add(module);
                }
                if (!exports.TryGetValue(module, out var moduleExports)) exports[module] = moduleExports = new(StringComparer.Ordinal);
                foreach (var (name, binding) in file.Syntax.Bindings) moduleExports.TryAdd(name, binding);
                if (file.Syntax.WildcardModules.Count > 0)
                {
                    if (!wildcards.TryGetValue(module, out var list)) wildcards[module] = list = [];
                    list.AddRange(file.Syntax.WildcardModules);
                }
                foreach (var (type, typeBases) in resolver.TypeBases())
                {
                    if (!bases.TryGetValue(type, out var list)) bases[type] = list = [];
                    list.AddRange(typeBases);
                }
                foreach (var (type, field, types) in resolver.FieldTypes())
                {
                    if (!fields.TryGetValue((type, field), out var list)) fields[(type, field)] = list = [];
                    list.AddRange(types);
                }
            }
        }

        public bool Exists(string key) => keys.Contains(key);

        public IEnumerable<string> ModuleIds(string module)
        {
            if (modules.Contains(module)) return [module];
            if (moduleIdCache.TryGetValue(module, out var cached)) return cached;
            // github_com.gin-gonic.gin.render → render (the package directory in this folder): the longest module id the import path ends with.
            var last = module[(module.LastIndexOf('.') + 1)..];
            var matches = modulesByLastSegment.GetValueOrDefault(last)?
                .Where(m => module.EndsWith("." + m, StringComparison.Ordinal)).ToList() ?? [];
            var longest = matches.Count == 0 ? 0 : matches.Max(m => m.Length);
            var result = matches.Count == 0 ? [module] : matches.Where(m => m.Length == longest).ToList();
            moduleIdCache[module] = result;
            return result;
        }

        public IEnumerable<string> MemberPaths(string module, string member)
        {
            // Memoized: wildcard imports (Haskell, Julia includes, shell sources) look the same names up through the same modules often.
            if (memberPathCache.TryGetValue((module, member), out var cached)) return cached;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<string>();
            Collect(module, member, 0, seen, result);
            memberPathCache[(module, member)] = result;
            return result;
        }

        private void Collect(string module, string member, int depth, HashSet<string> seen, List<string> result)
        {
            foreach (var id in ModuleIds(module))
            {
                if (!seen.Add(id + "\n" + member)) continue;
                result.Add(EntityKey.Normalize(id + "." + member));
                if (depth >= MaxExportDepth) continue;
                // Re-exported: `from .applications import FastAPI` in fastapi/__init__.py, `export { a } from './a'` in index.ts.
                if (exports.GetValueOrDefault(id)?.GetValueOrDefault(member) is { } reexport)
                {
                    if (reexport.Member is { } name && name != "default") Collect(reexport.Module, name, depth + 1, seen, result);
                    else if (reexport.Member is null) result.Add(EntityKey.Normalize(reexport.Module));
                }
                foreach (var wildcard in wildcards.GetValueOrDefault(id) ?? []) Collect(wildcard, member, depth + 1, seen, result);
            }
        }

        public IEnumerable<string> BasesOf(string typeBody) => bases.GetValueOrDefault(typeBody) ?? [];

        public IEnumerable<string> FieldTypes(string typeBody, string field) => fields.GetValueOrDefault((typeBody, field)) ?? [];
    }
}
