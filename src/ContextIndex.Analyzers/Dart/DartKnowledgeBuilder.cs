// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using ContextIndex.Analyzers.Common;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;

namespace ContextIndex.Analyzers.Dart;

/// <summary>Maps a parsed <see cref="DartCompilationUnit"/> to entities, relations, sections and chunks.</summary>
internal sealed class DartKnowledgeBuilder
{
    private const int MaxInterpolationScanDepth = 8;

    private static readonly HashSet<string> RetrofitMethods = new(StringComparer.Ordinal)
    { "GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS" };

    private static readonly Dictionary<string, string> ChopperMethods = new(StringComparer.Ordinal)
    {
        ["Get"] = "GET", ["Post"] = "POST", ["Put"] = "PUT", ["Patch"] = "PATCH", ["Delete"] = "DELETE",
        ["Head"] = "HEAD", ["Options"] = "OPTIONS",
    };

    private static readonly Dictionary<string, string> CodegenAnnotations = new(StringComparer.Ordinal)
    {
        ["JsonSerializable"] = "json_serializable", ["JsonEnum"] = "json_serializable", ["freezed"] = "freezed",
        ["Freezed"] = "freezed", ["unfreezed"] = "freezed", ["HiveType"] = "hive", ["RestApi"] = "retrofit",
        ["ChopperApi"] = "chopper", ["riverpod"] = "riverpod", ["Riverpod"] = "riverpod", ["injectable"] = "injectable",
        ["Injectable"] = "injectable", ["singleton"] = "injectable", ["Singleton"] = "injectable",
        ["lazySingleton"] = "injectable", ["LazySingleton"] = "injectable", ["CopyWith"] = "copy_with",
        ["collection"] = "isar", ["Collection"] = "isar", ["Entity"] = "floor", ["dao"] = "floor",
    };

    /// <summary>Identifiers that, when following a capitalized identifier, do not make it a type annotation.</summary>
    private static readonly HashSet<string> NonTypeFollowers = new(StringComparer.Ordinal)
    {
        "is", "as", "in", "async", "sync", "await", "hide", "show", "on", "extends", "implements", "with", "catch",
        "else", "if", "return", "case", "when", "default", "for", "while", "do", "yield", "throw", "rethrow",
    };

    /// <summary>Keywords after which a capitalized identifier is a type.</summary>
    private static readonly HashSet<string> TypePrecedingKeywords = new(StringComparer.Ordinal)
    { "is", "as", "new", "const", "extends", "implements", "with", "on" };

    private readonly AnalysisContext context;
    private readonly SourceFile file;
    private readonly DocumentAnalysis analysis;
    private readonly Certainty fact;
    private readonly string libraryId;
    private readonly string libraryKey;
    private readonly string fileName;
    private readonly Dictionary<string, string> localTypes = new(StringComparer.Ordinal);
    private readonly Dictionary<DartTypeDeclaration, string> typeKeyNames = [];
    private readonly Dictionary<DartTypeDeclaration, string> typeDisplayNames = [];
    private readonly HashSet<string> importPrefixes = new(StringComparer.Ordinal);
    private readonly HashSet<(string From, string To)> usages = [];
    private DartCompilationUnit unit = null!;

    public DartKnowledgeBuilder(AnalysisContext context, SourceFile file, DocumentAnalysis analysis)
    {
        this.context = context;
        this.file = file;
        this.analysis = analysis;
        fact = context.FactCertainty;
        var relativePath = (file.RelativePath ?? "").Replace('\\', '/');
        libraryId = DartLibraryIds.ForPath(relativePath);
        libraryKey = DartLibraryIds.KeyFor(libraryId);
        fileName = Path.GetFileName(relativePath);
        if (fileName.Length == 0) fileName = relativePath;
    }

    public void Build()
    {
        var text = file.Content ?? "";
        unit = DartParser.Parse(text);
        foreach (var diagnostic in unit.Diagnostics)
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning, diagnostic.Message, diagnostic.Line, DartAnalyzer.AnalyzerId));

        AddLibrary();
        AddDirectives();
        RegisterLocalTypes();
        foreach (var declaration in unit.Declarations)
        {
            switch (declaration)
            {
                case DartTypeDeclaration type:
                    AddType(type);
                    break;
                case DartMemberDeclaration member:
                    AddTopLevelMember(member);
                    break;
            }
        }
        AddStructure(text);

        analysis.Metadata["dart.libraryId"] = libraryId;
        if (unit.LibraryName is { } libraryName) analysis.Metadata["dart.libraryName"] = libraryName;
        var partOf = unit.Directives.FirstOrDefault(d => d.Kind == DartDirectiveKind.PartOf);
        if ((partOf?.Uri ?? partOf?.Name) is { } owner) analysis.Metadata["dart.partOf"] = owner;
        analysis.Deduplicate();
    }

    // ───────────────────────── library & directives ─────────────────────────

    private void AddLibrary()
    {
        var partOf = unit.Directives.FirstOrDefault(d => d.Kind == DartDirectiveKind.PartOf);
        analysis.Entities.Add(new ExtractedEntity
        {
            Key = libraryKey,
            Kind = EntityKinds.Library,
            Name = fileName,
            QualifiedName = libraryId,
            StartLine = 1,
            EndLine = Math.Max(1, unit.LineCount),
            Certainty = fact,
            Description = unit.LibraryDocComment,
            Properties = AnalysisFactory.Props(
                ("language", "dart"), ("libraryId", libraryId), ("libraryName", unit.LibraryName),
                ("partOf", partOf?.Uri ?? partOf?.Name)),
        });
    }

    private void AddDirectives()
    {
        foreach (var directive in unit.Directives)
        {
            switch (directive.Kind)
            {
                case DartDirectiveKind.Import or DartDirectiveKind.Export:
                    if (directive.Prefix is not null) importPrefixes.Add(directive.Prefix);
                    var kind = directive.Kind == DartDirectiveKind.Import ? "import" : "export";
                    AddImport(directive, directive.Uri, kind, null, directive.StartLine);
                    foreach (var configuration in directive.Configurations)
                        AddImport(directive, configuration.Uri, kind, configuration.Condition, configuration.Line);
                    break;
                case DartDirectiveKind.Part:
                    AddImport(directive, directive.Uri, "part", null, directive.StartLine);
                    break;
                case DartDirectiveKind.PartOf when directive.Uri is not null:
                    if (DartLibraryIds.ResolveUri(directive.Uri, libraryId) is { } owner)
                    {
                        analysis.Relations.Add(new ExtractedRelation
                        {
                            FromKey = libraryKey,
                            ToKey = DartLibraryIds.KeyFor(owner),
                            Kind = RelationKinds.PartOf,
                            Certainty = fact,
                            Line = directive.StartLine,
                            Properties = AnalysisFactory.Props(("uri", directive.Uri)),
                        });
                    }
                    break;
            }
        }
    }

    private void AddImport(DartDirective directive, string? uri, string kind, string? condition, int line)
    {
        if (DartLibraryIds.ResolveUri(uri, libraryId) is not { } target) return;
        analysis.Relations.Add(new ExtractedRelation
        {
            FromKey = libraryKey,
            ToKey = DartLibraryIds.KeyFor(target),
            Kind = RelationKinds.Imports,
            Certainty = fact,
            Line = line,
            Properties = AnalysisFactory.Props(
                ("directive", kind),
                ("uri", uri),
                ("prefix", directive.Prefix),
                ("show", directive.Show.Count > 0 ? string.Join(",", directive.Show) : null),
                ("hide", directive.Hide.Count > 0 ? string.Join(",", directive.Hide) : null),
                ("deferred", directive.Deferred ? "true" : null),
                ("conditional", condition is not null ? "true" : null),
                ("condition", condition)),
        });
    }

    // ───────────────────────── types ─────────────────────────

    private string TypeKey(string keyName) => "type:dart:" + libraryId + "#" + EntityKey.Normalize(keyName);

    private void RegisterLocalTypes()
    {
        var usedUnnamed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var declaration in unit.Declarations)
        {
            if (declaration is DartTypeDeclaration type)
            {
                if (type.IsUnnamed || type.Name.Length == 0)
                {
                    var on = type.On.FirstOrDefault();
                    var baseName = "_on_" + (string.IsNullOrEmpty(on?.Name) ? "type" : on.Name);
                    var keyName = baseName;
                    for (var n = 2; !usedUnnamed.Add(EntityKey.Normalize(keyName)); n++) keyName = baseName + "_" + n;
                    typeKeyNames[type] = EntityKey.Normalize(keyName);
                    typeDisplayNames[type] = "extension on " + (on?.Text ?? "?");
                }
                else
                {
                    typeKeyNames[type] = EntityKey.Normalize(type.Name);
                    typeDisplayNames[type] = type.Name;
                    localTypes.TryAdd(type.Name, TypeKey(type.Name));
                }
            }
            else if (declaration is DartMemberDeclaration { Kind: DartDeclarationKind.Typedef } alias && alias.Name.Length > 0)
            {
                localTypes.TryAdd(alias.Name, TypeKey(alias.Name));
            }
        }
    }

    private void AddType(DartTypeDeclaration type)
    {
        var keyName = typeKeyNames[type];
        var key = "type:dart:" + libraryId + "#" + keyName;
        var display = typeDisplayNames[type];
        var extends = type.ExtendsType;
        var isWidget = type.Kind == DartDeclarationKind.Class && extends is not null && DartKnownTypes.WidgetBases.Contains(extends.Name);
        var stateOf = type.Kind == DartDeclarationKind.Class && extends is not null && DartKnownTypes.StateBases.Contains(extends.Name)
            && extends.TypeArguments.Count > 0 ? extends.TypeArguments[0] : null;
        var clientAnnotation = type.FindAnnotation("RestApi") ?? type.FindAnnotation("ChopperApi");
        var restClient = clientAnnotation is null ? null : clientAnnotation.Name == "RestApi" ? "retrofit" : "chopper";
        var baseUrl = clientAnnotation?.Argument("baseUrl")?.StringValue ?? clientAnnotation?.Argument(null)?.StringValue;
        var kind = type.Kind switch
        {
            DartDeclarationKind.Class => isWidget ? EntityKinds.Widget : EntityKinds.Class,
            DartDeclarationKind.Mixin => EntityKinds.Mixin,
            DartDeclarationKind.Enum => EntityKinds.Enum,
            _ => EntityKinds.Extension,
        };
        var hive = type.FindAnnotation("HiveType");
        analysis.Entities.Add(new ExtractedEntity
        {
            Key = key,
            Kind = kind,
            Name = display,
            QualifiedName = libraryId + "#" + display,
            StartLine = type.StartLine,
            EndLine = Math.Max(type.StartLine, type.EndLine),
            Certainty = fact,
            ContainerKey = libraryKey,
            Signature = type.Signature,
            Description = type.DocComment,
            Properties = AnalysisFactory.Props(
                ("declaration", DeclarationWord(type)),
                ("modifiers", type.Modifiers.Count > 0 ? string.Join(" ", type.Modifiers) : null),
                ("typeParameters", FormatTypeParameters(type.TypeParameters)),
                ("extends", extends?.Text),
                ("with", JoinTypes(type.With)),
                ("implements", JoinTypes(type.Implements)),
                ("on", JoinTypes(type.On)),
                ("representation", type.Representation),
                ("extensionType", type.Kind == DartDeclarationKind.ExtensionType ? "true" : null),
                ("mixinApplication", type.IsMixinApplication ? "true" : null),
                ("flutter", isWidget ? "widget" : stateOf is not null ? "state" : null),
                ("widgetBase", isWidget ? extends!.Name : null),
                ("stateOf", stateOf?.Name),
                ("annotations", AnnotationNames(type)),
                ("codegen", Codegen(type)),
                ("immutable", type.FindAnnotation("immutable", "Immutable") is not null ? "true" : null),
                ("hiveTypeId", hive?.Argument("typeId")?.Text ?? hive?.Argument(null)?.Text),
                ("restClient", restClient),
                ("baseUrl", baseUrl),
                ("visibility", IsPrivate(type.Name) ? "private" : null)),
        });

        if (extends is not null)
        {
            AddStructural(key, extends, RelationKinds.Inherits, null);
            if (stateOf is not null && ResolveTypeKey(stateOf) is { } widgetKey)
                AddRelation(key, widgetKey, RelationKinds.StateOf, fact, stateOf.Line, null);
        }
        foreach (var mixin in type.With) AddStructural(key, mixin, RelationKinds.Inherits, "mixin");
        foreach (var contract in type.Implements) AddStructural(key, contract, RelationKinds.Implements, null);
        foreach (var on in type.On) AddStructural(key, on, RelationKinds.Uses, "on");
        if (type.RepresentationType is { } representation) AddStructural(key, representation, RelationKinds.Uses, "representation");

        var typeSkip = SkipSet(type, null);
        foreach (var parameter in type.TypeParameters)
        {
            if (parameter.Bound is not null) AddTypeRefUsages(key, parameter.Bound, typeSkip);
        }

        foreach (var member in type.Members) AddMember(type, key, keyName, display, member, restClient, baseUrl);
    }

    private static string DeclarationWord(DartTypeDeclaration type) => type.Kind switch
    {
        DartDeclarationKind.Class => type.HasModifier("mixin") ? "mixin class" : "class",
        DartDeclarationKind.Mixin => "mixin",
        DartDeclarationKind.Enum => "enum",
        DartDeclarationKind.ExtensionType => "extension type",
        _ => "extension",
    };

    private void AddStructural(string fromKey, DartTypeRef target, string kind, string? via)
    {
        if (ResolveTypeKey(target) is not { } toKey) return;
        AddRelation(fromKey, toKey, kind, fact, target.Line, AnalysisFactory.Props(("via", via)));
    }

    private void AddRelation(string from, string to, string kind, Certainty certainty, int line, IReadOnlyDictionary<string, string>? properties)
    {
        analysis.Relations.Add(new ExtractedRelation
        {
            FromKey = from,
            ToKey = to,
            Kind = kind,
            Certainty = certainty,
            Line = line,
            Properties = properties,
        });
    }

    /// <summary>Same-file type → its exact key; otherwise <c>type:dart:#name</c> for central short-name resolution.</summary>
    private string? ResolveTypeKey(DartTypeRef type)
    {
        if (type.IsRecord || type.IsFunctionType || type.Name.Length == 0) return null;
        if (type.Prefix is null && localTypes.TryGetValue(type.Name, out var local)) return local;
        return "type:dart:#" + EntityKey.Normalize(type.Name);
    }

    // ───────────────────────── members ─────────────────────────

    private void AddMember(DartTypeDeclaration type, string typeKey, string typeKeyName, string typeDisplay, DartMemberDeclaration member,
        string? restClient, string? baseUrl)
    {
        if (member.Name.Length == 0) return;
        string kind;
        string key;
        switch (member.Kind)
        {
            case DartDeclarationKind.Constructor:
                kind = EntityKinds.Constructor;
                key = $"constructor:dart:{libraryId}#{typeKeyName}.{Lower(member.Name)}";
                break;
            case DartDeclarationKind.Method or DartDeclarationKind.Getter or DartDeclarationKind.Setter or DartDeclarationKind.Operator:
                kind = EntityKinds.Method;
                key = $"method:dart:{libraryId}#{typeKeyName}.{MemberKeyName(member)}";
                break;
            case DartDeclarationKind.Field or DartDeclarationKind.EnumValue:
                kind = EntityKinds.Field;
                key = $"field:dart:{libraryId}#{typeKeyName}.{Lower(member.Name)}";
                break;
            default:
                return;
        }
        analysis.Entities.Add(new ExtractedEntity
        {
            Key = key,
            Kind = kind,
            Name = member.Name,
            QualifiedName = libraryId + "#" + typeDisplay + "." + member.Name,
            StartLine = member.StartLine,
            EndLine = Math.Max(member.StartLine, member.EndLine),
            Certainty = fact,
            ContainerKey = typeKey,
            Signature = member.Signature,
            Description = member.DocComment,
            Properties = MemberProperties(member, type),
        });
        var skip = SkipSet(type, member);
        ScanMemberUsages(key, member, skip);
        if (member.RedirectTarget is { } redirect)
        {
            // `= Impl.named` parses as prefix "Impl" + name "named": the type is the prefix.
            var target = redirect.Prefix is { } owner && IsTypeLikeName(owner) && !IsTypeLikeName(redirect.Name)
                ? new DartTypeRef { Name = owner, Line = redirect.Line }
                : redirect;
            AddTypeRefUsages(key, target, skip);
        }
        if (member.Kind == DartDeclarationKind.Method) AddEndpoints(member, key, restClient, baseUrl);
    }

    private void AddTopLevelMember(DartMemberDeclaration member)
    {
        if (member.Name.Length == 0) return;
        string kind;
        string key;
        switch (member.Kind)
        {
            case DartDeclarationKind.Typedef:
                kind = "typedef";
                key = TypeKey(member.Name);
                break;
            case DartDeclarationKind.Function or DartDeclarationKind.Method or DartDeclarationKind.Getter
                or DartDeclarationKind.Setter or DartDeclarationKind.Operator:
                kind = EntityKinds.Function;
                key = $"function:dart:{libraryId}#{MemberKeyName(member)}";
                break;
            case DartDeclarationKind.Variable or DartDeclarationKind.Field:
                kind = "variable";
                key = $"variable:dart:{libraryId}#{Lower(member.Name)}";
                break;
            default:
                return;
        }
        var properties = MemberProperties(member, null);
        if (member.Kind == DartDeclarationKind.Typedef && member.Type is not null)
        {
            var dict = properties is null ? new Dictionary<string, string>(StringComparer.Ordinal) : new Dictionary<string, string>(properties, StringComparer.Ordinal);
            dict.Remove("returnType");
            dict["aliasOf"] = member.Type.Text;
            properties = dict;
        }
        analysis.Entities.Add(new ExtractedEntity
        {
            Key = key,
            Kind = kind,
            Name = member.Name,
            QualifiedName = libraryId + "#" + member.Name,
            StartLine = member.StartLine,
            EndLine = Math.Max(member.StartLine, member.EndLine),
            Certainty = fact,
            ContainerKey = libraryKey,
            Signature = member.Signature,
            Description = member.DocComment,
            Properties = properties,
        });
        var skip = SkipSet(null, member);
        if (member.Kind == DartDeclarationKind.Typedef) skip.Add(member.Name);
        ScanMemberUsages(key, member, skip);
    }

    private static string MemberKeyName(DartMemberDeclaration member) => member.Kind switch
    {
        DartDeclarationKind.Setter => Lower(member.Name) + "=",
        DartDeclarationKind.Operator => "operator" + member.OperatorSymbol,
        _ => Lower(member.Name),
    };

    private static IReadOnlyDictionary<string, string>? MemberProperties(DartMemberDeclaration member, DartTypeDeclaration? container)
    {
        var isCallable = member.Kind is DartDeclarationKind.Method or DartDeclarationKind.Function or DartDeclarationKind.Getter
            or DartDeclarationKind.Setter or DartDeclarationKind.Operator;
        var isAbstract = isCallable && container is not null && !member.HasBody && !member.HasModifier("external")
            && container.Kind is not DartDeclarationKind.Extension and not DartDeclarationKind.ExtensionType;
        var isTyped = member.Kind is DartDeclarationKind.Field or DartDeclarationKind.Variable;
        return AnalysisFactory.Props(
            ("accessor", member.Kind switch { DartDeclarationKind.Getter => "get", DartDeclarationKind.Setter => "set", _ => null }),
            ("operator", member.OperatorSymbol),
            ("static", member.HasModifier("static") ? "true" : null),
            ("abstract", isAbstract || (member.HasModifier("abstract") && !isCallable) ? "true" : null),
            ("external", member.HasModifier("external") ? "true" : null),
            ("factory", member.HasModifier("factory") ? "true" : null),
            ("const", member.HasModifier("const") ? "true" : null),
            ("final", member.HasModifier("final") ? "true" : null),
            ("late", member.HasModifier("late") ? "true" : null),
            ("async", member.AsyncModifier),
            (isTyped ? "type" : "returnType", member.Kind is DartDeclarationKind.Constructor or DartDeclarationKind.EnumValue ? null : member.Type?.Text),
            ("redirectsTo", member.RedirectTarget?.Text),
            ("typeParameters", FormatTypeParameters(member.TypeParameters)),
            ("enumValue", member.Kind == DartDeclarationKind.EnumValue ? "true" : null),
            ("annotations", AnnotationNames(member)),
            ("visibility", IsPrivate(member.Name) ? "private" : null));
    }

    // ───────────────────────── REST clients ─────────────────────────

    private void AddEndpoints(DartMemberDeclaration member, string memberKey, string? restClient, string? baseUrl)
    {
        foreach (var annotation in member.Annotations)
        {
            string httpMethod;
            string? path;
            if (RetrofitMethods.Contains(annotation.Name))
            {
                httpMethod = annotation.Name;
                path = annotation.Argument(null)?.StringValue ?? annotation.Argument("path")?.StringValue;
                if (path is null && !annotation.Arguments.Any(a => a.Name is null or "path")) path = "";
            }
            else if (restClient is not null && ChopperMethods.TryGetValue(annotation.Name, out var chopperMethod))
            {
                httpMethod = chopperMethod;
                path = annotation.Argument("path")?.StringValue ?? annotation.Argument(null)?.StringValue;
                if (path is null && !annotation.Arguments.Any(a => a.Name is null or "path")) path = "";
            }
            else
            {
                continue;
            }
            if (path is null)
            {
                analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Info,
                    $"Endpoint path of '{member.Name}' is not a string literal; endpoint skipped.", annotation.Line, DartAnalyzer.AnalyzerId));
                continue;
            }
            var route = BuildRoute(path, baseUrl);
            var endpointKey = EntityKey.Endpoint(httpMethod, route);
            analysis.Entities.Add(new ExtractedEntity
            {
                Key = endpointKey,
                Kind = EntityKinds.Endpoint,
                Name = httpMethod + " " + route,
                QualifiedName = httpMethod + " " + route,
                StartLine = member.StartLine,
                EndLine = Math.Max(member.StartLine, member.EndLine),
                Certainty = fact,
                Properties = AnalysisFactory.Props(
                    ("httpMethod", httpMethod), ("route", route), ("client", "true"), ("clientType", restClient ?? "retrofit"),
                    ("baseUrl", baseUrl), ("url", AbsoluteUrl(baseUrl, path))),
            });
            AddRelation(memberKey, endpointKey, RelationKinds.Calls, fact, annotation.Line, AnalysisFactory.Props(("httpMethod", httpMethod)));
        }
    }

    /// <summary>
    /// The annotation path, prefixed with the client base URL when that is a relative path (chopper service paths).
    /// Absolute base URLs (scheme + host) are kept in the <c>baseUrl</c> property only.
    /// </summary>
    internal static string BuildRoute(string path, string? baseUrl)
    {
        var route = path.Trim();
        if (TryAbsoluteHttp(route, out var absolute)) route = Uri.UnescapeDataString(absolute.AbsolutePath);
        else if (!string.IsNullOrWhiteSpace(baseUrl) && !TryAbsoluteHttp(baseUrl.Trim(), out _))
        {
            var prefix = baseUrl.Trim().TrimEnd('/');
            route = route.Length == 0 ? prefix : prefix + "/" + route.TrimStart('/');
        }
        var cut = route.IndexOfAny(['?', '#']);
        if (cut >= 0) route = route[..cut];
        if (!route.StartsWith('/')) route = "/" + route;
        return route.Length > 1 ? route.TrimEnd('/') : route;
    }

    private static string? AbsoluteUrl(string? baseUrl, string path)
    {
        if (TryAbsoluteHttp(path.Trim(), out _)) return path.Trim();
        if (string.IsNullOrWhiteSpace(baseUrl) || !TryAbsoluteHttp(baseUrl.Trim(), out _)) return null;
        var p = path.Trim();
        return p.Length == 0 ? baseUrl.Trim() : baseUrl.Trim().TrimEnd('/') + "/" + p.TrimStart('/');
    }

    private static bool TryAbsoluteHttp(string value, out Uri uri) =>
        Uri.TryCreate(value, UriKind.Absolute, out uri!) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    // ───────────────────────── usages ─────────────────────────

    private HashSet<string> SkipSet(DartTypeDeclaration? container, DartMemberDeclaration? member)
    {
        var skip = new HashSet<string>(StringComparer.Ordinal);
        if (container is not null)
        {
            if (container.Name.Length > 0) skip.Add(container.Name);
            foreach (var parameter in container.TypeParameters) skip.Add(parameter.Name);
        }
        if (member is not null)
        {
            foreach (var parameter in member.TypeParameters) skip.Add(parameter.Name);
        }
        return skip;
    }

    private void ScanMemberUsages(string fromKey, DartMemberDeclaration member, HashSet<string> skip)
    {
        foreach (var (start, end) in member.UsageRanges) ScanUsages(fromKey, unit.Tokens, start, end, skip, 0);
    }

    private void ScanUsages(string fromKey, IReadOnlyList<DartToken> list, int start, int end, HashSet<string> skip, int depth)
    {
        for (var i = Math.Max(0, start); i <= end && i < list.Count; i++)
        {
            var token = list[i];
            if (token.Kind == DartTokenKind.String)
            {
                if (token.InterpolationTokens is { Count: > 0 } inner && depth < MaxInterpolationScanDepth)
                    ScanUsages(fromKey, inner, 0, inner.Count - 1, skip, depth + 1);
                continue;
            }
            if (token.Kind != DartTokenKind.Identifier) continue;
            var name = token.Text;
            if (!IsTypeLikeName(name) || skip.Contains(name)) continue;
            var previous = Get(list, i - 1);
            if (previous is not null && previous.Is("@")) continue;
            var prefixed = false;
            if (previous is not null && (previous.Is(".") || previous.Is("?.")))
            {
                var owner = Get(list, i - 2);
                if (owner is null || !owner.IsIdentifier || !importPrefixes.Contains(owner.Text) || Get(list, i - 3)?.Is(".") == true) continue;
                prefixed = true;
            }
            if (!prefixed && localTypes.TryGetValue(name, out var localKey))
            {
                AddUsage(fromKey, localKey, fact, token.Line);
                continue;
            }
            if (DartKnownTypes.IsExcluded(name)) continue;
            if (!prefixed && !LooksLikeTypeUsage(list, i)) continue;
            AddUsage(fromKey, "type:dart:#" + EntityKey.Normalize(name), Certainty.Inferred, token.Line);
        }
    }

    private static DartToken? Get(IReadOnlyList<DartToken> list, int index) => index >= 0 && index < list.Count ? list[index] : null;

    private static bool LooksLikeTypeUsage(IReadOnlyList<DartToken> list, int i)
    {
        var next = Get(list, i + 1);
        if (next is not null)
        {
            if (next.Is("(") || next.Is(".") || next.Is("<") || next.Is(">")) return true;
            if (next.Is("?"))
            {
                var after = Get(list, i + 2);
                return after is null || after.IsIdentifier || after.Is(">") || after.Is(",") || after.Is(")");
            }
            if (next.IsIdentifier && !NonTypeFollowers.Contains(next.Text)) return true;
        }
        var previous = Get(list, i - 1);
        if (previous is null) return false;
        if (previous.IsIdentifier && TypePrecedingKeywords.Contains(previous.Text)) return true;
        if (previous.Is("<")) return true;
        return previous.Is("!") && Get(list, i - 2)?.Is("is") == true;
    }

    private void AddTypeRefUsages(string fromKey, DartTypeRef type, HashSet<string> skip)
    {
        if (!type.IsRecord && !type.IsFunctionType && IsTypeLikeName(type.Name) && !skip.Contains(type.Name))
        {
            if (type.Prefix is null && localTypes.TryGetValue(type.Name, out var local)) AddUsage(fromKey, local, fact, type.Line);
            else if (!DartKnownTypes.IsExcluded(type.Name))
                AddUsage(fromKey, "type:dart:#" + EntityKey.Normalize(type.Name), Certainty.Inferred, type.Line);
        }
        foreach (var argument in type.TypeArguments) AddTypeRefUsages(fromKey, argument, skip);
    }

    private void AddUsage(string from, string to, Certainty certainty, int line)
    {
        if (string.Equals(from, to, StringComparison.Ordinal) || !usages.Add((from, to))) return;
        AddRelation(from, to, RelationKinds.Uses, certainty, line, null);
    }

    /// <summary>UpperCamelCase identifier (optionally private), not a single letter and not an ALL_CAPS constant.</summary>
    internal static bool IsTypeLikeName(string name)
    {
        var start = 0;
        while (start < name.Length && name[start] == '_') start++;
        if (name.Length - start < 2 || name[start] is < 'A' or > 'Z') return false;
        for (var i = start + 1; i < name.Length; i++)
        {
            if (name[i] is >= 'a' and <= 'z') return true;
        }
        return false;
    }

    // ───────────────────────── structure: sections, chunks, title ─────────────────────────

    private void AddStructure(string text)
    {
        var lines = TextUtilities.SplitLines(text);
        var lineCount = lines.Length;
        var declarations = unit.Declarations;
        var segments = new List<ChunkSegment>();
        var firstLine = declarations.Count > 0 ? Math.Max(1, declarations.Min(d => d.LeadingLine)) : lineCount + 1;
        var previousEnd = 0;
        if (firstLine > 1)
        {
            previousEnd = Math.Min(firstLine - 1, lineCount);
            segments.Add(new ChunkSegment(1, previousEnd, fileName, StartsNewChunk: true));
        }
        for (var i = 0; i < declarations.Count; i++)
        {
            var declaration = declarations[i];
            var segmentStart = previousEnd + 1;
            var segmentEnd = Math.Min(lineCount, i == declarations.Count - 1 ? lineCount : declaration.EndLine);
            if (segmentStart > lineCount || segmentEnd < segmentStart) continue;
            var label = Label(declaration);
            // Types always start a chunk; small top-level functions/variables merge, but never into the directive header.
            var startsNew = declaration is DartTypeDeclaration || i == 0;
            if (declaration is DartTypeDeclaration type && type.Members.Any(m => m.Kind != DartDeclarationKind.EnumValue))
            {
                var members = type.Members.Where(m => m.Kind != DartDeclarationKind.EnumValue).ToList();
                var cursor = segmentStart - 1;
                var headerEnd = Math.Min(segmentEnd, members[0].LeadingLine - 1);
                if (headerEnd >= segmentStart)
                {
                    segments.Add(new ChunkSegment(segmentStart, headerEnd, label, StartsNewChunk: true));
                    cursor = headerEnd;
                }
                for (var j = 0; j < members.Count; j++)
                {
                    var memberStart = cursor + 1;
                    var memberEnd = j == members.Count - 1 ? segmentEnd : Math.Min(segmentEnd, members[j].EndLine);
                    if (memberEnd < memberStart) continue;
                    var isFirstPiece = cursor < segmentStart;
                    segments.Add(new ChunkSegment(memberStart, memberEnd, isFirstPiece ? label : label + " > " + members[j].Name, StartsNewChunk: isFirstPiece));
                    cursor = memberEnd;
                }
                if (cursor < segmentEnd) segments.Add(new ChunkSegment(cursor + 1, segmentEnd, label, StartsNewChunk: cursor < segmentStart));
            }
            else
            {
                segments.Add(new ChunkSegment(segmentStart, segmentEnd, label, StartsNewChunk: startsNew));
            }
            previousEnd = segmentEnd;
        }
        analysis.Chunks = ChunkBuilder.Build(lines, segments, context.ChunkTargetCharacters, context.ChunkMaxCharacters);

        foreach (var declaration in declarations)
        {
            if (declaration is DartTypeDeclaration type)
            {
                analysis.Sections.Add(new ExtractedSection(null, typeDisplayNames[type], 1, type.StartLine, Math.Max(type.StartLine, type.EndLine)));
                foreach (var member in type.Members)
                {
                    if (member.Kind is DartDeclarationKind.Method or DartDeclarationKind.Getter or DartDeclarationKind.Setter
                        or DartDeclarationKind.Operator or DartDeclarationKind.Constructor)
                    {
                        analysis.Sections.Add(new ExtractedSection(null, member.Name, 2, member.StartLine, Math.Max(member.StartLine, member.EndLine)));
                    }
                }
            }
            else if (declaration.Kind is DartDeclarationKind.Function or DartDeclarationKind.Getter or DartDeclarationKind.Setter
                or DartDeclarationKind.Typedef && declaration.Name.Length > 0)
            {
                analysis.Sections.Add(new ExtractedSection(null, declaration.Name, 1, declaration.StartLine, Math.Max(declaration.StartLine, declaration.EndLine)));
            }
        }

        analysis.Title = PrimaryTypeName() ?? fileName;
    }

    private string Label(DartDeclaration declaration) =>
        declaration is DartTypeDeclaration type ? typeDisplayNames[type] : declaration.Name.Length > 0 ? declaration.Name : fileName;

    private string? PrimaryTypeName()
    {
        var types = unit.Declarations.OfType<DartTypeDeclaration>().Where(t => !t.IsUnnamed && t.Name.Length > 0).ToList();
        var baseName = fileName;
        var dot = baseName.IndexOf('.', StringComparison.Ordinal);
        if (dot > 0) baseName = baseName[..dot];
        var expected = Compact(baseName);
        return types.FirstOrDefault(t => Compact(t.Name) == expected && expected.Length > 0)?.Name
            ?? types.FirstOrDefault(t => !t.Name.StartsWith('_'))?.Name;
    }

    private static string Compact(string value) => value.Replace("_", "", StringComparison.Ordinal).ToLowerInvariant();

    // ───────────────────────── formatting helpers ─────────────────────────

    private static string Lower(string value) => value.ToLowerInvariant();

    private static bool IsPrivate(string name)
    {
        var dot = name.LastIndexOf('.');
        var last = dot >= 0 ? name[(dot + 1)..] : name;
        return last.StartsWith('_');
    }

    private static string? JoinTypes(List<DartTypeRef> types) => types.Count == 0 ? null : string.Join(", ", types.Select(t => t.Text));

    private static string? FormatTypeParameters(List<DartTypeParameter> parameters)
    {
        if (parameters.Count == 0) return null;
        var sb = new StringBuilder();
        foreach (var parameter in parameters)
        {
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(parameter.Name);
            if (parameter.Bound is not null) sb.Append(" extends ").Append(parameter.Bound.Text);
        }
        return sb.ToString();
    }

    private static string? AnnotationNames(DartDeclaration declaration) => declaration.Annotations.Count == 0
        ? null
        : string.Join(",", declaration.Annotations.Select(a => a.Prefix is null ? a.Name : a.Prefix + "." + a.Name).Distinct(StringComparer.Ordinal));

    private static string? Codegen(DartDeclaration declaration)
    {
        var generators = declaration.Annotations
            .Select(a => CodegenAnnotations.TryGetValue(a.Name, out var generator) ? generator : null)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return generators.Count == 0 ? null : string.Join(",", generators);
    }
}
