// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Text;

/// <summary>How deeply ContextIndex understands a language.</summary>
public enum LanguageDepth
{
    /// <summary>Compiler-grade analysis (Roslyn for C#, dedicated parsers for SQL and Dart).</summary>
    Semantic = 0,
    /// <summary>Structure-aware: declarations with line ranges, imports, declaration-aligned chunks (generic analyzer).</summary>
    Structural = 1,
    /// <summary>Key-path-aware chunks of configuration files (YAML, JSON, TOML, INI, .env templates).</summary>
    Configuration = 2,
    /// <summary>Chunks only (paragraphs, headings).</summary>
    Text = 3,
    /// <summary>
    /// Syntax trees (Tree-sitter): declarations with exact ranges, imports and calls within and between files; structural where the
    /// native Tree-sitter library or the grammar does not load (the Plugins page shows the level that applies on the machine).
    /// </summary>
    Syntax = 4,
}

/// <summary>A source language known to ContextIndex.</summary>
/// <param name="Id">Lowercase identifier; also the document kind of matching files (e.g. <c>typescript</c>).</param>
/// <param name="DisplayName">Name shown in the UI and the docs.</param>
/// <param name="Depth">Analysis depth.</param>
/// <param name="Extensions">Extensions with the leading dot.</param>
/// <param name="FileNames">Well-known file names (case-insensitive), e.g. <c>Dockerfile</c>.</param>
/// <param name="Interpreters">Shebang interpreters, e.g. <c>python3</c>.</param>
public sealed record SourceLanguage(string Id, string DisplayName, LanguageDepth Depth, IReadOnlyList<string> Extensions,
    IReadOnlyList<string> FileNames, IReadOnlyList<string> Interpreters)
{
    /// <summary>True for programming, script and build languages (not documentation or configuration formats).</summary>
    public bool IsCode => Depth is LanguageDepth.Semantic or LanguageDepth.Syntax or LanguageDepth.Structural || Id is "batch";
}

/// <summary>
/// Catalog of the languages ContextIndex recognizes: detection by extension, well-known file name (<c>Dockerfile</c>,
/// <c>Makefile</c>, <c>CMakeLists.txt</c>) and shebang line. The language id is the document kind of a file.
/// </summary>
public static class SourceLanguages
{
    private static readonly string[] None = [];

    /// <summary>Every language, the built-in dedicated analyzers first.</summary>
    public static IReadOnlyList<SourceLanguage> All { get; } =
    [
        new("csharp", "C#", LanguageDepth.Semantic, [".cs"], None, None),
        new("sql", "SQL", LanguageDepth.Semantic, [".sql"], None, None),
        new("dart", "Dart / Flutter", LanguageDepth.Semantic, [".dart"], None, None),
        new("typescript", "TypeScript", LanguageDepth.Syntax, [".ts", ".tsx", ".mts", ".cts"], None, ["ts-node", "tsx", "deno", "bun"]),
        new("javascript", "JavaScript", LanguageDepth.Syntax, [".js", ".jsx", ".mjs", ".cjs"], None, ["node", "nodejs"]),
        new("vue", "Vue", LanguageDepth.Syntax, [".vue"], None, None),
        new("svelte", "Svelte", LanguageDepth.Syntax, [".svelte"], None, None),
        new("python", "Python", LanguageDepth.Syntax, [".py", ".pyi", ".pyw"], None, ["python", "python2", "python3", "pypy", "pypy3"]),
        new("java", "Java", LanguageDepth.Syntax, [".java"], None, None),
        new("kotlin", "Kotlin", LanguageDepth.Structural, [".kt", ".kts"], None, ["kotlin"]),
        new("scala", "Scala", LanguageDepth.Syntax, [".scala", ".sc"], None, ["scala"]),
        new("groovy", "Groovy / Gradle", LanguageDepth.Structural, [".groovy", ".gradle"], ["Jenkinsfile"], ["groovy"]),
        new("go", "Go", LanguageDepth.Syntax, [".go"], None, None),
        new("rust", "Rust", LanguageDepth.Syntax, [".rs"], None, None),
        new("php", "PHP", LanguageDepth.Syntax, [".php"], None, ["php"]),
        new("ruby", "Ruby", LanguageDepth.Syntax, [".rb", ".rake", ".gemspec"], ["Gemfile", "Rakefile", "Vagrantfile", "Podfile", "Fastfile"], ["ruby"]),
        new("swift", "Swift", LanguageDepth.Structural, [".swift"], None, ["swift"]),
        new("c", "C", LanguageDepth.Syntax, [".c", ".h"], None, None),
        new("cpp", "C++", LanguageDepth.Syntax, [".cpp", ".cc", ".cxx", ".hpp", ".hh", ".hxx"], None, None),
        new("csharp-script", "C# script", LanguageDepth.Structural, [".csx"], None, ["dotnet-script"]),
        new("shell", "Shell (sh, Bash, Zsh)", LanguageDepth.Syntax, [".sh", ".bash", ".zsh", ".ksh"], None, ["sh", "bash", "zsh", "ksh", "dash", "ash"]),
        new("powershell", "PowerShell", LanguageDepth.Structural, [".ps1", ".psm1", ".psd1"], None, ["pwsh", "powershell"]),
        new("lua", "Lua", LanguageDepth.Structural, [".lua"], None, ["lua", "luajit"]),
        new("haskell", "Haskell", LanguageDepth.Syntax, [".hs"], None, ["runhaskell", "runghc"]),
        new("julia", "Julia", LanguageDepth.Syntax, [".jl"], None, ["julia"]),
        new("perl", "Perl", LanguageDepth.Structural, [".pl", ".pm"], None, ["perl"]),
        new("graphql", "GraphQL", LanguageDepth.Structural, [".graphql", ".gql"], None, None),
        new("terraform", "Terraform / HCL", LanguageDepth.Structural, [".tf", ".hcl"], None, None),
        new("dockerfile", "Dockerfile", LanguageDepth.Structural, [".dockerfile"], ["Dockerfile", "Containerfile"], None),
        new("makefile", "Makefile", LanguageDepth.Structural, [".mk"], ["Makefile", "GNUmakefile"], ["make"]),
        new("cmake", "CMake", LanguageDepth.Structural, [".cmake"], ["CMakeLists.txt"], None),
        new("batch", "Windows batch", LanguageDepth.Text, [".bat", ".cmd"], None, None),
        new("yaml", "YAML", LanguageDepth.Configuration, [".yml", ".yaml"], None, None),
        new("json", "JSON", LanguageDepth.Configuration, [".json", ".jsonc"], None, None),
        new("toml", "TOML", LanguageDepth.Configuration, [".toml"], None, None),
        new("ini", "INI / properties", LanguageDepth.Configuration, [".ini", ".cfg", ".conf", ".properties"], [".editorconfig"], None),
        new("dotenv", ".env template", LanguageDepth.Configuration, None, [".env.example", ".env.sample", ".env.template", ".env.dist"], None),
        // Build manifests: chunked as configuration; the manifest analyzer extracts sub-projects and their dependencies.
        new("msbuild", "MSBuild project", LanguageDepth.Configuration, [".csproj", ".fsproj", ".vbproj", ".props", ".targets"], None, None),
        new("solution", "Visual Studio solution", LanguageDepth.Configuration, [".sln", ".slnx"], None, None),
        new("gomod", "Go module / workspace", LanguageDepth.Configuration, None, ["go.mod", "go.work"], None),
        new("maven", "Maven POM", LanguageDepth.Configuration, None, ["pom.xml"], None),
    ];

    private static readonly Dictionary<string, SourceLanguage> ById = All.ToDictionary(l => l.Id, StringComparer.Ordinal);

    private static readonly Dictionary<string, SourceLanguage> ByExtension = All
        .SelectMany(l => l.Extensions.Select(e => (Extension: e, Language: l)))
        .ToDictionary(x => x.Extension, x => x.Language, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, SourceLanguage> ByFileName = All
        .SelectMany(l => l.FileNames.Select(n => (Name: n, Language: l)))
        .ToDictionary(x => x.Name, x => x.Language, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, SourceLanguage> ByInterpreter = All
        .SelectMany(l => l.Interpreters.Select(i => (Interpreter: i, Language: l)))
        .ToDictionary(x => x.Interpreter, x => x.Language, StringComparer.Ordinal);

    /// <summary>Directories whose extensionless files are indexed as scripts (their language comes from the shebang).</summary>
    private static readonly HashSet<string> ScriptDirectories = new(StringComparer.OrdinalIgnoreCase) { "scripts", "script", ".husky", "githooks", ".githooks" };

    /// <summary>
    /// Code extensions added to the default code extensions by the language support (everything structural or
    /// configuration with an extension, except the formats with dedicated analyzers).
    /// </summary>
    public static IReadOnlyList<string> GenericCodeExtensions { get; } = All
        .Where(l => l.Depth is not LanguageDepth.Semantic)
        .SelectMany(l => l.Extensions).ToArray();

    /// <summary>Extensions of the build manifests added in defaults revision 2 (MSBuild projects and props, solutions).</summary>
    public static IReadOnlyList<string> BuildManifestExtensions { get; } = All
        .Where(l => l.Id is "msbuild" or "solution").SelectMany(l => l.Extensions).ToArray();

    /// <summary>Document kinds of programming, script and build languages (for statistics and the "code" search tab).</summary>
    public static IReadOnlySet<string> CodeKinds { get; } = new HashSet<string>(All.Where(l => l.IsCode).Select(l => l.Id), StringComparer.Ordinal);

    /// <summary>Document kinds of configuration formats.</summary>
    public static IReadOnlySet<string> ConfigurationKinds { get; } =
        new HashSet<string>(All.Where(l => l.Depth == LanguageDepth.Configuration).Select(l => l.Id), StringComparer.Ordinal);

    public static SourceLanguage? Get(string id) => ById.GetValueOrDefault(id);

    /// <summary>Language of a path by well-known file name, then by extension; null when unknown.</summary>
    public static SourceLanguage? ForPath(string relativePath)
    {
        var name = FileName(relativePath);
        if (name.Length == 0) return null;
        if (ByFileName.TryGetValue(name, out var named)) return named;
        // Dockerfile.dev, Dockerfile.prod, app.Dockerfile, Makefile.inc, ...
        if (name.StartsWith("Dockerfile.", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Containerfile.", StringComparison.OrdinalIgnoreCase))
            return ById["dockerfile"];
        if (name.StartsWith("Makefile.", StringComparison.OrdinalIgnoreCase)) return ById["makefile"];
        var dot = name.LastIndexOf('.');
        return dot < 0 ? null : ByExtension.GetValueOrDefault(name[dot..]);
    }

    /// <summary>Language of an extension such as <c>.ts</c>; null when unknown.</summary>
    public static SourceLanguage? ForExtension(string extension) =>
        string.IsNullOrEmpty(extension) ? null : ByExtension.GetValueOrDefault(extension.StartsWith('.') ? extension : "." + extension);

    /// <summary>
    /// Language named by a shebang line (<c>#!/usr/bin/env python3</c>, <c>#!/bin/bash</c>, <c>#!/usr/bin/env -S deno run</c>);
    /// null when the line is no shebang or names an unknown interpreter.
    /// </summary>
    public static SourceLanguage? ForShebang(string? firstLine)
    {
        if (firstLine is null || !firstLine.StartsWith("#!", StringComparison.Ordinal)) return null;
        var parts = firstLine[2..].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        var index = 0;
        var program = Base(parts[0]);
        if (program == "env")
        {
            index = 1;
            while (index < parts.Length && parts[index].StartsWith('-')) index++;
            if (index >= parts.Length) return null;
            program = Base(parts[index]);
        }
        if (ByInterpreter.TryGetValue(program, out var language)) return language;
        // python3.12, ruby2.7, perl5.36
        var trimmed = program.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '.');
        return trimmed.Length > 0 && ByInterpreter.TryGetValue(trimmed, out language) ? language : null;

        static string Base(string path) => path[(path.LastIndexOf('/') + 1)..].ToLowerInvariant();
    }

    /// <summary>True for well-known build and configuration file names that have no indexed extension (Dockerfile, Makefile, ...).</summary>
    public static bool IsWellKnownFileName(string relativePath)
    {
        var name = FileName(relativePath);
        return ByFileName.ContainsKey(name)
               || name.StartsWith("Dockerfile.", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("Containerfile.", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// True for an extensionless file in a script directory (<c>scripts/</c>, <c>script/</c>, Git hook folders); its language
    /// is detected from the shebang when it is analyzed.
    /// </summary>
    public static bool IsExtensionlessScript(string relativePath)
    {
        var normalized = relativePath.Replace('\\', '/');
        var slash = normalized.LastIndexOf('/');
        if (slash <= 0) return false;
        var name = normalized[(slash + 1)..];
        if (name.Length == 0 || name.Contains('.', StringComparison.Ordinal)) return false;
        var directory = normalized[..slash];
        var parent = directory[(directory.LastIndexOf('/') + 1)..];
        return ScriptDirectories.Contains(parent);
    }

    private static string FileName(string relativePath)
    {
        var normalized = relativePath.Replace('\\', '/');
        return normalized[(normalized.LastIndexOf('/') + 1)..];
    }
}
