// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// The free-licence declaration on the command line (owner answer 22, 2026-12-12): before the tool requests a free licence - <c>cloud
/// free-license</c>, <c>cloud free-plugin-license</c>, or the install of a free plugin, which requests one - the declaration must be stored for
/// the current licence terms. <c>--use person-private|person-project|organisation</c> makes it without a question; otherwise the two questions are
/// asked on the terminal; without a terminal the command stops with a message and exit code 2 and no licence request is sent. The declaration
/// is only recorded with the free licences; it changes nothing they allow.
/// </summary>
public static class FreeLicenseStatement
{
    private const string Path = "api/v1/admin/cloud/free-license-declaration";

    /// <summary>The <c>--use</c> option of the commands that lead to a free licence.</summary>
    public static CliOption Option { get; } = CliOption.Text("use", "person-private|person-project|organisation",
        "Who uses ContextIndex (the free-licence declaration, required once per licence-terms version before a free licence is requested): a private person " +
        "for private purposes, a private person for a project (work, client or business), or a company or organisation. Without it the tool asks on the terminal.");

    public const string Details = "Before ContextIndex requests a free licence, it needs to know who uses it: a private person (for private purposes or for a project) or a " +
                                  "company or organisation. It is asked once per licence-terms version, only recorded with the free licences and changes nothing they allow. " +
                                  "Without a terminal, pass --use; otherwise the command stops (exit code 2) and no licence is requested.";

    private static readonly string[] Uses = ["person-private", "person-project", "organisation"];

    /// <summary>
    /// Makes sure the declaration is stored for the current licence terms: <c>--use</c> stores it (also to change it), else the questions are
    /// asked when none is stored (or the licence terms changed). Nothing happens while the ContextIndex Cloud is switched off.
    /// </summary>
    public static async Task EnsureAsync(CliContext c)
    {
        var given = c.Value("use")?.Trim().ToLowerInvariant();
        if (given is not null && !Uses.Contains(given))
            throw new CliException("--use must be person-private, person-project or organisation.");
        var view = await c.Remote.GetAsync(Path);
        if (view?["enabled"]?.GetValue<bool>() != true) return;
        var required = view["required"]?.GetValue<bool>() == true;
        var stored = view["use"]?.GetValue<string>();
        if (given is null && !required) return;
        if (given is not null && !required && given == stored) return;
        var terms = view["currentTermsVersion"]?.GetValue<string>();
        var use = given ?? Ask(c, terms, stored);
        await c.Remote.SendAsync(HttpMethod.Put, Path, new JsonObject { ["use"] = use, ["termsVersion"] = terms });
        if (!c.Json) c.Error.WriteLine($"Free-licence declaration saved: {use}" + (terms is null ? "." : $" (licence terms {terms})."));
    }

    /// <summary>
    /// After an install: the plugins whose free licence was not requested because no declaration is stored (<c>freeLicense</c> =
    /// <c>statement-required</c>). The declaration is made (<c>--use</c> or the questions) and their licences are requested; without a terminal
    /// the command stops with exit code 2.
    /// </summary>
    public static async Task AfterInstallAsync(CliContext c, JsonNode? result)
    {
        var pending = Pending(result).Distinct(StringComparer.Ordinal).ToList();
        if (pending.Count == 0) return;
        if (c.Value("use") is null && c.InputRedirected)
            throw new CliException($"Installed, but the free licence of {string.Join(", ", pending)} was not requested: no free-licence declaration is stored for the current licence terms. " +
                                   "Repeat with --use person-private, person-project or organisation, or run 'contextindex cloud free-plugin-license <plugin-id> --use ...' " +
                                   "(no terminal to ask on). Nothing was sent to the ContextIndex Cloud.");
        await EnsureAsync(c);
        foreach (var pluginId in pending)
        {
            var licence = await c.Remote.SendAsync(HttpMethod.Post, $"api/v1/admin/cloud/free-plugin-licenses/{E(pluginId)}", null);
            if (c.Json) c.PrintNode(licence);
            else c.Line($"Free licence of {pluginId}: {licence?["licenseId"]?.GetValue<string>() ?? "requested"}.");
        }
    }

    /// <summary>
    /// A command that installs plugins (a free one requests its free licence): <c>--use</c> stores the declaration first; afterwards
    /// <see cref="AfterInstallAsync"/> asks for it when the server held a free licence back.
    /// </summary>
    public static CliCommand Install(string name, string arguments, string summary, string api, string[] audit, Func<CliContext, string> path,
        Func<CliContext, JsonNode?>? body = null, IReadOnlyList<CliOption>? options = null, string[]? columns = null, string? details = null) =>
        new(name, arguments, summary, CliModes.Remote, [.. options ?? [], Option], api, audit, async c =>
        {
            var content = body?.Invoke(c);
            if (c.Has("use")) await EnsureAsync(c);
            var result = await c.Remote.SendAsync(Method(api), path(c), content);
            c.PrintNode(result, columns ?? []);
            await AfterInstallAsync(c, result);
            return 0;
        }, Details: details ?? Details);

    /// <summary>
    /// The plugin ids of install results with <c>freeLicense</c> = <c>statement-required</c>, at any depth (an install result, an array of them,
    /// or results nested in objects and arrays such as the <c>items</c> of <c>plugins host-version-update</c>).
    /// </summary>
    public static IEnumerable<string> Pending(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject item when item["freeLicense"] is JsonValue free && free.GetValueKind() == System.Text.Json.JsonValueKind.String
                                      && free.GetValue<string>() == "statement-required"
                                      && item["pluginId"] is JsonValue plugin && plugin.GetValueKind() == System.Text.Json.JsonValueKind.String
                                      && plugin.GetValue<string>() is { Length: > 0 } id:
                yield return id;
                break;
            case JsonObject item:
                foreach (var (_, value) in item)
                    foreach (var found in Pending(value)) yield return found;
                break;
            case JsonArray array:
                foreach (var entry in array)
                    foreach (var found in Pending(entry)) yield return found;
                break;
        }
    }

    /// <summary>The two questions on the terminal (on standard error, like the confirmations); empty input or end of input cancels.</summary>
    private static string Ask(CliContext c, string? terms, string? stored)
    {
        if (c.InputRedirected)
            throw new CliException("No free-licence declaration is stored" + (stored is null ? "" : $" for the current licence terms {terms}") +
                                   ". Repeat with --use person-private, person-project or organisation (no terminal to ask on). Nothing was sent to the ContextIndex Cloud.");
        c.Error.WriteLine("Before ContextIndex requests a free licence, state who uses it" + (terms is null ? "" : $" (licence terms {terms})") + ".");
        c.Error.WriteLine("It is only recorded with the free licences and changes nothing they allow.");
        var who = Choose(c, "Who uses ContextIndex?", ["A private person", "A company or organisation"]);
        if (who == 2) return "organisation";
        return Choose(c, "As a private person, I use it", ["For private purposes", "For a project (work, a client or a business)"]) == 1 ? "person-private" : "person-project";
    }

    private static int Choose(CliContext c, string question, string[] answers)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            c.Error.WriteLine(question);
            for (var i = 0; i < answers.Length; i++) c.Error.WriteLine($"  {i + 1}) {answers[i]}");
            c.Error.Write($"Choose 1-{answers.Length}: ");
            var answer = c.In.ReadLine()?.Trim();
            if (string.IsNullOrEmpty(answer)) throw new CliException("Cancelled. No licence was requested.", CliExitCodes.Negative);
            if (int.TryParse(answer, out var chosen) && chosen >= 1 && chosen <= answers.Length) return chosen;
        }
        throw new CliException("No valid answer. No licence was requested.", CliExitCodes.Negative);
    }
}
