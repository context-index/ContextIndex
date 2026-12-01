// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using TreeSitter;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// Scala 2 and 3: classes (also case classes), traits, objects and enums with their annotations and <c>extends … with …</c> lists, type
/// aliases, methods and top-level definitions (also in extensions); imports with selectors, renames and wildcards, calls (also of
/// parameterless methods, <c>order.total</c>), <c>new</c>, case class applications and the declared types of class parameters, fields,
/// parameters and values.
/// </summary>
internal sealed class ScalaSyntax(LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId)
    : SyntaxExtractor(grammar, scanned, profile, path, moduleId)
{
    protected override bool IsDeclarationBarrier(string type) => type is "lambda_expression" or "instance_expression" or "block";

    protected override bool TryDeclare(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "class_definition" or "trait_definition" or "object_definition" or "enum_definition":
                return DeclareType(node, type, container);
            case "type_definition" when Field(node, "name") is { } alias:
                Declare(LanguageProfiles.Typedef, alias.Text, node, alias, container, hasBody: true);
                return true;
            case "function_definition" or "function_declaration" when Field(node, "name") is { } name && name.Text != "this":
            {
                var body = Field(node, "body");
                var function = Declare(FunctionKind(name.Text, container, null), name.Text, node, name, container, hasBody: body is not null);
                foreach (var parameters in Fields(node, "parameters")) Parameters(parameters, function);
                WalkExpression(body, container, function);
                return true;
            }
            case "extension_definition": // extension (s: String) def shout = …: top-level functions (as the structural analyzer)
                Walk(Field(node, "body") ?? node, container, caller, declarations: true);
                return true;
            case "package_clause" when Field(node, "body") is { } packageBody: // package a { … }
                Walk(packageBody, container, caller, declarations: true);
                return true;
            default:
                return false;
        }
    }

    private bool DeclareType(Node node, string type, CodeDeclaration? container)
    {
        if (Field(node, "name") is not { } name) return false;
        var (kind, keyword, declaration) = type switch
        {
            "trait_definition" => (EntityKinds.Interface, "trait", (string?)"trait"),
            "object_definition" => (EntityKinds.Class, "object", "object"),
            "enum_definition" => (EntityKinds.Enum, "enum", null),
            _ => (EntityKinds.Class, "class", null),
        };
        var result = Declare(kind, name.Text, node, name, container, hasBody: true, keyword: keyword, declaration: declaration);
        if (Field(node, "extend") is { } extends)
        {
            var first = true;
            foreach (var baseType in Fields(extends, "type"))
            {
                if (TypeName(baseType) is { } baseName)
                    result.Bases.Add((baseName, first || kind == EntityKinds.Interface ? RelationKinds.Inherits : RelationKinds.Implements));
                first = false;
            }
        }
        foreach (var parameters in Fields(node, "class_parameters"))
            foreach (var parameter in NamedChildrenOfType(parameters, "class_parameter"))
                if (Field(parameter, "name") is { } parameterName) File.SetVariableType(result, parameterName.Text, TypeName(Field(parameter, "type")));
        Walk(Field(node, "body"), result, result, declarations: true);
        return true;
    }

    /// <summary>A named type without type arguments (<c>Option[Repo]</c> → <c>Option</c>, <c>a.b.Repo</c>); null for function and tuple types.</summary>
    private string? TypeName(Node? node) => TypeOf(node) switch
    {
        "type_identifier" or "stable_type_identifier" or "identifier" or "stable_identifier" => node!.Text,
        "generic_type" => TypeName(Field(node!, "type")),
        "annotated_type" or "projected_type" => TypeName(node!.NamedChildren.FirstOrDefault()),
        _ => null,
    };

    private void Parameters(Node parameters, CodeDeclaration callable)
    {
        foreach (var parameter in NamedChildrenOfType(parameters, "parameter", "class_parameter"))
            if (Field(parameter, "name") is { } name) File.SetVariableType(callable, name.Text, TypeName(Field(parameter, "type")));
    }

    protected override void OnNode(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "call_expression":
                OnCall(node, caller);
                break;
            case "field_expression" when !IsCalledFunction(node):
                // order.total: a parameterless method (only method entities resolve, so field reads add nothing)
                if (Field(node, "field") is { } field && TypeOf(field) == "identifier" && ReceiverPath(Field(node, "value")) is { } receiver)
                    AddCall(caller, CallForm.Member, receiver, field.Text, node);
                break;
            case "instance_expression":
                if (node.NamedChildren.FirstOrDefault(c => TypeName(c) is not null) is { } createdType) AddCall(caller, CallForm.New, null, TypeName(createdType)!, node);
                break;
            case "val_definition" or "var_definition":
                if (Field(node, "pattern") is { } pattern && TypeOf(pattern) == "identifier")
                    File.SetVariableType(caller, pattern.Text, TypeName(Field(node, "type")) ?? ValueType(Field(node, "value")));
                break;
            case "import_declaration":
                OnImport(node);
                break;
        }
    }

    /// <summary>The function of a call (<c>a.b(…)</c>): recorded as the call itself.</summary>
    private bool IsCalledFunction(Node node) =>
        node.Parent is { } parent && TypeOf(parent) is "call_expression" or "generic_function" && parent.StartIndex == node.StartIndex
        && Field(parent, "function") is { } function && function.EndIndex == node.EndIndex;

    private void OnCall(Node node, CodeDeclaration? caller)
    {
        var function = Field(node, "function");
        if (TypeOf(function) == "generic_function") function = Field(function!, "function");
        switch (TypeOf(function))
        {
            case "identifier":
                AddCall(caller, CallForm.Name, null, function!.Text, node);
                break;
            case "field_expression":
                if (Field(function!, "field") is { } field && ReceiverPath(Field(function!, "value")) is { } receiver)
                    AddCall(caller, CallForm.Member, receiver, field.Text, node);
                break;
        }
    }

    private string? ReceiverPath(Node? node)
    {
        switch (TypeOf(node))
        {
            case "identifier":
                return node!.Text;
            case "this":
                return "this";
            case "super":
                return "super";
            case "field_expression":
                var left = ReceiverPath(Field(node!, "value"));
                return left is null || Field(node!, "field") is not { } field || left.Count(c => c == '.') >= 3 ? null : left + "." + field.Text;
            default:
                return null;
        }
    }

    /// <summary><c>new Store()</c>, <c>Order(1, s)</c> (case class application): the type.</summary>
    private string? ValueType(Node? value) => TypeOf(value) switch
    {
        "instance_expression" => value!.NamedChildren.Select(TypeName).FirstOrDefault(t => t is not null),
        "call_expression" when Field(value!, "function") is { } function && TypeOf(function) == "identifier" && char.IsUpper(function.Text[0]) => function.Text,
        _ => null,
    };

    /// <summary><c>import a.b.C</c>, <c>import a.b.{C, D =&gt; E}</c>, <c>import a.b._</c> / <c>a.b.*</c>.</summary>
    private void OnImport(Node node)
    {
        var path = Fields(node, "path").Where(p => p.IsNamed).Select(p => p.Text).ToList();
        if (path.Count == 0) return;
        var selectors = NamedChildrenOfType(node, "namespace_selectors").FirstOrDefault();
        if (NamedChildrenOfType(node, "namespace_wildcard").Any())
        {
            File.HasWildcardTypeImports = true;
            File.WildcardModules.Add(string.Join('.', path));
            return;
        }
        if (selectors is null)
        {
            if (path.Count < 2) return;
            if (NamedChildrenOfType(node, "as_renamed_identifier").FirstOrDefault() is { } renamed && Field(renamed, "alias") is { } renamedAlias)
                Bind(renamedAlias.Text, string.Join('.', path.Take(path.Count - 1)), path[^1]);
            else Bind(path[^1], string.Join('.', path.Take(path.Count - 1)), path[^1]);
            return;
        }
        var module = string.Join('.', path);
        foreach (var selector in selectors.NamedChildren)
        {
            switch (TypeOf(selector))
            {
                case "identifier":
                    Bind(selector.Text, module, selector.Text);
                    break;
                case "arrow_renamed_identifier" or "as_renamed_identifier":
                    if (Field(selector, "name") is { } original && Field(selector, "alias") is { } alias && alias.Text != "_") Bind(alias.Text, module, original.Text);
                    break;
                case "namespace_wildcard":
                    File.HasWildcardTypeImports = true;
                    File.WildcardModules.Add(module);
                    break;
            }
        }
    }
}
