// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using TreeSitter;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// Rust: structs, enums, unions, traits (with supertraits), type aliases, inline modules, <c>macro_rules!</c> macros, functions and the
/// methods of <c>impl</c> blocks (by their target type, trait implementations as <c>implements</c>), with their <c>#[…]</c> attributes;
/// <c>use</c> trees and <c>mod</c> items as import bindings, calls (functions, methods, <c>Type::f</c>, <c>module::f</c>, local macros),
/// struct literals and the declared types of parameters, struct fields and <c>let</c> bindings.
/// </summary>
internal sealed class RustSyntax(LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId)
    : SyntaxExtractor(grammar, scanned, profile, path, moduleId)
{
    /// <summary>Wrapper types whose first type argument is the type a receiver is used as.</summary>
    private static readonly HashSet<string> Wrappers = new(StringComparer.Ordinal)
    {
        "Box", "Arc", "Rc", "RefCell", "Cell", "Mutex", "RwLock", "Option", "Weak", "Pin", "Cow",
    };

    private readonly string crateRoot = CrateRoot(path, moduleId);

    protected override bool IsDeclarationBarrier(string type) => type is "closure_expression";

    protected override bool TryDeclare(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        var start = AttributeStart(node, "attribute_item");
        switch (type)
        {
            case "struct_item" or "enum_item" or "union_item" or "trait_item":
                return DeclareType(node, type, container, start);
            case "impl_item":
                return DeclareImpl(node, container, start);
            case "type_item" or "associated_type" when Field(node, "name") is { } alias:
                Declare(LanguageProfiles.Typedef, alias.Text, node, alias, container, hasBody: true, declaration: "type alias", startLine: start);
                return true;
            case "mod_item" when IsTopLevel(container) && Field(node, "name") is { } name:
            {
                if (Field(node, "body") is not { } body) // mod util; (a file module)
                {
                    BindModule(name.Text);
                    return true;
                }
                var module = Declare(EntityKinds.Namespace, name.Text, node, name, container, hasBody: true, startLine: start);
                Walk(body, module, module, declarations: true);
                return true;
            }
            case "foreign_mod_item": // extern "C" { fn f(); }
                Walk(Field(node, "body"), container, caller, declarations: true);
                return true;
            case "function_item" or "function_signature_item" when Field(node, "name") is { } name:
            {
                var body = Field(node, "body");
                var function = Declare(FunctionKind(Identifier(name), container, null), Identifier(name), node, name, container, hasBody: body is not null, startLine: start);
                Parameters(Field(node, "parameters"), function);
                Walk(body, container, function, declarations: false);
                return true;
            }
            case "macro_definition" when IsTopLevel(container) && Field(node, "name") is { } name:
                Declare(EntityKinds.Function, name.Text, node, name, container, hasBody: true, declaration: "macro", startLine: start);
                return true;
            default:
                return false;
        }
    }

    private bool DeclareType(Node node, string type, CodeDeclaration? container, int? start)
    {
        if (Field(node, "name") is not { } name) return false;
        var (kind, keyword, declaration) = type switch
        {
            "enum_item" => (EntityKinds.Enum, "enum", (string?)null),
            "union_item" => (EntityKinds.Struct, "union", "union"),
            "trait_item" => (EntityKinds.Interface, "trait", "trait"),
            _ => (EntityKinds.Struct, "struct", null),
        };
        var result = Declare(kind, name.Text, node, name, container, hasBody: true, keyword: keyword, declaration: declaration, startLine: start);
        if (type == "trait_item" && Field(node, "bounds") is { } bounds)
        {
            foreach (var bound in bounds.NamedChildren)
                if (TypeName(bound) is { } supertrait) result.Bases.Add((supertrait.Replace("::", ".", StringComparison.Ordinal), RelationKinds.Inherits));
        }
        var body = Field(node, "body");
        if (type == "struct_item" && body is not null && TypeOf(body) == "field_declaration_list")
        {
            foreach (var field in NamedChildrenOfType(body, "field_declaration"))
                if (Field(field, "name") is { } fieldName) File.SetVariableType(result, fieldName.Text, TypeName(Field(field, "type")));
        }
        if (type == "trait_item") Walk(body, result, result, declarations: true);
        else if (body is not null) Walk(body, result, result, declarations: false); // enum discriminants, field types
        return true;
    }

    /// <summary><c>impl Type</c> / <c>impl Trait for Type</c>: a transparent block whose methods belong to the type.</summary>
    private bool DeclareImpl(Node node, CodeDeclaration? container, int? start)
    {
        var typeNode = Field(node, "type");
        // impl Trait for [u8] / (A, B) / fn(): the first type named in the target.
        if ((TypeName(typeNode, unwrap: false) ?? FirstTypeName(typeNode)) is not { } target) return false;
        var trait = TypeName(Field(node, "trait"), unwrap: false);
        var impl = Declare("impl", target, node, typeNode, container, hasBody: true, owner: target, startLine: start, trait: trait);
        if (trait is not null) impl.Bases.Add((trait, RelationKinds.Implements));
        Walk(Field(node, "body"), impl, impl, declarations: true);
        return true;
    }

    /// <summary>Type name without references, generics and lifetimes (<c>&amp;'a mut Store&lt;T&gt;</c> → <c>Store</c>; <c>Arc&lt;Store&gt;</c> → <c>Store</c>).</summary>
    /// <param name="unwrap">Smart pointers and options stand for their content (receiver types), not for impl targets.</param>
    private string? TypeName(Node? node, bool unwrap = true)
    {
        switch (TypeOf(node))
        {
            case "type_identifier" or "primitive_type":
                return node!.Text;
            case "scoped_type_identifier" or "scoped_identifier":
                return node!.Text.Replace(" ", "", StringComparison.Ordinal);
            case "reference_type" or "pointer_type":
                return TypeName(Field(node!, "type"), unwrap);
            case "generic_type":
            {
                var name = TypeName(Field(node!, "type"), unwrap);
                if (unwrap && name is not null && Wrappers.Contains(name) && Field(node!, "type_arguments") is { } arguments)
                {
                    foreach (var argument in arguments.NamedChildren)
                        if (TypeOf(argument) != "lifetime" && TypeName(argument) is { } inner) return inner;
                }
                return name;
            }
            case "abstract_type" or "dynamic_type": // impl Trait, dyn Trait
                return TypeName(Field(node!, "trait"), unwrap);
            default:
                return null;
        }
    }

    private string? FirstTypeName(Node? node)
    {
        if (node is null) return null;
        var stack = new Stack<Node>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (TypeOf(current) is "type_identifier" or "primitive_type") return current.Text;
            var children = current.NamedChildren;
            for (var i = children.Count - 1; i >= 0; i--) stack.Push(children[i]);
        }
        return null;
    }

    /// <summary>An identifier without the raw prefix (<c>r#async</c> → <c>async</c>).</summary>
    private static string Identifier(Node name) => name.Text.StartsWith("r#", StringComparison.Ordinal) ? name.Text[2..] : name.Text;

    private void Parameters(Node? parameters, CodeDeclaration callable)
    {
        if (parameters is null) return;
        foreach (var parameter in NamedChildrenOfType(parameters, "parameter"))
        {
            if (Field(parameter, "pattern") is { } pattern && TypeOf(pattern) == "identifier")
                File.SetVariableType(callable, pattern.Text, TypeName(Field(parameter, "type")));
        }
    }

    protected override void OnNode(Node node, string type, CodeDeclaration? container, CodeDeclaration? caller)
    {
        switch (type)
        {
            case "call_expression":
                OnCall(node, caller);
                break;
            case "struct_expression":
                if (TypeName(Field(node, "name")) is { } created && created != "Self") AddCall(caller, CallForm.New, null, Dotted(created), node);
                break;
            case "macro_invocation" when Field(node, "macro") is { } macro && TypeOf(macro) == "identifier":
                AddCall(caller, CallForm.Name, null, macro.Text, node); // macros of the crate (macro_rules!)
                break;
            case "let_declaration":
                if (Field(node, "pattern") is { } pattern && TypeOf(pattern) == "identifier")
                    File.SetVariableType(caller, pattern.Text, TypeName(Field(node, "type")) ?? ValueType(Field(node, "value")));
                break;
            case "use_declaration" when Field(node, "argument") is { } argument:
                OnUse(argument, []);
                break;
        }
    }

    private void OnCall(Node node, CodeDeclaration? caller)
    {
        var function = Field(node, "function");
        if (TypeOf(function) == "generic_function") function = Field(function!, "function"); // f::<T>()
        switch (TypeOf(function))
        {
            case "identifier":
                AddCall(caller, CallForm.Name, null, function!.Text, node);
                break;
            case "field_expression":
                if (ReceiverPath(Field(function!, "value")) is { } receiver && Field(function!, "field") is { } field && TypeOf(field) == "field_identifier")
                    AddCall(caller, CallForm.Member, receiver, field.Text, node);
                break;
            case "scoped_identifier":
                // Type::new(), Self::f(), module::f(), crate::a::f()
                if (Field(function!, "path") is { } path && Field(function!, "name") is { } name && ScopePath(path) is { } scope)
                    AddCall(caller, CallForm.Member, scope, name.Text, node);
                break;
        }
    }

    /// <summary>The receiver of a method call as a plain path (<c>self.store</c> → <c>this.store</c>); null for other expressions.</summary>
    private string? ReceiverPath(Node? node)
    {
        switch (TypeOf(node))
        {
            case "self":
                return "this";
            case "identifier":
                return node!.Text;
            case "field_expression":
                var left = ReceiverPath(Field(node!, "value"));
                return left is null || Field(node!, "field") is not { } field || TypeOf(field) != "field_identifier" || left.Count(c => c == '.') >= 3
                    ? null : left + "." + field.Text;
            default:
                return null;
        }
    }

    /// <summary>The path of <c>a::b::f</c> as <c>a.b</c> (<c>Self</c> → <c>this</c>, <c>crate</c>/<c>self</c>/<c>super</c> → module ids).</summary>
    private string? ScopePath(Node path)
    {
        var type = TypeOf(path);
        if (type is not ("identifier" or "scoped_identifier" or "self" or "super" or "crate")) return null; // generic types, <T as Trait>
        var segments = path.Text.Replace(" ", "", StringComparison.Ordinal).Split("::", StringSplitOptions.RemoveEmptyEntries).ToList();
        if (segments.Count == 0) return null;
        if (segments is ["Self"]) return "this";
        if (segments[0] is "crate" or "self" or "super")
        {
            var resolved = Resolve(segments);
            return resolved is null || resolved.Count == 0 ? null : string.Join('.', resolved);
        }
        return string.Join('.', segments);
    }

    private string? ValueType(Node? value)
    {
        switch (TypeOf(value))
        {
            case "struct_expression":
                return TypeName(Field(value!, "name"));
            case "call_expression" when Field(value!, "function") is { } function && TypeOf(function) == "scoped_identifier":
                // Store::new(), Store::default(), Store::with_capacity(…): an associated function of the type
                var scope = Field(function, "path")?.Text;
                return scope is { Length: > 0 } && char.IsUpper(LastSegment(scope.Replace("::", ".", StringComparison.Ordinal))[0]) && scope != "Self"
                    ? scope.Replace("::", ".", StringComparison.Ordinal) : null;
            case "reference_expression" or "try_expression" or "await_expression":
                return ValueType(value!.NamedChildren.LastOrDefault());
            default:
                return null;
        }
    }

    // ───────────────────────── use / mod ─────────────────────────

    /// <summary>Flattens a use tree: <c>crate::a::{b, C as D, e::*}</c>.</summary>
    private void OnUse(Node node, List<string> prefix)
    {
        switch (TypeOf(node))
        {
            case "scoped_use_list":
            {
                var path = Field(node, "path") is { } p ? Segments(p) : [];
                var combined = prefix.Concat(path).ToList();
                if (Field(node, "list") is { } list) OnUse(list, combined);
                break;
            }
            case "use_list":
                foreach (var child in node.NamedChildren) OnUse(child, prefix);
                break;
            case "use_as_clause":
                if (Field(node, "path") is { } aliased && Field(node, "alias") is { } alias) BindUse(prefix.Concat(Segments(aliased)).ToList(), alias.Text);
                break;
            case "use_wildcard":
            {
                var path = node.NamedChildren.Count > 0 ? Segments(node.NamedChildren[0]) : [];
                if (Resolve(prefix.Concat(path).ToList()) is { Count: > 0 } module) File.WildcardModules.Add(Join(module));
                break;
            }
            case "identifier" or "scoped_identifier" or "self" or "crate" or "super":
                BindUse(prefix.Concat(Segments(node)).ToList(), null);
                break;
        }
    }

    private static List<string> Segments(Node node) => node.Text.Replace(" ", "", StringComparison.Ordinal).Split("::", StringSplitOptions.RemoveEmptyEntries).ToList();

    private void BindUse(List<string> segments, string? alias)
    {
        if (segments.Count > 0 && segments[^1] == "self") segments.RemoveAt(segments.Count - 1); // use a::b::{self}
        if (segments.Count == 0) return;
        var local = alias ?? segments[^1];
        if (Resolve(segments) is not { Count: > 0 } resolved) return;
        var name = resolved[^1];
        var parent = resolved.Take(resolved.Count - 1).ToList();
        if (parent.Count == 0)
        {
            // use crate::util; (a module), use crate::Config; (an item of the crate root)
            if (char.IsUpper(name[0]) || segments[0] != "crate") Bind(local, crateRoot, name);
            else Bind(local, Join(resolved), null);
            return;
        }
        Bind(local, Join(parent), name);
    }

    /// <summary><c>crate::</c>, <c>self::</c> and <c>super::</c> paths as module segments of this source (other crates as written).</summary>
    private List<string>? Resolve(List<string> segments)
    {
        if (segments.Count == 0) return null;
        switch (segments[0])
        {
            case "crate":
                return segments.Skip(1).ToList();
            case "self":
                return CurrentModule().Concat(segments.Skip(1)).ToList();
            case "super":
            {
                var current = CurrentModule();
                var index = 0;
                while (index < segments.Count && segments[index] == "super")
                {
                    if (current.Count > 0) current.RemoveAt(current.Count - 1);
                    index++;
                }
                return current.Concat(segments.Skip(index)).ToList();
            }
            default:
                return segments;
        }
    }

    private List<string> CurrentModule() => IsCrateRoot(Path) ? [] : ModuleId.Split('.').ToList();

    /// <summary><c>mod util;</c>: the child module (src/util.rs, src/util/mod.rs, or a/util.rs for a/mod.rs).</summary>
    private void BindModule(string name) => Bind(name, IsCrateRoot(Path) ? name.ToLowerInvariant() : ModuleId + "." + name.ToLowerInvariant(), null);

    private static string Join(IEnumerable<string> segments) => string.Join('.', segments).ToLowerInvariant();

    private static bool IsCrateRoot(string path)
    {
        var parts = path.Replace('\\', '/').Split('/');
        var stem = System.IO.Path.GetFileNameWithoutExtension(path);
        return stem is "lib" or "main" && parts.Length >= 2 && parts[^2].Equals("src", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The module id of the crate root (<c>lib.rs</c>/<c>main.rs</c>): the directory above <c>src</c> (as <see cref="CodeModules.ModuleId"/>).</summary>
    private static string CrateRoot(string path, string moduleId)
    {
        var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (parts.Count > 0) parts.RemoveAt(parts.Count - 1);
        var root = parts.FindLastIndex(p => p.Equals("src", StringComparison.OrdinalIgnoreCase));
        if (root < 0) return moduleId;
        return root > 0 ? parts[root - 1].Trim().ToLowerInvariant().Replace('.', '_').Replace(' ', '_') : "crate";
    }

    private static string Dotted(string path) => path.Replace("::", ".", StringComparison.Ordinal);
}
