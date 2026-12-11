// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// The plugins' UI contributions (extension point ui-contributions: pages, sections, cards, top-bar items, settings sections, themes) against a
/// running server (its plugins are loaded there): list, content, actions, settings, and the administrators' hide list.
/// </summary>
public static class UiContributionCommands
{
    private const string Base = "api/v1/ui-contributions";
    private const string Admin = "api/v1/admin/ui-contributions";
    private static readonly string[] Columns = ["key", "kind", "slot", "title", "hidden", "available"];

    public static IEnumerable<CliCommand> All()
    {
        yield return Get("ui-contributions list", "", "The plugins' UI contributions you see now (pages, sections, cards, top-bar items, settings, themes).",
            "GET /api/v1/ui-contributions", _ => Base, Columns);
        yield return Get("ui-contributions all", "", "Every UI contribution of the selected plugins, with the hidden and unavailable ones (administrators).",
            "GET /api/v1/admin/ui-contributions", _ => Admin, Columns);
        yield return Get("ui-contributions show", "<key>", "The content of a page, section, card or top-bar item.", "GET /api/v1/ui-contributions/content",
            c => RemoteApi.Query(Base + "/content", [("key", c.Argument(0, "key")), ("projectId", c.Value("project"))]),
            options: [CliOption.Text("project", "id", "The project of a project section.")],
            details: "The key is <plugin id>/<extension id>/<contribution id> (contextindex ui-contributions list).");
        yield return Send("ui-contributions action", "<key> <action>", "Press a button of a contribution's content.", "POST /api/v1/ui-contributions/actions",
            ["ui-contribution.action"], _ => Base + "/actions", c => new JsonObject
            {
                ["key"] = c.Argument(0, "key"),
                ["actionId"] = c.Argument(1, "action"),
                ["projectId"] = c.Value("project"),
            }, [CliOption.Text("project", "id", "The project of a project section.")],
            details: "Only the buttons the content offers now (contextindex ui-contributions show <key>). A button that generates a file answers with " +
                     "download.url: save the file with contextindex ui-contributions download <url> within 5 minutes.");
        yield return new CliCommand("ui-contributions download", "<link>", "Save the file a plugin's button generated (the download link of an action).",
            CliModes.Remote, [Output], "GET /api/v1/ui-contributions/downloads/{token}", ["ui-contribution.file-downloaded"],
            c => DownloadAsync(c, Base + "/downloads/" + Uri.EscapeDataString(Token(c.Argument(0, "link"))), "download"),
            Details: "The link is download.url of 'ui-contributions action' (or only its last part). It works for 5 minutes and only for the user who " +
                     "pressed the button. Audited with the plugin, the file name, its size and its SHA-256.");
        yield return Get("ui-contributions settings", "<key>", "A plugin's settings section: its fields, options and stored values.",
            "GET /api/v1/ui-contributions/settings", c => RemoteApi.Query(Base + "/settings", [("key", c.Argument(0, "key"))]));
        yield return Send("ui-contributions set", "<key>", "Change a plugin's settings section (only values its form offers).", "PUT /api/v1/ui-contributions/settings",
            ["ui-contribution.settings-changed"], _ => Base + "/settings", c => new JsonObject
            {
                ["key"] = c.Argument(0, "key"),
                ["values"] = TopBarCommands.Values(c.Values("field")),
            },
            [CliOption.Text("field", "name=value[,value...]", "A field and its values (repeatable), e.g. --field period=30d.", true)],
            details: "Fields that are left out keep their values. Settings of the installation need an administrator.");
        yield return Send("ui-contributions hide", "<key>", "Hide a UI contribution for everyone (administrators).", "PUT /api/v1/admin/ui-contributions/hidden",
            ["ui-contribution.visibility-changed"], _ => Admin + "/hidden", c => new JsonObject { ["key"] = c.Argument(0, "key"), ["hidden"] = true });
        yield return Send("ui-contributions unhide", "<key>", "Show a hidden UI contribution again (administrators).", "PUT /api/v1/admin/ui-contributions/hidden",
            ["ui-contribution.visibility-changed"], _ => Admin + "/hidden", c => new JsonObject { ["key"] = c.Argument(0, "key"), ["hidden"] = false });
    }

    /// <summary>The token of a download link: the last part of the path (a whole URL, a path or the token itself).</summary>
    internal static string Token(string link)
    {
        var path = link.Trim();
        var query = path.IndexOfAny(['?', '#']);
        if (query >= 0) path = path[..query];
        return path.TrimEnd('/')[(path.TrimEnd('/').LastIndexOf('/') + 1)..];
    }
}
