// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text;
using System.Text.Json;
using ContextIndex.Agent;
using ContextIndex.Agent.Cli;
using ContextIndex.Web;

namespace ContextIndex.IntegrationTests.CliReference;

/// <summary>
/// The reference of the client agent (docs-site/docs/cli/agent.mdx and its translations) is generated from the agent's command definitions
/// (<see cref="AgentCatalog"/>) and settings (<see cref="AgentSettingKey"/>), so it cannot drift from the executable. Its texts are translated
/// with the CLI reference's (<see cref="CliReferencePagesTests.Texts"/> includes <see cref="Texts"/>, same translation files).
/// CONTEXTINDEX_UPDATE_CLI_DOCS=1 rewrites the pages.
/// </summary>
public sealed class AgentReferencePagesTests
{
    private const string UpdateVariable = "CONTEXTINDEX_UPDATE_CLI_DOCS";

    /// <summary>The fixed texts of the page.</summary>
    public static readonly string[] FixedTexts =
    [
        "Client agent reference: every command",
        "Every command of contextindex-agent, the client agent that syncs folders of a computer to your personal area on a ContextIndex server, generated from the agent itself.",
        "This page is generated from the command definitions of the agent, so it always matches `contextindex-agent --help` and `contextindex-agent <command> --help`. " +
        "The agent runs for one OS user, talks HTTPS to the server's `/api/agent/v1` endpoints with its own device token and uploads only the files the server would index.",
        "{0} commands.",
        "Every command accepts `--json` (JSON output) and `--help`; commands that ask before a destructive action accept `--yes`.",
        "Settings",
        "Settings come from, highest first: the Windows policy (Group Policy or Intune, `HKLM\\SOFTWARE\\Policies\\ContextIndex\\Agent`) and a locked machine " +
        "configuration (`\"locked\": true`), command-line options, environment variables, the user configuration, the machine configuration " +
        "(`agent.json`) and the values of the Windows installer (`SERVER_URL`, `DEVICE_NAME`). Lists such as `extraExcludePatterns` combine every source. " +
        "The server's policy always wins for limits, exclusions and secret scanning.",
        "Setting", "Environment variable",
        "Files", "Machine configuration", "User configuration", "State and device token", "Logs",
        "`CONTEXTINDEX_AGENT_HOME` puts every file below one directory (portable use).",
        "Exit codes",
        "Command", "Summary", "Server API", "Audited on the server", "Option", "Description", "(repeatable)", "None",
    ];

    public static IEnumerable<string> Texts() =>
        FixedTexts.Append(AgentUsage.ExitCodes)
            .Concat(AgentCatalog.All.SelectMany(c => new[] { c.Summary, c.Details }.Concat(c.Options.Select(o => o.Help))))
            .Where(t => !string.IsNullOrEmpty(t)).Select(t => t!).Distinct(StringComparer.Ordinal);

    private static Dictionary<string, string> Translations(string root, string code)
    {
        var file = Path.Combine(root, "tests", "ContextIndex.IntegrationTests", "CliReference", "Translations", code + ".json");
        return code == UiLanguages.DefaultCode || !File.Exists(file) ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file)) ?? [];
    }

    private static string PagePath(string root, string code) => code == UiLanguages.DefaultCode
        ? Path.Combine(root, "docs-site", "docs", "cli", "agent.mdx")
        : Path.Combine(root, "docs-site", "i18n", code, "docusaurus-plugin-content-docs", "current", "cli", "agent.mdx");

    [Fact]
    public void The_agent_reference_pages_are_generated_from_the_commands()
    {
        var root = PluginLoaderTests.FindRepositoryRoot()!;
        var update = Environment.GetEnvironmentVariable(UpdateVariable) == "1";
        var stale = new List<string>();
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
        PendingTranslations.Report("Client agent reference pages", pending);
        Assert.Contains("'cli/agent'", File.ReadAllText(Path.Combine(root, "docs-site", "sidebars.ts")), StringComparison.Ordinal);
        foreach (var code in UiLanguages.All.Select(l => l.Code))
        {
            var translations = Translations(root, code);
            var unescaped = CliReferencePagesTests.UnescapedPipesInTableCode(Generate(t => translations.TryGetValue(t, out var value) && value.Length > 0 ? value : t));
            Assert.True(unescaped.Count == 0, $"{code}: unescaped '|' in table code: {string.Join(", ", unescaped)}");
        }
    }

    [Fact]
    public void Every_agent_command_documents_its_endpoints_and_the_audit_of_its_server_changes()
    {
        foreach (var command in AgentCatalog.All)
        {
            if (command.Api is null) Assert.Empty(command.Audit);
            else Assert.All(command.Audit, a => Assert.StartsWith("agent.", a, StringComparison.Ordinal));
            Assert.Equal(command.Options.Count, command.Options.Select(o => o.Name).Distinct(StringComparer.Ordinal).Count());
        }
        Assert.Equal(AgentCatalog.All.Count, AgentCatalog.All.Select(c => c.Name).Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>The Markdown of the reference in one language (<paramref name="t"/> translates an English text).</summary>
    public static string Generate(Func<string, string> t)
    {
        var commands = AgentCatalog.All;
        var text = new StringBuilder();
        text.Append("---\ntitle: \"").Append(t(FixedTexts[0]).Replace("\"", "\\\"", StringComparison.Ordinal)).Append("\"\n");
        text.Append("description: \"").Append(t(FixedTexts[1]).Replace("\"", "\\\"", StringComparison.Ordinal)).Append("\"\n---\n\n");
        text.Append("{/* Generated by AgentReferencePagesTests from the command definitions (src/ContextIndex.Agent/Cli/AgentCatalog.cs). Do not edit. */}\n\n");
        text.Append(Prose(t(FixedTexts[2]))).Append("\n\n");
        text.Append(string.Format(CultureInfo.InvariantCulture, t("{0} commands."), commands.Count)).Append(' ').Append(Prose(t(FixedTexts[4]))).Append("\n\n");
        text.Append("| ").Append(t("Command")).Append(" | ").Append(t("Summary")).Append(" |\n|---|---|\n");
        foreach (var command in commands)
            text.Append("| [").Append(CodeCell(command.Name)).Append("](#").Append(command.Name).Append(") | ").Append(Cell(t(command.Summary))).Append(" |\n");

        text.Append("\n## ").Append(t("Settings")).Append(" {#settings}\n\n").Append(Prose(t(FixedTexts[6]))).Append("\n\n");
        text.Append("| ").Append(t("Setting")).Append(" | ").Append(t("Environment variable")).Append(" | ").Append(t("Option")).Append(" |\n|---|---|---|\n");
        foreach (var key in AgentSettingKey.All)
            text.Append("| ").Append(CodeCell(key.Name)).Append(" | ").Append(CodeCell(key.Variable)).Append(" | ")
                .Append(key.Option is null ? t("None") : CodeCell("--" + key.Option)).Append(" |\n");

        text.Append("\n## ").Append(t("Files")).Append(" {#files}\n\n");
        text.Append("| | Windows | macOS | Linux |\n|---|---|---|---|\n");
        text.Append("| ").Append(t("Machine configuration")).Append(" | `%ProgramData%\\ContextIndex Agent\\agent.json` | `/Library/Application Support/ContextIndex Agent/agent.json` | `/etc/contextindex-agent/agent.json` |\n");
        text.Append("| ").Append(t("User configuration")).Append(" | `%APPDATA%\\ContextIndex Agent\\agent.json` | `~/Library/Application Support/ContextIndex Agent/agent.json` | `$XDG_CONFIG_HOME/contextindex-agent/agent.json` |\n");
        text.Append("| ").Append(t("State and device token")).Append(" | `%LOCALAPPDATA%\\ContextIndex Agent` | `~/Library/Application Support/ContextIndex Agent` | `$XDG_STATE_HOME/contextindex-agent` |\n");
        text.Append("| ").Append(t("Logs")).Append(" | `%LOCALAPPDATA%\\ContextIndex Agent\\logs` | `~/Library/Logs/ContextIndex Agent` | `$XDG_STATE_HOME/contextindex-agent/logs` |\n\n");
        text.Append(Prose(t(FixedTexts[14]))).Append("\n\n");

        text.Append("## ").Append(t("Exit codes")).Append(" {#exit-codes}\n\n").Append(Prose(t(AgentUsage.ExitCodes))).Append('\n');

        foreach (var command in commands)
        {
            text.Append("\n## `contextindex-agent ").Append(command.Name).Append("` {#").Append(command.Name).Append("}\n\n");
            text.Append(Prose(t(command.Summary))).Append("\n\n");
            if (command.Details is { Length: > 0 } details) text.Append(Prose(t(details))).Append("\n\n");
            text.Append("```text\n").Append(command.Usage).Append("\n```\n\n");
            text.Append("| | |\n|---|---|\n");
            text.Append("| ").Append(t("Server API")).Append(" | ").Append(command.Api is null ? t("None") : string.Join("<br/>", command.Api.Split(", ").Select(CodeCell)))
                .Append(" |\n");
            text.Append("| ").Append(t("Audited on the server")).Append(" | ").Append(command.Audit.Count == 0 ? t("None") : string.Join("<br/>", command.Audit.Select(CodeCell)))
                .Append(" |\n");
            if (command.Options.Count > 0)
            {
                text.Append("\n| ").Append(t("Option")).Append(" | ").Append(t("Description")).Append(" |\n|---|---|\n");
                foreach (var option in command.Options)
                    text.Append("| ").Append(CodeCell(option.Usage)).Append(" | ").Append(Cell(t(option.Help))).Append(option.Repeatable ? " " + t("(repeatable)") : "").Append(" |\n");
            }
        }
        return text.ToString();
    }

    private static string Cell(string text) => Prose(text).Replace("|", "\\|", StringComparison.Ordinal).ReplaceLineEndings(" ");

    private static string CodeCell(string code) => "`" + code.Replace("|", "\\|", StringComparison.Ordinal) + "`";

    private static string Prose(string text) => OpenApi.ApiReferenceGenerator.Prose(text);
}
