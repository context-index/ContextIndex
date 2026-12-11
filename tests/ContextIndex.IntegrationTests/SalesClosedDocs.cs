// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.IntegrationTests.Parity;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// Sales are closed (the beta): the generated reference pages of the public documentation site leave out the sales operations of the
/// ContextIndex Cloud (buying, trials, recovery with a licence key, subscriptions, refunds, the download quota). The product keeps them
/// unchanged; only the documentation generators skip them: the HTTP API reference (<c>ApiReferenceGenerator</c>), the CLI reference
/// (<c>CliReferencePagesTests</c>), the audit action list (<c>AuditGuardTests</c>) and docs/CLI-API-PARITY.md (<c>ParityGuardTests</c>,
/// whose guards still check every row). When sales open, empty these lists (or delete
/// this class and its uses) and regenerate the pages in every language (<c>CONTEXTINDEX_API_REFERENCE_OUT</c>,
/// <c>CONTEXTINDEX_UPDATE_CLI_DOCS=1</c>, <c>CONTEXTINDEX_UPDATE_AUDIT_DOCS=1</c>, <c>CONTEXTINDEX_UPDATE_PARITY_DOCS=1</c>; the translated audit
/// tables are written by hand).
/// </summary>
internal static class SalesClosedDocs
{
    /// <summary>HTTP API operations (<c>METHOD /path</c>) left out of the API reference.</summary>
    public static readonly HashSet<string> HttpOperations = new(StringComparer.Ordinal)
    {
        "POST /api/v1/admin/cloud/store/{pluginId}/trial",
        "POST /api/v1/admin/cloud/store/{pluginId}/purchase",
        "POST /api/v1/admin/cloud/purchase/poll",
        "DELETE /api/v1/admin/cloud/purchase",
        "POST /api/v1/admin/cloud/recover",
        "GET /api/v1/admin/cloud/subscriptions",
        "POST /api/v1/admin/cloud/licenses/{pluginId}/refund",
        "GET /api/v1/admin/cloud/downloads/quota",
    };

    /// <summary>CLI commands left out of the CLI reference.</summary>
    public static readonly HashSet<string> CliCommands = new(StringComparer.Ordinal)
    {
        "cloud trial", "cloud buy", "cloud buy-poll", "cloud buy-clear", "cloud recover", "cloud subscriptions", "cloud refund", "cloud quota",
    };

    /// <summary>Audit actions left out of the audit action list.</summary>
    public static readonly HashSet<string> AuditActions = new(StringComparer.Ordinal)
    {
        "cloud.trial.started", "cloud.purchase.started", "cloud.purchase.completed", "cloud.purchase.cleared", "cloud.recovered", "cloud.refund.requested",
    };

    /// <summary>
    /// Schema properties (schema → properties) left out of the API reference; a schema only they referenced (the pending purchase, the
    /// store prices) is left out with them. Every entry must exist in the document, so a renamed property fails the reference test.
    /// </summary>
    public static readonly Dictionary<string, string[]> SchemaProperties = new(StringComparer.Ordinal)
    {
        ["CloudOverview"] = ["pendingPurchase", "completedPurchase", "purchaseNeedsLink", "salesAvailable", "trialsAvailable"],
        ["CloudStoreItem"] = ["trialDays", "trialAvailable", "forSale", "prices", "purchasable"],
        ["CloudStatus"] = ["salesOpen", "trialsOpen", "purchaseNeedsAccount", "managedPayments", "pricesExcludeTax"],
        ["CloudCommerce"] = ["salesOpen", "trialsOpen"],
        ["CloudFreeLicenseInfo"] = ["becamePaid", "promotionCode"],
        ["CloudDownloadInfo"] = ["chargedCycleBytes", "chargedCreditBytes"],
        ["PluginLicenseStatus"] = ["trial"],
        ["EmbeddingDevicePoolScheduler"] = ["trial", "trialDaysLeft"],
        ["NpuEnvironment"] = ["trialDaysLeft", "trialEndsAt"],
        ["PluginPricing"] = ["mayBecomePaid", "basicLevel"],
    };

    /// <summary>The OpenAPI document without the <see cref="SchemaProperties"/> (also out of the schemas' <c>required</c> lists).</summary>
    public static JsonElement WithoutSchemaProperties(JsonElement document)
    {
        var root = JsonNode.Parse(document.GetRawText())!;
        var schemas = root["components"]!["schemas"]!.AsObject();
        foreach (var (name, properties) in SchemaProperties)
        {
            var schema = schemas[name] as JsonObject ?? throw new InvalidOperationException($"SalesClosedDocs: the schema {name} is not in the document.");
            foreach (var property in properties)
            {
                if (schema["properties"] is not JsonObject members || !members.Remove(property))
                    throw new InvalidOperationException($"SalesClosedDocs: the schema {name} has no property {property}.");
                if (schema["required"] is JsonArray required && required.FirstOrDefault(r => (string?)r == property) is { } entry) required.Remove(entry);
            }
        }
        return JsonSerializer.SerializeToElement(root);
    }

    /// <summary>Parts of other texts (audit descriptions, parity rows) left out of the documentation (the part, then its replacement).</summary>
    public static readonly (string Part, string Replacement)[] TextParts =
    [
        (", plugin became paid)", ")"),
        ("A download, install, trial, free licence", "A download, install, free licence"),
        ("(licence, trial ended, switched off", "(licence, switched off"),
        ("its download, trial and free licence stay blocked", "its download and free licence stay blocked"),
        ("a plugin's downloads, the quota and the download-credit packs, start", "a plugin's downloads, start"),
        ("; the bytes charged to the quota and to download credit)", ")"),
        ("(quota used up, not entitled, another version)", "(not entitled, another version)"),
    ];

    /// <summary>A text as the documentation shows it.</summary>
    public static string Text(string text) =>
        TextParts.Aggregate(text, (current, cut) => current.Replace(cut.Part, cut.Replacement, StringComparison.Ordinal));

    /// <summary>A row of the parity matrix as docs/CLI-API-PARITY.md shows it: without the sales endpoints and commands, null when only they remain.</summary>
    public static ParityRow? DocumentedRow(ParityRow row)
    {
        var api = row.ApiRoutes.Where(a => !HttpOperations.Contains(a)).ToList();
        var cli = row.CliCommands.Where(c => !CliCommands.Contains(c)).ToList();
        if (api.Count == 0 && cli.Count == 0 && (row.ApiRoutes.Any() || row.CliCommands.Any())) return null;
        return row with
        {
            Action = Text(row.Action),
            Api = api.Count == 0 ? null : string.Join(", ", api),
            Cli = cli.Count == 0 ? null : string.Join(", ", cli),
            Audit = string.Join(' ', row.AuditActions.Where(a => !AuditActions.Contains(a))),
        };
    }
}
