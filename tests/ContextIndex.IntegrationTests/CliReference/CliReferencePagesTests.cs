// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text;
using System.Text.Json;
using ContextIndex.Cli.Framework;
using ContextIndex.Web;

namespace ContextIndex.IntegrationTests.CliReference;

/// <summary>
/// The CLI reference of the documentation site (docs-site/docs/cli/reference.mdx and its translations) is generated from the command definitions
/// (<see cref="CliCatalog"/>), so it cannot drift from the tool. The English texts of the commands and the page are translated in
/// <c>CliReference/Translations/&lt;code&gt;.json</c> (English text → translation): every text needs a translation in every language (a missing one is
/// pending: the page of the language shows the English text, see <see cref="PendingTranslations"/>), and no translation may be left over.
/// CONTEXTINDEX_UPDATE_CLI_DOCS=1 rewrites the pages.
/// </summary>
public sealed class CliReferencePagesTests
{
    private const string UpdateVariable = "CONTEXTINDEX_UPDATE_CLI_DOCS";

    /// <summary>The fixed texts of the page.</summary>
    public static readonly string[] FixedTexts =
    [
        "CLI reference: every command",
        "Every command of the contextindex command-line tool with its arguments, options, mode, HTTP endpoint and audit entries, generated from the tool itself.",
        "This page is generated from the command definitions of the tool, so it always matches `contextindex --help` and `contextindex <command> --help`. " +
        "How the tool finds the data directory and the database, its exit codes and the two modes: [CLI reference](./index.md) and [Remote mode](./remote-mode.md).",
        "Modes", "Local", "Remote", "Local or remote",
        "**Local**: in this process on the data directory (no server, no API key). **Remote**: a running server's HTTP API (`--server` or `CONTEXTINDEX_SERVER` " +
        "and an API key). Every command also accepts `--json` (JSON output), `--help` and, in local mode, `--data`; remote commands accept `--server` and " +
        "`--api-key-file`; commands that change something accept `--yes` (confirm without asking).",
        "Command", "Summary", "Mode", "HTTP API", "Audited", "Options", "Option", "Description", "(repeatable)", "Arguments", "None",
        "{0} commands in {1} groups.",
    ];

    public static IEnumerable<string> Texts() =>
        FixedTexts.Concat(CliCatalog.All.SelectMany(c => new[] { c.Summary, c.Details }.Concat(c.Options.Select(o => o.Help))))
            .Concat(CliGlobalOptions.All.Select(o => o.Help))
            // The client agent's reference (AgentReferencePagesTests) shares the translation files.
            .Concat(AgentReferencePagesTests.Texts())
            .Where(t => !string.IsNullOrEmpty(t)).Select(t => t!).Distinct(StringComparer.Ordinal);

    private static string TranslationFile(string root, string code) =>
        Path.Combine(root, "tests", "ContextIndex.IntegrationTests", "CliReference", "Translations", code + ".json");

    private static Dictionary<string, string> Translations(string root, string code) =>
        code == UiLanguages.DefaultCode ? Texts().ToDictionary(t => t, t => t, StringComparer.Ordinal)
        : File.Exists(TranslationFile(root, code))
            ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(TranslationFile(root, code))) ?? []
            : [];

    private static string PagePath(string root, string code) => code == UiLanguages.DefaultCode
        ? Path.Combine(root, "docs-site", "docs", "cli", "reference.mdx")
        : Path.Combine(root, "docs-site", "i18n", code, "docusaurus-plugin-content-docs", "current", "cli", "reference.mdx");

    [Fact]
    public void Every_text_of_the_reference_is_translated_in_every_language()
    {
        var root = PluginLoaderTests.FindRepositoryRoot()!;
        var texts = Texts().ToList();
        // For translators: the English texts as a JSON array.
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_DUMP_CLI_TEXTS") is { Length: > 0 } dump)
            File.WriteAllText(dump, JsonSerializer.Serialize(texts, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        var problems = new List<string>();
        var pending = new List<string>();
        foreach (var code in UiLanguages.All.Select(l => l.Code).Where(c => c != UiLanguages.DefaultCode))
        {
            var translations = Translations(root, code);
            // A text without a translation is pending (the page shows the English text); an empty translation is an error.
            pending.AddRange(texts.Where(t => !translations.ContainsKey(t)).Select(t => $"{code}: missing \"{t}\""));
            problems.AddRange(texts.Where(t => translations.TryGetValue(t, out var value) && string.IsNullOrWhiteSpace(value)).Select(t => $"{code}: empty \"{t}\""));
            problems.AddRange(translations.Keys.Where(k => !texts.Contains(k)).Select(k => $"{code}: unused \"{k}\""));
            // Code, options and placeholders stay as they are.
            foreach (var (english, translated) in translations.Where(t => texts.Contains(t.Key)))
                foreach (var token in Tokens(english).Where(token => !translated.Contains(token, StringComparison.Ordinal)))
                    problems.Add($"{code}: \"{english}\" lost {token}");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems.Take(80)) + (problems.Count > 80 ? $"\n... {problems.Count} problems" : ""));
        PendingTranslations.Report("CLI reference texts", pending);
    }

    /// <summary>Inline code, placeholders and options that a translation must keep.</summary>
    private static IEnumerable<string> Tokens(string text)
    {
        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(text, @"`[^`]+`|\{\d\}|--[a-z][a-z0-9-]*"))
            yield return match.Value;
    }

    [Fact]
    public void The_cli_reference_pages_are_generated_from_the_commands()
    {
        var root = PluginLoaderTests.FindRepositoryRoot()!;
        var update = Environment.GetEnvironmentVariable(UpdateVariable) == "1";
        var stale = new List<string>();
        // A page that only English has is pending (the documentation site shows the English page); an existing page must be current
        // (its pending texts are in English).
        var pending = new List<string>();
        foreach (var code in UiLanguages.All.Select(l => l.Code))
        {
            var translations = Translations(root, code);
            var generated = Generate(t => translations.TryGetValue(t, out var value) && value.Length > 0 ? value : t);
            var path = PagePath(root, code);
            var current = File.Exists(path) ? File.ReadAllText(path).ReplaceLineEndings("\n") : null;
            if (current == generated) continue;
            if (update)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, generated);
            }
            else if (current is null && code != UiLanguages.DefaultCode) pending.Add(Path.GetRelativePath(root, path));
            else stale.Add(Path.GetRelativePath(root, path));
        }
        Assert.True(stale.Count == 0, $"Out of date (run with {UpdateVariable}=1): " + string.Join(", ", stale));
        PendingTranslations.Report("CLI reference pages", pending);
        Assert.Contains("'cli/reference'", File.ReadAllText(Path.Combine(root, "docs-site", "sidebars.ts")), StringComparison.Ordinal);
    }

    /// <summary>The Markdown of the reference in one language (<paramref name="t"/> translates an English text).</summary>
    public static string Generate(Func<string, string> t)
    {
        // Sales are closed: the sales commands of the ContextIndex Cloud are not documented (SalesClosedDocs); their texts stay translated.
        var commands = CliCatalog.All.Where(c => !SalesClosedDocs.CliCommands.Contains(c.Name)).ToList();
        var text = new StringBuilder();
        text.Append("---\ntitle: \"").Append(t("CLI reference: every command").Replace("\"", "\\\"", StringComparison.Ordinal)).Append("\"\n");
        text.Append("description: \"").Append(t(FixedTexts[1]).Replace("\"", "\\\"", StringComparison.Ordinal)).Append("\"\n---\n\n");
        text.Append("{/* Generated by CliReferencePagesTests from the command definitions (src/ContextIndex.Cli/Commands). Do not edit. */}\n\n");
        text.Append(Prose(t(FixedTexts[2]))).Append("\n\n");
        text.Append("## ").Append(t("Modes")).Append(" {#modes}\n\n").Append(Prose(t(FixedTexts[7]))).Append("\n\n");
        var groups = commands.GroupBy(c => c.Noun).ToList();
        text.Append(string.Format(CultureInfo.InvariantCulture, t("{0} commands in {1} groups."), commands.Count, groups.Count)).Append("\n\n");
        text.Append("| ").Append(t("Command")).Append(" | ").Append(t("Mode")).Append(" | ").Append(t("Summary")).Append(" |\n|---|---|---|\n");
        foreach (var command in commands)
            text.Append("| [").Append(CodeCell(command.Name)).Append("](#").Append(Anchor(command)).Append(") | ").Append(Mode(command, t)).Append(" | ")
                .Append(Cell(t(command.Summary))).Append(" |\n");
        foreach (var group in groups)
        {
            text.Append("\n## `").Append(group.Key).Append("` {#").Append(group.Key).Append("}\n");
            foreach (var command in group)
            {
                text.Append("\n### `contextindex ").Append(command.Name).Append("` {#").Append(Anchor(command)).Append("}\n\n");
                text.Append(Prose(t(command.Summary))).Append("\n\n");
                if (command.Details is { Length: > 0 } details) text.Append(Prose(t(details))).Append("\n\n");
                text.Append("```text\n").Append(command.Usage).Append("\n```\n\n");
                text.Append("| | |\n|---|---|\n");
                text.Append("| ").Append(t("Mode")).Append(" | ").Append(Mode(command, t)).Append(" |\n");
                text.Append("| ").Append(t("HTTP API")).Append(" | ").Append(command.Api is null ? t("None") : string.Join("<br/>", command.Api.Split(", ").Select(CodeCell)))
                    .Append(" |\n");
                text.Append("| ").Append(t("Audited")).Append(" | ").Append(command.Audit.Count == 0 ? t("None") : string.Join("<br/>", command.Audit.Select(CodeCell)))
                    .Append(" |\n");
                if (command.Options.Count > 0)
                {
                    text.Append("\n| ").Append(t("Option")).Append(" | ").Append(t("Description")).Append(" |\n|---|---|\n");
                    foreach (var option in command.Options)
                        text.Append("| ").Append(CodeCell(option.Usage)).Append(" | ").Append(Cell(t(option.Help))).Append(option.Repeatable ? " " + t("(repeatable)") : "").Append(" |\n");
                }
            }
        }
        return text.ToString();
    }

    private static string Anchor(CliCommand command) => command.Name.Replace(' ', '-');

    private static string Mode(CliCommand command, Func<string, string> t) => command.Modes switch
    {
        CliModes.Local => t("Local"),
        CliModes.Remote => t("Remote"),
        _ => t("Local or remote"),
    };

    /// <summary>Text in a table cell: no pipes or line breaks; MDX-sensitive characters are escaped.</summary>
    private static string Cell(string text) => Prose(text).Replace("|", "\\|", StringComparison.Ordinal).ReplaceLineEndings(" ");

    /// <summary>
    /// Code in a table cell (<c>`--enabled &lt;true\|false&gt;`</c>): a pipe ends the cell even inside a code span in a GFM table, and the rest
    /// (<c>&lt;true</c>) is then read as a JSX tag and breaks the MDX build, so it is escaped (shown as <c>|</c>).
    /// </summary>
    private static string CodeCell(string code) => "`" + code.Replace("|", "\\|", StringComparison.Ordinal) + "`";

    private static string Prose(string text) => OpenApi.ApiReferenceGenerator.Prose(text);

    /// <summary>The code spans of the table rows of a page that contain a pipe without a backslash before it.</summary>
    public static List<string> UnescapedPipesInTableCode(string page) =>
        page.Split('\n').Where(line => line.StartsWith('|'))
            .SelectMany(line => System.Text.RegularExpressions.Regex.Matches(line, "`[^`]*`").Select(m => m.Value))
            .Where(span => System.Text.RegularExpressions.Regex.IsMatch(span, @"(?<!\\)\|"))
            .Distinct(StringComparer.Ordinal).ToList();

    [Fact]
    public void Table_cells_escape_the_pipes_of_their_code()
    {
        var root = PluginLoaderTests.FindRepositoryRoot()!;
        // The commands have options such as --enabled <true|false>; a table cell must not end inside their code.
        Assert.Contains(CliCatalog.All.SelectMany(c => c.Options), o => o.Usage.Contains('|', StringComparison.Ordinal));
        Assert.Equal(["`a|b`"], UnescapedPipesInTableCode("| `a|b` | x |\n| `c\\|d` | `e` |\n`f|g` outside a table"));
        foreach (var code in UiLanguages.All.Select(l => l.Code))
        {
            var translations = Translations(root, code);
            var generated = UnescapedPipesInTableCode(Generate(t => translations.TryGetValue(t, out var value) && value.Length > 0 ? value : t));
            Assert.True(generated.Count == 0, $"{code}: unescaped '|' in table code: {string.Join(", ", generated)}");
            var path = PagePath(root, code);
            if (File.Exists(path))
            {
                var committed = UnescapedPipesInTableCode(File.ReadAllText(path).ReplaceLineEndings("\n"));
                Assert.True(committed.Count == 0, $"{Path.GetRelativePath(root, path)}: unescaped '|' in table code: {string.Join(", ", committed)}");
            }
        }
    }
}
