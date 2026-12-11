// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.Media.Analysis;

/// <summary>
/// Everything the dependency analysis knows about one state of the repository (working tree or a revision): languages, strings,
/// components, style sheets, fonts, page scripts and the capture code. Built once per state; the fingerprints of every screenshot are
/// computed from it.
/// </summary>
public sealed class UiModel
{
    private readonly Dictionary<string, string> fileHashes = new(StringComparer.Ordinal);

    public UiModel(IRepoFiles files, MediaConfig config, IEnumerable<string>? knownShotNames = null)
    {
        Files = files;
        Config = config;
        Languages = LanguageCatalog.Discover(files, config);
        Resx = new ResxIndex(files, config, Languages);
        Graph = new RazorGraph(files, config);
        Captures = new CaptureCatalog(files, config, knownShotNames);

        var shell = config.Web.Shell.Select(p => Graph.Units.Values.FirstOrDefault(u => u.IsComponent && u.Files.Contains(p)))
            .OfType<UiUnit>().ToList();
        Shell = shell;
        var wwwroot = config.Web.WwwRoot;
        // The global style sheets and scripts are the ones the document shell links, in its order (the cascade order).
        var linked = shell.SelectMany(u => u.AssetRefs).Distinct().ToList();
        GlobalSheets = linked.Where(r => r.EndsWith(".css", StringComparison.Ordinal))
            .Select(r => wwwroot + r).Where(files.Exists)
            .Select(p => new CssSheet(p, files.ReadText(p) ?? "")).ToList();
        foreach (var unit in Graph.Units.Values.Where(u => u.ScopedCss is not null))
            ScopedSheets[unit.Name] = new CssSheet(unit.ScopedCss!, files.ReadText(unit.ScopedCss!) ?? "");
        foreach (var sheet in GlobalSheets.Concat(ScopedSheets.Values))
            foreach (var rule in sheet.Rules.Where(r => r.IsFontFace)) Fonts.Add(new FontFace(rule, sheet.File));
        foreach (var script in linked.Where(r => r.EndsWith(".js", StringComparison.Ordinal)).Select(r => wwwroot + r).Where(files.Exists))
        {
            var blocks = ScriptModel.Split(script, files.ReadText(script) ?? "");
            GlobalScripts.AddRange(blocks);
            foreach (var block in blocks.Where(b => b.Text.Contains("window.ci", StringComparison.Ordinal)))
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(block.Text, @"window\.ci(?:\.(\w+)\s*=|\s*=\s*\{([^}]*)\})"))
                {
                    if (m.Groups[1].Success) ExportedApis.Add(m.Groups[1].Value);
                    foreach (var name in m.Groups[2].Value.Split([',', ' ', '\n'], StringSplitOptions.RemoveEmptyEntries))
                        ExportedApis.Add(name.Split(':')[0].Trim());
                }
        }
        foreach (var unit in Graph.Units.Values)
        {
            KnownClasses.UnionWith(unit.Classes);
            KnownClassPrefixes.UnionWith(unit.ClassPrefixes);
        }
    }

    public IRepoFiles Files { get; }
    public MediaConfig Config { get; }
    public IReadOnlyList<UiLanguage> Languages { get; }
    public ResxIndex Resx { get; }
    public RazorGraph Graph { get; }
    public CaptureCatalog Captures { get; }
    public IReadOnlyList<UiUnit> Shell { get; }
    public List<CssSheet> GlobalSheets { get; }
    public Dictionary<string, CssSheet> ScopedSheets { get; } = new(StringComparer.Ordinal);
    public List<FontFace> Fonts { get; } = [];
    public List<ScriptBlock> GlobalScripts { get; } = [];
    public HashSet<string> ExportedApis { get; } = new(StringComparer.Ordinal);
    public HashSet<string> KnownClasses { get; } = new(StringComparer.Ordinal);
    public HashSet<string> KnownClassPrefixes { get; } = new(StringComparer.Ordinal);

    public UiLanguage Language(string code) => Languages.FirstOrDefault(l => l.Code == code) ?? new UiLanguage(code, false);

    /// <summary>SHA-256 of a file's content (line endings normalised for text), or a marker for a missing file.</summary>
    public string HashOf(string path)
    {
        lock (fileHashes)
        {
            if (fileHashes.TryGetValue(path, out var cached)) return cached;
            var bytes = Files.ReadBytes(path);
            var hash = bytes is null ? "missing"
                : IsText(path) ? Hashing.Sha256(IRepoFiles.Decode(bytes)) : Hashing.Sha256(bytes);
            fileHashes[path] = hash;
            return hash;
        }
    }

    private static bool IsText(string path) =>
        path.EndsWith(".cs", StringComparison.Ordinal) || path.EndsWith(".razor", StringComparison.Ordinal) || path.EndsWith(".css", StringComparison.Ordinal)
        || path.EndsWith(".js", StringComparison.Ordinal) || path.EndsWith(".resx", StringComparison.Ordinal) || path.EndsWith(".html", StringComparison.Ordinal)
        || path.EndsWith(".json", StringComparison.Ordinal) || path.EndsWith(".svg", StringComparison.Ordinal) || path.EndsWith(".mjs", StringComparison.Ordinal)
        || path.EndsWith(".ts", StringComparison.Ordinal) || path.EndsWith(".tsx", StringComparison.Ordinal) || path.EndsWith(".md", StringComparison.Ordinal);

    /// <summary>The hash of every file under the prefixes (a directory with a trailing slash, or a file).</summary>
    public string HashOfAll(IEnumerable<string> prefixes) =>
        Hashing.Combine(prefixes.SelectMany(p => Files.List(p)).Distinct().Select(f => KeyValuePair.Create(f, HashOf(f))));
}
