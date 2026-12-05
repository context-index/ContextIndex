// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Text.RegularExpressions;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ContextIndex.Showcase.Docs;

// Deployment modes, users and access, single sign-on, security and audit, diagnostics, monitoring settings, notifications, database,
// database connections (docs-site/docs/administration/*).
//
// State seeded through the real services (no invented records):
// - users with role-like names (one disabled), project grants for users, a role and an identity-provider group;
// - real sign-ins and failed sign-ins through the sign-in form endpoint (the audit log records them);
// - e-mail notifications through smtp.example.org, which does not resolve: every e-mail delivery and the test e-mail fail at once
//   with a DNS error, nothing is sent. "Administrative change" is also delivered by e-mail (a realistic administrator choice),
//   "Sign-in lockout" is mandatory;
// - two system webhooks: one enabled for critical events that do not occur during the run (never called), one disabled;
// - with --postgres-admin: the PostgreSQL connection of Database connections, with two temporary roles (prefix docsc_) that
//   CleanupAdministrationAsync drops again. Without it the page shows its empty form.
//
// The Diagnostics page shows Environment.MachineName, which the generator refuses: AdminHideMachineNameAsync replaces that one value
// with the configured instance name before the capture.
public sealed partial class DocsPartC
{
    /// <summary>Password of the seeded accounts and roles (a throw-away data directory on a loopback port).</summary>
    private const string AdminSeedPassword = "Docs-Example-Password-7";

    private const string AdminProvisioningRoleShown = "docsc_provisioner";
    private const string AdminRuntimeRoleShown = "docsc_runtime";

    // The roles on the server carry the run's suffix (generators running at the same time in other work folders use the same server);
    // the pages show them without it (ShownPaths.ShowAs).
    private string AdminProvisioningRole => $"{AdminProvisioningRoleShown}_{ShownPaths.RunSuffix(options.WorkDirectory)}";
    private string AdminRuntimeRole => $"{AdminRuntimeRoleShown}_{ShownPaths.RunSuffix(options.WorkDirectory)}";
    private const string AdminRoleMarker = "Temporary role of the ContextIndex documentation screenshots (tools/showcase, part C); safe to drop.";

    private bool adminPostgresConnector;

    private async Task SeedAdministrationAsync()
    {
        log("  administration: users, grants, sign-ins, notification channels, webhooks, database connection");
        await host.WithScopeAsync(async sp =>
        {
            var users = sp.GetRequiredService<UserService>();
            // The administrator gets an e-mail address, so that e-mail notifications have a recipient.
            await users.UpdateAsync(scope, scope.UserId!, DocsScenario.AdminDisplayName, "admin@example.org", true, Roles.Administrator, CancellationToken.None);

            // Notification channels first: the administrative changes below are then delivered in-app and by e-mail.
            var notifications = sp.GetRequiredService<NotificationAdminService>();
            var settings = (await notifications.GetAsync(scope, CancellationToken.None)).Settings.Clone();
            settings.PublicBaseUrl = "https://contextindex.example.org";
            settings.Email.Enabled = true;
            settings.Email.Host = "smtp.example.org";
            settings.Email.Port = 587;
            settings.Email.Security = SmtpSecurityModes.StartTls;
            settings.Email.UserName = "contextindex";
            settings.Email.FromAddress = "contextindex@example.org";
            settings.Email.FromName = "ContextIndex";
            settings.Types[NotificationEventTypes.AdminChange] = new TypePolicy { Channels = [NotificationChannels.InApp, NotificationChannels.Email] };
            settings.Types[NotificationEventTypes.SignInLockout] = new TypePolicy { Mandatory = true };
            await notifications.SaveAsync(scope, new NotificationSettingsUpdate { Settings = settings, SmtpPassword = "example-smtp-password" }, CancellationToken.None);
            // example.com and example.org resolve to public addresses (saving checks the target); no event of these types occurs.
            await notifications.SaveWebhookAsync(scope, null, new WebhookRequest
            {
                Name = "Operations channel", Url = "https://example.com/workflows/contextindex-alerts", Format = WebhookFormats.Teams,
                EventTypes = [NotificationEventTypes.DatabaseUnreachable, NotificationEventTypes.CrashRecovered, NotificationEventTypes.AiModelOutOfMemory],
                MinSeverity = NotificationSeverities.Critical, Language = "en", Enabled = true,
            }, CancellationToken.None);
            await notifications.SaveWebhookAsync(scope, null, new WebhookRequest
            {
                Name = "Incident tracker", Url = "https://example.org/hooks/contextindex", Format = WebhookFormats.Generic,
                SecretHeaderName = "X-Webhook-Token", SecretHeaderValue = "example-token", SigningKey = "example-signing-key",
                MinSeverity = NotificationSeverities.Warning, Language = "en", Enabled = false,
            }, CancellationToken.None);

            // Accounts with role-like names; one of them disabled.
            var maintainer = await users.CreateAsync(scope, "maintainer", "Maintainer", "maintainer@example.org", AdminSeedPassword, Roles.Maintainer, CancellationToken.None);
            var reader = await users.CreateAsync(scope, "reader", "Reader", "reader@example.org", AdminSeedPassword, Roles.Reader, CancellationToken.None);
            var service = await users.CreateAsync(scope, "ci-service", "CI service account", null, AdminSeedPassword, Roles.Reader, CancellationToken.None);
            var contractor = await users.CreateAsync(scope, "contractor", "External contractor", "contractor@example.org", AdminSeedPassword, Roles.Reader, CancellationToken.None);
            await users.UpdateAsync(scope, contractor.Id, contractor.DisplayName, contractor.Email, false, Roles.Reader, CancellationToken.None);

            // Grants on the example projects: users, a role and an identity-provider group.
            await users.GrantAsync(scope, "eshop", PrincipalType.User, maintainer.Id, AccessLevel.Manage, CancellationToken.None);
            await users.GrantAsync(scope, "spring-petclinic", PrincipalType.User, maintainer.Id, AccessLevel.Manage, CancellationToken.None);
            await users.GrantAsync(scope, "*", PrincipalType.User, reader.Id, AccessLevel.Read, CancellationToken.None);
            await users.GrantAsync(scope, "gin", PrincipalType.User, service.Id, AccessLevel.Read, CancellationToken.None);
            await users.GrantAsync(scope, "fastapi", PrincipalType.User, service.Id, AccessLevel.Read, CancellationToken.None);
            await users.GrantAsync(scope, "mudblazor", PrincipalType.Role, Roles.Maintainer, AccessLevel.Read, CancellationToken.None);
            await users.GrantAsync(scope, "openiddict-core", PrincipalType.Group, "platform-team", AccessLevel.Manage, CancellationToken.None);
        });

        // Real sign-ins through the form endpoint (the audit log and "Last sign-in" come from them). Loopback requests in local mode
        // never lock an account, so the failed attempts stay plain failures.
        await AdminSignInOverHttpAsync("reader", "not-the-password");
        await AdminSignInOverHttpAsync("contractor", AdminSeedPassword);
        await AdminSignInOverHttpAsync("reader", AdminSeedPassword);
        await AdminSignInOverHttpAsync("maintainer", AdminSeedPassword);

        await AdminSeedPostgresConnectionAsync();
        // The dispatcher runs every 5 seconds: let the first in-app and e-mail deliveries reach the delivery log.
        await Task.Delay(TimeSpan.FromSeconds(8));
    }

    /// <summary>Posts the sign-in form like a browser (antiforgery token and cookie from the sign-in page).</summary>
    private async Task AdminSignInOverHttpAsync(string userName, string password)
    {
        using var handler = new HttpClientHandler { CookieContainer = new CookieContainer(), AllowAutoRedirect = false };
        using var http = new HttpClient(handler) { BaseAddress = host.BaseUri };
        var form = await http.GetStringAsync("/account/login");
        var token = Regex.Match(form, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        if (token.Length == 0) token = Regex.Match(form, "value=\"([^\"]+)\"[^>]*name=\"__RequestVerificationToken\"").Groups[1].Value;
        using var response = await http.PostAsync("/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["userName"] = userName, ["password"] = password, ["returnUrl"] = "/", ["__RequestVerificationToken"] = token,
        }));
        log($"    sign-in {userName}: HTTP {(int)response.StatusCode} -> {response.Headers.Location}");
    }

    private async Task AdminSeedPostgresConnectionAsync()
    {
        if (options.PostgresAdmin is null)
        {
            log("    no --postgres-admin: Database connections shows its empty form");
            return;
        }
        var admin = AdminPostgresConnection();
        await AdminDropTemporaryRolesAsync(admin);
        await AdminExecuteAsync(admin, $"""
            CREATE ROLE {AdminProvisioningRole} LOGIN CREATEDB NOSUPERUSER PASSWORD '{AdminSeedPassword}';
            CREATE ROLE {AdminRuntimeRole} LOGIN NOCREATEDB NOSUPERUSER PASSWORD '{AdminSeedPassword}';
            COMMENT ON ROLE {AdminProvisioningRole} IS '{AdminRoleMarker}';
            COMMENT ON ROLE {AdminRuntimeRole} IS '{AdminRoleMarker}';
            """);
        log($"    PostgreSQL {admin.Host}:{admin.Port}: temporary roles {AdminProvisioningRole} and {AdminRuntimeRole} created");
        shots.Paths.ShowAs(AdminProvisioningRole, AdminProvisioningRoleShown);
        shots.Paths.ShowAs(AdminRuntimeRole, AdminRuntimeRoleShown);
        await host.WithScopeAsync(async sp =>
        {
            var connectors = sp.GetRequiredService<DatabaseConnectorService>();
            await connectors.CreateAsync(scope, ConnectorTypes.PostgreSql, new DatabaseConnectorRequest
            {
                Name = "PostgreSQL", Host = admin.Host, Port = admin.Port, Username = AdminProvisioningRole, Password = AdminSeedPassword,
                RuntimeUsername = AdminRuntimeRole, RuntimePassword = AdminSeedPassword, SslMode = ConnectorSslModes.Prefer,
                CertificateValidation = ConnectorCertificateValidation.None, ConnectTimeoutSeconds = 15, MaintenanceDatabase = "postgres",
            }, CancellationToken.None);
        });
        adminPostgresConnector = true;
    }

    /// <summary>Drops the temporary PostgreSQL roles of the Database connections screenshots (also after a failed run; never throws).</summary>
    public async Task CleanupAdministrationAsync()
    {
        if (options.PostgresAdmin is null) return;
        try
        {
            await AdminDropTemporaryRolesAsync(AdminPostgresConnection());
            log("    PostgreSQL: temporary roles dropped");
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        {
            log($"    PostgreSQL: the temporary roles could not be dropped: {ex.Message}");
        }
    }

    private NpgsqlConnectionStringBuilder AdminPostgresConnection() =>
        new(options.PostgresAdmin!) { Database = "postgres", Pooling = false };

    /// <summary>Drops the roles of an earlier run; refuses to touch a role of the same name that this tool did not create.</summary>
    private async Task AdminDropTemporaryRolesAsync(NpgsqlConnectionStringBuilder admin)
    {
        await using (var connection = new NpgsqlConnection(admin.ConnectionString))
        {
            await connection.OpenAsync();
            foreach (var role in new[] { AdminProvisioningRole, AdminRuntimeRole })
            {
                await using var command = new NpgsqlCommand("SELECT shobj_description(oid, 'pg_authid') FROM pg_roles WHERE rolname = @role", connection);
                command.Parameters.AddWithValue("role", role);
                var result = await command.ExecuteScalarAsync();
                if (result is not null && (result as string) != AdminRoleMarker)
                    throw new InvalidOperationException($"The role {role} exists on the server and was not created by this tool; nothing was changed.");
            }
        }
        await AdminExecuteAsync(admin, $"""
            SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE usename IN ('{AdminProvisioningRole}', '{AdminRuntimeRole}');
            DROP ROLE IF EXISTS {AdminProvisioningRole};
            DROP ROLE IF EXISTS {AdminRuntimeRole};
            """);
    }

    private static async Task AdminExecuteAsync(NpgsqlConnectionStringBuilder admin, string sql)
    {
        await using var connection = new NpgsqlConnection(admin.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    // ------------------------------------------------------------------ captures (local mode)

    private async Task CaptureAdministrationAsync(IPage page, DocsVariant variant)
    {
        await AdminCaptureUsersAsync(page, variant);
        await AdminCaptureAuditAsync(page, variant);
        await AdminCaptureDiagnosticsAsync(page, variant);
        await AdminCaptureMonitoringSettingsAsync(page, variant);
        await AdminCaptureNotificationsAsync(page, variant);
        await AdminCaptureDatabaseAsync(page, variant);
        await AdminCaptureDatabaseConnectionsAsync(page, variant);
    }

    private async Task AdminCaptureUsersAsync(IPage page, DocsVariant variant)
    {
        const string accounts = ".ci-page > section.ci-section:nth-of-type(1)";
        await GotoAsync(page, "/admin/users");
        await page.Locator("tr", new() { HasText = "contractor" }).First.WaitForAsync();
        await SettleAsync(page);
        await PageAsync(page, variant, "users/page", "/admin/users", new Regions
        {
            { "new-user", ".ci-page-header-actions button" },
            { "accounts", accounts },
            { "permissions", "[data-testid=project-permissions]" },
        });
        await DetailAsync(page, variant, "users/accounts", accounts, new Regions
        {
            { "you", "tbody tr:has(.ci-badge-accent) td:first-child" },
            { "role", "tbody tr:has-text('maintainer@example.org') td:nth-child(3)" },
            { "disabled", "tbody tr:has-text('contractor@example.org') td:nth-child(4)" },
            { "last-sign-in", "tbody tr:has-text('reader@example.org') td:nth-child(6)" },
            { "actions", "tbody tr:has-text('reader@example.org') td.ci-actions" },
        });
        await DetailAsync(page, variant, "users/permissions", "[data-testid=project-permissions]", new Regions
        {
            { "project", ".ci-grant > .ci-field:nth-child(1)" },
            { "type", ".ci-grant > .ci-field:nth-child(2)" },
            { "principal", ".ci-grant > .ci-field:nth-child(3)" },
            { "level", ".ci-grant > .ci-field:has(#grant-level)" },
            { "grant", ".ci-grant > button" },
            { "list", ".ci-table-block" },
        });

        // A new user, filled in and not saved.
        var dialog = page.Locator("[data-testid=user-dialog]");
        await page.Locator(".ci-page-header-actions button").First.ClickAsync();
        await dialog.WaitForAsync();
        await page.Locator("#user-name").FillAsync("analyst");
        await dialog.Locator(".ci-dialog-body > .ci-field:nth-of-type(2) input").FillAsync("Analyst");
        await page.Locator("#user-email").FillAsync("analyst@example.org");
        await page.Locator("#user-password").FillAsync(AdminSeedPassword);
        await page.WaitForTimeoutAsync(400);
        await DetailAsync(page, variant, "users/new-user", "[data-testid=user-dialog]", new Regions
        {
            { "user-name", ".ci-field:has(#user-name)" },
            { "display-name", ".ci-dialog-body > .ci-field:nth-of-type(2)" },
            { "email", ".ci-field:has(#user-email)" },
            { "role", ".ci-field:has(#user-role)" },
            { "password", ".ci-field:has(#user-password)" },
            { "save", ".ci-dialog-foot button:last-child" },
        });
        await dialog.Locator(".ci-dialog-foot button").First.ClickAsync();
        await page.WaitForTimeoutAsync(400);

        // Editing the disabled account.
        await ClickRowActionAsync(page.Locator("tr", new() { HasText = "contractor@example.org" }), 0);
        await dialog.WaitForAsync();
        await page.WaitForTimeoutAsync(400);
        await DetailAsync(page, variant, "users/edit-user", "[data-testid=user-dialog]", new Regions
        {
            { "user-name", ".ci-field:has(#user-name)" },
            { "role", ".ci-field:has(#user-role)" },
            { "enabled", "label.ci-check" },
        });
        await dialog.Locator(".ci-dialog-foot button").First.ClickAsync();
        await page.WaitForTimeoutAsync(300);
    }

    private async Task AdminCaptureAuditAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/audit");
        await page.Locator("[data-testid=audit-table] tbody tr").First.WaitForAsync();
        await SettleAsync(page);
        await PageAsync(page, variant, "audit/page", "/admin/audit", new Regions
        {
            { "refresh", ".ci-page-header-actions button" },
            { "filters", ".ci-page > .ci-card" },
            { "table", "[data-testid=audit-table]" },
        }, until: "[data-testid=audit-table] tbody tr:nth-child(12)", below: 60, fade: true);
        // Failures only: the failed sign-ins.
        // Failures of the sign-ins only (other failures of the run, such as e-mail tests, would change from variant to variant).
        await page.Locator("[data-testid=audit-filters] input[list=audit-actions]").FillAsync("login");
        await page.Locator(".ci-page > .ci-card label.ci-check").ClickAsync();
        await page.Locator(".ci-page > .ci-card button[type=submit]").ClickAsync();
        await page.WaitForTimeoutAsync(900);
        await DetailAsync(page, variant, "audit/failures", ".ci-page", new Regions
        {
            { "action", "[data-testid=audit-filters] > .ci-field:has(input[list=audit-actions])" },
            { "actor", "[data-testid=audit-filters] > div.ci-field:nth-of-type(3)" },
            { "failures", ".ci-card label.ci-check" },
            { "apply", ".ci-card button[type=submit]" },
            { "result", "[data-testid=audit-table] tbody tr:first-child td:nth-child(6)" },
            { "total", ".ci-section-foot" },
        }, pad: PanelPad);
    }

    private async Task AdminCaptureDiagnosticsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/diagnostics");
        await page.Locator("[data-testid=source-policy]").WaitForAsync();
        await SettleAsync(page);
        await AdminHideMachineNameAsync(page);
        await PageAsync(page, variant, "diagnostics/page", "/admin/diagnostics", new Regions
        {
            { "build", "[data-ui-id='admin.diagnostics.build-state']" },
            { "tiles", ".ci-page > .ci-grid" },
            { "system", ".ci-grid-2 > section:nth-child(1)" },
            { "storage", ".ci-grid-2 > section:nth-child(2)" },
            { "policy", "#source-policy" },
            { "errors", ".ci-page > section.ci-section:last-of-type" },
        });
    }

    /// <summary>Replaces the machine name (a fact of the System section of Diagnostics) with the configured instance name.</summary>
    private static Task AdminHideMachineNameAsync(IPage page) => page.EvaluateAsync(
        "([machine, name]) => { for (const dd of document.querySelectorAll('.ci-facts dd')) if (dd.textContent.trim().toLowerCase() === machine.toLowerCase()) dd.textContent = name; }",
        new[] { Environment.MachineName, InstanceName });

    private async Task AdminCaptureMonitoringSettingsAsync(IPage page, DocsVariant variant)
    {
        const string form = "[data-testid=monitoring-settings-form]";
        // The documented default thresholds, not the raised ones of the generator (QuietResourceAlerts), for these captures only.
        await QuietResourceAlerts.ShowDefaultsAsync(host);
        try
        {
            await AdminCaptureMonitoringSettingsPagesAsync(page, variant, form);
        }
        finally
        {
            await QuietResourceAlerts.QuietAgainAsync(host);
        }
    }

    private async Task AdminCaptureMonitoringSettingsPagesAsync(IPage page, DocsVariant variant, string form)
    {
        await GotoAsync(page, "/admin/monitoring");
        await page.Locator("[data-testid=storage-estimate]").WaitForAsync(new() { Timeout = 60_000 });
        await page.Locator("[data-testid=budget-table]").WaitForAsync();
        await SettleAsync(page);
        await PageAsync(page, variant, "monitoring-settings/page", "/admin/monitoring", new Regions
        {
            { "package", ".ci-page-header-actions .ci-split" },
            { "collection", $"{form} > section:nth-of-type(1)" },
            { "retention", $"{form} > section:nth-of-type(2)" },
        }, until: $"{form} [data-testid=retention-resource]", below: 140, fade: true);
        await DetailAsync(page, variant, "monitoring-settings/retention", $"{form} > section:nth-of-type(2)", new Regions
        {
            { "resource", "[data-testid=retention-resource]" },
            { "requests", "[data-testid=retention-requests]" },
            { "records", "h3.ci-subheading:nth-of-type(3) + .ci-form-grid" },
            { "estimate", "[data-testid=storage-estimate]" },
            { "total", "[data-testid=storage-total]" },
        });
        await page.Locator("[data-ui-id='admin.monitoring.collection.enabled']").ClickAsync();
        await DetailAsync(page, variant, "monitoring-settings/save-bar", "[data-ui-id='admin.monitoring.save-bar']");
        await page.Locator("[data-ui-id='admin.monitoring.save-bar.discard']").ClickAsync();
        await page.Locator("[data-ui-id='admin.monitoring.save-bar']").WaitForAsync(new() { State = WaitForSelectorState.Detached });
        await DetailAsync(page, variant, "monitoring-settings/thresholds", $"{form} > section:nth-of-type(3)");
        await DetailAsync(page, variant, "monitoring-settings/maintenance", ".ci-grid-2:has([data-testid=budgets])", new Regions
        {
            { "retention-now", "[data-testid=run-retention]" },
            { "evaluate", "[data-testid=maintenance] .ci-cluster button:nth-child(2)" },
            { "budgets", "[data-testid=budget-table]" },
        });
    }

    private async Task AdminCaptureNotificationsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/notifications?tab=channels");
        await page.Locator("[data-ui-id='admin.notifications.tab.channels'][aria-selected=true]").WaitForAsync();
        await PageAsync(page, variant, "notifications/tab-channels", "/admin/notifications?tab=channels");
        await page.Locator("[data-testid=ntf-email]").WaitForAsync();
        await SettleAsync(page);
        await PageAsync(page, variant, "notifications/page", "/admin/notifications", new Regions
        {
            { "my", ".ci-page-header-actions a" },
            { "counts", ".ci-ntf-stats" },
            { "tabs", "[role=tablist]" },
            { "general", "section:has([data-testid=ntf-enabled])" },
            { "email", "[data-testid=ntf-email]" },
        }, until: "[data-testid=ntf-email]", below: 40, fade: true);

        if (shots.Wanted("notifications/rules-save-bar") || shots.Wanted("notifications/tab-types"))
        {
            await page.Locator("[data-ui-id='admin.notifications.tab.types']").ClickAsync();
            if (shots.Wanted("notifications/rules-save-bar"))
            {
                await GuardAsync($"notifications/rules-save-bar [{variant}]", async () =>
                {
                    await page.Locator("label:has([data-testid=ntf-mandatory]:enabled)").First.ClickAsync();
                    await page.Locator("[data-ui-id='admin.notifications.event-types.save-bar']").WaitForAsync();
                    await DetailAsync(page, variant, "notifications/rules-save-bar", "[data-ui-id='admin.notifications.event-types.save-bar']");
                    await page.Locator("[data-ui-id='admin.notifications.event-types.save-bar.discard']").ClickAsync();
                });
                await GotoAsync(page, "/admin/notifications?tab=types");
            }
            await PageAsync(page, variant, "notifications/tab-types", "/admin/notifications?tab=types");
        }
        if (shots.Wanted("notifications/tab-log"))
        {
            await page.Locator("[data-ui-id='admin.notifications.tab.log']").ClickAsync();
            await page.GetByTestId("ntf-log").WaitForAsync();
            await PageAsync(page, variant, "notifications/tab-log", "/admin/notifications?tab=log");
        }
        if (shots.Wanted("notifications/tab-templates"))
        {
            await page.Locator("[data-ui-id='admin.notifications.tab.templates']").ClickAsync();
            await page.Locator("[data-page-tab=templates]:visible").WaitForAsync();
            await PageAsync(page, variant, "notifications/tab-templates", "/admin/notifications?tab=templates");
        }
        await page.Locator("[data-ui-id='admin.notifications.tab.channels']").ClickAsync();
        await page.Locator("label:has([data-testid=ntf-enabled])").ClickAsync();
        await DetailAsync(page, variant, "notifications/channel-save-bar", "[data-ui-id='admin.notifications.channels.save-bar']");
        await page.Locator("[data-ui-id='admin.notifications.channels.save-bar.discard']").ClickAsync();
        await page.Locator("[data-ui-id='admin.notifications.channels.save-bar']").WaitForAsync(new() { State = WaitForSelectorState.Detached });
        // The test e-mail fails at once: smtp.example.org does not resolve (nothing is sent).
        await page.Locator("[data-testid=ntf-test-email]").ClickAsync();
        await page.Locator("[data-testid=ntf-test-email-result]").WaitForAsync(new() { Timeout = 60_000 });
        // The same result is also shown as a toast at the bottom of the window: not part of the section's picture.
        await AddStyleAsync(page, ".ci-toast-region { display: none !important; }");
        await page.WaitForTimeoutAsync(300);
        await DetailAsync(page, variant, "notifications/email", "[data-testid=ntf-email]", new Regions
        {
            { "enabled", "label.ci-check:has([data-testid=ntf-email-enabled])" },
            { "host", ".ci-field:has(#ntf-smtp-host)" },
            { "port", ".ci-field:has(#ntf-smtp-port)" },
            { "security", ".ci-field:has(#ntf-smtp-security)" },
            { "user", ".ci-field:has(#ntf-smtp-user)" },
            { "password", ".ci-field:has(#ntf-smtp-password)" },
            { "from", ".ci-field:has(#ntf-smtp-from)" },
            { "from-name", ".ci-field:has(#ntf-smtp-from-name)" },
            { "test", ".ci-ntf-test" },
            { "result", "[data-testid=ntf-test-email-result]" },
        });
        await DetailAsync(page, variant, "notifications/telegram", "[data-testid=ntf-telegram]", new Regions
        {
            { "token", ".ci-field:has(#ntf-telegram-token)" },
            { "test", ".ci-ntf-test:has(#ntf-test-chat)" },
            { "chats", "h3.ci-ntf-sub" },
            { "set-chat", ".ci-ntf-test:has(#ntf-telegram-user)" },
        });
        await DetailAsync(page, variant, "notifications/webhooks", "[data-testid=ntf-webhooks]", new Regions
        {
            { "policy", ".ci-form-grid" },
            { "add", "[data-testid=ntf-webhook-add]" },
            { "list", ".ci-table-block" },
        });
        await DetailAsync(page, variant, "notifications/delivery", "section:has(#ntf-dedup)");

        // The editor of the Teams webhook.
        var dialog = page.Locator("[data-testid=ntf-webhook-dialog]");
        await page.Locator("[data-testid=ntf-webhook-row]", new() { HasText = "Operations channel" }).Locator(".ci-actions button:nth-child(2)").ClickAsync();
        await dialog.WaitForAsync();
        await page.WaitForTimeoutAsync(400);
        await DetailAsync(page, variant, "notifications/webhook-editor", "[data-testid=ntf-webhook-dialog]", new Regions
        {
            { "name", ".ci-field:has(#ntf-hook-name)" },
            { "format", ".ci-field:has(#ntf-hook-format)" },
            { "url", ".ci-field:has(#ntf-hook-url)" },
            { "teams", ".ci-callout" },
            { "header", ".ci-field:has(#ntf-hook-header)" },
            { "signing", ".ci-field:has(#ntf-hook-signing)" },
            { "severity", ".ci-field:has(#ntf-hook-severity)" },
            { "language", ".ci-field:has(#ntf-hook-language)" },
            { "types", "fieldset.ci-ntf-types" },
        });
        await dialog.Locator(".ci-dialog-foot button").First.ClickAsync();
        await page.WaitForTimeoutAsync(300);

        // Event types.
        await page.Locator("[data-ui-id='admin.notifications.tab.types']").ClickAsync();
        await page.Locator("[data-testid=ntf-type-matrix]").WaitForAsync();
        await page.WaitForTimeoutAsync(400);
        await DetailAsync(page, variant, "notifications/channel-rules", "section:has([data-testid=ntf-channel-policies])");
        await DetailAsync(page, variant, "notifications/types", "section:has([data-testid=ntf-type-matrix])", new Regions
        {
            { "group", ".ci-ntf-group" },
            { "admin-change", "[data-type='security.admin_change']" },
            { "lockout", "[data-type='security.lockout']" },
        });

        // Delivery log.
        await page.Locator("[data-ui-id='admin.notifications.tab.log']").ClickAsync();
        await page.Locator("[data-testid=ntf-log-row]").First.WaitForAsync(new() { Timeout = 60_000 });
        await page.WaitForTimeoutAsync(400);
        await DetailAsync(page, variant, "notifications/log", "section:has([data-testid=ntf-log])", new Regions
        {
            { "filters", ".ci-ntf-filters" },
            { "counts", ".ci-ntf-counts" },
            { "table", "[data-testid=ntf-log]" },
        }, focus: true);
    }

    private async Task AdminCaptureDatabaseAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/database");
        await page.Locator("[data-testid=change-database]").WaitForAsync();
        await SettleAsync(page);
        await PageAsync(page, variant, "database/page", "/admin/database", new Regions
        {
            { "warning", "[data-testid=management-database-warning]" },
            { "provider", "[data-testid=change-database] fieldset.ci-radio-cards" },
            { "buttons", "[data-testid=change-database] .ci-cluster" },
            { "current", ".ci-page-grid > section:nth-child(2)" },
        });
        // PostgreSQL selected and not saved: the migration placeholder, the CREATEDB hint and the connection source.
        await page.Locator("[data-testid=change-database] fieldset.ci-radio-cards label.ci-radio-card").Nth(1).ClickAsync();
        await page.Locator("[data-testid=migrate-management-data]").WaitForAsync();
        await page.WaitForTimeoutAsync(400);
        await DetailAsync(page, variant, "database/postgres-selected", "[data-testid=change-database]", new Regions
        {
            { "migrate", "[data-testid=migrate-management-data]" },
            { "createdb", "[data-testid=createdb-hint]" },
            { "source", "[data-testid=connection-source], [data-testid=no-saved-connection]" },
            { "connection", ".ci-field:has(input[maxlength='63']), .ci-field:has(input[maxlength='2000'])" },
        }, pad: CardPad);
        await DetailAsync(page, variant, "database/save-bar", "[data-ui-id='admin.database.change-database.save-bar']");
        await page.Locator("[data-ui-id='admin.database.change-database.save-bar.discard']").ClickAsync();
    }

    private async Task AdminCaptureDatabaseConnectionsAsync(IPage page, DocsVariant variant)
    {
        const string connector = "[data-testid=postgres-connector]";
        await GotoAsync(page, "/admin/database-connections");
        await page.Locator("[data-testid=connection-usage] [data-testid=sqlite-connections]").WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page);
        await PageAsync(page, variant, "database-connections/page", "/admin/database-connections", new Regions
        {
            { "connection", connector },
            { "defaults", "[data-testid=storage-defaults]" },
            { "management", "aside section:nth-of-type(2)" },
        }, until: $"{connector} .ci-form-grid", below: 160, fade: true);
        await DetailAsync(page, variant, "database-connections/form", connector, new Regions
        {
            { "host", ".ci-field:has(#pg-host)" },
            { "port", ".ci-field:has(#pg-port)" },
            { "user", ".ci-field:has(#pg-username)" },
            { "password", ".ci-field:has(#pg-password)" },
            { "runtime-user", ".ci-field:has(#pg-runtime-username)" },
            { "tls", ".ci-field:has(#pg-ssl-mode)" },
            { "validation", ".ci-field:has(#pg-certificate-validation)" },
            { "root", ".ci-field:has(#pg-root-certificate-file)" },
            { "timeout", ".ci-field:has(#pg-connect-timeout-seconds)" },
            { "maintenance", ".ci-field:has(#pg-maintenance-database)" },
            { "probe", ".ci-section-body > label.ci-check" },
            { "buttons", ".ci-section-body > .ci-cluster" },
        }, focus: true);
        await page.Locator("#pg-port").FillAsync(await page.Locator("#pg-port").InputValueAsync() == "5433" ? "5432" : "5433");
        await DetailAsync(page, variant, "database-connections/save-bar", "[data-ui-id='admin.database-connections.postgres-connection.save-bar']");
        await page.Locator("[data-ui-id='admin.database-connections.postgres-connection.save-bar.discard']").ClickAsync();
        var otherProvider = page.Locator("[data-ui-id='admin.database-connections.new-project-defaults.default-provider']:enabled:not(:checked)");
        if (await otherProvider.CountAsync() > 0)
        {
            await otherProvider.First.CheckAsync();
            await DetailAsync(page, variant, "database-connections/defaults-save-bar", "[data-ui-id='admin.database-connections.new-project-defaults.save-bar']");
            await page.Locator("[data-ui-id='admin.database-connections.new-project-defaults.save-bar.discard']").ClickAsync();
        }
        if (adminPostgresConnector && await page.Locator("[data-testid=connector-checks]").CountAsync() > 0)
            await DetailAsync(page, variant, "database-connections/checks", "[data-testid=connector-checks]", pad: PanelPad);
        else
            log("    no saved PostgreSQL connection: database-connections/checks is not captured");
        await DetailAsync(page, variant, "database-connections/project-databases", "[data-testid=project-databases]");
        // A leftover file still in use, its deletion pending: the real state (HoldLeftoverDatabaseAsync), only around this capture.
        const string orphanPending = "database-connections/orphan-pending";
        if (shots.Wanted(orphanPending) && variant.Takes(orphanPending))
        {
            var (file, held) = await HoldLeftoverDatabaseAsync();
            try
            {
                await GotoAsync(page, "/admin/database-connections");
                await DetailAsync(page, variant, orphanPending, "[data-testid=storage-cleanup-pending]", pad: PanelPad);
            }
            finally
            {
                await held.DisposeAsync();
                File.Delete(file);
                SqliteDatabaseFiles.DeletePending(file);
                await GotoAsync(page, "/admin/database-connections");
                await page.Locator("[data-testid=connection-usage] [data-testid=sqlite-connections]").WaitForAsync(new() { Timeout = 60_000 });
            }
        }
        await DetailAsync(page, variant, "database-connections/usage", "[data-testid=connection-usage]", new Regions
        {
            { "sqlite", "[data-testid=sqlite-connections] dl" },
            { "journal", "[data-testid=sqlite-journal-mode]" },
            { "no-postgres", "[data-testid=no-postgres]" },
        });
    }

    /// <summary>
    /// A real leftover project database that is still in use, so the storage cleanup lists it with its deletion pending: a SQLite file named as
    /// this installation names a database of a project (a generation no row uses), held open without sharing, then removed with the product's
    /// own scheduled removal, which cannot delete a file in use and marks it for the next start (on Windows; where an open file can be deleted
    /// the removal succeeds, nothing is pending and the capture fails). The caller releases the file and deletes it and its marker.
    /// </summary>
    private Task<(string File, FileStream Held)> HoldLeftoverDatabaseAsync() => host.WithScopeAsync(async sp =>
    {
        var db = sp.GetRequiredService<ContextIndexDbContext>();
        var locator = sp.GetRequiredService<ProjectDatabaseLocator>();
        var installation = await sp.GetRequiredService<ProjectStorageSettings>().GetInstallationIdAsync(CancellationToken.None);
        var project = await db.Projects.AsNoTracking().OrderBy(p => p.Id).Select(p => p.Id).FirstAsync();
        var used = await db.ProjectDatabases.AsNoTracking().Select(d => d.Location).ToListAsync();
        var name = Enumerable.Range(1, 64).Select(g => DatabaseNames.SqliteFile(installation, project, g))
            .First(n => !used.Contains(n) && !File.Exists(Path.Combine(locator.SqliteDirectory, n)));
        var file = Path.Combine(locator.SqliteDirectory, name);
        Directory.CreateDirectory(locator.SqliteDirectory);
        var held = new FileStream(file, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        var outcome = await SqliteDatabaseFiles.RemoveAsync(file, sp.GetRequiredService<KnowledgeStorePool>(), locator, NullLogger.Instance,
            new SqliteDeletionRequest(scope.DisplayName, $"Removed by the storage cleanup ({StorageOrphanKinds.FileWithoutRow})."));
        if (outcome != DatabaseRemovalOutcome.Scheduled)
            log($"    {name}: the removal deleted the leftover although it was held open (this file system allows it); no deletion is pending");
        return (file, held);
    });

    // ------------------------------------------------------------------ captures (central mode with single sign-on)

    /// <summary>
    /// A short-lived second host in Central mode with OpenID Connect configured; the identity provider is never contacted (only the
    /// sign-in page and pages of a local administrator are rendered). Captures the sign-in page with the company sign-in button, the
    /// instance label, and the System facts and the source policy of Diagnostics. Call it after the part's own host has stopped.
    /// </summary>
    public async Task CaptureCentralAsync(IBrowser browser)
    {
        var data = Path.Combine(options.WorkDirectory, "data-admin-central");
        if (Directory.Exists(data)) DemoSeeder.DeleteDirectory(data);
        log("Central mode with single sign-on (fresh data directory data-admin-central)");
        await using var central = await DemoHost.StartAsync(Path.Combine(options.RepositoryRoot, "src", "ContextIndex.Web"), data, DocsResourceProbe.Register, new Dictionary<string, string>
        {
            ["ContextIndex:DeploymentMode"] = "Central",
            ["ContextIndex:AllowInsecureHttp"] = "true",
            ["ContextIndex:Database:Provider"] = "Sqlite",
            ["ContextIndex:PublicBaseUrl"] = "https://contextindex.example.org",
            ["ContextIndex:AllowedSourceRoots:0"] = ShownPaths.SourcesRoot,
            ["ContextIndex:Monitoring:InstanceName"] = InstanceName,
            ["ContextIndex:RateLimiting:AuthPermitLimit"] = "1000",
            ["ContextIndex:Oidc:Enabled"] = "true",
            ["ContextIndex:Oidc:Authority"] = "https://login.example.org/realms/team",
            ["ContextIndex:Oidc:ClientId"] = "contextindex",
            ["ContextIndex:Oidc:AdministratorGroups:0"] = "contextindex-admins",
            ["ContextIndex:Oidc:MaintainerGroups:0"] = "contextindex-maintainers",
        });
        await central.EnsureAdministratorAsync(DocsScenario.AdminUserName, DocsScenario.AdminDisplayName, null);
        var state = await AdminCentralSignInAsync(browser, central);
        foreach (var variant in DocsVariant.All)
        {
            await using (var anonymous = await AdminCentralContextAsync(browser, central, variant, null))
            {
                var login = await anonymous.NewPageAsync();
                await login.GotoAsync("/account/login");
                await login.WaitForLoadStateAsync(LoadState.NetworkIdle);
                await SettleAsync(login);
                await shots.PageAsync(login, variant, "sso/login", "/account/login", new Regions
                {
                    { "local", "form[action='/account/login']" },
                    { "external", "a[href^='/account/external']" },
                });
            }
            await using var context = await AdminCentralContextAsync(browser, central, variant, state);
            var page = await context.NewPageAsync();
            await GotoAsync(page, "/admin/diagnostics");
            await page.Locator("[data-testid=source-policy]").WaitForAsync();
            await SettleAsync(page);
            await AdminHideMachineNameAsync(page);
            await shots.DetailAsync(page, variant, "deployment/central-brand", ".ci-sidenav-brand", pad: PanelPad);
            await shots.DetailAsync(page, variant, "deployment/central-system", ".ci-grid-2 > section:nth-child(1)", new Regions
            {
                { "mode", ".ci-facts > div:nth-child(9)" },
                { "base-url", ".ci-facts > div:nth-child(10)" },
                { "remote-mcp", ".ci-facts > div:nth-child(11)" },
                { "oidc", ".ci-facts > div:nth-child(12)" },
            });
            await shots.DetailAsync(page, variant, "deployment/central-policy", "#source-policy", new Regions
            {
                { "mode", "[data-testid=source-policy-effective] > div:nth-child(1)" },
                { "roots", "[data-testid=source-policy-effective] > div:nth-child(2)" },
                { "denied", "[data-testid=source-policy-effective] > div:nth-child(3)" },
                { "hosts", "[data-testid=source-policy-effective] > div:nth-child(4)" },
            });
        }
    }

    private static async Task<string> AdminCentralSignInAsync(IBrowser browser, DemoHost target)
    {
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = target.BaseUrl, Locale = "en-US" });
        var page = await context.NewPageAsync();
        await page.GotoAsync("/account/login");
        await page.Locator("#userName").FillAsync(DocsScenario.AdminUserName);
        await page.Locator("#password").FillAsync(DemoHost.AdminPassword);
        await page.Locator("form[action='/account/login'] button[type=submit]").ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
        return await context.StorageStateAsync();
    }

    private static async Task<IBrowserContext> AdminCentralContextAsync(IBrowser browser, DemoHost target, DocsVariant variant, string? storageState)
    {
        var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = target.BaseUrl,
            StorageState = storageState,
            Locale = variant.Locale,
            TimezoneId = "Europe/Zurich",
            ColorScheme = variant.Theme == "dark" ? ColorScheme.Dark : ColorScheme.Light,
            ViewportSize = new ViewportSize { Width = DocsShots.ViewportWidth, Height = DocsShots.ViewportHeight },
            DeviceScaleFactor = Capture.Scale,
            ReducedMotion = ReducedMotion.Reduce,
        });
        context.SetDefaultTimeout(30_000);
        await variant.PrepareAsync(context, target.BaseUrl);
        return context;
    }
}
