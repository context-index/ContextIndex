// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Text;

namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// Server-side syntax highlighting for code blocks in chat answers: a small lexer (comments, strings, numbers, keywords, types) for the
/// languages found in code and documentation. It is self-contained (no scripts, works offline) and only ever emits escaped text inside
/// <c>&lt;span class="tok-…"&gt;</c> elements, so untrusted model output cannot inject markup. Unknown languages are escaped plain text.
/// </summary>
public static class CodeHighlighter
{
    private sealed record Language(
        HashSet<string> Keywords,
        string[] LineComments,
        (string Open, string Close)[] BlockComments,
        char[] StringQuotes,
        bool CaseInsensitive = false,
        bool Markup = false,
        bool UpperTypes = true);

    private static HashSet<string> Words(string words, bool caseInsensitive = false) =>
        new(words.Split(' ', StringSplitOptions.RemoveEmptyEntries), caseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    private static readonly Language CSharp = new(Words(
        "abstract as async await base bool break byte case catch char checked class const continue decimal default delegate do double else enum event " +
        "explicit extern false finally fixed float for foreach get goto if implicit in init int interface internal is lock long nameof namespace new null " +
        "object operator out override params private protected public readonly record ref required return sbyte sealed set short sizeof stackalloc static " +
        "string struct switch this throw true try typeof uint ulong unchecked unsafe ushort using var virtual void volatile when where while with yield"),
        ["//"], [("/*", "*/")], ['"', '\'']);

    private static readonly Language JavaScript = new(Words(
        "async await break case catch class const continue debugger default delete do else export extends false finally for from function if import in " +
        "instanceof let new null of return static super switch this throw true try typeof undefined var void while with yield interface type enum " +
        "implements private public protected readonly declare namespace keyof as any string number boolean never unknown"),
        ["//"], [("/*", "*/")], ['"', '\'', '`']);

    private static readonly Language Json = new(Words("true false null"), [], [], ['"'], UpperTypes: false);

    private static readonly Language Python = new(Words(
        "and as assert async await break class continue def del elif else except False finally for from global if import in is lambda None nonlocal not " +
        "or pass raise return True try while with yield self"), ["#"], [], ['"', '\'']);

    private static readonly Language Sql = new(Words(
        "add all alter and any as asc begin between by case check column commit constraint create cross database default delete desc distinct drop else " +
        "end exists foreign from full function group having if in index inner insert into is join key left like limit not null on or order outer primary " +
        "procedure references return returns right rollback schema select set table then top transaction trigger truncate union unique update values view " +
        "when where with int integer bigint smallint varchar nvarchar char text boolean bit date datetime datetime2 timestamp decimal numeric float real " +
        "uuid uniqueidentifier serial identity cascade", caseInsensitive: true), ["--"], [("/*", "*/")], ['\''], CaseInsensitive: true, UpperTypes: false);

    private static readonly Language Shell = new(Words(
        "if then else elif fi for while do done case esac in function return export local echo exit set unset cd sudo param foreach function begin " +
        "process end try catch finally throw"), ["#"], [], ['"', '\''], UpperTypes: false);

    private static readonly Language Yaml = new(Words("true false null yes no on off"), ["#"], [], ['"', '\''], UpperTypes: false);

    private static readonly Language Markup = new([], [], [("<!--", "-->")], ['"', '\''], Markup: true, UpperTypes: false);

    private static readonly Language Css = new(Words("important inherit initial none auto"), [], [("/*", "*/")], ['"', '\''], UpperTypes: false);

    private static readonly Language CLike = new(Words(
        "abstract auto bool break case catch char class const continue default do double else enum extends final finally float fn for func go goto if impl " +
        "implements import int interface let long match mod mut namespace new nil null package private protected pub public return self short static struct " +
        "super switch template this throw throws true false try type typedef union unsafe use using var void volatile where while late required dynamic " +
        "async await yield extension mixin factory library part show hide"), ["//"], [("/*", "*/")], ['"', '\'', '`']);

    private static Language? Resolve(string? language) => (language ?? "").Trim().ToLowerInvariant() switch
    {
        "cs" or "csharp" or "c#" => CSharp,
        "js" or "javascript" or "ts" or "typescript" or "jsx" or "tsx" or "mjs" => JavaScript,
        "json" or "jsonc" => Json,
        "py" or "python" => Python,
        "sql" or "tsql" or "plsql" or "psql" or "postgresql" or "sqlite" => Sql,
        "sh" or "bash" or "shell" or "zsh" or "console" or "powershell" or "ps1" or "pwsh" or "cmd" or "bat" => Shell,
        "yml" or "yaml" => Yaml,
        "xml" or "html" or "htm" or "razor" or "cshtml" or "svg" or "xaml" or "csproj" or "vue" => Markup,
        "css" or "scss" or "less" => Css,
        "c" or "cpp" or "c++" or "h" or "hpp" or "java" or "kotlin" or "kt" or "go" or "rust" or "rs" or "swift" or "dart" or "scala" or "groovy" => CLike,
        _ => null,
    };

    /// <summary>Escaped, highlighted HTML for <paramref name="code"/> (only text and <c>span</c> elements).</summary>
    public static string Highlight(string code, string? language)
    {
        var lang = Resolve(language);
        if (lang is null) return WebUtility.HtmlEncode(code);
        var output = new StringBuilder(code.Length * 2);
        var i = 0;
        while (i < code.Length)
        {
            var c = code[i];
            // Comments
            var line = lang.LineComments.FirstOrDefault(p => Matches(code, i, p));
            if (line is not null)
            {
                var end = code.IndexOf('\n', i);
                if (end < 0) end = code.Length;
                Emit(output, "c", code[i..end]);
                i = end;
                continue;
            }
            var block = lang.BlockComments.FirstOrDefault(p => Matches(code, i, p.Open));
            if (block.Open is not null)
            {
                var end = code.IndexOf(block.Close, i + block.Open.Length, StringComparison.Ordinal);
                end = end < 0 ? code.Length : end + block.Close.Length;
                Emit(output, "c", code[i..end]);
                i = end;
                continue;
            }
            if (lang.Markup && c == '<')
            {
                // Tag name and attribute names; attribute values are strings.
                var end = i + 1;
                if (end < code.Length && code[end] is '/' or '!' or '?') end++;
                var nameStart = end;
                while (end < code.Length && (char.IsLetterOrDigit(code[end]) || code[end] is '-' or ':' or '_' or '.')) end++;
                output.Append(WebUtility.HtmlEncode(code[i..nameStart]));
                if (end > nameStart) Emit(output, "k", code[nameStart..end]);
                i = end;
                continue;
            }
            if (lang.StringQuotes.Contains(c))
            {
                var end = i + 1;
                while (end < code.Length && code[end] != c && !(code[end] == '\n' && c != '`'))
                {
                    if (code[end] == '\\' && !lang.Markup) end++;
                    end++;
                }
                end = Math.Min(code.Length, end + 1);
                Emit(output, "s", code[i..end]);
                i = end;
                continue;
            }
            if (char.IsDigit(c) && (i == 0 || !IsWord(code[i - 1])))
            {
                var end = i;
                while (end < code.Length && (char.IsLetterOrDigit(code[end]) || code[end] is '.' or '_')) end++;
                Emit(output, "n", code[i..end]);
                i = end;
                continue;
            }
            if (IsWordStart(c))
            {
                // The first character is always consumed: '@' and '$' start words (SQL parameters, C# verbatim strings, decorators)
                // but are not word characters themselves - starting at i made a lone '@' an endless loop.
                var end = i + 1;
                while (end < code.Length && IsWord(code[end])) end++;
                var word = code[i..end];
                if (lang.Keywords.Contains(word)) Emit(output, "k", word);
                else if (lang.UpperTypes && char.IsUpper(word[0]) && word.Length > 1 && word.Any(char.IsLower)) Emit(output, "t", word);
                else if (lang.Markup && end < code.Length && code[end] == '=') Emit(output, "a", word);
                else output.Append(WebUtility.HtmlEncode(word));
                i = end;
                continue;
            }
            output.Append(WebUtility.HtmlEncode(c.ToString()));
            i++;
        }
        return output.ToString();
    }

    private static bool Matches(string code, int index, string token) => string.CompareOrdinal(code, index, token, 0, token.Length) == 0;

    private static bool IsWordStart(char c) => char.IsLetter(c) || c is '_' or '$' or '@';

    private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c is '_' or '$';

    private static void Emit(StringBuilder output, string kind, string text) =>
        output.Append("<span class=\"tok-").Append(kind).Append("\">").Append(WebUtility.HtmlEncode(text)).Append("</span>");
}
