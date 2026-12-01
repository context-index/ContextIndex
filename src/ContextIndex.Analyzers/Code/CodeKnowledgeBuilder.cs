// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.Analyzers.Common;
using ContextIndex.Analyzers.Text;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;

namespace ContextIndex.Analyzers.Code;

/// <summary>
/// Turns the declarations of a code file (<see cref="CodeDeclaration"/>, found by <see cref="CodeStructureParser"/> or by the Tree-sitter
/// analyzer) into entities, sections, chunks, base-type and import relations with the key scheme of <see cref="GenericCodeAnalyzer"/>.
/// </summary>
internal sealed class CodeKnowledgeBuilder(AnalysisContext context, string path, SourceLanguage language, LanguageProfile profile, ScannedSource source,
    string[] lines, int lastLine, DocumentAnalysis analysis)
{
    private readonly Certainty fact = context.FactCertainty;
    private readonly string moduleId = GoRootPackage(path, source, profile) ?? CodeModules.ModuleId(path, profile);
    private readonly Dictionary<CodeDeclaration, string> keys = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, (ExtractedEntity Entity, bool HasBody, int Index)> entities = new(StringComparer.Ordinal);
    private string? prefix;
    private string? libraryKey;

    /// <summary>
    /// Go files in the root of a source folder: the module id is the package name (the import path's last segment), so that
    /// imports of the module root (`github.com/go-chi/chi/v5`) resolve by name.
    /// </summary>
    private static string? GoRootPackage(string file, ScannedSource scanned, LanguageProfile language)
    {
        if (language.Id != "go" || file.Replace('\\', '/').Contains('/', StringComparison.Ordinal)) return null;
        foreach (var code in scanned.Code.Take(200))
        {
            var match = Regex.Match(code, @"^package\s+(?<name>[A-Za-z_]\w*)", RegexOptions.ExplicitCapture);
            if (match.Success) return match.Groups["name"].Value.ToLowerInvariant();
        }
        return null;
    }

    /// <summary>The file's module id (<see cref="CodeModules.ModuleId"/>; the package name for Go files in the root of a source).</summary>
    public string ModuleId => moduleId;

    /// <summary>Prefix of the file's symbol keys (module id, package/namespace or none), set by <see cref="Build"/>.</summary>
    public string? Prefix => prefix;

    /// <summary>The file's <c>library:</c> key (module-based languages), set by <see cref="Build"/>.</summary>
    public string? LibraryKey => libraryKey;

    /// <summary>Entity key of every declaration that became an entity (not impl/extension/companion blocks), set by <see cref="Build"/>.</summary>
    public IReadOnlyDictionary<CodeDeclaration, string> Keys => keys;

    public void Build(List<CodeDeclaration> declarations, List<CodeDeclaration> blocks, CancellationToken cancellationToken) =>
        Build(declarations, blocks, structureOnly: false, cancellationToken);

    /// <param name="structureOnly">Only entities and relations: no sections, chunks or title (the call graph needs the keys only).</param>
    public void Build(List<CodeDeclaration> declarations, List<CodeDeclaration> blocks, bool structureOnly, CancellationToken cancellationToken)
    {
        var ns = NamespaceOf();
        prefix = profile.Prefix switch
        {
            SymbolPrefix.ModulePath => moduleId,
            // Perl files without a package statement are scripts: their subs belong to the file.
            SymbolPrefix.Namespace => ns ?? (profile.Id == "perl" ? moduleId : null),
            _ => null,
        };

        if (profile.EmitsLibrary)
        {
            libraryKey = CodeModules.LibraryKey(moduleId);
            analysis.Entities.Add(new ExtractedEntity
            {
                Key = libraryKey, Kind = EntityKinds.Library, Name = System.IO.Path.GetFileNameWithoutExtension(path) is { Length: > 0 } stem ? stem : System.IO.Path.GetFileName(path),
                QualifiedName = moduleId, StartLine = 1, EndLine = lastLine, Certainty = fact,
                Properties = AnalysisFactory.Props(("language", language.Id), ("namespace", ns)),
            });
        }

        foreach (var declaration in declarations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddEntity(declaration, ns);
        }
        analysis.Entities.AddRange(entities.Values.OrderBy(e => e.Index).Select(e => e.Entity));
        foreach (var declaration in declarations) AddBaseRelations(declaration);
        AddImports();
        if (structureOnly) return;

        var all = declarations.Concat(blocks).OrderBy(d => d.StartLine).ToList();
        AddSections(all);
        analysis.Chunks = BuildChunks(all);
        analysis.Title = Title(declarations);
    }

    private string? NamespaceOf()
    {
        if (profile.NamespaceStatement is null) return null;
        for (var line = 1; line <= Math.Min(source.LineCount, lastLine); line++)
        {
            var code = source.Code[line - 1];
            if (code.Length == 0 || code.Length > 500) continue;
            var match = profile.NamespaceStatement.Match(code);
            if (match.Success) return Qualify(match.Groups["name"].Value);
        }
        return null;
    }

    /// <summary>Source separators (<c>::</c>, <c>\</c>) become dots.</summary>
    private string Qualify(string name)
    {
        var result = name.Trim();
        foreach (var separator in profile.NameSeparators) result = result.Replace(separator, ".", StringComparison.Ordinal);
        return result.Trim('.');
    }

    /// <summary>Display path of a declaration without the file prefix ("OrderService.save").</summary>
    private string QualifiedName(CodeDeclaration declaration)
    {
        var parts = new List<string>();
        var ownerName = declaration.Owner is { } owner && !declaration.IsTransparent ? Qualify(StripGenerics(owner)) : null;
        var inType = false;
        for (var parent = declaration.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent.IsBlock) continue;
            if (parent.IsTransparent)
            {
                // Companion objects are part of the enclosing type; impl/extension blocks name the type they extend.
                if (parent.Kind != "companion" && parent.Owner is { } target) parts.Insert(0, Qualify(StripGenerics(target)));
                inType = true;
                continue;
            }
            inType |= !parent.IsNamespace;
            parts.Insert(0, Qualify(parent.Name));
        }
        // Out-of-line members (`double model::Order::total()`, Go receivers) belong to the owner type in the enclosing namespaces.
        if (ownerName is not null && !inType) parts.Add(ownerName);
        parts.Add(Qualify(declaration.Name));
        return string.Join('.', parts);
    }

    private static string StripGenerics(string name)
    {
        var angle = name.IndexOf('<');
        return angle > 0 ? name[..angle] : name;
    }

    private string KeyFor(string kind, string qualifiedName)
    {
        var body = prefix is null ? qualifiedName : prefix + "." + qualifiedName;
        var keyKind = EntityKinds.TypeKinds.Contains(kind) || kind == LanguageProfiles.Typedef ? "type" : kind;
        return keyKind + ":" + EntityKey.Normalize(body);
    }

    private string? ContainerKeyOf(CodeDeclaration declaration)
    {
        var parent = declaration.Parent;
        while (parent is { IsBlock: true }) parent = parent.Parent;
        if (parent is { IsTransparent: true }) return parent.Owner is { } target ? KeyFor(EntityKinds.Class, TypePathOf(parent, target)) : null;
        if (declaration.Owner is { } owner && declaration.Kind is EntityKinds.Method or EntityKinds.Constructor && parent is null or { IsNamespace: true })
            return KeyFor(EntityKinds.Class, TypePathOf(declaration, owner)); // Go receivers, out-of-line C++ members
        if (parent is not null) return keys.GetValueOrDefault(parent);
        return libraryKey;
    }

    /// <summary>Qualified path of the type an impl/extension block extends (its enclosing namespaces + the target name).</summary>
    private string TypePathOf(CodeDeclaration block, string owner)
    {
        var parts = new List<string>();
        for (var parent = block.Parent; parent is not null; parent = parent.Parent)
        {
            if (!parent.IsBlock && !parent.IsTransparent) parts.Insert(0, Qualify(parent.Name));
        }
        if (block.Kind != "companion") parts.Add(Qualify(StripGenerics(owner))); // a companion's owner is its enclosing type
        return string.Join('.', parts);
    }

    private void AddEntity(CodeDeclaration declaration, string? ns)
    {
        if (declaration.IsTransparent || declaration.IsBlock) return;
        var qualified = QualifiedName(declaration);
        var key = KeyFor(declaration.Kind, qualified);
        keys[declaration] = key;
        var entity = new ExtractedEntity
        {
            Key = key,
            Kind = declaration.Kind,
            Name = LastName(declaration.Name),
            QualifiedName = prefix is null ? qualified : prefix + "." + qualified,
            StartLine = declaration.StartLine,
            EndLine = Math.Max(declaration.StartLine, declaration.EndLine),
            Certainty = fact,
            ContainerKey = ContainerKeyOf(declaration),
            Signature = Signature(declaration),
            Properties = AnalysisFactory.Props(
                ("language", language.Id),
                ("declaration", declaration.Declaration),
                ("receiver", declaration.Receiver),
                ("namespace", ns),
                ("body", declaration.HasBody || !declaration.IsCallable ? null : "false")),
        };
        // Overloads and forward declarations share a key: keep the one with a body (the definition), else the first.
        if (entities.TryGetValue(key, out var existing))
        {
            if (!existing.HasBody && declaration.HasBody) entities[key] = (entity, true, existing.Index);
            return;
        }
        entities[key] = (entity, declaration.HasBody, entities.Count);
    }

    private string LastName(string name)
    {
        var qualified = Qualify(name);
        var dot = qualified.LastIndexOf('.');
        return dot >= 0 ? qualified[(dot + 1)..] : qualified;
    }

    private static string Signature(CodeDeclaration declaration)
    {
        var header = declaration.Header;
        var brace = header.IndexOf('{');
        if (brace > 0) header = header[..brace];
        header = Regex.Replace(header, @"\s+", " ").Trim().TrimEnd(':').Trim();
        return header.Length > 200 ? header[..200] : header;
    }

    private void AddBaseRelations(CodeDeclaration declaration)
    {
        if (declaration.Bases.Count == 0) return;
        string? from;
        if (declaration.IsTransparent) from = declaration.Owner is { } owner ? KeyFor(EntityKinds.Class, TypePathOf(declaration, owner)) : null;
        else from = keys.GetValueOrDefault(declaration);
        if (from is null) return;
        foreach (var (name, kind) in declaration.Bases)
        {
            var target = Qualify(StripGenerics(name.Trim()));
            if (target.Length == 0 || !char.IsLetter(target[0]) && target[0] != '_') continue;
            analysis.Relations.Add(new ExtractedRelation
            {
                FromKey = from,
                ToKey = "type:" + EntityKey.Normalize(target),
                Kind = kind,
                Certainty = fact,
                Line = declaration.DeclarationLine,
                Properties = AnalysisFactory.Props(("resolution", "syntactic"), ("language", language.Id)),
            });
        }
    }

    private void AddImports()
    {
        var from = libraryKey ?? context.DocumentKey;
        foreach (var import in CodeModules.Imports(source, profile, path, moduleId, 1, lastLine))
        {
            if (string.Equals(import.Key, libraryKey, StringComparison.Ordinal)) continue;
            analysis.Relations.Add(new ExtractedRelation
            {
                FromKey = from,
                ToKey = import.Key,
                Kind = RelationKinds.Imports,
                Certainty = fact,
                Line = import.Line,
                Properties = AnalysisFactory.Props(("specifier", import.Specifier), ("names", import.Names), ("language", language.Id)),
            });
        }
    }

    private static int Level(CodeDeclaration declaration)
    {
        var level = 1;
        for (var parent = declaration.Parent; parent is not null; parent = parent.Parent) level++;
        return level;
    }

    private string Label(CodeDeclaration declaration) => declaration.Kind switch
    {
        "impl" => declaration.Trait is { } trait ? $"impl {trait} for {declaration.Name}" : "impl " + declaration.Name,
        "extension" => "extension " + declaration.Name,
        "companion" => "companion object",
        "block" => declaration.Name,
        _ => Qualify(declaration.Name),
    };

    private string HeadingPath(CodeDeclaration declaration)
    {
        var parts = new List<string>();
        for (var current = declaration; current is not null; current = current.Parent) parts.Insert(0, Label(current));
        return string.Join(" > ", parts);
    }

    private void AddSections(List<CodeDeclaration> declarations)
    {
        foreach (var declaration in declarations)
        {
            var start = declaration.IsBlock || declaration.IsTransparent ? declaration.DeclarationLine : declaration.StartLine;
            analysis.Sections.Add(new ExtractedSection(null, Label(declaration), Level(declaration), start, Math.Max(start, declaration.EndLine)));
        }
    }

    private List<ExtractedChunk> BuildChunks(List<CodeDeclaration> declarations)
    {
        if (declarations.Count == 0)
            return DocumentLines.ParagraphChunks(lines, lastLine, context.ChunkTargetCharacters, context.ChunkMaxCharacters);
        var boundaries = new List<ChunkSegment>();
        var fileName = System.IO.Path.GetFileName(path);
        if (declarations.All(d => d.LeadingLine > 1)) boundaries.Add(new ChunkSegment(1, 0, fileName, StartsNewChunk: true));
        var starts = declarations.Select(d => Math.Max(1, d.LeadingLine)).Order().ToArray();
        var first = true;
        var afterContainer = false;
        foreach (var declaration in declarations)
        {
            var top = declaration.Parent is null;
            var container = declaration.IsTypeLike || declaration.IsNamespace || declaration.IsBlock;
            // Types, namespaces and blocks start a chunk; small functions merge, but neither into the import header nor into the
            // closing lines of a type (they would get the wrong heading path).
            var startsNew = top && (container || first || afterContainer);
            if (top)
            {
                first = false;
                afterContainer = container;
            }
            boundaries.Add(new ChunkSegment(Math.Max(1, declaration.LeadingLine), 0, HeadingPath(declaration), StartsNewChunk: startsNew));
            // Code after a declaration (top-level statements, the rest of the enclosing type) is not part of it; blank lines up to
            // the next declaration are.
            var after = declaration.EndLine + 1;
            var next = Array.Find(starts, s => s > declaration.EndLine);
            var gapEnd = next > 0 ? next - 1 : lastLine;
            if (after <= lastLine && HasCode(after, gapEnd))
                boundaries.Add(new ChunkSegment(after, 0, declaration.Parent is { } parent ? HeadingPath(parent) : fileName));
        }
        return ChunkBuilder.Build(lines, ToSegments(boundaries), context.ChunkTargetCharacters, context.ChunkMaxCharacters);
    }

    private bool HasCode(int from, int to)
    {
        for (var line = from; line <= to && line <= lines.Length; line++)
        {
            if (!string.IsNullOrWhiteSpace(lines[line - 1])) return true;
        }
        return false;
    }

    /// <summary>Boundary start lines → contiguous segments covering the file (a later boundary at the same line wins).</summary>
    private List<ChunkSegment> ToSegments(List<ChunkSegment> boundaries)
    {
        var ordered = boundaries
            .Select((b, i) => (b, i))
            .GroupBy(x => x.b.StartLine)
            .Select(g => g.OrderByDescending(x => x.b.HeadingPath?.Length ?? 0).ThenBy(x => x.i).First().b)
            .OrderBy(b => b.StartLine)
            .ToList();
        var segments = new List<ChunkSegment>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            var start = ordered[i].StartLine;
            var end = i + 1 < ordered.Count ? ordered[i + 1].StartLine - 1 : lastLine;
            if (end < start) continue;
            segments.Add(ordered[i] with { EndLine = end });
        }
        return segments;
    }

    private string Title(List<CodeDeclaration> declarations)
    {
        var fileName = System.IO.Path.GetFileName(path);
        // order-service.ts, order.service.ts, order_service.py and OrderService.java all name the type OrderService.
        var stem = Simplify(System.IO.Path.GetFileNameWithoutExtension(path));
        var types = declarations.Where(d => !d.IsTransparent && !d.IsBlock && EntityKinds.TypeKinds.Contains(d.Kind) && Level(d) <= 2).ToList();
        var match = types.FirstOrDefault(t => string.Equals(Simplify(LastName(t.Name)), stem, StringComparison.OrdinalIgnoreCase));
        return match is not null ? LastName(match.Name) : fileName;

        static string Simplify(string name) => name.Replace("_", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal).Replace(".", "", StringComparison.Ordinal);
    }
}
