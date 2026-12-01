// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using TreeSitter;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// Java: classes, interfaces, enums, records and annotation types (also nested), methods and constructors with their annotations; imports,
/// method invocations, instantiations and the declared types of fields, parameters and local variables.
/// </summary>
internal sealed class JavaSyntax(LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId)
    : SyntaxExtractor(grammar, scanned, profile, path, moduleId)
{
    protected override bool IsDeclarationBarrier(string type) => type is "object_creation_expression" or "lambda_expression" or "enum_constant";

    protected override bool TryDeclare(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "class_declaration" or "interface_declaration" or "enum_declaration" or "record_declaration" or "annotation_type_declaration":
                return DeclareType(node, type, container);
            case "method_declaration" or "annotation_type_element_declaration" when IsTypeContainer(container):
            {
                if (Field(node, "name") is not { } name) return false;
                var body = Field(node, "body");
                var method = Declare(FunctionKind(name.Text, container, null), name.Text, node, name, container, hasBody: body is not null);
                Parameters(node, method);
                Walk(body, container, method, declarations: false);
                return true;
            }
            case "constructor_declaration" or "compact_constructor_declaration" when IsTypeContainer(container):
            {
                var name = Field(node, "name");
                var constructor = Declare(EntityKinds.Constructor, name?.Text ?? LastSegment(container!.Name), node, name, container, hasBody: true);
                Parameters(node, constructor);
                Walk(Field(node, "body"), container, constructor, declarations: false);
                return true;
            }
            case "field_declaration" or "constant_declaration" when IsTypeContainer(container):
            {
                var fieldType = Field(node, "type")?.Text;
                foreach (var declarator in Fields(node, "declarator"))
                {
                    if (Field(declarator, "name") is { } name) File.SetVariableType(container, name.Text, fieldType);
                    Walk(declarator, container, container, declarations: false); // initializers: calls of the type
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
        var (kind, keyword) = type switch
        {
            "interface_declaration" => (EntityKinds.Interface, "interface"),
            "enum_declaration" => (EntityKinds.Enum, "enum"),
            "record_declaration" => (EntityKinds.Record, "record"),
            "annotation_type_declaration" => (EntityKinds.Interface, "@interface"),
            _ => (EntityKinds.Class, "class"),
        };
        var declaration = Declare(kind, name.Text, node, name, container, hasBody: true, keyword: keyword,
            declaration: keyword is "record" or "@interface" ? keyword : null);
        if (Field(node, "superclass") is { } superclass)
            foreach (var t in superclass.NamedChildren) AddBase(declaration, t, RelationKinds.Inherits);
        // class/enum/record: implements; interface: extends (both lists are type lists)
        var interfaces = Field(node, "interfaces") ?? NamedChildrenOfType(node, "extends_interfaces", "super_interfaces").FirstOrDefault();
        if (interfaces is not null)
        {
            var relation = kind == EntityKinds.Interface ? RelationKinds.Inherits : RelationKinds.Implements;
            foreach (var list in interfaces.NamedChildren)
                foreach (var t in TypeOf(list) == "type_list" ? list.NamedChildren : [list]) AddBase(declaration, t, relation);
        }
        if (type == "record_declaration" && Field(node, "parameters") is { } components)
        {
            foreach (var component in components.NamedChildren)
                if (Field(component, "name") is { } componentName) File.SetVariableType(declaration, componentName.Text, Field(component, "type")?.Text);
        }
        Walk(Field(node, "body"), declaration, declaration, declarations: true);
        return true;
    }

    private void AddBase(CodeDeclaration declaration, Node type, string kind)
    {
        if (TypeName(type) is { Length: > 0 } name) declaration.Bases.Add((name, kind));
    }

    /// <summary>Type name without type arguments and array brackets: <c>List&lt;Owner&gt;</c> → <c>List</c>, <c>a.b.C</c>.</summary>
    private string? TypeName(Node? node) => TypeOf(node) switch
    {
        "type_identifier" or "scoped_type_identifier" or "identifier" or "scoped_identifier" => node!.Text,
        "generic_type" => TypeName(node!.NamedChildren.FirstOrDefault()),
        _ => null,
    };

    private void Parameters(Node node, CodeDeclaration callable)
    {
        if (Field(node, "parameters") is not { } parameters) return;
        foreach (var parameter in parameters.NamedChildren)
        {
            if (TypeOf(parameter) is not ("formal_parameter" or "spread_parameter")) continue;
            var name = Field(parameter, "name");
            if (name is null && NamedChildrenOfType(parameter, "variable_declarator").FirstOrDefault() is { } declarator) name = Field(declarator, "name");
            var type = Field(parameter, "type") ?? NamedChildrenOfType(parameter, "type_identifier", "generic_type", "scoped_type_identifier").FirstOrDefault();
            if (name is not null) File.SetVariableType(callable, name.Text, type?.Text);
        }
    }

    protected override void OnNode(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "method_invocation":
                OnInvocation(node, caller);
                break;
            case "object_creation_expression":
                if (TypeName(Field(node, "type")) is { } created) AddCall(caller, CallForm.New, null, created, node);
                break;
            case "local_variable_declaration":
            {
                var declared = Field(node, "type");
                foreach (var declarator in Fields(node, "declarator"))
                {
                    if (Field(declarator, "name") is not { } name) continue;
                    var variableType = declared?.Text == "var" ? CreatedType(Field(declarator, "value")) : declared?.Text;
                    File.SetVariableType(caller, name.Text, variableType);
                }
                break;
            }
            case "enhanced_for_statement":
                if (Field(node, "name") is { } loopVariable) File.SetVariableType(caller, loopVariable.Text, Field(node, "type")?.Text);
                break;
            case "import_declaration":
                OnImport(node);
                break;
        }
    }

    private string? CreatedType(Node? value) => TypeOf(value) == "object_creation_expression" ? TypeName(Field(value!, "type")) : null;

    private void OnInvocation(Node node, CodeDeclaration? caller)
    {
        if (Field(node, "name") is not { } name) return;
        var target = Field(node, "object");
        if (target is null)
        {
            AddCall(caller, CallForm.Name, null, name.Text, node);
            return;
        }
        if (ReceiverPath(target) is { } receiver) AddCall(caller, CallForm.Member, receiver, name.Text, node);
    }

    private string? ReceiverPath(Node? node)
    {
        switch (TypeOf(node))
        {
            case "identifier":
                return node!.Text;
            case "this":
                return "this";
            case "field_access":
                var left = ReceiverPath(Field(node!, "object"));
                return left is null || Field(node!, "field") is not { } field || left.Count(c => c == '.') >= 3 ? null : left + "." + field.Text;
            default:
                return null;
        }
    }

    /// <summary><c>import a.b.C;</c> binds C (type <c>a.b.C</c>); <c>import static a.b.C.m;</c> binds m (member of <c>a.b.C</c>).</summary>
    private void OnImport(Node node)
    {
        var path = NamedChildrenOfType(node, "scoped_identifier", "identifier").FirstOrDefault()?.Text;
        if (path is null) return;
        var isStatic = node.Children.Any(c => TypeOf(c) == "static");
        if (NamedChildrenOfType(node, "asterisk").Any())
        {
            if (!isStatic)
            {
                File.HasWildcardTypeImports = true;
                File.WildcardModules.Add(path);
            }
            return;
        }
        var dot = path.LastIndexOf('.');
        if (dot <= 0) return;
        Bind(path[(dot + 1)..], path[..dot], path[(dot + 1)..]);
    }
}
