// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace ContextIndex.Analyzers.Manifests;

/// <summary>
/// A value of a manifest (JSON, TOML or YAML) with the 1-based line it starts on. Scalars keep their text; tables/objects keep
/// their entries in document order. The readers are tolerant: what was read before a syntax error is kept.
/// </summary>
internal sealed class ManifestValue
{
    public int Line { get; init; } = 1;
    /// <summary>Scalar text (strings unquoted; numbers, booleans and dates as written).</summary>
    public string? Text { get; init; }
    public List<(string Key, int Line, ManifestValue Value)>? Entries { get; init; }
    public List<ManifestValue>? Items { get; init; }

    public bool IsTable => Entries is not null;

    public ManifestValue? this[string key] => Entries?.LastOrDefault(e => string.Equals(e.Key, key, StringComparison.Ordinal)).Value;

    /// <summary>A nested value by dotted path segments (<c>Get("tool", "poetry", "name")</c>).</summary>
    public ManifestValue? Get(params string[] path)
    {
        var current = this;
        foreach (var segment in path)
        {
            current = current?[segment];
            if (current is null) return null;
        }
        return current;
    }

    public string? String(params string[] path) => Get(path)?.Text;

    /// <summary>The scalar items of an array (or a single scalar as one item).</summary>
    public IEnumerable<(string Text, int Line)> Strings()
    {
        if (Text is not null) yield return (Text, Line);
        foreach (var item in Items ?? [])
            if (item.Text is not null) yield return (item.Text, item.Line);
    }

    public static ManifestValue Table(int line) => new() { Line = line, Entries = [] };
    public static ManifestValue Array(int line) => new() { Line = line, Items = [] };
}

/// <summary>A tolerant JSON reader (comments and trailing commas allowed) that records line numbers.</summary>
internal static class JsonLite
{
    private const int MaxDepth = 64;

    public static ManifestValue Parse(string text)
    {
        var reader = new Reader(text);
        reader.SkipTrivia();
        return reader.AtEnd ? ManifestValue.Table(1) : reader.Value(0);
    }

    private sealed class Reader(string s)
    {
        private int p;
        private int line = 1;
        public bool AtEnd => p >= s.Length;

        public ManifestValue Value(int depth)
        {
            if (depth > MaxDepth) throw new FormatException("JSON nesting is too deep.");
            SkipTrivia();
            if (AtEnd) throw new FormatException("Unexpected end of JSON.");
            var start = line;
            switch (s[p])
            {
                case '{':
                {
                    p++;
                    var table = ManifestValue.Table(start);
                    while (true)
                    {
                        SkipTrivia();
                        if (AtEnd) return table;
                        if (s[p] == '}') { p++; return table; }
                        if (s[p] == ',') { p++; continue; }
                        if (s[p] != '"') throw new FormatException($"Expected a key at line {line}.");
                        var keyLine = line;
                        var key = String();
                        SkipTrivia();
                        if (!AtEnd && s[p] == ':') p++;
                        table.Entries!.Add((key, keyLine, Value(depth + 1)));
                    }
                }
                case '[':
                {
                    p++;
                    var array = ManifestValue.Array(start);
                    while (true)
                    {
                        SkipTrivia();
                        if (AtEnd) return array;
                        if (s[p] == ']') { p++; return array; }
                        if (s[p] == ',') { p++; continue; }
                        array.Items!.Add(Value(depth + 1));
                    }
                }
                case '"':
                    return new ManifestValue { Line = start, Text = String() };
                default:
                {
                    var from = p;
                    while (!AtEnd && s[p] is not (',' or '}' or ']' or '\n' or '\r') && !char.IsWhiteSpace(s[p])) p++;
                    if (p == from) throw new FormatException($"Unexpected '{s[p]}' at line {line}.");
                    return new ManifestValue { Line = start, Text = s[from..p] };
                }
            }
        }

        private string String()
        {
            p++; // opening quote
            var text = new StringBuilder();
            while (!AtEnd && s[p] != '"')
            {
                if (s[p] == '\n') line++;
                if (s[p] == '\\' && p + 1 < s.Length)
                {
                    p++;
                    switch (s[p])
                    {
                        case 'n': text.Append('\n'); break;
                        case 't': text.Append('\t'); break;
                        case 'r': text.Append('\r'); break;
                        case 'b': text.Append('\b'); break;
                        case 'f': text.Append('\f'); break;
                        case 'u' when p + 4 < s.Length && int.TryParse(s.AsSpan(p + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code):
                            text.Append((char)code);
                            p += 4;
                            break;
                        default: text.Append(s[p]); break;
                    }
                    p++;
                    continue;
                }
                text.Append(s[p++]);
            }
            p = Math.Min(p + 1, s.Length);
            return text.ToString();
        }

        public void SkipTrivia()
        {
            while (!AtEnd)
            {
                var c = s[p];
                if (c == '\n') { line++; p++; continue; }
                if (char.IsWhiteSpace(c) || c == '﻿') { p++; continue; }
                if (c == '/' && p + 1 < s.Length && s[p + 1] == '/')
                {
                    while (!AtEnd && s[p] != '\n') p++;
                    continue;
                }
                if (c == '/' && p + 1 < s.Length && s[p + 1] == '*')
                {
                    var end = s.IndexOf("*/", p + 2, StringComparison.Ordinal);
                    var stop = end < 0 ? s.Length : end + 2;
                    for (var i = p; i < stop; i++) if (s[i] == '\n') line++;
                    p = stop;
                    continue;
                }
                break;
            }
        }
    }
}

/// <summary>
/// A tolerant reader for the TOML used by build manifests (<c>Cargo.toml</c>, <c>pyproject.toml</c>): tables, arrays of tables,
/// dotted and quoted keys, basic/literal/multi-line strings, arrays and inline tables. Other values keep their text.
/// </summary>
internal static class TomlLite
{
    public static ManifestValue Parse(string text, out string? error)
    {
        var root = ManifestValue.Table(1);
        error = null;
        var reader = new Reader(text);
        var current = root;
        try
        {
            while (true)
            {
                reader.SkipBlank(newlines: true);
                if (reader.AtEnd) break;
                var line = reader.Line;
                if (reader.Peek == '[')
                {
                    var arrayOfTables = reader.PeekAt(1) == '[';
                    reader.Advance(arrayOfTables ? 2 : 1);
                    var path = reader.Key();
                    reader.SkipBlank(newlines: false);
                    reader.Expect(']');
                    if (arrayOfTables) reader.Expect(']');
                    current = arrayOfTables ? AppendTable(root, path, line) : TableAt(root, path, line);
                    reader.SkipLine();
                    continue;
                }
                var key = reader.Key();
                reader.SkipBlank(newlines: false);
                reader.Expect('=');
                var value = reader.Value(0);
                var owner = key.Count > 1 ? TableAt(current, key.Take(key.Count - 1).ToList(), line) : current;
                owner.Entries!.Add((key[^1], line, value));
                reader.SkipLine();
            }
        }
        catch (FormatException ex)
        {
            error = ex.Message;
        }
        return root;
    }

    private static ManifestValue TableAt(ManifestValue root, IReadOnlyList<string> path, int line)
    {
        var current = root;
        foreach (var segment in path)
        {
            var next = current[segment];
            if (next is { Items.Count: > 0 } array && array.Items[^1].IsTable) next = array.Items[^1];
            if (next is null || !next.IsTable)
            {
                next = ManifestValue.Table(line);
                current.Entries!.Add((segment, line, next));
            }
            current = next;
        }
        return current;
    }

    private static ManifestValue AppendTable(ManifestValue root, IReadOnlyList<string> path, int line)
    {
        var parent = path.Count > 1 ? TableAt(root, path.Take(path.Count - 1).ToList(), line) : root;
        var array = parent[path[^1]];
        if (array?.Items is null)
        {
            array = ManifestValue.Array(line);
            parent.Entries!.Add((path[^1], line, array));
        }
        var table = ManifestValue.Table(line);
        array.Items!.Add(table);
        return table;
    }

    private sealed class Reader(string s)
    {
        private int p;
        public int Line { get; private set; } = 1;
        public bool AtEnd => p >= s.Length;
        public char Peek => p < s.Length ? s[p] : '\0';
        public char PeekAt(int offset) => p + offset < s.Length ? s[p + offset] : '\0';

        public void Advance(int count)
        {
            for (var i = 0; i < count && p < s.Length; i++, p++)
                if (s[p] == '\n') Line++;
        }

        public void Expect(char c)
        {
            if (Peek != c) throw new FormatException($"Expected '{c}' at line {Line}.");
            p++;
        }

        public void SkipBlank(bool newlines)
        {
            while (!AtEnd)
            {
                var c = s[p];
                if (c == '#') { while (!AtEnd && s[p] != '\n') p++; continue; }
                if (c == '\n') { if (!newlines) return; Line++; p++; continue; }
                if (char.IsWhiteSpace(c) || c == '﻿') { p++; continue; }
                return;
            }
        }

        /// <summary>Skips the rest of a line (comments, stray text after a value).</summary>
        public void SkipLine()
        {
            while (!AtEnd && s[p] != '\n') p++;
        }

        public List<string> Key()
        {
            var parts = new List<string>();
            while (true)
            {
                SkipBlank(newlines: false);
                if (Peek is '"' or '\'') parts.Add(QuotedString());
                else
                {
                    var from = p;
                    while (!AtEnd && (char.IsLetterOrDigit(s[p]) || s[p] is '_' or '-')) p++;
                    if (p == from) throw new FormatException($"Expected a key at line {Line}.");
                    parts.Add(s[from..p]);
                }
                SkipBlank(newlines: false);
                if (Peek != '.') return parts;
                p++;
            }
        }

        public ManifestValue Value(int depth)
        {
            if (depth > 32) throw new FormatException("TOML nesting is too deep.");
            SkipBlank(newlines: false);
            var line = Line;
            switch (Peek)
            {
                case '"' or '\'':
                    return new ManifestValue { Line = line, Text = QuotedString() };
                case '[':
                {
                    p++;
                    var array = ManifestValue.Array(line);
                    while (true)
                    {
                        SkipBlank(newlines: true);
                        if (AtEnd) throw new FormatException($"Unterminated array starting at line {line}.");
                        if (Peek == ']') { p++; return array; }
                        if (Peek == ',') { p++; continue; }
                        array.Items!.Add(Value(depth + 1));
                    }
                }
                case '{':
                {
                    p++;
                    var table = ManifestValue.Table(line);
                    while (true)
                    {
                        SkipBlank(newlines: true);
                        if (AtEnd) throw new FormatException($"Unterminated inline table starting at line {line}.");
                        if (Peek == '}') { p++; return table; }
                        if (Peek == ',') { p++; continue; }
                        var keyLine = Line;
                        var key = Key();
                        SkipBlank(newlines: false);
                        Expect('=');
                        var value = Value(depth + 1);
                        var owner = table;
                        foreach (var segment in key.Take(key.Count - 1))
                        {
                            var next = owner[segment];
                            if (next is null || !next.IsTable) { next = ManifestValue.Table(keyLine); owner.Entries!.Add((segment, keyLine, next)); }
                            owner = next;
                        }
                        owner.Entries!.Add((key[^1], keyLine, value));
                    }
                }
                default:
                {
                    var from = p;
                    while (!AtEnd && s[p] is not (',' or ']' or '}' or '\n' or '#' or '\r')) p++;
                    var text = s[from..p].Trim();
                    if (text.Length == 0) throw new FormatException($"Expected a value at line {line}.");
                    return new ManifestValue { Line = line, Text = text };
                }
            }
        }

        private string QuotedString()
        {
            var quote = s[p];
            var triple = PeekAt(1) == quote && PeekAt(2) == quote;
            var text = new StringBuilder();
            if (triple)
            {
                Advance(3);
                if (Peek == '\r') p++;
                if (Peek == '\n') Advance(1);
                var close = new string(quote, 3);
                while (!AtEnd && string.CompareOrdinal(s, p, close, 0, 3) != 0)
                {
                    if (quote == '"' && s[p] == '\\' && p + 1 < s.Length) { text.Append(Escape()); continue; }
                    if (s[p] == '\n') Line++;
                    text.Append(s[p++]);
                }
                Advance(3);
                return text.ToString();
            }
            p++;
            while (!AtEnd && s[p] != quote && s[p] != '\n')
            {
                if (quote == '"' && s[p] == '\\' && p + 1 < s.Length) { text.Append(Escape()); continue; }
                text.Append(s[p++]);
            }
            if (Peek == quote) p++;
            return text.ToString();
        }

        private string Escape()
        {
            p++; // backslash
            var c = s[p++];
            return c switch
            {
                'n' => "\n",
                't' => "\t",
                'r' => "\r",
                '\\' => "\\",
                '"' => "\"",
                'u' when p + 4 <= s.Length && int.TryParse(s.AsSpan(p, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code) => Unicode(code, 4),
                '\n' => SkipWhitespaceAfterLineEnding(),
                _ => c.ToString(),
            };
        }

        private string Unicode(int code, int length)
        {
            p += length;
            return ((char)code).ToString();
        }

        private string SkipWhitespaceAfterLineEnding()
        {
            Line++;
            while (!AtEnd && char.IsWhiteSpace(s[p])) { if (s[p] == '\n') Line++; p++; }
            return "";
        }
    }
}

/// <summary>
/// YAML documents (via YamlDotNet) as <see cref="ManifestValue"/>s. Bounded: documents larger than <see cref="MaxChars"/> are not parsed,
/// and the conversion stops after <see cref="MaxNodes"/> nodes - aliases make YamlDotNet share nodes, so a small document with nested
/// aliases ("billion laughs") would otherwise expand to billions of values.
/// </summary>
internal static class YamlLite
{
    public const int MaxChars = 1024 * 1024;
    public const int MaxNodes = 50_000;

    public static ManifestValue Parse(string text, out string? error)
    {
        error = null;
        if (text.Length > MaxChars)
        {
            error = $"The document is larger than {MaxChars / 1024} KB and is not parsed.";
            return ManifestValue.Table(1);
        }
        try
        {
            var stream = new YamlStream();
            stream.Load(new StringReader(text));
            if (stream.Documents.Count == 0) return ManifestValue.Table(1);
            var budget = MaxNodes;
            return Convert(stream.Documents[0].RootNode, 0, ref budget);
        }
        catch (Exception ex) when (ex is YamlDotNet.Core.YamlException or InvalidOperationException or ArgumentException or NodeBudgetExceededException)
        {
            error = ex.Message;
            return ManifestValue.Table(1);
        }
    }

    private sealed class NodeBudgetExceededException()
        : Exception($"The document has more than {MaxNodes} values (with aliases expanded) and is not read.");

    private static ManifestValue Convert(YamlNode node, int depth, ref int budget)
    {
        if (--budget < 0) throw new NodeBudgetExceededException();
        var line = (int)Math.Max(1, node.Start.Line);
        if (depth > 32) return new ManifestValue { Line = line, Text = "" };
        switch (node)
        {
            case YamlMappingNode mapping:
            {
                var table = ManifestValue.Table(line);
                foreach (var (key, value) in mapping.Children)
                    if (key is YamlScalarNode { Value: { } name })
                        table.Entries!.Add((name, (int)Math.Max(1, key.Start.Line), Convert(value, depth + 1, ref budget)));
                return table;
            }
            case YamlSequenceNode sequence:
            {
                var array = ManifestValue.Array(line);
                foreach (var item in sequence.Children) array.Items!.Add(Convert(item, depth + 1, ref budget));
                return array;
            }
            case YamlScalarNode scalar:
                return new ManifestValue { Line = line, Text = scalar.Value ?? "" };
            default:
                return new ManifestValue { Line = line, Text = "" };
        }
    }
}

/// <summary>Relative paths and glob patterns of workspace member lists (<c>packages/*</c>, <c>crates/**</c>, <c>./apps/web</c>).</summary>
internal static class ManifestPaths
{
    /// <summary>Directory of a relative path ("" for the root).</summary>
    public static string DirectoryOf(string path)
    {
        var normalized = path.Replace('\\', '/');
        var slash = normalized.LastIndexOf('/');
        return slash < 0 ? "" : normalized[..slash];
    }

    public static string FileName(string path)
    {
        var normalized = path.Replace('\\', '/');
        return normalized[(normalized.LastIndexOf('/') + 1)..];
    }

    /// <summary>Joins a directory and a relative path and normalizes <c>.</c> and <c>..</c>; null when it leaves the root.</summary>
    public static string? Combine(string directory, string relative)
    {
        var value = relative.Trim().Trim('"', '\'').Replace('\\', '/');
        if (value.Length == 0) return directory;
        var parts = new List<string>();
        var combined = value.StartsWith('/') ? value.TrimStart('/') : directory.Length == 0 ? value : directory + "/" + value;
        foreach (var segment in combined.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".") continue;
            if (segment == "..")
            {
                if (parts.Count == 0) return null;
                parts.RemoveAt(parts.Count - 1);
                continue;
            }
            parts.Add(segment);
        }
        return string.Join('/', parts);
    }

    /// <summary>True when a path is the directory itself or below it.</summary>
    public static bool IsUnder(string path, string directory) =>
        directory.Length == 0 || string.Equals(path, directory, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(directory + "/", StringComparison.OrdinalIgnoreCase);

    /// <summary>A matcher for a member glob relative to <paramref name="baseDirectory"/> (<c>*</c> one segment, <c>**</c> any depth, <c>?</c>).</summary>
    public static Func<string, bool> Glob(string baseDirectory, string pattern)
    {
        var value = pattern.Trim().Trim('"', '\'').Replace('\\', '/');
        while (value.StartsWith("./", StringComparison.Ordinal)) value = value[2..];
        value = value.TrimEnd('/');
        if (value.EndsWith("/package.json", StringComparison.OrdinalIgnoreCase)) value = value[..^"/package.json".Length];
        var full = Combine(baseDirectory, value) ?? "\0";
        if (full.IndexOfAny(['*', '?', '[', '{']) < 0) return path => string.Equals(path, full, StringComparison.OrdinalIgnoreCase);
        var regex = new StringBuilder("^");
        for (var i = 0; i < full.Length; i++)
        {
            var c = full[i];
            if (c == '*' && i + 1 < full.Length && full[i + 1] == '*')
            {
                regex.Append(".*");
                i++;
                if (i + 1 < full.Length && full[i + 1] == '/') { i++; regex.Append("/?"); }
            }
            else if (c == '*') regex.Append("[^/]*");
            else if (c == '?') regex.Append("[^/]");
            else if (c == '{')
            {
                var close = full.IndexOf('}', i);
                if (close < 0) { regex.Append(Regex.Escape("{")); continue; }
                regex.Append("(?:").Append(string.Join('|', full[(i + 1)..close].Split(',').Select(Regex.Escape))).Append(')');
                i = close;
            }
            else regex.Append(Regex.Escape(c.ToString()));
        }
        regex.Append('$');
        var compiled = new Regex(regex.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
        return path =>
        {
            try { return compiled.IsMatch(path); }
            catch (RegexMatchTimeoutException) { return false; }
        };
    }
}
