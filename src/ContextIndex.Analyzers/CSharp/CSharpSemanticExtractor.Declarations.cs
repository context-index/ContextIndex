// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContextIndex.Analyzers.CSharp;

internal sealed partial class CSharpSemanticExtractor
{
    private void VisitType(BaseTypeDeclarationSyntax type)
    {
        var symbol = Declared(type) as INamedTypeSymbol;
        var fullName = symbol is not null ? CSharpNames.TypeFullName(symbol) : CSharpNames.TypeFullName(type);
        var key = EntityKey.Type(fullName);
        string? containerKey = null;
        if (type.Parent is BaseTypeDeclarationSyntax parentType) containerKey = TypeKeyFor(parentType);

        var arity = type is TypeDeclarationSyntax { TypeParameterList.Parameters.Count: > 0 } generic
            ? generic.TypeParameterList!.Parameters.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : null;
        var role = SafeRole(type, symbol);
        var typeKind = type is RecordDeclarationSyntax record && record.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword) ? "record struct" : null;
        AddEntity(new ExtractedEntity
        {
            Key = key,
            Kind = CSharpNames.KindOf(type),
            Name = type.Identifier.ValueText,
            QualifiedName = fullName,
            StartLine = StartLine(type),
            EndLine = EndLine(type),
            Certainty = fact,
            ContainerKey = containerKey,
            Signature = CSharpNames.TypeSignature(type),
            Description = DocSummary(type),
            Properties = Props(
                ("accessibility", CSharpNames.Accessibility(type.Modifiers, type)),
                ("modifiers", CSharpNames.OtherModifiers(type.Modifiers)),
                ("arity", arity),
                ("role", role),
                ("typeKind", typeKind),
                ("namespace", CSharpNames.NamespaceOf(type))),
        });

        if (type.BaseList is not null) Guard(type.BaseList, "base list of " + fullName, () => VisitBaseList(type, key));
        if (model is null) { VisitMembers(type, key); return; }

        Guard(type, "table mapping of " + fullName, () => VisitTableAttribute(type, key));
        VisitMembers(type, key);
        if (type is ClassDeclarationSyntax classDecl)
        {
            if (role == "controller") Guard(type, "controller " + fullName, () => VisitController(classDecl, symbol));
            if (IsDbContext(symbol, type)) Guard(type, "DbContext " + fullName, () => VisitDbContext(classDecl));
        }
    }

    private string? SafeRole(BaseTypeDeclarationSyntax type, INamedTypeSymbol? symbol)
    {
        try
        {
            return ClassifyRole(type, symbol);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ inheritance

    private void VisitBaseList(BaseTypeDeclarationSyntax type, string typeKey)
    {
        var position = 0;
        foreach (var baseType in type.BaseList!.Types)
        {
            var line = StartLine(baseType);
            var resolved = model is null ? null : TypeOf(baseType.Type) as INamedTypeSymbol;
            if (type is EnumDeclarationSyntax) break; // underlying type, not inheritance
            if (resolved is not null && resolved.TypeKind != TypeKind.Error)
            {
                var kind = resolved.TypeKind == TypeKind.Interface && type is not InterfaceDeclarationSyntax
                    ? RelationKinds.Implements
                    : RelationKinds.Inherits;
                AddRelation(typeKey, CSharpNames.TypeKey(resolved), kind, fact, line);
            }
            else
            {
                var written = CSharpNames.WrittenTypeName(baseType.Type);
                var simple = CSharpNames.SimpleTypeName(baseType.Type);
                var looksLikeInterface = simple.Length > 1 && simple[0] == 'I' && char.IsUpper(simple[1]);
                var kind = type switch
                {
                    InterfaceDeclarationSyntax => RelationKinds.Inherits,
                    StructDeclarationSyntax => RelationKinds.Implements,
                    RecordDeclarationSyntax r when r.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword) => RelationKinds.Implements,
                    _ when position == 0 && !looksLikeInterface => RelationKinds.Inherits,
                    _ => RelationKinds.Implements,
                };
                var declared = model is null ? facts.DeclaredTypes?.Resolve(written, baseType) : null;
                AddRelation(typeKey, EntityKey.Type(declared ?? written), kind, guess, line, Props(("resolution", "syntactic")));
            }
            position++;
        }
    }

    // ------------------------------------------------------------------ members

    private void VisitMembers(BaseTypeDeclarationSyntax type, string typeKey)
    {
        if (type is not TypeDeclarationSyntax typeDecl) return;
        if (typeDecl is RecordDeclarationSyntax { ParameterList: { } parameters } record)
        {
            var qualified = (Declared(type) is INamedTypeSymbol s ? CSharpNames.TypeFullName(s) : CSharpNames.TypeFullName(type));
            foreach (var parameter in parameters.Parameters)
            {
                Guard(parameter, "record parameter " + parameter.Identifier.ValueText, () => VisitRecordParameter(record, parameter, qualified, typeKey));
            }
        }

        foreach (var member in typeDecl.Members)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (member)
            {
                case BaseTypeDeclarationSyntax or DelegateDeclarationSyntax:
                    continue; // nested types are visited separately
                case FieldDeclarationSyntax field:
                    foreach (var variable in field.Declaration.Variables)
                        Guard(variable, "field " + variable.Identifier.ValueText, () => VisitField(field, variable, typeKey));
                    break;
                case MethodDeclarationSyntax or ConstructorDeclarationSyntax or PropertyDeclarationSyntax or IndexerDeclarationSyntax
                    or OperatorDeclarationSyntax or ConversionOperatorDeclarationSyntax:
                    Guard(member, "member " + CSharpNames.MemberDisplay(member), () => VisitMember(member, typeDecl, typeKey));
                    break;
            }
        }
    }

    private void VisitMember(MemberDeclarationSyntax member, TypeDeclarationSyntax type, string typeKey)
    {
        var symbol = Declared(member);
        var memberKey = symbol is not null ? CSharpNames.MemberKey(symbol) : model is null ? SyntaxMemberKey(member) : null;
        if (memberKey is null) return;
        var qualified = symbol is not null ? CSharpNames.MemberQualifiedName(symbol) : memberKey[(memberKey.IndexOf(':', StringComparison.Ordinal) + 1)..];
        var name = member switch
        {
            ConstructorDeclarationSyntax => type.Identifier.ValueText,
            IndexerDeclarationSyntax => "this[]",
            OperatorDeclarationSyntax o => "operator " + o.OperatorToken.ValueText,
            ConversionOperatorDeclarationSyntax c => c.ImplicitOrExplicitKeyword.ValueText + " operator " + CSharpNames.Flatten(c.Type),
            _ => CSharpNames.MemberName(member) ?? CSharpNames.MemberDisplay(member),
        };
        var typeText = member switch
        {
            MethodDeclarationSyntax m => CSharpNames.Flatten(m.ReturnType),
            BasePropertyDeclarationSyntax p => CSharpNames.Flatten(p.Type),
            OperatorDeclarationSyntax o => CSharpNames.Flatten(o.ReturnType),
            _ => null,
        };
        AddEntity(new ExtractedEntity
        {
            Key = memberKey,
            Kind = memberKey[..memberKey.IndexOf(':', StringComparison.Ordinal)],
            Name = name,
            QualifiedName = qualified,
            StartLine = StartLine(member),
            EndLine = EndLine(member),
            Certainty = fact,
            ContainerKey = typeKey,
            Signature = CSharpNames.MemberSignature(member),
            Description = DocSummary(member),
            Properties = Props(
                ("accessibility", CSharpNames.Accessibility(member.Modifiers, member)),
                ("modifiers", CSharpNames.OtherModifiers(member.Modifiers)),
                (member is MethodDeclarationSyntax ? "returnType" : "type", typeText)),
        });
        ownerKeys[member] = memberKey;
        if (symbol is not null) AddSignatureUses(memberKey, symbol, StartLine(member));
    }

    private void VisitField(FieldDeclarationSyntax field, VariableDeclaratorSyntax variable, string typeKey)
    {
        if (CSharpNames.Accessibility(field.Modifiers, field) == "private") return;
        var symbol = Declared(variable) as IFieldSymbol;
        var qualified = symbol is not null ? CSharpNames.MemberQualifiedName(symbol) : typeKey["type:".Length..] + "." + variable.Identifier.ValueText;
        if (symbol is null && field.Parent is BaseTypeDeclarationSyntax parent) qualified = CSharpNames.TypeFullName(parent) + "." + variable.Identifier.ValueText;
        var key = EntityKey.Member(EntityKinds.Field, qualified);
        var lineStart = StartLine(field.Declaration.Variables.Count == 1 ? field : variable);
        AddEntity(new ExtractedEntity
        {
            Key = key,
            Kind = EntityKinds.Field,
            Name = variable.Identifier.ValueText,
            QualifiedName = qualified,
            StartLine = lineStart,
            EndLine = field.Declaration.Variables.Count == 1 ? EndLine(field) : EndLine(variable),
            Certainty = fact,
            ContainerKey = typeKey,
            Signature = CSharpNames.MemberSignature(field, variable),
            Description = DocSummary(field),
            Properties = Props(
                ("accessibility", CSharpNames.Accessibility(field.Modifiers, field)),
                ("modifiers", CSharpNames.OtherModifiers(field.Modifiers)),
                ("type", CSharpNames.Flatten(field.Declaration.Type))),
        });
        ownerKeys[variable] = key;
        if (symbol is not null) AddSignatureUses(key, symbol, lineStart);
    }

    private void VisitRecordParameter(RecordDeclarationSyntax record, ParameterSyntax parameter, string typeFullName, string typeKey)
    {
        if (parameter.Type is null) return;
        var qualified = typeFullName + "." + parameter.Identifier.ValueText;
        var key = EntityKey.Member(EntityKinds.Property, qualified);
        var isStruct = record.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword);
        var setter = isStruct && !record.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) ? "set;" : "init;";
        AddEntity(new ExtractedEntity
        {
            Key = key,
            Kind = EntityKinds.Property,
            Name = parameter.Identifier.ValueText,
            QualifiedName = qualified,
            StartLine = StartLine(parameter),
            EndLine = EndLine(parameter),
            Certainty = fact,
            ContainerKey = typeKey,
            Signature = $"public {CSharpNames.Flatten(parameter.Type)} {parameter.Identifier.ValueText} {{ get; {setter} }}",
            Properties = Props(("accessibility", "public"), ("type", CSharpNames.Flatten(parameter.Type)), ("positional", "true")),
        });
        if (model is not null && Declared(parameter) is IParameterSymbol p)
            AddTypeUses(key, p.Type, StartLine(parameter), Declared(record) as INamedTypeSymbol);
    }

    // ------------------------------------------------------------------ uses

    private void AddSignatureUses(string memberKey, ISymbol symbol, int line)
    {
        var self = symbol.ContainingType;
        switch (symbol)
        {
            case IMethodSymbol method:
                AddTypeUses(memberKey, method.ReturnType, line, self);
                foreach (var p in method.Parameters) AddTypeUses(memberKey, p.Type, line, self);
                break;
            case IPropertySymbol property:
                AddTypeUses(memberKey, property.Type, line, self);
                foreach (var p in property.Parameters) AddTypeUses(memberKey, p.Type, line, self);
                break;
            case IFieldSymbol field:
                AddTypeUses(memberKey, field.Type, line, self);
                break;
        }
    }

    private void AddTypeUses(string fromKey, ITypeSymbol? type, int line, INamedTypeSymbol? self, int depth = 0)
    {
        if (type is null || depth > 8) return;
        switch (type)
        {
            case IArrayTypeSymbol array:
                AddTypeUses(fromKey, array.ElementType, line, self, depth + 1);
                return;
            case IPointerTypeSymbol pointer:
                AddTypeUses(fromKey, pointer.PointedAtType, line, self, depth + 1);
                return;
            case INamedTypeSymbol named:
                if (CSharpNames.IsSourceType(named)
                    && (self is null || !SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, self.OriginalDefinition)))
                    AddRelation(fromKey, CSharpNames.TypeKey(named), RelationKinds.Uses, fact, line);
                foreach (var argument in named.TypeArguments) AddTypeUses(fromKey, argument, line, self, depth + 1);
                return;
        }
    }
}
