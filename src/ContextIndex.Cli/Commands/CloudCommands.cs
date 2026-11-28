using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// <c>contextindex cloud ...</c>: the ContextIndex Cloud client of a running server (Administration → Plugins → ContextIndex Cloud): the
/// connection and the release switches, linking to an account (device flow), the licence e-mail, the store of the signed cloud catalog,
/// free Personal licences, trials, the account's licences and the seat chooser. Everything needs the server's release switch
/// ContextIndex:Commerce:Enabled (off by default); the server makes the requests to the cloud.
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
        yield return Send("cloud settings", "", "Set the licence e-mail: the account of the installation that seats are activated for.", "PUT /api/v1/admin/cloud/settings",
            ["cloud.settings-changed"], _ => Base + "/settings", c => new JsonObject { ["licenseEmail"] = c.Value("license-email") },
            [CliOption.Text("license-email", "e-mail", "An enabled account's e-mail; omit it to use the acting administrator's.")]);
        yield return Get("cloud store", "", "The cloud store: the verified catalog of this ContextIndex version with what is installed and licensed here.",
            "GET /api/v1/admin/cloud/store", _ => Base + "/store");
        yield return Send("cloud store-refresh", "", "Fetch the signed cloud catalog of this ContextIndex version and verify it with the cloud's licence key.",
            "POST /api/v1/admin/cloud/store/refresh", ["cloud.catalog-refreshed"], _ => Base + "/store/refresh");
        yield return Get("cloud terms", "", "The current licence terms (version and link) that the non-commercial confirmation refers to.", "GET /api/v1/admin/cloud/terms",
            _ => Base + "/terms");
        yield return Send("cloud free-license", "<plugin-id>", "Request the free Personal licence of a plugin (non-commercial use only) and activate its seat online.",
            "POST /api/v1/admin/cloud/store/{pluginId}/free-license", ["cloud.free-license.requested"],
            c => $"{Base}/store/{E(c.Argument(0, "plugin id"))}/free-license",
            c =>
            {
                if (!c.Has("non-commercial")) throw new CliException("The free Personal licence is for non-commercial use only: confirm it with --non-commercial.");
                return new JsonObject
                {
                    ["nonCommercial"] = true,
                    ["termsVersion"] = c.Value("terms-version") ?? throw new CliException("Give the version of the licence terms you read with --terms-version (contextindex cloud terms)."),
                    ["email"] = c.Value("email"),
                };
            },
            [CliOption.Flag("non-commercial", "I use the plugin for non-commercial purposes only (this licence does not cover commercial use)."),
             CliOption.Text("terms-version", "version", "The version of the licence terms you read (contextindex cloud terms)."),
             CliOption.Text("email", "e-mail", "Optional: the e-mail the licence belongs to (not needed).")],
            details: "The free licence renews automatically every 30 days while the server is online. It needs an internet connection from time to time: " +
                     "if the server stays offline, the plugin stops new work when the licence expires; its data stays. The non-commercial use is confirmed again once a year.");
        yield return Send("cloud trial", "<plugin-id>", "Start a trial of a plugin (its length is the cloud's) and activate its seat online.",
            "POST /api/v1/admin/cloud/store/{pluginId}/trial", ["cloud.trial.started"], c => $"{Base}/store/{E(c.Argument(0, "plugin id"))}/trial",
            c => new JsonObject { ["email"] = c.Value("email") }, [CliOption.Text("email", "e-mail", "The administrator's e-mail (only when the server is not linked).")],
            details: "Only hardware hashes are sent (with and without the installation id), never hardware values.");
        yield return Send("cloud install", "<plugin-id>", "Download the plugin's package for exactly this ContextIndex version from the cloud store and install it (approve it afterwards).",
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
