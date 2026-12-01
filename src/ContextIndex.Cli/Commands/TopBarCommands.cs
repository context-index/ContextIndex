// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// The figures plugins add to the top bar (extension point top-bar-indicators) and the caller's own settings of them, against a running
/// server (its plugins are loaded there).
/// </summary>
public static class TopBarCommands
{
    private const string Base = "api/v1/admin/top-bar";

    public static IEnumerable<CliCommand> All()
    {
        yield return Get("top-bar figures", "", "The figures plugins add to the top bar for you (for example the use of each GPU).", "GET /api/v1/admin/top-bar",
            _ => Base);
        yield return Get("top-bar settings", "<key>", "Your settings of a top-bar contribution: its fields, options and current values.",
            "GET /api/v1/admin/top-bar/settings", c => RemoteApi.Query(Base + "/settings", [("key", c.Argument(0, "key"))]),
            details: "The key is <plugin id>/<extension id> (contextindex top-bar figures).");
        yield return Send("top-bar set", "<key>", "Change your settings of a top-bar contribution (only values its form offers).", "PUT /api/v1/admin/top-bar/settings",
            ["top-bar.settings-changed"], _ => Base + "/settings", c => new JsonObject
            {
                ["key"] = c.Argument(0, "key"),
                ["values"] = Values(c.Values("field")),
            },
            [CliOption.Text("field", "name=value[,value...]", "A field and its values (repeatable), e.g. --field show=selected --field devices=3f9a1c0b7d2e,a0b1c2d3e4f5.", true)],
            details: "Fields that are left out keep their values; an empty value list (--field devices=) clears a multiple choice.");
    }

    internal static JsonObject Values(IReadOnlyList<string> fields)
    {
        var values = new JsonObject();
        foreach (var field in fields)
        {
            var equals = field.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0) throw new CliException($"--field takes name=value[,value...], not '{field}'.");
            values[field[..equals].Trim()] = new JsonArray(field[(equals + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(v => (JsonNode)v).ToArray());
        }
        return values;
    }
}
