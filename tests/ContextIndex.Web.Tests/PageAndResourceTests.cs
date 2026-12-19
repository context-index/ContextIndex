// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using static ContextIndex.Web.Tests.Dom;
using AngleSharp.Dom;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Web.Components.Pages;
using ContextIndex.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

public sealed partial class PageAndResourceTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly string dataDirectory = Path.Combine(Path.GetTempPath(), "ci-web-tests-" + Guid.NewGuid().ToString("N")[..8]);

    public PageAndResourceTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    [Fact]
    public void DevelopersPage_renders_mcp_configurations_for_this_host()
    {
        context.Services.AddSingleton(new ContextIndexOptions());
        context.Services.AddSingleton(new DataPaths(dataDirectory));
        context.ComponentFactories.AddStub<McpCredentialsPanel>();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/developers");

        var cut = context.Render<DevelopersPage>();

        // Local (stdio) is the default transport: CLI location and the Claude Code registration command.
        Assert.Contains("ContextIndex__DataDirectory", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("claude mcp add --transport stdio contextindex", cut.Markup, StringComparison.Ordinal);
        // The tool directory is read from the MCP server's tool type and flags read-only tools.
        Assert.Contains("search_knowledge", One(cut, "[data-testid=tool-directory]").TextContent, StringComparison.Ordinal);
        Assert.NotNull(cut.Nodes.QuerySelector("[data-testid=tools-read-only]"));
        One(cut, "input[type=search]").Input("search_knowledge");
        Assert.Single(All(cut, "[data-testid=tool-directory] li"));
        Assert.Contains("Built in", One(cut, "[data-testid=tool-directory]").TextContent, StringComparison.Ordinal);
        One(cut, "[data-ui-id='developers.tab.api']").Click();
        Assert.Contains("X-Api-Key", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("/openapi/v1.json", cut.Markup, StringComparison.Ordinal);

        // Remote (HTTP): the endpoint of this host and the client configurations.
        One(cut, "[role=tab][id$='-remote']").Click();
        Assert.Contains("http://localhost/mcp", One(cut, "[data-testid=mcp-endpoint]").TextContent, StringComparison.Ordinal);
        Assert.Contains("claude mcp add --transport http contextindex http://localhost/mcp", cut.Markup, StringComparison.Ordinal);
        Assert.True(All(cut, ".ci-codeblock").Count >= 1);
    }

    [Fact]
    public void Built_in_and_active_plugin_tools_share_one_directory_and_search()
    {
        this.context.Services.AddSingleton<ContextIndex.Core.Extensions.IExtensionPointResolver>(new DirectoryToolProvider());
        this.context.Services.AddSingleton(new ContextIndexOptions());
        this.context.Services.AddSingleton(new DataPaths(this.dataDirectory));
        this.context.ComponentFactories.AddStub<McpCredentialsPanel>();
        var cut = this.context.Render<DevelopersPage>();
        var directory = cut.Find("[data-testid=tool-directory]");
        Assert.Contains("search_knowledge", directory.TextContent, StringComparison.Ordinal);
        Assert.Contains("calculator_total", directory.TextContent, StringComparison.Ordinal);
        var search = cut.Find("input[type=search]");
        search.Input("Advanced calculator");
        Assert.Contains("calculator_total", Assert.Single(cut.FindAll(".ci-tool")).TextContent, StringComparison.Ordinal);
        search.Input("Built in");
        Assert.Contains("search_knowledge", directory.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("calculator_total", directory.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("?tab=cli", "cli")]
    [InlineData("#remote-client", "remote")]
    [InlineData("#tools-title", "local")]
    public void Developers_tabs_support_arabic_and_legacy_links(string suffix, string expected)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        this.context.Services.AddSingleton(new ContextIndexOptions());
        this.context.Services.AddSingleton(new DataPaths(this.dataDirectory));
        this.context.ComponentFactories.AddStub<McpCredentialsPanel>();
        this.context.Services.GetRequiredService<NavigationManager>().NavigateTo("/developers" + suffix);
        var cut = this.context.Render<DevelopersPage>();
        Assert.Equal("developers.tab." + expected, cut.Find("[role=tab][tabindex='0']").GetAttribute("data-ui-id"));
        Assert.Equal(4, cut.FindAll("[data-ci-roving-item][role=tab]").Count);
        Assert.Contains("محلي", cut.Find("#developers-local").TextContent, StringComparison.Ordinal);
    }

    /// <summary>The release archive (web/ and cli/ side by side): every local preset calls cli/contextindex with its full path.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DevelopersPage_uses_the_cli_of_the_release_archive(bool windows)
    {
        var root = Path.Combine(dataDirectory, "contextindex 1.0 archive");
        var web = Directory.CreateDirectory(Path.Combine(root, "web")).FullName;
        var cli = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "cli")).FullName, windows ? "contextindex.exe" : "contextindex");
        File.WriteAllText(cli, "");
        context.Services.AddSingleton(new ContextIndexOptions());
        context.Services.AddSingleton(new DataPaths(dataDirectory));
        context.Services.AddSingleton(new CliInstallation(web, windows));
        context.ComponentFactories.AddStub<McpCredentialsPanel>();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/developers");

        var cut = context.Render<DevelopersPage>();

        Assert.Equal(cli, One(cut, "[data-testid=cli-command] code").TextContent);
        Assert.Empty(All(cut, "[data-testid=cli-on-path]"));
        // The PATH hint is still there (typing contextindex in a terminal needs the PATH), with the link to "Installing the CLI".
        Assert.Equal("developers.local.cli-path-hint", One(cut, "[data-testid=cli-path-hint]").GetAttribute("data-ui-id"));
        Assert.Contains("PATH", One(cut, "[data-testid=cli-path-hint]").TextContent, StringComparison.Ordinal);
        Assert.Equal(DocumentationOptions.DefaultBaseUrl + "docs/" + new DocumentationOptions().ResolveVersion() + "/cli/install", One(cut, "[data-testid=cli-install-docs]").GetAttribute("href"));
        // The path contains spaces: quoted in shell commands.
        Assert.Contains(All(cut, ".ci-codeblock code"), c => c.TextContent.EndsWith($"-- \"{cli}\" mcp", StringComparison.Ordinal));
        All(cut, "[role=radio]").First(b => b.TextContent.Trim() == "Codex CLI").Click();
        Assert.StartsWith($"[mcp_servers.contextindex]\ncommand = {DevelopersPage.TomlString(cli)}\n", One(cut, "[data-testid=codex-local-toml] code").TextContent,
            StringComparison.Ordinal);
    }

    /// <summary>No CLI installed with the web host (.NET tool, container wrapper): the commands call contextindex from the PATH and say so.</summary>
    [Fact]
    public void DevelopersPage_falls_back_to_the_cli_on_the_path()
    {
        var web = Directory.CreateDirectory(Path.Combine(dataDirectory, "web")).FullName;
        context.Services.AddSingleton(new ContextIndexOptions());
        context.Services.AddSingleton(new DataPaths(dataDirectory));
        context.Services.AddSingleton(new CliInstallation(web, OperatingSystem.IsWindows()));
        context.ComponentFactories.AddStub<McpCredentialsPanel>();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/developers");

        var cut = context.Render<DevelopersPage>();

        Assert.Equal("contextindex", One(cut, "[data-testid=cli-command] code").TextContent);
        Assert.Contains("PATH", One(cut, "[data-testid=cli-on-path]").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("DEPLOYMENT.md", One(cut, "[data-testid=cli-on-path]").TextContent, StringComparison.Ordinal);
        var docs = One(cut, "[data-testid=cli-install-docs]");
        Assert.Equal(DocumentationOptions.DefaultBaseUrl + "docs/" + new DocumentationOptions().ResolveVersion() + "/cli/install", docs.GetAttribute("href"));
        Assert.Equal("_blank", docs.GetAttribute("target"));
        Assert.Contains(All(cut, ".ci-codeblock code"), c => c.TextContent.EndsWith(" -- contextindex mcp", StringComparison.Ordinal));
    }

    /// <summary>Without a documentation address (ContextIndex:Documentation:BaseUrl empty) the PATH hint has no link.</summary>
    [Fact]
    public void DevelopersPage_cli_path_hint_has_no_link_without_a_documentation_address()
    {
        var web = Directory.CreateDirectory(Path.Combine(dataDirectory, "web")).FullName;
        context.Services.AddSingleton(new ContextIndexOptions { Documentation = new DocumentationOptions { BaseUrl = "" } });
        context.Services.AddSingleton(new DataPaths(dataDirectory));
        context.Services.AddSingleton(new CliInstallation(web, OperatingSystem.IsWindows()));
        context.ComponentFactories.AddStub<McpCredentialsPanel>();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/developers");

        var cut = context.Render<DevelopersPage>();

        Assert.NotNull(cut.Nodes.QuerySelector("[data-testid=cli-on-path]"));
        Assert.Empty(All(cut, "[data-testid=cli-install-docs]"));
    }

    [Theory]
    [InlineData(null, "http://localhost")]
    [InlineData("https://ci.example.com/", "https://ci.example.com")]
    public void DevelopersPage_offers_codex_cli_presets_in_config_toml_format(string? publicBaseUrl, string expectedBase)
    {
        context.Services.AddSingleton(new ContextIndexOptions { PublicBaseUrl = publicBaseUrl });
        context.Services.AddSingleton(new DataPaths(dataDirectory));
        context.ComponentFactories.AddStub<McpCredentialsPanel>();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/developers");
        // The same CLI as the other local presets: the one installed with the web host, otherwise the command on the PATH.
        var cli = CliInstallation.Current.Bundled ?? "contextindex";

        var cut = context.Render<DevelopersPage>();

        // Local (stdio): the server entry of ~/.codex/config.toml with the CLI, "mcp" and the data directory of this installation.
        Codex(cut, local: true).Click();
        Assert.Equal(
            $"[mcp_servers.contextindex]\ncommand = {DevelopersPage.TomlString(cli)}\nargs = [\"mcp\"]\n\n" +
            $"[mcp_servers.contextindex.env]\nContextIndex__DataDirectory = {DevelopersPage.TomlString(dataDirectory)}\n",
            Code(cut, "codex-local-toml"));
        Assert.StartsWith("codex mcp add contextindex --env ContextIndex__DataDirectory=", Code(cut, "codex-local-command"), StringComparison.Ordinal);
        Assert.EndsWith($" -- {cli} mcp", Code(cut, "codex-local-command"), StringComparison.Ordinal);
        Assert.Contains("~/.codex/config.toml", cut.Markup, StringComparison.Ordinal);

        // Remote (streamable HTTP): this host's endpoint, the API key from an environment variable sent as a bearer token (never in the file).
        One(cut, "[role=tab][id$='-remote']").Click();
        Codex(cut, local: false).Click();
        Assert.Equal($"[mcp_servers.contextindex]\nurl = \"{expectedBase}/mcp\"\nbearer_token_env_var = \"CONTEXTINDEX_API_KEY\"\n",
            Code(cut, "codex-remote-toml"));
        Assert.Equal($"codex mcp add contextindex --url {expectedBase}/mcp --bearer-token-env-var CONTEXTINDEX_API_KEY", Code(cut, "codex-remote-command"));
        Assert.DoesNotContain("cix_", Code(cut, "codex-remote-toml"), StringComparison.Ordinal);
        Assert.Contains("CONTEXTINDEX_API_KEY", cut.Markup, StringComparison.Ordinal);

        static IElement Codex(IRenderedComponent<DevelopersPage> cut, bool local)
        {
            var options = All(cut, "[role=radio]").Where(b => b.TextContent.Trim() == "Codex CLI").ToList();
            Assert.NotEmpty(options);
            return local ? options[0] : options[^1];
        }

        static string Code(IRenderedComponent<DevelopersPage> cut, string testId) => One(cut, $"[data-testid={testId}] code").TextContent;
    }

    [Theory]
    [InlineData("contextindex", "\"contextindex\"")]
    [InlineData("/home/dev/.local/share/contextindex", "\"/home/dev/.local/share/contextindex\"")]
    [InlineData(@"C:\Users\Dev\AppData\Local\ContextIndex", @"'C:\Users\Dev\AppData\Local\ContextIndex'")]
    [InlineData(@"C:\Users\O'Brien\ContextIndex", @"""C:\\Users\\O'Brien\\ContextIndex""")]
    [InlineData("say \"hi\"", "\"say \\\"hi\\\"\"")]
    public void Codex_toml_strings_are_valid_toml(string value, string expected) => Assert.Equal(expected, DevelopersPage.TomlString(value));

    [Theory]
    [InlineData(null, "http://localhost")]
    [InlineData("https://ci.example.com/", "https://ci.example.com")]
    public void DevelopersPage_shows_the_api_base_url_and_docs_with_the_key_hint(string? publicBaseUrl, string expectedBase)
    {
        context.Services.AddSingleton(new ContextIndexOptions { PublicBaseUrl = publicBaseUrl });
        context.Services.AddSingleton(new DataPaths(dataDirectory));
        context.ComponentFactories.AddStub<McpCredentialsPanel>();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/developers?tab=api");

        var cut = context.Render<DevelopersPage>();

        // The HTTP API's base URL and the interactive docs of this host (the public URL when configured), each with a copy button.
        var section = One(cut, "[data-testid=http-api]");
        Assert.Equal(expectedBase + "/api/v1", One(cut, "[data-testid=api-endpoint]").TextContent.Trim());
        Assert.Equal(expectedBase + "/api/docs", One(cut, "[data-testid=api-docs-url]").TextContent.Trim());
        Assert.Equal("Copy URL: HTTP API", One(cut, "[data-testid=api-endpoint-copy]").GetAttribute("aria-label"));
        Assert.Equal("Copy URL: Interactive docs", One(cut, "[data-testid=api-docs-copy]").GetAttribute("aria-label"));
        // Requests need an API key (header or bearer), with the way to create one.
        var hint = One(cut, "[data-testid=api-key-hint]").TextContent;
        Assert.Contains("X-Api-Key", hint, StringComparison.Ordinal);
        Assert.Contains("Authorization: Bearer", hint, StringComparison.Ordinal);
        Assert.Equal("/account/api-keys", One(cut, "[data-testid=api-key-link]").GetAttribute("href"));
        Assert.Contains("/openapi/v1.json", section.InnerHtml, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_localization_key_used_by_components_exists_in_every_language()
    {
        var web = Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web");
        var used = Directory.EnumerateFiles(Path.Combine(web, "Components"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
            .SelectMany(f => KeyPattern().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value))
            .Where(k => !k.EndsWith('_'))
            .ToHashSet(StringComparer.Ordinal);
        var english = Keys(Path.Combine(web, "Resources", "SharedResource.resx"));
        var german = Keys(Path.Combine(web, "Resources", "SharedResource.de.resx"));

        Assert.Empty(used.Where(k => !english.ContainsKey(k)).Order());
        foreach (var (key, value) in english)
        {
            if (german.TryGetValue(key, out var text)) Assert.True(PlaceholderCount(value) == PlaceholderCount(text), $"Placeholder mismatch for {key}");
        }
        // Every other UI language (LanguageTests checks values and placeholders in detail): a key a language lacks is pending there
        // (the component shows the English text).
        foreach (var language in UiLanguages.All.Where(l => l.Code != "en"))
        {
            var translated = Keys(Path.Combine(web, "Resources", $"SharedResource.{language.Code}.resx"));
            PendingTranslations.Report($"{language.Code}: keys used by components", used.Where(k => english.ContainsKey(k) && !translated.ContainsKey(k)).Order());
            PendingTranslations.Report($"{language.Code}: SharedResource", english.Keys.Except(translated.Keys).Order());
        }
    }

    /// <summary>Arguments used by a text: placeholders "{1}" and plural arguments "{0, plural, …}".</summary>
    private static int PlaceholderCount(string text) => PlaceholderPattern().Matches(text).Select(m => m.Groups[1].Value).Distinct().Count();

    private static Dictionary<string, string> Keys(string path) =>
        XDocument.Load(path).Root!.Elements("data").ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("value") ?? "", StringComparer.Ordinal);

    [GeneratedRegex("L\\[\"([A-Za-z0-9_]+)\"")]
    private static partial Regex KeyPattern();

    [GeneratedRegex(@"\{(\d+)(?:\}|\s*,\s*plural\s*,)")]
    private static partial Regex PlaceholderPattern();

    public async ValueTask DisposeAsync()
    {
        await context.DisposeAsync();
        try { Directory.Delete(dataDirectory, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
