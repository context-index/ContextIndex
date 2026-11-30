namespace ContextIndex.Infrastructure.Configuration;

/// <summary>
/// The online documentation behind the Help icon of the top bar and the Documentation entry of the user menu
/// (<c>ContextIndex:Documentation</c>). Nothing is fetched: the web interface only links to the site.
/// </summary>
public sealed class DocumentationOptions
{
    /// <summary>The project's documentation site (GitHub Pages).</summary>
    public const string DefaultBaseUrl = "https://context-index.github.io/ContextIndex/";

    /// <summary>
    /// Address of the documentation site (the Docusaurus site of <c>docs-site/</c>), for example a mirror inside a company network. An
    /// empty value hides the Help icon and the Documentation entry.
    /// </summary>
    public string? BaseUrl { get; set; } = DefaultBaseUrl;
}
