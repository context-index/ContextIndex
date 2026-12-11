// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ContextIndex.Core.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Tests;

/// <summary>
/// German UI completeness: service messages have English and German resources and are translated in the UI culture, and
/// the markup of the components contains no hard-coded English text (outside a short allow-list of product names).
/// </summary>
public sealed partial class LocalizationTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    /// <summary>Text that is the same in every language (product and protocol names, language names in their own language).</summary>
    private static readonly HashSet<string> AllowedText = new(StringComparer.Ordinal)
    {
        "ContextIndex", "English", "Deutsch", "SHA-256", "Git", "OpenAPI (JSON)", "MCP", "API", "OAuth", "OIDC", "Mermaid", "JSON", "SQLite", "PostgreSQL",
    };

    private static string WebRoot => Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web");

    private static Dictionary<string, string> Keys(string file) =>
        XDocument.Load(Path.Combine(WebRoot, "Resources", file)).Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("value") ?? "", StringComparer.Ordinal);

    [Fact]
    public void Every_service_message_has_an_english_and_a_german_resource_with_the_same_placeholders()
    {
        var english = Keys("SharedResource.resx");
        var german = Keys("SharedResource.de.resx");
        Assert.NotEmpty(ServiceMessages.All);
        var pending = new List<string>();
        foreach (var (code, template) in ServiceMessages.All)
        {
            var key = ServiceMessageLocalizer.ResourcePrefix + code;
            Assert.True(english.TryGetValue(key, out var en), $"Missing English resource {key}");
            // The English resource is the service's text itself, so English UIs show exactly what the API returns.
            Assert.Equal(template, en);
            // Without a German resource the message is pending: the German UI shows the English text until it is translated.
            if (!german.TryGetValue(key, out var de))
            {
                pending.Add(key);
                continue;
            }
            Assert.Equal(Placeholders(template), Placeholders(de));
            Assert.NotEqual(en, de);
        }
        PendingTranslations.Report("de: service messages", pending);
        Assert.Empty(english.Keys.Where(k => k.StartsWith(ServiceMessageLocalizer.ResourcePrefix, StringComparison.Ordinal))
            .Except(ServiceMessages.All.Select(m => ServiceMessageLocalizer.ResourcePrefix + m.Code)));
    }

    [Fact]
    public void Service_messages_are_shown_in_the_ui_culture()
    {
        var localizer = context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
            Assert.Equal("Ein Projekt mit der ID 'shop' existiert bereits.",
                localizer.Localize(ServiceMessages.Format(ServiceMessages.ProjectIdExists, "shop")));
            Assert.Equal("Ein Name mit 1–120 Zeichen ist erforderlich.", localizer.Localize(ServiceMessages.ProjectNameRequired));
            Assert.Equal("'Orders' passt auf 3 Entitäten. Verwende einen der Schlüssel.",
                localizer.Localize(ServiceMessages.Format(ServiceMessages.EntityAmbiguous, "Orders", 3)));
            Assert.Contains("'main', 'feat'", localizer.Localize(ServiceMessages.Format(ServiceMessages.WorktreeMixingBlocked, "'main', 'feat'", "main, feature")));
            // Database messages, including one nested in another (a connector problem inside a migration blocker).
            Assert.Equal("Die Prüfung ist fehlgeschlagen: x", localizer.Localize(ServiceMessages.Format(ServiceMessages.JobValidationFailed, "x")));
            Assert.Equal("PostgreSQL-Server: 'ci' kann keine Datenbanken anlegen. Erteile das Recht mit: ALTER ROLE ci CREATEDB;",
                localizer.Localize(ServiceMessages.Format(ServiceMessages.StoragePostgresProblem,
                    ServiceMessages.Format(ServiceMessages.PgNoCreateDb, "ci", "ci"))));
            // Messages without a template stay as they are.
            Assert.Equal("Something technical happened.", localizer.Localize("Something technical happened."));

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
            Assert.Equal("A project with id 'shop' already exists.", localizer.Localize(ServiceMessages.Format(ServiceMessages.ProjectIdExists, "shop")));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void Every_template_is_recognised_with_its_arguments()
    {
        foreach (var (code, template) in ServiceMessages.All)
        {
            var arguments = Enumerable.Range(0, Placeholders(template).Count).Select(i => (object)$"arg{i} x").ToArray();
            var match = ServiceMessageLocalizer.Match(ServiceMessages.Format(template, arguments));
            Assert.True(match is not null, code);
            Assert.Equal(code, match.Value.Code);
            Assert.Equal(arguments.Select(a => (string)a), match.Value.Arguments);
        }
    }

    [Fact]
    public void Component_markup_contains_no_hard_coded_english_text()
    {
        var findings = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(WebRoot, "Components"), "*.razor", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            // Only markup: code blocks, comments and Razor comments are not shown to users.
            var codeStart = text.IndexOf("\n@code", StringComparison.Ordinal);
            if (codeStart >= 0) text = text[..codeStart];
            text = RazorComment().Replace(text, "");
            text = HtmlComment().Replace(text, "");
            var name = Path.GetRelativePath(WebRoot, file);
            foreach (Match node in TextNode().Matches(text))
            {
                var value = node.Groups[1].Value.Trim();
                if (value.Length == 0 || AllowedText.Contains(value) || !Word().IsMatch(value)) continue;
                findings.Add($"{name}: text '{value}'");
            }
            // English words in C# string literals of markup expressions, e.g. @(x ? $"· {n} embeddings" : "").
            foreach (Match literal in ExpressionLiteral().Matches(text))
            {
                var value = literal.Groups[1].Value;
                // Prose: whitespace-separated and at least one plain word (CSS classes, URLs, ids and flags are not prose).
                var tokens = Interpolation().Replace(value, "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (value.Contains(' ', StringComparison.Ordinal) && tokens.Any(t => ProseWord().IsMatch(t)) && !AllowedText.Contains(value.Trim()))
                    findings.Add($"{name}: literal \"{value}\"");
            }
        }
        Assert.True(findings.Count == 0, "Hard-coded English UI text (use L[\"…\"]):\n" + string.Join("\n", findings));
    }

    private static List<string> Placeholders(string text) => PlaceholderPattern().Matches(text).Select(m => m.Value).Distinct().Order(StringComparer.Ordinal).ToList();

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex PlaceholderPattern();

    [GeneratedRegex(@"@\*.*?\*@", RegexOptions.Singleline)]
    private static partial Regex RazorComment();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex HtmlComment();

    /// <summary>Text between tags that is not a Razor expression.</summary>
    [GeneratedRegex(@">([^<>@{}()=;""]+)<")]
    private static partial Regex TextNode();

    /// <summary>A string literal after <c>?</c> or <c>:</c> in a markup expression (ternaries render text).</summary>
    [GeneratedRegex(@"[?:]\s*\$?""([^""\r\n]*)""")]
    private static partial Regex ExpressionLiteral();

    [GeneratedRegex(@"^[A-Za-z][a-z]{3,}[.,!?]?$")]
    private static partial Regex ProseWord();

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex Interpolation();

    /// <summary>A natural-language word: three or more letters with a lowercase part.</summary>
    [GeneratedRegex(@"\b[A-Za-z]?[a-z]{2,}\b")]
    private static partial Regex Word();

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
