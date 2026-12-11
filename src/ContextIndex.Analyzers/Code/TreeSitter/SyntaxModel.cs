// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>How a call names its target.</summary>
internal enum CallForm
{
    /// <summary><c>helper()</c>: a function of the module/package, a method of the enclosing type (Java) or a class (Python instantiation).</summary>
    Name,
    /// <summary><c>receiver.name()</c>: a method of the receiver's type, or a function of an imported module.</summary>
    Member,
    /// <summary><c>new Name()</c> / composite literal: an instantiation of a type.</summary>
    New,
}

/// <summary>
/// A call or instantiation inside a declaration (or at file level when <paramref name="Caller"/> is null).
/// </summary>
/// <param name="Receiver">For <see cref="CallForm.Member"/>: the receiver as written when it is a plain path (<c>this</c>, <c>self.repo</c>,
/// <c>owners</c>, <c>render</c>); calls on other expressions are not recorded.</param>
/// <param name="Name">The called function/method name, or the instantiated type name (may be qualified, <c>models.Order</c>).</param>
internal sealed record CallSite(CodeDeclaration? Caller, CallForm Form, string? Receiver, string Name, int Line);

/// <summary>
/// A name an import statement binds in the file: <c>from .models import Order as O</c> binds <c>O</c> to member <c>Order</c> of module
/// <c>app.models</c>; <c>import * as fs from './fs'</c> and Go/Python module imports bind the whole module (<see cref="Member"/> null).
/// </summary>
/// <param name="Module">Module id as in <c>library:</c> keys (JavaScript, Python, Go), or the package / type path (Java).</param>
internal sealed record ImportBinding(string LocalName, string Module, string? Member);

/// <summary>What the Tree-sitter extraction found in one file.</summary>
internal sealed class SyntaxFile
{
    /// <summary>All declarations in source order (nested ones follow their parent), as <see cref="CodeStructureParser"/> returns them.</summary>
    public List<CodeDeclaration> Declarations { get; } = [];

    public List<CallSite> Calls { get; } = [];

    /// <summary>Import bindings by local name (the last binding of a name wins).</summary>
    public Dictionary<string, ImportBinding> Bindings { get; } = new(StringComparer.Ordinal);

    /// <summary>Modules whose names are all re-exported (<c>export * from './x'</c>, <c>from .x import *</c>).</summary>
    public List<string> WildcardModules { get; } = [];

    /// <summary>Declared types of parameters and local variables per callable, and of fields per type (name → type as written).</summary>
    public Dictionary<CodeDeclaration, Dictionary<string, string>> VariableTypes { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>The file has wildcard imports of other packages (Java <c>import a.b.*</c>): unqualified type names may come from there.</summary>
    public bool HasWildcardTypeImports { get; set; }

    /// <summary>Lines covered by syntax errors (outermost ERROR nodes and missing nodes), 1-based.</summary>
    public HashSet<int> ErrorLines { get; } = [];

    public void SetVariableType(CodeDeclaration? scope, string name, string? type)
    {
        if (scope is null || string.IsNullOrEmpty(name) || string.IsNullOrWhiteSpace(type)) return;
        if (!VariableTypes.TryGetValue(scope, out var types)) VariableTypes[scope] = types = new(StringComparer.Ordinal);
        types[name] = type.Trim();
    }

    public string? VariableType(CodeDeclaration? scope, string name) =>
        scope is not null && VariableTypes.TryGetValue(scope, out var types) ? types.GetValueOrDefault(name) : null;
}

/// <summary>
/// What the call resolution needs of one analyzed file: its syntax and the keys its declarations got. Kept small (no text, chunks or trees),
/// so that the call graph can reuse the file analysis of the same indexing run (<see cref="TreeSitterCodeAnalyzer"/>).
/// </summary>
internal sealed class FileSymbols
{
    public required string Path { get; init; }
    public required string Language { get; init; }
    public required string DocumentKey { get; init; }
    public required SyntaxFile Syntax { get; init; }
    /// <summary>Entity key of every declaration that became an entity.</summary>
    public required IReadOnlyDictionary<CodeDeclaration, string> Keys { get; init; }
    /// <summary>All entity keys of the file (declarations and the library).</summary>
    public required IReadOnlySet<string> EntityKeys { get; init; }
    public required string ModuleId { get; init; }
    public string? Prefix { get; init; }
    public string? LibraryKey { get; init; }
}
