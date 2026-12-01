// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using TreeSitter;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// Go: functions, methods (by receiver type), structs, interfaces and type definitions (also in <c>type ( … )</c> groups); imports with
/// their package names, calls, composite literals and the declared types of receivers, parameters, struct fields and variables.
/// </summary>
internal sealed class GoSyntax(LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId)
    : SyntaxExtractor(grammar, scanned, profile, path, moduleId)
{
    private static readonly HashSet<string> Builtins = new(StringComparer.Ordinal)
    {
        "append", "cap", "clear", "close", "complex", "copy", "delete", "imag", "len", "make", "max", "min", "new", "panic", "print", "println",
        "real", "recover",
    };

    protected override bool IsDeclarationBarrier(string type) => type is "func_literal";

    protected override bool TryDeclare(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        if (container is not null) return false; // Go declarations are top-level only
        switch (type)
        {
            case "function_declaration" when Field(node, "name") is { } name:
            {
                var body = Field(node, "body");
                var function = Declare(FunctionKind(name.Text, null, null), name.Text, node, name, null, hasBody: body is not null);
                Parameters(Field(node, "parameters"), function);
                Walk(body, null, function, declarations: false);
                return true;
            }
            case "method_declaration" when Field(node, "name") is { } name:
            {
                var (receiverName, receiverType) = Receiver(Field(node, "receiver"));
                var body = Field(node, "body");
                var method = Declare(FunctionKind(name.Text, null, receiverType), name.Text, node, name, null, hasBody: body is not null,
                    owner: receiverType, receiver: receiverType);
                if (receiverName is not null && receiverType is not null) File.SetVariableType(method, receiverName, receiverType);
                Parameters(Field(node, "parameters"), method);
                Walk(body, null, method, declarations: false);
                return true;
            }
            case "type_declaration":
            {
                var specs = NamedChildrenOfType(node, "type_spec", "type_alias").ToList();
                foreach (var spec in specs) DeclareType(spec, specs.Count == 1 ? node : spec);
                return true;
            }
            default:
                return false;
        }
    }

    private void DeclareType(Node spec, Node outer)
    {
        if (Field(spec, "name") is not { } name) return;
        var definition = Field(spec, "type");
        var kind = TypeOf(definition) switch
        {
            "struct_type" => EntityKinds.Struct,
            "interface_type" => EntityKinds.Interface,
            _ => LanguageProfiles.Typedef,
        };
        var declaration = Declare(kind, name.Text, outer, name, null, hasBody: true, keyword: kind == EntityKinds.Struct ? "struct" : kind == EntityKinds.Interface ? "interface" : null,
            declaration: kind == LanguageProfiles.Typedef ? "type alias" : null);
        if (kind == EntityKinds.Struct && definition is not null)
        {
            foreach (var list in NamedChildrenOfType(definition, "field_declaration_list"))
            {
                foreach (var field in NamedChildrenOfType(list, "field_declaration"))
                {
                    var fieldType = TypeName(Field(field, "type"));
                    var names = Fields(field, "name").ToList();
                    if (names.Count == 0 && fieldType is not null) File.SetVariableType(declaration, LastSegment(fieldType), fieldType); // embedded
                    foreach (var fieldName in names) File.SetVariableType(declaration, fieldName.Text, fieldType);
                }
            }
        }
        Walk(definition, null, declaration, declarations: false);
    }

    private (string? Name, string? Type) Receiver(Node? receiver)
    {
        var parameter = receiver is null ? null : NamedChildrenOfType(receiver, "parameter_declaration").FirstOrDefault();
        if (parameter is null) return (null, null);
        var type = TypeName(Field(parameter, "type"));
        if (type is not null && type.Contains('.', StringComparison.Ordinal)) type = null; // receivers are local types
        return (Field(parameter, "name")?.Text, type);
    }

    private void Parameters(Node? parameters, CodeDeclaration callable)
    {
        if (parameters is null) return;
        foreach (var parameter in NamedChildrenOfType(parameters, "parameter_declaration", "variadic_parameter_declaration"))
        {
            var type = TypeName(Field(parameter, "type"));
            foreach (var name in Fields(parameter, "name")) File.SetVariableType(callable, name.Text, type);
        }
    }

    /// <summary>Named type without pointer and type arguments: <c>*Context</c> → <c>Context</c>, <c>gin.Engine</c>, <c>List[T]</c> → <c>List</c>.</summary>
    private string? TypeName(Node? node) => TypeOf(node) switch
    {
        "type_identifier" => node!.Text,
        "qualified_type" => node!.Text,
        "pointer_type" => TypeName(node!.NamedChildren.FirstOrDefault()),
        "generic_type" => TypeName(Field(node!, "type")),
        _ => null,
    };

    protected override void OnNode(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "call_expression":
                OnCall(node, caller);
                break;
            case "composite_literal":
                if (TypeName(Field(node, "type")) is { } literalType) AddCall(caller, CallForm.New, null, literalType, node);
                break;
            case "short_var_declaration":
                OnShortVariables(node, caller);
                break;
            case "var_spec":
            {
                var declared = TypeName(Field(node, "type"));
                foreach (var name in Fields(node, "name")) File.SetVariableType(caller, name.Text, declared);
                break;
            }
            case "import_spec":
                OnImport(node);
                break;
        }
    }

    private void OnCall(Node node, CodeDeclaration? caller)
    {
        var function = Field(node, "function");
        switch (TypeOf(function))
        {
            case "identifier" when !Builtins.Contains(function!.Text):
                AddCall(caller, CallForm.Name, null, function.Text, node);
                break;
            case "selector_expression":
                if (ReceiverPath(Field(function!, "operand")) is { } receiver && Field(function!, "field") is { } field)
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
            case "selector_expression":
                var left = ReceiverPath(Field(node!, "operand"));
                return left is null || Field(node!, "field") is not { } field || left.Count(c => c == '.') >= 3 ? null : left + "." + field.Text;
            default:
                return null;
        }
    }

    /// <summary><c>c := &amp;Context{…}</c>, <c>x := Order{…}</c>: the type of the composite literal.</summary>
    private void OnShortVariables(Node node, CodeDeclaration? caller)
    {
        if (Field(node, "left") is not { } left || Field(node, "right") is not { } right) return;
        var names = left.NamedChildren;
        var values = right.NamedChildren;
        for (var i = 0; i < names.Count && i < values.Count; i++)
        {
            var value = values[i];
            if (TypeOf(value) == "unary_expression") value = Field(value, "operand") ?? value;
            if (TypeOf(value) == "composite_literal" && TypeOf(names[i]) == "identifier")
                File.SetVariableType(caller, names[i].Text, TypeName(Field(value, "type")));
        }
    }

    private void OnImport(Node node)
    {
        if (Field(node, "path") is not { } pathNode) return;
        var importPath = pathNode.Text.Trim('"', '`');
        if (LibraryModule(CodeModules.GoKey(importPath)) is not { } module) return;
        var alias = Field(node, "name")?.Text;
        if (alias is "_" or ".") return;
        Bind(alias ?? PackageName(importPath), module, null);
    }

    /// <summary>The default package name of an import path: its last segment without a major version (<c>…/chi/v5</c> → <c>chi</c>).</summary>
    private static string PackageName(string importPath)
    {
        var segments = importPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var last = segments.Length == 0 ? importPath : segments[^1];
        if (segments.Length > 1 && last.Length > 1 && last[0] == 'v' && last[1..].All(char.IsAsciiDigit)) last = segments[^2];
        var dot = last.IndexOf('.');
        if (dot > 0) last = last[..dot]; // gopkg.in/yaml.v3
        return last.Replace("-", "", StringComparison.Ordinal);
    }
}
