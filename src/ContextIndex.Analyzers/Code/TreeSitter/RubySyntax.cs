// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using TreeSitter;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// Ruby: classes (with their superclass) and modules, also nested and with scoped names (<c>class Shop::Order</c>), methods, singleton
/// methods (<c>def self.build</c>, <c>class &lt;&lt; self</c>), endless methods and methods passed to modifiers (<c>private def x</c>);
/// calls on <c>self</c>, instance variables, locals and constants, instantiations (<c>Store.new</c>) and the classes assigned to
/// instance variables and locals.
/// </summary>
internal sealed class RubySyntax(LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId)
    : SyntaxExtractor(grammar, scanned, profile, path, moduleId)
{
    protected override bool IsDeclarationBarrier(string type) => type is "lambda";

    protected override bool TryDeclare(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "class" or "module" when Field(node, "name") is { } name && ConstantPath(name) is { } typeName:
            {
                var isClass = type == "class";
                var declaration = Declare(isClass ? EntityKinds.Class : EntityKinds.Namespace, typeName, node, name, container, hasBody: true,
                    keyword: type, declaration: isClass ? null : "module");
                if (isClass && Field(node, "superclass") is { } superclass && superclass.NamedChildren.FirstOrDefault() is { } baseNode
                    && ConstantPath(baseNode) is { } baseName)
                    declaration.Bases.Add((baseName, RelationKinds.Inherits));
                Walk(Field(node, "body"), declaration, declaration, declarations: true);
                return true;
            }
            case "singleton_class": // class << self: its methods belong to the enclosing class
                Walk(Field(node, "body") ?? node, container, caller, declarations: true);
                return true;
            case "method" when Field(node, "name") is { } name:
            {
                var method = Declare(FunctionKind(name.Text, container, null), name.Text, node, name, container, hasBody: true);
                WalkExpression(Field(node, "body"), container, method); // a body statement, or the expression of an endless method
                return true;
            }
            case "singleton_method" when Field(node, "name") is { } name:
            {
                // def self.build: a method of the enclosing class; def Config.load: a method of Config.
                var target = Field(node, "object");
                var owner = TypeOf(target) is "constant" or "scope_resolution" ? ConstantPath(target!) : null;
                var kind = owner is not null ? FunctionKind(name.Text, null, owner) : FunctionKind(name.Text, container, null);
                var method = Declare(kind, name.Text, node, name, container, hasBody: true, owner: owner, receiver: owner);
                WalkExpression(Field(node, "body"), container, method);
                return true;
            }
            default:
                return false;
        }
    }

    /// <summary><c>Shop::Order</c> as written (null for dynamic scopes such as <c>self::X</c>).</summary>
    private string? ConstantPath(Node node) => TypeOf(node) switch
    {
        "constant" => node.Text,
        "scope_resolution" when Field(node, "name") is { } name && (Field(node, "scope") is not { } scope || ConstantPath(scope) is not null) =>
            Field(node, "scope") is { } s ? ConstantPath(s) + "::" + name.Text : name.Text,
        _ => null,
    };

    protected override void OnNode(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "call":
                OnCall(node, caller);
                break;
            case "assignment":
                OnAssignment(node, container, caller);
                break;
        }
    }

    private void OnCall(Node node, CodeDeclaration? caller)
    {
        if (Field(node, "method") is not { } method || TypeOf(method) is not ("identifier" or "constant")) return;
        var receiver = Field(node, "receiver");
        if (receiver is null)
        {
            AddCall(caller, CallForm.Name, null, method.Text, node);
            return;
        }
        if (method.Text == "new" && TypeOf(receiver) is "constant" or "scope_resolution")
        {
            if (ConstantPath(receiver) is { } created) AddCall(caller, CallForm.New, null, Dotted(created), node);
            return;
        }
        if (ReceiverPath(receiver) is { } path) AddCall(caller, CallForm.Member, path, method.Text, node);
    }

    /// <summary><c>self</c> → <c>this</c>, <c>@repo</c> → <c>this.repo</c>, locals and constants as written (<c>Shop::Order</c> → <c>Shop.Order</c>).</summary>
    private string? ReceiverPath(Node node) => TypeOf(node) switch
    {
        "self" => "this",
        "identifier" => node.Text,
        "instance_variable" => "this." + node.Text.TrimStart('@'),
        "constant" or "scope_resolution" => ConstantPath(node) is { } constant ? Dotted(constant) : null,
        _ => null,
    };

    /// <summary><c>@store = Store.new</c>, <c>order = Shop::Order.new(…)</c>: the instantiated class.</summary>
    private void OnAssignment(Node node, CodeDeclaration? container, CodeDeclaration? caller)
    {
        if (Field(node, "left") is not { } left || Field(node, "right") is not { } right) return;
        if (TypeOf(right) != "call" || Field(right, "method")?.Text != "new" || Field(right, "receiver") is not { } receiver
            || TypeOf(receiver) is not ("constant" or "scope_resolution") || ConstantPath(receiver) is not { } created) return;
        switch (TypeOf(left))
        {
            case "identifier" when caller is not null:
                File.SetVariableType(caller, left.Text, Dotted(created));
                break;
            case "instance_variable":
                // The class of the method assigning it (instance variables are fields of the enclosing class).
                var owner = caller;
                while (owner is not null && !owner.IsTypeLike) owner = owner.Parent;
                File.SetVariableType(owner, left.Text.TrimStart('@'), Dotted(created));
                break;
        }
    }

    private static string Dotted(string name) => name.Replace("::", ".", StringComparison.Ordinal);
}
