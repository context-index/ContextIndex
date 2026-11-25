using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Screenshots;
using ContextIndex.Media.Videos;
using Microsoft.Data.Sqlite;

namespace ContextIndex.Media.Catalog;

/// <summary>Everything the catalog holds, as read from (and written to) its committed text files.</summary>
public sealed class CatalogSet
{
    public const string FeaturesFile = "features.jsonl";
    public const string TutorialsFile = "tutorials.jsonl";
    public const string LinksFile = "asset-features.jsonl";
    public const string StatesFile = "feature-state.jsonl";
    public const string FlagsFile = "asset-flags.jsonl";

    public List<Feature> Features { get; set; } = [];
    public List<Tutorial> Tutorials { get; set; } = [];
    /// <summary>Links of screenshots and videos (tutorial links come from the tutorials' feature lists).</summary>
    public List<AssetFeature> Links { get; set; } = [];
    public List<FeatureState> States { get; set; } = [];
    public List<AssetFlag> Flags { get; set; } = [];
    public ScreenshotRegistry Screenshots { get; set; } = new();
    public VideoRegistry Videos { get; set; } = new();

    public static string ScreenshotAsset(string id) => "screenshot:" + id;
    public static string VideoAsset(string id) => "video:" + id;
    public static string TutorialAsset(string id) => "tutorial:" + id;

    /// <summary>Every asset id with its type.</summary>
    public IEnumerable<(string Id, string Type)> Assets() =>
        Screenshots.Shots.Select(s => (ScreenshotAsset(s.Id), "screenshot"))
            .Concat(Videos.Compositions.Select(c => (VideoAsset(c.Id), "video")))
            .Concat(Tutorials.Select(t => (TutorialAsset(t.Id), "tutorial")));

    /// <summary>All links: the stored ones and those of the tutorials (explains).</summary>
    public IEnumerable<AssetFeature> AllLinks() =>
        Links.Concat(Tutorials.SelectMany(t => t.Features.Select(f => new AssetFeature(TutorialAsset(t.Id), f, "explains", "manual", null))));

    public static CatalogSet Load(string root, MediaConfig config)
    {
        var dir = Path.Combine(root, config.Catalog.Directory);
        IEnumerable<JsonObject> Read(string name) =>
            File.Exists(Path.Combine(dir, name)) ? CatalogText.ReadLines(File.ReadAllText(Path.Combine(dir, name)), name) : [];
        return new CatalogSet
        {
            Features = Read(FeaturesFile).Select(CatalogText.ToFeature).ToList(),
            Tutorials = Read(TutorialsFile).Select(CatalogText.ToTutorial).ToList(),
            Links = Read(LinksFile).Select(CatalogText.ToLink).ToList(),
            States = Read(StatesFile).Select(CatalogText.ToState).ToList(),
            Flags = Read(FlagsFile).Select(CatalogText.ToFlag).ToList(),
            Screenshots = ScreenshotRegistry.Load(Path.Combine(root, config.Screenshots.Registry)),
            Videos = VideoRegistry.Load(Path.Combine(root, config.Videos.Registry)),
        };
    }

    /// <summary>The canonical text of the catalog's own files (the registries have their own writers).</summary>
    public IReadOnlyDictionary<string, string> Texts() => new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [FeaturesFile] = CatalogText.Join(Features.OrderBy(f => f.Id, StringComparer.Ordinal).Select(CatalogText.Line)),
        [TutorialsFile] = CatalogText.Join(Tutorials.OrderBy(t => t.Id, StringComparer.Ordinal).Select(CatalogText.Line)),
        [LinksFile] = CatalogText.Join(Links.OrderBy(l => l.Asset, StringComparer.Ordinal).ThenBy(l => l.Feature, StringComparer.Ordinal)
            .ThenBy(l => l.Relation, StringComparer.Ordinal).Select(CatalogText.Line)),
        [StatesFile] = CatalogText.Join(States.OrderBy(s => s.Feature, StringComparer.Ordinal).Select(CatalogText.Line)),
        [FlagsFile] = CatalogText.Join(Flags.OrderBy(f => f.Asset, StringComparer.Ordinal).ThenBy(f => f.Feature, StringComparer.Ordinal).Select(CatalogText.Line)),
    };

    public void Save(string root, MediaConfig config)
    {
        var dir = Path.Combine(root, config.Catalog.Directory);
        Directory.CreateDirectory(dir);
        foreach (var (name, text) in Texts())
        {
            var temp = Path.Combine(dir, name + ".tmp");
            File.WriteAllText(temp, text);
            File.Move(temp, Path.Combine(dir, name), overwrite: true);
        }
    }
}

/// <summary>
/// The SQLite working and query store (<c>tools/media/catalog/schema.sql</c>): built from a <see cref="CatalogSet"/> and exported back to
/// one without loss (every asset keeps its full registry entry in <c>assets.doc</c>, every feature its further fields in <c>extra</c>).
/// </summary>
public static class CatalogStore
{
    public static string Schema()
    {
        using var stream = typeof(CatalogStore).Assembly.GetManifestResourceStream("ContextIndex.Media.Catalog.schema.sql")
                           ?? throw new InvalidOperationException("schema.sql is not embedded");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static SqliteConnection Open(string? file)
    {
        if (file is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            if (File.Exists(file)) File.Delete(file);
        }
        var connection = new SqliteConnection(file is null ? "Data Source=:memory:" : new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    private static void Exec(SqliteConnection c, string sql, params (string, object?)[] parameters)
    {
        using var command = c.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    public static void Build(SqliteConnection c, CatalogSet set)
    {
        Exec(c, Schema());
        using var transaction = c.BeginTransaction();
        Exec(c, "INSERT INTO meta VALUES ('schema', '1')");
        var screenshotsHead = JsonSerializer.SerializeToNode(set.Screenshots, ScreenshotRegistry.Json)!.AsObject();
        screenshotsHead.Remove("shots");
        Exec(c, "INSERT INTO meta VALUES ('screenshots.registry', $v)", ("$v", screenshotsHead.ToJsonString()));
        var videosHead = JsonSerializer.SerializeToNode(set.Videos, VideoRegistry.Json)!.AsObject();
        videosHead.Remove("compositions");
        Exec(c, "INSERT INTO meta VALUES ('videos.registry', $v)", ("$v", videosHead.ToJsonString()));

        foreach (var f in set.Features)
        {
            Exec(c, "INSERT INTO features VALUES ($id, $parent, $kind, $title, $route, $description, $permission, $notes, $extra)",
                ("$id", f.Id), ("$parent", f.Parent), ("$kind", f.Kind), ("$title", f.Title), ("$route", f.Route), ("$description", f.Description),
                ("$permission", f.Permission), ("$notes", f.TutorialNotes), ("$extra", f.Extra.Count > 0 ? f.Extra.ToJsonString() : null));
        }
        // Child rows after every feature exists (a feature may name a parent or a related feature further down).
        foreach (var f in set.Features)
        {
            foreach (var (table, column, values) in new[] { ("feature_sources", "path", f.Sources), ("feature_resx", "key", f.Resx), ("feature_settings", "key", f.Settings),
                         ("feature_api", "endpoint", f.Api), ("feature_cli", "command", f.Cli), ("feature_related", "related_id", f.Related) })
                foreach (var (value, index) in values.Distinct().Select((v, i) => (v, i)))
                    Exec(c, $"INSERT INTO {table} (feature_id, {column}, ordinal) VALUES ($f, $v, $i)", ("$f", f.Id), ("$v", value), ("$i", index));
        }
        foreach (var s in set.States)
            Exec(c, "INSERT INTO feature_state VALUES ($f, $fp, $s, $r, $c)", ("$f", s.Feature), ("$fp", s.Fingerprint), ("$s", s.Status), ("$r", s.Reason), ("$c", s.CheckedCommit));

        var flagged = set.Flags.Select(f => f.Asset).ToHashSet(StringComparer.Ordinal);
        foreach (var shot in set.Screenshots.Shots)
        {
            var id = CatalogSet.ScreenshotAsset(shot.Id);
            var worst = new[] { Statuses.Failed, Statuses.Missing, Statuses.Outdated }.FirstOrDefault(s => shot.Variants.Values.Any(v => v.Status == s)) ?? Statuses.Valid;
            var doc = JsonSerializer.SerializeToNode(shot, ScreenshotRegistry.Json)!.AsObject();
            doc.Remove("variants");
            Exec(c, "INSERT INTO assets VALUES ($id, 'screenshot', $key, $title, $status, $doc)", ("$id", id), ("$key", shot.Id), ("$title", shot.Description),
                ("$status", flagged.Contains(id) ? "needs-regeneration" : worst), ("$doc", doc.ToJsonString()));
            foreach (var (key, v) in shot.Variants)
                Exec(c, "INSERT INTO asset_variants VALUES ($a, $v, $file, $sha, $bytes, $fp, $gen, $commit, $status, $reason, $dir, $w, $h, $same, NULL)",
                    ("$a", id), ("$v", key), ("$file", v.File), ("$sha", v.Sha256), ("$bytes", v.Bytes), ("$fp", v.Fingerprint), ("$gen", v.Generated),
                    ("$commit", v.Commit), ("$status", v.Status), ("$reason", v.Reason), ("$dir", v.Direction), ("$w", v.Width), ("$h", v.Height), ("$same", v.SameAs));
        }
        foreach (var video in set.Videos.Compositions)
        {
            var id = CatalogSet.VideoAsset(video.Id);
            var worst = new[] { Statuses.Failed, Statuses.Missing, Statuses.Outdated }.FirstOrDefault(s => video.Outputs.Values.Any(v => v.Status == s)) ?? Statuses.Valid;
            var doc = JsonSerializer.SerializeToNode(video, VideoRegistry.Json)!.AsObject();
            doc.Remove("outputs");
            Exec(c, "INSERT INTO assets VALUES ($id, 'video', $key, $title, $status, $doc)", ("$id", id), ("$key", video.Id), ("$title", video.Title),
                ("$status", flagged.Contains(id) ? "needs-regeneration" : worst), ("$doc", doc.ToJsonString()));
            foreach (var (language, o) in video.Outputs)
                Exec(c, "INSERT INTO asset_variants VALUES ($a, $v, $file, $sha, $bytes, $fp, $gen, $commit, $status, $reason, NULL, NULL, NULL, NULL, $location)",
                    ("$a", id), ("$v", language), ("$file", o.File), ("$sha", o.Sha256), ("$bytes", o.Bytes), ("$fp", o.Fingerprint), ("$gen", o.Rendered),
                    ("$commit", o.Commit), ("$status", o.Status), ("$reason", o.Reason), ("$location", o.Location));
        }
        foreach (var t in set.Tutorials)
        {
            var id = CatalogSet.TutorialAsset(t.Id);
            Exec(c, "INSERT INTO assets VALUES ($id, 'tutorial', $key, $title, $status, $doc)", ("$id", id), ("$key", t.Id), ("$title", t.Title),
                ("$status", flagged.Contains(id) ? "needs-regeneration" : t.Status), ("$doc", CatalogText.Line(t)));
        }
        foreach (var l in set.AllLinks())
            Exec(c, "INSERT INTO asset_features VALUES ($a, $f, $r, $o, $rule)", ("$a", l.Asset), ("$f", l.Feature), ("$r", l.Relation), ("$o", l.Origin), ("$rule", l.Rule));
        foreach (var f in set.Flags)
            Exec(c, "INSERT INTO asset_flags VALUES ($a, $f, $chain, $at, $commit)", ("$a", f.Asset), ("$f", f.Feature), ("$chain", f.Chain), ("$at", f.RaisedAt), ("$commit", f.RaisedCommit));
        transaction.Commit();
    }

    private static List<T> Query<T>(SqliteConnection c, string sql, Func<SqliteDataReader, T> map)
    {
        using var command = c.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var list = new List<T>();
        while (reader.Read()) list.Add(map(reader));
        return list;
    }

    private static string? S(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    public static CatalogSet Export(SqliteConnection c)
    {
        Dictionary<string, List<string>> Child(string table, string column)
        {
            var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var (feature, value) in Query(c, $"SELECT feature_id, {column} FROM {table} ORDER BY feature_id, ordinal", r => (r.GetString(0), r.GetString(1))))
            {
                if (!map.TryGetValue(feature, out var list)) map[feature] = list = [];
                list.Add(value);
            }
            return map;
        }
        var sources = Child("feature_sources", "path");
        var resx = Child("feature_resx", "key");
        var settings = Child("feature_settings", "key");
        var api = Child("feature_api", "endpoint");
        var cli = Child("feature_cli", "command");
        var related = Child("feature_related", "related_id");
        var set = new CatalogSet
        {
            Features = Query(c, "SELECT id, parent, kind, title, route, description, permission, tutorial_notes, extra FROM features ORDER BY id", r => new Feature
            {
                Id = r.GetString(0), Parent = S(r, 1), Kind = r.GetString(2), Title = r.GetString(3), Route = S(r, 4), Description = S(r, 5),
                Permission = S(r, 6), TutorialNotes = S(r, 7), Extra = S(r, 8) is { } e ? JsonNode.Parse(e)!.AsObject() : [],
                Sources = sources.GetValueOrDefault(r.GetString(0)) ?? [], Resx = resx.GetValueOrDefault(r.GetString(0)) ?? [],
                Settings = settings.GetValueOrDefault(r.GetString(0)) ?? [], Api = api.GetValueOrDefault(r.GetString(0)) ?? [],
                Cli = cli.GetValueOrDefault(r.GetString(0)) ?? [], Related = related.GetValueOrDefault(r.GetString(0)) ?? [],
            }),
            Tutorials = Query(c, "SELECT doc FROM assets WHERE type = 'tutorial' ORDER BY id", r => CatalogText.ToTutorial(JsonNode.Parse(r.GetString(0))!.AsObject())),
            Links = Query(c, "SELECT asset_id, feature_id, relation, origin, rule FROM asset_features af WHERE NOT EXISTS (SELECT 1 FROM assets a WHERE a.id = af.asset_id AND a.type = 'tutorial') ORDER BY asset_id, feature_id, relation",
                r => new AssetFeature(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), S(r, 4))),
            States = Query(c, "SELECT feature_id, fingerprint, status, reason, checked_commit FROM feature_state ORDER BY feature_id",
                r => new FeatureState(r.GetString(0), r.GetString(1), r.GetString(2), S(r, 3), S(r, 4))),
            Flags = Query(c, "SELECT asset_id, feature_id, chain, raised_at, raised_commit FROM asset_flags ORDER BY asset_id, feature_id",
                r => new AssetFlag(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), S(r, 4))),
        };
        long? L(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt64(i);
        double? D(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDouble(i);
        var screenshotVariants = Query(c, "SELECT asset_id, variant, file, sha256, bytes, fingerprint, generated, commit_sha, status, reason, direction, width, height, same_as FROM asset_variants v WHERE asset_id LIKE 'screenshot:%' ORDER BY asset_id, variant",
            r => (Asset: r.GetString(0), Key: r.GetString(1), Entry: new VariantEntry
            {
                File = S(r, 2) ?? "", Sha256 = S(r, 3), Bytes = L(r, 4), Fingerprint = S(r, 5), Generated = S(r, 6), Commit = S(r, 7), Status = r.GetString(8),
                Reason = S(r, 9), Direction = S(r, 10) ?? "ltr", Width = D(r, 11), Height = D(r, 12), SameAs = S(r, 13),
            })).ToLookup(v => v.Asset, StringComparer.Ordinal);
        var videoOutputs = Query(c, "SELECT asset_id, variant, file, sha256, bytes, fingerprint, generated, commit_sha, status, reason, location FROM asset_variants WHERE asset_id LIKE 'video:%' ORDER BY asset_id, variant",
            r => (Asset: r.GetString(0), Key: r.GetString(1), Output: new VideoOutput
            {
                File = S(r, 2) ?? "", Sha256 = S(r, 3), Bytes = L(r, 4), Fingerprint = S(r, 5), Rendered = S(r, 6), Commit = S(r, 7), Status = r.GetString(8),
                Reason = S(r, 9), Location = S(r, 10),
            })).ToLookup(v => v.Asset, StringComparer.Ordinal);
        var screenshots = JsonSerializer.Deserialize<ScreenshotRegistry>(Query(c, "SELECT value FROM meta WHERE key = 'screenshots.registry'", r => r.GetString(0)).Single(), ScreenshotRegistry.Json)!;
        screenshots.Shots = Query(c, "SELECT id, doc FROM assets WHERE type = 'screenshot' ORDER BY key", r =>
        {
            var shot = JsonSerializer.Deserialize<ShotEntry>(r.GetString(1), ScreenshotRegistry.Json)!;
            foreach (var v in screenshotVariants[r.GetString(0)]) shot.Variants[v.Key] = v.Entry;
            return shot;
        });
        set.Screenshots = screenshots;
        var videos = JsonSerializer.Deserialize<VideoRegistry>(Query(c, "SELECT value FROM meta WHERE key = 'videos.registry'", r => r.GetString(0)).Single(), VideoRegistry.Json)!;
        var order = Query(c, "SELECT id, doc FROM assets WHERE type = 'video' ORDER BY rowid", r =>
        {
            var video = JsonSerializer.Deserialize<VideoComposition>(r.GetString(1), VideoRegistry.Json)!;
            foreach (var o in videoOutputs[r.GetString(0)]) video.Outputs[o.Key] = o.Output;
            return video;
        });
        videos.Compositions = order;
        set.Videos = videos;
        return set;
    }

    /// <summary>Rows of a read-only SQL query (for agents and scripts: <c>media catalog query "…"</c>).</summary>
    public static (IReadOnlyList<string> Columns, IReadOnlyList<object?[]> Rows) Select(SqliteConnection c, string sql)
    {
        if (!Regex.IsMatch(sql.TrimStart(), @"^(SELECT|WITH|PRAGMA\s+table_info)\b", RegexOptions.IgnoreCase))
            throw new ArgumentException("only SELECT (or WITH … SELECT) queries; the text files are the source, change them with the catalog commands");
        using var command = c.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToList();
        var rows = new List<object?[]>();
        while (reader.Read()) rows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? null : reader.GetValue(i)).ToArray());
        return (columns, rows);
    }
}

/// <summary>Consistency of the catalog: ids, kinds, references, the asset links and flags, and the database round trip.</summary>
public static class CatalogValidator
{
    public static List<Finding> Validate(CatalogSet set, IRepoFiles files, string? committedText = null)
    {
        var findings = new List<Finding>();
        void Error(string m) => findings.Add(new("error", m));
        void Warn(string m) => findings.Add(new("warning", m));
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in set.Features)
        {
            if (!ids.Add(f.Id)) Error($"feature {f.Id}: duplicate id");
            if (!Regex.IsMatch(f.Id, @"^[a-z0-9][a-z0-9-]*(\.[a-z0-9][a-z0-9-]*)*$")) Error($"feature {f.Id}: id is not dotted lower case (page.section.element)");
            if (!Feature.Kinds.Contains(f.Kind)) Error($"feature {f.Id}: kind '{f.Kind}' is not one of {string.Join(", ", Feature.Kinds)}");
            if (string.IsNullOrWhiteSpace(f.Title)) Error($"feature {f.Id}: no title");
        }
        foreach (var f in set.Features)
        {
            if (f.Parent is { } p && !ids.Contains(p)) Error($"feature {f.Id}: unknown parent {p}");
            foreach (var r in f.Related.Where(r => !ids.Contains(r))) Error($"feature {f.Id}: unknown related feature {r}");
            foreach (var s in f.Sources.Where(s => !files.Exists(s) && files.List(s.EndsWith('/') ? s : s + "/").Count == 0)) Warn($"feature {f.Id}: source {s} does not exist");
        }
        // A parent chain must end (no cycles).
        var byId = set.Features.GroupBy(f => f.Id).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var f in set.Features)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var x = f; x?.Parent is { } p; x = byId.GetValueOrDefault(p))
                if (!seen.Add(p)) { Error($"feature {f.Id}: its parents form a cycle"); break; }
        }
        var assets = set.Assets().Select(a => a.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var l in set.AllLinks())
        {
            if (!assets.Contains(l.Asset)) Error($"link {l.Asset} -> {l.Feature}: unknown asset");
            if (!ids.Contains(l.Feature)) Error($"link {l.Asset} -> {l.Feature}: unknown feature");
            if (l.Relation is not ("shows" or "explains" or "mentions")) Error($"link {l.Asset} -> {l.Feature}: unknown relation {l.Relation}");
        }
        foreach (var t in set.Tutorials)
            if (t.Composition is { } c && set.Videos.Find(c) is null) Error($"tutorial {t.Id}: unknown video composition {c}");
        foreach (var f in set.Flags)
        {
            if (!assets.Contains(f.Asset)) Error($"flag {f.Asset}: unknown asset");
            if (!ids.Contains(f.Feature)) Error($"flag {f.Asset}: unknown feature {f.Feature}");
        }
        foreach (var s in set.States.Where(s => !ids.Contains(s.Feature))) Error($"feature state of unknown feature {s.Feature}");

        // The database holds exactly the text: build, export, compare.
        using (var connection = CatalogStore.Open(null))
        {
            try { CatalogStore.Build(connection, set); }
            catch (SqliteException ex)
            {
                Error("the catalog cannot be loaded into the database: " + ex.Message);
                return findings;
            }
            var exported = CatalogStore.Export(connection);
            foreach (var (name, text) in set.Texts())
                if (exported.Texts()[name] != text) Error($"{name}: the database export differs from the text (not lossless)");
            if (exported.Screenshots.ToJson() != set.Screenshots.ToJson()) Error("screenshots.registry.json: the database export differs");
            if (exported.Videos.ToJson() != set.Videos.ToJson()) Error("videos.registry.json: the database export differs");
        }
        if (committedText is not null && committedText != set.Texts()[CatalogSet.FeaturesFile])
            Error($"{CatalogSet.FeaturesFile} is not in canonical form: run catalog export");
        return findings;
    }
}

public sealed record FeatureChange(string Feature, IReadOnlyList<string> Parts, IReadOnlyList<string> Files);

public sealed class CatalogCheckReport
{
    public List<FeatureChange> Changed { get; } = [];
    public List<string> New { get; } = [];
    public List<AssetFlag> Raised { get; } = [];
    public int Unchanged { get; set; }
}

/// <summary>
/// Change propagation over the catalog: every feature's fingerprint covers its source files, the values of its UI strings in every
/// language and the lines that define or read its settings. A feature whose fingerprint changed is <c>changed</c>; the change reaches the
/// features it is shown in (its parents up to the page) and the features related to it (in either direction); every asset that shows or
/// explains one of them gets a persistent flag with the reason chain, kept until the asset is regenerated and confirmed.
/// </summary>
public static class CatalogPropagation
{
    /// <summary><c>sources.strings.settings.definition</c>: the last part is the feature's own entry (its lists), so a corrected entry is
    /// recorded again instead of being reported as a change of the product.</summary>
    public static string Fingerprint(Feature f, IRepoFiles files, ResxIndex resx, IReadOnlyList<string> languages, SettingsIndex settings) =>
        string.Join('.', SourcesHash(f, files), Hashing.Combine(languages.Select(l => KeyValuePair.Create(l, resx.HashOf(l, f.Resx)))),
            Hashing.Combine(f.Settings.Select(s => KeyValuePair.Create(s, settings.HashOf(s)))),
            Hashing.Short(string.Join('\u0001', f.Sources) + '\u0002' + string.Join('\u0001', f.Resx) + '\u0002' + string.Join('\u0001', f.Settings)));

    private static string SourcesHash(Feature f, IRepoFiles files) =>
        Hashing.Combine(f.Sources.SelectMany(s => files.Exists(s) ? [s] : files.List(s.EndsWith('/') ? s : s + "/").DefaultIfEmpty(s))
            .Distinct().Select(p => KeyValuePair.Create(p, files.ReadBytes(p) is { } b ? Hashing.Sha256(IRepoFiles.Decode(b)) : "missing")));

    public static CatalogCheckReport Check(CatalogSet set, IRepoFiles files, ResxIndex resx, IReadOnlyList<string> languages, SettingsIndex settings, string? commit, DateTime now)
    {
        var report = new CatalogCheckReport();
        var states = set.States.ToDictionary(s => s.Feature, StringComparer.Ordinal);
        var newStates = new List<FeatureState>();
        foreach (var f in set.Features.OrderBy(f => f.Id, StringComparer.Ordinal))
        {
            var fp = Fingerprint(f, files, resx, languages, settings);
            if (!states.TryGetValue(f.Id, out var old))
            {
                report.New.Add(f.Id);
                newStates.Add(new FeatureState(f.Id, fp, "new", "first check", commit));
                continue;
            }
            var a = old.Fingerprint.Split('.');
            var b = fp.Split('.');
            if (a.Length != 4 || a[3] != b[3])
            {
                // The entry itself changed (other sources, keys or settings): a new baseline, not a change of the product.
                report.New.Add(f.Id);
                newStates.Add(new FeatureState(f.Id, fp, "new", "entry changed: fingerprint recorded again", commit));
                continue;
            }
            var parts = new List<string>();
            if (a[0] != b[0]) parts.Add("sources");
            if (a[1] != b[1]) parts.Add("strings");
            if (a[2] != b[2]) parts.Add("settings");
            if (parts.Count == 0)
            {
                report.Unchanged++;
                // "changed" stays while an asset flag that this change raised is open (not yet regenerated and confirmed).
                var open = old.Status == "changed" && set.Flags.Any(x => x.Chain.StartsWith(f.Id + " changed", StringComparison.Ordinal));
                newStates.Add(old with { Status = open ? "changed" : "unchanged" });
                continue;
            }
            report.Changed.Add(new FeatureChange(f.Id, parts, parts.Contains("sources") ? f.Sources : []));
            newStates.Add(new FeatureState(f.Id, fp, "changed", "changed: " + string.Join(", ", parts), commit));
        }
        set.States = newStates;

        // Propagation: the changed feature, the features it is shown in (parents), the related ones (both directions).
        var byId = set.Features.ToDictionary(f => f.Id, StringComparer.Ordinal);
        var reverseRelated = set.Features.SelectMany(f => f.Related.Select(r => (r, f.Id))).ToLookup(p => p.r, p => p.Id, StringComparer.Ordinal);
        // A planned tutorial is not made yet: nothing to regenerate.
        var planned = set.Tutorials.Where(t => t.Status == "planned").Select(t => CatalogSet.TutorialAsset(t.Id)).ToHashSet(StringComparer.Ordinal);
        var links = set.AllLinks().Where(l => !planned.Contains(l.Asset)).ToLookup(l => l.Feature, StringComparer.Ordinal);
        var flags = set.Flags.ToDictionary(f => (f.Asset, f.Feature));
        foreach (var change in report.Changed)
        {
            var origin = $"{change.Feature} changed ({string.Join(", ", change.Parts)}{(change.Files.Count > 0 ? ": " + string.Join(", ", change.Files.Take(3)) : "")})";
            var reached = new List<(string Feature, string Chain)> { (change.Feature, origin) };
            var chain = origin;
            for (var p = byId[change.Feature].Parent; p is not null && byId.ContainsKey(p); p = byId[p].Parent)
            {
                chain += $" -> shown in {p}";
                reached.Add((p, chain));
            }
            foreach (var r in byId[change.Feature].Related.Concat(reverseRelated[change.Feature]).Distinct())
                reached.Add((r, origin + $" -> related to {r}"));
            foreach (var (feature, path) in reached)
                foreach (var link in links[feature])
                {
                    var key = (link.Asset, feature);
                    var flag = new AssetFlag(link.Asset, feature, path + $" -> {(link.Relation == "shows" ? "shown" : link.Relation == "explains" ? "explained" : "mentioned")} by {link.Asset}", now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), commit);
                    if (flags.ContainsKey(key)) continue; // already raised: kept until confirmed
                    flags[key] = flag;
                    report.Raised.Add(flag);
                }
        }
        set.Flags = flags.Values.ToList();
        return report;
    }

    /// <summary>Clears the flags of an asset (all, or those of one feature): it was regenerated and checked.</summary>
    public static int Confirm(CatalogSet set, string asset, string? feature)
    {
        var before = set.Flags.Count;
        set.Flags = set.Flags.Where(f => f.Asset != asset || feature is not null && f.Feature != feature).ToList();
        return before - set.Flags.Count;
    }

    /// <summary>
    /// Automatic links (origin <c>auto</c>, recomputed every time; manual links stay): a screenshot shows the page features of its route and
    /// the features whose sources include its primary components; a video shows the features of the screenshots it uses and of the UI it
    /// records or recreates.
    /// </summary>
    public static void LinkAutomatically(CatalogSet set, Func<string, IReadOnlySet<string>>? shotKeys = null)
    {
        var links = set.Links.Where(l => l.Origin == "manual").ToList();
        static string Path(string? route) => (route ?? "").Split('?', '#')[0].TrimEnd('/') is { Length: > 0 } p ? p : "/";
        var known = links.Select(l => (l.Asset, l.Feature)).ToHashSet();
        foreach (var shot in set.Screenshots.Shots)
        {
            var asset = CatalogSet.ScreenshotAsset(shot.Id);
            var keys = shotKeys?.Invoke(shot.Id);
            var primary = shot.Components.Sources.ToHashSet(StringComparer.Ordinal);
            foreach (var f in set.Features)
            {
                // On the same page only (a feature without a route may be anywhere).
                var samePage = f.Route is null || shot.Route is not null && Path(f.Route) == Path(shot.Route);
                string? rule = null;
                if (shot.UiIds.Contains(f.Id)) rule = "data-ui-id";
                else if (!samePage) continue;
                else if (f.Kind == "page") rule = f.Route is not null ? "route " + Path(f.Route) : null;
                // The picture shows the feature's own strings (and a component of the feature is its subject).
                else if (keys is not null && f.Resx.Count > 0 && f.Resx.FirstOrDefault(keys.Contains) is { } key && f.Sources.Any(primary.Contains)) rule = "string " + key;
                else if (f.Resx.Count == 0 && f.Sources.Where(s => s.EndsWith(".razor", StringComparison.Ordinal)).Any(primary.Contains) && shot.Kind == "detail") rule = "subject component";
                if (rule is not null && known.Add((asset, f.Id))) links.Add(new AssetFeature(asset, f.Id, "shows", "auto", rule));
            }
        }
        foreach (var video in set.Videos.Compositions)
        {
            var asset = CatalogSet.VideoAsset(video.Id);
            var ui = VideoAnalyzer.UiFiles(video).ToHashSet(StringComparer.Ordinal);
            var shots = video.Scenes.SelectMany(s => s.Screenshots.Select(x => CatalogSet.ScreenshotAsset(x.Id))).ToHashSet(StringComparer.Ordinal);
            foreach (var f in set.Features)
            {
                string? rule = null;
                if (links.FirstOrDefault(l => shots.Contains(l.Asset) && l.Feature == f.Id) is { } via) rule = "via " + via.Asset;
                else if (f.Sources.FirstOrDefault(ui.Contains) is { } file) rule = "records or recreates " + file;
                if (rule is not null && known.Add((asset, f.Id))) links.Add(new AssetFeature(asset, f.Id, "shows", "auto", rule));
            }
        }
        set.Links = links;
    }
}

/// <summary>Where settings are defined and read: for <c>ContextIndex:Embeddings:IdleUnloadMinutes</c> every line of the C# and JSON
/// sources under <c>src/</c> that names its last segment (the options property, the configuration key).</summary>
public sealed class SettingsIndex(IRepoFiles files, string prefix = "src/")
{
    private List<(string Path, string[] Lines)>? sources;

    public string HashOf(string key)
    {
        sources ??= files.List(prefix).Where(p => p.EndsWith(".cs", StringComparison.Ordinal) || p.EndsWith(".json", StringComparison.Ordinal))
            .Select(p => (p, (IRepoFiles.Decode(files.ReadBytes(p) ?? [])).Split('\n'))).ToList();
        var token = key.Split(':', '.')[^1];
        if (token.Length < 3) return "short";
        return Hashing.Combine(sources.SelectMany(s => s.Lines.Where(l => l.Contains(token, StringComparison.Ordinal)).Select((l, i) => KeyValuePair.Create($"{s.Path}#{i}", l.Trim()))));
    }
}
