// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// Administration: system settings, notifications, updates, usage statistics, plugins, databases and connectors, the source policy and the
/// support links. System settings and the plugin packages work in both modes; the rest belongs to the running server.
/// </summary>
public static class SystemCommands
{
    public static IEnumerable<CliCommand> All()
    {
        yield return new("settings show", "", "The system settings (indexing defaults, file types, limits, retention).", CliModes.Both, [], "GET /api/v1/admin/settings", [],
            SettingsShowAsync);
        yield return new("settings keys", "", "Every system setting as a flat name with its type and current value (the names --set takes).", CliModes.Both, [],
            "GET /api/v1/admin/settings", [], async c =>
            {
                JsonNode current = c.IsRemote
                    ? await c.Remote.GetAsync("api/v1/admin/settings") ?? new JsonObject()
                    : JsonSerializer.SerializeToNode(await c.Services.GetRequiredService<ISettingsStore>().GetAsync(), CliOutput.Web)!;
                c.PrintNode(Keys(current, settingsType: typeof(SystemSettings)), "name", "type", "value");
                return 0;
            },
            Details: "Generated from the settings themselves: a setting added in a new version is listed and settable without a change of the CLI.");
        yield return new("settings set", "", "Change system settings (--set name=value or --file); shortening the audit retention asks once more.", CliModes.Both,
            SetOptions, "PUT /api/v1/admin/settings", ["settings.updated"], SettingsSetAsync,
            Details: "Local mode saves directly; a running server on the same data directory reloads the settings within two seconds (change signal).");

        yield return Api.Get("notifications show", "", "Notification channels (SMTP, Telegram), delivery rules, the event matrix and system webhooks.", "GET /api/v1/admin/notifications",
            _ => "api/v1/admin/notifications");
        yield return new("notifications set", "", "Change channel settings and the event matrix (--set settings... or --file); secrets: --smtp-password, --telegram-token.",
            CliModes.Remote,
            [.. SetOptions, CliOption.Flag("smtp-password", "Store the SMTP password (prompt or CONTEXTINDEX_SECRET)."),
             CliOption.Flag("telegram-token", "Store the Telegram bot token (prompt or CONTEXTINDEX_SECRET)."), CliOption.Flag("remove-smtp-password", "Remove the SMTP password."),
             CliOption.Flag("remove-telegram-token", "Remove the Telegram bot token.")],
            "PUT /api/v1/admin/notifications/settings", ["notifications.settings-updated", "notifications.secret-stored", "notifications.secret-removed"],
            NotificationsSetAsync);
        yield return Api.Send("notifications test-email", "[address]", "Send a test e-mail with the saved SMTP settings.", "POST /api/v1/admin/notifications/test/email",
            ["notifications.email-tested", "notifications.test-sent"], _ => "api/v1/admin/notifications/test/email", c => new JsonObject { ["to"] = c.OptionalArgument(0) });
        yield return Api.Send("notifications test-telegram", "[chat]", "Send a test Telegram message.", "POST /api/v1/admin/notifications/test/telegram",
            ["notifications.test-sent"], _ => "api/v1/admin/notifications/test/telegram", c => new JsonObject { ["to"] = c.OptionalArgument(0) });
        yield return Api.Get("notifications webhooks", "", "System webhooks.", "GET /api/v1/admin/notifications/webhooks", _ => "api/v1/admin/notifications/webhooks",
            ["id", "name", "url", "format", "enabled", "minSeverity"]);
        yield return Api.Send("notifications webhook-add", "", "Add a system webhook (--file webhook.json or options).", "POST /api/v1/admin/notifications/webhooks",
            ["notifications.webhook-created"], _ => "api/v1/admin/notifications/webhooks", AccountCommands.WebhookBody, AccountCommands.WebhookOptions);
        yield return Api.Send("notifications webhook-update", "<id>", "Change a system webhook (--file webhook.json or options).", "PUT /api/v1/admin/notifications/webhooks/{id}",
            ["notifications.webhook-updated"], c => $"api/v1/admin/notifications/webhooks/{E(c.Argument(0, "webhook id"))}", AccountCommands.WebhookBody, AccountCommands.WebhookOptions);
        yield return Api.Send("notifications webhook-delete", "<id>", "Delete a system webhook.", "DELETE /api/v1/admin/notifications/webhooks/{id}", ["notifications.webhook-deleted"],
            c => $"api/v1/admin/notifications/webhooks/{E(c.Argument(0, "webhook id"))}", confirm: c => $"Delete webhook {c.Argument(0, "webhook id")}?");
        yield return Api.Send("notifications webhook-test", "<id>", "Send a test notification to a system webhook.", "POST /api/v1/admin/notifications/webhooks/{id}/test",
            ["notifications.test-sent"], c => $"api/v1/admin/notifications/webhooks/{E(c.Argument(0, "webhook id"))}/test");
        yield return Api.Get("notifications deliveries", "", "The delivery log (status, channel, type, user).", "GET /api/v1/admin/notifications/deliveries",
            c => RemoteApi.Query("api/v1/admin/notifications/deliveries", ("status", c.Value("status")), ("channel", c.Value("channel")), ("type", c.Value("type")),
                ("userId", c.Value("user")), ("limit", c.IntValue("limit")), ("before", c.Value("before"))),
            ["id", "createdAt", "status", "channel", "type", "error"],
            [CliOption.Text("status", "status", "pending, sent or failed."), CliOption.Text("channel", "channel", "email, telegram, webhook, inapp."),
             CliOption.Text("type", "type", "An event type."), CliOption.Text("user", "id", "A user."), CliOption.Text("limit", "n", "At most n."), CliOption.Text("before", "id", "Older than this id.")]);
        yield return Api.Send("notifications retry", "<delivery>", "Retry a failed delivery.", "POST /api/v1/admin/notifications/deliveries/{id}/retry",
            ["notifications.delivery-retried"], c => $"api/v1/admin/notifications/deliveries/{E(c.Argument(0, "delivery id"))}/retry");
        yield return Api.Get("notifications telegram", "", "Users and their Telegram chats.", "GET /api/v1/admin/notifications/telegram", _ => "api/v1/admin/notifications/telegram");
        yield return Api.Send("notifications telegram-set", "<user> [chat]", "Set (or with no chat remove) a user's Telegram chat.", "PUT /api/v1/admin/notifications/users/{userId}/telegram",
            ["notifications.telegram-set", "notifications.telegram-removed"],
            c => $"api/v1/admin/notifications/users/{E(c.Argument(0, "user id"))}/telegram", c => new JsonObject { ["chatId"] = c.OptionalArgument(1) });

        yield return Api.Get("updates status", "", "Installed version, update settings and the last check (no outbound request).", "GET /api/v1/admin/updates", _ => "api/v1/admin/updates");
        yield return Api.Send("updates check", "", "Check for a new release now.", "POST /api/v1/admin/updates/check", ["updates.checked"], _ => "api/v1/admin/updates/check");
        yield return new("updates settings", "", "Change the update check (--set enabled=true, channel=prerelease, ... or --file).", CliModes.Remote, SetOptions,
            "PUT /api/v1/admin/updates/settings", ["updates.settings-changed"],
            c => AccountCommands.SetAsync<Infrastructure.Updates.UpdateSettings>(c, "api/v1/admin/updates", n => n?["settings"], "api/v1/admin/updates/settings"));
        yield return Api.Send("updates download", "<version>", "Download and verify the release archive of this platform (installs nothing).", "POST /api/v1/admin/updates/download",
            ["updates.download-started", "updates.download-verified"], _ => "api/v1/admin/updates/download", c => new JsonObject { ["version"] = c.Argument(0, "version") });
        yield return Api.Get("updates download-status", "", "Progress of the release download.", "GET /api/v1/admin/updates/download", _ => "api/v1/admin/updates/download");
        yield return Api.Send("updates download-cancel", "", "Cancel the release download.", "DELETE /api/v1/admin/updates/download",
            ["updates.download-cancel-requested", "updates.download-cancelled"], _ => "api/v1/admin/updates/download");
        yield return Api.Get("updates install-status", "",
            "Whether this server can install a release itself (or why not, with the remedy), the progress, the last installation and the manual commands.",
            "GET /api/v1/admin/updates/install", _ => "api/v1/admin/updates/install");
        yield return Api.Send("updates install", "<version>",
            "Prepare the installation of a newer release: download, verify, extract next to the installation, test-start. Nothing running changes until install-restart.",
            "POST /api/v1/admin/updates/install", ["updates.install-started", "updates.install-prepared", "updates.install-failed"], _ => "api/v1/admin/updates/install",
            c => new JsonObject { ["version"] = c.Argument(0, "version"), ["confirmBackup"] = c.Has("confirm-backup") },
            [CliOption.Flag("confirm-backup", "PostgreSQL (AutomaticUpgrade=Safe): every PostgreSQL database was backed up with pg_dump; the new version may upgrade them.")]);
        yield return Api.Send("updates install-restart", "",
            "Restart the server into the prepared release (it rolls back to the current version by itself when the new one cannot start).",
            "POST /api/v1/admin/updates/install/restart", ["updates.restart-requested", "updates.installed", "updates.rolled-back"],
            _ => "api/v1/admin/updates/install/restart",
            confirm: _ => "The server stops and restarts into the prepared version; requests fail until it is back. Continue?");
        yield return Api.Send("updates install-cancel", "", "Cancel the preparation, or discard the prepared release before the restart.", "DELETE /api/v1/admin/updates/install",
            ["updates.install-cancelled"], _ => "api/v1/admin/updates/install");

        yield return Api.Get("usage-statistics show", "", "Whether anonymous usage statistics are on, what is counted and when it was sent.", "GET /api/v1/admin/usage-statistics",
            _ => "api/v1/admin/usage-statistics");
        yield return Api.Get("usage-statistics preview", "", "The next report exactly as it would be sent.", "GET /api/v1/admin/usage-statistics/preview",
            _ => "api/v1/admin/usage-statistics/preview");
        yield return Api.Get("usage-statistics sent", "", "The last reports actually sent (at most 10, newest first) and the receiver's answers.",
            "GET /api/v1/admin/usage-statistics/sent", _ => "api/v1/admin/usage-statistics/sent",
            ["id", "sentAt", "outcome", "statusCode", "code", "buckets", "payloadBytes", "channel"]);
        yield return Api.Get("usage-statistics last-sent", "", "The last report actually sent: the exact payload, the time and the receiver's answer.",
            "GET /api/v1/admin/usage-statistics/sent/last", _ => "api/v1/admin/usage-statistics/sent/last");
        yield return Api.Get("usage-statistics sent-report", "<id>", "One of the last sent reports with its exact payload and the receiver's answer.",
            "GET /api/v1/admin/usage-statistics/sent/{id}", c => $"api/v1/admin/usage-statistics/sent/{E(c.Argument(0, "report id"))}");
        yield return Api.Send("usage-statistics enable", "", "Switch anonymous usage statistics on.", "PUT /api/v1/admin/usage-statistics/enabled", ["usage-statistics.enabled"],
            _ => "api/v1/admin/usage-statistics/enabled", _ => new JsonObject { ["enabled"] = true });
        yield return Api.Send("usage-statistics disable", "", "Switch anonymous usage statistics off.", "PUT /api/v1/admin/usage-statistics/enabled", ["usage-statistics.disabled"],
            _ => "api/v1/admin/usage-statistics/enabled", _ => new JsonObject { ["enabled"] = false });
        yield return Api.Send("usage-statistics feature-usage", "<on|off>", "Count which features are used (part of the statistics).", "PUT /api/v1/admin/usage-statistics/feature-usage",
            ["usage-statistics.feature-usage-enabled", "usage-statistics.feature-usage-disabled"], _ => "api/v1/admin/usage-statistics/feature-usage",
            c => new JsonObject { ["enabled"] = c.Argument(0, "on or off") switch { "on" => true, "off" => false, _ => throw new CliException("Give on or off.") } });
        yield return Api.Get("usage-statistics plugins", "", "The switch \"Share this plugin's usage statistics\" of every plugin and whether it is part of the next report.",
            "GET /api/v1/admin/usage-statistics/plugins", _ => "api/v1/admin/usage-statistics/plugins");
        yield return Api.Send("usage-statistics plugin", "<plugin-id> <on|off>",
            "Share this plugin's usage statistics (on follows the global setting) or exclude the plugin from the report (off).",
            "PUT /api/v1/admin/usage-statistics/plugins/{pluginId}", ["usage-statistics.plugin-usage-enabled", "usage-statistics.plugin-usage-disabled"],
            c => $"api/v1/admin/usage-statistics/plugins/{E(c.Argument(0, "plugin id"))}",
            c => new JsonObject { ["enabled"] = c.Argument(1, "on or off") switch { "on" => true, "off" => false, _ => throw new CliException("Give on or off.") } });
        yield return Api.Send("usage-statistics send", "", "Send the report now.", "POST /api/v1/admin/usage-statistics/send", ["usage-statistics.sent"],
            _ => "api/v1/admin/usage-statistics/send");
        yield return Api.Send("usage-statistics delete-data", "", "Delete the local usage statistics data.", "DELETE /api/v1/admin/usage-statistics/data", ["usage-statistics.deleted"],
            _ => "api/v1/admin/usage-statistics/data", confirm: _ => "Delete the local usage statistics data?");

        yield return new("plugins status", "<plugin-id>", "Show the plugin lifecycle, contributions and next action.", CliModes.Remote, [],
            "GET /api/v1/admin/plugins/{pluginId}/lifecycle", [], async c =>
            {
                c.PrintNode(await c.Remote.GetAsync($"api/v1/admin/plugins/{E(c.Argument(0, "plugin id"))}/lifecycle"));
                return 0;
            });
        yield return new("plugins list", "", "List plugin packages with status and publisher verification.", CliModes.Both, [], "GET /api/v1/admin/plugins", [], PluginsListAsync);
        yield return new("plugins install", "<package.cipkg>", "Install or update a plugin package (validated and signature-checked like an upload; it runs only after approval).",
            CliModes.Both, [CliOption.Flag("accept-free-terms", "Accept the free-plugin terms (needed for a free plugin that has them): " + ExtensionPointCommands.FreeTermsText),
                FreeLicenseStatement.Option],
            "POST /api/v1/admin/plugins/packages",
            ["plugin.package.installed", "plugin.package.updated", "plugin.package.unchanged", "plugin.package.rejected", "plugin.free-terms.accepted"], PluginsInstallAsync,
            Details: FreeLicenseStatement.Details);
        yield return new("plugins uninstall", "<plugin-id>", "Revoke, deactivate and remove an installed plugin package. Its data is kept unless --delete-data names it.",
            CliModes.Both,
            [CliOption.Text("delete-data", "kinds", "Also delete this data of the plugin, for good: a comma separated list of data-store, protected-store, credentials, " +
                            "permissions, licence, selections, settings, indexed-documents, or all. Asks you to type the plugin id."),
             CliOption.Flag("dry-run", "Only list the plugin's data by kind with counts; nothing is removed.")],
            "DELETE /api/v1/admin/plugins/packages/{pluginId}", ["plugin.package.uninstalled", "plugin.uninstall.data-deleted"], PluginsUninstallAsync, Confirm: true,
            Details: "Without --delete-data the data is used again after a reinstall. The listing of --dry-run is also GET /api/v1/admin/plugins/packages/{pluginId}/data.");
        yield return new("plugins approve", "<plugin-id>", "Approve an installed plugin.", CliModes.Remote,
            [CliOption.Flag("reviewed", "Confirm review of a package signed by ContextIndex."),
             CliOption.Text("note", "text", "A note recorded with the approval."),
             CliOption.Text("grant", "ids", "Grant these declared permissions with the approval (comma separated, or all; plugin API 1.6)."),
             CliOption.Text("deny", "ids", "Deny these declared permissions (comma separated; a denied required permission keeps the plugin disabled)."),
             PluginPermissionCommands.AddressOption],
            "POST /api/v1/admin/plugins/approvals", ["plugin.approved", "plugin.permission.granted", "plugin.permission.denied"], PluginsApproveAsync,
            Details: "A plugin that declares permissions (contextindex plugins permissions <plugin-id>) needs a decision on every pending one: --grant and --deny, and --address for a network endpoint.");
        yield return new("plugins revoke", "<plugin-id>", "Revoke a plugin's approval (it stops running).", CliModes.Remote, [], "DELETE /api/v1/admin/plugins/approvals/{sha256}",
            ["plugin.revoked"], PluginsRevokeAsync, Confirm: true);
        yield return Api.Send("plugins rescan", "", "Rescan the plugin directory.", "POST /api/v1/admin/plugins/rescan", ["plugin.rescanned"], _ => "api/v1/admin/plugins/rescan");
        yield return Api.Send("plugins reindex", "", "Re-index every project after a plugin change.", "POST /api/v1/admin/plugins/reindex", ["plugin.reindex-requested"],
            _ => "api/v1/admin/plugins/reindex", c => new JsonObject { ["fullRebuild"] = c.Has("full") }, [CliOption.Flag("full", "Full rebuild.")],
            confirm: _ => "Re-index every project?");

        yield return Api.Get("database show", "", "The management database and a pending selection.", "GET /api/v1/admin/database", _ => "api/v1/admin/database");
        yield return Api.Send("database test", "", "Test a management database (SQLite or PostgreSQL).", "POST /api/v1/admin/database/test", ["database.connection-tested"],
            _ => "api/v1/admin/database/test", DatabaseBody, DatabaseOptions);
        yield return Api.Send("database select", "", "Select the management database (takes effect after a restart; the new database starts empty).",
            "PUT /api/v1/admin/database/selection", ["database.selection-saved"], _ => "api/v1/admin/database/selection", DatabaseBody, DatabaseOptions,
            confirm: _ => "Select this management database? It takes effect after a restart and starts empty (nothing is moved).");
        yield return Api.Get("connectors list", "", "Database connectors (PostgreSQL) and their state.", "GET /api/v1/admin/database-connectors", _ => "api/v1/admin/database-connectors");
        yield return Api.Get("connectors show", "<type>", "One connector (postgresql).", "GET /api/v1/admin/database-connectors/{type}",
            c => $"api/v1/admin/database-connectors/{E(c.Argument(0, "type"))}");
        yield return Api.Get("connectors root-certificates", "", "Root certificate files the server can use for TLS.", "GET /api/v1/admin/database-connectors/root-certificates",
            _ => "api/v1/admin/database-connectors/root-certificates");
        yield return new("connectors save", "<type>", "Create or change a connector (--file connector.json; passwords: CONTEXTINDEX_DB_PASSWORD, CONTEXTINDEX_DB_RUNTIME_PASSWORD).",
            CliModes.Remote, [CliOption.Text("file", "connector.json", "The connector (host, port, username, sslMode, ...).")],
            "POST /api/v1/admin/database-connectors/{type}, PUT /api/v1/admin/database-connectors/{type}", ["database-connector.created", "database-connector.updated"],
            ConnectorSaveAsync);
        yield return Api.Send("connectors delete", "<type>", "Remove a connector.", "DELETE /api/v1/admin/database-connectors/{type}", ["database-connector.removed"],
            c => $"api/v1/admin/database-connectors/{E(c.Argument(0, "type"))}", confirm: c => $"Remove the {c.Argument(0, "type")} connector?");
        yield return Api.Send("connectors test", "<type>", "Test the saved connector (--probe also creates and drops a test database).", "POST /api/v1/admin/database-connectors/{type}/test",
            ["database-connector.tested", "database-connector.tested-with-probe"], c => $"api/v1/admin/database-connectors/{E(c.Argument(0, "type"))}/test",
            c => new JsonObject { ["allowProvisioningProbe"] = c.Has("probe") }, [CliOption.Flag("probe", "Also create and drop a test database.")],
            confirm: c => c.Has("probe") ? "Create and drop a test database on the server?" : "Test the connector?");
        yield return Api.Get("storage defaults", "", "The default database of new projects.", "GET /api/v1/admin/storage/defaults", _ => "api/v1/admin/storage/defaults");
        yield return Api.Send("storage set-default", "<provider>", "Set the default database of new projects (sqlite, postgresql or shared).", "PUT /api/v1/admin/storage/defaults",
            ["storage.defaults-updated"], _ => "api/v1/admin/storage/defaults", c => new JsonObject { ["defaultProvider"] = c.Argument(0, "provider") });
        yield return Api.Get("storage databases", "", "Project databases (active, retired, failed).", "GET /api/v1/admin/storage/databases",
            c => RemoteApi.Query("api/v1/admin/storage/databases", ("projectId", c.Value("project"))), null, [CliOption.Text("project", "id", "One project.")]);
        yield return Api.Send("storage database-delete", "<id> <project>", "Delete a retired or failed project database (you type the project id).",
            "DELETE /api/v1/admin/storage/databases/{id}", ["project.storage.database-deleted"],
            c => RemoteApi.Query($"api/v1/admin/storage/databases/{E(c.Argument(0, "database id"))}", ("confirmProjectName", ProjectCommands.TypedConfirmation(c, c.Argument(1, "project id")))));
        yield return new("storage orphans", "", "Leftover project databases (rows without a project, files and PostgreSQL databases without a row) and unfinished deletions.",
            CliModes.Both, [], "GET /api/v1/admin/storage/orphans", [], OrphansAsync,
            Details: "Only names this installation generates are listed (the hash in the name includes the installation id); other files and databases are " +
                     "never listed or touched. Remove them with 'contextindex storage orphans-remove'. Local mode works on the data directory (also while the " +
                     "server runs); remote mode needs ContextIndex:Api:AllowInfrastructureWithApiKeys for the removal.");
        yield return new("storage orphans-remove", "[<key> ...]", "Remove leftover project databases (keys from 'storage orphans', or --all; you type REMOVE).",
            CliModes.Both, [CliOption.Flag("all", "Remove every leftover that is listed.")], "POST /api/v1/admin/storage/orphans/remove",
            ["project.storage.orphan-removed"], OrphansRemoveAsync, Confirm: true,
            Details: "Each removal is audited (project.storage.orphan-removed). Every key is checked again; a name that cannot be proven to be this " +
                     "installation's is refused.");
        yield return Api.Get("storage jobs", "", "Database change jobs.", "GET /api/v1/admin/storage/jobs", _ => "api/v1/admin/storage/jobs");
        yield return Api.Get("storage job", "<id>", "One database change job with its progress.", "GET /api/v1/admin/storage/jobs/{id}", c => $"api/v1/admin/storage/jobs/{E(c.Argument(0, "job id"))}");
        yield return Api.Get("storage connections", "", "Database connection pools and budgets.", "GET /api/v1/admin/storage/connections",
            c => RemoteApi.Query("api/v1/admin/storage/connections", ("processes", c.IntValue("processes"))), null, [CliOption.Text("processes", "n", "Plan for n processes.")]);

        yield return Api.Get("source-policy show", "", "The source-folder policy (allowed roots, remote hosts) and the folders that violate it.", "GET /api/v1/admin/source-policy",
            _ => "api/v1/admin/source-policy");
        yield return Api.Get("source-policy check", "<path>", "Check a folder path (or --remote url) against the source policy without saving.", "GET /api/v1/admin/source-policy/check",
            c => RemoteApi.Query("api/v1/admin/source-policy/check", ("path", c.Argument(0, "path")), ("gitMode", c.Has("remote") ? "RemoteMirror" : null), ("remoteUrl", c.Value("remote"))),
            null, [CliOption.Text("remote", "url", "Check a remote repository URL.")]);
        yield return Api.Get("source-policy folders", "[<path>]", "List the folders you may choose as source folders (no path: the starting folders).", "GET /api/v1/admin/source-policy/folders",
            c => RemoteApi.Query("api/v1/admin/source-policy/folders", ("path", c.OptionalArgument(0))));
        yield return new("support", "", "The support links of this installation (Help & support page).", CliModes.Local, [], null, [], SupportAsync,
            Details: "The links come from the configuration (ContextIndex:Support); there is no setting to change at run time.");
    }

    private static readonly CliOption[] DatabaseOptions =
    [
        CliOption.Text("provider", "provider", "sqlite or postgresql."), CliOption.Flag("use-connector", "PostgreSQL: use the saved connector."),
        CliOption.Text("database", "name", "PostgreSQL: the database name."), CliOption.Flag("connection-string", "Read a connection string from CONTEXTINDEX_DB_CONNECTION_STRING."),
    ];

    private static JsonNode DatabaseBody(CliContext c) => new JsonObject
    {
        ["provider"] = c.Value("provider") ?? throw new CliException("--provider sqlite or postgresql is required."), ["useSavedConnection"] = c.Has("use-connector"),
        ["databaseName"] = c.Value("database"),
        ["connectionString"] = c.Has("connection-string") ? Environment.GetEnvironmentVariable("CONTEXTINDEX_DB_CONNECTION_STRING")
                                                            ?? throw new CliException("Set CONTEXTINDEX_DB_CONNECTION_STRING.") : null,
    };

    private static async Task<int> SettingsShowAsync(CliContext c)
    {
        if (c.IsRemote) { c.PrintNode(await c.Remote.GetAsync("api/v1/admin/settings")); return 0; }
        c.PrintNode(JsonSerializer.SerializeToNode(await c.Services.GetRequiredService<ISettingsStore>().GetAsync(), CliOutput.Web));
        return 0;
    }

    private static async Task<int> SettingsSetAsync(CliContext c)
    {
        JsonNode current = c.IsRemote
            ? await c.Remote.GetAsync("api/v1/admin/settings") ?? new JsonObject()
            : JsonSerializer.SerializeToNode(await c.Services.GetRequiredService<ISettingsStore>().GetAsync(), CliOutput.Web)!;
        var next = Patch<SystemSettings>(c, current);
        var changes = Changes(current, next);
        // The second confirmation of the page: turning on the automatic deletion of audit entries, or shortening it.
        var before = current["auditRetentionDays"]?.GetValue<int>() ?? 0;
        var after = next["auditRetentionDays"]?.GetValue<int>() ?? 0;
        var confirmCleanup = after > 0 && (before == 0 || after < before);
        if (confirmCleanup) c.Confirm($"Audit entries older than {after} days will be deleted automatically. Continue?");
        if (c.IsRemote)
            await c.Remote.PutAsync(RemoteApi.Query("api/v1/admin/settings", ("confirmAuditCleanup", confirmCleanup ? true : null)), next);
        else
        {
            var settings = next.Deserialize<SystemSettings>(CliOutput.Web) ?? throw new CliException("The settings are empty.");
            await c.Services.GetRequiredService<ISettingsStore>().SaveAsync(settings, CliIdentity.ActorName, confirmCleanup, default);
        }
        foreach (var change in changes) c.Line(change);
        c.Line(changes.Count == 0 ? "No changes." : "Saved.");
        // Resource limits above the recommended 80 % (the settings page shows them in red): said once more, also when they did not change.
        if (next.Deserialize<SystemSettings>(CliOutput.Web) is { } saved)
            foreach (var warning in Core.Resources.ResourceLimits.Warnings(saved)) c.Error.WriteLine("warning: " + warning.Message);
        return 0;
    }

    private static async Task<int> NotificationsSetAsync(CliContext c)
    {
        var view = await c.Remote.GetAsync("api/v1/admin/notifications");
        var current = view?["settings"] ?? new JsonObject();
        var next = c.Has("set") || c.Has("file") ? Patch<Modules.Notifications.NotificationSettings>(c, current) : current.DeepClone();
        var body = new JsonObject
        {
            ["settings"] = next,
            ["smtpPassword"] = c.Has("remove-smtp-password") ? "" : c.Has("smtp-password") ? c.ReadSecret("SMTP password: ", "CONTEXTINDEX_SECRET") : null,
            ["telegramBotToken"] = c.Has("remove-telegram-token") ? "" : c.Has("telegram-token") ? c.ReadSecret("Telegram bot token: ", "CONTEXTINDEX_SECRET") : null,
        };
        foreach (var change in Changes(current, next)) if (!c.Json) c.Line(change);
        var saved = await c.Remote.PutAsync("api/v1/admin/notifications/settings", body);
        if (c.Json) c.PrintNode(saved);
        else c.Line("Saved.");
        return 0;
    }

    private static async Task<int> PluginsListAsync(CliContext c)
    {
        if (!c.IsRemote) return await PluginCommands.RunAsync(c.Services, ParsedCommand.From(c, "list"));
        var overview = await c.Remote.GetAsync("api/v1/admin/plugins");
        if (c.Json) { c.PrintNode(overview); return 0; }
        CliOutput.Table(c.Out, overview?["plugins"] as JsonArray ?? [], ["pluginId", "version", "status", "path"]);
        return 0;
    }

    private static async Task<int> PluginsInstallAsync(CliContext c)
    {
        if (!c.IsRemote) return await PluginCommands.RunAsync(c.Services, ParsedCommand.From(c, "install"));
        if (c.Has("use")) await FreeLicenseStatement.EnsureAsync(c);
        var result = await UploadNodeAsync(c, HttpMethod.Post, RemoteApi.Query("api/v1/admin/plugins/packages", ("fileName", Path.GetFileName(c.Argument(0, "package"))),
                ("acceptFreeTerms", c.Has("accept-free-terms") ? ExtensionPointCommands.FreeTermsVersion : null)),
            c.Argument(0, "package"));
        // A free plugin whose free licence the server held back (no free-licence declaration): asked here, or stopped without a terminal.
        await FreeLicenseStatement.AfterInstallAsync(c, result);
        return 0;
    }

    private static async Task<int> PluginsUninstallAsync(CliContext c)
    {
        var id = c.Argument(0, "plugin id");
        var path = $"api/v1/admin/plugins/packages/{E(id)}";
        if (c.Has("dry-run"))
        {
            if (!c.IsRemote) return await PluginCommands.RunAsync(c.Services, ParsedCommand.From(c, "uninstall"));
            c.PrintNode(await c.Remote.GetAsync(path + "/data"));
            return 0;
        }
        var kinds = PluginCommands.UninstallKinds(c.Value("delete-data"));
        string? typed = null;
        if (kinds.Count == 0) c.Confirm($"Revoke, deactivate and remove the plugin '{id}'?");
        else typed = ProjectCommands.TypedConfirmation(c, id);
        if (!c.IsRemote)
        {
            var parsed = ParsedCommand.From(c, "uninstall");
            if (typed is not null) parsed = parsed with { Options = [.. parsed.Options, ("confirm-id", typed)] };
            return await PluginCommands.RunAsync(c.Services, parsed);
        }
        var query = kinds.Select(k => ("delete", (object?)k)).Append(("confirm", typed)).ToArray();
        var result = await c.Remote.DeleteAsync(RemoteApi.Query(path, query));
        c.PrintNode(result);
        return result?["failed"] is JsonArray { Count: > 0 } ? 1 : 0;
    }

    private static async Task<JsonNode> FindPluginAsync(CliContext c, string id)
    {
        var overview = await c.Remote.GetAsync("api/v1/admin/plugins");
        return (overview?["plugins"] as JsonArray ?? []).FirstOrDefault(p => p?["pluginId"]?.GetValue<string>() == id || p?["expectedPluginId"]?.GetValue<string>() == id)
               ?? throw new CliException($"No plugin '{id}' (contextindex plugins list).");
    }

    private static async Task<int> PluginsApproveAsync(CliContext c)
    {
        var id = c.Argument(0, "plugin id");
        var plugin = await FindPluginAsync(c, id);
        var reviewed = c.Has("reviewed");
        var typed = reviewed ? null : ProjectCommands.TypedConfirmation(c, id);
        c.PrintNode(await c.Remote.PostAsync("api/v1/admin/plugins/approvals", new JsonObject
        {
            ["path"] = plugin["path"]?.DeepClone(), ["sha256"] = plugin["sha256"]?.DeepClone(), ["manifestSha256"] = plugin["manifestSha256"]?.DeepClone(),
            ["confirmPluginId"] = typed, ["reviewed"] = reviewed, ["note"] = c.Value("note"), ["permissions"] = PermissionDecisions(c, plugin["permissions"] as JsonArray),
        }));
        return 0;
    }

    /// <summary>The decisions of --grant and --deny (ids separated by commas; --grant all: every declared permission not denied).</summary>
    internal static JsonArray? PermissionDecisions(CliContext c, JsonArray? declared)
    {
        var ids = (declared ?? []).Select(p => p?["id"]?.GetValue<string>()).OfType<string>().ToList();
        static IEnumerable<string> Split(string? value) => (value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var denied = Split(c.Value("deny")).ToHashSet(StringComparer.Ordinal);
        var granted = Split(c.Value("grant")).ToList();
        if (granted.Contains("all")) granted = ids.Where(i => !denied.Contains(i)).ToList();
        if (granted.Count == 0 && denied.Count == 0) return null;
        var addresses = PluginPermissionCommands.Addresses(c, granted);
        var decisions = new JsonArray();
        foreach (var id in granted) decisions.Add(new JsonObject { ["id"] = id, ["granted"] = true, ["address"] = addresses.GetValueOrDefault(id) });
        foreach (var id in denied) decisions.Add(new JsonObject { ["id"] = id, ["granted"] = false });
        return decisions;
    }

    private static async Task<int> PluginsRevokeAsync(CliContext c)
    {
        var id = c.Argument(0, "plugin id");
        var plugin = await FindPluginAsync(c, id);
        c.Confirm($"Revoke the approval of '{id}'? It stops running.");
        await c.Remote.DeleteAsync($"api/v1/admin/plugins/approvals/{E(plugin["sha256"]!.GetValue<string>())}");
        c.Line($"Approval of '{id}' revoked.");
        return 0;
    }

    private static async Task<int> UploadAsync(CliContext c, HttpMethod method, string path, string file)
    {
        await UploadNodeAsync(c, method, path, file);
        return 0;
    }

    /// <summary>Uploads a file, prints the answer and returns it.</summary>
    private static async Task<JsonNode?> UploadNodeAsync(CliContext c, HttpMethod method, string path, string file)
    {
        if (!File.Exists(file)) throw new CliException($"'{file}' does not exist.");
        await using var stream = File.OpenRead(file);
        var content = new StreamContent(stream);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var response = await c.Remote.SendRawAsync(method, path, content);
        var text = await response.Content.ReadAsStringAsync();
        var node = text.Length == 0 ? null : JsonNode.Parse(text);
        c.PrintNode(node);
        return node;
    }

    private static async Task<int> ConnectorSaveAsync(CliContext c)
    {
        var type = c.Argument(0, "type");
        var body = c.Value("file") is { } file ? ReadJson(file) : throw new CliException("--file connector.json is required.");
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_DB_PASSWORD") is { Length: > 0 } password) body["password"] = password;
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_DB_RUNTIME_PASSWORD") is { Length: > 0 } runtime) body["runtimePassword"] = runtime;
        var existing = await c.Remote.GetAsync("api/v1/admin/database-connectors") as JsonArray;
        var exists = existing?.Any(x => string.Equals(x?["type"]?.GetValue<string>(), type, StringComparison.OrdinalIgnoreCase)) == true;
        c.PrintNode(await c.Remote.SendAsync(exists ? HttpMethod.Put : HttpMethod.Post, $"api/v1/admin/database-connectors/{E(type)}", body));
        return 0;
    }

    private static Task<int> SupportAsync(CliContext c)
    {
        var options = c.Services.GetRequiredService<ContextIndexOptions>();
        c.PrintNode(JsonSerializer.SerializeToNode(options.Support, CliOutput.Web));
        return Task.FromResult(0);
    }

    private static async Task<int> OrphansAsync(CliContext c)
    {
        Infrastructure.Storage.StorageCleanupReport report;
        if (c.IsRemote) report = (await c.Remote.GetAsync("api/v1/admin/storage/orphans"))?.Deserialize<Infrastructure.Storage.StorageCleanupReport>(CliOutput.Web)
                                 ?? throw new CliException("The server returned no report.");
        else
        {
            using var scope = c.CreateScope();
            report = await scope.ServiceProvider.GetRequiredService<Infrastructure.Storage.ProjectStorageCleanupService>().ListAsync(CliIdentity.Administrator, default);
        }
        if (c.Json) { c.Print(report); return 0; }
        foreach (var deletion in report.UnfinishedDeletions)
            c.Line($"deletion  {deletion.ProjectId}  {deletion.State}  requested by {deletion.RequestedBy} at {deletion.RequestedAt:u}" + (deletion.Error is { } e ? $"  error: {e}" : ""));
        foreach (var orphan in report.Orphans)
            c.Line($"{orphan.Key}  {orphan.Kind}  project {orphan.ProjectId ?? "-"}" +
                   (orphan.SizeBytes is { } size ? $"  {Core.Storage.ProjectStorageRemoval.FormatSize(size)}" : "") + (orphan.Exists ? "" : "  (already gone)"));
        if (report.UnfinishedDeletions.Count == 0 && report.Orphans.Count == 0) c.Line("Nothing to clean up.");
        if (report.Unrecognized > 0) c.Line($"{report.Unrecognized} file(s) or database(s) look like project databases but are not this installation's; they are left untouched.");
        foreach (var warning in report.Warnings) c.Error.WriteLine("warning: " + warning);
        return 0;
    }

    private static async Task<int> OrphansRemoveAsync(CliContext c)
    {
        var keys = c.Arguments.ToList();
        if (keys.Count == 0 && !c.Has("all")) throw new CliException("Give the keys of the leftovers to remove (see 'contextindex storage orphans') or --all.");
        if (keys.Count > 0 && c.Has("all")) throw new CliException("Give either keys or --all, not both.");
        var request = new Infrastructure.Storage.StorageCleanupRequest(keys, c.Has("all"), ProjectCommands.TypedConfirmation(c, Infrastructure.Storage.ProjectStorageCleanupService.Confirmation));
        Infrastructure.Storage.StorageCleanupResult result;
        if (c.IsRemote)
            result = (await c.Remote.PostAsync("api/v1/admin/storage/orphans/remove", JsonSerializer.SerializeToNode(request, CliOutput.Web)))
                     ?.Deserialize<Infrastructure.Storage.StorageCleanupResult>(CliOutput.Web) ?? new([]);
        else
        {
            using var scope = c.CreateScope();
            result = await scope.ServiceProvider.GetRequiredService<Infrastructure.Storage.ProjectStorageCleanupService>().RemoveAsync(CliIdentity.Administrator, request, default);
        }
        if (c.Json) { c.Print(result); return result.Failed == 0 ? 0 : CliExitCodes.Negative; }
        foreach (var outcome in result.Outcomes) c.Line($"{outcome.Key}: {outcome.Outcome}" + (outcome.Error is { } e ? $" ({e})" : ""));
        c.Line($"Removed {result.Removed}, failed {result.Failed}." +
               (result.Scheduled > 0 ? $" {result.Scheduled} still in use: deleted at the next start of the server." : ""));
        return result.Failed == 0 ? 0 : CliExitCodes.Negative;
    }
}
