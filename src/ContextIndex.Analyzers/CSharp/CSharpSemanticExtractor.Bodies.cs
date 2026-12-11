// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContextIndex.Analyzers.CSharp;

internal sealed partial class CSharpSemanticExtractor
{
    private readonly Dictionary<SyntaxNode, INamedTypeSymbol?> enclosingTypes = [];

    private void VisitInvocation(InvocationExpressionSyntax invocation)
    {
        var owner = OwnerKey(invocation);
        var line = StartLine(invocation);
        var info = model!.GetSymbolInfo(invocation, cancellationToken);
        if (info.Symbol is IMethodSymbol method)
        {
            AddCall(owner, method, line);
            foreach (var argument in method.TypeArguments) AddTypeUses(owner, argument, line, EnclosingType(invocation));
        }

        var name = InvokedName(invocation);
        if (name is null) return;
        if (MinimalApiMethods.Contains(name)) VisitMinimalApi(invocation, name, owner);
        else if (name == "ToTable") VisitToTable(invocation);
        if (IsSqlMethod(name)) VisitSqlInvocation(invocation, name, owner);
    }

    private void VisitObjectCreation(BaseObjectCreationExpressionSyntax creation)
    {
        var owner = OwnerKey(creation);
        var line = StartLine(creation);
        var type = TypeOf(creation);
        AddTypeUses(owner, type, line, EnclosingType(creation));
        if (model!.GetSymbolInfo(creation, cancellationToken).Symbol is IMethodSymbol { IsImplicitlyDeclared: false } constructor)
            AddCall(owner, constructor, line);

        var typeName = type is { TypeKind: not TypeKind.Error } ? type.Name
            : creation is ObjectCreationExpressionSyntax explicitCreation ? CSharpNames.SimpleTypeName(explicitCreation.Type) : null;
        if (typeName is not null && SqlCommandTypes.Contains(typeName) && creation.ArgumentList is { Arguments.Count: > 0 } arguments)
            ScanSqlArguments(arguments.Arguments, owner, typeName);
    }

    private void VisitAssignment(AssignmentExpressionSyntax assignment)
    {
        if (!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)) return;
        var target = assignment.Left switch
        {
            MemberAccessExpressionSyntax m => m.Name.Identifier.ValueText,
            IdentifierNameSyntax i => i.Identifier.ValueText,
            _ => null,
        };
        if (target != "CommandText") return;
        var sql = SqlText(assignment.Right);
        if (sql is not null) ScanSql(sql, OwnerKey(assignment), StartLine(assignment.Right), "CommandText");
    }

    private void AddCall(string owner, IMethodSymbol method, int line)
    {
        var target = (method.ReducedFrom ?? method).OriginalDefinition;
        if (target.MethodKind is not (MethodKind.Ordinary or MethodKind.Constructor or MethodKind.ExplicitInterfaceImplementation
            or MethodKind.UserDefinedOperator or MethodKind.Conversion)) return;
        if (!CSharpNames.IsSourceSymbol(target)) return;
        if (CSharpNames.MemberKey(target) is { } key) AddRelation(owner, key, RelationKinds.Calls, fact, line);
    }

    private INamedTypeSymbol? EnclosingType(SyntaxNode node)
    {
        var type = node.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault();
        if (type is null) return null;
        if (!enclosingTypes.TryGetValue(type, out var symbol))
        {
            symbol = Declared(type) as INamedTypeSymbol;
            enclosingTypes[type] = symbol;
        }
        return symbol;
    }

    // ------------------------------------------------------------------ roles

    private static readonly HashSet<string> TestMethodAttributes = new(StringComparer.Ordinal)
    { "Fact", "Theory", "Test", "TestMethod", "DataTestMethod", "TestCase", "TestCaseSource", "SkippableFact", "SkippableTheory" };

    private string? ClassifyRole(BaseTypeDeclarationSyntax type, INamedTypeSymbol? symbol)
    {
        if (type is EnumDeclarationSyntax) return null;
        var name = type.Identifier.ValueText;
        var attributes = AttributeNames(type, symbol);
        var bases = BaseClassNames(type, symbol);
        var interfaces = InterfaceNames(type, symbol);

        if (attributes.Contains("TestClass") || attributes.Contains("TestFixture")
            || (type is TypeDeclarationSyntax td && td.Members.OfType<MethodDeclarationSyntax>()
                .Any(m => m.AttributeLists.SelectMany(l => l.Attributes).Any(a => TestMethodAttributes.Contains(AttributeName(a))))))
            return "test";
        if (type is ClassDeclarationSyntax && IsControllerClass(type, symbol, attributes, bases)) return "controller";
        if (bases.Any(b => b.EndsWith("DbContext", StringComparison.Ordinal))) return "dbcontext";
        if (bases.Contains("BackgroundService") || interfaces.Contains("IHostedService") || interfaces.Contains("IHostedLifecycleService")) return "hosted-service";
        if (name.EndsWith("Middleware", StringComparison.Ordinal) || interfaces.Contains("IMiddleware") || HasMiddlewareInvoke(type)) return "middleware";
        if (name.EndsWith("Repository", StringComparison.Ordinal) || interfaces.Any(i => i.EndsWith("Repository", StringComparison.Ordinal))) return "repository";
        if (name.EndsWith("Service", StringComparison.Ordinal)
            || interfaces.Any(i => i.EndsWith("Service", StringComparison.Ordinal) && i is not "IHostedService" and not "IServiceProvider")) return "service";
        if (name.EndsWith("Options", StringComparison.Ordinal) || name.EndsWith("Settings", StringComparison.Ordinal)) return "options";
        if (attributes.Contains("Table") || (symbol is not null && facts.IsEntity(symbol))) return "entity";
        return null;
    }

    private static bool IsControllerClass(BaseTypeDeclarationSyntax type, INamedTypeSymbol? symbol, HashSet<string> attributes, List<string> bases)
    {
        if (attributes.Contains("NonController")) return false;
        if (type.Modifiers.Any(SyntaxKind.AbstractKeyword) || type.Modifiers.Any(SyntaxKind.StaticKeyword)) return false;
        if (symbol is { IsAbstract: true } or { IsStatic: true }) return false;
        if (attributes.Contains("ApiController") || attributes.Contains("Controller")) return true;
        if (bases.Contains("ControllerBase") || bases.Contains("Controller")) return true;
        return type.Identifier.ValueText.EndsWith("Controller", StringComparison.Ordinal)
            && (attributes.Contains("Route") || type is ClassDeclarationSyntax { BaseList: not null });
    }

    private static bool HasMiddlewareInvoke(BaseTypeDeclarationSyntax type) =>
        type is TypeDeclarationSyntax td && td.Members.OfType<MethodDeclarationSyntax>().Any(m =>
            m.Identifier.ValueText is "Invoke" or "InvokeAsync"
            && m.ParameterList.Parameters.FirstOrDefault()?.Type is { } t && CSharpNames.SimpleTypeName(t) == "HttpContext");

    internal static string AttributeName(AttributeSyntax attribute)
    {
        var name = CSharpNames.SimpleTypeName(attribute.Name);
        return name.Length > "Attribute".Length && name.EndsWith("Attribute", StringComparison.Ordinal) ? name[..^"Attribute".Length] : name;
    }

    /// <summary>Attribute names (without "Attribute" suffix) on all declaration parts of the type and on its base classes.</summary>
    private static HashSet<string> AttributeNames(BaseTypeDeclarationSyntax type, INamedTypeSymbol? symbol)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in type.AttributeLists.SelectMany(l => l.Attributes)) names.Add(AttributeName(a));
        if (symbol is null) return names;
        foreach (var reference in symbol.DeclaringSyntaxReferences)
        {
            if (reference.GetSyntax() is BaseTypeDeclarationSyntax part)
                foreach (var a in part.AttributeLists.SelectMany(l => l.Attributes)) names.Add(AttributeName(a));
        }
        for (var t = symbol.BaseType; t is not null; t = t.BaseType)
        {
            foreach (var attribute in t.GetAttributes())
            {
                var n = attribute.AttributeClass?.Name;
                if (string.IsNullOrEmpty(n)) continue;
                if (n is "ApiControllerAttribute" or "ApiController") names.Add("ApiController");
            }
        }
        return names;
    }

    private static List<string> BaseClassNames(BaseTypeDeclarationSyntax type, INamedTypeSymbol? symbol)
    {
        var names = new List<string>();
        for (var t = symbol?.BaseType; t is not null; t = t.BaseType)
        {
            if (t.SpecialType == SpecialType.System_Object) break;
            names.Add(t.Name);
        }
        if (names.Count == 0 && type is ClassDeclarationSyntax or RecordDeclarationSyntax && type.BaseList?.Types.FirstOrDefault() is { } first)
        {
            var simple = CSharpNames.SimpleTypeName(first.Type);
            if (!(simple.Length > 1 && simple[0] == 'I' && char.IsUpper(simple[1]))) names.Add(simple);
        }
        return names;
    }

    private static HashSet<string> InterfaceNames(BaseTypeDeclarationSyntax type, INamedTypeSymbol? symbol)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (symbol is not null)
            foreach (var i in symbol.AllInterfaces) names.Add(i.Name);
        if (type.BaseList is not null)
        {
            foreach (var b in type.BaseList.Types)
            {
                var simple = CSharpNames.SimpleTypeName(b.Type);
                if (simple.Length > 1 && simple[0] == 'I' && char.IsUpper(simple[1])) names.Add(simple);
            }
        }
        return names;
    }

    private static bool IsDbContext(INamedTypeSymbol? symbol, BaseTypeDeclarationSyntax type) =>
        BaseClassNames(type, symbol).Any(b => b.EndsWith("DbContext", StringComparison.Ordinal));
}
