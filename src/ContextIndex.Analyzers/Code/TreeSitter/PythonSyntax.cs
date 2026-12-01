// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using TreeSitter;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>Python: classes, functions, methods and <c>__init__</c> with their decorators; imports, calls and annotated types.</summary>
internal sealed class PythonSyntax(LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId)
    : SyntaxExtractor(grammar, scanned, profile, path, moduleId)
{
    /// <summary>Base classes that are no relation (as the structural analyzer).</summary>
    private static readonly HashSet<string> IgnoredBases = new(StringComparer.Ordinal) { "object", "ABC", "Generic" };

    protected override bool IsDeclarationBarrier(string type) => type is "lambda";

    protected override bool TryDeclare(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "decorated_definition":
                if (Field(node, "definition") is not { } definition) return false;
                return DeclareDefinition(definition, TypeOf(definition), node, container);
            case "class_definition" or "function_definition":
                return DeclareDefinition(node, type, node, container);
            default:
                return false;
        }
    }

    private bool DeclareDefinition(Node node, string type, Node outer, CodeDeclaration? container)
    {
        if (Field(node, "name") is not { } nameNode) return false;
        var name = nameNode.Text;
        if (type == "class_definition")
        {
            var declaration = Declare(EntityKinds.Class, name, outer, nameNode, container, hasBody: true);
            if (Field(node, "superclasses") is { } bases)
            {
                foreach (var b in bases.NamedChildren)
                {
                    var baseType = TypeOf(b);
                    var baseName = baseType switch
                    {
                        "identifier" or "attribute" => b.Text,
                        "subscript" => Field(b, "value")?.Text, // Generic[T], Base[int]
                        _ => null, // keyword arguments (metaclass=...), *args
                    };
                    if (baseName is null || IgnoredBases.Contains(baseName)) continue;
                    declaration.Bases.Add((baseName, RelationKinds.Inherits));
                }
            }
            Walk(Field(node, "body"), declaration, declaration, declarations: true);
            return true;
        }
        if (type != "function_definition") return false;
        var function = Declare(FunctionKind(name, container, null), name, outer, nameNode, container, hasBody: true);
        if (Field(node, "parameters") is { } parameters)
        {
            foreach (var parameter in parameters.NamedChildren)
            {
                if (TypeOf(parameter) is not ("typed_parameter" or "typed_default_parameter")) continue;
                var parameterName = TypeOf(parameter) == "typed_default_parameter" ? Field(parameter, "name")?.Text : FirstIdentifier(parameter);
                File.SetVariableType(function, parameterName ?? "", Field(parameter, "type")?.Text);
            }
        }
        Walk(Field(node, "body"), container, function, declarations: false);
        return true;
    }

    private string? FirstIdentifier(Node node)
    {
        foreach (var child in node.NamedChildren)
            if (TypeOf(child) == "identifier") return child.Text;
        return null;
    }

    protected override void OnNode(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "call":
                OnCall(node, caller);
                break;
            case "import_statement":
                OnImport(node);
                break;
            case "import_from_statement":
                OnImportFrom(node);
                break;
            case "assignment":
                OnAssignment(node, container, caller);
                break;
        }
    }

    private void OnCall(Node node, CodeDeclaration? caller)
    {
        var function = Field(node, "function");
        switch (TypeOf(function))
        {
            case "identifier":
                AddCall(caller, CallForm.Name, null, function!.Text, node);
                break;
            case "attribute":
                if (ReceiverPath(Field(function!, "object")) is { } receiver && Field(function!, "attribute") is { } attribute)
                    AddCall(caller, CallForm.Member, receiver, attribute.Text, node);
                break;
        }
    }

    /// <summary>A receiver that is a plain dotted path (<c>self.repo</c>, <c>models</c>); null for calls, subscripts, literals.</summary>
    private string? ReceiverPath(Node? node)
    {
        if (node is null) return null;
        switch (TypeOf(node))
        {
            case "identifier":
                return node.Text;
            case "attribute":
                var left = ReceiverPath(Field(node, "object"));
                return left is null || Field(node, "attribute") is not { } attribute || left.Count(c => c == '.') >= 3 ? null : left + "." + attribute.Text;
            default:
                return null;
        }
    }

    private void OnImport(Node node)
    {
        foreach (var name in Fields(node, "name"))
        {
            var (dotted, alias) = TypeOf(name) == "aliased_import" ? (Field(name, "name")?.Text, Field(name, "alias")?.Text) : (name.Text, null);
            if (dotted is null || LibraryModule(CodeModules.PythonAbsolute(dotted)) is not { } module) continue;
            Bind(alias ?? dotted, module, null);
        }
    }

    private void OnImportFrom(Node node)
    {
        if (Field(node, "module_name") is not { } moduleNode) return;
        var moduleText = moduleNode.Text.Replace(" ", "", StringComparison.Ordinal);
        var bareRelative = moduleText.Length > 0 && moduleText.All(c => c == '.');
        var module = bareRelative ? null : LibraryModule(CodeModules.PythonFrom(moduleText, null, ModuleId, Path, Profile).FirstOrDefault());
        if (NamedChildrenOfType(node, "wildcard_import").Any())
        {
            if (module is not null) File.WildcardModules.Add(module);
            return;
        }
        foreach (var name in Fields(node, "name"))
        {
            var (imported, alias) = TypeOf(name) == "aliased_import" ? (Field(name, "name")?.Text, Field(name, "alias")?.Text) : (name.Text, null);
            if (imported is null) continue;
            if (module is not null) Bind(alias ?? imported, module, imported);
            // from . import utils: a sibling module (as the structural analyzer's import relations)
            else if (LibraryModule(CodeModules.PythonFrom(moduleText, imported, ModuleId, Path, Profile).FirstOrDefault()) is { } sibling)
                Bind(alias ?? imported, sibling, null);
        }
    }

    /// <summary><c>self.repo = repo</c> / <c>self.repo: Repo = ...</c> / <c>x = Order(...)</c>: the declared or constructed type of the target.</summary>
    private void OnAssignment(Node node, CodeDeclaration? container, CodeDeclaration? caller)
    {
        var left = Field(node, "left");
        if (left is null) return;
        var type = Field(node, "type")?.Text ?? ValueType(Field(node, "right"), caller);
        if (type is null) return;
        if (TypeOf(left) == "identifier" && caller is not null) File.SetVariableType(caller, left.Text, type);
        else if (TypeOf(left) == "attribute" && Field(left, "object") is { } target && TypeOf(target) == "identifier" && target.Text == "self"
                 && Field(left, "attribute") is { } attribute && IsTypeContainer(container))
            File.SetVariableType(container, attribute.Text, type);
    }

    private string? ValueType(Node? value, CodeDeclaration? caller)
    {
        switch (TypeOf(value))
        {
            case "identifier":
                return File.VariableType(caller, value!.Text);
            case "call" when Field(value!, "function") is { } function && TypeOf(function) is "identifier" or "attribute":
                var name = function.Text;
                return char.IsUpper(LastSegment(name)[0]) ? name : null; // Order(...), models.Order(...)
            default:
                return null;
        }
    }
}
