// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.Media.Analysis;

/// <summary>A capture call of the documentation screenshot generator (<c>shots.PageAsync</c> / <c>shots.DetailAsync</c>).</summary>
public sealed record CaptureCall
{
    public required string Name { get; init; }
    public required string Kind { get; init; }
    /// <summary>The CSS selector of a detail view, or the address of a page view (as written; interpolations shown as <c>{…}</c>).</summary>
    public required string Target { get; init; }
    public required string File { get; init; }
    public required int Line { get; init; }
    public required int EndLine { get; init; }
    public required string Method { get; init; }
    public required string Step { get; init; }
    /// <summary>The address the page was opened at before the capture (the last <c>Goto…Async</c> before it in the method), if any.</summary>
    public string? Route { get; init; }
    public required IReadOnlyList<KeyValuePair<string, string>> Regions { get; init; }
    public string? Comment { get; init; }
    /// <summary>The call's text: a change re-captures only this screenshot.</summary>
    public required string Text { get; init; }
    /// <summary>The name is not a literal of the call (built in a loop or passed to a helper): found as a string elsewhere in the method.</summary>
    public bool Dynamic { get; init; }
}

/// <summary>
/// The capture calls in the generator's code (<see cref="CaptureConfig.Code"/>): name, kind, selector or address, regions, the method and
/// step they belong to, the address opened before them, the comment above them, and their exact text and line span.
/// </summary>
public sealed partial class CaptureCatalog
{
    public IReadOnlyDictionary<string, CaptureCall> Calls { get; }

    /// <summary>Per capture file: its text without the capture calls (helper code shared by its captures).</summary>
    public IReadOnlyDictionary<string, string> Remainders { get; }

    public CaptureCatalog(IRepoFiles files, MediaConfig config, IEnumerable<string>? knownNames = null)
    {
        var calls = new Dictionary<string, CaptureCall>(StringComparer.Ordinal);
        var remainders = new Dictionary<string, string>(StringComparer.Ordinal);
        var sources = config.Capture.Code.SelectMany(p => files.List(p)).Where(f => f.EndsWith(".cs", StringComparison.Ordinal)).Distinct().ToList();
        var texts = sources.ToDictionary(f => f, f => files.ReadText(f) ?? "", StringComparer.Ordinal);
        foreach (var (file, text) in texts)
        {
            var remainder = text;
            foreach (Match m in CallStart().Matches(text))
            {
                var end = StatementEnd(text, text.IndexOf('(', m.Index));
                var callText = text[m.Index..end];
                var name = m.Groups["name"].Value;
                var line = LineOf(text, m.Index);
                var method = MethodAt(text, m.Index);
                var pageVariable = PageVariable().Match(callText).Groups[1].Value;
                calls.TryAdd(name, new CaptureCall
                {
                    Name = name,
                    Kind = m.Groups["kind"].Value == "PageAsync" ? "page" : "detail",
                    Target = TargetOf(callText, text[..m.Index]),
                    File = file,
                    Line = line,
                    EndLine = LineOf(text, end),
                    Method = method.Name,
                    Step = StepOf(config, file, method.Name),
                    Route = m.Groups["kind"].Value == "PageAsync" ? TargetOf(callText, text[..m.Index]) : RouteBefore(text, method.Start, m.Index, pageVariable),
                    Regions = RegionsOf(callText, text),
                    Comment = CommentAbove(text, m.Index),
                    Text = CssSheet.Collapse(callText),
                });
                remainder = remainder.Replace(callText, "", StringComparison.Ordinal);
            }
            remainders[file] = remainder;
        }
        // Names that are not a literal of a call (a loop over pairs, a helper): the literal elsewhere in a capture file.
        foreach (var name in knownNames ?? [])
        {
            if (calls.ContainsKey(name)) continue;
            foreach (var (file, text) in texts)
            {
                var at = text.IndexOf("\"" + name + "\"", StringComparison.Ordinal);
                if (at < 0) continue;
                var method = MethodAt(text, at);
                var methodEnd = Math.Min(text.Length, MethodEnd(text, method.Start));
                var body = text[method.Start..methodEnd];
                var call = CallAnyName().Match(body);
                calls[name] = new CaptureCall
                {
                    Name = name,
                    Kind = call.Success && call.Groups["kind"].Value == "PageAsync" ? "page" : "detail",
                    Target = call.Success ? TargetOf(body[call.Index..StatementEnd(body, body.IndexOf('(', call.Index))], text[..(method.Start + call.Index)]) : "",
                    File = file,
                    Line = LineOf(text, at),
                    EndLine = LineOf(text, methodEnd),
                    Method = method.Name,
                    Step = StepOf(config, file, method.Name),
                    Route = RouteBefore(text, method.Start, methodEnd, call.Success ? PageVariable().Match(body[call.Index..]).Groups[1].Value : "page"),
                    Regions = call.Success ? RegionsOf(body[call.Index..], text) : [],
                    Comment = CommentAbove(text, method.Start),
                    Text = CssSheet.Collapse(body),
                    Dynamic = true,
                };
                break;
            }
        }
        Calls = calls;
        Remainders = remainders;
    }

    public static string StepOf(MediaConfig config, string file, string method) =>
        config.Capture.Steps.FirstOrDefault(s => file.StartsWith(s.File, StringComparison.Ordinal) && (s.Method is null || s.Method == method))?.Step ?? "unknown";

    private static string TargetOf(string callText, string before)
    {
        // The fourth argument: a literal or an interpolated string, or a variable or constant defined before the call.
        var m = FourthArgument().Match(callText);
        if (m.Success) return Unquote(m.Groups["v"].Value[1..^1]);
        var identifier = FourthIdentifier().Match(callText);
        if (!identifier.Success) return "";
        var definition = Regex.Matches(before, @"\b" + Regex.Escape(identifier.Groups[1].Value) + @"\s*=\s*\$?""((?:[^""\\]|\\.)*)""").LastOrDefault();
        return definition is null ? "" : Unquote(definition.Groups[1].Value);
    }

    /// <summary>The regions of a call: written in it, or a <c>Regions</c> field or variable (<c>CardRegions</c>) defined in the file.</summary>
    private static IReadOnlyList<KeyValuePair<string, string>> RegionsOf(string callText, string fileText)
    {
        var inline = RegionPair().Matches(callText).Select(r => KeyValuePair.Create(r.Groups[1].Value, Unquote(r.Groups[2].Value))).ToList();
        if (inline.Count > 0) return inline;
        var open = callText.IndexOf('(');
        if (open < 0) return inline;
        var arguments = CssSheet.SplitOutside(callText[(open + 1)..], ',').Select(a => a.Trim()).ToList();
        if (arguments.Count < 5 || !IdentifierOnly().IsMatch(arguments[4])) return inline;
        var name = arguments[4].Split('.')[^1];
        var field = Regex.Match(fileText, @"\b" + Regex.Escape(name) + @"\s*=\s*new(?:\s*Regions)?\s*\(\)\s*\{");
        if (!field.Success) return inline;
        var end = StatementEnd(fileText, field.Index + field.Length - 1);
        return RegionPair().Matches(fileText[field.Index..end]).Select(r => KeyValuePair.Create(r.Groups[1].Value, Unquote(r.Groups[2].Value))).ToList();
    }

    private static string Unquote(string value) => Interpolation().Replace(value, "{…}").Replace("\\\"", "\"", StringComparison.Ordinal);

    private static int StatementEnd(string text, int openParen)
    {
        var depth = 0;
        for (var i = openParen; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"')
            {
                var verbatim = i > 0 && text[i - 1] == '@';
                if (i + 2 < text.Length && text[i + 1] == '"' && text[i + 2] == '"')
                {
                    var close = text.IndexOf("\"\"\"", i + 3, StringComparison.Ordinal);
                    i = close < 0 ? text.Length : close + 2;
                    continue;
                }
                i++;
                while (i < text.Length && text[i] != '"') i += !verbatim && text[i] == '\\' ? 2 : 1;
                continue;
            }
            if (c is '(' or '{' or '[') depth++;
            else if (c is ')' or '}' or ']')
            {
                depth--;
                if (depth == 0)
                {
                    var semi = text.IndexOf(';', i);
                    var nextLine = text.IndexOf('\n', i);
                    return semi >= 0 && (nextLine < 0 || semi <= nextLine) ? semi + 1 : i + 1;
                }
            }
        }
        return text.Length;
    }

    private static int LineOf(string text, int index) => text.AsSpan(0, Math.Min(index, text.Length)).Count('\n') + 1;

    private static (string Name, int Start) MethodAt(string text, int index)
    {
        var best = ("", 0);
        foreach (Match m in MethodDeclaration().Matches(text))
        {
            if (m.Index > index) break;
            best = (m.Groups["n"].Value, m.Index);
        }
        return best;
    }

    private static int MethodEnd(string text, int start)
    {
        var open = text.IndexOf('{', start);
        if (open < 0) return text.Length;
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0) return i + 1;
        }
        return text.Length;
    }

    private static string? RouteBefore(string text, int methodStart, int index, string pageVariable)
    {
        string? route = null;
        foreach (Match m in GotoCall().Matches(text[methodStart..Math.Min(index, text.Length)]))
            if (pageVariable.Length == 0 || (m.Groups["p"].Success ? m.Groups["p"].Value : m.Groups["q"].Value) == pageVariable)
                route = Interpolation().Replace(m.Groups["u"].Value, "{…}");
        return route;
    }


    private static string? CommentAbove(string text, int index)
    {
        var lineStart = text.LastIndexOf('\n', Math.Max(0, index - 1));
        var lines = new List<string>();
        var cursor = lineStart;
        while (cursor > 0)
        {
            var previous = text.LastIndexOf('\n', cursor - 1);
            var line = text[(previous + 1)..cursor].Trim();
            if (!line.StartsWith("//", StringComparison.Ordinal)) break;
            lines.Insert(0, line.TrimStart('/').Trim());
            cursor = previous;
        }
        return lines.Count > 0 ? string.Join(" ", lines) : null;
    }

    [GeneratedRegex(@"\b(?<kind>PageAsync|DetailAsync)\(\s*\w+\s*,\s*\w+\s*,\s*""(?<name>[a-z0-9-]+/[a-z0-9-]+)""")]
    private static partial Regex CallStart();

    [GeneratedRegex(@"\b(?<kind>PageAsync|DetailAsync)\(\s*\w+\s*,\s*\w+\s*,\s*\w+\s*,")]
    private static partial Regex CallAnyName();

    [GeneratedRegex(@"^\w+\(\s*\w+\s*,\s*\w+\s*,\s*(?:""[^""]*""|\w+)\s*,\s*\$?(?<v>""(?:[^""\\]|\\.)*"")", RegexOptions.Singleline)]
    private static partial Regex FourthArgument();

    [GeneratedRegex(@"\{\s*""([\w-]+)""\s*,\s*\$?""((?:[^""\\]|\\.)*)""\s*\}")]
    private static partial Regex RegionPair();

    [GeneratedRegex(@"\{[A-Za-z_][^{}]*\}")]
    private static partial Regex Interpolation();

    [GeneratedRegex(@"(?m)^\s*(?:(?:public|private|internal|protected|static|async|override|sealed)\s+)+[\w<>\[\],.? ]+?\s+(?<n>[A-Z]\w*)\s*\(")]
    private static partial Regex MethodDeclaration();

    [GeneratedRegex(@"(?:Goto(?:Static)?Async\(\s*(?<p>\w+)\s*,|\b(?<q>\w+)\.GotoAsync\()\s*\$?""(?<u>/[^""]*)""")]
    private static partial Regex GotoCall();

    [GeneratedRegex(@"^\w+\(\s*(\w+)")]
    private static partial Regex PageVariable();

    [GeneratedRegex(@"^\w+\(\s*\w+\s*,\s*\w+\s*,\s*(?:""[^""]*""|\w+)\s*,\s*([A-Za-z_]\w*)\s*[,)]", RegexOptions.Singleline)]
    private static partial Regex FourthIdentifier();

    [GeneratedRegex(@"^[A-Za-z_][\w.]*$")]
    private static partial Regex IdentifierOnly();
}
