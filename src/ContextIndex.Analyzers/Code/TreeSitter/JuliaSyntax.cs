// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using TreeSitter;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// Julia: modules, structs (also mutable, with their supertype), abstract types, functions and macros (also in short form
/// <c>f(x) = …</c> and as methods of other modules' functions, <c>Base.show(…) = …</c>, keyed by their name); <c>using</c>,
/// <c>import</c> and <c>include</c> as import bindings, calls and the declared types of arguments and struct fields.
/// </summary>
internal sealed class JuliaSyntax(LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId)
    : SyntaxExtractor(grammar, scanned, profile, path, moduleId)
{
    protected override bool IsDeclarationBarrier(string type) => type is "arrow_function_expression" or "do_clause";

    protected override bool TryDeclare(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "module_definition" when IsTopLevel(container) && Field(node, "name") is { } name:
            {
                var module = Declare(EntityKinds.Namespace, name.Text, node, name, container, hasBody: true, keyword: "module");
                Walk(node, module, module, declarations: true);
                return true;
            }
            case "struct_definition" or "abstract_definition" when IsTopLevel(container):
                return DeclareType(node, type, container);
            case "function_definition" or "macro_definition" when IsTopLevel(container):
            {
                if (NamedChildrenOfType(node, "signature").FirstOrDefault() is not { } signature || CallOf(signature) is not { } call
                    || FunctionName(call) is not { } name) return false;
                var function = Declare(EntityKinds.Function, name.Text, node, name, container, hasBody: true,
                    declaration: type == "macro_definition" ? "macro" : null);
                Arguments(call, function);
                Walk(node, container, function, declarations: false);
                return true;
            }
            case "assignment" when IsTopLevel(container) && node.NamedChildren.FirstOrDefault() is { } left && TypeOf(left) is "call_expression" or "where_expression" or "typed_expression"
                                   && CallOf(left) is { } shortCall && FunctionName(shortCall) is { } shortName:
            {
                // helper(x) = x + 1, Base.show(io::IO, o::Order) = …
                var function = Declare(EntityKinds.Function, shortName.Text, node, shortName, container, hasBody: true);
                Arguments(shortCall, function);
                for (var i = 1; i < node.NamedChildren.Count; i++) WalkExpression(node.NamedChildren[i], container, function);
                return true;
            }
            default:
                return false;
        }
    }

    private bool DeclareType(Node node, string type, CodeDeclaration? container)
    {
        if (NamedChildrenOfType(node, "type_head").FirstOrDefault() is not { } head) return false;
        // Order <: Item, Box{T} <: Container{T}
        var nameNode = head.NamedChildren.FirstOrDefault();
        Node? supertype = null;
        if (TypeOf(nameNode) == "binary_expression" && nameNode!.NamedChildren.Count >= 3)
        {
            supertype = nameNode.NamedChildren[^1];
            nameNode = nameNode.NamedChildren[0];
        }
        if (TypeOf(nameNode) == "parametrized_type_expression") nameNode = nameNode!.NamedChildren.FirstOrDefault();
        if (TypeOf(nameNode) != "identifier") return false;
        var isAbstract = type == "abstract_definition";
        var mutable = !isAbstract && node.Children.Any(c => !c.IsNamed && c.Type == "mutable");
        var declaration = Declare(isAbstract ? EntityKinds.Interface : EntityKinds.Struct, nameNode!.Text, node, nameNode, container, hasBody: true,
            keyword: isAbstract ? "abstract type" : "struct", declaration: isAbstract ? "abstract type" : mutable ? "mutable struct" : null);
        if (TypeName(supertype) is { } baseName) declaration.Bases.Add((baseName, RelationKinds.Inherits));
        foreach (var block in NamedChildrenOfType(node, "block"))
        {
            foreach (var field in NamedChildrenOfType(block, "typed_expression"))
                if (field.NamedChildren.Count >= 2 && TypeOf(field.NamedChildren[0]) == "identifier")
                    File.SetVariableType(declaration, field.NamedChildren[0].Text, TypeName(field.NamedChildren[1]));
            Walk(block, declaration, declaration, declarations: false); // inner constructors' calls
        }
        return true;
    }

    /// <summary>The call of a signature (<c>total(o::Order)</c>, also with <c>where T</c> or a return type).</summary>
    private Node? CallOf(Node node)
    {
        for (var current = node; current is not null;)
        {
            switch (TypeOf(current))
            {
                case "call_expression":
                    return current;
                case "signature" or "where_expression" or "typed_expression":
                    current = current.NamedChildren.FirstOrDefault();
                    break;
                default:
                    return null;
            }
        }
        return null;
    }

    /// <summary>The function name of a call: <c>total</c>, the last identifier of <c>Base.show</c>.</summary>
    private Node? FunctionName(Node call)
    {
        var function = call.NamedChildren.FirstOrDefault();
        return TypeOf(function) switch
        {
            "identifier" => function,
            "field_expression" => function!.NamedChildren.LastOrDefault(c => TypeOf(c) == "identifier"),
            _ => null,
        };
    }

    private void Arguments(Node call, CodeDeclaration function)
    {
        if (NamedChildrenOfType(call, "argument_list").FirstOrDefault() is not { } arguments) return;
        foreach (var argument in NamedChildrenOfType(arguments, "typed_expression"))
            if (argument.NamedChildren.Count >= 2 && TypeOf(argument.NamedChildren[0]) == "identifier")
                File.SetVariableType(function, argument.NamedChildren[0].Text, TypeName(argument.NamedChildren[1]));
    }

    private string? TypeName(Node? node) => TypeOf(node) switch
    {
        "identifier" => node!.Text,
        "parametrized_type_expression" => TypeName(node!.NamedChildren.FirstOrDefault()),
        "field_expression" => node!.Text,
        _ => null,
    };

    protected override void OnNode(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "call_expression":
                OnCall(node, caller);
                break;
            case "using_statement" or "import_statement":
                OnImport(node, type == "using_statement");
                break;
        }
    }

    private void OnCall(Node node, CodeDeclaration? caller)
    {
        var function = node.NamedChildren.FirstOrDefault();
        switch (TypeOf(function))
        {
            case "identifier" when function!.Text == "include":
                // include("store.jl"): the file's functions are part of this module
                if (NamedChildrenOfType(node, "argument_list").FirstOrDefault()?.NamedChildren.FirstOrDefault() is { } argument
                    && TypeOf(argument) == "string_literal"
                    && LibraryModule(CodeModules.RelativeKey(argument.Text.Trim('"'), Path, Profile, stripVariables: false)) is { } included)
                    File.WildcardModules.Add(included);
                break;
            case "identifier":
                AddCall(caller, CallForm.Name, null, function!.Text, node);
                break;
            case "field_expression":
                if (function!.NamedChildren.Count >= 2 && ReceiverPath(function.NamedChildren[0]) is { } receiver && TypeOf(function.NamedChildren[^1]) == "identifier")
                    AddCall(caller, CallForm.Member, receiver, function.NamedChildren[^1].Text, node);
                break;
        }
    }

    private string? ReceiverPath(Node node) => TypeOf(node) switch
    {
        "identifier" => node.Text,
        "field_expression" when node.NamedChildren.Count >= 2 && ReceiverPath(node.NamedChildren[0]) is { } left && TypeOf(node.NamedChildren[^1]) == "identifier" =>
            left + "." + node.NamedChildren[^1].Text,
        _ => null,
    };

    /// <summary><c>using A</c> (all exported names), <c>import A: x, y</c> / <c>using A: x</c> (the listed names), <c>import A</c> (the module).</summary>
    private void OnImport(Node node, bool isUsing)
    {
        foreach (var child in node.NamedChildren)
        {
            switch (TypeOf(child))
            {
                case "selected_import":
                {
                    var parts = child.NamedChildren;
                    if (parts.Count == 0 || ModuleOf(parts[0]) is not { } module) break;
                    for (var i = 1; i < parts.Count; i++)
                        if (TypeOf(parts[i]) == "identifier") Bind(parts[i].Text, module, parts[i].Text);
                    break;
                }
                case "identifier" or "import_path" or "scoped_identifier":
                    if (ModuleOf(child) is not { } whole) break;
                    Bind(child.Text.TrimStart('.').Split('.')[^1], whole, null);
                    if (isUsing) File.WildcardModules.Add(whole);
                    break;
            }
        }
    }

    /// <summary>A module path (<c>Shop.Store</c>, <c>.Util</c> relative to this module) as a lowercase module id.</summary>
    private string? ModuleOf(Node node)
    {
        var text = node.Text.Replace(" ", "", StringComparison.Ordinal);
        if (text.Length == 0) return null;
        var relative = text.StartsWith('.');
        text = text.TrimStart('.');
        return (relative ? ModuleId + "." + text : text).ToLowerInvariant();
    }
}
