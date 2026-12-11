// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Text;

/// <summary>
/// Groups of document kinds that search filters accept besides the kinds themselves: <c>documentation</c> (also <c>docs</c>),
/// <c>code</c>, <c>schema</c>, <c>configuration</c> and <c>attachments</c>. A document's kind always comes from the file (its extension, file name or
/// shebang), never from the source folder it was indexed from: a Markdown file in a folder indexed as code is <c>markdown</c> and
/// belongs to <c>documentation</c>.
/// </summary>
public static class DocumentKindGroups
{
    /// <summary>Kinds of attachments: PDF, Word, PowerPoint, Excel and images (<see cref="Indexing.AttachmentFormats"/>).</summary>
    public static IReadOnlyList<string> Attachments { get; } = ["pdf", "docx", "pptx", "xlsx", Indexing.AttachmentFormats.ImageKind];

    /// <summary>Kinds of documentation formats: prose, web pages, diagrams and attachments.</summary>
    public static IReadOnlyList<string> Documentation { get; } = ["markdown", "text", "html", "svg", "mermaid", .. Attachments];

    /// <summary>Kinds of database schemas and scripts.</summary>
    public static IReadOnlyList<string> Schema { get; } = ["sql"];

    /// <summary>Kinds of programming, script and build languages except SQL (which is <see cref="Schema"/>).</summary>
    public static IReadOnlyList<string> Code { get; } =
        [.. SourceLanguages.All.Where(l => l.IsCode && l.Id != "sql").Select(l => l.Id)];

    /// <summary>Kinds of configuration formats (YAML, JSON, MSBuild projects, solutions, ...).</summary>
    public static IReadOnlyList<string> Configuration { get; } =
        [.. SourceLanguages.All.Where(l => l.Depth == LanguageDepth.Configuration).Select(l => l.Id)];

    private static readonly Dictionary<string, IReadOnlyList<string>> Groups = new(StringComparer.OrdinalIgnoreCase)
    {
        ["documentation"] = Documentation,
        ["docs"] = Documentation,
        ["code"] = Code,
        ["schema"] = Schema,
        ["configuration"] = Configuration,
        ["config"] = Configuration,
        ["attachments"] = Attachments,
    };

    /// <summary>The group names a filter accepts (lower case).</summary>
    public static IReadOnlyCollection<string> Names => Groups.Keys;

    /// <summary>True when <paramref name="value"/> names a group rather than a single kind.</summary>
    public static bool IsGroup(string? value) => value is not null && Groups.ContainsKey(value.Trim());

    /// <summary>
    /// The document kinds a filter selects: group names are replaced by their kinds, every other value is a kind (lower case). Empty
    /// and duplicate values are dropped; the order of first occurrence is kept.
    /// </summary>
    public static IReadOnlyList<string> Expand(IEnumerable<string?>? values)
    {
        var kinds = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in values ?? [])
        {
            var value = raw?.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(value)) continue;
            if (Groups.TryGetValue(value, out var group))
            {
                foreach (var kind in group)
                    if (seen.Add(kind)) kinds.Add(kind);
            }
            else if (seen.Add(value)) kinds.Add(value);
        }
        return kinds;
    }
}
