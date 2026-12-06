// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.IntegrationTests;

/// <summary>
/// Sales are closed (the beta): the generated reference pages of the public documentation site leave out the sales operations of the
/// ContextIndex Cloud (buying, trials, recovery with a licence key, subscriptions, refunds, the download quota). The product keeps them
/// unchanged; only the documentation generators skip them: the HTTP API reference (<c>ApiReferenceGenerator</c>), the CLI reference
/// (<c>CliReferencePagesTests</c>) and the audit action list (<c>AuditGuardTests</c>). When sales open, empty these lists (or delete
/// this class and its uses) and regenerate the pages in every language (<c>CONTEXTINDEX_API_REFERENCE_OUT</c>,
/// <c>CONTEXTINDEX_UPDATE_CLI_DOCS=1</c>, <c>CONTEXTINDEX_UPDATE_AUDIT_DOCS=1</c>; the translated audit tables are written by hand).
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

    /// <summary>Parts of the descriptions of other audit actions left out of the audit action list (the part, then its replacement).</summary>
    public static readonly (string Part, string Replacement)[] AuditDescriptionParts =
    [
        (", plugin became paid)", ")"),
        ("A download, install, trial, free licence", "A download, install, free licence"),
        ("(licence, trial ended, switched off", "(licence, switched off"),
    ];

    /// <summary>The description of an audit action as the audit action list shows it.</summary>
    public static string AuditDescription(string description) =>
        AuditDescriptionParts.Aggregate(description, (text, cut) => text.Replace(cut.Part, cut.Replacement, StringComparison.Ordinal));
}
