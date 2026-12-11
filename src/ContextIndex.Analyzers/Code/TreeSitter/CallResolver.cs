// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>What call resolution may link to: the keys of one file (file analysis) or of a whole source folder (call graph).</summary>
internal interface ICallTargets
{
    bool Exists(string key);

    /// <summary>The module ids a module reference stands for (itself; Go import paths: the package directories of the source).</summary>
    IEnumerable<string> ModuleIds(string module);

    /// <summary>Key bodies of member <paramref name="member"/> of <paramref name="module"/>, following re-exports (<c>__init__.py</c>, <c>index.ts</c>).</summary>
    IEnumerable<string> MemberPaths(string module, string member);

    /// <summary>Key bodies of the base types of a type.</summary>
    IEnumerable<string> BasesOf(string typeBody);

    /// <summary>Key bodies of the declared type of a field of a type.</summary>
    IEnumerable<string> FieldTypes(string typeBody, string field);
}

/// <summary>A resolved call: <c>calls</c> to a function, method or constructor, <c>uses</c> to an instantiated type.</summary>
internal sealed record ResolvedCall(string FromKey, string ToKey, string Kind, int Line);

/// <summary>
/// Resolves the call sites of one file (<see cref="SyntaxFile"/>) to entity keys of the generic key scheme. Only targets that
/// <see cref="ICallTargets.Exists"/> confirms are returned, so nothing unresolvable reaches the graph: same-file declarations, names bound
/// by imports, methods of <c>this</c>/<c>self</c> and of receivers with a declared type (parameters, fields, local variables, Go receivers),
/// inherited methods along resolved base types, and functions of imported modules.
/// </summary>
internal sealed class CallResolver
{
    private const int MaxBaseDepth = 6;
    private const int MaxCallsPerFile = 20_000;
    private readonly SyntaxFile file;
    private readonly FileSymbols symbols;
    private readonly string language;
    private readonly string fallbackFrom;
    private readonly Dictionary<string, List<CodeDeclaration>> typesByName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CodeDeclaration> typesByBody = new(StringComparer.Ordinal);

    public CallResolver(FileSymbols symbols)
    {
        this.symbols = symbols;
        file = symbols.Syntax;
        language = symbols.Language;
        fallbackFrom = symbols.LibraryKey ?? symbols.DocumentKey;
        foreach (var declaration in file.Declarations)
        {
            if (!declaration.IsTypeLike || declaration.IsTransparent || !symbols.Keys.ContainsKey(declaration)) continue;
            if (!typesByName.TryGetValue(declaration.Name, out var list)) typesByName[declaration.Name] = list = [];
            list.Add(declaration);
            if (BodyOf(declaration) is { } body) typesByBody.TryAdd(body, declaration);
        }
    }

    private bool IsJava => language == "java";
    private bool IsGo => language == "go";
    private bool IsPython => language == "python";
    /// <summary>Java and Scala: imports name types and members, not modules.</summary>
    private bool IsJvm => language is "java" or "scala";
    private bool IsJavaScript => language is "javascript" or "typescript" or "vue" or "svelte";
    /// <summary>Keys without a file prefix: names are global, qualified by their namespaces/modules only (C, C++, Ruby).</summary>
    private bool GlobalNames => language is "c" or "cpp" or "ruby";
    /// <summary>An unqualified call names a method of the enclosing types (and their bases) first.</summary>
    private bool ImplicitThis => language is "java" or "scala" or "ruby" or "cpp";
    /// <summary>An unqualified receiver may be a field of the enclosing types.</summary>
    private bool ImplicitFields => language is "java" or "scala" or "cpp";
    /// <summary>Receivers written as module/namespace paths (<c>util::run()</c>, <c>shop::helper()</c>, <c>Shop::Util.run</c>).</summary>
    private bool QualifiedReceivers => language is "rust" or "cpp" or "c" or "ruby" or "php" or "haskell" or "julia";
    /// <summary>A call of a type's name instantiates it (Python, Go conversions, Scala case classes, Rust tuple structs, C++ temporaries).</summary>
    private bool CallInstantiates => language is "python" or "go" or "scala" or "rust" or "cpp" or "julia";

    /// <summary>The key body of a type declaration of this file (its key without <c>type:</c>).</summary>
    public string? BodyOf(CodeDeclaration declaration) =>
        symbols.Keys.TryGetValue(declaration, out var key) && key.StartsWith("type:", StringComparison.Ordinal) ? key[5..] : null;

    /// <summary>Base types of every type of the file, resolved to key bodies (candidates).</summary>
    public IEnumerable<(string Type, IReadOnlyList<string> Bases)> TypeBases()
    {
        foreach (var declaration in file.Declarations)
        {
            if (declaration.Bases.Count == 0 || BodyOf(declaration) is not { } body) continue;
            var bases = declaration.Bases.SelectMany(b => TypeBodies(b.Name, declaration)).Distinct(StringComparer.Ordinal).ToList();
            if (bases.Count > 0) yield return (body, bases);
        }
    }

    /// <summary>Declared field types of every type of the file, resolved to key bodies (candidates).</summary>
    public IEnumerable<(string Type, string Field, IReadOnlyList<string> Types)> FieldTypes()
    {
        foreach (var (declaration, fields) in file.VariableTypes)
        {
            if (!declaration.IsTypeLike || BodyOf(declaration) is not { } body) continue;
            foreach (var (field, type) in fields)
            {
                var types = TypeBodies(type, declaration).ToList();
                if (types.Count > 0) yield return (body, field, types);
            }
        }
    }

    public List<ResolvedCall> Resolve(ICallTargets targets, Func<string, bool>? accept = null)
    {
        var result = new List<ResolvedCall>();
        foreach (var call in file.Calls.Take(MaxCallsPerFile))
        {
            var from = FromKey(call.Caller);
            switch (call.Form)
            {
                case CallForm.Name:
                    ResolveName(call, from, targets, result, accept);
                    break;
                case CallForm.Member:
                    ResolveMember(call, from, targets, result, accept);
                    break;
                case CallForm.New:
                    foreach (var body in Expand(TypeBodies(call.Name, call.Caller), targets))
                        if (Instantiation(body, call, from, targets, result, accept)) break;
                    break;
            }
        }
        return result;
    }

    private string FromKey(CodeDeclaration? caller)
    {
        for (var current = caller; current is not null; current = current.Parent)
            if (symbols.Keys.TryGetValue(current, out var key)) return key;
        return fallbackFrom;
    }

    private void ResolveName(CallSite call, string from, ICallTargets targets, List<ResolvedCall> result, Func<string, bool>? accept)
    {
        // A method of the enclosing types (innermost first, then inherited): Java, Scala, Ruby, C++.
        if (ImplicitThis)
            foreach (var type in EnclosingTypes(call.Caller))
                if (Method(type, call.Name, call, from, targets, result, accept)) return;
        if (IsJava)
        {
            // ... or statically imported.
            if (file.Bindings.GetValueOrDefault(call.Name) is { Member: { } member } staticImport)
                foreach (var body in targets.MemberPaths(staticImport.Module, member))
                    if (Add("method:" + body, RelationKinds.Calls, call, from, targets, result, accept)) return;
            return;
        }
        // Functions and classes of the enclosing namespaces/modules (innermost first), of the module (Go: package, PHP: namespace,
        // Scala: package), then names bound by imports.
        if (QualifiedReceivers)
            foreach (var scope in ScopePaths(call.Caller))
                if (Callable(Normalize(scope + "." + call.Name), call, from, targets, result, accept)) return;
        if (symbols.Prefix is { } prefix && Callable(Normalize(prefix + "." + call.Name), call, from, targets, result, accept)) return;
        if (file.Bindings.GetValueOrDefault(call.Name) is { Member: { } imported } binding && imported != "default")
        {
            foreach (var body in targets.MemberPaths(binding.Module, imported))
                if (Callable(body, call, from, targets, result, accept)) return;
        }
        // Global functions (C, C++, Ruby; PHP falls back to the global namespace for functions).
        if ((GlobalNames || language == "php") && Callable(Normalize(call.Name), call, from, targets, result, accept)) return;
        // Functions of wildcard imports (Python `from x import *`, Rust `use a::*`, Scala `import a._`) and of sourced shell scripts.
        if (!IsJavaScript)
            foreach (var module in file.WildcardModules)
                foreach (var body in targets.MemberPaths(module, call.Name))
                    if (Callable(body, call, from, targets, result, accept)) return;
    }

    private void ResolveMember(CallSite call, string from, ICallTargets targets, List<ResolvedCall> result, Func<string, bool>? accept)
    {
        var segments = call.Receiver!.Split('.');
        foreach (var type in ReceiverTypes(segments, call.Caller, targets))
            if (Method(type, call.Name, call, from, targets, result, accept)) return;
        foreach (var module in ReceiverModules(call.Receiver!, targets))
            if (Callable(Normalize(module + "." + call.Name), call, from, targets, result, accept)) return;
        if (QualifiedReceivers && segments[0] is not ("this" or "super"))
        {
            // A module/namespace/type path as written, relative to the enclosing scopes, the module, then global.
            var receiver = call.Receiver!;
            var bases = ScopePaths(call.Caller).ToList();
            if (symbols.Prefix is { } modulePrefix) bases.Add(modulePrefix);
            bases.Add("");
            foreach (var scope in bases)
            {
                var path = Normalize(scope.Length == 0 ? receiver : scope + "." + receiver);
                if (Callable(Normalize(path + "." + call.Name), call, from, targets, result, accept)) return;
                if (Method(path, call.Name, call, from, targets, result, accept)) return;
            }
        }
        // CommonJS objects: inside `app.init = function () { this.set(…) }`, this is app (`app.set = function …` of the same module).
        if (call.Receiver == "this" && IsJavaScript && symbols.Prefix is { } prefix
            && CallerFunction(call.Caller) is { Name: var name } && name.LastIndexOf('.') is var dot and > 0)
            Add("function:" + Normalize(prefix + "." + name[..dot] + "." + call.Name), RelationKinds.Calls, call, from, targets, result, accept);
    }

    private static CodeDeclaration? CallerFunction(CodeDeclaration? caller) =>
        caller is { Kind: EntityKinds.Function, Parent: null or { IsNamespace: true } } ? caller : null;

    /// <summary>A function, or a type called like one (Python instantiation, Go conversion).</summary>
    private bool Callable(string body, CallSite call, string from, ICallTargets targets, List<ResolvedCall> result, Func<string, bool>? accept) =>
        Add("function:" + body, RelationKinds.Calls, call, from, targets, result, accept)
        || CallInstantiates && Instantiation(body, call, from, targets, result, accept);

    private bool Instantiation(string body, CallSite call, string from, ICallTargets targets, List<ResolvedCall> result, Func<string, bool>? accept)
    {
        if (!Add("type:" + body, RelationKinds.Uses, call, from, targets, result, accept))
        {
            // The type is declared in another file, its constructor here (C++ `Order::Order() {}`): the file analysis reports the call,
            // the call graph (which skips targets of the file itself) the use of the type.
            return LocalConstructor(body) is { } local && Add(local, RelationKinds.Calls, call, from, targets, result, accept);
        }
        var constructor = language switch
        {
            "python" => "__init__",
            "java" or "scala" or "cpp" => LastSegment(body),
            "ruby" => "initialize",
            "php" => "__construct",
            "go" or "rust" or "c" or "shell" or "julia" or "haskell" => null,
            _ => "constructor",
        };
        if (constructor is not null) Add("constructor:" + body + "." + constructor, RelationKinds.Calls, call, from, targets, result, accept);
        return true;
    }

    /// <summary>The key of a constructor of the type declared in this file (out of line), or null.</summary>
    private string? LocalConstructor(string body)
    {
        var name = language switch { "java" or "scala" or "cpp" => LastSegment(body), "python" => "__init__", "ruby" => "initialize", "php" => "__construct", _ => null };
        var key = name is null ? null : "constructor:" + body + "." + name;
        return key is not null && symbols.EntityKeys.Contains(key) ? key : null;
    }

    /// <summary>The method on the type or, breadth first, on its base types.</summary>
    private bool Method(string type, string name, CallSite call, string from, ICallTargets targets, List<ResolvedCall> result, Func<string, bool>? accept)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var level = new List<string> { type };
        for (var depth = 0; depth <= MaxBaseDepth && level.Count > 0; depth++)
        {
            var next = new List<string>();
            foreach (var current in Expand(level, targets))
            {
                if (!seen.Add(current)) continue;
                var method = Normalize(current + "." + name);
                if (Add("method:" + method, RelationKinds.Calls, call, from, targets, result, accept)) return true;
                if (Add("constructor:" + method, RelationKinds.Calls, call, from, targets, result, accept)) return true; // Python __init__ via super()
                next.AddRange(targets.BasesOf(current));
            }
            level = next;
        }
        return false;
    }

    private bool Add(string key, string kind, CallSite call, string from, ICallTargets targets, List<ResolvedCall> result, Func<string, bool>? accept)
    {
        if (!targets.Exists(key)) return false;
        // Recursion is no dependency; a target the other analysis reports (same file / other file) is resolved all the same.
        if (key != from && (accept is null || accept(key))) result.Add(new ResolvedCall(from, key, kind, call.Line));
        return true; // resolved (possibly by the other analysis, which then reports it)
    }

    // ───────────────────────── receivers ─────────────────────────

    private IEnumerable<string> ReceiverTypes(string[] segments, CodeDeclaration? caller, ICallTargets targets)
    {
        var first = segments[0];
        List<string> types;
        if (first is "this" || IsPython && first is "self" or "cls") types = EnclosingTypes(caller).Take(1).ToList();
        else if (first == "super") types = Expand(EnclosingTypes(caller).Take(1).SelectMany(targets.BasesOf), targets).ToList();
        else
        {
            types = [];
            if (VariableTypeOf(caller, first) is { } declared) types.AddRange(Expand(TypeBodies(declared, caller), targets));
            if (types.Count == 0 && ImplicitFields)
            {
                // A field of an enclosing type (implicit this), else a type name (static call).
                foreach (var type in EnclosingTypes(caller))
                {
                    types.AddRange(Expand(FieldTypesOf(type, first, targets), targets));
                    if (types.Count > 0) break;
                }
            }
            if (types.Count == 0 && first.Length > 0 && char.IsUpper(first[0]) && !file.Bindings.TryGetValue(first, out _) || types.Count == 0 && IsJvm && file.Bindings.ContainsKey(first))
                types.AddRange(Expand(TypeBodies(first, caller), targets));
            if (types.Count == 0 && !IsJvm && file.Bindings.GetValueOrDefault(first) is { Member: { } member } binding && member != "default" && char.IsUpper(member[0]))
                types.AddRange(targets.MemberPaths(binding.Module, member)); // imported class: static method
        }
        for (var i = 1; i < segments.Length && types.Count > 0; i++)
            types = Expand(types.SelectMany(t => FieldTypesOf(t, segments[i], targets)), targets).Distinct(StringComparer.Ordinal).ToList();
        return types.Distinct(StringComparer.Ordinal);
    }

    /// <summary>Modules a receiver names: an imported module (<c>render.JSON()</c>, <c>utils.f()</c>, <c>app.config.load()</c>).</summary>
    private IEnumerable<string> ReceiverModules(string receiver, ICallTargets targets)
    {
        if (IsJvm) yield break;
        // Longest bound prefix: `import app.config` binds "app.config".
        var path = receiver;
        var rest = "";
        while (true)
        {
            if (file.Bindings.GetValueOrDefault(path) is { } binding)
            {
                var module = binding.Member is null ? binding.Module : binding.Member == "default" ? null : binding.Module + "." + binding.Member;
                if (module is not null)
                    foreach (var id in targets.ModuleIds(module)) yield return rest.Length == 0 ? id : id + "." + rest;
                yield break;
            }
            var dot = path.LastIndexOf('.');
            if (dot < 0) yield break;
            rest = rest.Length == 0 ? path[(dot + 1)..] : path[(dot + 1)..] + "." + rest;
            path = path[..dot];
        }
    }

    private string? VariableTypeOf(CodeDeclaration? caller, string name)
    {
        for (var scope = caller; scope is not null; scope = scope.Parent)
        {
            if (scope.IsTypeLike) return null; // fields are reached through this/self (or implicitly in Java)
            if (file.VariableType(scope, name) is { } type) return type;
        }
        return null;
    }

    private IEnumerable<string> FieldTypesOf(string typeBody, string field, ICallTargets targets)
    {
        if (typesByBody.TryGetValue(typeBody, out var local) && file.VariableType(local, field) is { } declared)
        {
            var types = TypeBodies(declared, local).ToList();
            if (types.Count > 0) return types;
        }
        return targets.FieldTypes(typeBody, field);
    }

    /// <summary>
    /// Key bodies of the types enclosing a declaration, innermost first: enclosing type declarations, and the type of a member declared
    /// outside it (Go receivers, out-of-line C++ members, methods of Rust impl blocks), taken from the member's key.
    /// </summary>
    private IEnumerable<string> EnclosingTypes(CodeDeclaration? caller)
    {
        for (var current = caller; current is not null; current = current.Parent)
        {
            if (current.IsTypeLike && BodyOf(current) is { } body) yield return body;
            else if (current.IsCallable && (current.Owner is not null || current.Parent is { IsTransparent: true }) && MemberTypeOf(current) is { } owner)
                yield return owner;
        }
    }

    /// <summary>The type body of a method/constructor key (<c>method:a.order.total</c> → <c>a.order</c>).</summary>
    private string? MemberTypeOf(CodeDeclaration member)
    {
        if (!symbols.Keys.TryGetValue(member, out var key) || !(key.StartsWith("method:", StringComparison.Ordinal) || key.StartsWith("constructor:", StringComparison.Ordinal)))
            return null;
        var body = key[(key.IndexOf(':') + 1)..];
        var dot = body.LastIndexOf('.');
        return dot > 0 ? body[..dot] : null;
    }

    /// <summary>Key bodies of the namespaces/modules and types enclosing a declaration, innermost first (nested scopes of C++, Rust, Ruby).</summary>
    private IEnumerable<string> ScopePaths(CodeDeclaration? caller)
    {
        for (var current = caller; current is not null; current = current.Parent)
        {
            if (current.IsCallable)
            {
                if ((current.Owner is not null || current.Parent is { IsTransparent: true }) && MemberTypeOf(current) is { } owner) yield return owner;
                continue;
            }
            if (symbols.Keys.TryGetValue(current, out var key) && key.IndexOf(':') is var colon and > 0 && key[..colon] is "type" or "namespace")
                yield return key[(colon + 1)..];
        }
    }

    // ───────────────────────── type names ─────────────────────────

    /// <summary>
    /// Candidate key bodies of a type name as written in the file: a type declared in the file, an imported type (also through a module
    /// alias, <c>models.Order</c>, <c>gin.Context</c>), a type of the same package (Java, Go) or of the module (Python, JavaScript).
    /// </summary>
    public IEnumerable<string> TypeBodies(string typeText, CodeDeclaration? scope)
    {
        var name = CleanTypeName(typeText);
        if (name is null) yield break;
        var dot = name.IndexOf('.');
        if (dot > 0)
        {
            var head = name[..dot];
            var rest = name[(dot + 1)..];
            if (file.Bindings.GetValueOrDefault(head) is { } binding)
            {
                var module = binding.Member is null || binding.Member == "default" ? binding.Module : binding.Module + "." + binding.Member;
                yield return Reference(module, rest);
            }
            if (IsJvm)
            {
                // Outer.Inner of the file, or a fully qualified name.
                foreach (var local in LocalTypes(head, scope)) yield return Normalize(BodyOf(local) + "." + rest);
                yield return Normalize(name);
            }
            else if (QualifiedReceivers)
            {
                // shop::model::Order, Shop::Order, Models\Order: relative to the enclosing scopes, the module, then global.
                foreach (var enclosing in ScopePaths(scope)) yield return Normalize(enclosing + "." + name);
                if (symbols.Prefix is { } modulePrefix) yield return Normalize(modulePrefix + "." + name);
                yield return Normalize(name);
            }
            yield break;
        }
        var found = false;
        foreach (var local in LocalTypes(name, scope))
        {
            found = true;
            yield return BodyOf(local)!;
        }
        if (found) yield break;
        if (file.Bindings.GetValueOrDefault(name) is { Member: { } member } imported && member != "default")
        {
            yield return Reference(imported.Module, member);
            yield break;
        }
        // Types nested in the enclosing scopes (C++ namespaces, Ruby modules, Rust inline modules), then the same package/module.
        if (QualifiedReceivers)
            foreach (var enclosing in ScopePaths(scope)) yield return Normalize(enclosing + "." + name);
        if (symbols.Prefix is { } prefix) yield return Normalize(prefix + "." + name); // same package/module
        if (GlobalNames) yield return Normalize(name);
        if (IsJvm || language == "rust")
            foreach (var wildcard in file.WildcardModules) yield return Normalize(wildcard + "." + name);
    }

    /// <summary>Types of this file with the name, those nested in the scope's enclosing types first.</summary>
    private IEnumerable<CodeDeclaration> LocalTypes(string name, CodeDeclaration? scope)
    {
        if (!typesByName.TryGetValue(name, out var candidates)) return [];
        var enclosing = new HashSet<CodeDeclaration>(ReferenceEqualityComparer.Instance);
        for (var current = scope; current is not null; current = current.Parent) enclosing.Add(current);
        return candidates.OrderByDescending(c => c.Parent is not null && enclosing.Contains(c.Parent)).ThenBy(c => c.Parent is null ? 0 : 1);
    }

    /// <summary><c>*Context</c>, <c>List&lt;Owner&gt;</c>, <c>Optional[Repo]</c>, <c>Repo | None</c>, <c>Owner[]</c> → the named type (null for none).</summary>
    internal static string? CleanTypeName(string typeText)
    {
        var text = typeText.Trim().TrimStart('*', '&').Trim();
        if (text.StartsWith("Optional[", StringComparison.Ordinal) && text.EndsWith(']')) text = text[9..^1];
        var union = text.IndexOf('|');
        if (union > 0)
        {
            var parts = text.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Where(p => p is not ("None" or "null" or "undefined")).ToList();
            if (parts.Count != 1) return null;
            text = parts[0];
        }
        var cut = text.IndexOfAny(['<', '[', '(', ' ']);
        if (cut == 0) return null;
        if (cut > 0) text = text[..cut];
        text = text.Trim('"', '\'');
        if (text.Length == 0 || !(char.IsLetter(text[0]) || text[0] == '_')) return null;
        foreach (var c in text)
            if (!(char.IsLetterOrDigit(c) || c is '_' or '.' or '$')) return null;
        return text;
    }

    /// <summary>
    /// A type imported from another module, as <c>module\u0001member</c>: <see cref="Expand"/> turns it into key bodies, following re-exports in the
    /// call graph (an <c>__init__.py</c> that re-exports the class).
    /// </summary>
    private static string Reference(string module, string member) => module + Separator + member;

    private const char Separator = '\u0001';

    /// <summary>Key bodies of type candidates (<see cref="TypeBodies"/>, <see cref="ICallTargets.BasesOf"/>, <see cref="ICallTargets.FieldTypes"/>).</summary>
    internal static IEnumerable<string> Expand(IEnumerable<string> candidates, ICallTargets targets)
    {
        foreach (var candidate in candidates)
        {
            var separator = candidate.IndexOf(Separator);
            if (separator < 0) yield return candidate;
            else foreach (var body in targets.MemberPaths(candidate[..separator], candidate[(separator + 1)..])) yield return body;
        }
    }

    private static string LastSegment(string body)
    {
        var dot = body.LastIndexOf('.');
        return dot >= 0 ? body[(dot + 1)..] : body;
    }

    private static string Normalize(string body) => EntityKey.Normalize(body);
}
