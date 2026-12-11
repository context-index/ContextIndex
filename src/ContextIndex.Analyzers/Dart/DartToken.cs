// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Analyzers.Dart;

/// <summary>Lexical category of a <see cref="DartToken"/>.</summary>
public enum DartTokenKind
{
    /// <summary>Identifiers, keywords, built-in identifiers and contextual keywords (keywords are not distinguished lexically).</summary>
    Identifier,
    Number,
    /// <summary>A complete string literal including quotes, raw prefix and interpolations.</summary>
    String,
    /// <summary>Operators and punctuation. <c>&gt;</c> is always a single token so nested generics close cleanly.</summary>
    Punctuation,
    /// <summary>A character that is not valid in Dart source outside strings and comments.</summary>
    Unknown,
    EndOfFile,
}

/// <summary>A Dart token with exact source offsets and 1-based line numbers.</summary>
public sealed class DartToken
{
    public required DartTokenKind Kind { get; init; }
    /// <summary>Exact source text of the token.</summary>
    public required string Text { get; init; }
    /// <summary>0-based start offset (inclusive).</summary>
    public int Start { get; init; }
    /// <summary>0-based end offset (exclusive).</summary>
    public int End { get; init; }
    /// <summary>1-based line of the first character.</summary>
    public int Line { get; init; }
    /// <summary>1-based line of the last character (differs from <see cref="Line"/> for multi-line strings).</summary>
    public int EndLine { get; init; }
    /// <summary>0-based column of the first character.</summary>
    public int Column { get; init; }
    /// <summary>For string literals: the decoded content (escapes processed for non-raw strings; interpolations kept verbatim).</summary>
    public string? StringValue { get; init; }
    public bool IsRawString { get; init; }
    /// <summary>True for triple-quoted strings.</summary>
    public bool IsMultilineString { get; init; }
    public bool HasInterpolation { get; init; }
    /// <summary>Tokens of <c>$name</c> and <c>${ expr }</c> interpolations, in source order (strings only).</summary>
    public IReadOnlyList<DartToken>? InterpolationTokens { get; init; }
    /// <summary>Doc comment (<c>///</c> or <c>/** */</c>) immediately preceding this token, without comment markers.</summary>
    public string? DocComment { get; internal set; }
    /// <summary>First line of <see cref="DocComment"/>, or 0.</summary>
    public int DocCommentLine { get; internal set; }

    public bool IsIdentifier => Kind == DartTokenKind.Identifier;

    /// <summary>True when this is an identifier or punctuation token with exactly the given text.</summary>
    public bool Is(string text) =>
        Kind is DartTokenKind.Identifier or DartTokenKind.Punctuation && string.Equals(Text, text, StringComparison.Ordinal);

    public override string ToString() => $"{Kind} '{Text}' @{Line}";
}

public enum DartCommentKind { Line, Block, Doc }

/// <summary>A comment with its line range. Comments are not part of the token stream.</summary>
public sealed record DartComment(DartCommentKind Kind, string Text, int StartLine, int EndLine);

/// <summary>A recoverable lexical or syntactic problem.</summary>
public sealed record DartSyntaxDiagnostic(string Message, int Line);

/// <summary>Output of <see cref="DartLexer.Lex"/>.</summary>
public sealed record DartLexResult(
    IReadOnlyList<DartToken> Tokens,
    IReadOnlyList<DartComment> Comments,
    IReadOnlyList<DartSyntaxDiagnostic> Diagnostics,
    int LineCount);
