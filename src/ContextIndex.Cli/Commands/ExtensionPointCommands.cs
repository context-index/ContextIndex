// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// The extension points of plugin API 1.3 against a running server: the selections, vector space versions, project
/// compositions, run metrics, acceleration and branding status, savings facts, the signed plugin catalog and a project's feature map
/// (docs/PLUGINS.md). They belong to the running server, whose plugins are loaded.
/// </summary>
public static class ExtensionPointCommands
{
    private const string Base = "api/v1/admin/extension-points";

    public static IEnumerable<CliCommand> All()
    {
        yield return Get("extensions list", "", "The extension points with the contributions of the active plugins, their licences and the selections.",
            "GET /api/v1/admin/extension-points", _ => Base, ["name", "cardinality", "selected", "effective"]);
        yield return Send("extensions select", "<point> <key[,key...]|builtin>", "Select the contributions of an extension point (builtin: the built-in behaviour).",
            "PUT /api/v1/admin/extension-points/{point}/selection", ["extension-point.selection-changed"], c => $"{Base}/{E(c.Argument(0, "point"))}/selection",
            c => new JsonObject
            {
                ["keys"] = Keys(c.Argument(1, "keys")),
                ["projectId"] = c.Value("project"),
            }, [CliOption.Text("project", "id", "Only for this project (project-scoped points: vector-search, search-reranker).")],
            details: "Keys are <plugin id>/<extension id> (contextindex extensions list). Nothing changes until a contribution is selected.");

        // Vector space versions (zero-downtime embedding model switch)
        yield return Get("extensions vector-spaces", "<project>", "The vector space versions of a project, newest first.",
            "GET /api/v1/admin/extension-points/vector-space-builder/projects/{projectId}/versions",
            c => $"{Base}/vector-space-builder/projects/{E(c.Argument(0, "project"))}/versions", ["id", "version", "profileId", "state", "embedded", "total"]);
        yield return Send("extensions vector-space-build", "<project> <profile-id>", "Build a new vector space of the project with another embedding profile (vector-space-builder plugin).",
            "POST /api/v1/admin/extension-points/vector-space-builder/projects/{projectId}/versions", ["vector-space.version-created"],
            c => $"{Base}/vector-space-builder/projects/{E(c.Argument(0, "project"))}/versions", c => new JsonObject { ["profileId"] = c.Argument(1, "profile id") });
        yield return Send("extensions vector-space-cancel", "<version-id>", "Cancel the build of a vector space version.",
            "POST /api/v1/admin/extension-points/vector-space-builder/versions/{versionId}/cancel", ["vector-space.build-cancelled"],
            c => $"{Base}/vector-space-builder/versions/{E(c.Argument(0, "version id"))}/cancel");
        yield return Send("extensions vector-space-activate", "<version-id>", "Make a ready version the project's active vector space (the previous one is kept).",
            "POST /api/v1/admin/extension-points/vector-space-builder/versions/{versionId}/activate", ["vector-space.version-activated"],
            c => $"{Base}/vector-space-builder/versions/{E(c.Argument(0, "version id"))}/activate");
        yield return Send("extensions vector-space-rollback", "<project>", "Return the project to its previous vector space version.",
            "POST /api/v1/admin/extension-points/vector-space-builder/projects/{projectId}/rollback", ["vector-space.rolled-back"],
            c => $"{Base}/vector-space-builder/projects/{E(c.Argument(0, "project"))}/rollback");
        yield return Send("extensions vector-space-remove", "<version-id>", "Remove a retired or failed vector space version.",
            "DELETE /api/v1/admin/extension-points/vector-space-builder/versions/{versionId}", ["vector-space.version-removed"],
            c => $"{Base}/vector-space-builder/versions/{E(c.Argument(0, "version id"))}", confirm: c => $"Remove the vector space version {c.Argument(0, "version id")}?");

        // Project compositions (monorepo partitioning)
        yield return Get("extensions compositions", "", "The project compositions (members searched together under the composition id).",
            "GET /api/v1/admin/extension-points/project-partitioning/compositions", _ => $"{Base}/project-partitioning/compositions", ["id", "name", "members"]);
        yield return Send("extensions composition-set", "<id> <name> <member[,member...]>", "Create or replace a project composition (project-partitioning plugin).",
            "PUT /api/v1/admin/extension-points/project-partitioning/compositions/{id}", ["project-composition.saved"],
            c => $"{Base}/project-partitioning/compositions/{E(c.Argument(0, "id"))}",
            c => new JsonObject { ["name"] = c.Argument(1, "name"), ["members"] = Keys(c.Argument(2, "members")) });
        yield return Send("extensions composition-delete", "<id>", "Delete a project composition (the member projects stay).",
            "DELETE /api/v1/admin/extension-points/project-partitioning/compositions/{id}", ["project-composition.deleted"],
            c => $"{Base}/project-partitioning/compositions/{E(c.Argument(0, "id"))}", confirm: c => $"Delete the composition {c.Argument(0, "id")}?");
        yield return Get("extensions composition-proposal", "<project>", "The partitioning plugin's proposal of partitions for a project (nothing is created).",
            "GET /api/v1/admin/extension-points/project-partitioning/projects/{projectId}/proposal",
            c => $"{Base}/project-partitioning/projects/{E(c.Argument(0, "project"))}/proposal", ["projectId", "name", "folder", "paths"]);

        // Read views
        yield return Get("extensions runs", "", "The metrics of finished indexing runs (stable schema, newest first).",
            "GET /api/v1/admin/extension-points/indexing-analytics/runs",
            c => RemoteApi.Query($"{Base}/indexing-analytics/runs", ("projectId", c.Value("project")), ("since", c.Value("since")), ("limit", c.IntValue("limit"))),
            ["runId", "projectId", "status", "durationMs", "chunksWritten", "chunksEmbedded"],
            [CliOption.Text("project", "id", "Only this project."), CliOption.Text("since", "time", "Only runs finished at or after this time (ISO 8601)."),
             CliOption.Text("limit", "n", "At most n runs (default 100, at most 500).")]);
        yield return Get("extensions acceleration", "", "The GPUs, every selected acceleration pack, what each can use per GPU, the provider chosen per GPU and the installs.",
            "GET /api/v1/admin/extension-points/execution-providers/detection", _ => $"{Base}/execution-providers/detection");
        yield return Send("extensions acceleration-device", "<device-id> <auto|built-in|key#provider>",
            "Choose the execution provider of a GPU: auto, built-in, or one pack's provider (<plugin id>/<extension id>#<provider>).",
            "PUT /api/v1/admin/extension-points/execution-providers/devices", ["execution-provider.device-selection-changed"], _ => $"{Base}/execution-providers/devices",
            c => new JsonObject { ["deviceId"] = c.Argument(0, "device id"), ["selection"] = c.Argument(1, "selection") },
            details: "Device ids and the packs' providers: contextindex extensions acceleration (choices[].deviceId, packs[].key, packs[].providers).");
        yield return Send("extensions acceleration-install", "<key> <component>",
            "Install a component an acceleration pack lists (a vendor runtime download, a Windows ML provider); runs in the background.",
            "POST /api/v1/admin/extension-points/execution-providers/install", ["execution-provider.component-installed", "execution-provider.license-accepted"],
            _ => $"{Base}/execution-providers/install",
            c => new JsonObject { ["key"] = c.Argument(0, "key"), ["component"] = c.Argument(1, "component"), ["acceptLicenses"] = c.Has("accept-licenses") },
            [CliOption.Flag("accept-licenses", "Accept the vendor licences the component lists (required when it lists any; read them first).")],
            details: "Components and their licences: contextindex extensions acceleration (packs[].components). The progress: installs[] of the same command.");
        yield return Get("extensions acceleration-suggestions", "", "The acceleration packs suggested for the GPUs and NPUs of this machine, with your dismissal state.",
            "GET /api/v1/admin/extension-points/execution-providers/pack-suggestions", _ => $"{Base}/execution-providers/pack-suggestions",
            ["key", "deviceName", "packName", "action", "dismissal", "dismissedUntil"],
            details: "A suggestion appears while the pack that serves a GPU or NPU is not installed or not active. The key is what acceleration-suggestion-dismiss takes.");
        yield return Send("extensions acceleration-suggestion-dismiss", "<key>", "Dismiss the suggestion of an acceleration pack for one device: for a week, or for good.",
            "POST /api/v1/admin/extension-points/execution-providers/pack-suggestions/dismiss", ["plugin.acceleration-suggestion-dismissed"],
            _ => $"{Base}/execution-providers/pack-suggestions/dismiss",
            c => new JsonObject { ["key"] = c.Argument(0, "key"), ["forever"] = c.Has("for-good") },
            [CliOption.Flag("for-good", "Don't suggest it again for this device (default: hide it for a week).")],
            details: "Keys: contextindex extensions acceleration-suggestions. Dismissals are your own; acceleration-suggestions-reset brings them back.");
        yield return Send("extensions acceleration-suggestions-reset", "", "Show every dismissed acceleration pack suggestion again.",
            "DELETE /api/v1/admin/extension-points/execution-providers/pack-suggestions/dismissals", ["plugin.acceleration-suggestion-reset"],
            _ => $"{Base}/execution-providers/pack-suggestions/dismissals");
        yield return Get("extensions branding", "", "The branding in use and what the validation dropped.", "GET /api/v1/admin/extension-points/branding",
            _ => $"{Base}/branding");
        yield return Get("extensions savings", "", "The measured savings facts per day, channel and operation.", "GET /api/v1/admin/extension-points/savings/facts",
            c => RemoteApi.Query($"{Base}/savings/facts", ("from", c.Value("from")), ("to", c.Value("to")), ("projectId", c.Value("project")),
                ("perUser", c.Has("per-user") ? true : null)),
            ["day", "channel", "operation", "projectId", "calls", "contextTokens", "naiveTokens"],
            [CliOption.Text("from", "yyyy-MM-dd", "First UTC day (default 30 days ago)."), CliOption.Text("to", "yyyy-MM-dd", "Last UTC day (default today)."),
             CliOption.Text("project", "id", "Only this project."), CliOption.Flag("per-user", "One row per user instead of totals.")]);

        // Plugin catalog
        yield return Get("plugins catalog", "", "The signed plugin catalog: its settings and the last verified entries.", "GET /api/v1/admin/plugins/catalog",
            _ => "api/v1/admin/plugins/catalog");
        yield return Send("plugins catalog-set", "<on|off>", "Switch the signed plugin catalog on (with its https address) or off.", "PUT /api/v1/admin/plugins/catalog",
            ["plugin.catalog.settings-changed"], _ => "api/v1/admin/plugins/catalog",
            c => new JsonObject
            {
                ["enabled"] = c.Argument(0, "on|off") switch
                {
                    "on" => true, "off" => false, var other => throw new CliException($"'{other}': use on or off."),
                },
                ["url"] = c.Value("url"),
            }, [CliOption.Text("url", "https-url", "The address of index.json (required to switch it on).")]);
        yield return Send("plugins catalog-refresh", "", "Fetch the catalog and verify its signature with the trusted publisher keys (nothing is installed).",
            "POST /api/v1/admin/plugins/catalog/refresh", ["plugin.catalog.refreshed"], _ => "api/v1/admin/plugins/catalog/refresh");
        yield return Get("plugins catalog-plugins", "", "The catalog's plugins with their verdict for this computer (compatible or not, and why) and whether each can be installed.",
            "GET /api/v1/admin/plugins/catalog/plugins", _ => "api/v1/admin/plugins/catalog/plugins",
            ["entry.id", "entry.version", "compatibility.code", "platform.compatible", "installable", "installedVersion"],
            details: "Incompatible plugins are listed with compatibility.message (the reason and what to do), never hidden; their install stays blocked.");
        yield return FreeLicenseStatement.Install("plugins catalog-install", "<plugin-id>", "Download a plugin of the verified catalog, check its SHA-256 and install it (approve it afterwards).",
            "POST /api/v1/admin/plugins/catalog/plugins/{pluginId}/install", ["plugin.catalog.installed", "plugin.free-terms.accepted", "plugin.catalog.stale-retry"],
            c => $"api/v1/admin/plugins/catalog/plugins/{E(c.Argument(0, "plugin id"))}/install",
            c => new JsonObject { ["acceptFreeTerms"] = c.Has("accept-free-terms"), ["termsVersion"] = c.Has("accept-free-terms") ? FreeTermsVersion : null },
            [CliOption.Flag("accept-free-terms", "Accept the free-plugin terms: " + FreeTermsText)],
            details: "A free plugin with free-plugin terms is installed only with --accept-free-terms. " + FreeTermsText);

        // Favourites of the plugin store (the caller's own)
        yield return Get("plugins favorites", "", "Your favourite plugins of the plugin store and whether they are synced with the linked ContextIndex Cloud account.",
            "GET /api/v1/admin/plugins/store/favorites", _ => "api/v1/admin/plugins/store/favorites", ["pluginIds", "sync", "syncedAt"]);
        yield return Send("plugins favorite-add", "<plugin-id>", "Mark a plugin of the store as one of your favourites.", "PUT /api/v1/admin/plugins/store/favorites/{pluginId}",
            ["plugin-store.favorite-changed"], c => $"api/v1/admin/plugins/store/favorites/{E(c.Argument(0, "plugin id"))}");
        yield return Send("plugins favorite-remove", "<plugin-id>", "Remove a plugin from your favourites of the store.", "DELETE /api/v1/admin/plugins/store/favorites/{pluginId}",
            ["plugin-store.favorite-changed"], c => $"api/v1/admin/plugins/store/favorites/{E(c.Argument(0, "plugin id"))}");

        // Real compatibility of first-party plugins (released with every ContextIndex version under that same version; they run while the plugin
        // API they need is present, tested or untested with this version; only the signed catalog blocks a version)
        yield return Get("plugins host-version", "", "First-party plugins and this ContextIndex version: tested, untested or not compatible, and the version the store offers.",
            "GET /api/v1/admin/plugins/host-version", _ => "api/v1/admin/plugins/host-version",
            details: "Each plugin shows its state (compatibility.state: tested, untested or incompatible with code and message). Untested plugins keep running; " +
                     "download the offered versions with 'contextindex plugins host-version-update --consent', or confirm that they keep running with " +
                     "'contextindex plugins host-version-acknowledge'.");
        yield return Send("plugins host-version-acknowledge", "", "Acknowledge that installed first-party plugins not tested with this ContextIndex version keep running.",
            "POST /api/v1/admin/plugins/host-version/acknowledge", ["plugin.compatibility.untested-acknowledged"], _ => "api/v1/admin/plugins/host-version/acknowledge",
            c =>
            {
                var body = new JsonObject();
                if (c.Values("plugin").SelectMany(v => v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToList() is { Count: > 0 } ids)
                    body["pluginIds"] = new JsonArray(ids.Select(i => (JsonNode?)JsonValue.Create(i)).ToArray());
                return body;
            },
            [CliOption.Text("plugin", "id", "Only this plugin (repeatable; default: every untested plugin not acknowledged yet).", repeatable: true)],
            details: "The notice stops asking until ContextIndex or the plugin version changes; the update stays offered.");
        yield return FreeLicenseStatement.Install("plugins host-version-update", "", "Download the plugin versions released with this ContextIndex from the cloud store and install them (approve them afterwards).",
            "POST /api/v1/admin/plugins/host-version/update", ["plugin.host-version.updated", "cloud.package.installed"], _ => "api/v1/admin/plugins/host-version/update",
            c =>
            {
                if (!c.Has("consent")) throw new CliException("Confirm the downloads from the ContextIndex Cloud with --consent.");
                var body = new JsonObject { ["consent"] = true, ["acceptFreeTerms"] = c.Has("accept-free-terms"), ["termsVersion"] = c.Has("accept-free-terms") ? FreeTermsVersion : null };
                if (c.Values("plugin").SelectMany(v => v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToList() is { Count: > 0 } ids)
                    body["pluginIds"] = new JsonArray(ids.Select(i => (JsonNode?)JsonValue.Create(i)).ToArray());
                return body;
            },
            [CliOption.Flag("consent", "I agree to download the matching plugin packages from the ContextIndex Cloud."),
             CliOption.Text("plugin", "id", "Only this plugin (repeatable; default: every plugin not tested with this version that the store offers).", repeatable: true),
             CliOption.Flag("accept-free-terms", "Accept the free-plugin terms: " + FreeTermsText)],
            columns: ["pluginId", "fromVersion", "toVersion", "outcome", "message"],
            details: "The packages are checked against the signed cloud catalog of this version and installed like uploads; the running versions stay active until you approve the new ones.");


        // Feature map of a project (its readers)
        yield return Get("projects features", "<project>", "The feature map of a project from the feature-map plugin.", "GET /api/v1/projects/{projectId}/features",
            c => $"api/v1/projects/{E(c.Argument(0, "project"))}/features");
        yield return Get("projects feature-search", "<project> <query>", "Search the features of a project (feature-map plugin).",
            "GET /api/v1/projects/{projectId}/features/search",
            c => RemoteApi.Query($"api/v1/projects/{E(c.Argument(0, "project"))}/features/search", ("q", c.Argument(1, "query")), ("limit", c.IntValue("limit"))),
            ["featureId", "title", "score"], [CliOption.Text("limit", "n", "At most n hits (default 20).")]);
    }

    /// <summary>The free-plugin terms (the server's FreePluginTerms; the CLI sends the version it showed).</summary>
    internal const string FreeTermsVersion = "2026-12-03";
    internal const string FreeTermsText = "This plugin is free. It needs a free licence for this computer, which ContextIndex requests and renews automatically while you use the plugin.";

    private static JsonArray Keys(string text) =>
        text == "builtin" ? [] : new JsonArray(text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(k => (JsonNode)k).ToArray());
}
