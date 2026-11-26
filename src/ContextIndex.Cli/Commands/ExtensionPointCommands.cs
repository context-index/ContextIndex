using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// The extension points of plugin API 1.3 against a running server: the selections, vector space versions, project
/// compositions, run metrics, acceleration and branding status, savings facts, the signed plugin catalog and a project's feature map
/// (docs/PREMIUM-EXTENSION-POINTS.md). They belong to the running server, whose plugins are loaded.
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
            }, [CliOption.Text("project", "id", "Only for this project (project-scoped points: vector-search).")],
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
        yield return Get("extensions acceleration", "", "The GPUs and what the selected execution provider pack can use on them.",
            "GET /api/v1/admin/extension-points/execution-providers/detection", _ => $"{Base}/execution-providers/detection");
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

        // Feature map of a project (its readers)
        yield return Get("projects features", "<project>", "The feature map of a project from the feature-map plugin.", "GET /api/v1/projects/{projectId}/features",
            c => $"api/v1/projects/{E(c.Argument(0, "project"))}/features");
        yield return Get("projects feature-search", "<project> <query>", "Search the features of a project (feature-map plugin).",
            "GET /api/v1/projects/{projectId}/features/search",
            c => RemoteApi.Query($"api/v1/projects/{E(c.Argument(0, "project"))}/features/search", ("q", c.Argument(1, "query")), ("limit", c.IntValue("limit"))),
            ["featureId", "title", "score"], [CliOption.Text("limit", "n", "At most n hits (default 20).")]);
    }

    private static JsonArray Keys(string text) =>
        text == "builtin" ? [] : new JsonArray(text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(k => (JsonNode)k).ToArray());
}
