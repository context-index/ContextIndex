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
        Assert.Contains("X-Api-Key", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("/openapi/v1.json", cut.Markup, StringComparison.Ordinal);

        // Remote (HTTP): the endpoint of this host and the client configurations.
        One(cut, "[role=tab][id$='-remote']").Click();
        Assert.Contains("http://localhost/mcp", One(cut, "[data-testid=mcp-endpoint]").TextContent, StringComparison.Ordinal);
        Assert.Contains("claude mcp add --transport http contextindex http://localhost/mcp", cut.Markup, StringComparison.Ordinal);
        Assert.True(All(cut, ".ci-codeblock").Count >= 3);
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
        Assert.Empty(used.Where(k => !german.ContainsKey(k)).Order());
        Assert.Empty(english.Keys.Except(german.Keys).Order());
        foreach (var (key, value) in english)
        {
            Assert.True(PlaceholderCount(value) == PlaceholderCount(german[key]), $"Placeholder mismatch for {key}");
        }
        // Every other UI language (LanguageTests checks values and placeholders in detail).
        foreach (var language in UiLanguages.All.Where(l => l.Code is not ("en" or "de")))
        {
            var translated = Keys(Path.Combine(web, "Resources", $"SharedResource.{language.Code}.resx"));
            Assert.Empty(used.Where(k => !translated.ContainsKey(k)).Order());
            Assert.Empty(english.Keys.Except(translated.Keys).Order());
        }
    }

    private static int PlaceholderCount(string text) => PlaceholderPattern().Matches(text).Select(m => m.Value).Distinct().Count();

    private static Dictionary<string, string> Keys(string path) =>
        XDocument.Load(path).Root!.Elements("data").ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("value") ?? "", StringComparer.Ordinal);

    [GeneratedRegex("L\\[\"([A-Za-z0-9_]+)\"")]
    private static partial Regex KeyPattern();

    [GeneratedRegex("\\{\\d+\\}")]
    private static partial Regex PlaceholderPattern();

    public async ValueTask DisposeAsync()
    {
        await context.DisposeAsync();
        try { Directory.Delete(dataDirectory, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
