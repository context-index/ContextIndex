// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using System.Text.RegularExpressions;

namespace ContextIndex.Media.Catalog.Viewer;

/// <summary>
/// The catalog viewer's page: one HTML document with its style sheet, script and the core data inline (no external resource, no
/// network; the content security policy allows nothing else). A static report (<c>--out</c>) also embeds every part; the served page
/// loads them from <c>/data/&lt;part&gt;.json</c> when a view needs them.
/// </summary>
public static partial class CatalogViewPage
{
    private static readonly Lazy<string> Template = new(() => Resource("viewer.html"));
    private static readonly Lazy<string> Style = new(() => Resource("viewer.css"));
    private static readonly Lazy<string> Script = new(() => Resource("viewer.js"));

    public static string Render(CatalogViewData data, bool served)
    {
        var parts = new StringBuilder();
        if (!served)
            foreach (var name in CatalogViewData.PartNames.Where(data.Parts.ContainsKey))
                parts.Append("<script type=\"application/json\" id=\"part-").Append(name).Append("\">").Append(data.PartJson(name)).Append("</script>\n");
        // One pass over the template: inserted text (data included) is never scanned for placeholders again.
        return Placeholder().Replace(Template.Value, m => m.Groups[1].Value switch
        {
            "CSS" => Style.Value,
            "JS" => Script.Value,
            "CORE" => data.CoreJson(),
            "PARTS" => parts.ToString(),
            "MODE" => served ? "served" : "static",
            _ => m.Value,
        });
    }

    private static string Resource(string name)
    {
        using var stream = typeof(CatalogViewPage).Assembly.GetManifestResourceStream("ContextIndex.Media.Catalog.Viewer." + name)
                           ?? throw new InvalidOperationException(name + " is not embedded");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [GeneratedRegex(@"/\*(CSS|JS|CORE|PARTS|MODE)\*/")]
    private static partial Regex Placeholder();
}
