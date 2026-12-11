// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Code;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using static ContextIndex.UnitTests.Analyzers.Code.CodeTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Code;

public sealed class ConfigFileAnalyzerTests
{
    private static readonly string Compose = Lines(
        "version: \"3.9\"",          // 1
        "services:",                 // 2
        "  web:",                    // 3
        "    image: nginx",          // 4
        "    environment:",          // 5
        "      - KEY=value",         // 6
        "  db:",                     // 7
        "    image: postgres",       // 8
        "    command: |",            // 9
        "      postgres -c x: y",    // 10
        "      other: line",         // 11
        "volumes:",                  // 12
        "  data: {}");               // 13

    [Fact]
    public void Yaml_keys_become_sections_and_key_path_chunks()
    {
        var analysis = AnalyzeConfig("compose.yaml", Compose);
        Assert.Contains(analysis.Sections, s => s is { Title: "services", Level: 1, StartLine: 2, EndLine: 11 });
        Assert.Contains(analysis.Sections, s => s is { Title: "web", Level: 2, StartLine: 3, EndLine: 6 });
        Assert.Contains(analysis.Sections, s => s is { Title: "db", Level: 2, StartLine: 7, EndLine: 11 });
        Assert.Contains(analysis.Sections, s => s is { Title: "volumes", Level: 1, StartLine: 12, EndLine: 13 });
        Assert.DoesNotContain(analysis.Sections, s => s.Title is "other" or "postgres -c x"); // block scalar content
        Assert.Empty(analysis.Entities);
        analysis.ChunksAreOrderedAndDisjoint();
    }

    [Fact]
    public void Yaml_list_items_are_named_by_their_first_value()
    {
        var analysis = AnalyzeConfig(".github/workflows/ci.yml", Lines(
            "jobs:",
            "  build:",
            "    steps:",
            "    - name: Checkout",
            "      uses: actions/checkout@v4",
            "    - name: Test",
            "      run: dotnet test",
            "on: push"));
        Assert.Contains(analysis.Sections, s => s is { Title: "build", Level: 2, StartLine: 2, EndLine: 7 });
        Assert.Contains(analysis.Sections, s => s is { Title: "on", Level: 1, StartLine: 8 });
    }

    [Fact]
    public void Json_objects_and_arrays_with_comments()
    {
        var analysis = AnalyzeConfig("package.json", Lines(
            "{",                              // 1
            "  // comment",                   // 2
            "  \"name\": \"shop\",",          // 3
            "  \"scripts\": {",               // 4
            "    \"build\": \"tsc\",",        // 5
            "    \"test\": \"vitest {\"",     // 6
            "  },",                           // 7
            "  \"dependencies\": {",          // 8
            "    \"react\": \"^18.0.0\"",     // 9
            "  },",                           // 10
            "  \"files\": [{ \"a\": 1 },",    // 11
            "    { \"b\": 2 }]",              // 12
            "}"));
        // Sections and JSON value entities are addressed by JSON Pointer.
        Assert.Contains(analysis.Sections, s => s is { Title: "/name", Level: 1, StartLine: 3, EndLine: 3 });
        Assert.Contains(analysis.Sections, s => s is { Title: "/scripts", Level: 1, StartLine: 4, EndLine: 7 });
        Assert.Contains(analysis.Sections, s => s is { Title: "/dependencies", Level: 1, StartLine: 8, EndLine: 10 });
        Assert.Contains(analysis.Sections, s => s is { Title: "/files", Level: 1, StartLine: 11, EndLine: 12 });
        Assert.Contains(analysis.Sections, s => s is { Title: "/files/1", Level: 2, StartLine: 12 });
        var build = Assert.Single(analysis.Entities, e => e.QualifiedName == "/scripts/build");
        Assert.Equal(EntityKinds.JsonValue, build.Kind);
        Assert.Equal("build", build.Name);
        Assert.Equal("string", build.Properties!["type"]);
        Assert.Equal("tsc", build.Properties["value"]);
        Assert.Equal(5, build.StartLine);
        Assert.Equal(EntityKey.JsonValue(EntityKey.Document("src", "package.json"), "/scripts"), build.ContainerKey);
    }

    [Fact]
    public void Large_entries_are_split_at_their_children_with_the_key_path()
    {
        var padding = new string('x', 180);
        var yaml = new List<string> { "services:" };
        for (var i = 1; i <= 4; i++) yaml.AddRange(["  svc" + i + ":", "    image: app" + i, "    command: " + padding, "    steps:", "    - name: step" + i, "      run: " + padding]);
        yaml.Add("volumes: {}");
        var analysis = AnalyzeConfig("compose.yaml", Lines([.. yaml]), target: 300);
        Assert.Contains(analysis.Chunks!, c => c.HeadingPath == "services > svc3" && c.StartLine == 14);
        Assert.Contains(analysis.Chunks!, c => c.HeadingPath?.StartsWith("services > svc4", StringComparison.Ordinal) == true);
        analysis.ChunksAreOrderedAndDisjoint();
        Assert.All(analysis.Chunks!, c => Assert.True(c.Text.Length <= 600));

        var json = new List<string> { "{", "  \"name\": \"shop\",", "  \"dependencies\": {" };
        for (var i = 0; i < 40; i++) json.Add($"    \"package-{i}\": \"^1.0.0-{padding[..20]}\",");
        json.Add("    \"last\": \"1\"");
        json.AddRange(["  },", "  \"scripts\": { \"build\": \"" + padding + "\" }", "}"]);
        var package = AnalyzeConfig("package.json", Lines([.. json]), target: 300);
        // JSON: the streaming structure analyzer cuts at values; each chunk names the JSON Pointer where it starts (and ends).
        Assert.Contains(package.Chunks!, c => c.HeadingPath?.StartsWith("/dependencies/package-", StringComparison.Ordinal) == true);
        Assert.Contains(package.Chunks!, c => c.HeadingPath?.Contains(" … /dependencies/package-", StringComparison.Ordinal) == true);
        Assert.Equal(Lines([.. json]), string.Concat(package.Chunks!.Select(c => c.Text)));
        package.ChunksAreOrderedAndDisjoint();
    }

    [Fact]
    public void Invalid_json_falls_back_to_paragraph_chunks()
    {
        var analysis = AnalyzeConfig("broken.json", Lines("{ name: 1,", "", "  oops"));
        Assert.NotEmpty(analysis.Chunks!);
        Assert.Empty(analysis.Sections);
    }

    [Fact]
    public void Toml_tables_keys_and_multiline_values()
    {
        var analysis = AnalyzeConfig("Cargo.toml", Lines(
            "[package]",                                  // 1
            "name = \"shop\"",                            // 2
            "description = \"\"\"",                       // 3
            "multi = line",                               // 4
            "\"\"\"",                                     // 5
            "",                                           // 6
            "[dependencies]",                             // 7
            "serde = { version = \"1\", features = [",    // 8
            "  \"derive\",",                              // 9
            "] }",                                        // 10
            "",                                           // 11
            "[[bin]]",                                    // 12
            "name = \"cli\"",                             // 13
            "[tool.ruff.lint]",                           // 14
            "select = [\"E\"]"));                         // 15
        Assert.Contains(analysis.Sections, s => s is { Title: "package", Level: 1, StartLine: 1, EndLine: 5 });
        Assert.Contains(analysis.Sections, s => s is { Title: "description", Level: 2, StartLine: 3, EndLine: 5 });
        Assert.DoesNotContain(analysis.Sections, s => s.Title == "multi");
        Assert.Contains(analysis.Sections, s => s is { Title: "dependencies", Level: 1, StartLine: 7, EndLine: 10 });
        Assert.Contains(analysis.Sections, s => s is { Title: "bin", Level: 1, StartLine: 12, EndLine: 13 });
        Assert.Contains(analysis.Sections, s => s is { Title: "tool > ruff > lint", Level: 1, StartLine: 14 });
    }

    [Fact]
    public void Ini_sections_and_properties_groups()
    {
        var ini = AnalyzeConfig("setup.cfg", Lines("; settings", "[database]", "host = localhost", "port = 5432", "", "[cache]", "ttl=60"));
        Assert.Contains(ini.Sections, s => s is { Title: "database", Level: 1, StartLine: 2, EndLine: 4 });
        Assert.Contains(ini.Sections, s => s is { Title: "port", Level: 2, StartLine: 4, EndLine: 4 });
        Assert.Contains(ini.Sections, s => s is { Title: "cache", Level: 1, StartLine: 6, EndLine: 7 });
        var properties = AnalyzeConfig("application.properties", Lines("spring.datasource.url=jdbc:x", "spring.datasource.username=sa", "server.port=8080"));
        Assert.Contains(properties.Sections, s => s is { Title: "spring", StartLine: 1, EndLine: 2 });
        Assert.Contains(properties.Sections, s => s is { Title: "server", StartLine: 3, EndLine: 3 });
    }

    [Fact]
    public void Env_templates_are_chunked_by_blocks()
    {
        var analysis = AnalyzeConfig(".env.example", Lines("# Database", "DB_HOST=localhost", "DB_PASSWORD=", "", "# Mail", "SMTP_HOST="));
        Assert.Single(analysis.Chunks!);
        Assert.Empty(analysis.Sections);
    }

    [Fact]
    public void Selection_is_limited_to_configuration_formats()
    {
        var analyzer = new ConfigFileAnalyzer();
        foreach (var path in new[] { "a.yml", "a.yaml", "a.json", "a.jsonc", "a.toml", "a.ini", "a.cfg", "a.conf", "a.properties", ".editorconfig", ".env.example", "x/.env.sample" })
            Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor(path, System.IO.Path.GetExtension(path), 1, SourceKind.Code)), path);
        foreach (var path in new[] { "a.md", "a.cs", "a.ts", "a.txt", ".env", "a.xml" })
            Assert.False(analyzer.CanAnalyze(new SourceFileDescriptor(path, System.IO.Path.GetExtension(path), 1, SourceKind.Code)), path);
    }
}
