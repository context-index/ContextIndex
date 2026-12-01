// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Dart;

namespace ContextIndex.UnitTests.Analyzers.Dart;

public sealed class DartLexerTests
{
    private static List<DartToken> Significant(string source) => DartLexer.Lex(source).Tokens.ToList();

    [Fact]
    public void Lexes_identifiers_numbers_and_operators_with_lines()
    {
        var result = DartLexer.Lex("final x = 0x1F + 1.5e-3 + .5 + 1_000;\nvar y = a?.b ?? c;\n");
        var texts = result.Tokens.Select(t => t.Text).ToList();
        Assert.Equal(["final", "x", "=", "0x1F", "+", "1.5e-3", "+", ".5", "+", "1_000", ";", "var", "y", "=", "a", "?.", "b", "??", "c", ";"], texts);
        Assert.All(result.Tokens.Take(11), t => Assert.Equal(1, t.Line));
        Assert.All(result.Tokens.Skip(11), t => Assert.Equal(2, t.Line));
        Assert.Equal(DartTokenKind.Number, result.Tokens[3].Kind);
        Assert.Equal(3, result.LineCount);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void Lexes_cascade_spread_arrow_and_compound_operators()
    {
        var texts = Significant("a?..b..c; [...xs, ...?ys]; f() => x ??= y ~/ 2; z = a == b != c;").Select(t => t.Text).ToList();
        Assert.Contains("?..", texts);
        Assert.Contains("..", texts);
        Assert.Contains("...", texts);
        Assert.Contains("...?", texts);
        Assert.Contains("=>", texts);
        Assert.Contains("??=", texts);
        Assert.Contains("~/", texts);
        Assert.Contains("==", texts);
        Assert.Contains("!=", texts);
    }

    [Fact]
    public void Greater_than_is_always_a_single_token_so_nested_generics_close()
    {
        var texts = Significant("Map<String, List<int>> m; x >>= 2;").Select(t => t.Text).ToList();
        Assert.Equal(["Map", "<", "String", ",", "List", "<", "int", ">", ">", "m", ";", "x", ">", ">", "=", "2", ";"], texts);
    }

    [Fact]
    public void Nested_interpolation_with_closures_and_inner_strings_is_one_string_token()
    {
        const string source = "final s = '${a.map((x) => '${x}').join(',')}';\nfinal t = 1;";
        var tokens = Significant(source);
        var str = Assert.Single(tokens, t => t.Kind == DartTokenKind.String);
        Assert.Equal("'${a.map((x) => '${x}').join(',')}'", str.Text);
        Assert.True(str.HasInterpolation);
        Assert.NotNull(str.InterpolationTokens);
        Assert.Contains(str.InterpolationTokens!, t => t.Text == "map");
        Assert.Contains(str.InterpolationTokens!, t => t.Kind == DartTokenKind.String && t.Text == "'${x}'");
        Assert.Equal(";", tokens[tokens.IndexOf(str) + 1].Text);
        Assert.Equal(2, tokens.Single(t => t.Text == "t").Line);
    }

    [Fact]
    public void Simple_interpolation_and_escapes_are_decoded()
    {
        var str = Significant("var s = \"Hi $name\\n\\$x \\u{1F600} \\x41\";").Single(t => t.Kind == DartTokenKind.String);
        Assert.True(str.HasInterpolation);
        Assert.Equal("name", Assert.Single(str.InterpolationTokens!).Text);
        Assert.Equal("Hi $name\n$x \U0001F600 A", str.StringValue);
    }

    [Fact]
    public void Raw_strings_do_not_interpolate_or_escape()
    {
        var str = Significant(@"var r = r'$notInterpolated ${alsoNot} \n {';").Single(t => t.Kind == DartTokenKind.String);
        Assert.True(str.IsRawString);
        Assert.False(str.HasInterpolation);
        Assert.Equal(@"$notInterpolated ${alsoNot} \n {", str.StringValue);
    }

    [Fact]
    public void Triple_quoted_strings_span_lines_and_contain_braces_and_quotes()
    {
        const string source = "var m = \"\"\"\n{ unbalanced } } {\nit's \"quoted\" ${x.length}\n\"\"\";\nvar after = '''a 'b' {''';\nclass X {}";
        var tokens = Significant(source);
        var multi = tokens.First(t => t.Kind == DartTokenKind.String);
        Assert.True(multi.IsMultilineString);
        Assert.Equal(1, multi.Line);
        Assert.Equal(4, multi.EndLine);
        Assert.Contains("{ unbalanced } } {", multi.StringValue, StringComparison.Ordinal);
        var second = tokens.Where(t => t.Kind == DartTokenKind.String).Skip(1).Single();
        Assert.Equal("a 'b' {", second.StringValue);
        Assert.Equal(6, tokens.Single(t => t.Text == "class").Line);
        Assert.Empty(DartLexer.Lex(source).Diagnostics);
    }

    [Fact]
    public void Block_comments_nest_and_line_numbers_stay_exact()
    {
        const string source = "/* outer /* inner\n } */ still comment {\n*/\nclass A {}\n// trailing }";
        var result = DartLexer.Lex(source);
        Assert.Equal("class", result.Tokens[0].Text);
        Assert.Equal(4, result.Tokens[0].Line);
        Assert.Equal(2, result.Comments.Count);
        Assert.Equal(DartCommentKind.Block, result.Comments[0].Kind);
        Assert.Equal(1, result.Comments[0].StartLine);
        Assert.Equal(3, result.Comments[0].EndLine);
    }

    [Fact]
    public void Doc_comments_attach_to_the_next_token()
    {
        const string source = "/// First line.\n/// Second line.\n@immutable\nclass A {}\n/** Block\n * doc. */\nclass B {}";
        var tokens = Significant(source);
        var at = tokens.First(t => t.Text == "@");
        Assert.Equal("First line.\nSecond line.", at.DocComment);
        Assert.Equal(1, at.DocCommentLine);
        var classB = tokens.Last(t => t.Text == "class");
        Assert.Equal("Block\ndoc.", classB.DocComment);
        Assert.Equal(5, classB.DocCommentLine);
    }

    [Fact]
    public void Unterminated_constructs_produce_diagnostics_not_exceptions()
    {
        var result = DartLexer.Lex("var s = 'abc\nvar t = 1; /* never closed\n class X {}");
        Assert.Contains(result.Diagnostics, d => d.Message.Contains("string", StringComparison.OrdinalIgnoreCase) && d.Line == 1);
        Assert.Contains(result.Diagnostics, d => d.Message.Contains("block comment", StringComparison.OrdinalIgnoreCase) && d.Line == 2);
        Assert.Equal(2, result.Tokens.Single(t => t.Text == "t").Line);
        Assert.Equal(3, result.LineCount);
    }

    [Fact]
    public void Crlf_line_endings_count_lines_correctly()
    {
        var tokens = Significant("class A {\r\n  int x = 1;\r\n}\r\nclass B {}\r\n");
        Assert.Equal(4, tokens.Last(t => t.Text == "class").Line);
        Assert.Equal(2, tokens.Single(t => t.Text == "x").Line);
        Assert.Equal(2, tokens.Single(t => t.Text == "int").Column);
        Assert.Equal(6, tokens.Single(t => t.Text == "x").Column);
        Assert.Equal(0, tokens.Last(t => t.Text == "class").Column);
    }
}
