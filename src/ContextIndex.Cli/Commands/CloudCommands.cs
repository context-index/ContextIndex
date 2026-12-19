// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// <c>contextindex cloud ...</c>: the ContextIndex Cloud client of a running server (Administration → Plugins → ContextIndex Cloud): the
/// connection and the release switches, linking to an account (device flow), the licence e-mail, the store of the signed cloud catalog,
/// free Personal licences, trials, the account's licences and the seat chooser. Everything needs the server's release switch
/// ContextIndex:Commerce:Enabled; the server makes the requests to the cloud.
/// </summary>
public static class CloudCommands
{
    private const string Base = "api/v1/admin/cloud";

    public static IEnumerable<CliCommand> All()
    {
        yield return Get("cloud show", "", "The ContextIndex Cloud connection: release switches, linked account, licence e-mail, free licences.", "GET /api/v1/admin/cloud",
            c => c.Has("refresh") ? Base + "?refresh=true" : Base, options: [CliOption.Flag("refresh", "Ask the cloud for its status (remote release switch) first.")]);
        yield return new CliCommand("cloud link", "", "Link the server to a ContextIndex Cloud account: shows the code to approve in the browser (device flow).",
            CliModes.Remote, [CliOption.Flag("wait", "Wait until the code is approved, refused or expired (polls at the cloud's interval).")],
            "POST /api/v1/admin/cloud/link, POST /api/v1/admin/cloud/link/poll", ["cloud.link-started", "cloud.linked", "cloud.link-failed"], LinkAsync,
            Details: "Open the address shown, sign in to the ContextIndex Cloud with your e-mail code, check the code and the server name and approve. " +
                     "Without --wait, run 'contextindex cloud link-poll' after approving.");
        yield return Send("cloud link-poll", "", "Check once whether the link was approved (the instance token is then stored encrypted on the server).",
            "POST /api/v1/admin/cloud/link/poll", ["cloud.linked", "cloud.link-failed"], _ => Base + "/link/poll");
        yield return Send("cloud unlink", "", "Unlink the server from its ContextIndex Cloud account (or cancel a link in progress); installed licences are kept.",
            "DELETE /api/v1/admin/cloud/link", ["cloud.unlinked"], _ => Base + "/link", confirm: _ => "Unlink this server from its ContextIndex Cloud account?");
        yield return new CliCommand("cloud settings", "", "Set the licence e-mail (the account of the installation that seats are activated for) and the automatic catalog check.",
            CliModes.Remote,
            [CliOption.Text("license-email", "e-mail", "An enabled account's e-mail; omit it to use the acting administrator's."),
             CliOption.Text("catalog-auto-check", "on|off", "Check the signed catalog when the store opens and once a day (on, the default) or only on request (off); the licence e-mail is kept unless --license-email is given.")],
            "PUT /api/v1/admin/cloud/settings", ["cloud.settings-changed"], async c =>
            {
                bool? autoCheck = c.Value("catalog-auto-check") switch
                {
                    null => null, "on" => true, "off" => false, var other => throw new CliException($"'{other}': use on or off."),
                };
                var email = c.Value("license-email");
                if (email is null && autoCheck is not null) email = (await c.Remote.GetAsync(Base))?["licenseEmail"]?.GetValue<string>();
                c.PrintNode(await c.Remote.SendAsync(HttpMethod.Put, Base + "/settings", new JsonObject { ["licenseEmail"] = email, ["catalogAutoCheck"] = autoCheck }));
                return 0;
            });
        yield return Get("cloud store", "", "The cloud store: the verified catalog of this ContextIndex version with what is installed and licensed here.",
            "GET /api/v1/admin/cloud/store", _ => Base + "/store");
        yield return Send("cloud store-refresh", "", "Fetch the signed cloud catalog of this ContextIndex version and verify it with the cloud's licence key.",
            "POST /api/v1/admin/cloud/store/refresh", ["cloud.catalog-refreshed"], _ => Base + "/store/refresh");
        yield return Get("cloud terms", "", "The current licence terms (version and link) that the non-commercial confirmation refers to.", "GET /api/v1/admin/cloud/terms",
            _ => Base + "/terms");
        yield return new CliCommand("cloud free-license", "<plugin-id>", "Request the free Personal licence of a plugin (non-commercial use only) and activate its seat online.",
            CliModes.Remote,
            [CliOption.Flag("non-commercial", "I use the plugin for non-commercial purposes only (this licence does not cover commercial use)."),
             CliOption.Text("terms-version", "version", "The version of the licence terms you read (contextindex cloud terms)."),
             CliOption.Text("email", "e-mail", "Optional: the e-mail the licence belongs to (not needed)."), FreeLicenseStatement.Option],
            "POST /api/v1/admin/cloud/store/{pluginId}/free-license", ["cloud.free-license.requested", "cloud.free-license-declaration.changed"], async c =>
            {
                var pluginId = c.Argument(0, "plugin id");
                if (!c.Has("non-commercial")) throw new CliException("The free Personal licence is for non-commercial use only: confirm it with --non-commercial.");
                var body = new JsonObject
                {
                    ["nonCommercial"] = true,
                    ["termsVersion"] = c.Value("terms-version") ?? throw new CliException("Give the version of the licence terms you read with --terms-version (contextindex cloud terms)."),
                    ["email"] = c.Value("email"),
                };
                await FreeLicenseStatement.EnsureAsync(c);
                c.PrintNode(await c.Remote.SendAsync(HttpMethod.Post, $"{Base}/store/{E(pluginId)}/free-license", body));
                return 0;
            },
            Details: "The free licence renews automatically every 30 days while the server is online. It needs an internet connection from time to time: " +
                     "if the server stays offline, the plugin stops new work when the licence expires; its data stays. The non-commercial use is confirmed again once a year.");
        yield return new CliCommand("cloud free-plugin-license", "<plugin-id>", "Request the free licence of an installed free plugin now (commercial use included, no confirmation) and activate its seat online.",
            CliModes.Remote, [FreeLicenseStatement.Option],
            "POST /api/v1/admin/cloud/free-plugin-licenses/{pluginId}", ["cloud.free-plugin-license.requested", "cloud.free-license-declaration.changed"], async c =>
            {
                var pluginId = c.Argument(0, "plugin id");
                await FreeLicenseStatement.EnsureAsync(c);
                c.PrintNode(await c.Remote.SendAsync(HttpMethod.Post, $"{Base}/free-plugin-licenses/{E(pluginId)}", null));
                return 0;
            },
            Details: "ContextIndex requests this licence automatically when a free plugin is installed and renews it while the server is online. " +
                     "A free plugin without a valid licence is loaded but inactive; once activated, the licence also works offline until it expires plus the grace days. " +
                     "The declaration is only recorded with the licence; it does not change what the free licence allows.");
        yield return Get("cloud free-license-declaration", "", "The free-licence declaration of this installation (who uses ContextIndex) and whether it must be made again.",
            "GET /api/v1/admin/cloud/free-license-declaration", _ => Base + "/free-license-declaration");
        yield return Send("cloud free-license-declare", "", "Make or change the free-licence declaration: who uses ContextIndex (recorded with the free licences; it changes nothing they allow).",
            "PUT /api/v1/admin/cloud/free-license-declaration", ["cloud.free-license-declaration.changed"], _ => Base + "/free-license-declaration",
            c => new JsonObject
            {
                ["use"] = c.Value("use") ?? throw new CliException("Give who uses ContextIndex with --use person-private, person-project or organisation."),
                ["termsVersion"] = c.Value("terms-version"),
            },
            [CliOption.Text("use", "person-private|person-project|organisation", "A private person for private purposes, a private person for a project (work, client or business), or a company or organisation."),
             CliOption.Text("terms-version", "version", "The version of the licence terms you read (contextindex cloud terms); default the current version.")],
            details: "ContextIndex asks for the declaration once per installation, before the first free licence, and again when the licence terms change. " +
                     "It is sent with every free licence request, renewals included.");
        yield return Send("cloud trial", "<plugin-id>", "Start a trial of a plugin (its length is the cloud's) and activate its seat online.",
            "POST /api/v1/admin/cloud/store/{pluginId}/trial", ["cloud.trial.started"], c => $"{Base}/store/{E(c.Argument(0, "plugin id"))}/trial",
            c => new JsonObject { ["email"] = c.Value("email") }, [CliOption.Text("email", "e-mail", "The administrator's e-mail (only when the server is not linked).")],
            details: "Only hardware hashes are sent (with and without the installation id), never hardware values.");
        yield return new CliCommand("cloud buy", "<plugin-id>", "Buy a plugin: Business (default) or Professional; prints the Stripe Checkout address to open in the browser.",
            CliModes.Remote,
            [CliOption.Text("edition", "Business|Professional", "Business (companies, the default) or Professional (one person working commercially, one seat)."),
             CliOption.Text("seats", "n", "Device seats (Business; default 1)."),
             CliOption.Text("user-seats", "n", "Number of users (required for plugins licensed per device and per user)."),
             CliOption.Text("interval", "month|year", "The billing period's interval when the edition is sold for several periods (default: the shortest period, monthly)."),
             CliOption.Text("interval-count", "n", "Intervals per billing period: 1 (monthly, yearly), 3 (every 3 months) or 6 (every 6 months); default 1 with --interval."),
             CliOption.Text("currency", "chf|usd", "Pay in CHF or USD (default: chosen at checkout)."),
             CliOption.Text("email", "e-mail", "The e-mail of the licence; Checkout is prefilled with it."),
             CliOption.Flag("confirm-email", "Confirm that --email is the e-mail of the licence (required)."),
             CliOption.Flag("wait", "Wait until the payment arrived, then print the licence key (polls at the cloud's interval).")],
            "POST /api/v1/admin/cloud/store/{pluginId}/purchase, POST /api/v1/admin/cloud/purchase/poll", ["cloud.purchase.started", "cloud.purchase.completed"], BuyAsync,
            Details: "Paid plugins need a linked ContextIndex Cloud account (contextindex cloud link). If this server already holds a seat of the plugin, the answer says so " +
                     "(deviceAlreadyLicensed): the new seat is for another device. Keep the licence key: it links a reinstalled server again (contextindex cloud recover).");
        yield return Send("cloud buy-poll", "", "Check once whether the purchase was paid; then the licences are installed and the licence key is printed once.",
            "POST /api/v1/admin/cloud/purchase/poll", ["cloud.purchase.completed"], _ => Base + "/purchase/poll");
        yield return Send("cloud buy-clear", "", "Forget the purchase in progress and dismiss the licence key of the last purchase.", "DELETE /api/v1/admin/cloud/purchase",
            ["cloud.purchase.cleared"], _ => Base + "/purchase");
        yield return Send("cloud recover", "", "Link the server again with a licence key and the e-mail used at checkout, and install the account's licences.",
            "POST /api/v1/admin/cloud/recover", ["cloud.recovered"], _ => Base + "/recover",
            c => new JsonObject
            {
                ["licenceKey"] = c.Value("licence-key") ?? throw new CliException("Give the licence key with --licence-key."),
                ["email"] = c.Value("email") ?? throw new CliException("Give the e-mail used at checkout with --email."),
            },
            [CliOption.Text("licence-key", "key", "The licence key shown after the purchase (also on the receipts)."),
             CliOption.Text("email", "e-mail", "The e-mail used at checkout.")],
            columns: ["completed"]);
        yield return Get("cloud subscriptions", "", "The paid subscriptions of the server: grace period, free device moves left, refund window and state.",
            "GET /api/v1/admin/cloud/subscriptions", _ => Base + "/subscriptions",
            details: "Each device can be moved twice a year for free. Refunds are a goodwill offer within 3 days of the first payment; every request is reviewed.");
        yield return Send("cloud refund", "<plugin-id>", "Request a refund of the plugin's subscription (reviewed; the answer comes by e-mail).",
            "POST /api/v1/admin/cloud/licenses/{pluginId}/refund", ["cloud.refund.requested"], c => $"{Base}/licenses/{E(c.Argument(0, "plugin id"))}/refund",
            c => new JsonObject { ["reason"] = c.Value("reason") }, [CliOption.Text("reason", "text", "Optional: why you ask for a refund (goes to the reviewer).")],
            confirm: c => $"Request a refund of the subscription of {c.Argument(0, "plugin id")}?",
            details: "The plugin keeps working until the licence is revoked. With automatic refunds on, a request inside the window is refunded at once and the licence is removed.");
        yield return Get("cloud artifacts", "<plugin-id>", "The downloads of a plugin: its package of this ContextIndex version, index bundles, models and other files.",
            "GET /api/v1/admin/cloud/artifacts", c => $"{Base}/artifacts?pluginId={E(c.Argument(0, "plugin id"))}" + (c.Value("kind") is { } kind ? "&kind=" + E(kind) : ""),
            columns: ["id", "kind", "version", "sizeBytes"], options: [CliOption.Text("kind", "kind", "plugin-package, index-bundle, model or other.")]);
        yield return Get("cloud quota", "", "The download quota of each subscription in this billing cycle, the download credit and the credit packs to buy.",
            "GET /api/v1/admin/cloud/downloads/quota", _ => Base + "/downloads/quota",
            details: "The quota of a billing cycle does not roll over; download credit does not expire. Buy credit packs in the browser (buyUrl).");
        yield return Get("cloud downloads", "", "The downloads of the server with their progress.", "GET /api/v1/admin/cloud/downloads", _ => Base + "/downloads",
            columns: ["id", "artifactId", "kind", "status", "receivedBytes", "totalBytes"]);
        yield return Send("cloud download", "<artifact-id>", "Start a download; the server downloads and verifies the parts in the background.", "POST /api/v1/admin/cloud/downloads",
            ["cloud.download.started"], _ => Base + "/downloads",
            c => new JsonObject { ["artifactId"] = c.Argument(0, "artifact id"), ["pluginId"] = c.Value("plugin") },
            [CliOption.Text("plugin", "plugin-id", "The plugin the download belongs to (shown in the list).")],
            details: "Parts resume with HTTP Range after an interruption; expired links are renewed.");
        yield return Send("cloud download-cancel", "<id>", "Cancel a download or remove a finished one from the list (its files are deleted).", "DELETE /api/v1/admin/cloud/downloads/{id}",
            ["cloud.download.cancelled"], c => $"{Base}/downloads/{E(c.Argument(0, "download id"))}");
        yield return FreeLicenseStatement.Install("cloud download-install", "<id>", "Install a downloaded plugin package (the same checks as an upload).", "POST /api/v1/admin/cloud/downloads/{id}/install",
            ["plugin.package.installed"], c => $"{Base}/downloads/{E(c.Argument(0, "download id"))}/install");
        yield return FreeLicenseStatement.Install("cloud install", "<plugin-id>", "Download the plugin's package for exactly this ContextIndex version from the cloud store and install it (approve it afterwards).",
            "POST /api/v1/admin/cloud/store/{pluginId}/install", ["cloud.package.installed"], c => $"{Base}/store/{E(c.Argument(0, "plugin id"))}/install",
            c => new JsonObject { ["acceptFreeTerms"] = c.Has("accept-free-terms"), ["termsVersion"] = c.Has("accept-free-terms") ? ExtensionPointCommands.FreeTermsVersion : null },
            [CliOption.Flag("accept-free-terms", "Accept the free-plugin terms: " + ExtensionPointCommands.FreeTermsText)],
            details: "Needs a linked account. A plugin that is not compatible with this ContextIndex is refused with the reason the store shows " +
                     "(\"This plugin is not compatible: your ContextIndex version is X, the plugin requires version Y\" and what to do).");
        yield return Send("cloud licenses-sync", "", "Fetch the licences of the linked account, install new and renewed ones and activate their seats online.",
            "POST /api/v1/admin/cloud/licenses/sync", ["cloud.licenses-synced"], _ => Base + "/licenses/sync",
            columns: ["received", "installed", "renewed", "unchanged", "skipped", "failed"]);
        yield return Get("cloud seats", "<plugin-id>", "The seats of the installed cloud licence of a plugin (free, taken, this installation) for the seat chooser.",
            "GET /api/v1/admin/cloud/licenses/{pluginId}/seats", c => $"{Base}/licenses/{E(c.Argument(0, "plugin id"))}/seats",
            details: "Activate a chosen seat with 'contextindex plugins seat-activate-online <plugin-id> --seat <n>'. Each device can be moved twice a year for free.");
    }

    private static async Task<int> BuyAsync(CliContext c)
    {
        var pluginId = c.Argument(0, "plugin id");
        if (!c.Has("confirm-email")) throw new CliException("Confirm the licence e-mail with --email <e-mail> --confirm-email (Checkout is prefilled with it).");
        var body = new JsonObject
        {
            ["edition"] = c.Value("edition"), ["seats"] = Number(c, "seats") ?? 1, ["userSeats"] = Number(c, "user-seats"), ["currency"] = c.Value("currency"),
            ["interval"] = c.Value("interval"), ["intervalCount"] = Number(c, "interval-count"),
            ["email"] = c.Value("email") ?? throw new CliException("Give the licence e-mail with --email."), ["emailConfirmed"] = true,
        };
        var started = await c.Remote.SendAsync(HttpMethod.Post, $"{Base}/store/{E(pluginId)}/purchase", body);
        var pending = started?["pending"];
        if (c.Json && !c.Has("wait") || pending is null)
        {
            c.PrintNode(started);
            return 0;
        }
        if (pending["deviceAlreadyLicensed"]?.GetValue<bool>() == true)
            c.Line("This server already holds a seat of the plugin: the new seat is for another device.");
        c.Line($"Open {pending["checkoutUrl"]?.GetValue<string>()} and complete the payment.");
        if (!c.Has("wait"))
        {
            c.Line("Then run: contextindex cloud buy-poll");
            return 0;
        }
        var interval = Math.Clamp(pending["interval"]?.GetValue<int>() ?? 5, 1, 60);
        var expires = pending["expiresAt"]?.GetValue<DateTimeOffset>() ?? DateTimeOffset.UtcNow.AddDays(1);
        while (DateTimeOffset.UtcNow < expires)
        {
            await Task.Delay(TimeSpan.FromSeconds(interval));
            var polled = await c.Remote.SendAsync(HttpMethod.Post, Base + "/purchase/poll", null);
            if (polled?["completed"]?.GetValue<bool>() == true)
            {
                if (c.Json) c.PrintNode(polled);
                else
                {
                    c.Line("Paid. The licences are installed.");
                    if (polled["licenceKey"]?.GetValue<string>() is { } key) c.Line($"Licence key (keep it; it is also on the receipts): {key}");
                }
                return 0;
            }
            interval = Math.Clamp(polled?["pending"]?["interval"]?.GetValue<int>() ?? interval, 1, 120);
        }
        throw new CliException("The checkout expired before the payment; run 'contextindex cloud buy' again.");
    }

    private static int? Number(CliContext c, string option) =>
        c.Value(option) is not { } text ? null
        : int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n
        : throw new CliException($"--{option} must be a whole number.");

    private static async Task<int> LinkAsync(CliContext c)
    {
        var started = await c.Remote.SendAsync(HttpMethod.Post, Base + "/link", null);
        var pending = started?["pendingLink"];
        if (c.Json && !c.Has("wait"))
        {
            c.PrintNode(started);
            return 0;
        }
        if (pending is null)
        {
            c.PrintNode(started);
            return 0;
        }
        var code = pending["userCode"]?.GetValue<string>();
        var uri = pending["verificationUriComplete"]?.GetValue<string>() ?? pending["verificationUri"]?.GetValue<string>();
        c.Line($"Open {uri} and approve the code {code}.");
        if (!c.Has("wait"))
        {
            c.Line("Then run: contextindex cloud link-poll");
            return 0;
        }
        var interval = Math.Clamp(pending["interval"]?.GetValue<int>() ?? 5, 1, 60);
        var expires = pending["expiresAt"]?.GetValue<DateTimeOffset>() ?? DateTimeOffset.UtcNow.AddMinutes(15);
        while (DateTimeOffset.UtcNow < expires.AddSeconds(5))
        {
            await Task.Delay(TimeSpan.FromSeconds(interval));
            var polled = await c.Remote.SendAsync(HttpMethod.Post, Base + "/link/poll", null);
            if (polled?["linked"]?.GetValue<bool>() == true)
            {
                if (c.Json) c.PrintNode(polled);
                else c.Line($"Linked to the ContextIndex Cloud account {polled["accountEmail"]?.GetValue<string>()}.");
                return 0;
            }
            interval = Math.Clamp(polled?["pendingLink"]?["interval"]?.GetValue<int>() ?? interval, 1, 120);
        }
        throw new CliException("The code expired before it was approved; run 'contextindex cloud link' again.");
    }
}
