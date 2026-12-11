// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Manifests;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Text;

namespace ContextIndex.UnitTests.Analyzers.Manifests;

public sealed class BuildManifestAnalyzerTests
{
    private static Dictionary<string, DocumentAnalysis> Analyze(params (string Path, string Content)[] files) =>
        BuildManifestAnalyzer.Analyze("repo", Certainty.Verified,
            files.Select(f => new SourceFile(f.Path, System.IO.Path.GetExtension(f.Path), f.Content.Replace("\r\n", "\n", StringComparison.Ordinal), SourceKind.Code)).ToList(),
            TestContext.Current.CancellationToken);

    private static List<ExtractedEntity> Entities(Dictionary<string, DocumentAnalysis> results) => results.Values.SelectMany(a => a.Entities).ToList();

    private static List<ExtractedRelation> Relations(Dictionary<string, DocumentAnalysis> results) => results.Values.SelectMany(a => a.Relations).ToList();

    private static ExtractedEntity Module(Dictionary<string, DocumentAnalysis> results, string key) =>
        Assert.Single(Entities(results), e => e.Key == key && e.Kind == EntityKinds.Module);

    private static bool Has(Dictionary<string, DocumentAnalysis> results, string from, string kind, string to) =>
        Relations(results).Any(r => r.FromKey == from && r.Kind == kind && r.ToKey == to);

    // ───────────────────────── .NET ─────────────────────────

    private const string Sln = """
        Microsoft Visual Studio Solution File, Format Version 12.00
        Project("{2150E333-8FDC-42A3-9474-1A3956D46DE8}") = "src", "src", "{11111111-1111-1111-1111-111111111111}"
        EndProject
        Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Shop.Web", "src\Shop.Web\Shop.Web.csproj", "{22222222-2222-2222-2222-222222222222}"
        EndProject
        Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Shop.Core", "src\Shop.Core\Shop.Core.csproj", "{33333333-3333-3333-3333-333333333333}"
        EndProject
        Project("{2150E333-8FDC-42A3-9474-1A3956D46DE8}") = "tests", "tests", "{44444444-4444-4444-4444-444444444444}"
        EndProject
        Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Shop.Tests", "tests\Shop.Tests\Shop.Tests.csproj", "{55555555-5555-5555-5555-555555555555}"
        EndProject
        Project("{2150E333-8FDC-42A3-9474-1A3956D46DE8}") = "unit", "unit", "{66666666-6666-6666-6666-666666666666}"
        EndProject
        Global
            GlobalSection(NestedProjects) = preSolution
                {22222222-2222-2222-2222-222222222222} = {11111111-1111-1111-1111-111111111111}
                {33333333-3333-3333-3333-333333333333} = {11111111-1111-1111-1111-111111111111}
                {66666666-6666-6666-6666-666666666666} = {44444444-4444-4444-4444-444444444444}
                {55555555-5555-5555-5555-555555555555} = {66666666-6666-6666-6666-666666666666}
            EndGlobalSection
        EndGlobal
        """;

    private const string BuildProps = """
        <Project>
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
            <ShopVersion>2.1.0</ShopVersion>
          </PropertyGroup>
        </Project>
        """;

    private const string PackagesProps = """
        <Project>
          <PropertyGroup>
            <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
            <EfVersion>10.0.1</EfVersion>
          </PropertyGroup>
          <ItemGroup>
            <PackageVersion Include="Microsoft.EntityFrameworkCore" Version="$(EfVersion)" />
            <PackageVersion Include="Serilog" Version="4.2.0" />
            <PackageVersion Include="xunit.v3" Version="3.0.0" />
            <PackageVersion Include="Microsoft.NET.Test.Sdk" Version="17.0.0" />
          </ItemGroup>
        </Project>
        """;

    private const string WebProject = """
        <Project Sdk="Microsoft.NET.Sdk.Web">
          <PropertyGroup>
            <AssemblyName>Shop.Web.Host</AssemblyName>
            <RootNamespace>Shop.Web</RootNamespace>
            <Description>The shop's web front end.</Description>
          </PropertyGroup>
          <ItemGroup>
            <ProjectReference Include="..\Shop.Core\Shop.Core.csproj" />
            <PackageReference Include="Serilog" />
            <PackageReference Include="Serilog" VersionOverride="4.3.0" Condition="'$(Configuration)' == 'Debug'" />
          </ItemGroup>
        </Project>
        """;

    private const string CoreProject = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFrameworks>net10.0;netstandard2.0</TargetFrameworks>
            <IsPackable>true</IsPackable>
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="Microsoft.EntityFrameworkCore" />
          </ItemGroup>
        </Project>
        """;

    private const string TestProject = """
        <Project Sdk="Microsoft.NET.Sdk">
          <ItemGroup>
            <PackageReference Include="Microsoft.NET.Test.Sdk" />
            <PackageReference Include="xunit.v3" />
          </ItemGroup>
          <ItemGroup>
            <ProjectReference Include="..\..\src\Shop.Web\Shop.Web.csproj" />
            <ProjectReference Include="..\..\src\Shop.Core\Shop.Core.csproj" />
          </ItemGroup>
        </Project>
        """;

    private static Dictionary<string, DocumentAnalysis> DotNetSolution() => Analyze(
        ("Shop.sln", Sln), ("Directory.Build.props", BuildProps), ("Directory.Packages.props", PackagesProps),
        ("src/Shop.Web/Shop.Web.csproj", WebProject), ("src/Shop.Core/Shop.Core.csproj", CoreProject), ("tests/Shop.Tests/Shop.Tests.csproj", TestProject),
        ("tools/Worker/Worker.csproj", """<Project Sdk="Microsoft.NET.Sdk.Worker"><PropertyGroup><OutputType>Exe</OutputType></PropertyGroup></Project>"""));

    [Fact]
    public void Solution_lists_its_projects_with_solution_folders()
    {
        var results = DotNetSolution();
        var solution = Module(results, "module:repo/shop.sln");
        Assert.Equal("Shop", solution.Name);
        Assert.Equal("solution", solution.Properties!["moduleType"]);
        Assert.Equal("solution", solution.Properties["projectType"]);
        var contains = Relations(results).Where(r => r.FromKey == "module:repo/shop.sln" && r.Kind == RelationKinds.Contains).ToList();
        Assert.Equal(3, contains.Count);
        Assert.Equal("src", Assert.Single(contains, r => r.ToKey == "module:shop.web").Properties!["folder"]);
        Assert.Equal("tests/unit", Assert.Single(contains, r => r.ToKey == "module:shop.tests").Properties!["folder"]);
        Assert.Equal(4, Assert.Single(contains, r => r.ToKey == "module:shop.web").Line);
        // The worker is not in the solution, but it is a project of the folder.
        Assert.DoesNotContain(contains, r => r.ToKey == "module:worker");
        Assert.Contains(results["Shop.sln"].Relations, r => r.Kind == RelationKinds.Contains);
    }

    [Fact]
    public void Projects_carry_sdk_type_frameworks_and_inherited_properties()
    {
        var results = DotNetSolution();
        var web = Module(results, "module:shop.web");
        Assert.Equal("web", web.Properties!["projectType"]);
        Assert.Equal("Microsoft.NET.Sdk.Web", web.Properties["sdk"]);
        Assert.Equal("net10.0", web.Properties["frameworks"]); // from Directory.Build.props
        Assert.Equal("Shop.Web.Host", web.Properties["assemblyName"]);
        Assert.Equal("Shop.Web", web.Properties["rootNamespace"]);
        Assert.Equal("src/Shop.Web", web.Properties["directory"]);
        Assert.Equal("src/Shop.Web/Shop.Web.csproj", web.Properties["manifest"]);
        Assert.Equal("The shop's web front end.", web.Description);
        Assert.Equal(Certainty.Verified, web.Certainty);
        var core = Module(results, "module:shop.core");
        Assert.Equal("library", core.Properties!["projectType"]);
        Assert.Equal("net10.0;netstandard2.0", core.Properties["frameworks"]);
        Assert.Equal("true", core.Properties["isPackable"]);
        var tests = Module(results, "module:shop.tests");
        Assert.Equal("test", tests.Properties!["projectType"]);
        Assert.Equal("true", tests.Properties["isTest"]);
        Assert.Equal("worker", Module(results, "module:worker").Properties!["projectType"]);
        // Directory.*.props define no sub-project.
        Assert.False(results.TryGetValue("Directory.Build.props", out var props) && props.Entities.Count > 0);
    }

    [Fact]
    public void Project_references_become_dependencies_and_packages_get_central_versions()
    {
        var results = DotNetSolution();
        Assert.True(Has(results, "module:shop.web", RelationKinds.DependsOn, "module:shop.core"));
        Assert.True(Has(results, "module:shop.tests", RelationKinds.DependsOn, "module:shop.web"));
        Assert.True(Has(results, "module:shop.tests", RelationKinds.DependsOn, "module:shop.core"));
        var reference = Assert.Single(results["src/Shop.Web/Shop.Web.csproj"].Relations, r => r.Kind == RelationKinds.DependsOn);
        Assert.Equal("ProjectReference", reference.Properties!["via"]);
        Assert.Equal(8, reference.Line);
        var ef = Assert.Single(Relations(results), r => r.FromKey == "module:shop.core" && r.ToKey == "package:nuget/microsoft.entityframeworkcore");
        Assert.Equal(RelationKinds.References, ef.Kind);
        Assert.Equal("10.0.1", ef.Properties!["version"]); // $(EfVersion) resolved from Directory.Packages.props
        Assert.Equal("central", ef.Properties["versionSource"]);
        var serilog = Relations(results).Where(r => r.FromKey == "module:shop.web" && r.ToKey == "package:nuget/serilog").ToList();
        Assert.Equal("4.2.0", Assert.Single(serilog).Properties!["version"]); // deduplicated: the first (central) one wins
    }

    [Fact]
    public void Slnx_solution_folders_and_projects()
    {
        var results = Analyze(
            ("Shop.slnx", """
                <Solution>
                  <Folder Name="/src/">
                    <Project Path="src/Shop.Api/Shop.Api.csproj" />
                  </Folder>
                  <Folder Name="/tests/">
                    <Project Path="tests/Shop.Api.Tests/Shop.Api.Tests.fsproj" />
                  </Folder>
                  <Project Path="tools/Missing/Missing.csproj" />
                </Solution>
                """),
            ("src/Shop.Api/Shop.Api.csproj", """<Project Sdk="Microsoft.NET.Sdk.Web" />"""),
            ("tests/Shop.Api.Tests/Shop.Api.Tests.fsproj", """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><ProjectReference Include="../../src/Shop.Api/Shop.Api.csproj" /></ItemGroup></Project>"""));
        Module(results, "module:repo/shop.slnx");
        Assert.Equal("src", Assert.Single(Relations(results), r => r.ToKey == "module:shop.api" && r.Kind == RelationKinds.Contains).Properties!["folder"]);
        Assert.True(Has(results, "module:repo/shop.slnx", RelationKinds.Contains, "module:shop.api.tests"));
        // A listed project that is not indexed keeps its name-based key (resolved by the linker if it exists elsewhere).
        Assert.True(Has(results, "module:repo/shop.slnx", RelationKinds.Contains, "module:missing"));
        var tests = Module(results, "module:shop.api.tests");
        Assert.Equal("fsharp", tests.Properties!["language"]);
        Assert.Equal("test", tests.Properties["projectType"]); // *.Tests naming
        Assert.True(Has(results, "module:shop.api.tests", RelationKinds.DependsOn, "module:shop.api"));
    }

    // ───────────────────────── npm / pnpm ─────────────────────────

    [Fact]
    public void Npm_workspaces_and_dependencies_between_workspace_packages()
    {
        var results = Analyze(
            ("package.json", """
                {
                  // comments and trailing commas are tolerated
                  "name": "shop-monorepo",
                  "private": true,
                  "workspaces": ["packages/*", "apps/web", "!packages/legacy"],
                }
                """),
            ("packages/ui/package.json", """{ "name": "@shop/ui", "version": "1.2.0", "dependencies": { "react": "^19.0.0" } }"""),
            ("packages/legacy/package.json", """{ "name": "@shop/legacy" }"""),
            ("apps/web/package.json", """
                {
                  "name": "@shop/web",
                  "dependencies": {
                    "@shop/ui": "workspace:*",
                    "next": "15.0.0",
                    "@shop/utils": "file:../../libs/utils"
                  },
                  "devDependencies": { "typescript": "5.6.0" }
                }
                """),
            ("libs/utils/package.json", """{ "name": "@shop/utils" }"""));
        var root = Module(results, "module:shop-monorepo");
        Assert.Equal("workspace", root.Properties!["moduleType"]);
        Assert.True(Has(results, "module:shop-monorepo", RelationKinds.Contains, "module:@shop/ui"));
        Assert.True(Has(results, "module:shop-monorepo", RelationKinds.Contains, "module:@shop/web"));
        Assert.False(Has(results, "module:shop-monorepo", RelationKinds.Contains, "module:@shop/legacy"));
        Assert.True(Has(results, "module:@shop/web", RelationKinds.DependsOn, "module:@shop/ui"));
        Assert.True(Has(results, "module:@shop/web", RelationKinds.DependsOn, "module:@shop/utils"));
        Assert.Equal("web", Module(results, "module:@shop/web").Properties!["projectType"]);
        var next = Assert.Single(Relations(results), r => r.ToKey == "package:npm/next");
        Assert.Equal("15.0.0", next.Properties!["version"]);
        Assert.Equal(5, next.Line);
        Assert.Equal("dev", Assert.Single(Relations(results), r => r.ToKey == "package:npm/typescript").Properties!["scope"]);
        Assert.True(Has(results, "module:@shop/ui", RelationKinds.References, "package:npm/react"));
    }

    [Fact]
    public void Pnpm_workspace_file_declares_the_members_of_the_root_package()
    {
        var results = Analyze(
            ("package.json", """{ "name": "root" }"""),
            ("pnpm-workspace.yaml", "packages:\n  - 'apps/*'\n  - 'packages/**'\n"),
            ("apps/api/package.json", """{ "name": "api", "dependencies": { "core": "workspace:^" } }"""),
            ("packages/shared/core/package.json", """{ "name": "core" }"""));
        Assert.Equal("workspace", Module(results, "module:root").Properties!["moduleType"]);
        var contains = Assert.Single(results["pnpm-workspace.yaml"].Relations, r => r.ToKey == "module:api");
        Assert.Equal(2, contains.Line);
        Assert.True(Has(results, "module:root", RelationKinds.Contains, "module:core"));
        Assert.True(Has(results, "module:api", RelationKinds.DependsOn, "module:core"));
    }

    // ───────────────────────── Dart / Flutter ─────────────────────────

    [Fact]
    public void Pubspec_path_dependencies_and_melos_packages()
    {
        var results = Analyze(
            ("pubspec.yaml", "name: shop_workspace\nenvironment:\n  sdk: ^3.5.0\n"),
            ("melos.yaml", "name: shop\npackages:\n  - apps/**\n  - packages/**\n"),
            ("apps/shop_app/pubspec.yaml", """
                name: shop_app
                publish_to: none
                dependencies:
                  flutter:
                    sdk: flutter
                  shop_core:
                    path: ../../packages/shop_core
                  http: ^1.2.0
                dev_dependencies:
                  flutter_test:
                    sdk: flutter
                """),
            ("packages/shop_core/pubspec.yaml", "name: shop_core\nversion: 1.0.0\ndescription: Domain model.\n"));
        Assert.True(Has(results, "module:shop_workspace", RelationKinds.Contains, "module:shop_app"));
        Assert.True(Has(results, "module:shop_workspace", RelationKinds.Contains, "module:shop_core"));
        var app = Module(results, "module:shop_app");
        Assert.Equal("app", app.Properties!["projectType"]);
        Assert.Equal("flutter", app.Properties["frameworks"]);
        var path = Assert.Single(Relations(results), r => r.FromKey == "module:shop_app" && r.ToKey == "module:shop_core");
        Assert.Equal(RelationKinds.DependsOn, path.Kind);
        Assert.Equal(6, path.Line);
        Assert.True(Has(results, "module:shop_app", RelationKinds.References, "package:pub/http"));
        Assert.DoesNotContain(Relations(results), r => r.ToKey.Contains("flutter_test", StringComparison.Ordinal)); // SDK dependencies
        Assert.Equal("Domain model.", Module(results, "module:shop_core").Description);
    }

    // ───────────────────────── Go ─────────────────────────

    [Fact]
    public void Go_work_uses_modules_and_requires_between_them()
    {
        var results = Analyze(
            ("go.work", "go 1.22\n\nuse (\n\t./api\n\t./lib // shared code\n)\n"),
            ("api/go.mod", """
                module github.com/acme/shop/api

                go 1.22

                require (
                	github.com/acme/shop/lib v0.0.0
                	github.com/go-chi/chi/v5 v5.0.12
                	golang.org/x/text v0.14.0 // indirect
                )

                replace github.com/acme/shop/lib => ../lib
                """),
            ("lib/go.mod", "module github.com/acme/shop/lib\n\ngo 1.22\n"));
        var work = Module(results, "module:repo/go.work");
        Assert.Equal("workspace", work.Properties!["moduleType"]);
        Assert.True(Has(results, "module:repo/go.work", RelationKinds.Contains, "module:github.com/acme/shop/api"));
        Assert.True(Has(results, "module:repo/go.work", RelationKinds.Contains, "module:github.com/acme/shop/lib"));
        Assert.True(Has(results, "module:github.com/acme/shop/api", RelationKinds.DependsOn, "module:github.com/acme/shop/lib"));
        var chi = Assert.Single(Relations(results), r => r.ToKey == "package:go/github.com/go-chi/chi/v5");
        Assert.Equal("v5.0.12", chi.Properties!["version"]);
        Assert.Equal("indirect", Assert.Single(Relations(results), r => r.ToKey == "package:go/golang.org/x/text").Properties!["scope"]);
        Assert.Equal("go1.22", Module(results, "module:github.com/acme/shop/lib").Properties!["frameworks"]);
    }

    // ───────────────────────── Rust ─────────────────────────

    [Fact]
    public void Cargo_workspace_members_and_path_and_workspace_dependencies()
    {
        var results = Analyze(
            ("Cargo.toml", """
                [workspace]
                members = [
                    "crates/*",   # every crate
                    "app",
                ]
                exclude = ["crates/experimental"]

                [workspace.dependencies]
                serde = { version = "1.0", features = ["derive"] }
                shop-core = { path = "crates/core" }
                """),
            ("crates/core/Cargo.toml", "[package]\nname = \"shop-core\"\nversion = \"0.1.0\"\nedition = \"2021\"\n\n[dependencies]\nserde = { workspace = true }\n"),
            ("crates/experimental/Cargo.toml", "[package]\nname = \"experimental\"\n"),
            ("app/Cargo.toml", """
                [package]
                name = "shop-app"
                description = 'The shop server'

                [dependencies]
                shop-core = { workspace = true }
                axum = "0.7"

                [dependencies.tokio]
                version = "1"

                [dev-dependencies]
                core-test = { path = "../crates/core", package = "shop-core" }
                """));
        var workspace = Module(results, "module:repo/cargo.toml");
        Assert.Equal("workspace", workspace.Properties!["projectType"]);
        Assert.True(Has(results, "module:repo/cargo.toml", RelationKinds.Contains, "module:shop-core"));
        Assert.True(Has(results, "module:repo/cargo.toml", RelationKinds.Contains, "module:shop-app"));
        Assert.False(Has(results, "module:repo/cargo.toml", RelationKinds.Contains, "module:experimental"));
        Assert.True(Has(results, "module:shop-app", RelationKinds.DependsOn, "module:shop-core"));
        Assert.True(Has(results, "module:shop-app", RelationKinds.References, "package:rust/axum"));
        Assert.Equal("1", Assert.Single(Relations(results), r => r.ToKey == "package:rust/tokio").Properties!["version"]);
        Assert.True(Has(results, "module:shop-core", RelationKinds.References, "package:rust/serde"));
        var app = Module(results, "module:shop-app");
        Assert.Equal("web", app.Properties!["projectType"]);
        Assert.Equal("The shop server", app.Description);
    }

    // ───────────────────────── Maven / Gradle ─────────────────────────

    [Fact]
    public void Maven_modules_and_dependencies_between_them()
    {
        const string Parent = """
            <project xmlns="http://maven.apache.org/POM/4.0.0">
              <modelVersion>4.0.0</modelVersion>
              <groupId>com.acme</groupId>
              <artifactId>shop-parent</artifactId>
              <version>1.0.0</version>
              <packaging>pom</packaging>
              <properties><java.version>21</java.version><guava.version>33.0.0-jre</guava.version></properties>
              <modules>
                <module>shop-core</module>
                <module>shop-web</module>
              </modules>
            </project>
            """;
        const string Web = """
            <project xmlns="http://maven.apache.org/POM/4.0.0">
              <parent><groupId>com.acme</groupId><artifactId>shop-parent</artifactId><version>1.0.0</version></parent>
              <artifactId>shop-web</artifactId>
              <packaging>war</packaging>
              <dependencies>
                <dependency><groupId>${project.groupId}</groupId><artifactId>shop-core</artifactId><version>${project.version}</version></dependency>
                <dependency><groupId>com.google.guava</groupId><artifactId>guava</artifactId><version>33.0.0-jre</version></dependency>
                <dependency><groupId>org.junit.jupiter</groupId><artifactId>junit-jupiter</artifactId><scope>test</scope></dependency>
              </dependencies>
            </project>
            """;
        var results = Analyze(("pom.xml", Parent), ("shop-web/pom.xml", Web),
            ("shop-core/pom.xml", """<project><parent><groupId>com.acme</groupId><artifactId>shop-parent</artifactId></parent><artifactId>shop-core</artifactId></project>"""));
        var parent = Module(results, "module:shop-parent");
        Assert.Equal("workspace", parent.Properties!["moduleType"]);
        Assert.Equal("java21", parent.Properties["frameworks"]);
        Assert.True(Has(results, "module:shop-parent", RelationKinds.Contains, "module:shop-core"));
        Assert.True(Has(results, "module:shop-parent", RelationKinds.Contains, "module:shop-web"));
        Assert.True(Has(results, "module:shop-web", RelationKinds.DependsOn, "module:shop-core"));
        Assert.True(Has(results, "module:shop-web", RelationKinds.References, "package:maven/com.google.guava:guava"));
        Assert.Equal("test", Assert.Single(Relations(results), r => r.ToKey == "package:maven/org.junit.jupiter:junit-jupiter").Properties!["scope"]);
        Assert.Equal("web", Module(results, "module:shop-web").Properties!["projectType"]);
        Assert.Equal("com.acme:shop-core", Module(results, "module:shop-core").QualifiedName);
    }

    [Fact]
    public void Gradle_settings_includes_and_project_dependencies()
    {
        var results = Analyze(
            ("settings.gradle.kts", """
                rootProject.name = "shop"
                // include(":old")
                include(":app", ":libs:core")
                include(":libs:data-access")
                """),
            ("app/build.gradle.kts", """
                plugins {
                    id("com.android.application")
                    kotlin("android")
                }
                dependencies {
                    implementation(project(":libs:core"))
                    implementation(projects.libs.dataAccess)
                    implementation("com.squareup.retrofit2:retrofit:2.11.0")
                    testImplementation("junit:junit:4.13.2")
                }
                """),
            ("libs/core/build.gradle", """
                apply plugin: 'java-library'
                dependencies {
                    api 'com.google.guava:guava:33.0.0-jre'
                }
                """));
        var root = Module(results, "module:shop");
        Assert.Equal("workspace", root.Properties!["moduleType"]);
        Assert.True(Has(results, "module:shop", RelationKinds.Contains, "module:app"));
        Assert.True(Has(results, "module:shop", RelationKinds.Contains, "module:core"));
        Assert.True(Has(results, "module:shop", RelationKinds.Contains, "module:data-access"));
        Assert.DoesNotContain(Entities(results), e => e.Name == "old");
        var app = Module(results, "module:app");
        Assert.Equal("app", app.Properties!["projectType"]);
        Assert.Equal("kotlin", app.Properties["language"]);
        Assert.Equal(":app", app.QualifiedName);
        var core = Assert.Single(results["app/build.gradle.kts"].Relations, r => r.ToKey == "module:core");
        Assert.Equal(RelationKinds.DependsOn, core.Kind);
        Assert.Equal(6, core.Line);
        Assert.True(Has(results, "module:app", RelationKinds.DependsOn, "module:data-access"));
        Assert.True(Has(results, "module:app", RelationKinds.References, "package:maven/com.squareup.retrofit2:retrofit"));
        Assert.Equal("test", Assert.Single(Relations(results), r => r.ToKey == "package:maven/junit:junit").Properties!["scope"]);
        Assert.True(Has(results, "module:core", RelationKinds.References, "package:maven/com.google.guava:guava"));
    }

    // ───────────────────────── Python ─────────────────────────

    [Fact]
    public void Pyproject_uv_workspace_and_poetry_projects()
    {
        var results = Analyze(
            ("pyproject.toml", """
                [project]
                name = "shop"
                version = "0.1.0"
                requires-python = ">=3.11"
                dependencies = ["shop-core", "fastapi>=0.110", "uvicorn[standard] ; python_version >= '3.11'"]

                [tool.uv.sources]
                shop-core = { workspace = true }

                [tool.uv.workspace]
                members = ["packages/*"]
                """),
            ("packages/core/pyproject.toml", "[project]\nname = \"Shop_Core\"\ndescription = \"Core\"\ndependencies = [\n  \"pydantic>=2\",\n]\n"),
            ("tools/cli/pyproject.toml", """
                [tool.poetry]
                name = "shop-cli"
                [tool.poetry.dependencies]
                python = "^3.11"
                shop-core = { path = "../../packages/core", develop = true }
                click = "^8.1"
                [tool.poetry.scripts]
                shop = "shop_cli:main"
                """));
        var shop = Module(results, "module:shop");
        Assert.Equal("workspace", shop.Properties!["moduleType"]);
        Assert.Equal("web", shop.Properties["projectType"]);
        Assert.True(Has(results, "module:shop", RelationKinds.Contains, "module:shop_core"));
        Assert.True(Has(results, "module:shop", RelationKinds.DependsOn, "module:shop_core")); // PEP 503 names match
        Assert.Equal(">=0.110", Assert.Single(Relations(results), r => r.ToKey == "package:python/fastapi").Properties!["version"]);
        Assert.True(Has(results, "module:shop", RelationKinds.References, "package:python/uvicorn"));
        Assert.True(Has(results, "module:shop_core", RelationKinds.References, "package:python/pydantic"));
        Assert.Equal(5, Assert.Single(Relations(results), r => r.ToKey == "package:python/pydantic").Line);
        var cli = Module(results, "module:shop-cli");
        Assert.Equal("console", cli.Properties!["projectType"]);
        Assert.True(Has(results, "module:shop-cli", RelationKinds.DependsOn, "module:shop_core"));
        Assert.DoesNotContain(Relations(results), r => r.ToKey == "package:python/python");
    }

    // ───────────────────────── tolerance and secrets ─────────────────────────

    [Fact]
    public void Malformed_manifests_yield_what_is_recognizable_and_a_warning()
    {
        var results = Analyze(
            ("src/A/A.csproj", """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><ProjectReference Include="..\B\B.csproj" /><PackageReference Include="Dapper" Version="2.1.0" /></ItemGroup"""),
            ("src/B/B.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />"),
            ("package.json", "{ \"name\": \"web\", \"dependencies\": { \"left-pad\": "),
            ("Cargo.toml", "[package]\nname = \"broken\"\n[dependencies\nserde = \"1\"\n"),
            ("pubspec.yaml", "name: app\ndependencies: [unclosed\n"),
            ("go.mod", "this is not a go.mod\n"),
            ("Broken.sln", "garbage\n"));
        Assert.True(Has(results, "module:a", RelationKinds.DependsOn, "module:b"));
        Assert.Equal("2.1.0", Assert.Single(Relations(results), r => r.ToKey == "package:nuget/dapper").Properties!["version"]);
        Assert.Contains(results["src/A/A.csproj"].Diagnostics, d => d.Severity == DiagnosticSeverity.Warning);
        Assert.Contains(results["package.json"].Diagnostics, d => d.Severity == DiagnosticSeverity.Warning);
        Module(results, "module:broken");
        Assert.Contains(results["Cargo.toml"].Diagnostics, d => d.Severity == DiagnosticSeverity.Warning);
        Assert.Contains(results["pubspec.yaml"].Diagnostics, d => d.Severity == DiagnosticSeverity.Warning);
        Assert.DoesNotContain(Entities(results), e => e.QualifiedName == "go.mod");
        Assert.DoesNotContain(Relations(results), r => r.FromKey == "module:repo/broken.sln");
    }

    [Fact]
    public void Manifest_values_other_than_names_versions_and_paths_are_never_extracted()
    {
        var results = Analyze(
            ("src/App/App.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <ApiKey>sk-live-SECRET-123</ApiKey>
                    <ConnectionString>Server=db;Password=hunter2</ConnectionString>
                  </PropertyGroup>
                </Project>
                """),
            ("package.json", """{ "name": "web", "scripts": { "deploy": "curl -H 'Authorization: Bearer tok_SECRET' x" }, "config": { "token": "tok_SECRET" } }"""));
        var text = string.Join("\n", Entities(results).SelectMany(e => (e.Properties ?? new Dictionary<string, string>()).Values.Append(e.Description ?? "").Append(e.Signature ?? ""))
            .Concat(Relations(results).SelectMany(r => (r.Properties ?? new Dictionary<string, string>()).Values.Append(r.ToKey))));
        Assert.DoesNotContain("SECRET", text, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Package_manager_credentials_files_are_never_indexed()
    {
        foreach (var path in new[] { "nuget.config", "NuGet.Config", "src/nuget.config", ".npmrc", ".yarnrc", ".yarnrc.yml", "pip.conf", ".cargo/credentials.toml", ".m2/settings.xml", ".pypirc" })
            Assert.True(SensitiveFiles.IsSensitive(path), path);
        foreach (var path in new[] { "package.json", "Shop.sln", "src/App/App.csproj", "Directory.Packages.props", "pom.xml", "go.mod", "Cargo.toml", "pyproject.toml" })
            Assert.False(SensitiveFiles.IsSensitive(path), path);
    }

    [Fact]
    public void Manifest_files_are_detected_and_indexed_as_configuration()
    {
        foreach (var path in new[] { "Shop.sln", "Shop.slnx", "a/A.csproj", "a/A.fsproj", "a/A.vbproj", "Directory.Build.props", "Directory.Packages.props", "package.json",
                     "pnpm-workspace.yaml", "pubspec.yaml", "melos.yaml", "go.mod", "go.work", "Cargo.toml", "pom.xml", "settings.gradle", "settings.gradle.kts",
                     "app/build.gradle", "app/build.gradle.kts", "pyproject.toml" })
            Assert.True(BuildManifestFiles.IsManifest(path), path);
        foreach (var path in new[] { "src/Program.cs", "tsconfig.json", "compose.yaml", "Directory.Build.targets", "nuget.config" })
            Assert.False(BuildManifestFiles.IsManifest(path), path);
        Assert.Equal("msbuild", SourceLanguages.ForPath("src/A/A.csproj")?.Id);
        Assert.Equal("solution", SourceLanguages.ForPath("Shop.slnx")?.Id);
        Assert.Equal("gomod", SourceLanguages.ForPath("svc/go.work")?.Id);
        Assert.Equal("maven", SourceLanguages.ForPath("pom.xml")?.Id);
        Assert.True(SourceLanguages.IsWellKnownFileName("svc/go.mod"));
        Assert.Contains(".csproj", SourceLanguages.BuildManifestExtensions);
        Assert.Contains(".slnx", SourceLanguages.GenericCodeExtensions);
    }

    [Fact]
    public void Equal_names_in_different_directories_get_distinct_keys()
    {
        var results = Analyze(("samples/App/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />"), ("src/App/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />"),
            ("src/Host/Host.csproj", """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><ProjectReference Include="..\App\App.csproj" /></ItemGroup></Project>"""));
        Module(results, "module:app@samples/app");
        Module(results, "module:app@src/app");
        Assert.True(Has(results, "module:host", RelationKinds.DependsOn, "module:app@src/app"));
    }
}
