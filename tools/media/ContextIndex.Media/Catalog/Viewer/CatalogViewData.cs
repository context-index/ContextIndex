// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;
using ContextIndex.Media.Translations;
using Microsoft.Data.Sqlite;

namespace ContextIndex.Media.Catalog.Viewer;

/// <summary>
/// What the catalog viewer knows besides the database: the <c>data-ui-id</c> values in the markup (with their files), the resource
/// strings (the translations' texts; the glossary findings are computed from them with the database's glossary), the commit and where
/// the images come from. All optional: without them the viewer shows the database alone.
/// </summary>
public sealed record CatalogViewExtras
{
    /// <summary><c>data-ui-id</c> → the component files that carry it (<see cref="CatalogCoverage.UiIdsInMarkup"/>); null when not scanned.</summary>
    public IReadOnlyDictionary<string, List<string>>? UiIds { get; init; }

    /// <summary>The UI strings in every language (the database keeps only hashes of the translations).</summary>
    public ResourceStrings? Strings { get; init; }

    public string? Commit { get; init; }

    /// <summary>Where the page loads screenshots from: a URL prefix (<c>/img/</c> when served, a relative folder for a file), or null (placeholders).</summary>
    public string? ImageBase { get; init; }

    /// <summary>The database as shown to the reader (a path relative to the repository).</summary>
    public string? Source { get; init; }

    public DateTime Generated { get; init; } = DateTime.UtcNow;
}

/// <summary>
/// The data of the catalog viewer (<c>media catalog view</c>), read from the catalog database (<c>media-catalog.sqlite</c>, read only):
/// the <b>core</b> (summary statistics, every feature with its state and coverage, every asset with its variants, the links between them,
/// the open flags, the translation keys with their stale marks and the glossary) is always part of the page; the <b>parts</b> (flag reason
/// chains, feature details, translation context, translation texts, glossary findings) are loaded when a view needs them, from
/// <c>/data/&lt;part&gt;.json</c> when served or from inline blocks of a static report.
/// </summary>
public sealed class CatalogViewData
{
    /// <summary>The parts loaded on demand, in the order a static report embeds them.</summary>
    public static readonly string[] PartNames = ["details", "chains", "context", "strings", "glossary"];

    /// <summary>Kinds that render as markup and so are expected to carry a <c>data-ui-id</c> (behaviours and settings need not).</summary>
    public static readonly string[] MarkupKinds = ["page", "section", "element", "dialog", "action"];

    /// <summary>JSON safe inside an HTML <c>&lt;script&gt;</c> element (&lt;, &gt;, &amp; and quotes escaped) that keeps non-Latin text readable.</summary>
    public static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    public JsonObject Core { get; }

    public IReadOnlyDictionary<string, JsonNode> Parts { get; }

    private CatalogViewData(JsonObject core, IReadOnlyDictionary<string, JsonNode> parts)
    {
        Core = core;
        Parts = parts;
    }

    public JsonObject Summary => Core["summary"]!.AsObject();

    public string CoreJson() => Core.ToJsonString(Json);

    public string PartJson(string name) => Parts.TryGetValue(name, out var part) ? part.ToJsonString(Json) : "null";

    /// <summary>Opens a catalog database read only (the viewer never writes it).</summary>
    public static SqliteConnection OpenReadOnly(string file)
    {
        if (!File.Exists(file)) throw new InvalidOperationException($"{file} does not exist: run media catalog build");
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    public static CatalogViewData Load(SqliteConnection c, CatalogViewExtras? extras = null)
    {
        extras ??= new CatalogViewExtras();

        // Features with their state, coverage and data-ui-id.
        var featureIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        var features = new JsonArray();
        var details = new JsonObject();
        var coverage = Rows(c, "SELECT id, screenshots, videos, tutorials FROM feature_coverage", r => (Id: r.GetString(0), S: r.GetInt32(1), V: r.GetInt32(2), T: r.GetInt32(3)))
            .ToDictionary(x => x.Id, StringComparer.Ordinal);
        var lists = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.Ordinal);
        foreach (var (table, column, name) in new[] { ("feature_sources", "path", "sources"), ("feature_resx", "key", "resx"), ("feature_settings", "key", "settings"),
                     ("feature_api", "endpoint", "api"), ("feature_cli", "command", "cli"), ("feature_related", "related_id", "related") })
        {
            var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var (feature, value) in Rows(c, $"SELECT feature_id, {column} FROM {table} ORDER BY feature_id, ordinal", r => (r.GetString(0), r.GetString(1))))
            {
                if (!map.TryGetValue(feature, out var list)) map[feature] = list = [];
                list.Add(value);
            }
            lists[name] = map;
        }
        var rows = Rows(c, """
            SELECT f.id, f.parent, f.kind, f.title, f.route, f.description, f.permission, f.tutorial_notes, f.extra, s.status, s.reason, s.checked_commit
            FROM features f LEFT JOIN feature_state s ON s.feature_id = f.id ORDER BY f.id
            """, r => (Id: r.GetString(0), Parent: Str(r, 1), Kind: r.GetString(2), Title: r.GetString(3), Route: Str(r, 4), Description: Str(r, 5),
                Permission: Str(r, 6), Notes: Str(r, 7), Extra: Str(r, 8), State: Str(r, 9), Reason: Str(r, 10), Checked: Str(r, 11)));
        foreach (var f in rows) featureIndex[f.Id] = featureIndex.Count;
        foreach (var f in rows)
        {
            var cov = coverage.GetValueOrDefault(f.Id);
            var o = new JsonObject { ["id"] = f.Id, ["kind"] = f.Kind, ["title"] = f.Title };
            if (f.Parent is not null && featureIndex.TryGetValue(f.Parent, out var parent)) o["p"] = parent;
            if (f.Route is not null) o["route"] = f.Route;
            if (f.Description is not null) o["desc"] = f.Description;
            if (f.State is not null) o["state"] = f.State;
            if (extras.UiIds is not null) o["ui"] = extras.UiIds.ContainsKey(f.Id);
            o["cov"] = new JsonArray(cov.S, cov.V, cov.T);
            features.Add(o);

            var d = new JsonObject();
            if (f.Permission is not null) d["permission"] = f.Permission;
            if (f.Reason is not null) d["reason"] = f.Reason;
            if (f.Checked is not null) d["checked"] = f.Checked;
            if (f.Notes is not null) d["notes"] = f.Notes;
            foreach (var (name, map) in lists)
                if (map.TryGetValue(f.Id, out var values)) d[name] = Array(values);
            if (extras.UiIds?.GetValueOrDefault(f.Id) is { } files) d["uiFiles"] = Array(files);
            if (f.Extra is not null && JsonNode.Parse(f.Extra) is JsonObject extra && extra.Count > 0) d["extra"] = extra;
            if (d.Count > 0) details[f.Id] = d;
        }

        // Assets, their variants and links.
        var assetIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        var assets = new JsonArray();
        var variants = Rows(c, """
            SELECT asset_id, variant, file, status, reason, generated, commit_sha, direction, width, height, same_as, location, bytes
            FROM asset_variants ORDER BY asset_id, variant
            """, r => (Asset: r.GetString(0), Node: Variant(r))).ToLookup(v => v.Asset, v => v.Node, StringComparer.Ordinal);
        foreach (var (id, type, key, title, status, doc) in Rows(c, "SELECT id, type, key, title, status, doc FROM assets ORDER BY type, key",
                     r => (r.GetString(0), r.GetString(1), r.GetString(2), Str(r, 3), r.GetString(4), r.GetString(5))))
        {
            assetIndex[id] = assetIndex.Count;
            var o = new JsonObject { ["id"] = id, ["type"] = type, ["key"] = key, ["title"] = title, ["status"] = status };
            var parsed = JsonNode.Parse(doc) as JsonObject ?? [];
            foreach (var field in new[] { "area", "kind", "route", "description", "docs", "composition", "languages", "theme", "durationSeconds", "group", "goal", "audience", "steps", "notes" })
                // A screenshot's title is its description already.
                if (parsed[field] is { } value && !(type == "screenshot" && field == "description"))
                    o[field] = value.DeepClone();
            if (type == "tutorial" && parsed["status"] is { } declared) o["declared"] = declared.DeepClone();
            o["variants"] = new JsonArray(variants[id].Select(v => (JsonNode)v.DeepClone()).ToArray());
            assets.Add(o);
        }
        var links = new JsonArray();
        foreach (var (asset, feature, relation, origin, rule) in Rows(c, "SELECT asset_id, feature_id, relation, origin, rule FROM asset_features ORDER BY asset_id, feature_id, relation",
                     r => (r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), Str(r, 4))))
            if (assetIndex.TryGetValue(asset, out var a) && featureIndex.TryGetValue(feature, out var f))
                links.Add(new JsonArray(a, f, relation, origin, rule));

        // Open flags: the pairs in the core, the reason chains (long) as a part.
        var flags = new JsonArray();
        var chains = new JsonArray();
        foreach (var (asset, feature, chain, raised, commit) in Rows(c, "SELECT asset_id, feature_id, chain, raised_at, raised_commit FROM asset_flags ORDER BY asset_id, feature_id",
                     r => (r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), Str(r, 4))))
            if (assetIndex.TryGetValue(asset, out var a) && featureIndex.TryGetValue(feature, out var f))
            {
                flags.Add(new JsonArray(a, f, raised, commit));
                chains.Add(chain);
            }

        var (translations, languages, context, strings) = LoadTranslations(c, extras.Strings);
        var glossary = new JsonArray();
        var terms = new List<GlossaryTerm>();
        foreach (var (id, english, note, doc) in Rows(c, "SELECT id, english, note, doc FROM glossary_terms ORDER BY id", r => (r.GetString(0), r.GetString(1), Str(r, 2), r.GetString(3))))
        {
            var parsed = JsonNode.Parse(doc) as JsonObject ?? [];
            terms.Add(TranslationText.ToTerm(parsed));
            glossary.Add(new JsonObject
            {
                ["id"] = id, ["en"] = parsed["en"]?.DeepClone() ?? new JsonArray(english), ["note"] = note,
                ["forms"] = parsed["translations"]?.DeepClone() ?? new JsonObject(), ["exceptions"] = parsed["exceptions"]?.DeepClone() ?? new JsonArray(),
                ["keys"] = Scalar(c, "SELECT COUNT(*) FROM translation_usage WHERE kind = 'term' AND value = $v", ("$v", id)),
            });
        }
        var found = extras.Strings is null ? null : new Glossary(terms).Check(extras.Strings);
        var glossaryFindings = found is null ? null : new JsonArray(found
            .OrderBy(g => g.Term, StringComparer.Ordinal).ThenBy(g => g.Language, StringComparer.Ordinal).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => (JsonNode)new JsonObject { ["term"] = g.Term, ["lang"] = g.Language, ["key"] = g.Key, ["text"] = g.Translation, ["approved"] = Array(g.Approved) }).ToArray());

        var core = new JsonObject
        {
            ["meta"] = new JsonObject
            {
                ["generated"] = extras.Generated.ToString("yyyy-MM-dd HH:mm 'UTC'", System.Globalization.CultureInfo.InvariantCulture),
                ["commit"] = extras.Commit, ["source"] = extras.Source, ["images"] = extras.ImageBase,
                ["uiIdsScanned"] = extras.UiIds is not null, ["stringsLoaded"] = extras.Strings is not null,
                ["languages"] = Array(languages), ["themes"] = Array(Themes(c)), ["markupKinds"] = Array(MarkupKinds),
            },
            ["summary"] = Summarize(c, extras, languages, found?.Count),
            ["features"] = features,
            ["assets"] = assets,
            ["links"] = links,
            ["flags"] = flags,
            ["translations"] = translations,
            ["glossary"] = glossary,
        };
        var parts = new Dictionary<string, JsonNode>(StringComparer.Ordinal)
        {
            ["details"] = details,
            ["chains"] = chains,
            ["context"] = context,
        };
        if (strings is not null) parts["strings"] = strings;
        if (glossaryFindings is not null) parts["glossary"] = glossaryFindings;
        return new CatalogViewData(core, parts);
    }

    /// <summary>The statistics of the overview, all from the database (plus the markup scan for <c>data-ui-id</c>).</summary>
    private static JsonObject Summarize(SqliteConnection c, CatalogViewExtras extras, IReadOnlyList<string> languages, int? glossaryFindings)
    {
        var kinds = new JsonObject();
        foreach (var (kind, total, s, v, t) in Rows(c, """
                     SELECT kind, COUNT(*), SUM(screenshots > 0), SUM(videos > 0), SUM(tutorials > 0) FROM feature_coverage GROUP BY kind ORDER BY kind
                     """, r => (r.GetString(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4))))
            kinds[kind] = new JsonObject { ["total"] = total, ["screenshots"] = s, ["videos"] = v, ["tutorials"] = t };

        var features = Scalar(c, "SELECT COUNT(*) FROM features");
        var coverage = new JsonObject
        {
            ["withoutScreenshot"] = Scalar(c, "SELECT COUNT(*) FROM feature_coverage WHERE screenshots = 0"),
            ["withoutVideo"] = Scalar(c, "SELECT COUNT(*) FROM feature_coverage WHERE videos = 0"),
            ["withoutTutorial"] = Scalar(c, "SELECT COUNT(*) FROM feature_coverage WHERE tutorials = 0"),
            ["withoutAny"] = Scalar(c, "SELECT COUNT(*) FROM feature_coverage WHERE screenshots = 0 AND videos = 0 AND tutorials = 0"),
        };
        if (extras.UiIds is not null)
        {
            var markup = Rows(c, $"SELECT id FROM features WHERE kind IN ({string.Join(", ", MarkupKinds.Select(k => $"'{k}'"))})", r => r.GetString(0)).ToList();
            coverage["markupFeatures"] = markup.Count;
            coverage["withoutUiId"] = markup.Count(id => !extras.UiIds.ContainsKey(id));
            coverage["withUiId"] = markup.Count(extras.UiIds.ContainsKey);
        }

        var assets = new JsonObject();
        foreach (var (type, status, count) in Rows(c, "SELECT type, status, COUNT(*) FROM assets GROUP BY type, status ORDER BY type, status", r => (r.GetString(0), r.GetString(1), r.GetInt32(2))))
        {
            if (assets[type] is not JsonObject byStatus) assets[type] = byStatus = new JsonObject();
            byStatus[status] = count;
        }
        var variants = new JsonObject();
        foreach (var (type, status, count) in Rows(c, """
                     SELECT a.type, v.status, COUNT(*) FROM asset_variants v JOIN assets a ON a.id = v.asset_id GROUP BY a.type, v.status ORDER BY a.type, v.status
                     """, r => (r.GetString(0), r.GetString(1), r.GetInt32(2))))
        {
            if (variants[type] is not JsonObject byStatus) variants[type] = byStatus = new JsonObject();
            byStatus[status] = count;
        }
        var states = new JsonObject();
        foreach (var (status, count) in Rows(c, "SELECT status, COUNT(*) FROM feature_state GROUP BY status ORDER BY status", r => (r.GetString(0), r.GetInt32(1))))
            states[status] = count;

        var translations = new JsonObject();
        foreach (var language in languages)
        {
            // A language is expected for a key when its resource set has that language at all (Arabic has no file of some sets).
            var expected = Scalar(c, """
                SELECT COUNT(*) FROM translations t
                WHERE t.resource_set IN (SELECT DISTINCT t2.resource_set FROM translations t2 JOIN json_each(t2.hashes) h WHERE h.key = $l)
                """, ("$l", language));
            var present = Scalar(c, "SELECT COUNT(*) FROM translation_languages WHERE language = $l", ("$l", language));
            var stale = Scalar(c, "SELECT COUNT(*) FROM translation_stale WHERE language = $l", ("$l", language));
            translations[language] = new JsonObject { ["current"] = present - stale, ["stale"] = stale, ["missing"] = Math.Max(0, expected - present) };
        }

        return new JsonObject
        {
            ["features"] = features,
            ["kinds"] = kinds,
            ["featureStates"] = states,
            ["coverage"] = coverage,
            ["assets"] = assets,
            ["variants"] = variants,
            ["flags"] = new JsonObject
            {
                ["open"] = Scalar(c, "SELECT COUNT(*) FROM asset_flags"),
                ["assets"] = Scalar(c, "SELECT COUNT(DISTINCT asset_id) FROM asset_flags"),
                ["features"] = Scalar(c, "SELECT COUNT(DISTINCT feature_id) FROM asset_flags"),
            },
            ["links"] = Scalar(c, "SELECT COUNT(*) FROM asset_features"),
            ["translations"] = new JsonObject
            {
                ["keys"] = Scalar(c, "SELECT COUNT(*) FROM translations"),
                ["notes"] = Scalar(c, "SELECT COUNT(*) FROM translations WHERE note IS NOT NULL"),
                ["glossaryTerms"] = Scalar(c, "SELECT COUNT(*) FROM glossary_terms"),
                ["glossaryFindings"] = glossaryFindings,
                ["languages"] = translations,
            },
        };
    }

    private static (JsonArray Keys, IReadOnlyList<string> Languages, JsonObject Context, JsonObject? Strings) LoadTranslations(SqliteConnection c, ResourceStrings? resources)
    {
        var languages = Rows(c, "SELECT DISTINCT language FROM translation_languages ORDER BY language", r => r.GetString(0)).ToList();
        var stale = Rows(c, "SELECT key, language, english_was, since, commit_sha FROM translation_stale ORDER BY key, language",
                r => (Key: r.GetString(0), Language: r.GetString(1), Was: r.GetString(2), Since: r.GetString(3), Commit: Str(r, 4)))
            .ToLookup(s => s.Key, StringComparer.Ordinal);
        var keys = new JsonArray();
        foreach (var (key, set, english, hashes, note) in Rows(c, "SELECT key, resource_set, english, hashes, note FROM translations ORDER BY key",
                     r => (r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), Str(r, 4))))
        {
            var present = (JsonNode.Parse(hashes) as JsonObject ?? []).Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
            var o = new JsonObject { ["key"] = key, ["en"] = english, ["has"] = string.Join(",", languages.Where(present.Contains)) };
            if (set.Length > 0) o["set"] = set;
            if (note is not null) o["note"] = note;
            if (stale[key].Any())
                o["stale"] = new JsonObject(stale[key].Select(s => KeyValuePair.Create(s.Language,
                    (JsonNode?)new JsonObject { ["was"] = s.Was, ["since"] = s.Since, ["commit"] = s.Commit })));
            keys.Add(o);
        }
        var context = new JsonObject();
        foreach (var (key, doc) in Rows(c, "SELECT key, doc FROM translation_context ORDER BY key", r => (r.GetString(0), r.GetString(1))))
            if (JsonNode.Parse(doc) is JsonObject o)
            {
                o.Remove("key");
                context[key] = o;
            }
        JsonObject? strings = null;
        if (resources is not null)
        {
            strings = new JsonObject();
            foreach (var (key, _) in resources.English)
            {
                var texts = new JsonObject();
                foreach (var language in resources.Languages.Skip(1))
                    if (resources.Value(language, key) is { } value) texts[language] = value;
                if (resources.Comments.TryGetValue(key, out var comment)) texts["comment"] = comment;
                if (texts.Count > 0) strings[key] = texts;
            }
        }
        return (keys, languages, context, strings);
    }

    private static IReadOnlyList<string> Themes(SqliteConnection c)
    {
        var head = Rows(c, "SELECT value FROM meta WHERE key = 'screenshots.registry'", r => r.GetString(0)).FirstOrDefault();
        return head is not null && JsonNode.Parse(head)?["themes"] is JsonArray themes ? themes.Select(t => t!.GetValue<string>()).ToList() : ["light", "dark"];
    }

    private static JsonObject Variant(SqliteDataReader r)
    {
        var o = new JsonObject { ["v"] = r.GetString(1), ["status"] = r.GetString(3) };
        void Set(string name, int i)
        {
            if (r.IsDBNull(i)) return;
            o[name] = r.GetValue(i) switch
            {
                double d => JsonValue.Create(d),
                long l => JsonValue.Create(l),
                var v => JsonValue.Create(Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture)),
            };
        }
        Set("file", 2);
        Set("reason", 4);
        Set("generated", 5);
        Set("commit", 6);
        Set("dir", 7);
        Set("w", 8);
        Set("h", 9);
        Set("same", 10);
        Set("location", 11);
        Set("bytes", 12);
        return o;
    }

    private static JsonArray Array(IEnumerable<string> values) => new(values.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());

    private static string? Str(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    private static int Scalar(SqliteConnection c, string sql, params (string, object)[] parameters)
    {
        using var command = c.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return Convert.ToInt32(command.ExecuteScalar() ?? 0, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static List<T> Rows<T>(SqliteConnection c, string sql, Func<SqliteDataReader, T> map)
    {
        using var command = c.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var list = new List<T>();
        while (reader.Read()) list.Add(map(reader));
        return list;
    }
}
