// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// <c>--docs-steps troubleshooting</c>: the screenshots of the troubleshooting pages (docs-site/docs/troubleshooting), taken in a host of
/// their own with a fresh SQLite data directory:
/// <list type="bullet">
/// <item>the sign-in page with the lockout message and the company sign-in button (OIDC configured, never contacted);</item>
/// <item>the GPU panel of the Local AI models page with GPU acceleration switched off;</item>
/// <item>with <c>--postgres-admin</c>: the connection checks of Administration → Database connections for a port without a server, a
/// role that does not exist, and a ready server (the superuser of the given connection, with a temporary runtime role).</item>
/// </list>
/// The temporary PostgreSQL role (<see cref="RuntimeRole"/>) is created only for the capture and dropped afterwards; roles of the same
/// name that this tool did not create are never touched.
/// </summary>
public sealed partial class DocsScenario
{
    private const string RuntimeRole = "docsa_runtime";
    private const string MissingRole = "docsa_missing";
    private const string RoleMarker = "Temporary role of the ContextIndex documentation screenshots (tools/showcase); safe to drop.";

    private async Task TroubleshootingAsync(IBrowser browser)
    {
        log("Troubleshooting pages");
        await using var host = await StartAsync("data-troubleshooting", new Dictionary<string, string>
        {
            // The company sign-in button of the sign-in page; the identity provider is never contacted.
            ["ContextIndex:Oidc:Enabled"] = "true",
            ["ContextIndex:Oidc:Authority"] = "https://login.example.org",
            ["ContextIndex:Oidc:ClientId"] = "contextindex",
            ["ContextIndex:Oidc:DisplayName"] = "Company sign-in",
        });
        var user = await host.EnsureAdministratorAsync(AdminUserName, AdminDisplayName, null);
        var scope = DemoHost.AdminScope with { UserId = user.Id, DisplayName = AdminDisplayName };

        // The chat on, GPU acceleration off: the GPU panel shows the CPU and the reason.
        var admin = host.Services.GetRequiredService<ChatAdministrationService>();
        var settings = (await admin.GetOverviewAsync(scope, CancellationToken.None)).Settings;
        await admin.SaveSettingsAsync(scope, new SaveChatSettingsRequest
        {
            Settings = settings with { Enabled = true, GpuAcceleration = GpuAccelerationModes.Off },
        }, CancellationToken.None);
        await AcknowledgeAlertsAsync(host, scope);

        foreach (var variant in DocsVariant.All)
        {
            await using var context = await NewContextAsync(browser, host, variant, storageState: null);
            var page = await context.NewPageAsync();
            await GotoStaticAsync(page, "/account/login?error=locked");
            await shots.DetailAsync(page, variant, "troubleshooting/sign-in-locked", ".ci-auth-card", new Regions
            {
                { "error", "#login-error" },
                { "user-name", ".ci-field:has(#userName)" },
                { "password", ".ci-field:has(#password)" },
                { "sign-in", "form button[type=submit]" },
                { "sso", "a[href^='/account/external']" },
            });
        }

        var state = await SignInAsync(browser, host);
        foreach (var variant in DocsVariant.All)
        {
            await using var context = await NewContextAsync(browser, host, variant, state);
            var page = await context.NewPageAsync();
            await GotoAsync(page, "/admin/ai-models");
            await page.Locator("[data-testid=gpu-reason]").WaitForAsync();
            await shots.DetailAsync(page, variant, "troubleshooting/gpu-off", "[data-testid=gpu-status]", new Regions
            {
                { "backend", "[data-testid=gpu-backend]" },
                { "reason", "[data-testid=gpu-reason]" },
            }, pad: PanelPad);
        }

        if (options.PostgresAdmin is not { } postgresAdmin) return;
        var server = new NpgsqlConnectionStringBuilder(postgresAdmin);
        await DropRuntimeRoleAsync(server);
        await ExecuteAdminAsync(server, $"CREATE ROLE {RuntimeRole} LOGIN NOCREATEDB NOSUPERUSER; COMMENT ON ROLE {RuntimeRole} IS '{RoleMarker}';");
        try
        {
            foreach (var variant in DocsVariant.All)
            {
                await using var context = await NewContextAsync(browser, host, variant, state);
                var page = await context.NewPageAsync();
                // Taller than the usual window: the list of eleven checks fits completely (a detail view is cut at the window).
                await page.SetViewportSizeAsync(DocsShots.ViewportWidth, 1600);

                // Nothing listens on port 1: connection refused, every other check not tested.
                await TestConnectionAsync(page, server.Host ?? "127.0.0.1", 1, "contextindex", runtime: null);
                await shots.DetailAsync(page, variant, "troubleshooting/checks-refused", "[data-testid=connector-checks]", new Regions
                {
                    { "connectivity", "[data-check=connectivity]" },
                    { "authentication", "[data-check=authentication]" },
                }, pad: CardPad);

                // A role that does not exist: the server answers, the sign-in is rejected.
                await TestConnectionAsync(page, server.Host ?? "127.0.0.1", server.Port, MissingRole, runtime: null);
                await shots.DetailAsync(page, variant, "troubleshooting/checks-auth-failed", "[data-testid=connector-checks]", new Regions
                {
                    { "connectivity", "[data-check=connectivity]" },
                    { "authentication", "[data-check=authentication]" },
                }, pad: CardPad);

                // Ready: the superuser of the given connection as provisioning user, the temporary runtime role.
                await TestConnectionAsync(page, server.Host ?? "127.0.0.1", server.Port, server.Username ?? "postgres", runtime: RuntimeRole);
                await shots.DetailAsync(page, variant, "troubleshooting/checks-ready", "[data-testid=connector-checks]", new Regions
                {
                    { "summary", ".ci-callout" },
                    { "tls", "[data-check=tls]" },
                    { "createdb", "[data-check=create-database]" },
                    { "runtime", "[data-check=runtime-role]" },
                    { "probe", "[data-check=provisioning-probe]" },
                }, pad: CardPad);
            }
        }
        finally
        {
            await DropRuntimeRoleAsync(server);
        }
    }

    /// <summary>Fills the PostgreSQL form of Database connections (unsaved values) and runs <i>Test connection</i>.</summary>
    private static async Task TestConnectionAsync(IPage page, string hostName, int port, string user, string? runtime)
    {
        await GotoAsync(page, "/admin/database-connections");
        await page.Locator("#pg-host").FillAsync(hostName);
        await page.Locator("#pg-port").FillAsync(port.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await page.Locator("#pg-port").PressAsync("Tab");
        await page.Locator("#pg-username").FillAsync(user);
        // Any value: the local test server uses trust authentication; the field is masked in the screenshots anyway.
        await page.Locator("#pg-password").FillAsync("example-password");
        if (runtime is not null)
        {
            await page.Locator("#pg-runtime-username").FillAsync(runtime);
            await page.Locator("#pg-runtime-password").FillAsync("example-password");
        }
        await page.Locator("#pg-ssl-mode").SelectOptionAsync("prefer");
        await page.Locator("#pg-connect-timeout-seconds").FillAsync("5");
        await page.Locator("#pg-connect-timeout-seconds").PressAsync("Tab");
        await page.Locator("[data-testid=postgres-connector] .ci-cluster button").First.ClickAsync();
        await page.Locator("[data-testid=connector-checks]").WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page);
    }

    private static async Task ExecuteAdminAsync(NpgsqlConnectionStringBuilder server, string sql)
    {
        var builder = new NpgsqlConnectionStringBuilder(server.ConnectionString) { Database = "postgres", Pooling = false };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Drops the temporary runtime role of an earlier run; refuses to touch a role of the same name this tool did not create.</summary>
    private static async Task DropRuntimeRoleAsync(NpgsqlConnectionStringBuilder server)
    {
        var builder = new NpgsqlConnectionStringBuilder(server.ConnectionString) { Database = "postgres", Pooling = false };
        await using (var connection = new NpgsqlConnection(builder.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("SELECT shobj_description(oid, 'pg_authid') FROM pg_roles WHERE rolname = @role", connection);
            command.Parameters.AddWithValue("role", RuntimeRole);
            var result = await command.ExecuteScalarAsync();
            if (result is null) return;
            if ((result as string) != RoleMarker)
                throw new InvalidOperationException($"The role {RuntimeRole} exists on the server and was not created by this tool; nothing was changed.");
        }
        await ExecuteAdminAsync(server, $"DROP ROLE IF EXISTS {RuntimeRole};");
    }
}
