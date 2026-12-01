// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.Core.Knowledge;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContextIndex.Analyzers.CSharp;

/// <summary>ASP.NET Core endpoints: attribute-routed controllers and minimal APIs.</summary>
internal sealed partial class CSharpSemanticExtractor
{
    private static readonly Dictionary<string, string> HttpVerbAttributes = new(StringComparer.Ordinal)
    {
        ["HttpGet"] = "GET", ["HttpPost"] = "POST", ["HttpPut"] = "PUT", ["HttpDelete"] = "DELETE",
        ["HttpPatch"] = "PATCH", ["HttpHead"] = "HEAD", ["HttpOptions"] = "OPTIONS",
    };

    private static readonly Dictionary<string, string?> MinimalApiVerbs = new(StringComparer.Ordinal)
    {
        ["MapGet"] = "GET", ["MapPost"] = "POST", ["MapPut"] = "PUT", ["MapDelete"] = "DELETE", ["MapPatch"] = "PATCH", ["MapMethods"] = null,
    };

    private static readonly IReadOnlySet<string> MinimalApiMethods = new HashSet<string>(MinimalApiVerbs.Keys, StringComparer.Ordinal);

    [GeneratedRegex(@"\[(controller|action|area)\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RouteTokenRegex();

    [GeneratedRegex(@"\{(\**)([^{}:=?*]+)[^{}]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex RouteParameterRegex();

    // ------------------------------------------------------------------ controllers

    private void VisitController(ClassDeclarationSyntax controller, INamedTypeSymbol? symbol)
    {
        var typeName = controller.Identifier.ValueText;
        var controllerToken = typeName.EndsWith("Controller", StringComparison.Ordinal) && typeName.Length > "Controller".Length
            ? typeName[..^"Controller".Length] : typeName;
        var typeFullName = symbol is not null ? CSharpNames.TypeFullName(symbol) : CSharpNames.TypeFullName(controller);
        var area = ClassAttributeArguments(controller, symbol, "Area").FirstOrDefault();
        var prefixes = ClassRoutePrefixes(controller, symbol);

        foreach (var method in controller.Members.OfType<MethodDeclarationSyntax>())
        {
            Guard(method, "action " + method.Identifier.ValueText, () =>
            {
                if (!method.Modifiers.Any(SyntaxKind.PublicKeyword) || method.Modifiers.Any(SyntaxKind.StaticKeyword)) return;
                var attributes = method.AttributeLists.SelectMany(l => l.Attributes).ToList();
                if (attributes.Any(a => AttributeName(a) == "NonAction")) return;
                var routes = ActionRoutes(attributes);
                if (routes.Count == 0) return;
                var actionKey = ownerKeys.TryGetValue(method, out var k) ? k : MemberKeyFor(method);
                if (actionKey is null) return;
                var actionToken = method.Identifier.ValueText.EndsWith("Async", StringComparison.Ordinal) && method.Identifier.ValueText.Length > 5
                    ? method.Identifier.ValueText[..^5] : method.Identifier.ValueText;
                foreach (var (verb, template, attribute) in routes)
                {
                    var certainty = AttributeResolves(attribute) ? fact : guess;
                    foreach (var prefix in template is not null && IsAbsoluteTemplate(template) ? [""] : prefixes)
                    {
                        var route = CombineRoute(prefix, template ?? "", absoluteOverrides: true);
                        route = RouteTokenRegex().Replace(route, m => m.Groups[1].Value.ToLowerInvariant() switch
                        {
                            "controller" => controllerToken,
                            "action" => actionToken,
                            _ => area ?? m.Value,
                        });
                        var endpointKey = AddEndpoint(verb, route, StartLine(method), EndLine(method), certainty,
                            typeFullName + "." + method.Identifier.ValueText, "aspnetcore-controller");
                        AddRelation(actionKey, endpointKey, RelationKinds.Exposes, certainty, StartLine(attribute));
                    }
                }
            });
        }
    }

    /// <summary>(verb, template, attribute) triples for an action, following ASP.NET Core attribute routing rules.</summary>
    private List<(string Verb, string? Template, AttributeSyntax Attribute)> ActionRoutes(List<AttributeSyntax> attributes)
    {
        var result = new List<(string, string?, AttributeSyntax)>();
        var routeAttributes = attributes.Where(a => AttributeName(a) == "Route").ToList();
        var verbsWithoutTemplate = new List<(string Verb, AttributeSyntax Attribute)>();
        foreach (var attribute in attributes)
        {
            var name = AttributeName(attribute);
            if (HttpVerbAttributes.TryGetValue(name, out var verb))
            {
                var template = AttributeTemplate(attribute, "template");
                if (template is not null) result.Add((verb, template, attribute));
                else verbsWithoutTemplate.Add((verb, attribute));
            }
            else if (name == "AcceptVerbs")
            {
                var verbs = attribute.ArgumentList?.Arguments
                    .Where(a => a.NameEquals is null && a.NameColon is null)
                    .Select(a => ConstantString(a.Expression)).OfType<string>().Select(v => v.ToUpperInvariant()).ToList() ?? [];
                var template = attribute.ArgumentList?.Arguments
                    .Where(a => a.NameEquals?.Name.Identifier.ValueText == "Route").Select(a => ConstantString(a.Expression)).FirstOrDefault();
                foreach (var v in verbs)
                {
                    if (template is not null) result.Add((v, template, attribute));
                    else verbsWithoutTemplate.Add((v, attribute));
                }
            }
        }
        foreach (var (verb, attribute) in verbsWithoutTemplate)
        {
            if (routeAttributes.Count == 0) result.Add((verb, null, attribute));
            foreach (var route in routeAttributes)
                result.Add((verb, AttributeTemplate(route, "template") ?? "", attribute));
        }
        if (verbsWithoutTemplate.Count == 0 && result.Count == 0)
        {
            foreach (var route in routeAttributes)
                result.Add(("ANY", AttributeTemplate(route, "template") ?? "", route));
        }
        return result;
    }

    private string? AttributeTemplate(AttributeSyntax attribute, string parameterName)
    {
        if (attribute.ArgumentList is null) return null;
        foreach (var argument in attribute.ArgumentList.Arguments)
        {
            if (argument.NameEquals is not null) continue;
            if (argument.NameColon is not null && argument.NameColon.Name.Identifier.ValueText != parameterName) continue;
            return ConstantString(argument.Expression);
        }
        return null;
    }

    private bool AttributeResolves(AttributeSyntax attribute) =>
        model!.GetSymbolInfo(attribute, cancellationToken).Symbol is IMethodSymbol { ContainingType.TypeKind: not TypeKind.Error };

    private List<string> ClassRoutePrefixes(ClassDeclarationSyntax controller, INamedTypeSymbol? symbol)
    {
        var routes = ClassAttributeArguments(controller, symbol, "Route");
        for (var baseType = symbol?.BaseType; routes.Count == 0 && baseType is not null; baseType = baseType.BaseType)
        {
            foreach (var reference in baseType.DeclaringSyntaxReferences)
            {
                if (reference.GetSyntax(cancellationToken) is not ClassDeclarationSyntax baseDecl) continue;
                routes.AddRange(baseDecl.AttributeLists.SelectMany(l => l.Attributes)
                    .Where(a => AttributeName(a) == "Route")
                    .Select(a => LiteralArgument(a)).OfType<string>());
            }
            if (routes.Count > 0) break;
            routes.AddRange(baseType.GetAttributes()
                .Where(a => a.AttributeClass?.Name == "RouteAttribute" && a.ConstructorArguments.Length > 0)
                .Select(a => a.ConstructorArguments[0].Value as string).OfType<string>());
        }
        return routes.Count == 0 ? [""] : routes;
    }

    /// <summary>First string arguments of the named attribute on all parts of a class.</summary>
    private List<string> ClassAttributeArguments(ClassDeclarationSyntax type, INamedTypeSymbol? symbol, string attributeName)
    {
        var parts = symbol?.DeclaringSyntaxReferences.Select(r => r.GetSyntax(cancellationToken)).OfType<ClassDeclarationSyntax>().ToList()
            ?? [];
        if (parts.Count == 0) parts.Add(type);
        var result = new List<string>();
        foreach (var part in parts)
        {
            foreach (var attribute in part.AttributeLists.SelectMany(l => l.Attributes).Where(a => AttributeName(a) == attributeName))
            {
                var value = part.SyntaxTree == tree ? AttributeTemplate(attribute, "template") : LiteralArgument(attribute);
                if (value is not null) result.Add(value);
            }
        }
        return result;
    }

    private static string? LiteralArgument(AttributeSyntax attribute) =>
        attribute.ArgumentList?.Arguments.FirstOrDefault(a => a.NameEquals is null)?.Expression is LiteralExpressionSyntax literal
        && literal.IsKind(SyntaxKind.StringLiteralExpression) ? literal.Token.ValueText : null;

    private static bool IsAbsoluteTemplate(string template) =>
        template.StartsWith('/') || template.StartsWith("~/", StringComparison.Ordinal);

    internal static string CombineRoute(string prefix, string template, bool absoluteOverrides)
    {
        template = template.Trim();
        if (absoluteOverrides && IsAbsoluteTemplate(template)) return "/" + template.TrimStart('~').Trim('/');
        var parts = new[] { prefix.Trim().TrimStart('~').Trim('/'), template.TrimStart('~').Trim('/') }.Where(p => p.Length > 0);
        return "/" + string.Join('/', parts);
    }

    /// <summary>Route used in endpoint keys: parameter constraints, defaults and optional markers are removed
    /// (<c>{id:int}</c> → <c>{id}</c>) so code and documentation agree.</summary>
    internal static string KeyRoute(string route) => RouteParameterRegex().Replace(route, m => "{" + m.Groups[1].Value + m.Groups[2].Value.Trim() + "}");

    private string AddEndpoint(string verb, string route, int startLine, int endLine, Certainty certainty, string handler, string framework)
    {
        verb = verb.ToUpperInvariant();
        var key = EntityKey.Endpoint(verb, KeyRoute(route));
        AddEntity(new ExtractedEntity
        {
            Key = key,
            Kind = EntityKinds.Endpoint,
            Name = verb + " " + route,
            QualifiedName = verb + " " + route,
            StartLine = startLine,
            EndLine = endLine,
            Certainty = certainty,
            Properties = Props(("httpMethod", verb), ("route", route), ("handler", handler), ("framework", framework)),
        });
        return key;
    }

    // ------------------------------------------------------------------ minimal APIs

    private void VisitMinimalApi(InvocationExpressionSyntax invocation, string name, string owner)
    {
        var arguments = invocation.ArgumentList.Arguments;
        if (arguments.Count < 2) return;
        var patternArgument = arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == "pattern") ?? arguments[0];
        var pattern = ConstantString(patternArgument.Expression);
        if (pattern is null) return;
        var handlerArgument = arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText is "handler" or "requestDelegate") ?? arguments[^1];

        IReadOnlyList<string> verbs = MinimalApiVerbs[name] is { } verb ? [verb] : HttpMethodsFrom(arguments.Count > 2 ? arguments[1].Expression : null);
        if (verbs.Count == 0) verbs = ["ANY"];

        var prefixKnown = true;
        var prefix = GroupPrefix(Receiver(invocation), 0, ref prefixKnown);
        var route = CombineRoute(prefix, pattern, absoluteOverrides: false);
        var resolved = model!.GetSymbolInfo(invocation, cancellationToken).Symbol is IMethodSymbol { ContainingType.TypeKind: not TypeKind.Error };
        var certainty = resolved && prefixKnown ? fact : guess;
        var line = StartLine(invocation);

        var (handlerName, handlerTargets) = ResolveHandler(handlerArgument.Expression);
        foreach (var v in verbs)
        {
            var endpointKey = AddEndpoint(v, route, line, EndLine(invocation), certainty, handlerName, "aspnetcore-minimal-api");
            AddRelation(owner, endpointKey, RelationKinds.Exposes, certainty, line);
            foreach (var (method, methodCertainty, methodLine) in handlerTargets)
            {
                if (CSharpNames.MemberKey(method) is { } handlerKey)
                    AddRelation(endpointKey, handlerKey, RelationKinds.Calls, methodCertainty, methodLine);
            }
        }
    }

    private (string Name, List<(IMethodSymbol Method, Certainty Certainty, int Line)> Targets) ResolveHandler(ExpressionSyntax expression)
    {
        var targets = new List<(IMethodSymbol, Certainty, int)>();
        switch (expression)
        {
            case AnonymousFunctionExpressionSyntax lambda:
                foreach (var inner in lambda.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (model!.GetSymbolInfo(inner, cancellationToken).Symbol is IMethodSymbol m && IsSourceMethod(m, out var target))
                        targets.Add((target, fact, StartLine(inner)));
                }
                return ("lambda", targets);
            case IdentifierNameSyntax or MemberAccessExpressionSyntax or GenericNameSyntax:
            {
                var info = model!.GetSymbolInfo(expression, cancellationToken);
                var method = info.Symbol as IMethodSymbol ?? info.CandidateSymbols.OfType<IMethodSymbol>().FirstOrDefault();
                if (method is null) return (CSharpNames.Flatten(expression), targets);
                var display = (method.ContainingType is { } t ? CSharpNames.TypeFullName(t) + "." : "") + method.Name;
                // A method group delegate argument (MapGet(string, Delegate)) is often reported as a candidate only;
                // it is still unambiguous when the group contains exactly one method.
                var unambiguous = info.Symbol is not null
                    || (info.CandidateSymbols.Length == 1 && model.GetMemberGroup(expression, cancellationToken).Length == 1);
                if (IsSourceMethod(method, out var target))
                    targets.Add((target, unambiguous ? fact : guess, StartLine(expression)));
                return (display, targets);
            }
            default:
                return (CSharpNames.Flatten(expression), targets);
        }
    }

    private static bool IsSourceMethod(IMethodSymbol method, out IMethodSymbol target)
    {
        target = (method.ReducedFrom ?? method).OriginalDefinition;
        return target.MethodKind is MethodKind.Ordinary or MethodKind.ExplicitInterfaceImplementation && CSharpNames.IsSourceSymbol(target);
    }

    private List<string> HttpMethodsFrom(ExpressionSyntax? expression)
    {
        var result = new List<string>();
        if (expression is null) return result;
        IEnumerable<ExpressionSyntax> items = expression switch
        {
            ImplicitArrayCreationExpressionSyntax a => a.Initializer.Expressions,
            ArrayCreationExpressionSyntax { Initializer: { } init } => init.Expressions,
            CollectionExpressionSyntax c => c.Elements.OfType<ExpressionElementSyntax>().Select(e => e.Expression),
            BaseObjectCreationExpressionSyntax { Initializer: { } init } => init.Expressions,
            _ => [],
        };
        foreach (var item in items)
        {
            var text = ConstantString(item) ?? (item is MemberAccessExpressionSyntax m ? m.Name.Identifier.ValueText : null);
            if (!string.IsNullOrWhiteSpace(text)) result.Add(text.Trim().ToUpperInvariant());
        }
        return result;
    }

    /// <summary>Route prefix contributed by <c>MapGroup</c> calls on the receiver (fluent chain or local variable).</summary>
    private string GroupPrefix(ExpressionSyntax? receiver, int depth, ref bool known)
    {
        if (receiver is null || depth > 12) return "";
        switch (receiver)
        {
            case ParenthesizedExpressionSyntax parenthesized:
                return GroupPrefix(parenthesized.Expression, depth + 1, ref known);
            case InvocationExpressionSyntax invocation:
            {
                var outer = GroupPrefix(Receiver(invocation), depth + 1, ref known);
                if (InvokedName(invocation) != "MapGroup") return outer;
                var argument = invocation.ArgumentList.Arguments.FirstOrDefault();
                var prefix = ConstantString(argument?.Expression);
                if (prefix is null) { known = false; return outer; }
                return CombineRoute(outer, prefix, absoluteOverrides: false);
            }
            case IdentifierNameSyntax identifier:
                return LocalInitializer(identifier) is { } initializer ? GroupPrefix(initializer, depth + 1, ref known) : "";
            default:
                return "";
        }
    }

    private ExpressionSyntax? LocalInitializer(IdentifierNameSyntax identifier)
    {
        if (model?.GetSymbolInfo(identifier, cancellationToken).Symbol is ILocalSymbol local)
        {
            foreach (var reference in local.DeclaringSyntaxReferences)
            {
                if (reference.GetSyntax(cancellationToken) is VariableDeclaratorSyntax { Initializer.Value: { } value }) return value;
            }
            return null;
        }
        var scope = identifier.Ancestors().FirstOrDefault(a => a is MemberDeclarationSyntax and not GlobalStatementSyntax) ?? identifier.SyntaxTree.GetRoot(cancellationToken);
        return scope.DescendantNodes().OfType<VariableDeclaratorSyntax>()
            .Where(v => v.Identifier.ValueText == identifier.Identifier.ValueText && v.SpanStart < identifier.SpanStart)
            .LastOrDefault()?.Initializer?.Value;
    }
}
