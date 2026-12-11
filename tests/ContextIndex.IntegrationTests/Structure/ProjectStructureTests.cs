// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using ContextIndex.Analyzers;
using ContextIndex.Analyzers.Manifests;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.IntegrationTests.Mcp;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Tools;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Modules.Knowledge.Projects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Client;

namespace ContextIndex.IntegrationTests.Structure;

/// <summary>A .NET solution with five projects ("advanced-calculator"), an npm workspace ("storefront") and a reader who may only read advanced-calculator.</summary>
public sealed class ProjectStructureFixture : IAsyncLifetime
{
    public ChatTestFactory Factory { get; } = new();
    public string AdminKey { get; private set; } = "";
    public string ReaderKey { get; private set; } = "";
    public string ReaderId { get; private set; } = "";

    public static readonly IReadOnlyDictionary<string, string> AdvancedCalculator = new Dictionary<string, string>
    {
        ["AdvancedCalculator.sln"] = """
            Microsoft Visual Studio Solution File, Format Version 12.00
            Project("{2150E333-8FDC-42A3-9474-1A3956D46DE8}") = "src", "src", "{A0000000-0000-0000-0000-000000000001}"
            EndProject
            Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "AdvancedCalculator.Web", "src\AdvancedCalculator.Web\AdvancedCalculator.Web.csproj", "{B0000000-0000-0000-0000-000000000001}"
            EndProject
            Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "AdvancedCalculator.Worker", "src\AdvancedCalculator.Worker\AdvancedCalculator.Worker.csproj", "{B0000000-0000-0000-0000-000000000002}"
            EndProject
            Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "AdvancedCalculator.Core", "src\AdvancedCalculator.Core\AdvancedCalculator.Core.csproj", "{B0000000-0000-0000-0000-000000000003}"
            EndProject
            Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "AdvancedCalculator.Data", "src\AdvancedCalculator.Data\AdvancedCalculator.Data.csproj", "{B0000000-0000-0000-0000-000000000004}"
            EndProject
            Project("{2150E333-8FDC-42A3-9474-1A3956D46DE8}") = "tests", "tests", "{A0000000-0000-0000-0000-000000000002}"
            EndProject
            Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "AdvancedCalculator.Tests", "tests\AdvancedCalculator.Tests\AdvancedCalculator.Tests.csproj", "{B0000000-0000-0000-0000-000000000005}"
            EndProject
            Global
                GlobalSection(NestedProjects) = preSolution
                    {B0000000-0000-0000-0000-000000000001} = {A0000000-0000-0000-0000-000000000001}
                    {B0000000-0000-0000-0000-000000000002} = {A0000000-0000-0000-0000-000000000001}
                    {B0000000-0000-0000-0000-000000000003} = {A0000000-0000-0000-0000-000000000001}
                    {B0000000-0000-0000-0000-000000000004} = {A0000000-0000-0000-0000-000000000001}
                    {B0000000-0000-0000-0000-000000000005} = {A0000000-0000-0000-0000-000000000002}
                EndGlobalSection
            EndGlobal
            """,
        ["Directory.Build.props"] = "<Project>\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n",
        ["Directory.Packages.props"] = """
            <Project>
              <ItemGroup>
                <PackageVersion Include="Microsoft.EntityFrameworkCore.Sqlite" Version="10.0.1" />
                <PackageVersion Include="Microsoft.NET.Test.Sdk" Version="18.0.0" />
                <PackageVersion Include="xunit.v3" Version="3.1.0" />
              </ItemGroup>
            </Project>
            """,
        ["nuget.config"] = """
            <configuration>
              <packageSourceCredentials>
                <private><add key="ClearTextPassword" value="NUGET-CANARY-PASSWORD" /></private>
              </packageSourceCredentials>
            </configuration>
            """,
        ["src/AdvancedCalculator.Web/AdvancedCalculator.Web.csproj"] = """
            <Project Sdk="Microsoft.NET.Sdk.Web">
              <ItemGroup>
                <ProjectReference Include="..\AdvancedCalculator.Core\AdvancedCalculator.Core.csproj" />
                <ProjectReference Include="..\AdvancedCalculator.Data\AdvancedCalculator.Data.csproj" />
              </ItemGroup>
            </Project>
            """,
        ["src/AdvancedCalculator.Web/Program.cs"] = "var builder = WebApplication.CreateBuilder(args);\nbuilder.Build().Run();\n",
        ["src/AdvancedCalculator.Web/ListingsController.cs"] = "namespace AdvancedCalculator.Web;\n\npublic sealed class ListingsController { }\n",
        ["src/AdvancedCalculator.Worker/AdvancedCalculator.Worker.csproj"] = """
            <Project Sdk="Microsoft.NET.Sdk.Worker">
              <ItemGroup><ProjectReference Include="..\AdvancedCalculator.Core\AdvancedCalculator.Core.csproj" /></ItemGroup>
            </Project>
            """,
        ["src/AdvancedCalculator.Worker/ExpiryWorker.cs"] = "namespace AdvancedCalculator.Worker;\n\npublic sealed class ExpiryWorker { }\n",
        ["src/AdvancedCalculator.Core/AdvancedCalculator.Core.csproj"] = "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>\n",
        ["src/AdvancedCalculator.Core/Listing.cs"] = "namespace AdvancedCalculator.Core;\n\npublic sealed class Listing { }\n",
        ["src/AdvancedCalculator.Core/Seller.cs"] = "namespace AdvancedCalculator.Core;\n\npublic sealed class Seller { }\n",
        ["src/AdvancedCalculator.Data/AdvancedCalculator.Data.csproj"] = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <ProjectReference Include="..\AdvancedCalculator.Core\AdvancedCalculator.Core.csproj" />
                <PackageReference Include="Microsoft.EntityFrameworkCore.Sqlite" />
              </ItemGroup>
            </Project>
            """,
        ["src/AdvancedCalculator.Data/ListingStore.cs"] = "namespace AdvancedCalculator.Data;\n\npublic sealed class ListingStore { }\n",
        ["tests/AdvancedCalculator.Tests/AdvancedCalculator.Tests.csproj"] = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="Microsoft.NET.Test.Sdk" />
                <PackageReference Include="xunit.v3" />
                <ProjectReference Include="..\..\src\AdvancedCalculator.Web\AdvancedCalculator.Web.csproj" />
                <ProjectReference Include="..\..\src\AdvancedCalculator.Core\AdvancedCalculator.Core.csproj" />
              </ItemGroup>
            </Project>
            """,
        ["tests/AdvancedCalculator.Tests/ListingTests.cs"] = "namespace AdvancedCalculator.Tests;\n\npublic sealed class ListingTests { }\n",
        ["README.md"] = "# Advanced Calculator\n\nA marketplace.\n",
    };

    /// <summary>A pnpm workspace whose members live in packages/*, with a Melos (Dart) package there as well.</summary>
    public static readonly IReadOnlyDictionary<string, string> Monorepo = new Dictionary<string, string>
    {
        ["package.json"] = """{ "name": "mono", "private": true }""",
        ["pnpm-workspace.yaml"] = "packages:\n  - 'packages/*'\n",
        ["packages/foo/package.json"] = """{ "name": "@mono/foo", "version": "1.0.0", "dependencies": { "@mono/bar": "workspace:*" } }""",
        ["packages/foo/src/index.ts"] = "export function fooGreeting(): string { return 'foo'; }\n",
        ["packages/bar/package.json"] = """{ "name": "@mono/bar", "version": "1.0.0" }""",
        ["packages/bar/src/bar.ts"] = "export const barValue = 42;\n",
        ["melos.yaml"] = "name: mono_dart\npackages:\n  - packages/**\n",
        ["packages/shop_core/pubspec.yaml"] = "name: shop_core\nversion: 1.0.0\n",
        ["packages/shop_core/lib/order.dart"] = "class Order {}\n",
    };

    /// <summary>A .NET Framework project with the legacy NuGet packages folder (packages.config restore).</summary>
    public static readonly IReadOnlyDictionary<string, string> LegacyDotNet = new Dictionary<string, string>
    {
        ["src/Legacy.Web/Legacy.Web.csproj"] = "<Project ToolsVersion=\"15.0\">\n</Project>\n",
        ["src/Legacy.Web/HomeController.cs"] = "namespace Legacy.Web;\n\npublic sealed class HomeController { }\n",
        ["src/Legacy.Web/packages.config"] = "<packages>\n  <package id=\"Newtonsoft.Json\" version=\"13.0.1\" />\n</packages>\n",
        ["packages/repositories.config"] = "<repositories />\n",
        ["packages/Newtonsoft.Json.13.0.1/lib/net45/readme.txt"] = "Json.NET NuGet package readme\n",
        ["packages/Newtonsoft.Json.13.0.1/build/Newtonsoft.Json.targets"] = "<Project>\n</Project>\n",
        ["packages/jQuery.3.7.1/Content/Scripts/jquery-3.7.1.js"] = "/*! jQuery v3.7.1 */ function jQueryPackaged() {}\n",
    };

    public async ValueTask InitializeAsync()
    {
        var adminId = await Factory.EnsureAdminAsync();
        await Factory.UseHashEmbeddingsAsync();
        await Factory.CreateIndexedProjectAsync("advanced-calculator", AdvancedCalculator);
        await Factory.CreateIndexedProjectAsync("storefront", new Dictionary<string, string>
        {
            ["package.json"] = """{ "name": "storefront", "private": true, "workspaces": ["apps/*", "libs/*"] }""",
            ["apps/web/package.json"] = """{ "name": "@storefront/web", "dependencies": { "@storefront/ui": "workspace:*", "next": "15.0.0" } }""",
            ["libs/ui/package.json"] = """{ "name": "@storefront/ui" }""",
            ["libs/ui/button.ts"] = "export function button(): string { return 'b'; }\n",
        });
        await Factory.CreateIndexedProjectAsync("monorepo", Monorepo);
        await Factory.CreateIndexedProjectAsync("legacy-dotnet", LegacyDotNet);
        ReaderId = await Factory.CreateUserAsync("structure-reader", Roles.Reader);
        await Factory.GrantAsync("advanced-calculator", PrincipalType.User, ReaderId, AccessLevel.Read);
        AdminKey = await Factory.CreateKeyAsync(adminId);
        ReaderKey = await Factory.CreateKeyAsync(ReaderId);
        await Factory.ConfigureChatAsync();
    }

    public async Task<McpClient> ConnectAsync(string apiKey)
    {
        return await Mcp.McpTestSupport.ConnectHttpAsync(Factory.CreateClient(), new Dictionary<string, string> { ["X-Api-Key"] = apiKey }, "contextindex-test");
    }

    public Task<AccessScope> ScopeAsync(string userId) => new ChatFixtureScopes(Factory).ScopeAsync(userId);

    public async ValueTask DisposeAsync() => await Factory.DisposeAsync();
}

/// <summary>
/// Build manifests end to end: indexing a solution of five projects, the MCP tool <c>get_project_structure</c> (and the sub-project summary of
/// <c>get_project_information</c>) with per-project authorization, and the chat's structure tool for "does X have sub-projects?".
/// </summary>
public sealed class ProjectStructureTests(ProjectStructureFixture fixture) : IClassFixture<ProjectStructureFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly string[] Projects = ["AdvancedCalculator.Web", "AdvancedCalculator.Worker", "AdvancedCalculator.Core", "AdvancedCalculator.Data", "AdvancedCalculator.Tests"];

    [Fact]
    public async Task Indexing_extracts_the_solution_projects_and_their_references_but_never_nuget_config()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var reader = scope.ServiceProvider.GetRequiredService<IKnowledgeIndexReader>();
        var documents = await reader.ListDocumentsAsync(new DocumentListQuery { ProjectIds = ["advanced-calculator"], Limit = 1000 }, Ct);
        Assert.Equal("solution", Assert.Single(documents, d => d.Path == "AdvancedCalculator.sln").Kind);
        Assert.Equal("msbuild", Assert.Single(documents, d => d.Path == "src/AdvancedCalculator.Web/AdvancedCalculator.Web.csproj").Kind);
        Assert.DoesNotContain(documents, d => d.Path.Contains("nuget.config", StringComparison.OrdinalIgnoreCase));

        var modules = await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = ["advanced-calculator"], Kinds = [EntityKinds.Module], Limit = 100 }, Ct);
        Assert.Equal(Projects.Order(), modules.Where(m => m.Key != "module:src/advancedcalculator.sln").Select(m => m.Name).Distinct().Order());
        Assert.Contains(modules, m => m.Key == "module:src/advancedcalculator.sln" && m.DocumentPath == "AdvancedCalculator.sln");
        Assert.All(modules, m => Assert.Equal(Certainty.Verified, m.Certainty));
        var relations = await reader.GetRelationsAsync(new RelationQuery
        {
            ProjectIds = ["advanced-calculator"], Keys = modules.Select(m => m.Key).Distinct().ToList(), Direction = RelationDirection.Outgoing, MaxCertainty = Certainty.Unknown,
        }, Ct);
        var web = Assert.Single(relations, r => r.FromKey == "module:advancedcalculator.web" && r.ToKey == "module:advancedcalculator.data");
        Assert.Equal(RelationKinds.DependsOn, web.Kind);
        Assert.Equal("exact", web.Resolution);
        Assert.Equal("src/AdvancedCalculator.Web/AdvancedCalculator.Web.csproj", web.DocumentPath);
        Assert.Equal(5, relations.Count(r => r.FromKey == "module:src/advancedcalculator.sln" && r.Kind == RelationKinds.Contains));
        var ef = Assert.Single(relations, r => r.ToKey == "package:nuget/microsoft.entityframeworkcore.sqlite");
        Assert.Equal("external", ef.Resolution);
        Assert.Contains("10.0.1", ef.PropertiesJson, StringComparison.Ordinal);
        Assert.DoesNotContain(modules.Select(m => m.PropertiesJson ?? "").Concat(relations.Select(r => r.PropertiesJson ?? "")), json => json.Contains("CANARY", StringComparison.Ordinal));

        // A second run changes nothing (the corpus analysis is not repeated for unchanged manifests).
        var second = await fixture.Factory.IndexAsync("advanced-calculator");
        Assert.Equal(0, second.FilesAdded + second.FilesChanged);
    }

    [Fact]
    public async Task Mcp_get_project_structure_returns_the_sub_projects_with_their_dependencies()
    {
        await using var client = await fixture.ConnectAsync(fixture.AdminKey);
        var result = await McpTestSupport.CallOkAsync(client, "get_project_structure", new() { ["projectId"] = "advanced-calculator", ["includePackages"] = true });
        var project = Assert.Single(result.GetProperty("projects").EnumerateArray());
        Assert.Equal(5, project.GetProperty("subProjectCount").GetInt32());
        var subProjects = project.GetProperty("subProjects").EnumerateArray().ToDictionary(s => s.GetProperty("name").GetString()!);
        Assert.Equal(Projects.Order(), subProjects.Keys.Order());
        var web = subProjects["AdvancedCalculator.Web"];
        Assert.Equal("web", web.GetProperty("type").GetString());
        Assert.Equal("net10.0", web.GetProperty("frameworks").GetString());
        Assert.Equal("src/src/AdvancedCalculator.Web", web.GetProperty("path").GetString());
        Assert.Equal(3, web.GetProperty("files").GetInt32()); // csproj, Program.cs, ListingsController.cs
        Assert.Equal(["AdvancedCalculator.Core", "AdvancedCalculator.Data"], Strings(web, "dependsOn"));
        Assert.Equal(["AdvancedCalculator.Tests"], Strings(web, "usedBy"));
        Assert.Equal(["AdvancedCalculator.Data", "AdvancedCalculator.Tests", "AdvancedCalculator.Web", "AdvancedCalculator.Worker"], Strings(subProjects["AdvancedCalculator.Core"], "usedBy"));
        var package = Assert.Single(subProjects["AdvancedCalculator.Data"].GetProperty("packages").EnumerateArray());
        Assert.Equal("nuget/microsoft.entityframeworkcore.sqlite", package.GetProperty("name").GetString());
        Assert.Equal("10.0.1", package.GetProperty("version").GetString());
        Assert.Equal("test", subProjects["AdvancedCalculator.Tests"].GetProperty("type").GetString());
        Assert.Equal(6, project.GetProperty("dependencies").GetArrayLength());
        Assert.Equal(["AdvancedCalculator.Web", "AdvancedCalculator.Worker"], project.GetProperty("entryPoints").EnumerateArray().Select(e => e.GetProperty("name").GetString()!).ToArray());
        Assert.Equal(["AdvancedCalculator.Tests"], Strings(project, "testProjects"));
        var solution = Assert.Single(project.GetProperty("solutions").EnumerateArray());
        Assert.Equal("solution", solution.GetProperty("kind").GetString());
        Assert.Contains("tests/AdvancedCalculator.Tests", Strings(solution, "members"));
        Assert.Contains("src/AdvancedCalculator.Web", Strings(solution, "members"));
        Assert.Contains(project.GetProperty("folderTree").EnumerateArray(), f => f.GetProperty("path").GetString() == "src/src");
        Assert.Equal("src", Assert.Single(project.GetProperty("sourceFolders").EnumerateArray()).GetProperty("name").GetString());

        // The project overview names the sub-projects and points to the structure tool.
        var info = await McpTestSupport.CallOkAsync(client, "get_project_information", new() { ["projectId"] = "advanced-calculator" });
        Assert.Equal(5, info.GetProperty("subProjects").GetProperty("count").GetInt32());
        Assert.Contains(info.GetProperty("subProjects").GetProperty("items").EnumerateArray(), i => i.GetProperty("name").GetString() == "AdvancedCalculator.Worker" && i.GetProperty("type").GetString() == "worker");

        // Workspaces of other ecosystems: npm packages and the dependency between them.
        var storefront = Assert.Single((await McpTestSupport.CallOkAsync(client, "get_project_structure", new() { ["projectId"] = "storefront", ["depth"] = 0 }))
            .GetProperty("projects").EnumerateArray());
        Assert.Contains(storefront.GetProperty("dependencies").EnumerateArray(), d => d.GetProperty("from").GetString() == "@storefront/web" && d.GetProperty("to").GetString() == "@storefront/ui");
        Assert.Empty(storefront.GetProperty("folderTree").EnumerateArray());
    }

    [Fact]
    public async Task Monorepo_packages_are_indexed_and_legacy_nuget_package_folders_are_not()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var reader = scope.ServiceProvider.GetRequiredService<IKnowledgeIndexReader>();
        var mono = (await reader.ListDocumentsAsync(new DocumentListQuery { ProjectIds = ["monorepo"], Limit = 1000 }, Ct)).Select(d => d.Path).ToList();
        foreach (var path in new[] { "packages/foo/src/index.ts", "packages/foo/package.json", "packages/bar/src/bar.ts", "packages/shop_core/lib/order.dart" })
            Assert.Contains(path, mono);
        var legacy = (await reader.ListDocumentsAsync(new DocumentListQuery { ProjectIds = ["legacy-dotnet"], Limit = 1000 }, Ct)).Select(d => d.Path).ToList();
        Assert.Contains("src/Legacy.Web/HomeController.cs", legacy);
        Assert.DoesNotContain(legacy, p => p.StartsWith("packages/Newtonsoft.Json.13.0.1/", StringComparison.Ordinal) || p.StartsWith("packages/jQuery.3.7.1/", StringComparison.Ordinal));

        // The workspace members and the dependency between them are part of the structure.
        await using var client = await fixture.ConnectAsync(fixture.AdminKey);
        var project = Assert.Single((await McpTestSupport.CallOkAsync(client, "get_project_structure", new() { ["projectId"] = "monorepo", ["depth"] = 0 }))
            .GetProperty("projects").EnumerateArray());
        var names = project.GetProperty("subProjects").EnumerateArray().Select(s => s.GetProperty("name").GetString()!).ToList();
        Assert.Contains("@mono/foo", names);
        Assert.Contains("@mono/bar", names);
        Assert.Contains("shop_core", names);
        Assert.Contains(project.GetProperty("dependencies").EnumerateArray(), d => d.GetProperty("from").GetString() == "@mono/foo" && d.GetProperty("to").GetString() == "@mono/bar");
    }

    [Fact]
    public async Task Mcp_get_project_structure_only_describes_readable_projects()
    {
        await using var client = await fixture.ConnectAsync(fixture.ReaderKey);
        var denied = await McpTestSupport.CallErrorAsync(client, "get_project_structure", new() { ["projectId"] = "storefront" });
        Assert.Contains("not found", denied, StringComparison.Ordinal);
        Assert.DoesNotContain("@storefront", denied, StringComparison.Ordinal);
        var all = await McpTestSupport.CallOkAsync(client, "get_project_structure", new());
        Assert.Equal(["advanced-calculator"], all.GetProperty("projects").EnumerateArray().Select(p => p.GetProperty("projectId").GetString()!).ToArray());
        // A reader does not see the server's folder paths.
        Assert.All(all.GetProperty("projects")[0].GetProperty("sourceFolders").EnumerateArray(), f => Assert.False(f.TryGetProperty("path", out _)));
    }

    [Fact]
    public async Task The_chat_answers_whether_a_project_has_sub_projects_from_the_structure()
    {
        var reader = await fixture.ScopeAsync(fixture.ReaderId);
        using var scope = fixture.Factory.Services.CreateScope();
        var chat = scope.ServiceProvider.GetRequiredService<ChatService>();
        var conversation = await chat.CreateAsync(reader, new CreateConversationRequest { ProjectSearch = true, ShowReasoning = false }, CancellationToken.None);
        var events = new List<ChatStreamEvent>();
        await foreach (var item in chat.AskAsync(reader, conversation.Conversation.Id, new AskRequest { Question = "is advanced-calculator has sub projects?", UiLanguage = "en" }, CancellationToken.None))
            events.Add(item);
        var tool = Assert.Single(events, e => e.Type == ChatStreamEventTypes.Tool && e.ProjectData?.Tool == ChatTools.ProjectStructure).ProjectData!;
        Assert.Equal(ChatToolTriggers.Question, tool.Trigger);
        Assert.Equal("advanced-calculator", tool.ProjectId);
        Assert.Equal(5, tool.ResultCount);
        Assert.Contains("Summary: yes, 5 sub-projects (.NET) in solution AdvancedCalculator (5 members)", tool.Text, StringComparison.Ordinal);
        Assert.Contains("- AdvancedCalculator.Web (web, net10.0, src/src/AdvancedCalculator.Web, 3 files) depends on: AdvancedCalculator.Core, AdvancedCalculator.Data", tool.Text, StringComparison.Ordinal);
        Assert.Contains("entry points: AdvancedCalculator.Web (web), AdvancedCalculator.Worker (worker)", tool.Text, StringComparison.Ordinal);
        // The model received the structure as project data.
        var prompt = fixture.Factory.Fake.Requests.Last().Messages[^1].Content;
        Assert.Contains($"tool=\"{ChatTools.ProjectStructure}\" project=\"advanced-calculator\"", prompt, StringComparison.Ordinal);
        Assert.Contains("AdvancedCalculator.Worker", prompt, StringComparison.Ordinal);

        // "What depends on X?" focuses on one sub-project; a project outside the scope is refused.
        var tools = scope.ServiceProvider.GetRequiredService<ProjectKnowledgeTools>();
        var inScope = await tools.DescribeScopeAsync(reader, ["advanced-calculator", "storefront"], CancellationToken.None);
        var plan = ProjectQuestionRouter.Plan("what depends on AdvancedCalculator.Core in advanced-calculator?", inScope);
        var call = Assert.Single(plan.Calls, c => c.Tool == ChatTools.ProjectStructure);
        Assert.Equal("advancedcalculator.core", call.Arguments["name"]!.GetValue<string>());
        var focused = await tools.ExecuteAsync(reader, inScope, call.Tool, call.Arguments, readDisk: false, CancellationToken.None);
        Assert.Contains("Sub-project AdvancedCalculator.Core: depends on no other sub-project; used by (what depends on it): AdvancedCalculator.Data, AdvancedCalculator.Tests, AdvancedCalculator.Web, AdvancedCalculator.Worker",
            focused.Text, StringComparison.Ordinal);
        var refused = await tools.ExecuteAsync(reader, inScope, ChatTools.ProjectStructure, new System.Text.Json.Nodes.JsonObject { ["project"] = "storefront" }, false, CancellationToken.None);
        Assert.Contains("not in this conversation's scope", refused.Error, StringComparison.Ordinal);
    }

    private static string[] Strings(JsonElement element, string property) =>
        element.GetProperty(property).EnumerateArray().Select(e => e.GetString()!).ToArray();
}

/// <summary>Analyzer fingerprints and the question router (no host needed).</summary>
public sealed class ProjectStructureRoutingTests
{
    private static readonly IReadOnlyList<ProjectInScope> Scope = [new("advanced-calculator", "Advanced Calculator", null, null), new("shop", "Shop", null, null)];

    [Fact]
    public void Analyzer_fingerprints_change_only_for_build_manifests()
    {
        var before = new AnalyzerRegistry(BuiltInAnalyzers.ContentAnalyzers(), BuiltInAnalyzers.CorpusAnalyzers().Where(a => a is not BuildManifestAnalyzer),
            BuiltInAnalyzers.DiagramParsers(), BuiltInAnalyzers.FragmentAnalyzers(), NullLogger<AnalyzerRegistry>.Instance);
        var after = new AnalyzerRegistry(BuiltInAnalyzers.ContentAnalyzers(), BuiltInAnalyzers.CorpusAnalyzers(), BuiltInAnalyzers.DiagramParsers(),
            BuiltInAnalyzers.FragmentAnalyzers(), NullLogger<AnalyzerRegistry>.Instance);
        static SourceFileDescriptor File(string path) => new(path, System.IO.Path.GetExtension(path), 100, SourceKind.Mixed);
        foreach (var path in new[] { "a.cs", "a.dart", "a.sql", "a.md", "a.ts", "a.py", "a.yaml", "tsconfig.json", "compose.yaml", "Dockerfile", "a.toml", "build.sh" })
            Assert.Equal(before.FingerprintFor(File(path)), after.FingerprintFor(File(path)));
        foreach (var path in new[] { "Shop.sln", "Shop.slnx", "src/A/A.csproj", "Directory.Packages.props", "package.json", "pnpm-workspace.yaml", "pubspec.yaml",
                     "go.mod", "Cargo.toml", "pom.xml", "settings.gradle.kts", "app/build.gradle", "pyproject.toml" })
            Assert.NotEqual(before.FingerprintFor(File(path)), after.FingerprintFor(File(path)));
    }

    [Theory]
    [InlineData("is advanced-calculator has sub projects?")]
    [InlineData("does Advanced Calculator have subprojects")]
    [InlineData("which projects are in the solution of advanced-calculator?")]
    [InlineData("how is advanced-calculator structured?")]
    [InlineData("Hat Advanced Calculator Unterprojekte?")]
    [InlineData("Welche Projekte sind in der Solution von Advanced Calculator?")]
    [InlineData("Advanced Calculator a-t-il des sous-projets ?")]
    [InlineData("¿Tiene Advanced Calculator subproyectos?")]
    [InlineData("Advanced Calculator ha dei sottoprogetti?")]
    [InlineData("O Advanced Calculator tem subprojetos?")]
    [InlineData("Advanced Calculator'ın alt projeleri var mı?")]
    [InlineData("Έχει το Advanced Calculator υποέργα;")]
    [InlineData("هل يحتوي advanced-calculator على مشاريع فرعية؟")]
    public void Structure_questions_in_the_ui_languages_plan_a_structure_lookup(string question)
    {
        var plan = ProjectQuestionRouter.Plan(question, Scope);
        var call = Assert.Single(plan.Calls, c => c.Tool == ChatTools.ProjectStructure);
        Assert.Equal("advanced-calculator", call.Arguments["project"]!.GetValue<string>());
        Assert.False(plan.AsksForProjects);
    }

    [Theory]
    [InlineData("what depends on Shop.Core?", "shop.core")]
    [InlineData("Was hängt von AdvancedCalculator.Data ab?", "advancedcalculator.data")]
    [InlineData("qu'est-ce qui dépend de core-lib ?", "core-lib")]
    public void Depends_on_questions_focus_on_the_named_sub_project(string question, string name)
    {
        var calls = ProjectQuestionRouter.Plan(question, Scope).Calls.Where(c => c.Tool == ChatTools.ProjectStructure).ToList();
        Assert.NotEmpty(calls);
        Assert.All(calls, c => Assert.Equal(name, c.Arguments["name"]!.GetValue<string>()));
    }

    [Theory]
    [InlineData("how many classes are in advanced-calculator?")]
    [InlineData("show docs/setup.md of advanced-calculator")]
    [InlineData("what is the solution to this error?")]
    [InlineData("which projects do I have?")]
    public void Other_questions_do_not_look_up_the_structure(string question) =>
        Assert.DoesNotContain(ProjectQuestionRouter.Plan(question, Scope).Calls, c => c.Tool == ChatTools.ProjectStructure);
}
