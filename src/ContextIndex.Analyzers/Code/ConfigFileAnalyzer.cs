using System.Text.RegularExpressions;
using ContextIndex.Analyzers.Text;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;

namespace ContextIndex.Analyzers.Code;

/// <summary>
/// Key-path-aware analyzer for configuration files: YAML, JSON (with comments), TOML, INI/properties and <c>.env</c> templates.
/// Chunks follow the key structure: top-level keys (tables, sections) are segments whose heading path is the key path
/// (<c>services &gt; web &gt; environment</c>), entries larger than the target chunk size are split at their child keys, and
/// small neighbours are merged. Top-level and second-level keys are reported as sections. No entities are emitted.
/// </summary>
/// <remarks>Files that typically hold secrets (<c>.env</c>, key stores, credential files) are never indexed at all, see
/// <see cref="SensitiveFiles"/>; <c>.env.example</c>-style templates are.</remarks>
public sealed partial class ConfigFileAnalyzer : IContentAnalyzer
{
    public const string AnalyzerId = "config";
    private const int MaxNodes = 20_000;
    private const int MaxSections = 400;

    public string Id => AnalyzerId;
    public string DisplayName => "Configuration (YAML, JSON, TOML, INI, .env templates)";
    public string Version => "1.0.0";
    public int Priority => 50;

    public bool CanAnalyze(SourceFileDescriptor file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return SourceLanguages.ForPath(file.RelativePath) is { Depth: LanguageDepth.Configuration };
    }

    public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(file);
        cancellationToken.ThrowIfCancellationRequested();
        var analysis = new DocumentAnalysis { Title = System.IO.Path.GetFileName(file.RelativePath) };
        var content = DocumentLines.WithoutBom(file.Content);
        var lines = TextUtilities.SplitLines(content);
        var lastLine = DocumentLines.LastLine(lines);
        if (string.IsNullOrWhiteSpace(content))
        {
            analysis.Chunks = [];
            return Task.FromResult(analysis);
        }
        try
        {
            var language = SourceLanguages.ForPath(file.RelativePath)?.Id;
            var nodes = language switch
            {
                "yaml" => Yaml(lines, lastLine),
                "json" => Json(content, lastLine),
                "toml" => Toml(lines, lastLine),
                "ini" => Ini(lines, lastLine, file.RelativePath.EndsWith(".properties", StringComparison.OrdinalIgnoreCase)),
                "msbuild" or "maven" => Xml(content, lines),
                "solution" when file.RelativePath.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase) => Xml(content, lines),
                _ => [],
            };
            cancellationToken.ThrowIfCancellationRequested();
            if (nodes.Count == 0)
            {
                analysis.Chunks = DocumentLines.ParagraphChunks(lines, lastLine, context.ChunkTargetCharacters, context.ChunkMaxCharacters);
                return Task.FromResult(analysis);
            }
            AddSections(nodes, analysis);
            analysis.Chunks = Chunks(lines, lastLine, nodes, context.ChunkTargetCharacters, context.ChunkMaxCharacters);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Info, "Configuration structure not recognized: " + ex.Message, null, AnalyzerId));
            analysis.Sections.Clear();
            analysis.Chunks = DocumentLines.ParagraphChunks(lines, lastLine, context.ChunkTargetCharacters, context.ChunkMaxCharacters);
        }
        return Task.FromResult(analysis);
    }

    /// <summary>A key (or table, section, array element) with its line range and children.</summary>
    internal sealed class ConfigNode(string label, int startLine, int indent)
    {
        public string Label { get; } = label;
        public int StartLine { get; } = startLine;
        public int EndLine { get; set; } = startLine;
        public int Indent { get; } = indent;
        /// <summary>A YAML list item (siblings at the same indentation close it, its parent key stays open).</summary>
        public bool IsItem { get; init; }
        public List<ConfigNode> Children { get; } = [];
    }

    // ───────────────────────── chunks and sections ─────────────────────────

    private static void AddSections(List<ConfigNode> nodes, DocumentAnalysis analysis)
    {
        foreach (var node in nodes)
        {
            if (analysis.Sections.Count >= MaxSections) return;
            analysis.Sections.Add(new ExtractedSection(null, node.Label, 1, node.StartLine, node.EndLine));
            foreach (var child in node.Children)
            {
                if (analysis.Sections.Count >= MaxSections) return;
                analysis.Sections.Add(new ExtractedSection(null, child.Label, 2, child.StartLine, child.EndLine));
            }
        }
    }

    internal static List<ExtractedChunk> Chunks(string[] lines, int lastLine, List<ConfigNode> nodes, int target, int max)
    {
        var boundaries = new List<ChunkSegment>();
        if (nodes[0].StartLine > 1) boundaries.Add(new ChunkSegment(1, 0, null));
        target = Math.Max(200, target); // as the chunk builder
        AddBoundaries(nodes, null, lines, target, boundaries, depth: 0);
        var ordered = boundaries.GroupBy(b => b.StartLine).Select(g => g.Last()).OrderBy(b => b.StartLine).ToList();
        var segments = new List<ChunkSegment>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            var end = i + 1 < ordered.Count ? ordered[i + 1].StartLine - 1 : lastLine;
            if (end >= ordered[i].StartLine) segments.Add(ordered[i] with { EndLine = end });
        }
        return ChunkBuilder.Build(lines, segments, target, max);
    }

    private static void AddBoundaries(List<ConfigNode> siblings, string? parentPath, string[] lines, int target, List<ChunkSegment> boundaries, int depth)
    {
        var previousSplit = false;
        foreach (var node in siblings)
        {
            var path = parentPath is null ? node.Label : parentPath + " > " + node.Label;
            // Large entries are split at their children so every chunk keeps a precise key path; a split entry and the entry
            // after it start new chunks, small neighbours are merged.
            var split = node.Children.Count > 0 && depth < 6 && Size(lines, node.StartLine, node.EndLine) > target;
            boundaries.Add(new ChunkSegment(LeadingCommentStart(lines, node.StartLine), 0, path, StartsNewChunk: split || previousSplit));
            previousSplit = split;
            if (!split) continue;
            AddBoundaries(node.Children, path, lines, target, boundaries, depth + 1);
            var after = node.Children[^1].EndLine + 1;
            if (after <= node.EndLine) boundaries.Add(new ChunkSegment(after, 0, path));
        }
    }

    private static int LeadingCommentStart(string[] lines, int line)
    {
        var start = line;
        for (var l = line - 1; l >= 1; l--)
        {
            var text = lines[l - 1].TrimStart();
            if (text.StartsWith('#') || text.StartsWith("//", StringComparison.Ordinal) || text.StartsWith(';')) start = l;
            else break;
        }
        return start;
    }

    private static int Size(string[] lines, int start, int end)
    {
        var size = 0;
        for (var l = start; l <= end && l <= lines.Length; l++) size += lines[l - 1].Length + 1;
        return size;
    }

    private static void Close(Stack<ConfigNode> stack, int nextLine, string[] lines, Func<ConfigNode, bool> shouldClose)
    {
        while (stack.Count > 0 && shouldClose(stack.Peek()))
        {
            var node = stack.Pop();
            node.EndLine = LastNonBlank(lines, node.StartLine, nextLine - 1);
        }
    }

    private static int LastNonBlank(string[] lines, int from, int to)
    {
        for (var l = Math.Min(to, lines.Length); l > from; l--)
        {
            var text = lines[l - 1].TrimStart();
            if (text.Length > 0 && !text.StartsWith('#')) return l;
        }
        return from;
    }

    private static string Clip(string label)
    {
        var text = label.Trim().Trim('"', '\'');
        return text.Length > 60 ? text[..60] : text;
    }

    // ───────────────────────── YAML ─────────────────────────

    [GeneratedRegex(@"^(?<indent>[ ]*)(?<dash>-[ ]+)?(?<key>""[^""]*""|'[^']*'|[^\s#'""{}\[\],&*!|>%@`\-][^#:]*?|-[^\s#:][^#:]*?)[ ]*:(?:[ ]+(?<value>.*?))?[ ]*(?:#.*)?$", RegexOptions.ExplicitCapture)]
    private static partial Regex YamlKey();

    [GeneratedRegex(@"^[|>][+\-]?[0-9]?$")]
    private static partial Regex YamlBlockScalar();

    internal static List<ConfigNode> Yaml(string[] lines, int lastLine)
    {
        var roots = new List<ConfigNode>();
        var stack = new Stack<ConfigNode>();
        var scalarIndent = -1;
        var count = 0;
        for (var line = 1; line <= lastLine; line++)
        {
            var text = lines[line - 1];
            if (string.IsNullOrWhiteSpace(text)) continue;
            var indent = text.Length - text.TrimStart(' ').Length;
            if (scalarIndent >= 0)
            {
                if (indent > scalarIndent) continue;
                scalarIndent = -1;
            }
            var trimmed = text.TrimStart();
            if (trimmed.StartsWith('#')) continue;
            if (trimmed.StartsWith("---", StringComparison.Ordinal) || trimmed.StartsWith("...", StringComparison.Ordinal))
            {
                Close(stack, line, lines, _ => true);
                continue;
            }
            var match = YamlKey().Match(text);
            if (!match.Success) continue;
            var dash = match.Groups["dash"].Success;
            var keyIndent = indent + (dash ? match.Groups["dash"].Length : 0);
            var value = match.Groups["value"].Success ? match.Groups["value"].Value.Trim() : "";
            var key = Clip(match.Groups["key"].Value);
            if (YamlBlockScalar().IsMatch(value)) scalarIndent = keyIndent;
            if (dash)
            {
                // A list item that is a mapping: named after its first key's value (`- name: web` → "web").
                Close(stack, line, lines, n => n.Indent > indent || n.Indent == indent && n.IsItem);
                var label = value.Length > 0 && value.Length <= 60 && !YamlBlockScalar().IsMatch(value) ? "[" + Clip(value) + "]" : "[" + key + "]";
                var item = new ConfigNode(label, line, indent) { IsItem = true };
                Attach(item);
                stack.Push(item);
                continue; // the item's first key is part of the item; its other keys are deeper than the dash
            }
            Close(stack, line, lines, n => n.Indent >= keyIndent);
            var node = new ConfigNode(key, line, keyIndent);
            Attach(node);
            stack.Push(node);
            if (++count > MaxNodes) break;
        }
        Close(stack, lastLine + 1, lines, _ => true);
        return roots;

        void Attach(ConfigNode node)
        {
            if (stack.Count > 0) stack.Peek().Children.Add(node);
            else roots.Add(node);
        }
    }

    // ───────────────────────── JSON ─────────────────────────

    internal static List<ConfigNode> Json(string content, int lastLine)
    {
        var text = content.Replace("\r\n", "\n", StringComparison.Ordinal);
        var index = new LineIndex(text);
        var roots = new List<ConfigNode>();
        var position = 0;
        var count = 0;
        SkipTrivia(text, ref position);
        if (position >= text.Length) return roots;
        var top = new ConfigNode("$", 1, 0);
        ParseValue(text, ref position, top, 0);
        top.EndLine = lastLine;
        // An object at the top: its keys are the roots; an array: its elements.
        return top.Children;

        void ParseValue(string s, ref int p, ConfigNode owner, int depth)
        {
            if (depth > 256) throw new FormatException("JSON nesting is too deep.");
            SkipTrivia(s, ref p);
            if (p >= s.Length) return;
            var c = s[p];
            if (c == '{')
            {
                p++;
                while (true)
                {
                    SkipTrivia(s, ref p);
                    if (p >= s.Length) return;
                    if (s[p] == '}') { p++; return; }
                    if (s[p] == ',') { p++; continue; }
                    if (s[p] != '"') throw new FormatException($"Expected a key at line {index.LineOf(p)}.");
                    var keyStart = p;
                    var key = ReadString(s, ref p);
                    SkipTrivia(s, ref p);
                    if (p < s.Length && s[p] == ':') p++;
                    var node = new ConfigNode(Clip(key), index.LineOf(keyStart), depth);
                    if (depth < 5 && ++count < MaxNodes) owner.Children.Add(node);
                    ParseValue(s, ref p, node, depth + 1);
                    node.EndLine = Math.Max(node.StartLine, index.LineOf(Math.Max(keyStart, p - 1)));
                }
            }
            if (c == '[')
            {
                p++;
                var element = 0;
                while (true)
                {
                    SkipTrivia(s, ref p);
                    if (p >= s.Length) return;
                    if (s[p] == ']') { p++; return; }
                    if (s[p] == ',') { p++; continue; }
                    var start = p;
                    var item = new ConfigNode("[" + element++ + "]", index.LineOf(start), depth);
                    var isContainer = s[p] is '{' or '[';
                    ParseValue(s, ref p, item, depth + 1);
                    if (p == start) throw new FormatException($"Unexpected '{s[p]}' at line {index.LineOf(p)}.");
                    item.EndLine = Math.Max(item.StartLine, index.LineOf(Math.Max(start, p - 1)));
                    if (isContainer && depth < 5 && ++count < MaxNodes) owner.Children.Add(item);
                }
            }
            if (c == '"') { ReadString(s, ref p); return; }
            while (p < s.Length && s[p] is not (',' or '}' or ']' or '\n')) p++;
        }
    }

    private static void SkipTrivia(string s, ref int p)
    {
        while (p < s.Length)
        {
            if (char.IsWhiteSpace(s[p])) { p++; continue; }
            if (s[p] == '/' && p + 1 < s.Length && s[p + 1] == '/')
            {
                while (p < s.Length && s[p] != '\n') p++;
                continue;
            }
            if (s[p] == '/' && p + 1 < s.Length && s[p + 1] == '*')
            {
                var end = s.IndexOf("*/", p + 2, StringComparison.Ordinal);
                p = end < 0 ? s.Length : end + 2;
                continue;
            }
            break;
        }
    }

    private static string ReadString(string s, ref int p)
    {
        var start = ++p;
        while (p < s.Length && s[p] != '"')
        {
            if (s[p] == '\\') p++;
            p++;
        }
        var value = s[start..Math.Min(p, s.Length)];
        p = Math.Min(p + 1, s.Length);
        return value;
    }

    // ───────────────────────── TOML ─────────────────────────

    [GeneratedRegex(@"^\s*\[\[?\s*(?<name>[^\]]+?)\s*\]\]?\s*(?:#.*)?$", RegexOptions.ExplicitCapture)]
    private static partial Regex TomlTable();

    [GeneratedRegex(@"^\s*(?<key>""[^""]*""|'[^']*'|[A-Za-z0-9_\-.]+)\s*=", RegexOptions.ExplicitCapture)]
    private static partial Regex TomlKey();

    internal static List<ConfigNode> Toml(string[] lines, int lastLine)
    {
        var roots = new List<ConfigNode>();
        ConfigNode? table = null;
        ConfigNode? key = null;
        string? multiline = null;
        var depth = 0;
        for (var line = 1; line <= lastLine; line++)
        {
            var text = lines[line - 1];
            if (multiline is not null)
            {
                if (CountOf(text, multiline) % 2 == 1) multiline = null;
                continue;
            }
            if (depth > 0)
            {
                depth += Brackets(text);
                continue;
            }
            var trimmed = text.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#')) continue;
            var header = TomlTable().Match(text);
            if (header.Success && !trimmed.Contains('='))
            {
                Finish(key, line);
                Finish(table, line);
                key = null;
                var name = string.Join(" > ", header.Groups["name"].Value.Split('.').Select(Clip));
                table = new ConfigNode(name, line, 0);
                roots.Add(table);
                continue;
            }
            var match = TomlKey().Match(text);
            if (!match.Success) continue;
            Finish(key, line);
            key = new ConfigNode(Clip(match.Groups["key"].Value), line, 1);
            if (table is not null) table.Children.Add(key);
            else roots.Add(key);
            var value = text[(match.Index + match.Length)..];
            foreach (var quote in new[] { "\"\"\"", "'''" })
            {
                if (CountOf(value, quote) % 2 == 1) { multiline = quote; break; }
            }
            if (multiline is null) depth = Math.Max(0, Brackets(value));
        }
        Finish(key, lastLine + 1);
        Finish(table, lastLine + 1);
        return roots;

        void Finish(ConfigNode? node, int nextLine)
        {
            if (node is not null) node.EndLine = LastNonBlank(lines, node.StartLine, nextLine - 1);
        }

        static int CountOf(string text, string token)
        {
            var count = 0;
            for (var i = text.IndexOf(token, StringComparison.Ordinal); i >= 0; i = text.IndexOf(token, i + token.Length, StringComparison.Ordinal)) count++;
            return count;
        }

        static int Brackets(string text)
        {
            var balance = 0;
            var quoted = false;
            foreach (var c in text)
            {
                if (c == '"') quoted = !quoted;
                if (quoted) continue;
                if (c == '#') break;
                if (c is '[' or '{') balance++;
                else if (c is ']' or '}') balance--;
            }
            return balance;
        }
    }

    // ───────────────────────── XML (MSBuild, Maven, .slnx) ─────────────────────────

    /// <summary>The root element's children (property and item groups, POM sections) and their children as nodes.</summary>
    internal static List<ConfigNode> Xml(string content, string[] lines)
    {
        var settings = new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null, MaxCharactersFromEntities = 1024 };
        using var reader = System.Xml.XmlReader.Create(new StringReader(content), settings);
        var document = System.Xml.Linq.XDocument.Load(reader, System.Xml.Linq.LoadOptions.SetLineInfo);
        var roots = new List<ConfigNode>();
        if (document.Root is null) return roots;
        var elements = document.Root.Elements().ToList();
        for (var i = 0; i < elements.Count && roots.Count < MaxSections; i++)
        {
            var element = elements[i];
            var next = i + 1 < elements.Count ? XmlLine(elements[i + 1]) : DocumentLines.LastLine(lines) + 1;
            var node = new ConfigNode(XmlLabel(element), XmlLine(element), 0) { EndLine = LastNonBlank(lines, XmlLine(element), next - 1) };
            var children = element.Elements().ToList();
            for (var c = 0; c < children.Count && c < 200; c++)
            {
                var childNext = c + 1 < children.Count ? XmlLine(children[c + 1]) : node.EndLine + 1;
                node.Children.Add(new ConfigNode(XmlLabel(children[c]), XmlLine(children[c]), 1) { EndLine = LastNonBlank(lines, XmlLine(children[c]), childNext - 1) });
            }
            roots.Add(node);
        }
        return roots;
    }

    private static int XmlLine(System.Xml.Linq.XElement element) =>
        element is System.Xml.IXmlLineInfo info && info.HasLineInfo() ? info.LineNumber : 1;

    /// <summary>"ItemGroup", "PackageReference Markdig", "Project src/A/A.csproj", "dependency guava".</summary>
    private static string XmlLabel(System.Xml.Linq.XElement element)
    {
        var name = element.Name.LocalName;
        var detail = element.Attributes().FirstOrDefault(a => a.Name.LocalName is "Include" or "Name" or "Path" or "Update")?.Value
                     ?? element.Elements().FirstOrDefault(e => e.Name.LocalName == "artifactId")?.Value;
        return Clip(string.IsNullOrWhiteSpace(detail) ? name : name + " " + detail.Trim());
    }

    // ───────────────────────── INI / properties ─────────────────────────

    [GeneratedRegex(@"^\s*\[(?<name>[^\]]+)\]\s*(?:[#;].*)?$", RegexOptions.ExplicitCapture)]
    private static partial Regex IniSection();

    [GeneratedRegex(@"^\s*(?<key>[^=:#;!\s\[][^=:]*?)\s*[=:]", RegexOptions.ExplicitCapture)]
    private static partial Regex IniKey();

    internal static List<ConfigNode> Ini(string[] lines, int lastLine, bool properties)
    {
        var roots = new List<ConfigNode>();
        ConfigNode? section = null;
        ConfigNode? group = null;
        for (var line = 1; line <= lastLine; line++)
        {
            var text = lines[line - 1];
            var trimmed = text.Trim();
            if (trimmed.Length == 0 || trimmed[0] is '#' or ';' or '!') continue;
            var header = IniSection().Match(text);
            if (header.Success)
            {
                if (section is { Children.Count: > 0 }) section.Children[^1].EndLine = LastNonBlank(lines, section.Children[^1].StartLine, line - 1);
                Finish(section, line);
                Finish(group, line);
                group = null;
                section = new ConfigNode(Clip(header.Groups["name"].Value), line, 0);
                roots.Add(section);
                continue;
            }
            var match = IniKey().Match(text);
            if (!match.Success) continue;
            var key = match.Groups["key"].Value.Trim();
            if (section is not null)
            {
                var child = new ConfigNode(Clip(key), line, 1);
                if (section.Children.Count > 0) section.Children[^1].EndLine = LastNonBlank(lines, section.Children[^1].StartLine, line - 1);
                section.Children.Add(child);
                continue;
            }
            // properties without sections: consecutive keys with the same first segment form a group (spring.datasource.*).
            var first = properties ? key.Split('.')[0] : key;
            if (group is null || group.Label != Clip(first))
            {
                Finish(group, line);
                group = new ConfigNode(Clip(first), line, 0);
                roots.Add(group);
            }
        }
        Finish(section, lastLine + 1);
        Finish(group, lastLine + 1);
        if (section is { Children.Count: > 0 }) section.Children[^1].EndLine = LastNonBlank(lines, section.Children[^1].StartLine, section.EndLine);
        return roots;

        void Finish(ConfigNode? node, int nextLine)
        {
            if (node is not null) node.EndLine = LastNonBlank(lines, node.StartLine, nextLine - 1);
        }
    }
}
