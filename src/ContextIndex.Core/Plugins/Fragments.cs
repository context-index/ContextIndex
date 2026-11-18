using ContextIndex.Core.Knowledge;

namespace ContextIndex.Core.Plugins;

/// <summary>
/// Plugin that understands embedded fragments of a language (e.g. fenced <c>sql</c> blocks inside Markdown).
/// The indexing engine routes fragments to the first implementation whose <see cref="CanAnalyzeFragment"/> matches.
/// </summary>
public interface IFragmentLanguageAnalyzer
{
    string Id { get; }
    bool CanAnalyzeFragment(string language);
    Task<DocumentAnalysis> AnalyzeFragmentAsync(AnalysisContext context, string language, string content, int firstLine, CancellationToken cancellationToken);
}
