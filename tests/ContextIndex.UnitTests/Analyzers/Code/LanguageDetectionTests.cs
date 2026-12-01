// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers;
using ContextIndex.Analyzers.Code;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Text;
using static ContextIndex.UnitTests.Analyzers.Code.CodeTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Code;

public sealed class LanguageDetectionTests
{
    [Theory]
    [InlineData("src/app.ts", "typescript")]
    [InlineData("src/App.TSX", "typescript")]
    [InlineData("index.mjs", "javascript")]
    [InlineData("a/b.pyi", "python")]
    [InlineData("build.gradle", "groovy")]
    [InlineData("Jenkinsfile", "groovy")]
    [InlineData("Dockerfile", "dockerfile")]
    [InlineData("docker/Dockerfile.prod", "dockerfile")]
    [InlineData("app.dockerfile", "dockerfile")]
    [InlineData("Containerfile", "dockerfile")]
    [InlineData("Makefile", "makefile")]
    [InlineData("GNUmakefile", "makefile")]
    [InlineData("rules.mk", "makefile")]
    [InlineData("CMakeLists.txt", "cmake")]
    [InlineData("Gemfile", "ruby")]
    [InlineData("lib/tasks/db.rake", "ruby")]
    [InlineData("include/a.h", "c")]
    [InlineData("src/a.hpp", "cpp")]
    [InlineData("deploy.ps1", "powershell")]
    [InlineData("x.csx", "csharp-script")]
    [InlineData(".editorconfig", "ini")]
    [InlineData(".env.example", "dotenv")]
    [InlineData("compose.yaml", "yaml")]
    [InlineData("a.cs", "csharp")]
    [InlineData("a.dart", "dart")]
    [InlineData("a.sql", "sql")]
    public void Languages_by_name_and_extension(string path, string language) =>
        Assert.Equal(language, SourceLanguages.ForPath(path)?.Id);

    [Theory]
    [InlineData("README")]
    [InlineData(".env")]
    [InlineData("notes.txt")]
    [InlineData("a.unknown")]
    public void Unknown_files_have_no_language(string path) => Assert.Null(SourceLanguages.ForPath(path));

    [Theory]
    [InlineData("#!/usr/bin/env python3", "python")]
    [InlineData("#!/usr/bin/python3.12", "python")]
    [InlineData("#!/bin/bash", "shell")]
    [InlineData("#!/bin/sh -e", "shell")]
    [InlineData("#!/usr/bin/env -S deno run --allow-net", "typescript")]
    [InlineData("#!/usr/bin/env node", "javascript")]
    [InlineData("#!/usr/bin/env ruby", "ruby")]
    [InlineData("#!/usr/bin/env pwsh", "powershell")]
    [InlineData("#!/usr/bin/perl -w", "perl")]
    public void Languages_by_shebang(string line, string language) => Assert.Equal(language, SourceLanguages.ForShebang(line)?.Id);

    [Theory]
    [InlineData("# comment")]
    [InlineData("#!/usr/bin/env unknown-tool")]
    [InlineData("")]
    public void Not_a_known_shebang(string line) => Assert.Null(SourceLanguages.ForShebang(line));

    [Fact]
    public void Extensionless_scripts_only_in_script_directories()
    {
        Assert.True(SourceLanguages.IsExtensionlessScript("scripts/deploy"));
        Assert.True(SourceLanguages.IsExtensionlessScript("tools/script/bootstrap"));
        Assert.True(SourceLanguages.IsExtensionlessScript(".husky/pre-commit"));
        Assert.False(SourceLanguages.IsExtensionlessScript("deploy"));
        Assert.False(SourceLanguages.IsExtensionlessScript("src/deploy"));
        Assert.False(SourceLanguages.IsExtensionlessScript("scripts/deploy.sh"));
    }

    [Fact]
    public void Code_kinds_contain_the_languages_but_not_configuration_formats()
    {
        Assert.Contains("csharp", SourceLanguages.CodeKinds);
        Assert.Contains("typescript", SourceLanguages.CodeKinds);
        Assert.Contains("dockerfile", SourceLanguages.CodeKinds);
        Assert.Contains("batch", SourceLanguages.CodeKinds);
        Assert.DoesNotContain("yaml", SourceLanguages.CodeKinds);
        Assert.Contains("yaml", SourceLanguages.ConfigurationKinds);
        Assert.DoesNotContain(".cs", SourceLanguages.GenericCodeExtensions);
        Assert.DoesNotContain(".sql", SourceLanguages.GenericCodeExtensions);
        Assert.DoesNotContain(".dart", SourceLanguages.GenericCodeExtensions);
        Assert.Contains(".ts", SourceLanguages.GenericCodeExtensions);
        Assert.Contains(".yaml", SourceLanguages.GenericCodeExtensions);
        // Every extension must be valid for the settings (a dot plus letters/digits, at most 16 characters).
        Assert.All(SourceLanguages.GenericCodeExtensions, e => Assert.Matches("^\\.[A-Za-z0-9]{1,15}$", e));
    }

    [Theory]
    [InlineData(".env", true)]
    [InlineData("config/.env.local", true)]
    [InlineData(".env.production", true)]
    [InlineData("prod.env", true)]
    [InlineData("certs/server.key", true)]
    [InlineData("certs/server.pem", true)]
    [InlineData("keystore.jks", true)]
    [InlineData("signing.pfx", true)]
    [InlineData("home/.ssh/config", true)]
    [InlineData("id_rsa", true)]
    [InlineData("id_ed25519.pub", true)]
    [InlineData(".npmrc", true)]
    [InlineData(".pypirc", true)]
    [InlineData("credentials.json", true)]
    [InlineData("secrets.yaml", true)]
    [InlineData("config/app.secrets.json", true)]
    [InlineData("client_secret.json", true)]
    [InlineData("prod.tfvars", true)]
    [InlineData("terraform.tfstate", true)]
    [InlineData("local.settings.json", true)]
    [InlineData(".env.example", false)]
    [InlineData(".env.sample", false)]
    [InlineData(".env.template", false)]
    [InlineData("secrets.example.json", false)]
    [InlineData("src/SecretRedactor.cs", false)]
    [InlineData("src/secret_manager.py", false)]
    [InlineData("appsettings.json", false)]
    [InlineData("package.json", false)]
    [InlineData("docs/keys.md", false)]
    public void Secret_files_are_recognized(string path, bool sensitive) => Assert.Equal(sensitive, SensitiveFiles.IsSensitive(path));

    [Fact]
    public void Dedicated_analyzers_keep_their_files()
    {
        // For every format with a dedicated analyzer, the set of applicable built-in analyzers is unchanged (the new ones never apply).
        var analyzers = BuiltInAnalyzers.ContentAnalyzers();
        var generic = analyzers.Where(a => a is GenericCodeAnalyzer or ConfigFileAnalyzer).ToList();
        Assert.Equal(2, generic.Count);
        foreach (var path in new[] { "a.cs", "a.dart", "a.sql", "a.md", "a.markdown", "a.txt", "a.text", "a.html", "a.htm", "a.svg", "a.mmd", "a.mermaid" })
        {
            var descriptor = new SourceFileDescriptor(path, System.IO.Path.GetExtension(path), 10, SourceKind.Mixed);
            Assert.DoesNotContain(generic, a => a.CanAnalyze(descriptor));
            Assert.Contains(analyzers, a => a.CanAnalyze(descriptor));
        }
        // CMakeLists.txt moves from plain text to the code analyzer.
        var cmake = new SourceFileDescriptor("CMakeLists.txt", ".txt", 10, SourceKind.Code);
        Assert.Equal(["code"], analyzers.Where(a => a.CanAnalyze(cmake)).Select(a => a.Id));
    }
}

public sealed class CodeScannerTests
{
    private static readonly SyntaxSpec CLike = new() { LineComments = ["//"], BlockComments = [("/*", "*/")], Quotes = ['"', '\''], CharLiterals = true };

    [Fact]
    public void Comments_and_strings_are_masked_with_exact_columns()
    {
        var source = CodeScanner.Scan("int a = 1; // { comment\nchar* s = \"} x\"; /* {\n } */ int b;\n", CLike);
        Assert.Equal(4, source.LineCount);
        Assert.Equal("int a = 1;           ", source.Code[0][..21]);
        Assert.Equal("char* s = \"   \";    ", source.Code[1][..20]);
        Assert.Equal("char* s = \"} x\";    ", source.NoComments[1][..20]);
        Assert.Equal("      int b;", source.Code[2]); // " } */" masked
        Assert.True(source.StartsInLiteral[2]);
        Assert.Equal(source.Lines[1].Length, source.Code[1].Length);
    }

    [Fact]
    public void Rust_lifetimes_are_not_char_literals()
    {
        var source = CodeScanner.Scan("fn f<'a>(x: &'a str) -> char { '{' }\n", CLike);
        Assert.Contains("fn f<'a>(x: &'a str) -> char {", source.Code[0], StringComparison.Ordinal);
        Assert.EndsWith("' ' }", source.Code[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Javascript_templates_and_regex_literals()
    {
        var js = new SyntaxSpec { LineComments = ["//"], BlockComments = [("/*", "*/")], Quotes = ['"', '\''], MultilineQuotes = ['`'], RegexLiterals = true };
        var source = CodeScanner.Scan("const a = `x {\n}`; const r = /['{]/g; const d = a / 2 / b;\n", js);
        Assert.Equal("const a = `   ", source.Code[0]);
        Assert.StartsWith(" `; const r = /    /g; const d = a / 2 / b;", source.Code[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Shell_hash_needs_whitespace_and_heredocs_need_a_terminator()
    {
        var shell = new SyntaxSpec { LineComments = ["#"], HashCommentNeedsSpace = true, Quotes = ['"', '\''], RawQuotes = ['\''], Heredocs = true };
        var source = CodeScanner.Scan("echo ${#x} $# # real\ncat <<EOF\nf() {\nEOF\nlist << CONST\n", shell);
        Assert.Equal("echo ${#x} $#       ", source.Code[0]);
        Assert.Equal("", source.Code[2].Trim());
        Assert.Equal("list << CONST", source.Code[4]); // no terminator line: not a heredoc
    }

    [Fact]
    public void Garbage_input_never_throws()
    {
        var random = new Random(42);
        var alphabet = "{}()[]\"'`/\\*#<>-=:;\n \tabcXYZ$@!|&%~^.,0123456789";
        var profiles = new[] { "typescript", "python", "java", "kotlin", "go", "rust", "php", "ruby", "swift", "cpp", "shell", "powershell", "lua", "perl", "dockerfile", "makefile", "cmake" };
        for (var round = 0; round < 60; round++)
        {
            var chars = new char[random.Next(0, 3000)];
            for (var i = 0; i < chars.Length; i++) chars[i] = alphabet[random.Next(alphabet.Length)];
            var content = new string(chars);
            var language = profiles[round % profiles.Length];
            var extension = SourceLanguages.Get(language)!.Extensions.FirstOrDefault() ?? "";
            var path = extension.Length == 0 ? "Dockerfile" : "f" + extension;
            if (language == "makefile") path = "Makefile";
            var analysis = Raw(Context(path), path, content);
            Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity >= DiagnosticSeverity.Warning);
            Assert.All(analysis.Entities, e => Assert.True(e.StartLine >= 1 && e.EndLine >= e.StartLine, $"{language}: {e.Key} {e.StartLine}-{e.EndLine}"));
            analysis.ChunksAreOrderedAndDisjoint();
            foreach (var config in new[] { "f.yaml", "f.json", "f.toml", "f.ini" })
            {
                var result = AnalyzeConfig(config, content);
                result.ChunksAreOrderedAndDisjoint();
            }
        }
    }

    [Fact]
    public void Large_files_are_analyzed_quickly_and_chunks_respect_the_size_limits()
    {
        var builder = new System.Text.StringBuilder();
        for (var i = 0; i < 4000; i++)
        {
            builder.Append("export function handler").Append(i).Append("(event: Event): number {\n");
            builder.Append("  const value = event.detail * ").Append(i).Append("; // {\n");
            builder.Append("  return value;\n}\n\n");
        }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var analysis = Analyze("src/handlers.ts", builder.ToString(), target: 1200);
        watch.Stop();
        Assert.Equal(4001, analysis.Entities.Count); // functions + the library
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"took {watch.Elapsed}");
        Assert.All(analysis.Chunks!, c => Assert.True(c.Text.Length <= 2400, $"chunk {c.StartLine}-{c.EndLine} has {c.Text.Length} characters"));
        analysis.ChunksAreOrderedAndDisjoint();
    }

    [Fact]
    public void Facts_use_the_context_certainty()
    {
        var context = Context("docs/sample.py", certainty: Certainty.Documented);
        var analysis = Raw(context, "docs/sample.py", "import os\nclass A(B):\n    pass\n");
        Assert.All(analysis.Entities, e => Assert.Equal(Certainty.Documented, e.Certainty));
        Assert.All(analysis.Relations, r => Assert.Equal(Certainty.Documented, r.Certainty));
    }
}
