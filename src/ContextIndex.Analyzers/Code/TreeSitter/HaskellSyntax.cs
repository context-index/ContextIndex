// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using TreeSitter;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// Haskell: data types and newtypes, type synonyms and families, type classes with their methods, the methods of instances (by the
/// instance's type, the class as <c>implements</c>), top-level functions with their type signature and all their equations; imports
/// (qualified aliases, import lists, whole modules) and function applications.
/// </summary>
internal sealed class HaskellSyntax(LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId)
    : SyntaxExtractor(grammar, scanned, profile, path, moduleId)
{
    private int? pendingSignatureLine;
    private string? pendingSignatureName;
    private CodeDeclaration? lastFunction;

    protected override bool TryDeclare(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "data_type" or "newtype" when Field(node, "name") is { } name:
            {
                var keyword = type == "newtype" ? "newtype" : "data";
                Declare(EntityKinds.Class, name.Text, node, name, container, hasBody: true, keyword: keyword, declaration: keyword);
                Reset();
                return true;
            }
            case "type_synomym" or "type_family" or "data_family" when Field(node, "name") is { } name:
                Declare(LanguageProfiles.Typedef, name.Text, node, name, container, hasBody: true, declaration: "type alias");
                Reset();
                return true;
            case "class" when Field(node, "name") is { } name:
            {
                var declaration = Declare(EntityKinds.Interface, name.Text, node, name, container, hasBody: true, keyword: "class", declaration: "type class");
                Reset();
                Walk(Field(node, "declarations"), declaration, declaration, declarations: true);
                Reset();
                return true;
            }
            case "instance" when Field(node, "name") is { } name:
            {
                // instance Priced Order where …: the methods belong to Order (the first type of the instance head).
                var target = Field(node, "patterns") is { } patterns ? FirstTypeName(patterns) : null;
                if (target is null) return true;
                var impl = Declare("impl", target, node, name, container, hasBody: true, owner: target, trait: name.Text);
                impl.Bases.Add((name.Text, RelationKinds.Implements));
                Reset();
                Walk(Field(node, "declarations"), impl, impl, declarations: true);
                Reset();
                return true;
            }
            case "signature" when Field(node, "name") is { } name:
                if (IsTypeContainer(container) && container!.Kind == EntityKinds.Interface)
                {
                    // A class method without a default: a declaration without body.
                    Declare(EntityKinds.Method, name.Text, node, name, container, hasBody: false);
                    return true;
                }
                pendingSignatureLine = Line(node);
                pendingSignatureName = name.Text;
                lastFunction = null;
                return true;
            case "function" or "bind" when Field(node, "name") is { } name:
            {
                var functionName = name.Text;
                // Further equations of the same function extend it.
                if (lastFunction is { } previous && previous.Name == functionName && previous.Parent == container)
                {
                    previous.EndLine = Math.Max(previous.EndLine, EndLine(node));
                    Walk(node, container, previous, declarations: false);
                    return true;
                }
                var start = pendingSignatureName == functionName ? pendingSignatureLine : null;
                var kind = container is null || container.IsNamespace ? EntityKinds.Function : EntityKinds.Method;
                if (container is { Kind: EntityKinds.Interface } && container.Children.FirstOrDefault(c => c.Name == functionName) is { } declared)
                {
                    // A default implementation of a class method declared above.
                    declared.EndLine = Math.Max(declared.EndLine, EndLine(node));
                    declared.HasBody = true;
                    lastFunction = declared;
                    Walk(node, container, declared, declarations: false);
                    return true;
                }
                var function = Declare(kind, functionName, node, name, container, hasBody: true, startLine: start);
                pendingSignatureName = null;
                pendingSignatureLine = null;
                lastFunction = function;
                Walk(node, container, function, declarations: false);
                return true;
            }
            default:
                return false;
        }
    }

    private void Reset()
    {
        pendingSignatureLine = null;
        pendingSignatureName = null;
        lastFunction = null;
    }

    private string? FirstTypeName(Node node)
    {
        var stack = new Stack<Node>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (TypeOf(current) == "name") return current.Text;
            var children = current.NamedChildren;
            for (var i = children.Count - 1; i >= 0; i--) stack.Push(children[i]);
        }
        return null;
    }

    protected override void OnNode(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "apply" when Field(node, "function") is { } function:
                switch (TypeOf(function))
                {
                    case "variable":
                        AddCall(caller, CallForm.Name, null, function.Text, node);
                        break;
                    case "qualified":
                        // M.lookup, Shop.Store.count: the module (alias) and the function
                        var text = function.Text;
                        var dot = text.LastIndexOf('.');
                        if (dot > 0 && char.IsLower(text[dot + 1])) AddCall(caller, CallForm.Member, text[..dot], text[(dot + 1)..], node);
                        break;
                }
                break;
            case "import":
                OnImport(node);
                break;
        }
    }

    /// <summary>
    /// <c>import Shop.Store (Store, count)</c> binds the listed names, <c>import qualified Data.Map as M</c> the alias, and an import
    /// without list makes all names of the module visible.
    /// </summary>
    private void OnImport(Node node)
    {
        if (Field(node, "module") is not { } moduleNode) return;
        var module = moduleNode.Text.ToLowerInvariant();
        var alias = Field(node, "alias")?.Text;
        var qualified = node.Children.Any(c => !c.IsNamed && c.Type == "qualified");
        if (alias is not null) Bind(alias, module, null);
        if (qualified) return;
        if (Field(node, "names") is { } names)
        {
            if (node.Children.Any(c => !c.IsNamed && c.Type == "hiding")) File.WildcardModules.Add(module);
            else
                foreach (var importName in NamedChildrenOfType(names, "import_name"))
                    if (importName.NamedChildren.FirstOrDefault() is { } imported) Bind(imported.Text, module, imported.Text);
            return;
        }
        File.WildcardModules.Add(module);
    }
}
