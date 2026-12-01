// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Projects;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>The Structure section of the project page: sub-projects from build manifests with type badges and dependencies.</summary>
public sealed class ProjectStructureTests(ServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ServerFixture>(fixture, playwright), IClassFixture<ServerFixture>
{
    /// <summary>Screenshots for the report (outside the repository): CONTEXTINDEX_E2E_SCREENSHOTS names the folder.</summary>
    private static async Task ScreenshotAsync(ILocator element, string name)
    {
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        await element.ScreenshotAsync(new() { Path = Path.Combine(folder, name + ".png") });
    }

    private string WriteSolution(string name)
    {
        var root = Path.Combine(Server.Root, "sources", name);
        void Write(string path, string content)
        {
            var full = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }
        Write("Market.slnx", """
            <Solution>
              <Folder Name="/src/">
                <Project Path="src/Market.Web/Market.Web.csproj" />
                <Project Path="src/Market.Worker/Market.Worker.csproj" />
                <Project Path="src/Market.Core/Market.Core.csproj" />
              </Folder>
              <Folder Name="/tests/">
                <Project Path="tests/Market.Tests/Market.Tests.csproj" />
              </Folder>
            </Solution>
            """);
        Write("Directory.Build.props", "<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>\n");
        Write("src/Market.Web/Market.Web.csproj", """<Project Sdk="Microsoft.NET.Sdk.Web"><ItemGroup><ProjectReference Include="..\Market.Core\Market.Core.csproj" /></ItemGroup></Project>""");
        Write("src/Market.Web/Program.cs", "var app = WebApplication.Create(args);\napp.Run();\n");
        Write("src/Market.Worker/Market.Worker.csproj", """<Project Sdk="Microsoft.NET.Sdk.Worker"><ItemGroup><ProjectReference Include="..\Market.Core\Market.Core.csproj" /></ItemGroup></Project>""");
        Write("src/Market.Core/Market.Core.csproj", """<Project Sdk="Microsoft.NET.Sdk" />""");
        Write("src/Market.Core/Listing.cs", "namespace Market.Core;\n\npublic sealed class Listing { }\n");
        Write("tests/Market.Tests/Market.Tests.csproj", """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="xunit.v3" Version="3.1.0" /><ProjectReference Include="..\..\src\Market.Web\Market.Web.csproj" /></ItemGroup></Project>""");
        return root;
    }

    [Fact]
    public async Task The_project_page_shows_the_sub_projects_with_type_badges_and_dependencies()
    {
        var root = WriteSolution("market");
        await Server.CreateProjectAsync("market", "Market", ("repo", root, SourceKind.Code));
        await Server.IndexAndWaitAsync("market");
        await GotoAsync("/projects/market");

        var section = Page.GetByTestId("project-structure");
        await Expect(section.GetByRole(AriaRole.Heading, new() { Name = "Structure" })).ToBeVisibleAsync();
        await Expect(section.GetByTestId("project-structure-summary")).ToHaveTextAsync("4 sub-projects · 2 entry points · 1 test project");
        await Expect(section.GetByTestId("structure-container")).ToContainTextAsync("Market");
        await Expect(section.GetByTestId("structure-container")).ToContainTextAsync("4 members");
        var items = section.GetByTestId("structure-subproject");
        await Expect(items).ToHaveCountAsync(4);
        var web = section.Locator("[data-testid=structure-subproject][data-name='Market.Web']");
        await Expect(web.GetByTestId("structure-type")).ToHaveTextAsync("Web");
        await Expect(web).ToContainTextAsync("net10.0");
        await Expect(web.GetByTestId("structure-depends-on")).ToContainTextAsync("Depends on: Market.Core");
        await Expect(section.Locator("[data-name='Market.Worker']").GetByTestId("structure-type")).ToHaveTextAsync("Worker");
        await Expect(section.Locator("[data-name='Market.Tests']").GetByTestId("structure-type")).ToHaveTextAsync("Tests");
        await Expect(section.Locator("[data-name='Market.Core']").GetByTestId("structure-type")).ToHaveTextAsync("Library");
        await Expect(section.GetByRole(AriaRole.Link, new() { Name = "Architecture map" })).ToHaveAttributeAsync("href", "/graph/architecture?project=market");
        await section.ScrollIntoViewIfNeededAsync();
        await ScreenshotAsync(section, "project-structure-section");

        // Phones: the section fits the viewport.
        await Page.SetViewportSizeAsync(390, 844);
        await Expect(items.First).ToBeVisibleAsync();
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), "The page scrolls horizontally at 390 px.");
        await section.ScrollIntoViewIfNeededAsync();
        await ScreenshotAsync(section, "project-structure-section-phone");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_project_without_build_manifests_says_so()
    {
        var root = Path.Combine(Server.Root, "sources", "notes-only");
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "readme.md"), "# Notes\n\nPlain documentation.\n");
        await Server.CreateProjectAsync("notes-only", "Notes only", ("docs", root, SourceKind.Documentation));
        await Server.IndexAndWaitAsync("notes-only");
        await GotoAsync("/projects/notes-only");
        await Expect(Page.GetByTestId("project-structure-empty")).ToContainTextAsync("No sub-projects found");
        await AssertHealthyAsync();
    }
}
