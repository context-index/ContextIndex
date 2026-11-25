-- The media catalog (tools/media/README.md, "Catalog"): features of the product, the assets that show or explain them (screenshots,
-- videos, tutorials) and the change propagation between them. SQLite is the main data and query store, committed as
-- tools/media/catalog/media-catalog.sqlite (binary). The tool rebuilds it from the committed text files (the lossless merge source)
-- after every write and with `media catalog build` (also after a merge conflict); `media catalog export` writes a database edited by
-- hand back to the text; `media validate` fails when the database, the text and CATALOG.md differ.
--
-- Committed text (canonical form)               Tables
--   tools/media/catalog/features.jsonl          features, feature_sources, feature_resx, feature_settings, feature_api, feature_cli, feature_related
--   tools/media/catalog/tutorials.jsonl         assets (type tutorial), asset_features (relation explains)
--   tools/media/catalog/asset-features.jsonl    asset_features (screenshots and videos; manual and automatic links)
--   tools/media/catalog/feature-state.jsonl     feature_state (fingerprints of the features' sources, strings and settings)
--   tools/media/catalog/asset-flags.jsonl       asset_flags (needs regeneration, with the reason chain; kept until confirmed)
--   tools/media/screenshots/screenshots.registry.json   assets (type screenshot), asset_variants
--   tools/media/videos/videos.registry.json             assets (type video), asset_variants (one per language output)

PRAGMA foreign_keys = ON;

CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);

-- One line of features.jsonl. Fields not listed here are kept in `extra` (JSON) and written back unchanged.
CREATE TABLE features (
    id              TEXT PRIMARY KEY,                -- stable, dotted: admin.ai-models.loaded-card.eject
    parent          TEXT,                            -- the page or section it belongs to (null for a page)
    kind            TEXT NOT NULL CHECK (kind IN ('page', 'section', 'element', 'behavior', 'setting', 'dialog', 'action')),
    title           TEXT NOT NULL,
    route           TEXT,
    description     TEXT,
    permission      TEXT,
    tutorial_notes  TEXT,
    extra           TEXT                             -- JSON object of further fields
);
CREATE TABLE feature_sources  (feature_id TEXT NOT NULL REFERENCES features(id), path     TEXT NOT NULL, ordinal INTEGER NOT NULL, PRIMARY KEY (feature_id, path));
CREATE TABLE feature_resx     (feature_id TEXT NOT NULL REFERENCES features(id), key      TEXT NOT NULL, ordinal INTEGER NOT NULL, PRIMARY KEY (feature_id, key));
CREATE TABLE feature_settings (feature_id TEXT NOT NULL REFERENCES features(id), key      TEXT NOT NULL, ordinal INTEGER NOT NULL, PRIMARY KEY (feature_id, key));
CREATE TABLE feature_api      (feature_id TEXT NOT NULL REFERENCES features(id), endpoint TEXT NOT NULL, ordinal INTEGER NOT NULL, PRIMARY KEY (feature_id, endpoint));
CREATE TABLE feature_cli      (feature_id TEXT NOT NULL REFERENCES features(id), command  TEXT NOT NULL, ordinal INTEGER NOT NULL, PRIMARY KEY (feature_id, command));
CREATE TABLE feature_related  (feature_id TEXT NOT NULL REFERENCES features(id), related_id TEXT NOT NULL REFERENCES features(id), ordinal INTEGER NOT NULL, PRIMARY KEY (feature_id, related_id));
-- ordinal: the position in the feature's list (the export keeps the order).

-- What the sources, strings (all languages) and settings of a feature looked like when it was last checked.
CREATE TABLE feature_state (
    feature_id      TEXT PRIMARY KEY REFERENCES features(id),
    fingerprint     TEXT NOT NULL,                   -- sources.strings.settings (short hashes)
    status          TEXT NOT NULL CHECK (status IN ('unchanged', 'changed', 'new')),
    reason          TEXT,
    checked_commit  TEXT
);

-- Screenshots, videos and tutorials. `doc` is the asset's registry entry (JSON) without its variants or outputs (those are the rows of
-- asset_variants), so the export is lossless and nothing is stored twice.
CREATE TABLE assets (
    id      TEXT PRIMARY KEY,                        -- screenshot:overview/page, video:feature-clip, tutorial:load-chat-model
    type    TEXT NOT NULL CHECK (type IN ('screenshot', 'video', 'tutorial')),
    key     TEXT NOT NULL,                           -- the id inside its registry
    title   TEXT,
    status  TEXT NOT NULL,                           -- screenshots/videos: worst variant status; tutorials: planned|recorded|needs-regeneration|valid
    doc     TEXT NOT NULL
);
CREATE TABLE asset_variants (
    asset_id    TEXT NOT NULL REFERENCES assets(id),
    variant     TEXT NOT NULL,                       -- en.light (screenshot), en (video, tutorial)
    file        TEXT,
    sha256      TEXT,
    bytes       INTEGER,
    fingerprint TEXT,
    generated   TEXT,
    commit_sha  TEXT,
    status      TEXT NOT NULL,
    reason      TEXT,
    direction   TEXT,                                -- screenshots: ltr or rtl
    width       REAL,                                -- screenshots: CSS size of the published image
    height      REAL,
    same_as     TEXT,                                -- screenshots: a byte-identical variant of the same screenshot
    location    TEXT,                                -- videos: where the rendered file is published
    PRIMARY KEY (asset_id, variant)
);
-- Which features an asset shows (a screenshot, a video scene) or explains (a tutorial step).
CREATE TABLE asset_features (
    asset_id    TEXT NOT NULL REFERENCES assets(id),
    feature_id  TEXT NOT NULL REFERENCES features(id),
    relation    TEXT NOT NULL CHECK (relation IN ('shows', 'explains', 'mentions')),
    origin      TEXT NOT NULL CHECK (origin IN ('manual', 'auto')),
    rule        TEXT,                                -- for automatic links: how it was found
    PRIMARY KEY (asset_id, feature_id, relation)
);
-- "Needs regeneration": raised by `media catalog check` when a covered feature (or one it depends on or is shown in) changed; kept
-- until the asset is regenerated and confirmed (`media catalog confirm <asset>`).
CREATE TABLE asset_flags (
    asset_id      TEXT NOT NULL REFERENCES assets(id),
    feature_id    TEXT NOT NULL REFERENCES features(id),
    chain         TEXT NOT NULL,                     -- feature X changed (sources: …) -> shown in Y -> covered by asset
    raised_at     TEXT NOT NULL,
    raised_commit TEXT,
    PRIMARY KEY (asset_id, feature_id)
);

CREATE INDEX features_parent ON features(parent);
CREATE INDEX asset_features_feature ON asset_features(feature_id);
CREATE INDEX feature_related_related ON feature_related(related_id);

-- Coverage: features without a tutorial, without a screenshot.
CREATE VIEW feature_coverage AS
SELECT f.id, f.kind, f.title,
       (SELECT COUNT(*) FROM asset_features af JOIN assets a ON a.id = af.asset_id WHERE af.feature_id = f.id AND a.type = 'screenshot') AS screenshots,
       (SELECT COUNT(*) FROM asset_features af JOIN assets a ON a.id = af.asset_id WHERE af.feature_id = f.id AND a.type = 'video') AS videos,
       (SELECT COUNT(*) FROM asset_features af JOIN assets a ON a.id = af.asset_id WHERE af.feature_id = f.id AND a.type = 'tutorial') AS tutorials
FROM features f;
