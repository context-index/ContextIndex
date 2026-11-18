using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using ContextIndex.Analyzers.Common;
using ContextIndex.Analyzers.Mermaid;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Analyzers.Html;

/// <summary>
/// Analyzer for HTML pages and SVG files: title, numbered heading sections, visible-text chunks with HTML source line
/// provenance and diagram facts (data-attribute diagrams, Graphviz SVG, embedded Mermaid, relationship tables).
/// Documents are parsed with AngleSharp without a browsing context, so scripts are never executed.
/// </summary>
public sealed class HtmlAnalyzer : IContentAnalyzer
{
    public const string AnalyzerId = "html";

    /// <summary>Maximum element nesting kept by the parser; deeper elements become siblings (protects recursive walks).</summary>
    private const int MaximumDepth = 256;

    private readonly IDiagramParser mermaidParser;

    public HtmlAnalyzer()
        : this(new MermaidDiagramParser())
    {
    }

    /// <param name="mermaidParser">Parser used for embedded Mermaid when the context offers no fragment analyzer.</param>
    public HtmlAnalyzer(IDiagramParser mermaidParser)
    {
        ArgumentNullException.ThrowIfNull(mermaidParser);
        this.mermaidParser = mermaidParser;
    }

    public string Id => AnalyzerId;

    public string DisplayName => "HTML and SVG diagrams";

    public string Version => "1.0.0";

    public int Priority => 100;

    public bool CanAnalyze(SourceFileDescriptor file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var extension = ExtensionOf(file.Extension, file.RelativePath);
        return extension is ".html" or ".htm" or ".svg";
    }

    public async Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(file);
        cancellationToken.ThrowIfCancellationRequested();

        var analysis = new DocumentAnalysis();
        var content = file.Content ?? "";
        var fileTitle = Path.GetFileNameWithoutExtension(file.RelativePath);
        IDocument document;
        try
        {
            var parser = new HtmlParser(new HtmlParserOptions
            {
                IsKeepingSourceReferences = true,
                IsScripting = false,
                MaximumDepth = MaximumDepth,
            });
            document = parser.ParseDocument(content);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            analysis.Title = fileTitle;
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Error, $"HTML parsing failed: {ex.Message}", null, Id));
            return analysis;
        }

        using (document)
        {
            try
            {
                var map = HtmlSourceMap.Build(document, content);
                var sections = HtmlSections.Extract(document, map, context.DocumentKey);
                var title = TitleOf(document) ?? fileTitle;
                analysis.Title = title;
                if (HeadingNumbering.TryParse(title, out var numbering, out _)) analysis.Numbering = numbering;
                analysis.Language = LanguageOf(document);
                sections.Emit(analysis);
                analysis.Chunks = HtmlTextChunker.Build(document, map, sections, context.ChunkTargetCharacters, context.ChunkMaxCharacters);
                await new HtmlDiagramExtractor(context, analysis, map, sections, mermaidParser)
                    .ExtractAsync(document, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                analysis.Title ??= fileTitle;
                analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Error, $"HTML analysis failed: {ex.Message}", null, Id));
            }
        }
        return analysis;
    }

    private static string ExtensionOf(string? extension, string relativePath)
    {
        var value = string.IsNullOrEmpty(extension) ? Path.GetExtension(relativePath) : extension;
        if (!value.StartsWith('.')) value = "." + value;
        return value.ToLowerInvariant();
    }

    /// <summary>HTML <c>&lt;title&gt;</c>, else the first <c>h1</c>, else the SVG root's own <c>&lt;title&gt;</c>.</summary>
    private static string? TitleOf(IDocument document)
    {
        var htmlTitle = document.All.FirstOrDefault(e => HtmlDom.IsHtml(e) && e.LocalName == "title");
        var text = HtmlDom.Collapse(htmlTitle?.TextContent);
        if (text.Length > 0) return text;
        var h1 = document.All.FirstOrDefault(e => HtmlDom.IsHtml(e) && e.LocalName == "h1");
        text = HtmlDom.Collapse(h1?.TextContent);
        if (text.Length > 0) return text;
        var svg = document.All.FirstOrDefault(e => HtmlDom.IsSvg(e) && e.LocalName == "svg");
        var svgTitle = svg?.Children.FirstOrDefault(c => c.LocalName == "title");
        text = HtmlDom.Collapse(svgTitle?.TextContent);
        return text.Length > 0 ? text : null;
    }

    private static string? LanguageOf(IDocument document)
    {
        var lang = document.DocumentElement?.GetAttribute("lang")?.Trim();
        if (string.IsNullOrEmpty(lang) || lang.Length < 2 || !char.IsLetter(lang[0]) || !char.IsLetter(lang[1])) return null;
        return lang[..2].ToLowerInvariant();
    }
}
