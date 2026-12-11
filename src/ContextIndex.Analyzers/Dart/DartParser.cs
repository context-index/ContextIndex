// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using System.Text.RegularExpressions;

namespace ContextIndex.Analyzers.Dart;

/// <summary>
/// Tolerant recursive-descent parser for the declaration structure of a Dart file: directives, types, members and
/// their exact line ranges. Function bodies and initializers are skipped by bracket matching (they are kept as token
/// ranges for usage analysis). On malformed input the parser reports a <see cref="DartSyntaxDiagnostic"/> and resumes
/// at the next <c>;</c> or <c>}</c> of the current nesting depth, or at the next obvious top-level declaration
/// (<c>class</c>/<c>enum</c> anywhere, other declaration keywords at column 0). Runs in linear time and never throws.
/// </summary>
public sealed partial class DartParser
{
    private const int MaxTypeDepth = 64;
    private const int MaxDiagnostics = 200;
    private const int MaxSignatureLength = 400;
    private const int MaxModifierRun = 8;
    /// <summary>Upper bound (in tokens) for speculative lookahead, keeping the parser linear on pathological input.</summary>
    private const int MaxLookahead = 256;

    /// <summary>Dart reserved words (cannot be used as identifiers or type names; <c>void</c> is accepted as a type).</summary>
    internal static readonly HashSet<string> ReservedWords = new(StringComparer.Ordinal)
    {
        "assert", "break", "case", "catch", "class", "const", "continue", "default", "do", "else", "enum", "extends",
        "false", "final", "finally", "for", "if", "in", "is", "new", "null", "rethrow", "return", "super", "switch",
        "this", "throw", "true", "try", "var", "void", "while", "with",
    };

    private static readonly HashSet<string> ClassModifiers = new(StringComparer.Ordinal)
    { "abstract", "base", "final", "interface", "sealed", "mixin" };

    private static readonly HashSet<string> MemberModifiers = new(StringComparer.Ordinal)
    { "static", "external", "late", "final", "const", "var", "covariant", "factory", "abstract", "augment" };

    private readonly IReadOnlyList<DartToken> tokens;
    private readonly int count;
    private readonly DartToken eof;
    private readonly DartCompilationUnit unit;
    private readonly List<char> closers = [];
    private int p;
    private int lastStop;
    private int diagnosticCount;

    private DartParser(DartLexResult lex)
    {
        tokens = lex.Tokens;
        count = tokens.Count;
        var lastLine = Math.Max(1, lex.LineCount);
        var end = count > 0 ? tokens[count - 1].End : 0;
        eof = new DartToken { Kind = DartTokenKind.EndOfFile, Text = "", Start = end, End = end, Line = lastLine, EndLine = lastLine };
        unit = new DartCompilationUnit { Tokens = lex.Tokens, Comments = lex.Comments, LineCount = lastLine };
    }

    /// <summary>Lexes and parses Dart source.</summary>
    public static DartCompilationUnit Parse(string? text) => Parse(DartLexer.Lex(text));

    /// <summary>Parses an already lexed file. Lexer diagnostics are included in the result.</summary>
    public static DartCompilationUnit Parse(DartLexResult lex)
    {
        var parser = new DartParser(lex);
        foreach (var diagnostic in lex.Diagnostics) parser.Report(diagnostic.Message, diagnostic.Line);
        parser.ParseUnit();
        return parser.unit;
    }

    private readonly record struct Leading(string? Doc, int DocLine, List<DartAnnotation> Annotations, int StartLine);

    // ───────────────────────── token helpers ─────────────────────────

    private DartToken Cur => p < count ? tokens[p] : eof;

    private DartToken Peek(int k)
    {
        var i = p + k;
        return i >= 0 && i < count ? tokens[i] : eof;
    }

    private DartToken At(int i) => i >= 0 && i < count ? tokens[i] : eof;

    private bool CurIs(string text) => Cur.Is(text);

    private bool PeekIs(int k, string text) => Peek(k).Is(text);

    private int PrevLine => p > 0 ? At(Math.Min(p, count) - 1).EndLine : 1;

    private void Report(string message, int line)
    {
        diagnosticCount++;
        if (diagnosticCount <= MaxDiagnostics) unit.Diagnostics.Add(new DartSyntaxDiagnostic(message, line));
        else if (diagnosticCount == MaxDiagnostics + 1)
            unit.Diagnostics.Add(new DartSyntaxDiagnostic("Too many syntax errors; further diagnostics are suppressed.", line));
    }

    private static bool IsName(DartToken token) => token.IsIdentifier && !ReservedWords.Contains(token.Text);

    // ───────────────────────── compilation unit ─────────────────────────

    private void ParseUnit()
    {
        while (p < count)
        {
            var before = p;
            ParseTopLevel();
            if (p == before)
            {
                Report($"Unexpected token '{Cur.Text}'.", Cur.Line);
                p++;
            }
        }
    }

    private void ParseTopLevel()
    {
        var leading = ParseLeading();
        if (p >= count) return;
        var tok = Cur;
        var first = p;
        if (tok.IsIdentifier)
        {
            switch (tok.Text)
            {
                case "library" when Peek(1).IsIdentifier || PeekIs(1, ";"):
                    ParseLibraryDirective(leading);
                    return;
                case "import" or "export" when Peek(1).Kind == DartTokenKind.String:
                    ParseImportExport(leading);
                    return;
                case "part" when Peek(1).Kind == DartTokenKind.String || PeekIs(1, "of"):
                    ParsePart(leading);
                    return;
                case "typedef" when Peek(1).IsIdentifier:
                    ParseTypedef(leading, first);
                    return;
                case "enum":
                    ParseEnum(leading, first);
                    return;
                case "extension" when Peek(1).IsIdentifier || PeekIs(1, "<"):
                    ParseExtension(leading, first);
                    return;
            }
            if (TryParseClassOrMixin(leading, first)) return;
        }
        if (tok.Is(";"))
        {
            p++;
            return;
        }
        if (tok.Is("}") || tok.Is(")") || tok.Is("]"))
        {
            Report($"Unexpected '{tok.Text}'.", tok.Line);
            p++;
            return;
        }
        if (tok.Is("{"))
        {
            Report("Unexpected block at top level.", tok.Line);
            var close = FindClosing(p);
            p = close >= 0 ? close + 1 : Math.Max(lastStop, p + 1);
            return;
        }
        var members = new List<DartMemberDeclaration>();
        ParseMember(null, members, leading);
        unit.Declarations.AddRange(members);
    }

    private Leading ParseLeading()
    {
        var doc = Cur.DocComment;
        var docLine = Cur.DocCommentLine;
        var annotations = ParseAnnotations();
        if (doc is null && Cur.DocComment is not null)
        {
            doc = Cur.DocComment;
            docLine = Cur.DocCommentLine;
        }
        var startLine = annotations.Count > 0 ? annotations[0].Line : Cur.Line;
        return new Leading(doc, docLine, annotations, startLine);
    }

    private T Init<T>(T decl, DartDeclarationKind kind, Leading leading, int first) where T : DartDeclaration
    {
        decl.Kind = kind;
        decl.FirstToken = first;
        decl.StartLine = leading.StartLine;
        decl.DocComment = leading.Doc;
        decl.LeadingLine = leading.Doc is not null && leading.DocLine > 0 ? Math.Min(leading.DocLine, leading.StartLine) : leading.StartLine;
        decl.Annotations.AddRange(leading.Annotations);
        return decl;
    }

    // ───────────────────────── directives ─────────────────────────

    private void ParseLibraryDirective(Leading leading)
    {
        var directive = new DartDirective { Kind = DartDirectiveKind.Library, StartLine = leading.StartLine };
        p++;
        directive.Name = ParseDottedName();
        unit.LibraryName ??= directive.Name;
        unit.LibraryDocComment ??= leading.Doc;
        ExpectDirectiveEnd(directive);
        unit.Directives.Add(directive);
    }

    private void ParseImportExport(Leading leading)
    {
        var directive = new DartDirective
        {
            Kind = Cur.Text == "import" ? DartDirectiveKind.Import : DartDirectiveKind.Export,
            StartLine = leading.StartLine,
        };
        p++;
        directive.Uri = ReadStringLiteral();
        while (CurIs("if") && PeekIs(1, "("))
        {
            var line = Cur.Line;
            var open = p + 1;
            var close = FindClosing(open);
            if (close < 0)
            {
                Report("Unterminated import condition.", line);
                p = Math.Max(lastStop, open + 1);
                break;
            }
            var condition = JoinTokens(open + 1, close - 1);
            p = close + 1;
            var uri = ReadStringLiteral();
            if (uri is not null) directive.Configurations.Add(new DartImportConfiguration(condition, uri, line));
        }
        while (true)
        {
            if (CurIs("deferred") && PeekIs(1, "as"))
            {
                directive.Deferred = true;
                p++;
                continue;
            }
            if (CurIs("as") && Peek(1).IsIdentifier)
            {
                directive.Prefix = Peek(1).Text;
                p += 2;
                continue;
            }
            if (CurIs("show") || CurIs("hide"))
            {
                var list = CurIs("show") ? directive.Show : directive.Hide;
                p++;
                while (Cur.IsIdentifier)
                {
                    list.Add(Cur.Text);
                    p++;
                    if (!CurIs(",")) break;
                    p++;
                }
                continue;
            }
            break;
        }
        ExpectDirectiveEnd(directive);
        unit.Directives.Add(directive);
    }

    private void ParsePart(Leading leading)
    {
        var startLine = leading.StartLine;
        p++;
        DartDirective directive;
        if (CurIs("of"))
        {
            p++;
            directive = new DartDirective { Kind = DartDirectiveKind.PartOf, StartLine = startLine };
            if (Cur.Kind == DartTokenKind.String) directive.Uri = ReadStringLiteral();
            else directive.Name = ParseDottedName();
        }
        else
        {
            directive = new DartDirective { Kind = DartDirectiveKind.Part, StartLine = startLine, Uri = ReadStringLiteral() };
        }
        ExpectDirectiveEnd(directive);
        unit.Directives.Add(directive);
    }

    private void ExpectDirectiveEnd(DartDirective directive)
    {
        if (CurIs(";"))
        {
            directive.EndLine = Cur.Line;
            p++;
            return;
        }
        directive.EndLine = Math.Max(directive.StartLine, PrevLine);
        Report("Expected ';' after directive.", directive.EndLine);
        if (p < count && p > 0 && Cur.Line == At(p - 1).EndLine) SkipToRecoveryPoint();
    }

    private string? ParseDottedName()
    {
        if (!Cur.IsIdentifier) return null;
        var sb = new StringBuilder(Cur.Text);
        p++;
        while (CurIs(".") && Peek(1).IsIdentifier)
        {
            sb.Append('.').Append(Peek(1).Text);
            p += 2;
        }
        return sb.ToString();
    }

    private string? ReadStringLiteral()
    {
        if (Cur.Kind != DartTokenKind.String) return null;
        var sb = new StringBuilder();
        while (Cur.Kind == DartTokenKind.String)
        {
            sb.Append(Cur.StringValue);
            p++;
        }
        return sb.ToString();
    }

    // ───────────────────────── annotations ─────────────────────────

    private List<DartAnnotation> ParseAnnotations()
    {
        List<DartAnnotation>? list = null;
        while (CurIs("@") && Peek(1).IsIdentifier)
        {
            var at = Cur;
            p++;
            var name = Cur.Text;
            p++;
            string? prefix = null;
            while (CurIs(".") && Peek(1).IsIdentifier)
            {
                prefix = prefix is null ? name : prefix + "." + name;
                name = Peek(1).Text;
                p += 2;
            }
            var annotation = new DartAnnotation { Name = name, Prefix = prefix, Line = at.Line, EndLine = At(p - 1).EndLine };
            (list ??= []).Add(annotation);
            if (CurIs("<") && Cur.Start == At(p - 1).End)
            {
                var save = p;
                if (!ParseTypeArguments([], 0)) p = save;
            }
            // Since Dart 3 (records) an argument list must follow the annotation name without whitespace.
            if (CurIs("(") && Cur.Start == At(p - 1).End)
            {
                var open = p;
                var close = FindClosing(open);
                if (close < 0)
                {
                    Report($"Unterminated arguments of annotation @{name}.", at.Line);
                    p = Math.Max(lastStop, open + 1);
                    annotation.EndLine = At(p - 1).EndLine;
                    break;
                }
                annotation.HasArguments = true;
                ParseAnnotationArguments(annotation, open + 1, close - 1);
                p = close + 1;
                annotation.EndLine = At(close).EndLine;
            }
        }
        return list ?? [];
    }

    private void ParseAnnotationArguments(DartAnnotation annotation, int from, int to)
    {
        var depth = 0;
        var segmentStart = from;
        for (var i = from; i <= to + 1; i++)
        {
            if (i == to + 1 || (depth == 0 && tokens[i].Is(",")))
            {
                AddAnnotationArgument(annotation, segmentStart, i - 1);
                segmentStart = i + 1;
                continue;
            }
            // Annotation arguments are constant expressions: '<' almost always opens type arguments (<String, int>{}).
            var tok = tokens[i];
            if (tok.Is("(") || tok.Is("[") || tok.Is("{") || tok.Is("<")) depth++;
            else if (tok.Is(")") || tok.Is("]") || tok.Is("}") || tok.Is(">")) depth = Math.Max(0, depth - 1);
        }
    }

    private void AddAnnotationArgument(DartAnnotation annotation, int from, int to)
    {
        if (to < from) return;
        string? name = null;
        if (tokens[from].IsIdentifier && from + 1 <= to && tokens[from + 1].Is(":"))
        {
            name = tokens[from].Text;
            from += 2;
        }
        if (to < from) return;
        string? value = null;
        var allStrings = true;
        for (var i = from; i <= to; i++)
        {
            if (tokens[i].Kind != DartTokenKind.String)
            {
                allStrings = false;
                break;
            }
        }
        if (allStrings)
        {
            var sb = new StringBuilder();
            for (var i = from; i <= to; i++) sb.Append(tokens[i].StringValue);
            value = sb.ToString();
        }
        annotation.Arguments.Add(new DartAnnotationArgument(name, value, JoinTokens(from, to)));
    }

    // ───────────────────────── types ─────────────────────────

    private DartTypeRef? TryParseType(int depth = 0)
    {
        if (depth > MaxTypeDepth || p >= count) return null;
        var start = p;
        var tok = Cur;
        DartTypeRef result;
        if (tok.Is("("))
        {
            var close = FindClosing(p);
            if (close < 0) return null;
            p = close + 1;
            result = new DartTypeRef { IsRecord = true, Line = tok.Line };
        }
        else if (tok.IsIdentifier && (!ReservedWords.Contains(tok.Text) || tok.Text == "void"))
        {
            p++;
            result = new DartTypeRef { Name = tok.Text, Line = tok.Line };
            if (CurIs(".") && Peek(1).IsIdentifier && tok.Text != "Function")
            {
                result.Prefix = tok.Text;
                result.Name = Peek(1).Text;
                p += 2;
            }
            if (CurIs("<") && !ParseTypeArguments(result.TypeArguments, depth))
            {
                p = start;
                return null;
            }
            if (result is { Name: "Function", Prefix: null } && CurIs("("))
            {
                if (!SkipFunctionTypeParameters())
                {
                    p = start;
                    return null;
                }
                result.IsFunctionType = true;
            }
        }
        else
        {
            return null;
        }
        if (CurIs("?"))
        {
            result.IsNullable = true;
            p++;
        }
        while (CurIs("Function") && (PeekIs(1, "(") || PeekIs(1, "<")))
        {
            var save = p;
            p++;
            if (CurIs("<") && !ParseTypeArguments([], depth))
            {
                p = save;
                break;
            }
            if (!SkipFunctionTypeParameters())
            {
                p = save;
                break;
            }
            result = new DartTypeRef { Name = "Function", IsFunctionType = true, Line = result.Line };
            if (CurIs("?"))
            {
                result.IsNullable = true;
                p++;
            }
        }
        result.FirstToken = start;
        result.LastToken = p - 1;
        result.Text = JoinTokens(start, p - 1);
        return result;
    }

    private bool SkipFunctionTypeParameters()
    {
        if (!CurIs("(")) return false;
        var close = FindClosing(p);
        if (close < 0) return false;
        p = close + 1;
        return true;
    }

    private bool ParseTypeArguments(List<DartTypeRef> list, int depth)
    {
        if (!CurIs("<")) return false;
        var save = p;
        p++;
        while (true)
        {
            var argument = TryParseType(depth + 1);
            if (argument is null) break;
            list.Add(argument);
            if (CurIs(","))
            {
                p++;
                continue;
            }
            if (CurIs(">"))
            {
                p++;
                return true;
            }
            break;
        }
        p = save;
        list.Clear();
        return false;
    }

    private void ParseTypeParameters(DartDeclaration decl)
    {
        if (!CurIs("<")) return;
        var save = p;
        var line = Cur.Line;
        p++;
        var list = new List<DartTypeParameter>();
        while (true)
        {
            ParseAnnotations();
            if (!IsName(Cur)) break;
            var name = Cur.Text;
            p++;
            DartTypeRef? bound = null;
            if (CurIs("extends"))
            {
                p++;
                bound = TryParseType();
                if (bound is null) break;
            }
            list.Add(new DartTypeParameter(name, bound));
            if (CurIs(","))
            {
                p++;
                continue;
            }
            if (CurIs(">"))
            {
                p++;
                decl.TypeParameters.AddRange(list);
                return;
            }
            break;
        }
        Report("Malformed type parameter list.", line);
        p = save;
        var depth = 0;
        while (p < count)
        {
            var tok = Cur;
            if (tok.Is("<")) depth++;
            else if (tok.Is(">"))
            {
                depth--;
                if (depth <= 0)
                {
                    p++;
                    return;
                }
            }
            else if (tok.Is("{") || tok.Is(";") || tok.Is("(") || tok.Is("}")) return;
            p++;
        }
    }

    private void ParseTypeList(List<DartTypeRef> list, string clause)
    {
        while (true)
        {
            var type = TryParseType();
            if (type is null)
            {
                Report($"Expected a type after '{clause}'.", Cur.Line);
                return;
            }
            list.Add(type);
            if (!CurIs(",")) return;
            p++;
        }
    }

    // ───────────────────────── type declarations ─────────────────────────

    private bool TryParseClassOrMixin(Leading leading, int first)
    {
        var q = p;
        var run = 0;
        while (run < MaxModifierRun && At(q).IsIdentifier && ClassModifiers.Contains(At(q).Text))
        {
            q++;
            run++;
        }
        if (At(q).Is("class"))
        {
            var modifiers = Texts(p, q - 1);
            p = q;
            ParseClass(leading, first, modifiers);
            return true;
        }
        if (q > p && At(q - 1).Is("mixin") && IsName(At(q)))
        {
            var modifiers = Texts(p, q - 2);
            p = q - 1;
            ParseMixin(leading, first, modifiers);
            return true;
        }
        return false;
    }

    private List<string> Texts(int from, int to)
    {
        var list = new List<string>();
        for (var i = from; i <= to; i++) list.Add(tokens[i].Text);
        return list;
    }

    private void ParseClass(Leading leading, int first, List<string> modifiers)
    {
        var keywordLine = Cur.Line;
        p++; // class
        var decl = Init(new DartTypeDeclaration(), DartDeclarationKind.Class, leading, first);
        decl.Modifiers.AddRange(modifiers);
        if (!IsName(Cur))
        {
            Report("Expected a class name.", keywordLine);
            SkipToRecoveryPoint();
            return;
        }
        decl.Name = Cur.Text;
        p++;
        ParseTypeParameters(decl);
        if (CurIs("="))
        {
            decl.IsMixinApplication = true;
            p++;
            decl.ExtendsType = TryParseType();
            ParseTypeClauses(decl);
            decl.Signature = Signature(first, p - 1);
            if (CurIs(";"))
            {
                decl.LastToken = p;
                decl.EndLine = Cur.Line;
                p++;
            }
            else
            {
                Report($"Expected ';' after mixin application {decl.Name}.", PrevLine);
                decl.LastToken = p - 1;
                decl.EndLine = PrevLine;
            }
            unit.Declarations.Add(decl);
            return;
        }
        ParseTypeClauses(decl);
        decl.Signature = Signature(first, p - 1);
        ParseTypeBody(decl, isEnum: false);
        unit.Declarations.Add(decl);
    }

    private void ParseMixin(Leading leading, int first, List<string> modifiers)
    {
        p++; // mixin
        var decl = Init(new DartTypeDeclaration(), DartDeclarationKind.Mixin, leading, first);
        decl.Modifiers.AddRange(modifiers);
        decl.Name = Cur.Text;
        p++;
        ParseTypeParameters(decl);
        ParseTypeClauses(decl);
        decl.Signature = Signature(first, p - 1);
        ParseTypeBody(decl, isEnum: false);
        unit.Declarations.Add(decl);
    }

    private void ParseEnum(Leading leading, int first)
    {
        var keywordLine = Cur.Line;
        p++; // enum
        var decl = Init(new DartTypeDeclaration(), DartDeclarationKind.Enum, leading, first);
        if (!IsName(Cur))
        {
            Report("Expected an enum name.", keywordLine);
            SkipToRecoveryPoint();
            return;
        }
        decl.Name = Cur.Text;
        p++;
        ParseTypeParameters(decl);
        ParseTypeClauses(decl);
        decl.Signature = Signature(first, p - 1);
        ParseTypeBody(decl, isEnum: true);
        unit.Declarations.Add(decl);
    }

    private void ParseExtension(Leading leading, int first)
    {
        p++; // extension
        if (CurIs("type") && !PeekIs(1, "on") && (Peek(1).IsIdentifier))
        {
            ParseExtensionType(leading, first);
            return;
        }
        var decl = Init(new DartTypeDeclaration(), DartDeclarationKind.Extension, leading, first);
        if (IsName(Cur) && !CurIs("on"))
        {
            decl.Name = Cur.Text;
            p++;
        }
        else
        {
            decl.IsUnnamed = true;
        }
        ParseTypeParameters(decl);
        if (CurIs("on"))
        {
            p++;
            var on = TryParseType();
            if (on is not null) decl.On.Add(on);
            else Report("Expected a type after 'on'.", Cur.Line);
        }
        else
        {
            Report("Expected 'on' in extension declaration.", Cur.Line);
        }
        ParseTypeClauses(decl);
        decl.Signature = Signature(first, p - 1);
        ParseTypeBody(decl, isEnum: false);
        unit.Declarations.Add(decl);
    }

    private void ParseExtensionType(Leading leading, int first)
    {
        p++; // type
        var decl = Init(new DartTypeDeclaration(), DartDeclarationKind.ExtensionType, leading, first);
        if (CurIs("const"))
        {
            decl.Modifiers.Add("const");
            p++;
        }
        if (!IsName(Cur))
        {
            Report("Expected an extension type name.", Cur.Line);
            SkipToRecoveryPoint();
            return;
        }
        decl.Name = Cur.Text;
        p++;
        ParseTypeParameters(decl);
        if (CurIs(".") && Peek(1).IsIdentifier) p += 2;
        if (CurIs("("))
        {
            var open = p;
            var close = FindClosing(open);
            if (close < 0)
            {
                Report("Unterminated extension type representation.", Cur.Line);
                p = Math.Max(lastStop, open + 1);
            }
            else
            {
                decl.Representation = JoinTokens(open + 1, close - 1);
                p = open + 1;
                ParseAnnotations();
                while (CurIs("final") || CurIs("covariant")) p++;
                decl.RepresentationType = TryParseType();
                p = close + 1;
            }
        }
        else
        {
            Report("Expected '(' with the representation of the extension type.", Cur.Line);
        }
        ParseTypeClauses(decl);
        decl.Signature = Signature(first, p - 1);
        ParseTypeBody(decl, isEnum: false);
        unit.Declarations.Add(decl);
    }

    private void ParseTypeClauses(DartTypeDeclaration decl)
    {
        while (true)
        {
            if (CurIs("extends"))
            {
                p++;
                var type = TryParseType();
                if (type is null)
                {
                    Report("Expected a type after 'extends'.", Cur.Line);
                    return;
                }
                decl.ExtendsType = type;
                continue;
            }
            if (CurIs("with"))
            {
                p++;
                ParseTypeList(decl.With, "with");
                continue;
            }
            if (CurIs("implements"))
            {
                p++;
                ParseTypeList(decl.Implements, "implements");
                continue;
            }
            if (CurIs("on") && decl.Kind == DartDeclarationKind.Mixin)
            {
                p++;
                ParseTypeList(decl.On, "on");
                continue;
            }
            return;
        }
    }

    private void ParseTypeBody(DartTypeDeclaration decl, bool isEnum)
    {
        if (!CurIs("{"))
        {
            Report($"Expected '{{' to start the body of {decl.Name}.", Math.Max(decl.StartLine, PrevLine));
            decl.LastToken = Math.Max(decl.FirstToken, p - 1);
            decl.EndLine = Math.Max(decl.StartLine, PrevLine);
            if (p < count && !IsTopLevelStartAt(p)) SkipToRecoveryPoint();
            return;
        }
        var openLine = Cur.Line;
        p++;
        if (isEnum) ParseEnumValues(decl);
        while (true)
        {
            if (p >= count)
            {
                Report($"Missing '}}' to close {decl.Name} (opened at line {openLine}).", openLine);
                decl.LastToken = count - 1;
                decl.EndLine = Math.Max(decl.StartLine, At(count - 1).EndLine);
                return;
            }
            var tok = Cur;
            if (tok.Is("}"))
            {
                decl.LastToken = p;
                decl.EndLine = tok.Line;
                p++;
                return;
            }
            if (tok.Is(";"))
            {
                p++;
                continue;
            }
            var memberStart = p;
            var leading = ParseLeading();
            if (p >= count || IsTopLevelStartAt(p))
            {
                p = memberStart;
                Report($"Missing '}}' to close {decl.Name} (opened at line {openLine}).", openLine);
                decl.LastToken = p - 1;
                decl.EndLine = Math.Max(decl.StartLine, PrevLine);
                return;
            }
            ParseMember(decl, decl.Members, leading);
            if (p == memberStart)
            {
                Report($"Unexpected token '{tok.Text}' in {decl.Name}.", tok.Line);
                p++;
            }
        }
    }

    private void ParseEnumValues(DartTypeDeclaration decl)
    {
        while (p < count)
        {
            if (CurIs("}")) return;
            if (CurIs(";"))
            {
                p++;
                return;
            }
            var valueStart = p;
            var leading = ParseLeading();
            if (!IsName(Cur) || IsTopLevelStartAt(p))
            {
                if (p >= count || IsTopLevelStartAt(p))
                {
                    p = valueStart;
                    return;
                }
                Report($"Unexpected token '{Cur.Text}' in enum values of {decl.Name}.", Cur.Line);
                SkipExpression(stopAtAnyComma: true);
                if (CurIs(",")) p++;
                else if (CurIs(";"))
                {
                    p++;
                    return;
                }
                if (p == valueStart) p++;
                continue;
            }
            var first = p;
            var value = Init(new DartMemberDeclaration(), DartDeclarationKind.EnumValue, leading, first);
            value.Name = Cur.Text;
            p++;
            if (CurIs("<"))
            {
                var save = p;
                if (!ParseTypeArguments([], 0)) p = save;
            }
            if (CurIs(".") && Peek(1).IsIdentifier) p += 2;
            if (CurIs("("))
            {
                var close = FindClosing(p);
                if (close < 0)
                {
                    Report($"Unterminated arguments of enum value {value.Name}.", Cur.Line);
                    p = Math.Max(lastStop, p + 1);
                }
                else
                {
                    p = close + 1;
                }
            }
            value.LastToken = p - 1;
            value.EndLine = At(p - 1).EndLine;
            value.Signature = Signature(first, p - 1);
            value.UsageRanges.Add((first, p - 1));
            decl.Members.Add(value);
            if (CurIs(","))
            {
                p++;
                continue;
            }
            if (CurIs(";"))
            {
                p++;
                return;
            }
            if (CurIs("}")) return;
            Report($"Expected ',' or ';' after enum value {value.Name}.", value.EndLine);
            return;
        }
    }

    private void ParseTypedef(Leading leading, int first)
    {
        p++; // typedef
        var decl = Init(new DartMemberDeclaration(), DartDeclarationKind.Typedef, leading, first);
        if (IsName(Cur) && IsNewStyleTypedef())
        {
            decl.Name = Cur.Text;
            p++;
            ParseTypeParameters(decl);
            if (CurIs("=")) p++;
            decl.Type = TryParseType();
            if (decl.Type is null) Report($"Expected a type in typedef {decl.Name}.", Cur.Line);
        }
        else
        {
            // Legacy function type alias: typedef [ReturnType] Name<T>(params);
            var returnType = TryParseType();
            if (IsName(Cur) && (PeekIs(1, "(") || PeekIs(1, "<")))
            {
                decl.Type = returnType;
                decl.Name = Cur.Text;
                p++;
            }
            else if (returnType is { Prefix: null, IsRecord: false } && CurIs("("))
            {
                decl.Name = returnType.Name;
            }
            else
            {
                Report("Malformed typedef.", At(first).Line);
                SkipToRecoveryPoint();
                return;
            }
            ParseTypeParameters(decl);
            if (CurIs("("))
            {
                var close = FindClosing(p);
                if (close < 0)
                {
                    Report($"Unterminated parameter list of typedef {decl.Name}.", Cur.Line);
                    p = Math.Max(lastStop, p + 1);
                }
                else
                {
                    decl.ParametersText = JoinTokens(p, close);
                    p = close + 1;
                }
            }
        }
        decl.Signature = Signature(first, p - 1);
        if (CurIs(";"))
        {
            decl.LastToken = p;
            p++;
        }
        else
        {
            Report($"Expected ';' after typedef {decl.Name}.", PrevLine);
            decl.LastToken = p - 1;
        }
        decl.EndLine = At(decl.LastToken).EndLine;
        decl.UsageRanges.Add((first, decl.LastToken));
        unit.Declarations.Add(decl);
    }

    /// <summary>At a typedef name: true for <c>Name = Type</c> or <c>Name&lt;...&gt; = Type</c>.</summary>
    private bool IsNewStyleTypedef()
    {
        if (PeekIs(1, "=")) return true;
        if (!PeekIs(1, "<")) return false;
        var depth = 0;
        for (var i = p + 1; i < count && i <= p + MaxLookahead; i++)
        {
            var tok = tokens[i];
            if (tok.Is("<")) depth++;
            else if (tok.Is(">"))
            {
                depth--;
                if (depth == 0) return At(i + 1).Is("=");
            }
            else if (tok.Is(";") || tok.Is("{") || tok.Is("}") || tok.Is("=")) return false;
        }
        return false;
    }

    // ───────────────────────── members ─────────────────────────

    private void ParseMember(DartTypeDeclaration? container, List<DartMemberDeclaration> sink, Leading leading)
    {
        if (p >= count) return;
        var first = p;
        var modifiers = new List<string>();
        while (Cur.IsIdentifier && MemberModifiers.Contains(Cur.Text) && (Peek(1).IsIdentifier || PeekIs(1, "(")))
        {
            if (Cur.Text == "const" && PeekIs(1, "(")) break;
            modifiers.Add(Cur.Text);
            p++;
        }
        var isFactory = modifiers.Contains("factory");
        if (container is not null && (isFactory || IsConstructorStart(container)))
        {
            ParseConstructor(container, sink, leading, first, modifiers);
            return;
        }
        if (TryParseAccessorOrOperator(container, sink, leading, first, modifiers, null)) return;

        DartTypeRef? type = null;
        var typeStart = p;
        if (!(Cur.IsIdentifier && IsNameFollower(Peek(1))))
        {
            type = TryParseType();
            if (type is null || !IsName(Cur))
            {
                p = typeStart;
                type = null;
            }
        }
        if (TryParseAccessorOrOperator(container, sink, leading, first, modifiers, type)) return;
        if (!IsName(Cur))
        {
            Report($"Unexpected token '{Cur.Text}' in declaration.", Cur.Line);
            SkipToRecoveryPoint();
            return;
        }
        var nameIndex = p;
        p++;
        if (CurIs("(") || CurIs("<"))
        {
            ParseFunctionRest(container, sink, leading, first, modifiers, type, nameIndex);
        }
        else if (CurIs("=") || CurIs(";") || CurIs(","))
        {
            ParseFieldsRest(container, sink, leading, first, modifiers, type, nameIndex);
        }
        else if (CurIs("=>") || CurIs("{"))
        {
            Report($"Expected a parameter list after '{tokens[nameIndex].Text}'.", Cur.Line);
            ParseFunctionRest(container, sink, leading, first, modifiers, type, nameIndex);
        }
        else
        {
            Report($"Unexpected token '{Cur.Text}' after '{tokens[nameIndex].Text}'.", Cur.Line);
            SkipToRecoveryPoint();
        }
    }

    private static bool IsNameFollower(DartToken next) =>
        next.Is("(") || next.Is("=") || next.Is(";") || next.Is(",") || next.Is("=>") || next.Is("{");

    private bool IsConstructorStart(DartTypeDeclaration container) =>
        container.Kind is DartDeclarationKind.Class or DartDeclarationKind.Enum or DartDeclarationKind.ExtensionType
        && Cur.IsIdentifier && string.Equals(Cur.Text, container.Name, StringComparison.Ordinal)
        && (PeekIs(1, "(") || (PeekIs(1, ".") && Peek(2).IsIdentifier && PeekIs(3, "(")));

    private bool TryParseAccessorOrOperator(DartTypeDeclaration? container, List<DartMemberDeclaration> sink, Leading leading,
        int first, List<string> modifiers, DartTypeRef? type)
    {
        if (CurIs("get") && IsName(Peek(1)))
        {
            p++;
            var getter = NewMember(container, DartDeclarationKind.Getter, leading, first, modifiers, type);
            getter.Name = Cur.Text;
            p++;
            if (CurIs("(")) ParseParameters(getter);
            FinishFunction(getter, first, sink);
            return true;
        }
        if (CurIs("set") && IsName(Peek(1)) && PeekIs(2, "("))
        {
            p++;
            var setter = NewMember(container, DartDeclarationKind.Setter, leading, first, modifiers, type);
            setter.Name = Cur.Text;
            p++;
            ParseParameters(setter);
            FinishFunction(setter, first, sink);
            return true;
        }
        if (CurIs("operator") && IsOperatorToken(Peek(1)))
        {
            p++;
            var symbol = new StringBuilder();
            while (Cur.Kind == DartTokenKind.Punctuation && !CurIs("(") && symbol.Length < 4)
            {
                symbol.Append(Cur.Text);
                p++;
            }
            var op = NewMember(container, DartDeclarationKind.Operator, leading, first, modifiers, type);
            op.OperatorSymbol = symbol.ToString();
            op.Name = "operator " + op.OperatorSymbol;
            ParseParameters(op);
            FinishFunction(op, first, sink);
            return true;
        }
        return false;
    }

    private static bool IsOperatorToken(DartToken token) =>
        token.Kind == DartTokenKind.Punctuation
        && !(token.Is("(") || token.Is(";") || token.Is("=") || token.Is(",") || token.Is(".") || token.Is("=>") || token.Is("{"));

    private DartMemberDeclaration NewMember(DartTypeDeclaration? container, DartDeclarationKind kind, Leading leading, int first,
        List<string> modifiers, DartTypeRef? type)
    {
        if (container is null && kind == DartDeclarationKind.Method) kind = DartDeclarationKind.Function;
        if (container is null && kind == DartDeclarationKind.Field) kind = DartDeclarationKind.Variable;
        var member = Init(new DartMemberDeclaration(), kind, leading, first);
        member.Modifiers.AddRange(modifiers);
        member.Type = type;
        return member;
    }

    private void ParseFunctionRest(DartTypeDeclaration? container, List<DartMemberDeclaration> sink, Leading leading, int first,
        List<string> modifiers, DartTypeRef? type, int nameIndex)
    {
        var member = NewMember(container, DartDeclarationKind.Method, leading, first, modifiers, type);
        member.Name = tokens[nameIndex].Text;
        ParseTypeParameters(member);
        if (CurIs("(")) ParseParameters(member);
        FinishFunction(member, first, sink);
    }

    /// <summary>Parses async modifiers and the body, then records signature, end line and usage range.</summary>
    private void FinishFunction(DartMemberDeclaration member, int first, List<DartMemberDeclaration> sink)
    {
        if (CurIs("async"))
        {
            p++;
            member.AsyncModifier = "async";
            if (CurIs("*"))
            {
                member.AsyncModifier = "async*";
                p++;
            }
        }
        else if (CurIs("sync") && PeekIs(1, "*"))
        {
            member.AsyncModifier = "sync*";
            p += 2;
        }
        member.Signature = Signature(first, p - 1);
        ParseFunctionBody(member);
        member.EndLine = Math.Max(member.StartLine, At(member.LastToken).EndLine);
        member.UsageRanges.Add((first, member.LastToken));
        sink.Add(member);
    }

    private void ParseParameters(DartMemberDeclaration member)
    {
        if (!CurIs("("))
        {
            Report($"Expected '(' after '{member.Name}'.", Cur.Line);
            return;
        }
        var line = Cur.Line;
        var close = FindClosing(p);
        if (close < 0)
        {
            Report($"Unterminated parameter list of '{member.Name}'.", line);
            p = Math.Max(lastStop, p + 1);
            return;
        }
        member.ParametersText = JoinTokens(p, close);
        p = close + 1;
    }

    private void ParseFunctionBody(DartMemberDeclaration member)
    {
        if (CurIs("{"))
        {
            var openLine = Cur.Line;
            var close = FindClosing(p);
            member.HasBody = true;
            if (close < 0)
            {
                Report($"Missing '}}' to close the body of '{member.Name}' (opened at line {openLine}).", openLine);
                p = Math.Max(lastStop, p + 1);
                member.LastToken = p - 1;
            }
            else
            {
                member.LastToken = close;
                p = close + 1;
            }
            return;
        }
        if (CurIs("=>"))
        {
            p++;
            member.HasBody = true;
            SkipExpression(stopAtAnyComma: false);
            if (CurIs(";"))
            {
                member.LastToken = p;
                p++;
            }
            else
            {
                member.LastToken = p - 1;
                Report($"Expected ';' after the expression body of '{member.Name}'.", PrevLine);
                if (p < count && Cur.Line == PrevLine && !CurIs("}")) SkipToRecoveryPoint();
            }
            return;
        }
        if (CurIs(";"))
        {
            member.LastToken = p;
            p++;
            return;
        }
        member.LastToken = Math.Max(member.FirstToken, p - 1);
        Report($"Expected a body or ';' for '{member.Name}'.", PrevLine);
        if (p < count && !CurIs("}") && !IsTopLevelStartAt(p)) SkipToRecoveryPoint();
    }

    private void ParseFieldsRest(DartTypeDeclaration? container, List<DartMemberDeclaration> sink, Leading leading, int first,
        List<string> modifiers, DartTypeRef? type, int nameIndex)
    {
        var typeEnd = nameIndex - 1;
        var current = nameIndex;
        var isFirst = true;
        while (true)
        {
            var field = NewMember(container, DartDeclarationKind.Field, leading, first, modifiers, type);
            field.Name = tokens[current].Text;
            if (!isFirst)
            {
                field.StartLine = tokens[current].Line;
                field.LeadingLine = field.StartLine;
                field.DocComment = null;
            }
            if (CurIs("="))
            {
                p++;
                SkipExpression(stopAtAnyComma: false, stopAtDeclaratorComma: true);
            }
            var declEnd = p - 1;
            var head = first <= typeEnd ? JoinTokens(first, typeEnd) + " " : "";
            field.Signature = NormalizeSignature(head + JoinTokens(current, declEnd));
            if (first <= typeEnd) field.UsageRanges.Add((first, typeEnd));
            field.UsageRanges.Add((current, declEnd));
            if (CurIs(",") && IsName(Peek(1)))
            {
                field.LastToken = declEnd;
                field.EndLine = At(declEnd).EndLine;
                sink.Add(field);
                p++;
                current = p;
                p++;
                isFirst = false;
                continue;
            }
            if (CurIs(";"))
            {
                field.LastToken = p;
                field.EndLine = Cur.Line;
                p++;
                sink.Add(field);
                return;
            }
            field.LastToken = declEnd;
            field.EndLine = At(declEnd).EndLine;
            sink.Add(field);
            Report($"Expected ';' after '{field.Name}'.", field.EndLine);
            if (p < count && Cur.Line == field.EndLine && !CurIs("}")) SkipToRecoveryPoint();
            return;
        }
    }

    private void ParseConstructor(DartTypeDeclaration container, List<DartMemberDeclaration> sink, Leading leading, int first,
        List<string> modifiers)
    {
        if (!IsName(Cur))
        {
            Report("Expected a constructor name.", Cur.Line);
            SkipToRecoveryPoint();
            return;
        }
        var member = NewMember(container, DartDeclarationKind.Constructor, leading, first, modifiers, null);
        var typeName = Cur.Text;
        p++;
        member.Name = typeName;
        if (CurIs(".") && Peek(1).IsIdentifier)
        {
            var named = Peek(1).Text;
            p += 2;
            if (named != "new") member.Name = typeName + "." + named;
        }
        ParseParameters(member);
        if (CurIs(":"))
        {
            p++;
            SkipInitializerList();
        }
        if (CurIs("="))
        {
            p++;
            member.RedirectTarget = TryParseType();
            member.Signature = Signature(first, p - 1);
            if (CurIs(";"))
            {
                member.LastToken = p;
                p++;
            }
            else
            {
                Report($"Expected ';' after redirecting constructor '{member.Name}'.", PrevLine);
                SkipExpression(stopAtAnyComma: false);
                member.LastToken = Math.Max(first, p - 1);
                if (CurIs(";"))
                {
                    member.LastToken = p;
                    p++;
                }
            }
        }
        else
        {
            member.Signature = Signature(first, p - 1);
            ParseFunctionBody(member);
        }
        member.EndLine = Math.Max(member.StartLine, At(member.LastToken).EndLine);
        member.UsageRanges.Add((first, member.LastToken));
        sink.Add(member);
    }

    // ───────────────────────── skipping / recovery ─────────────────────────

    /// <summary>
    /// Returns the index of the bracket closing the one at <paramref name="open"/>, or -1 when it is unbalanced
    /// (then <see cref="lastStop"/> holds the index where scanning stopped: a hard stop or the end of input).
    /// </summary>
    private int FindClosing(int open)
    {
        closers.Clear();
        for (var i = open; i < count; i++)
        {
            var tok = tokens[i];
            if (i > open && IsHardStopCandidate(tok) && IsHardStop(i))
            {
                lastStop = i;
                return -1;
            }
            if (tok.Kind == DartTokenKind.Punctuation && tok.Text.Length == 1)
            {
                var c = tok.Text[0];
                switch (c)
                {
                    case '(':
                        closers.Add(')');
                        continue;
                    case '[':
                        closers.Add(']');
                        continue;
                    case '{':
                        closers.Add('}');
                        continue;
                    case ')' or ']' or '}':
                        var idx = closers.LastIndexOf(c);
                        if (idx < 0) continue;
                        closers.RemoveRange(idx, closers.Count - idx);
                        if (closers.Count == 0) return i;
                        continue;
                }
            }
        }
        lastStop = count;
        return -1;
    }

    /// <summary>
    /// Skips an expression. Stops (without consuming) at a <c>;</c>, an unmatched closing bracket, a hard stop,
    /// or a comma at depth 0 (any comma, or only one that starts the next variable declarator).
    /// </summary>
    private void SkipExpression(bool stopAtAnyComma, bool stopAtDeclaratorComma = false)
    {
        var stack = new List<char>();
        while (p < count)
        {
            var tok = Cur;
            if (IsHardStopCandidate(tok) && IsHardStop(p)) return;
            if (tok.Kind == DartTokenKind.Punctuation && tok.Text.Length == 1)
            {
                var c = tok.Text[0];
                if (stack.Count == 0)
                {
                    if (c is ';' or '}' or ')' or ']') return;
                    if (c == ',' && (stopAtAnyComma || (stopAtDeclaratorComma && IsName(Peek(1)) && (PeekIs(2, "=") || PeekIs(2, ",") || PeekIs(2, ";")))))
                        return;
                }
                switch (c)
                {
                    case '(':
                        stack.Add(')');
                        break;
                    case '[':
                        stack.Add(']');
                        break;
                    case '{':
                        stack.Add('}');
                        break;
                    case ')' or ']' or '}':
                        var idx = stack.LastIndexOf(c);
                        if (idx >= 0) stack.RemoveRange(idx, stack.Count - idx);
                        break;
                }
            }
            p++;
        }
    }

    /// <summary>Skips a constructor initializer list; stops at the body <c>{</c>, <c>;</c>, <c>=</c>-redirect or a hard stop.</summary>
    private void SkipInitializerList()
    {
        var stack = new List<char>();
        while (p < count)
        {
            var tok = Cur;
            if (IsHardStopCandidate(tok) && IsHardStop(p)) return;
            if (tok.Kind == DartTokenKind.Punctuation && tok.Text.Length == 1)
            {
                var c = tok.Text[0];
                if (stack.Count == 0)
                {
                    if (c is ';' or '}' or ')' or ']') return;
                    if (c == '{' && !IsExpressionContext(At(p - 1))) return;
                }
                switch (c)
                {
                    case '(':
                        stack.Add(')');
                        break;
                    case '[':
                        stack.Add(']');
                        break;
                    case '{':
                        stack.Add('}');
                        break;
                    case ')' or ']' or '}':
                        var idx = stack.LastIndexOf(c);
                        if (idx >= 0) stack.RemoveRange(idx, stack.Count - idx);
                        break;
                }
            }
            p++;
        }
    }

    /// <summary>True when a following <c>{</c> starts a set/map literal rather than a block.</summary>
    private static bool IsExpressionContext(DartToken previous) =>
        (previous.Kind == DartTokenKind.Punctuation && !(previous.Is(")") || previous.Is("]") || previous.Is("}")))
        || previous.Is("const") || previous.Is("new");

    /// <summary>Error recovery: skips to just after the next <c>;</c> (or balanced block) at the current depth.</summary>
    private void SkipToRecoveryPoint()
    {
        var start = p;
        var stack = new List<char>();
        while (p < count)
        {
            var tok = Cur;
            if (p > start && IsHardStopCandidate(tok) && IsHardStop(p)) return;
            if (tok.Kind == DartTokenKind.Punctuation && tok.Text.Length == 1)
            {
                var c = tok.Text[0];
                if (stack.Count == 0)
                {
                    if (c == ';')
                    {
                        p++;
                        return;
                    }
                    if (c == '}') return;
                }
                switch (c)
                {
                    case '(':
                        stack.Add(')');
                        break;
                    case '[':
                        stack.Add(']');
                        break;
                    case '{':
                        stack.Add('}');
                        break;
                    case ')' or ']' or '}':
                        var idx = stack.LastIndexOf(c);
                        if (idx >= 0)
                        {
                            stack.RemoveRange(idx, stack.Count - idx);
                            if (stack.Count == 0 && c == '}')
                            {
                                p++;
                                return;
                            }
                        }
                        break;
                }
            }
            p++;
        }
    }

    /// <summary>
    /// A token that can never occur inside a body: the reserved words <c>class</c>/<c>enum</c>, or another
    /// declaration keyword at column 0. Used to stop runaway skipping over unbalanced braces.
    /// </summary>
    private bool IsHardStop(int i)
    {
        var tok = tokens[i];
        if (tok.Kind == DartTokenKind.Identifier)
        {
            if (tok.Text is "class" or "enum") return !At(i - 1).Is(".");
            return tok.Column == 0 && IsTopLevelStartAt(i);
        }
        return tok.Column == 0 && tok.Is("@") && IsAnnotatedTopLevelStart(i);
    }

    /// <summary>True for column-0 annotations (with arguments) directly followed by a top-level-only declaration.</summary>
    private bool IsAnnotatedTopLevelStart(int i)
    {
        // Bounded lookahead keeps skipping linear even for pathological input.
        var j = i;
        var limit = Math.Min(count, i + MaxLookahead);
        while (j < limit && At(j).Is("@") && At(j + 1).IsIdentifier)
        {
            j += 2;
            while (j < limit && At(j).Is(".") && At(j + 1).IsIdentifier) j += 2;
            if (!At(j).Is("(") || At(j).Start != At(j - 1).End) continue;
            var depth = 0;
            for (; j < limit; j++)
            {
                var tok = tokens[j];
                if (tok.Is("(")) depth++;
                else if (tok.Is(")") && --depth == 0) break;
                else if (tok.Is(";") || (tok.Column == 0 && tok.Is("@"))) return false;
            }
            if (j >= limit) return false;
            j++;
        }
        return j > i && j < limit && IsTopLevelStartAt(j);
    }

    private bool IsHardStopCandidate(DartToken token) =>
        token.Kind == DartTokenKind.Identifier || (token.Column == 0 && token.Is("@"));

    /// <summary>True when the tokens at <paramref name="i"/> start a declaration that is only valid at top level.</summary>
    private bool IsTopLevelStartAt(int i)
    {
        var tok = At(i);
        if (!tok.IsIdentifier) return false;
        var next = At(i + 1);
        switch (tok.Text)
        {
            case "class" or "enum":
                return true;
            case "typedef":
                return next.IsIdentifier;
            case "extension":
                return next.IsIdentifier || next.Is("<");
            case "import" or "export":
                return next.Kind == DartTokenKind.String;
            case "part":
                return next.Kind == DartTokenKind.String || next.Is("of");
            case "library":
                return next.IsIdentifier && (At(i + 2).Is(";") || At(i + 2).Is("."));
        }
        if (!ClassModifiers.Contains(tok.Text)) return false;
        var j = i;
        var run = 0;
        while (run < MaxModifierRun && At(j).IsIdentifier && ClassModifiers.Contains(At(j).Text))
        {
            j++;
            run++;
        }
        if (At(j).Is("class")) return true;
        return At(j - 1).Is("mixin") && IsName(At(j)) && !At(j + 1).Is("=") && !At(j + 1).Is(";");
    }

    // ───────────────────────── text helpers ─────────────────────────

    /// <summary>Joins token texts, inserting one space wherever the source had whitespace or comments.</summary>
    internal string JoinTokens(int from, int to)
    {
        if (to < from) return "";
        var sb = new StringBuilder();
        for (var i = Math.Max(0, from); i <= to && i < count; i++)
        {
            var tok = tokens[i];
            if (i > from && tok.Start > tokens[i - 1].End) sb.Append(' ');
            sb.Append(tok.Text);
        }
        return sb.ToString();
    }

    private string Signature(int from, int to) => NormalizeSignature(JoinTokens(from, to));

    internal static string NormalizeSignature(string text)
    {
        var s = WhitespaceRegex().Replace(text, " ").Trim();
        s = TrailingCommaRegex().Replace(s, "");
        s = BracketSpaceRegex().Replace(s, "");
        if (s.Length > MaxSignatureLength) s = s[..MaxSignatureLength].TrimEnd() + "…";
        return s;
    }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@",\s*(?=[)\]}])", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingCommaRegex();

    [GeneratedRegex(@"(?<=[(\[{])\s+|\s+(?=[)\]}])", RegexOptions.CultureInvariant)]
    private static partial Regex BracketSpaceRegex();
}
