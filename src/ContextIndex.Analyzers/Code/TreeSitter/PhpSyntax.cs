// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using TreeSitter;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// PHP: classes, interfaces, traits and enums with their attributes and base types, methods, constructors and functions (also inside
/// conditional blocks); <c>use</c> statements as import bindings, function, method (<c>$this-&gt;f()</c>, <c>$x-&gt;f()</c>), static
/// (<c>Type::f()</c>, <c>self::</c>, <c>static::</c>, <c>parent::</c>) calls, instantiations and the declared types of parameters,
/// promoted constructor parameters, typed properties and assigned instances.
/// </summary>
internal sealed class PhpSyntax(LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId)
    : SyntaxExtractor(grammar, scanned, profile, path, moduleId)
{
    protected override bool IsDeclarationBarrier(string type) => type is "anonymous_function" or "arrow_function" or "anonymous_class";

    protected override bool TryDeclare(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "class_declaration" or "interface_declaration" or "trait_declaration" or "enum_declaration":
                return DeclareType(node, type, container);
            case "method_declaration" when IsTypeContainer(container) && Field(node, "name") is { } name:
            {
                var body = Field(node, "body");
                var method = Declare(FunctionKind(name.Text, container, null), name.Text, node, name, container, hasBody: body is not null);
                Parameters(Field(node, "parameters"), method, container);
                Walk(body, container, method, declarations: false);
                return true;
            }
            case "function_definition" when !IsTypeContainer(container) && Field(node, "name") is { } name:
            {
                var function = Declare(EntityKinds.Function, name.Text, node, name, container, hasBody: true);
                Parameters(Field(node, "parameters"), function, null);
                Walk(Field(node, "body"), container, function, declarations: false);
                return true;
            }
            case "property_declaration" when IsTypeContainer(container):
            {
                var propertyType = TypeName(Field(node, "type"));
                foreach (var element in NamedChildrenOfType(node, "property_element"))
                {
                    if (Field(element, "name") is { } variable) File.SetVariableType(container, Variable(variable), propertyType);
                    Walk(element, container, container, declarations: false);
                }
                return true;
            }
            default:
                return false;
        }
    }

    private bool DeclareType(Node node, string type, CodeDeclaration? container)
    {
        if (Field(node, "name") is not { } name) return false;
        var (kind, keyword, declaration) = type switch
        {
            "interface_declaration" => (EntityKinds.Interface, "interface", (string?)null),
            "trait_declaration" => (EntityKinds.Mixin, "trait", "trait"), // PHP traits are mixed into classes
            "enum_declaration" => (EntityKinds.Enum, "enum", null),
            _ => (EntityKinds.Class, "class", null),
        };
        var result = Declare(kind, name.Text, node, name, container, hasBody: true, keyword: keyword, declaration: declaration);
        foreach (var clause in NamedChildrenOfType(node, "base_clause"))
            foreach (var baseType in clause.NamedChildren) AddBase(result, baseType, RelationKinds.Inherits);
        foreach (var clause in NamedChildrenOfType(node, "class_interface_clause"))
            foreach (var baseType in clause.NamedChildren) AddBase(result, baseType, kind == EntityKinds.Interface ? RelationKinds.Inherits : RelationKinds.Implements);
        Walk(Field(node, "body"), result, result, declarations: true);
        return true;
    }

    private void AddBase(CodeDeclaration declaration, Node baseType, string relation)
    {
        if (TypeOf(baseType) is "name" or "qualified_name") declaration.Bases.Add((baseType.Text.TrimStart('\\'), relation));
    }

    /// <summary>A named type without nullability (<c>?Repo</c> → <c>Repo</c>, <c>\App\Repo</c> → <c>App.Repo</c>); null for unions and primitives.</summary>
    private string? TypeName(Node? node)
    {
        switch (TypeOf(node))
        {
            case "named_type":
                return node!.NamedChildren.FirstOrDefault() is { } inner ? TypeName(inner) : null;
            case "optional_type":
                return TypeName(node!.NamedChildren.FirstOrDefault());
            case "name" or "qualified_name":
                var text = node!.Text.TrimStart('\\');
                return text is "self" or "static" or "parent" ? null : Dotted(text);
            default:
                return null;
        }
    }

    private void Parameters(Node? parameters, CodeDeclaration callable, CodeDeclaration? type)
    {
        if (parameters is null) return;
        foreach (var parameter in parameters.NamedChildren)
        {
            var parameterType = TypeOf(parameter);
            if (parameterType is not ("simple_parameter" or "property_promotion_parameter" or "variadic_parameter")) continue;
            if (Field(parameter, "name") is not { } variable) continue;
            var declared = TypeName(Field(parameter, "type"));
            File.SetVariableType(callable, Variable(variable), declared);
            if (parameterType == "property_promotion_parameter") File.SetVariableType(type, Variable(variable), declared); // public function __construct(private Repo $repo)
        }
    }

    private static string Variable(Node variable) => variable.Text.TrimStart('$');

    protected override void OnNode(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "function_call_expression":
            {
                var function = Field(node, "function");
                if (TypeOf(function) == "name") AddCall(caller, CallForm.Name, null, function!.Text, node);
                else if (TypeOf(function) == "qualified_name" && function!.Text.StartsWith('\\') && function.Text.LastIndexOf('\\') == 0)
                    AddCall(caller, CallForm.Name, null, function.Text[1..], node); // \strlen(): the global function
                break;
            }
            case "member_call_expression" or "nullsafe_member_call_expression":
                if (Field(node, "name") is { } method && TypeOf(method) == "name" && ReceiverPath(Field(node, "object")) is { } receiver)
                    AddCall(caller, CallForm.Member, receiver, method.Text, node);
                break;
            case "scoped_call_expression":
                if (Field(node, "name") is { } staticMethod && TypeOf(staticMethod) == "name" && Scope(Field(node, "scope")) is { } scope)
                    AddCall(caller, CallForm.Member, scope, staticMethod.Text, node);
                break;
            case "object_creation_expression":
                if (NamedChildrenOfType(node, "name", "qualified_name").FirstOrDefault() is { } created && TypeName(created) is { } createdType)
                    AddCall(caller, CallForm.New, null, createdType, node);
                break;
            case "assignment_expression":
                OnAssignment(node, container, caller);
                break;
            case "namespace_use_declaration":
                OnUse(node);
                break;
        }
    }

    /// <summary><c>$this</c> → <c>this</c>, <c>$this-&gt;repo</c> → <c>this.repo</c>, <c>$order</c> → <c>order</c>; null for other expressions.</summary>
    private string? ReceiverPath(Node? node)
    {
        switch (TypeOf(node))
        {
            case "variable_name":
                return Variable(node!);
            case "member_access_expression" or "nullsafe_member_access_expression":
                var left = ReceiverPath(Field(node!, "object"));
                return left is null || Field(node!, "name") is not { } name || TypeOf(name) != "name" || left.Count(c => c == '.') >= 3 ? null : left + "." + name.Text;
            default:
                return null;
        }
    }

    /// <summary><c>Order::</c> → <c>Order</c>, <c>self::</c>/<c>static::</c> → <c>this</c>, <c>parent::</c> → <c>super</c>.</summary>
    private string? Scope(Node? scope) => TypeOf(scope) switch
    {
        "relative_scope" => scope!.Text switch { "parent" => "super", _ => "this" },
        "name" or "qualified_name" => Dotted(scope!.Text.TrimStart('\\')),
        _ => null,
    };

    private void OnAssignment(Node node, CodeDeclaration? container, CodeDeclaration? caller)
    {
        var left = Field(node, "left");
        var right = Field(node, "right");
        string? valueType = TypeOf(right) switch
        {
            "object_creation_expression" => NamedChildrenOfType(right!, "name", "qualified_name").FirstOrDefault() is { } created ? TypeName(created) : null,
            "variable_name" => File.VariableType(caller, Variable(right!)),
            _ => null,
        };
        if (valueType is null) return;
        switch (TypeOf(left))
        {
            case "variable_name" when caller is not null:
                File.SetVariableType(caller, Variable(left!), valueType);
                break;
            case "member_access_expression" when IsTypeContainer(container) && Field(left!, "object") is { } target && target.Text == "$this"
                                                 && Field(left!, "name") is { } field && TypeOf(field) == "name"
                                                 && File.VariableType(container, field.Text) is null:
                File.SetVariableType(container, field.Text, valueType); // $this->billing = $billing (a typed parameter) / new Billing()
                break;
        }
    }

    /// <summary><c>use App\Models\Order;</c>, <c>use App\Services\{Billing, Mailer as M};</c>, <c>use function App\helpers\fmt;</c>.</summary>
    private void OnUse(Node node)
    {
        var prefix = NamedChildrenOfType(node, "namespace_name").FirstOrDefault()?.Text.Trim('\\');
        var clauses = NamedChildrenOfType(node, "namespace_use_clause").ToList();
        if (Field(node, "body") is { } group) clauses.AddRange(NamedChildrenOfType(group, "namespace_use_clause"));
        foreach (var clause in clauses)
        {
            var target = NamedChildrenOfType(clause, "qualified_name", "name").FirstOrDefault(n => Field(clause, "alias") is not { } a || !a.Equals(n));
            if (target is null) continue;
            var full = (prefix is null ? "" : prefix + "\\") + target.Text.TrimStart('\\');
            var separator = full.LastIndexOf('\\');
            if (separator <= 0) continue; // global classes need no import
            var member = full[(separator + 1)..];
            Bind(Field(clause, "alias")?.Text ?? member, Dotted(full[..separator]).ToLowerInvariant(), member);
        }
    }

    private static string Dotted(string name) => name.Replace('\\', '.');
}
