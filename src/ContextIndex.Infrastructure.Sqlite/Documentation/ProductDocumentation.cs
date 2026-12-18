// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Chat.Tools;
using Microsoft.Data.Sqlite;

namespace ContextIndex.Infrastructure.Sqlite.Documentation;

/// <summary>A section of a documentation page, as it is indexed.</summary>
internal sealed record DocumentationChunk(string? Anchor, string Title, string Text);

/// <summary>
/// The documentation of this build (docs-site, embedded as a zip by the project file), searched with SQLite FTS5 in memory: one index per
/// language, built at its first use; nothing is written to disk, no model and no network are needed. A language's index holds its own pages
/// and the English page where it has none. Registered for every host, also when the knowledge store is PostgreSQL.
/// </summary>
internal sealed partial class ProductDocumentation(ContextIndexOptions options) : IDocumentationSearch, IDisposable
{
    private const string Resource = "ContextIndex.documentation.zip";
    private const int MaxChunkChars = 1400;
    private const string DefaultLanguage = "en";
    private static readonly string[] Languages = ["en", "de", "fr", "es", "it", "pt", "tr", "el", "ar"];

    /// <summary>Question words and fillers of the nine languages: they say nothing about the page that is looked for.</summary>
    private static readonly HashSet<string> StopWords = new(
        ("how do does did can the an and or of to in on is are was were my me it this that what which where when why with for from about there you " +
         "your have has get " +
         "wie ich der die das den dem ein eine einen und oder ist sind kann mit für von zu im auf wo welche warum wenn du man bei " +
         "comment je le la les un une des et ou est sont peux pour de du au aux avec dans que quoi où quel quelle " +
         "cómo como yo el los las una es son puedo para del con en qué dónde donde cuál " +
         "io lo gli che cosa dove quale posso sono di per " +
         "eu os as um uma são em no na onde qual " +
         "nasıl ben bir ve veya için ile mi mı mu mü ne nerede hangi " +
         "πώς πως να το τα την τον οι και ή είναι για με σε στο στη τι πού ποιο μπορώ " +
         "كيف ما ماذا هل في على من إلى عن أن أو هذا هذه أين متى أستطيع يمكنني لي").Split(' ', StringSplitOptions.RemoveEmptyEntries),
        StringComparer.Ordinal);

    // ponytail: one lock for building and querying; a few milliseconds per query, an index per connection if that ever queues.
    private readonly Lock gate = new();
    private readonly Dictionary<string, SqliteConnection> indexes = new(StringComparer.Ordinal);

    public IReadOnlyList<DocumentationSection> Search(string query, string? language, int limit)
    {
        var code = language?.Split('-')[0].ToLowerInvariant() is { } value && Languages.Contains(value) ? value : DefaultLanguage;
        var match = Match(query);
        if (match.Length == 0) return [];
        limit = Math.Clamp(limit, 1, 20);
        lock (gate)
        {
            var found = Query(code, match, limit);
            return found.Count > 0 || code == DefaultLanguage ? found : Query(DefaultLanguage, match, limit);
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            foreach (var connection in indexes.Values) connection.Dispose();
            indexes.Clear();
        }
    }

    /// <summary>The FTS5 query: any of the words (longer ones also as prefixes), Arabic words with and without their article.</summary>
    private static string Match(string query)
    {
        var words = ProductName().Replace(query.Length > 1000 ? query[..1000] : query, " ");
        var terms = new List<string>();
        foreach (var term in KnowledgeRows.QueryTerms(words).Where(t => !StopWords.Contains(t)))
        {
            terms.Add(term);
            if (term[0] is >= '\u0600' and <= '\u06FF')
                terms.Add(term.StartsWith("ال", StringComparison.Ordinal) && term.Length > 3 ? term[2..] : "ال" + term);
        }
        return string.Join(" OR ", terms.Distinct(StringComparer.Ordinal)
            .Select(t => "\"" + t.Replace("\"", "", StringComparison.Ordinal) + "\"" + (t.Length >= 4 ? "*" : "")));
    }

    private List<DocumentationSection> Query(string language, string match, int limit)
    {
        using var command = Index(language).CreateCommand();
        // The generated API reference mentions every word; it ranks behind the guides.
        command.CommandText = "SELECT heading, url, plain FROM docs WHERE docs MATCH $match ORDER BY bm25(docs, 6.0, 1.0) * weight LIMIT $limit";
        command.Parameters.AddWithValue("$match", match);
        command.Parameters.AddWithValue("$limit", limit * 4);
        using var reader = command.ExecuteReader();
        var result = new List<DocumentationSection>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (result.Count < limit && reader.Read())
        {
            var section = new DocumentationSection(reader.GetString(0), reader.GetString(1), reader.GetString(2));
            if (seen.Add(section.Url + "\n" + section.Title)) result.Add(section);
        }
        return result;
    }

    private SqliteConnection Index(string language)
    {
        if (indexes.TryGetValue(language, out var existing)) return existing;
        var connection = new SqliteConnection("Data Source=:memory:;Pooling=False");
        connection.Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "CREATE VIRTUAL TABLE docs USING fts5(title, body, heading UNINDEXED, plain UNINDEXED, url UNINDEXED, weight UNINDEXED, "
                              + "tokenize='unicode61 remove_diacritics 2')";
        command.ExecuteNonQuery();
        command.CommandText = "INSERT INTO docs(title, body, heading, plain, url, weight) VALUES ($title, $body, $heading, $plain, $url, $weight)";
        // The links open the pages of the version this build includes, like the Help links.
        var version = options.Documentation.ResolveVersion();
        foreach (var name in new[] { "$title", "$body", "$heading", "$plain", "$url", "$weight" })
            command.Parameters.Add(new SqliteParameter { ParameterName = name });
        foreach (var (route, markdown) in ReadPages(language).OrderBy(p => p.Key, StringComparer.Ordinal))
            foreach (var chunk in Parse(route, markdown))
            {
                command.Parameters["$title"].Value = KeywordText.Normalize(chunk.Title);
                command.Parameters["$body"].Value = KeywordText.Normalize(chunk.Text);
                command.Parameters["$heading"].Value = chunk.Title;
                command.Parameters["$plain"].Value = chunk.Text;
                command.Parameters["$url"].Value = Url(options.Documentation.BaseUrl, language, route, chunk.Anchor, version);
                command.Parameters["$weight"].Value = route.Contains("reference", StringComparison.Ordinal) ? 0.5 : 1.0;
                command.ExecuteNonQuery();
            }
        transaction.Commit();
        return indexes[language] = connection;
    }

    /// <summary>The embedded Markdown pages of a language by route ("user-guide/ai-chat"), English where the language has no page.</summary>
    internal static IReadOnlyDictionary<string, string> ReadPages(string language)
    {
        using var stream = typeof(ProductDocumentation).Assembly.GetManifestResourceStream(Resource)
                           ?? throw new InvalidOperationException("The embedded documentation is missing from this build.");
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        var pages = new Dictionary<string, string>(StringComparer.Ordinal);
        string[] folders = language == DefaultLanguage ? ["en/"] : ["en/", language + "/docusaurus-plugin-content-docs/current/"];
        foreach (var folder in folders)
            foreach (var entry in zip.Entries)
            {
                var name = entry.FullName.Replace('\\', '/');
                if (!name.StartsWith(folder, StringComparison.Ordinal) || name.EndsWith('/')) continue;
                using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                pages[Route(name[folder.Length..])] = reader.ReadToEnd();
            }
        return pages;
    }

    /// <summary>The site's route of a page file: without the extension; an index page is its folder.</summary>
    internal static string Route(string path)
    {
        var route = path[..path.LastIndexOf('.')];
        return route == "index" ? "" : route.EndsWith("/index", StringComparison.Ordinal) ? route[..^"/index".Length] : route;
    }

    /// <summary>
    /// The address of a section on the documentation site, as <c>[base][language/]docs/[version/]route#anchor</c> (the pages of the version
    /// this build includes, see <see cref="DocumentationOptions.ResolveVersion"/>); empty without a base address.
    /// </summary>
    internal static string Url(string? baseUrl, string language, string route, string? anchor, string? version = null)
    {
        if (!Uri.TryCreate(baseUrl?.Trim(),UriKind.Absolute, out var site) || (site.Scheme != Uri.UriSchemeHttp && site.Scheme != Uri.UriSchemeHttps))
            return "";
        var url = site.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/" + (language == DefaultLanguage ? "" : language + "/") + "docs"
                  + (DocumentationOptions.IsVersionFolder(version) ? "/" + version : "")
                  + (route.Length == 0 ? "" : "/" + route);
        return anchor is null ? url : url + "#" + anchor;
    }

    // ------------------------------------------------------------------ parsing a page

    /// <summary>A page as sections by heading: plain Markdown without front matter, imports, comments and tags (their text stays).</summary>
    internal static IReadOnlyList<DocumentationChunk> Parse(string route, string markdown)
    {
        var text = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).TrimStart('\uFEFF');
        string? pageTitle = null;
        var body = new StringBuilder();
        if (text.StartsWith("---\n", StringComparison.Ordinal) && text.IndexOf("\n---", 3, StringComparison.Ordinal) is var end and > 0)
        {
            var front = text[..end];
            text = text[(end + 4)..];
            pageTitle = Field(front, "title");
            if (Field(front, "description") is { } description) body.Append(description).Append('\n');
        }
        var chunks = new List<DocumentationChunk>();
        var slugs = new Dictionary<string, int>(StringComparer.Ordinal);
        string? heading = null, anchor = null, fence = null;
        foreach (var line in Comment().Replace(text, "").Split('\n'))
        {
            var trimmed = line.TrimStart();
            if (fence is not null)
            {
                body.Append(line).Append('\n');
                if (trimmed.StartsWith(fence, StringComparison.Ordinal)) fence = null;
                continue;
            }
            if (Fence().Match(trimmed) is { Success: true } opening) fence = opening.Value;
            else if (line.StartsWith("import ", StringComparison.Ordinal) || line.StartsWith("export ", StringComparison.Ordinal)) continue;
            else if (Heading().Match(line) is { Success: true } match)
            {
                var title = Plain(match.Groups["text"].Value);
                if (match.Groups["level"].Length == 1)
                {
                    pageTitle ??= title;
                    continue;
                }
                Flush();
                heading = title;
                anchor = match.Groups["id"].Success ? match.Groups["id"].Value : Slug(title, slugs);
                continue;
            }
            else if (Admonition().Match(line) is { Success: true } admonition)
            {
                if (admonition.Groups["title"].Value.Length > 0) body.Append(admonition.Groups["title"].Value).Append('\n');
                continue;
            }
            body.Append(line).Append('\n');
        }
        Flush();
        return chunks;

        void Flush()
        {
            var plain = Clean(body.ToString());
            body.Clear();
            if (plain.Length == 0) return;
            var page = pageTitle ?? route;
            var title = heading is null ? page : page + " › " + heading;
            var piece = new StringBuilder();
            foreach (var row in plain.Split('\n'))
            {
                if (piece.Length > 0 && piece.Length + row.Length > MaxChunkChars)
                {
                    chunks.Add(new DocumentationChunk(anchor, title, piece.ToString().Trim()));
                    piece.Clear();
                }
                piece.Append(row).Append('\n');
            }
            if (piece.ToString().Trim() is { Length: > 0 } rest) chunks.Add(new DocumentationChunk(anchor, title, rest));
        }
    }

    private static string? Field(string frontMatter, string name)
    {
        var line = frontMatter.Split('\n').FirstOrDefault(l => l.StartsWith(name + ":", StringComparison.Ordinal));
        var value = line?[(name.Length + 1)..].Trim().Trim('"', '\'');
        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>The text without tags, image and link addresses; code (fenced and inline) is untouched.</summary>
    private static string Clean(string markdown)
    {
        var text = MarkupOrCode().Replace(markdown, m => m.Groups["code"].Success ? m.Value
            : m.Value.StartsWith("<br", StringComparison.OrdinalIgnoreCase) ? " " : m.Groups["label"].Value);
        return BlankLines().Replace(WebUtility.HtmlDecode(text), "\n\n").Trim();
    }

    private static string Plain(string heading) => Clean(heading).Replace("`", "", StringComparison.Ordinal).Replace("**", "", StringComparison.Ordinal);

    /// <summary>The anchor the site generates for a heading without an explicit id (github-slugger, as Docusaurus uses it).</summary>
    internal static string Slug(string heading, Dictionary<string, int> seen)
    {
        var slug = new StringBuilder();
        foreach (var c in heading.ToLowerInvariant())
        {
            if (c == ' ') slug.Append('-');
            else if (char.IsLetterOrDigit(c) || c is '-' or '_' || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark)
                slug.Append(c);
        }
        var value = slug.ToString();
        if (!seen.TryGetValue(value, out var count))
        {
            seen[value] = 0;
            return value;
        }
        seen[value] = count + 1;
        return value + "-" + (count + 1).ToString(CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"\bcontext[\s-]?index\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex ProductName();

    [GeneratedRegex(@"\{/\*[\s\S]*?\*/\}|<!--[\s\S]*?-->", RegexOptions.CultureInvariant, 5000)]
    private static partial Regex Comment();

    [GeneratedRegex(@"^(?:`{3,}|~{3,})", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Fence();

    [GeneratedRegex(@"^(?<level>#{1,6})\s+(?<text>.*?)(?:\s*\{#(?<id>[^}\s]+)\})?\s*$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Heading();

    [GeneratedRegex(@"^\s*:::+[\w-]*(?:\[(?<title>[^\]]*)\]|\s+(?<title>.*?))?\s*$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Admonition();

    /// <summary>Code (kept), a head block, a tag (JSX attributes may hold braces) or an image/link (its label stays).</summary>
    [GeneratedRegex(@"(?<code>```[\s\S]*?```|``[^\n]*?``|`[^`\n]*`)|<head>[\s\S]*?</head>|</?[A-Za-z][\w.-]*(?:\s+[\w:.-]+(?:=(?:""[^""]*""|'[^']*'|\{(?:[^{}]|\{(?:[^{}]|\{[^{}]*\})*\})*\}))?)*\s*/?>|!?\[(?<label>[^\[\]]*)\]\([^)\s]*(?:\s+""[^""]*"")?\)", RegexOptions.CultureInvariant, 5000)]
    private static partial Regex MarkupOrCode();

    [GeneratedRegex(@"\n\s*\n(?:\s*\n)+", RegexOptions.CultureInvariant, 5000)]
    private static partial Regex BlankLines();
}
