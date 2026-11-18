using ContextIndex.Core.Knowledge;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContextIndex.Analyzers.CSharp;

/// <summary>An explicit or conventional table mapping of an entity type.</summary>
internal sealed record TableMapping(string Name, string? Schema, string Source)
{
    /// <summary>Ordering key (file path + position) so conflicting mappings resolve the same way on every run.</summary>
    public string Order { get; init; } = "";

    public string QualifiedName => string.IsNullOrWhiteSpace(Schema) ? Name : Schema + "." + Name;
}

/// <summary>Corpus-wide facts collected before per-file extraction (EF Core mappings live in other files than DbSets).</summary>
internal sealed class CorpusFacts
{
    private readonly object gate = new();
    private readonly Dictionary<INamedTypeSymbol, TableMapping> fluentTables = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<INamedTypeSymbol, TableMapping> attributeTables = new(SymbolEqualityComparer.Default);
    private readonly HashSet<INamedTypeSymbol> entityTypes = new(SymbolEqualityComparer.Default);

    /// <summary>Declared type names of the corpus; only built for the syntax-only fallback.</summary>
    public SyntaxTypeIndex? DeclaredTypes { get; init; }

    public void AddFluentTable(INamedTypeSymbol type, TableMapping mapping)
    {
        lock (gate)
        {
            var key = (INamedTypeSymbol)type.OriginalDefinition;
            if (!fluentTables.TryGetValue(key, out var existing) || string.CompareOrdinal(mapping.Order, existing.Order) < 0)
                fluentTables[key] = mapping;
            entityTypes.Add(key);
        }
    }

    public void AddAttributeTable(INamedTypeSymbol type, TableMapping mapping)
    {
        lock (gate)
        {
            var key = (INamedTypeSymbol)type.OriginalDefinition;
            if (!attributeTables.TryGetValue(key, out var existing) || string.CompareOrdinal(mapping.Order, existing.Order) < 0)
                attributeTables[key] = mapping;
            entityTypes.Add(key);
        }
    }

    public void AddEntity(INamedTypeSymbol type)
    {
        lock (gate) entityTypes.Add((INamedTypeSymbol)type.OriginalDefinition);
    }

    public bool IsEntity(INamedTypeSymbol type)
    {
        lock (gate) return entityTypes.Contains(type.OriginalDefinition);
    }

    /// <summary>Fluent mapping wins over [Table] (EF Core precedence).</summary>
    public TableMapping? ExplicitTable(INamedTypeSymbol type)
    {
        lock (gate)
        {
            var key = (INamedTypeSymbol)type.OriginalDefinition;
            return fluentTables.TryGetValue(key, out var fluent) ? fluent : attributeTables.TryGetValue(key, out var attr) ? attr : null;
        }
    }
}

/// <summary>EF Core: DbSet/ToTable/[Table] mappings from entity types to tables.</summary>
internal sealed partial class CSharpSemanticExtractor
{
    /// <summary>Pre-pass over one tree collecting explicit table mappings and entity types.</summary>
    public static void CollectCorpusFacts(SyntaxTree tree, SemanticModel model, CorpusFacts facts, CancellationToken cancellationToken)
    {
        var root = tree.GetCompilationUnitRoot(cancellationToken);
        foreach (var node in root.DescendantNodes())
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                switch (node)
                {
                    case InvocationExpressionSyntax invocation when InvokedName(invocation) == "ToTable":
                        if (ResolveEfEntityType(invocation, model, cancellationToken) is { } entity && ToTableMapping(invocation, model, cancellationToken) is { } mapping)
                            facts.AddFluentTable(entity, mapping with { Order = OrderKey(tree, invocation) });
                        break;
                    case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: GenericNameSyntax { Identifier.ValueText: "Entity", TypeArgumentList.Arguments.Count: 1 } generic } }:
                        if (model.GetTypeInfo(generic.TypeArgumentList.Arguments[0], cancellationToken).Type is INamedTypeSymbol { TypeKind: not TypeKind.Error } e)
                            facts.AddEntity(e);
                        break;
                    case TypeDeclarationSyntax type when type is ClassDeclarationSyntax or RecordDeclarationSyntax:
                        if (model.GetDeclaredSymbol(type, cancellationToken) is { } symbol)
                        {
                            if (TableAttributeMapping(type, model, cancellationToken) is { } tableMapping)
                                facts.AddAttributeTable(symbol, tableMapping with { Order = OrderKey(tree, type) });
                            if (type is ClassDeclarationSyntax classDecl)
                                foreach (var configured in EntityTypeConfigurationTargets(classDecl, model, cancellationToken)) facts.AddEntity(configured);
                        }
                        break;
                    case PropertyDeclarationSyntax property when DbSetElementType(property.Type) is { } elementSyntax:
                        if (model.GetTypeInfo(elementSyntax, cancellationToken).Type is INamedTypeSymbol { TypeKind: not TypeKind.Error } element)
                            facts.AddEntity(element);
                        break;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Best effort: a single unresolvable construct must not abort the pre-pass.
            }
        }
    }

    private static string OrderKey(SyntaxTree tree, SyntaxNode node) =>
        tree.FilePath + ":" + node.SpanStart.ToString("D10", System.Globalization.CultureInfo.InvariantCulture);

    private void VisitTableAttribute(BaseTypeDeclarationSyntax type, string typeKey)
    {
        if (type is not ClassDeclarationSyntax and not RecordDeclarationSyntax || model is null) return;
        var attribute = type.AttributeLists.SelectMany(l => l.Attributes).FirstOrDefault(a => AttributeName(a) == "Table");
        if (attribute is null) return;
        var mapping = TableAttributeMapping(type, model, cancellationToken);
        if (mapping is null) return;
        AddRelation(typeKey, EntityKey.Table(mapping.QualifiedName), RelationKinds.MapsTo, fact, StartLine(attribute),
            Props(("source", "attribute"), ("table", mapping.QualifiedName)));
    }

    private void VisitDbContext(ClassDeclarationSyntax dbContext)
    {
        foreach (var property in dbContext.Members.OfType<PropertyDeclarationSyntax>())
        {
            Guard(property, "DbSet " + property.Identifier.ValueText, () =>
            {
                if (DbSetElementType(property.Type) is not { } elementSyntax) return;
                var element = model!.GetTypeInfo(elementSyntax, cancellationToken).Type as INamedTypeSymbol;
                var resolved = element is { TypeKind: not TypeKind.Error };
                var entityKey = resolved ? CSharpNames.TypeKey(element!) : EntityKey.Type(CSharpNames.WrittenTypeName(elementSyntax));
                var explicitMapping = resolved ? facts.ExplicitTable(element!) : null;
                var mapping = explicitMapping ?? new TableMapping(property.Identifier.ValueText, null, "convention");
                var certainty = explicitMapping is not null ? fact : guess;
                AddRelation(entityKey, EntityKey.Table(mapping.QualifiedName), RelationKinds.MapsTo, certainty, StartLine(property),
                    Props(("source", mapping.Source), ("dbSet", property.Identifier.ValueText), ("table", mapping.QualifiedName)));
            });
        }
    }

    private void VisitToTable(InvocationExpressionSyntax invocation)
    {
        if (ResolveEfEntityType(invocation, model!, cancellationToken) is not { } entity) return;
        if (ToTableMapping(invocation, model!, cancellationToken) is not { } mapping) return;
        AddRelation(CSharpNames.TypeKey(entity), EntityKey.Table(mapping.QualifiedName), RelationKinds.MapsTo, fact, StartLine(invocation),
            Props(("source", mapping.Source), ("table", mapping.QualifiedName)));
    }

    /// <summary>Element type syntax of <c>DbSet&lt;T&gt;</c> (also nullable/qualified), else null.</summary>
    private static TypeSyntax? DbSetElementType(TypeSyntax type)
    {
        while (true)
        {
            switch (type)
            {
                case NullableTypeSyntax n: type = n.ElementType; continue;
                case QualifiedNameSyntax q: type = q.Right; continue;
                case AliasQualifiedNameSyntax a: type = a.Name; continue;
                case GenericNameSyntax { Identifier.ValueText: "DbSet", TypeArgumentList.Arguments.Count: 1 } g: return g.TypeArgumentList.Arguments[0];
                default: return null;
            }
        }
    }

    private static TableMapping? TableAttributeMapping(BaseTypeDeclarationSyntax type, SemanticModel model, CancellationToken cancellationToken)
    {
        var attribute = type.AttributeLists.SelectMany(l => l.Attributes).FirstOrDefault(a => AttributeName(a) == "Table");
        if (attribute?.ArgumentList is null) return null;
        string? name = null, schema = null;
        foreach (var argument in attribute.ArgumentList.Arguments)
        {
            var value = Constant(argument.Expression, model, cancellationToken);
            if (argument.NameEquals?.Name.Identifier.ValueText == "Schema") schema = value;
            else if (argument.NameEquals is null && name is null) name = value;
        }
        return string.IsNullOrWhiteSpace(name) ? null : new TableMapping(name, schema, "attribute");
    }

    private static TableMapping? ToTableMapping(InvocationExpressionSyntax invocation, SemanticModel model, CancellationToken cancellationToken)
    {
        string? name = null, schema = null;
        var position = 0;
        foreach (var argument in invocation.ArgumentList.Arguments)
        {
            var label = argument.NameColon?.Name.Identifier.ValueText;
            var value = Constant(argument.Expression, model, cancellationToken);
            if (label == "name" || (label is null && position == 0)) name = value;
            else if (label == "schema" || (label is null && position == 1)) schema = value;
            position++;
        }
        return string.IsNullOrWhiteSpace(name) ? null : new TableMapping(name, schema, "fluent");
    }

    private static string? Constant(ExpressionSyntax expression, SemanticModel model, CancellationToken cancellationToken)
    {
        if (expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression)) return literal.Token.ValueText;
        var value = model.GetConstantValue(expression, cancellationToken);
        return value.HasValue ? value.Value as string : null;
    }

    /// <summary>
    /// Entity type configured by a <c>ToTable</c> call: <c>modelBuilder.Entity&lt;T&gt;()...ToTable()</c>,
    /// <c>Entity&lt;T&gt;(b =&gt; b.ToTable())</c>, an <c>EntityTypeBuilder&lt;T&gt;</c> variable/parameter, or
    /// <c>IEntityTypeConfiguration&lt;T&gt;.Configure</c>.
    /// </summary>
    private static INamedTypeSymbol? ResolveEfEntityType(InvocationExpressionSyntax toTable, SemanticModel model, CancellationToken cancellationToken)
    {
        var expression = Receiver(toTable);
        for (var depth = 0; expression is not null && depth < 16; depth++)
        {
            if (expression is InvocationExpressionSyntax inner)
            {
                if (EntityGenericArgument(inner) is { } typeArgument) return SourceNamedType(typeArgument, model, cancellationToken);
                expression = Receiver(inner);
                continue;
            }
            if (expression is IdentifierNameSyntax identifier)
            {
                var type = model.GetTypeInfo(identifier, cancellationToken).Type as INamedTypeSymbol;
                if (type is { Name: "EntityTypeBuilder" or "OwnedNavigationBuilder", TypeArguments.Length: >= 1 }
                    && type.TypeArguments[^1] is INamedTypeSymbol { TypeKind: not TypeKind.Error } fromBuilder)
                    return fromBuilder;
                var symbol = model.GetSymbolInfo(identifier, cancellationToken).Symbol;
                var declared = symbol?.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellationToken);
                if (declared is ParameterSyntax { Type: { } parameterType } && BuilderGenericArgument(parameterType) is { } builderArgument)
                    return SourceNamedType(builderArgument, model, cancellationToken);
            }
            break;
        }

        foreach (var ancestor in toTable.Ancestors())
        {
            if (ancestor is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax outer } && EntityGenericArgument(outer) is { } lambdaEntity)
                return SourceNamedType(lambdaEntity, model, cancellationToken);
            if (ancestor is MethodDeclarationSyntax { Identifier.ValueText: "Configure" } configure
                && configure.Parent is ClassDeclarationSyntax configurationClass)
            {
                if (configure.ParameterList.Parameters.FirstOrDefault()?.Type is { } builderType && BuilderGenericArgument(builderType) is { } configured)
                    return SourceNamedType(configured, model, cancellationToken);
                return EntityTypeConfigurationTargets(configurationClass, model, cancellationToken).FirstOrDefault();
            }
        }
        return null;
    }

    private static TypeSyntax? EntityGenericArgument(InvocationExpressionSyntax invocation) =>
        invocation.Expression switch
        {
            MemberAccessExpressionSyntax { Name: GenericNameSyntax { Identifier.ValueText: "Entity" or "OwnsOne" or "OwnsMany", TypeArgumentList.Arguments.Count: 1 } g } => g.TypeArgumentList.Arguments[0],
            GenericNameSyntax { Identifier.ValueText: "Entity", TypeArgumentList.Arguments.Count: 1 } g => g.TypeArgumentList.Arguments[0],
            _ => null,
        };

    private static TypeSyntax? BuilderGenericArgument(TypeSyntax type) => type switch
    {
        QualifiedNameSyntax q => BuilderGenericArgument(q.Right),
        GenericNameSyntax { Identifier.ValueText: "EntityTypeBuilder", TypeArgumentList.Arguments.Count: 1 } g => g.TypeArgumentList.Arguments[0],
        _ => null,
    };

    private static INamedTypeSymbol? SourceNamedType(TypeSyntax syntax, SemanticModel model, CancellationToken cancellationToken) =>
        model.GetTypeInfo(syntax, cancellationToken).Type is INamedTypeSymbol { TypeKind: not TypeKind.Error } type ? type : null;

    private static IEnumerable<INamedTypeSymbol> EntityTypeConfigurationTargets(ClassDeclarationSyntax type, SemanticModel model, CancellationToken cancellationToken)
    {
        if (type.BaseList is null) yield break;
        foreach (var baseType in type.BaseList.Types)
        {
            var syntax = baseType.Type is QualifiedNameSyntax q ? q.Right : baseType.Type;
            if (syntax is GenericNameSyntax { Identifier.ValueText: "IEntityTypeConfiguration", TypeArgumentList.Arguments.Count: 1 } g
                && SourceNamedType(g.TypeArgumentList.Arguments[0], model, cancellationToken) is { } target)
                yield return target;
        }
    }
}
