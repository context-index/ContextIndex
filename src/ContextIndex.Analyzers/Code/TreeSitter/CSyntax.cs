// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using TreeSitter;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// C and C++: namespaces, classes, structs, unions and enums (also <c>typedef struct { … } Name</c>, <c>enum class</c>, templates over
/// several lines), type aliases, functions and prototypes, methods, constructors and destructors (also out-of-line, <c>Type::f</c>),
/// inside <c>extern "C"</c> blocks and preprocessor conditionals; calls (functions, <c>obj.f()</c>, <c>ptr-&gt;f()</c>, <c>Type::f()</c>,
/// <c>ns::f()</c>), <c>new</c> and the declared types of parameters, fields and locals.
/// </summary>
internal sealed class CSyntax(LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId)
    : SyntaxExtractor(grammar, scanned, profile, path, moduleId)
{
    protected override bool IsDeclarationBarrier(string type) => type is "lambda_expression" or "compound_statement";

    protected override bool ErrorsSpoilParent => true;

    protected override bool TryDeclare(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller) =>
        TryDeclare(node, type, node, container);

    private bool TryDeclare(Node node, string type, Node outer, CodeDeclaration? container)
    {
        switch (type)
        {
            case "template_declaration":
                // template <typename T> class X / function: the declaration starts at the template line.
                foreach (var child in node.NamedChildren)
                {
                    var childType = TypeOf(child);
                    if (childType is "template_parameter_list" or "requires_clause") continue;
                    if (TryDeclare(child, childType, outer, container)) return true;
                }
                return false;
            case "namespace_definition" when IsTopLevel(container):
            {
                var body = Field(node, "body");
                if (Field(node, "name") is not { } name)
                {
                    Walk(body, container, container, declarations: true); // anonymous namespace
                    return true;
                }
                var ns = Declare(EntityKinds.Namespace, name.Text.Replace(" ", "", StringComparison.Ordinal), outer, name, container, hasBody: true);
                Walk(body, ns, ns, declarations: true);
                return true;
            }
            case "linkage_specification": // extern "C" { … }
                Walk(Field(node, "body") ?? node, container, container, declarations: true);
                return true;
            case "class_specifier" or "struct_specifier" or "union_specifier" or "enum_specifier"
                when Field(node, "body") is not null && Field(node, "name") is { } name:
                // Specializations (template <> struct formatter<T>) share the key of the template, as overloads share one key.
                DeclareType(node, type, outer, name, WithoutTemplateArguments(name.Text), container);
                return true;
            case "type_definition":
                return DeclareTypedef(node, outer, container);
            case "alias_declaration" when Field(node, "name") is { } alias:
                Declare(LanguageProfiles.Typedef, alias.Text, outer, alias, container, hasBody: true, declaration: "type alias");
                return true;
            case "function_definition":
                return DeclareFunction(node, outer, container, Field(node, "body"));
            case "declaration" or "field_declaration":
                return DeclareMembers(node, outer, container);
            default:
                return false;
        }
    }

    private CodeDeclaration DeclareType(Node node, string type, Node outer, Node nameNode, string name, CodeDeclaration? container)
    {
        var enumClass = type == "enum_specifier" && node.Children.Any(c => !c.IsNamed && c.Type is "class" or "struct");
        var (kind, keyword) = type switch
        {
            "class_specifier" => (EntityKinds.Class, "class"),
            "union_specifier" => (EntityKinds.Struct, "union"),
            "enum_specifier" => (EntityKinds.Enum, enumClass ? "enum class" : "enum"),
            _ => (EntityKinds.Struct, "struct"),
        };
        var declaration = Declare(kind, name.Replace(" ", "", StringComparison.Ordinal), outer, nameNode, container, hasBody: true, keyword: keyword,
            declaration: keyword is "union" or "enum class" ? keyword : null);
        foreach (var clause in NamedChildrenOfType(node, "base_class_clause"))
            foreach (var baseType in clause.NamedChildren)
                if (TypeOf(baseType) != "access_specifier" && TypeName(baseType) is { } baseName) declaration.Bases.Add((baseName.Replace(".", "::", StringComparison.Ordinal), RelationKinds.Inherits));
        if (type == "enum_specifier") Walk(Field(node, "body"), declaration, declaration, declarations: false);
        else Walk(Field(node, "body"), declaration, declaration, declarations: true);
        return declaration;
    }

    /// <summary><c>typedef struct { … } Point;</c> is the struct Point; other typedefs are type aliases.</summary>
    private bool DeclareTypedef(Node node, Node outer, CodeDeclaration? container)
    {
        var declarator = Field(node, "declarator");
        var nameNode = declarator is null ? null : FirstOfType(declarator, "type_identifier");
        if (nameNode is null) return false;
        var specifier = Field(node, "type");
        var specifierType = TypeOf(specifier);
        if (specifierType is "struct_specifier" or "union_specifier" or "enum_specifier" or "class_specifier" && Field(specifier!, "body") is not null)
        {
            DeclareType(specifier!, specifierType, outer, nameNode, nameNode.Text, container);
            return true;
        }
        Declare(LanguageProfiles.Typedef, nameNode.Text, outer, nameNode, container, hasBody: true, declaration: "type alias");
        return true;
    }

    /// <summary>Prototypes and in-class member declarations (<c>int f(int);</c>, <c>Order();</c>), field and variable types.</summary>
    private bool DeclareMembers(Node node, Node outer, CodeDeclaration? container)
    {
        var declared = false;
        var fieldType = TypeName(Field(node, "type"));
        foreach (var declarator in Fields(node, "declarator"))
        {
            if (FunctionDeclarator(declarator) is not null)
            {
                declared |= DeclareFunction(node, outer, container, null, declarator);
                continue;
            }
            if (IsTypeContainer(container) && DeclaredName(declarator) is { } field) File.SetVariableType(container, field, fieldType);
        }
        // struct S { … } s; / class C { … } x; : the type itself
        if (Field(node, "type") is { } type && TypeOf(type) is "class_specifier" or "struct_specifier" or "union_specifier" or "enum_specifier"
            && Field(type, "body") is not null && Field(type, "name") is { } typeName)
        {
            DeclareType(type, TypeOf(type), declared ? type : outer, typeName, WithoutTemplateArguments(typeName.Text), container);
            declared = true;
        }
        return declared || IsTypeContainer(container);
    }

    private bool DeclareFunction(Node node, Node outer, CodeDeclaration? container, Node? body, Node? declarator = null)
    {
        if (FunctionDeclarator(declarator ?? Field(node, "declarator")) is not { } function) return false;
        // operator bool() const: the conversion operator is the name and the declarator in one.
        var nameNode = TypeOf(function) == "operator_cast" ? function : Field(function, "declarator");
        if (nameNode is null) return false;
        var (owner, name) = QualifiedName(nameNode);
        if (name is null || node.Children.Any(c => TypeOf(c) == "friend")) return false;
        if (owner is null && name.Length > 0 && !IsTypeContainer(container) && IsCallLike(node)) return false;
        var kind = owner is null ? FunctionKind(name, container, null) : FunctionKind(name, null, owner.Replace("::", ".", StringComparison.Ordinal));
        var declaration = Declare(kind, name, outer, nameNode, container, hasBody: body is not null, owner: owner, receiver: owner);
        if (Field(function, "parameters") is { } parameters)
        {
            foreach (var parameter in NamedChildrenOfType(parameters, "parameter_declaration", "optional_parameter_declaration"))
                if (Field(parameter, "declarator") is { } parameterDeclarator && DeclaredName(parameterDeclarator) is { } parameterName)
                    File.SetVariableType(declaration, parameterName, TypeName(Field(parameter, "type")));
        }
        if (body is not null)
        {
            foreach (var initializer in NamedChildrenOfType(node, "field_initializer_list")) Walk(initializer, container, declaration, declarations: false);
            Walk(body, container, declaration, declarations: false);
        }
        return true;
    }

    /// <summary>A top-level "declaration" without a return type that is really a macro call (<c>DEFINE_FOO(bar);</c>).</summary>
    private bool IsCallLike(Node node) => TypeOf(node) == "declaration" && Field(node, "type") is null;

    private Node? FunctionDeclarator(Node? declarator)
    {
        for (var current = declarator; current is not null;)
        {
            switch (TypeOf(current))
            {
                case "function_declarator" or "operator_cast":
                    return current;
                case "pointer_declarator" or "reference_declarator" or "attributed_declarator" or "init_declarator":
                    current = Field(current, "declarator") ?? current.NamedChildren.LastOrDefault(c => TypeOf(c).EndsWith("declarator", StringComparison.Ordinal));
                    if (current is not null && TypeOf(current) == "init_declarator") return null; // variable with initializer
                    break;
                default:
                    return null;
            }
        }
        return null;
    }

    /// <summary>
    /// The declared name of a function declarator's name node: (<c>model::Order</c>, <c>total</c>) for <c>model::Order::total</c>,
    /// (<c>null</c>, <c>~Order</c>) for a destructor in its class.
    /// </summary>
    private (string? Owner, string? Name) QualifiedName(Node node)
    {
        switch (TypeOf(node))
        {
            case "identifier" or "field_identifier" or "destructor_name" or "operator_name" or "type_identifier":
                return (null, TypeOf(node) == "operator_name" ? node.Text : node.Text.Replace(" ", "", StringComparison.Ordinal));
            case "operator_cast": // operator bool() const
                return (null, Field(node, "type") is { } castType ? "operator " + castType.Text : null);
            case "template_function" or "template_method":
                return Field(node, "name") is { } templateName ? QualifiedName(templateName) : (null, null);
            case "qualified_identifier":
            {
                var scope = Field(node, "scope");
                var (innerOwner, name) = Field(node, "name") is { } inner ? QualifiedName(inner) : (null, null);
                if (name is null) return (null, null);
                var scopeText = scope is null ? null : ScopeText(scope);
                var owner = scopeText is null ? innerOwner : innerOwner is null ? scopeText : scopeText + "::" + innerOwner;
                return (owner, name);
            }
            default:
                return (null, null);
        }
    }

    private string? ScopeText(Node scope) => TypeOf(scope) switch
    {
        "namespace_identifier" or "type_identifier" => scope.Text,
        "template_type" => Field(scope, "name")?.Text,
        "qualified_identifier" => Field(scope, "scope") is { } outer && Field(scope, "name") is { } name ? ScopeText(outer) + "::" + ScopeText(name) : null,
        _ => null,
    };

    /// <summary><c>formatter&lt;std::tm, Char&gt;</c> → <c>formatter</c>, <c>a::b&lt;T&gt;::c</c> → <c>a::b::c</c>.</summary>
    private static string WithoutTemplateArguments(string name)
    {
        var result = new System.Text.StringBuilder(name.Length);
        var depth = 0;
        foreach (var c in name)
        {
            if (c == '<') depth++;
            else if (c == '>' && depth > 0) depth--;
            else if (depth == 0 && !char.IsWhiteSpace(c)) result.Append(c);
        }
        return result.ToString();
    }

    /// <summary>The variable/field name of a declarator (<c>*next</c>, <c>items[4]</c>, <c>x = 1</c>).</summary>
    private string? DeclaredName(Node declarator)
    {
        for (var current = declarator; current is not null;)
        {
            switch (TypeOf(current))
            {
                case "identifier" or "field_identifier":
                    return current.Text;
                case "pointer_declarator" or "reference_declarator" or "array_declarator" or "init_declarator" or "attributed_declarator":
                    current = Field(current, "declarator") ?? current.NamedChildren.FirstOrDefault();
                    break;
                default:
                    return null;
            }
        }
        return null;
    }

    private Node? FirstOfType(Node node, string type)
    {
        var stack = new Stack<Node>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (TypeOf(current) == type) return current;
            var children = current.NamedChildren;
            for (var i = children.Count - 1; i >= 0; i--) stack.Push(children[i]);
        }
        return null;
    }

    /// <summary>A named type as a dotted path without template arguments (<c>std::vector&lt;int&gt;</c> → <c>std.vector</c>); null for primitives.</summary>
    private string? TypeName(Node? node)
    {
        switch (TypeOf(node))
        {
            case "type_identifier":
                return node!.Text;
            case "template_type":
                return TypeName(Field(node!, "name"));
            case "qualified_identifier":
                var scope = Field(node!, "scope") is { } s ? ScopeText(s) : null;
                var name = TypeName(Field(node!, "name"));
                return name is null ? null : scope is null ? name : scope.Replace("::", ".", StringComparison.Ordinal) + "." + name;
            case "struct_specifier" or "class_specifier" or "union_specifier" or "enum_specifier":
                return Field(node!, "name") is { } specifierName ? TypeName(specifierName) : null;
            default:
                return null;
        }
    }

    protected override void OnNode(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "call_expression":
                OnCall(node, caller);
                break;
            case "new_expression":
                if (TypeName(Field(node, "type")) is { } created) AddCall(caller, CallForm.New, null, created, node);
                break;
            case "declaration" when caller is not null:
            {
                var declared = TypeName(Field(node, "type"));
                foreach (var declarator in Fields(node, "declarator"))
                {
                    if (DeclaredName(declarator) is not { } variable) continue;
                    var variableType = declared;
                    if (variableType is null && TypeOf(declarator) == "init_declarator" && Field(declarator, "value") is { } value && TypeOf(value) == "new_expression")
                        variableType = TypeName(Field(value, "type")); // auto o = new Order();
                    File.SetVariableType(caller, variable, variableType);
                }
                break;
            }
        }
    }

    private void OnCall(Node node, CodeDeclaration? caller)
    {
        var function = Field(node, "function");
        if (TypeOf(function) == "template_function") function = Field(function!, "name");
        switch (TypeOf(function))
        {
            case "identifier":
                AddCall(caller, CallForm.Name, null, function!.Text, node);
                break;
            case "field_expression":
                if (Field(function!, "field") is { } field && TypeOf(field) == "field_identifier" && ReceiverPath(Field(function!, "argument")) is { } receiver)
                    AddCall(caller, CallForm.Member, receiver, field.Text, node);
                break;
            case "qualified_identifier":
            {
                // Order::make(), shop::model::helper(), Base::save()
                var scopes = new List<string>();
                var current = function;
                while (TypeOf(current) == "qualified_identifier" && Field(current!, "scope") is { } scope && ScopeText(scope) is { } scopeText)
                {
                    scopes.Add(scopeText);
                    current = Field(current!, "name");
                }
                if (TypeOf(current) == "template_function") current = Field(current!, "name");
                if (scopes.Count > 0 && TypeOf(current) == "identifier")
                    AddCall(caller, CallForm.Member, string.Join('.', scopes).Replace("::", ".", StringComparison.Ordinal), current!.Text, node);
                break;
            }
        }
    }

    private string? ReceiverPath(Node? node)
    {
        switch (TypeOf(node))
        {
            case "this":
                return "this";
            case "identifier":
                return node!.Text;
            case "field_expression":
                var left = ReceiverPath(Field(node!, "argument"));
                return left is null || Field(node!, "field") is not { } field || left.Count(c => c == '.') >= 3 ? null : left + "." + field.Text;
            case "pointer_expression" or "parenthesized_expression":
                return ReceiverPath(node!.NamedChildren.LastOrDefault());
            default:
                return null;
        }
    }
}
