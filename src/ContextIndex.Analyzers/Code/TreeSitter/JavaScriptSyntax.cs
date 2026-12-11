// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using TreeSitter;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// TypeScript, TSX and JavaScript (with JSX): classes, interfaces, enums, type aliases, namespaces, functions, arrow functions, methods and
/// constructors with their decorators and <c>export</c>; ES module and CommonJS imports, re-exports, calls, instantiations and the declared
/// types of parameters, fields and constructor parameter properties.
/// </summary>
internal sealed class JavaScriptSyntax(LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId)
    : SyntaxExtractor(grammar, scanned, profile, path, moduleId)
{
    protected override bool IsDeclarationBarrier(string type) =>
        type is "arrow_function" or "function_expression" or "function" or "generator_function" or "class" or "object";

    protected override bool TryDeclare(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller) =>
        TryDeclare(node, type, node, container, null);

    private bool TryDeclare(Node node, string type, Node outer, CodeDeclaration? container, int? startLine)
    {
        var topLevel = IsTopLevel(container);
        switch (type)
        {
            case "export_statement" when Field(node, "declaration") is { } exported:
                return TryDeclare(exported, TypeOf(exported), node, container, startLine);
            case "ambient_declaration" when topLevel:
                // declare class / declare function / declare module 'x' { ... }
                foreach (var child in node.NamedChildren)
                {
                    if (!TryDeclare(child, TypeOf(child), node, container, startLine)) Walk(child, container, caller: container, declarations: true);
                }
                return true;
            case "class_declaration" or "abstract_class_declaration" when topLevel:
                return DeclareClass(node, outer, container, startLine);
            case "interface_declaration" when topLevel:
                return DeclareInterface(node, outer, container, startLine);
            case "enum_declaration" when topLevel && Field(node, "name") is { } enumName:
                Declare(EntityKinds.Enum, enumName.Text, outer, enumName, container, hasBody: true, startLine: startLine);
                return true;
            case "type_alias_declaration" when topLevel && Field(node, "name") is { } aliasName:
                Declare(LanguageProfiles.Typedef, aliasName.Text, outer, aliasName, container, hasBody: true, declaration: "type alias", startLine: startLine);
                return true;
            case "internal_module" or "module" when topLevel:
                return DeclareNamespace(node, outer, container, startLine);
            case "function_declaration" or "generator_function_declaration" or "function_signature" when topLevel && Field(node, "name") is { } functionName:
            {
                var body = Field(node, "body");
                var function = Declare(EntityKinds.Function, functionName.Text, outer, functionName, container, hasBody: body is not null, startLine: startLine);
                Parameters(node, function, null);
                Walk(body, container, function, declarations: false);
                return true;
            }
            case "lexical_declaration" or "variable_declaration" when topLevel:
                return DeclareFunctionVariables(node, outer, container, startLine);
            case "expression_statement" when topLevel && AssignedFunction(node) is var (target, function) && target is not null:
            {
                // CommonJS: exports.parse = function (…) {…}, app.listen = function listen() {…}
                var declared = Declare(EntityKinds.Function, target, outer, Field(node.NamedChildren[0], "left"), container, hasBody: true, startLine: startLine);
                Parameters(function!, declared, null);
                WalkFunctionBody(function!, container, declared);
                return true;
            }
            case "method_definition" or "method_signature" or "abstract_method_signature" when IsTypeContainer(container):
                return DeclareMethod(node, Field(node, "name"), node, Field(node, "body"), container!, MemberStart(node));
            case "public_field_definition" or "field_definition" when IsTypeContainer(container):
                return DeclareField(node, container!);
            default:
                return false;
        }
    }

    private bool DeclareClass(Node node, Node outer, CodeDeclaration? container, int? startLine)
    {
        if (Field(node, "name") is not { } name) return false;
        var declaration = Declare(EntityKinds.Class, name.Text, outer, name, container, hasBody: true, startLine: startLine);
        foreach (var heritage in NamedChildrenOfType(node, "class_heritage"))
        {
            foreach (var clause in heritage.NamedChildren)
            {
                switch (TypeOf(clause))
                {
                    case "extends_clause":
                        foreach (var value in Fields(clause, "value")) AddBase(declaration, value, RelationKinds.Inherits);
                        break;
                    case "implements_clause":
                        foreach (var implemented in clause.NamedChildren) AddBase(declaration, implemented, RelationKinds.Implements);
                        break;
                    default: // JavaScript: class A extends B
                        AddBase(declaration, clause, RelationKinds.Inherits);
                        break;
                }
            }
        }
        Walk(Field(node, "body"), declaration, declaration, declarations: true);
        return true;
    }

    private bool DeclareInterface(Node node, Node outer, CodeDeclaration? container, int? startLine)
    {
        if (Field(node, "name") is not { } name) return false;
        var declaration = Declare(EntityKinds.Interface, name.Text, outer, name, container, hasBody: true, startLine: startLine);
        foreach (var clause in NamedChildrenOfType(node, "extends_type_clause"))
            foreach (var extended in clause.NamedChildren) AddBase(declaration, extended, RelationKinds.Inherits);
        Walk(Field(node, "body"), declaration, declaration, declarations: true);
        return true;
    }

    private bool DeclareNamespace(Node node, Node outer, CodeDeclaration? container, int? startLine)
    {
        var name = Field(node, "name");
        var body = Field(node, "body");
        if (name is null || TypeOf(name) == "string")
        {
            // declare module 'x' { ... }: its declarations count as the file's (as in the structural analyzer).
            Walk(body, container, container, declarations: true);
            return true;
        }
        var declaration = Declare(EntityKinds.Namespace, name.Text, outer, name, container, hasBody: body is not null, startLine: startLine);
        Walk(body, declaration, declaration, declarations: true);
        return true;
    }

    /// <summary><c>const total = (o) => …</c>, <c>let f = function () {…}</c>: functions; other variables are walked for calls.</summary>
    private bool DeclareFunctionVariables(Node node, Node outer, CodeDeclaration? container, int? startLine)
    {
        var declarators = NamedChildrenOfType(node, "variable_declarator").ToList();
        var any = false;
        foreach (var declarator in declarators)
        {
            var name = Field(declarator, "name");
            var value = Field(declarator, "value");
            if (name is not null && TypeOf(name) == "identifier" && value is not null
                && TypeOf(value) is "arrow_function" or "function_expression" or "function" or "generator_function")
            {
                var range = declarators.Count == 1 ? outer : declarator;
                var function = Declare(EntityKinds.Function, name.Text, range, name, container, hasBody: true, startLine: declarators.Count == 1 ? startLine : null);
                Parameters(value, function, null);
                WalkFunctionBody(value, container, function);
                any = true;
                continue;
            }
            OnDeclarator(declarator, container, container);
            Walk(declarator, container, container, declarations: true);
        }
        return any || declarators.Count > 0;
    }

    /// <summary>
    /// <c>target = function …</c> at file level, where target is <c>exports.name</c>, <c>module.exports.name</c> (name) or
    /// <c>object.name</c> (<c>object.name</c>, as Lua table functions); null otherwise (<c>module.exports = …</c>, deeper paths).
    /// </summary>
    private (string? Target, Node? Function) AssignedFunction(Node statement)
    {
        if (statement.NamedChildren.Count != 1 || statement.NamedChildren[0] is not { } assignment || TypeOf(assignment) != "assignment_expression") return (null, null);
        var left = Field(assignment, "left");
        var right = Field(assignment, "right");
        if (TypeOf(left) != "member_expression" || TypeOf(right) is not ("function_expression" or "function" or "arrow_function" or "generator_function")) return (null, null);
        if (Field(left!, "property") is not { } property || TypeOf(property) != "property_identifier") return (null, null);
        var owner = ReceiverPath(Field(left!, "object"));
        return owner switch
        {
            null or "this" => (null, null),
            "exports" or "module.exports" => (property.Text, right),
            "module" => (null, null), // module.exports = function …: the module itself
            _ when owner.Contains('.', StringComparison.Ordinal) => (null, null),
            _ => (owner + "." + property.Text, right),
        };
    }

    private bool DeclareMethod(Node node, Node? name, Node outer, Node? body, CodeDeclaration type, int startLine)
    {
        if (name is null || TypeOf(name) is not ("property_identifier" or "private_property_identifier" or "identifier")) return false;
        var kind = FunctionKind(name.Text, type, null);
        var method = Declare(kind, name.Text, outer, name, type, hasBody: body is not null, startLine: startLine);
        Parameters(node, method, kind == EntityKinds.Constructor ? type : null);
        Walk(body, type, method, declarations: false);
        return true;
    }

    /// <summary>Class fields: arrow-function fields are methods (<c>handle = (e) => …</c>), other fields record their type.</summary>
    private bool DeclareField(Node node, CodeDeclaration type)
    {
        var name = Field(node, "name") ?? Field(node, "property");
        var value = Field(node, "value");
        if (value is not null && TypeOf(value) is "arrow_function" or "function_expression" or "function")
        {
            if (name is null || TypeOf(name) is not ("property_identifier" or "private_property_identifier")) return false;
            var method = Declare(FunctionKind(name.Text, type, null), name.Text, node, name, type, hasBody: true, startLine: MemberStart(node));
            Parameters(value, method, null);
            WalkFunctionBody(value, type, method);
            return true;
        }
        if (name is not null) File.SetVariableType(type, name.Text, AnnotatedType(Field(node, "type")) ?? ConstructedType(value));
        return false; // walked for calls in the field initializer
    }

    private void WalkFunctionBody(Node function, CodeDeclaration? container, CodeDeclaration caller)
    {
        var body = Field(function, "body");
        if (body is null) return;
        if (TypeOf(body) == "statement_block") Walk(body, container, caller, declarations: false);
        else
        {
            // Expression body: the expression itself may be a call.
            OnNode(body, TypeOf(body), container, caller);
            Walk(body, container, caller, declarations: false);
        }
    }

    /// <summary>Decorators of class members are siblings before the member in the class body.</summary>
    private int MemberStart(Node node)
    {
        var start = Line(node);
        for (var previous = node.PreviousNamedSibling; previous is not null && TypeOf(previous) == "decorator"; previous = previous.PreviousNamedSibling)
            start = Line(previous);
        return start;
    }

    private void AddBase(CodeDeclaration declaration, Node type, string kind)
    {
        var name = TypeName(type);
        if (name is not null && name.Length > 0 && (char.IsLetter(name[0]) || name[0] is '_' or '$')) declaration.Bases.Add((name, kind));
    }

    /// <summary>Type name without type arguments: <c>Base&lt;T&gt;</c> → <c>Base</c>, <c>React.Component</c>, <c>I.J</c>.</summary>
    private string? TypeName(Node? node) => TypeOf(node) switch
    {
        "identifier" or "type_identifier" or "member_expression" or "nested_type_identifier" or "nested_identifier" => node!.Text,
        "generic_type" => TypeName(Field(node!, "name")),
        _ => null,
    };

    /// <summary>Parameter types (TypeScript); constructor parameter properties also become typed fields of the class.</summary>
    private void Parameters(Node function, CodeDeclaration declaration, CodeDeclaration? propertiesOf)
    {
        if (Field(function, "parameters") is not { } parameters) return;
        foreach (var parameter in parameters.NamedChildren)
        {
            if (TypeOf(parameter) is not ("required_parameter" or "optional_parameter")) continue;
            if (Field(parameter, "pattern") is not { } pattern || TypeOf(pattern) != "identifier") continue;
            var type = AnnotatedType(Field(parameter, "type"));
            File.SetVariableType(declaration, pattern.Text, type);
            if (propertiesOf is not null && parameter.Children.Any(c => TypeOf(c) is "accessibility_modifier" or "readonly" or "override_modifier"))
                File.SetVariableType(propertiesOf, pattern.Text, type);
        }
    }

    private string? AnnotatedType(Node? annotation)
    {
        if (annotation is null) return null;
        var type = TypeOf(annotation) == "type_annotation" ? annotation.NamedChildren.FirstOrDefault() : annotation;
        return TypeName(type);
    }

    private string? ConstructedType(Node? value) =>
        TypeOf(value) == "new_expression" && Field(value!, "constructor") is { } constructor ? TypeName(constructor) : null;

    protected override void OnNode(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "call_expression":
                OnCall(node, caller);
                break;
            case "new_expression":
                if (TypeName(Field(node, "constructor")) is { } created) AddCall(caller, CallForm.New, null, created, node);
                break;
            case "import_statement":
                OnImport(node);
                break;
            case "export_statement":
                OnReExport(node);
                break;
            case "variable_declarator" when caller is not null && !ReferenceEquals(caller, container):
                OnDeclarator(node, container, caller);
                break;
        }
    }

    private void OnCall(Node node, CodeDeclaration? caller)
    {
        var function = Field(node, "function");
        switch (TypeOf(function))
        {
            case "identifier" when function!.Text is not ("require" or "import"):
                AddCall(caller, CallForm.Name, null, function.Text, node);
                break;
            case "member_expression":
                if (ReceiverPath(Field(function!, "object")) is { } receiver && Field(function!, "property") is { } property
                    && TypeOf(property) is "property_identifier" or "private_property_identifier")
                    AddCall(caller, CallForm.Member, receiver, property.Text, node);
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
            case "member_expression":
                var left = ReceiverPath(Field(node!, "object"));
                return left is null || Field(node!, "property") is not { } property || left.Count(c => c == '.') >= 3 ? null : left + "." + property.Text;
            default:
                return null;
        }
    }

    /// <summary>Local variables: their declared or constructed type; <c>require()</c> calls bind modules like imports.</summary>
    private void OnDeclarator(Node declarator, CodeDeclaration? container, CodeDeclaration? scope)
    {
        var name = Field(declarator, "name");
        var value = Field(declarator, "value");
        if (name is null) return;
        if (TypeOf(value) == "call_expression" && Field(value!, "function") is { } function && TypeOf(function) == "identifier" && function.Text == "require"
            && Specifier(Field(value!, "arguments")?.NamedChildren.FirstOrDefault()) is { } specifier && ModuleOf(specifier) is { } module)
        {
            if (TypeOf(name) == "identifier") Bind(name.Text, module, null);
            else if (TypeOf(name) == "object_pattern")
            {
                foreach (var property in name.NamedChildren)
                {
                    if (TypeOf(property) == "shorthand_property_identifier_pattern") Bind(property.Text, module, property.Text);
                    else if (TypeOf(property) == "pair_pattern" && Field(property, "key") is { } key && Field(property, "value") is { } local && TypeOf(local) == "identifier")
                        Bind(local.Text, module, key.Text);
                }
            }
            return;
        }
        if (scope is not null && TypeOf(name) == "identifier")
            File.SetVariableType(scope, name.Text, AnnotatedType(Field(declarator, "type")) ?? ConstructedType(value));
    }

    private void OnImport(Node node)
    {
        if (Specifier(Field(node, "source")) is not { } specifier || ModuleOf(specifier) is not { } module) return;
        foreach (var clause in NamedChildrenOfType(node, "import_clause"))
        {
            foreach (var part in clause.NamedChildren)
            {
                switch (TypeOf(part))
                {
                    case "identifier":
                        Bind(part.Text, module, "default");
                        break;
                    case "namespace_import":
                        if (part.NamedChildren.FirstOrDefault() is { } alias) Bind(alias.Text, module, null);
                        break;
                    case "named_imports":
                        foreach (var specifierNode in NamedChildrenOfType(part, "import_specifier"))
                        {
                            if (Field(specifierNode, "name") is not { } imported) continue;
                            Bind((Field(specifierNode, "alias") ?? imported).Text, module, imported.Text);
                        }
                        break;
                }
            }
        }
    }

    /// <summary>
    /// <c>export { a as b } from './x'</c>, <c>export * from './x'</c>, <c>export * as ns from './x'</c>, and local aliases
    /// (<c>export { Hono as HonoBase }</c>: the module's <c>HonoBase</c> is its <c>Hono</c>).
    /// </summary>
    private void OnReExport(Node node)
    {
        if (Field(node, "source") is null)
        {
            foreach (var exported in NamedChildrenOfType(node, "export_clause").SelectMany(c => NamedChildrenOfType(c, "export_specifier")))
                if (Field(exported, "name") is { } local && Field(exported, "alias") is { } alias && alias.Text != local.Text) Bind(alias.Text, ModuleId, local.Text);
            return;
        }
        if (Specifier(Field(node, "source")) is not { } specifier || ModuleOf(specifier) is not { } module) return;
        var clauses = NamedChildrenOfType(node, "export_clause").ToList();
        if (clauses.Count == 0)
        {
            if (NamedChildrenOfType(node, "namespace_export").FirstOrDefault()?.NamedChildren.FirstOrDefault() is { } alias) Bind(alias.Text, module, null);
            else File.WildcardModules.Add(module);
            return;
        }
        foreach (var exported in clauses.SelectMany(c => NamedChildrenOfType(c, "export_specifier")))
        {
            if (Field(exported, "name") is not { } name) continue;
            Bind((Field(exported, "alias") ?? name).Text, module, name.Text);
        }
    }

    private string? Specifier(Node? stringNode)
    {
        if (TypeOf(stringNode) != "string") return null;
        var fragment = NamedChildrenOfType(stringNode!, "string_fragment").FirstOrDefault();
        return fragment?.Text;
    }

    private string? ModuleOf(string specifier) => LibraryModule(CodeModules.JavaScript(specifier, Path, Profile));
}
