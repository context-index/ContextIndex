// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using TreeSitter;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// Turns a Tree-sitter syntax tree into the declaration model of the structural analyzer (<see cref="CodeDeclaration"/>, so that keys,
/// sections and chunks are built exactly as before) plus what only a syntax tree shows: call sites, import bindings and declared
/// variable types. One walk per file: declarations recurse (their nesting is shallow), everything else is walked with an explicit stack,
/// so deeply nested expressions cannot overflow the stack.
/// </summary>
/// <remarks>
/// As in <see cref="CodeStructureParser"/>, declarations inside function bodies (local functions, lambdas, anonymous classes) are not
/// reported; calls inside them belong to the enclosing declaration.
/// </remarks>
internal abstract class SyntaxExtractor
{
    private const int MaxHeaderLength = 300;

    protected SyntaxExtractor(LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId)
    {
        Grammar = grammar;
        Scanned = scanned;
        Profile = profile;
        Path = path;
        ModuleId = moduleId;
    }

    protected LoadedGrammar Grammar { get; }
    protected ScannedSource Scanned { get; }
    protected LanguageProfile Profile { get; }
    protected string Path { get; }
    /// <summary>Module id of the file (<see cref="CodeModules.ModuleId"/>), for resolving relative imports.</summary>
    protected string ModuleId { get; }
    protected SyntaxFile File { get; } = new();
    private CancellationToken cancellation;
    private int visited;

    public SyntaxFile Extract(Node root, CancellationToken cancellationToken)
    {
        cancellation = cancellationToken;
        if (root.HasError) CollectErrorLines(root, File.ErrorLines, ErrorsSpoilParent);
        Walk(root, container: null, caller: null, declarations: true);
        foreach (var declaration in File.Declarations)
            declaration.LeadingLine = CodeStructureParser.LeadingLine(Scanned, Math.Min(declaration.StartLine, Scanned.LineCount), 1);
        return File;
    }

    /// <summary>Declares <paramref name="node"/> (and walks its body) when it is a declaration in this context; false otherwise.</summary>
    protected abstract bool TryDeclare(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller);

    /// <summary>Records calls, imports and variable types of a node that is not a declaration (its children are walked afterwards).</summary>
    protected abstract void OnNode(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller);

    /// <summary>
    /// A syntax error may change the meaning of the whole enclosing node (C/C++ macros: <c>FMT_BEGIN_NAMESPACE namespace x {</c> parses as
    /// a function named <c>namespace</c>): the lines of the error's parent count as error lines, so that declarations the structural analyzer
    /// finds there make the file fall back.
    /// </summary>
    protected virtual bool ErrorsSpoilParent => false;

    /// <summary>Expressions inside which nothing is a declaration any more (lambdas, anonymous classes, function expressions).</summary>
    protected virtual bool IsDeclarationBarrier(string type) => false;

    /// <summary>Walks the children of <paramref name="root"/> (not the node itself).</summary>
    protected void Walk(Node? root, CodeDeclaration? container, CodeDeclaration? caller, bool declarations)
    {
        if (root is null) return;
        var stack = new Stack<(Node Node, bool Declarations)>();
        PushChildren(stack, root, declarations);
        while (stack.Count > 0)
        {
            var (node, allowed) = stack.Pop();
            if ((++visited & 4095) == 0) cancellation.ThrowIfCancellationRequested();
            var type = Grammar.TypeOf(node);
            if (allowed && TryDeclare(node, type, container, caller)) continue;
            OnNode(node, type, container, caller);
            PushChildren(stack, node, allowed && !IsDeclarationBarrier(type));
        }
    }

    /// <summary>Walks <paramref name="node"/> itself and its descendants (expression bodies: <c>def f = g()</c>), no declarations.</summary>
    protected void WalkExpression(Node? node, CodeDeclaration? container, CodeDeclaration? caller)
    {
        if (node is null) return;
        OnNode(node, Grammar.TypeOf(node), container, caller);
        Walk(node, container, caller, declarations: false);
    }

    private static void PushChildren(Stack<(Node, bool)> stack, Node node, bool declarations)
    {
        var children = node.NamedChildren;
        for (var i = children.Count - 1; i >= 0; i--) stack.Push((children[i], declarations));
    }

    // ───────────────────────── declarations ─────────────────────────

    /// <summary>Adds a declaration with the line conventions of <see cref="CodeStructureParser"/>.</summary>
    /// <param name="outer">The whole declaration including decorators, annotations and <c>export</c>.</param>
    /// <param name="nameNode">The name (its line is the declaration line and gives the header).</param>
    /// <param name="startLine">Overrides the first line (decorators that are siblings of the declaration).</param>
    protected CodeDeclaration Declare(string kind, string name, Node outer, Node? nameNode, CodeDeclaration? parent, bool hasBody,
        string? owner = null, string? receiver = null, string? keyword = null, string? declaration = null, int? startLine = null, string? trait = null)
    {
        var start = startLine ?? Line(outer);
        var declarationLine = nameNode is null ? Line(outer) : Line(nameNode);
        var header = declarationLine <= Scanned.LineCount ? Scanned.Lines[declarationLine - 1].Trim() : "";
        var result = new CodeDeclaration
        {
            Kind = kind,
            Name = name,
            StartLine = Math.Min(start, declarationLine),
            DeclarationLine = declarationLine,
            EndLine = Math.Max(declarationLine, EndLine(outer)),
            Header = header.Length > MaxHeaderLength ? header[..MaxHeaderLength] : header,
            Parent = parent,
            Owner = owner,
            Receiver = receiver,
            Keyword = keyword,
            Declaration = declaration,
            Trait = trait,
            HasBody = hasBody,
        };
        File.Declarations.Add(result);
        parent?.Children.Add(result);
        return result;
    }

    /// <summary>
    /// The kind of a function declaration as <see cref="CodeStructureParser"/> decides it: a method inside a type (or with a receiver), a
    /// constructor when it is named like the type or like the language's constructor (<c>constructor</c>, <c>__init__</c>), else a function.
    /// </summary>
    protected string FunctionKind(string name, CodeDeclaration? container, string? receiver)
    {
        var containerType = container?.TypeName;
        var typeName = containerType ?? receiver;
        var bare = name.TrimStart('~');
        if (typeName is not null && string.Equals(LastSegment(typeName), bare, StringComparison.Ordinal) && Profile.Id is not ("python" or "ruby"))
            return name.StartsWith('~') ? EntityKinds.Method : EntityKinds.Constructor;
        if (containerType is not null && name is "constructor" or "__init__" or "initialize" or "__construct" or "new" && Profile.Id is not "rust")
            return EntityKinds.Constructor;
        return containerType is not null || receiver is not null ? EntityKinds.Method : EntityKinds.Function;
    }

    protected static bool IsTypeContainer(CodeDeclaration? container) => container is { IsTypeLike: true };

    /// <summary>
    /// First line of the attribute siblings directly above a declaration (Rust <c>#[derive(…)]</c>): contiguous attribute nodes without
    /// blank lines or comments between them, as <see cref="CodeStructureParser"/> extends a declaration upwards; null when there are none.
    /// </summary>
    protected int? AttributeStart(Node node, string attributeType)
    {
        int? start = null;
        var next = Line(node);
        for (var sibling = node.PreviousNamedSibling; sibling is not null; sibling = sibling.PreviousNamedSibling)
        {
            // A comment at the end of an attribute's line (#[cfg(unix)] // why) does not separate it from the declaration.
            if (Grammar.TypeOf(sibling) is "line_comment" or "comment" && sibling.PreviousNamedSibling is { } before
                && Grammar.TypeOf(before) == attributeType && EndLine(before) == Line(sibling))
                continue;
            if (Grammar.TypeOf(sibling) != attributeType || EndLine(sibling) < next - 1) break;
            next = Line(sibling);
            start = next;
        }
        return start;
    }

    /// <summary>File level or directly inside a namespace/module (where the structural analyzer's "top-level" rules apply).</summary>
    protected static bool IsTopLevel(CodeDeclaration? container) => container is null or { IsNamespace: true };

    // ───────────────────────── helpers ─────────────────────────

    protected static int Line(Node node) => node.StartPosition.Row + 1;

    /// <summary>1-based last line; a node that ends at the start of a line (after its newline) ends on the line before.</summary>
    protected static int EndLine(Node node)
    {
        var end = node.EndPosition;
        var start = node.StartPosition;
        return end.Column == 0 && end.Row > start.Row ? end.Row : end.Row + 1;
    }

    protected static Node? Field(Node node, string name) => node.GetChildForField(name);

    protected string TypeOf(Node? node) => node is null ? "" : Grammar.TypeOf(node);

    protected static string LastSegment(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot >= 0 ? name[(dot + 1)..] : name;
    }

    /// <summary>The children of <paramref name="node"/> with the given field name.</summary>
    protected static IEnumerable<Node> Fields(Node node, string name) => node.GetChildrenForField(name);

    protected IEnumerable<Node> NamedChildrenOfType(Node node, params string[] types)
    {
        var children = node.NamedChildren;
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            if (Array.IndexOf(types, Grammar.TypeOf(child)) >= 0) yield return child;
        }
    }

    /// <summary>Adds an import binding.</summary>
    protected void Bind(string localName, string module, string? member)
    {
        if (localName.Length == 0 || module.Length == 0) return;
        File.Bindings[localName] = new ImportBinding(localName, module, member);
    }

    /// <summary>The module id of a <c>library:</c> import key; null for packages (<c>package:</c>) and other targets.</summary>
    protected static string? LibraryModule(string? key) =>
        key is not null && key.StartsWith("library:", StringComparison.Ordinal) && key.Length > "library:".Length ? key["library:".Length..] : null;

    protected void AddCall(CodeDeclaration? caller, CallForm form, string? receiver, string name, Node at)
    {
        if (name.Length == 0 || name.Length > 200) return;
        File.Calls.Add(new CallSite(caller, form, receiver, name, Line(at)));
    }

    /// <summary>Lines covered by the outermost ERROR nodes and by missing nodes.</summary>
    private static void CollectErrorLines(Node root, HashSet<int> lines, bool spoilParent)
    {
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node.IsError || node.IsMissing)
            {
                var covered = spoilParent && node.Parent is { } parent && parent.Parent is not null ? parent : node;
                for (var line = Line(covered); line <= EndLine(covered); line++) lines.Add(line);
                continue;
            }
            if (!node.HasError) continue;
            var children = node.Children;
            for (var i = children.Count - 1; i >= 0; i--) stack.Push(children[i]);
        }
    }
}
