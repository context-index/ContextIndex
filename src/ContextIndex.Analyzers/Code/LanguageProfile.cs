// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;

namespace ContextIndex.Analyzers.Code;

/// <summary>How the end of a declaration is found.</summary>
internal enum BlockStyle
{
    /// <summary>Matching closing brace of the first <c>{</c> after the header (or the end of the statement).</summary>
    Braces,
    /// <summary>Indentation (Python): the body ends before the next line that is not indented deeper than the header.</summary>
    Indentation,
    /// <summary>Keyword pairs such as <c>def</c> … <c>end</c> (Ruby, Lua, CMake).</summary>
    KeywordEnd,
}

/// <summary>Where a declaration rule applies.</summary>
internal enum RuleScope
{
    /// <summary>At file level or directly inside a namespace/module.</summary>
    TopLevel,
    /// <summary>Directly inside a type body (class, struct, interface, impl, extension ...).</summary>
    Member,
    /// <summary>Both.</summary>
    Any,
}

/// <summary>How the qualified names (and keys) of a file's symbols are prefixed.</summary>
internal enum SymbolPrefix
{
    /// <summary>The module id derived from the path (<c>src/models/order.ts</c> → <c>src.models.order</c>).</summary>
    ModulePath,
    /// <summary>The file's package/namespace statement (Java, Kotlin, PHP, ...); no prefix without one.</summary>
    Namespace,
    /// <summary>No prefix: names are global (C/C++ linkage, Ruby constants, Swift module types, GraphQL schema types).</summary>
    Global,
}

/// <summary>How import statements of a language are turned into relation targets.</summary>
internal enum ImportStyle
{
    JavaScript,
    PythonFrom,
    PythonImport,
    JvmType,
    Go,
    Rust,
    RustModule,
    PhpUse,
    PhpInclude,
    RubyRequire,
    RubyRequireRelative,
    Swift,
    CInclude,
    CSharpLoad,
    NuGetReference,
    RelativePath,
    DottedModule,
    PerlUse,
    DockerFrom,
}

/// <summary>
/// A declaration pattern. Named groups: <c>name</c> (required unless <see cref="NameFromClosingLine"/>), <c>kw</c> (keyword that
/// selects the kind through <see cref="LanguageProfiles.KeywordKinds"/>), <c>owner</c> (receiver or out-of-line owner type),
/// <c>rest</c> (text after the name, parsed for base types), <c>bases</c> (base list), <c>trait</c> (Rust trait of an impl),
/// <c>type</c> (return type, checked against keywords), <c>mods</c> (modifiers).
/// </summary>
/// <param name="Kind">Entity kind, or <c>$kw</c> (from the keyword), <c>function</c> (becomes <c>method</c> in a type),
/// <c>constructor</c>, <c>impl</c>/<c>extension</c>/<c>companion</c> (transparent containers whose members belong to a type),
/// <c>block</c> (a section and chunk boundary without an entity, e.g. Terraform or Gradle blocks).</param>
internal sealed record DeclarationRule(Regex Pattern, string Kind, RuleScope Scope = RuleScope.Any)
{
    /// <summary>Discard the match unless a body (<c>{ … }</c>) follows (C functions without a return type on the same line).</summary>
    public bool RequireBody { get; init; }
    /// <summary>The name of an anonymous declaration comes from its closing line (<c>typedef struct { … } Name;</c>).</summary>
    public bool NameFromClosingLine { get; init; }
    /// <summary>The declaration ends before the next match of the same rule (Dockerfile stages, Makefile targets, batch labels).</summary>
    public bool EndAtNextMatch { get; init; }
    /// <summary>The name must equal the enclosing type's name (constructors written as <c>Name(</c>).</summary>
    public bool NameMustMatchContainer { get; init; }
    /// <summary>Optional declaration keyword stored as the <c>declaration</c> property (e.g. "trait", "macro").</summary>
    public string? Declaration { get; init; }
}

/// <summary>An import pattern applied to the comment-free text. Named groups: <c>module</c>, <c>names</c>, <c>local</c>, <c>system</c>, <c>block</c>.</summary>
internal sealed record ImportRule(Regex Pattern, ImportStyle Style);

/// <summary>Everything the generic analyzer knows about one language.</summary>
internal sealed class LanguageProfile
{
    public required string Id { get; init; }
    public required SyntaxSpec Syntax { get; init; }
    public BlockStyle Blocks { get; init; } = BlockStyle.Braces;
    public DeclarationRule[] Declarations { get; init; } = [];
    public ImportRule[] Imports { get; init; } = [];
    /// <summary>File-level package/namespace statement (group <c>name</c>).</summary>
    public Regex? NamespaceStatement { get; init; }
    public SymbolPrefix Prefix { get; init; } = SymbolPrefix.ModulePath;
    /// <summary>Emit a per-file <c>library</c> entity that imports point to (module-based languages).</summary>
    public bool EmitsLibrary { get; init; } = true;
    /// <summary>A newline at bracket depth 0 ends a declaration without a body (no <c>;</c> needed).</summary>
    public bool NewlineEndsStatements { get; init; } = true;
    /// <summary>Opening and closing keywords for <see cref="BlockStyle.KeywordEnd"/>.</summary>
    public string[] OpenKeywords { get; init; } = [];
    public string[] CloseKeywords { get; init; } = [];
    /// <summary>Ruby rules for <see cref="BlockStyle.KeywordEnd"/>: modifier <c>if</c>/<c>while</c> and <c>while … do</c> do not open.</summary>
    public bool RubyKeywordRules { get; init; }
    /// <summary>Keywords that are never declaration names or return types.</summary>
    public HashSet<string> Reserved { get; init; } = new(StringComparer.Ordinal);
    /// <summary>File extensions stripped from import specifiers (<c>./a.js</c> → <c>a</c>).</summary>
    public string[] ImportExtensions { get; init; } = [];
    /// <summary>File stems that stand for their directory (<c>index</c>, <c>__init__</c>, <c>mod</c>).</summary>
    public string[] IndexFileStems { get; init; } = [];
    /// <summary>Directory names up to which a path is stripped for the module id (<c>src</c> for Rust, <c>lib</c> for Perl).</summary>
    public string[] ModuleRoots { get; init; } = [];
    /// <summary>The module id is the directory (Go packages).</summary>
    public bool ModuleIsDirectory { get; init; }
    /// <summary>Keep the extension in the module id as a suffix (<c>bar.h</c> → <c>bar_h</c>), so headers and sources differ.</summary>
    public bool ModuleKeepsExtension { get; init; }
    /// <summary>Separator of qualified names in source (<c>.</c>, <c>::</c>, <c>\</c>).</summary>
    public string[] NameSeparators { get; init; } = ["."];
}
