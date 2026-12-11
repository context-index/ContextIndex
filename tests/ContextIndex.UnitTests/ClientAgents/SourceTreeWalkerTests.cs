// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;

namespace ContextIndex.UnitTests.ClientAgents;

/// <summary>The shared tree walk and the selection rules as the client agent uses them (rules received as JSON from the server).</summary>
public sealed class SourceTreeWalkerTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ci-walker-" + Guid.NewGuid().ToString("N")[..8]);

    public SourceTreeWalkerTests()
    {
        Write("README.md", "# Readme\n");
        Write("src/App.cs", "class App {}\n");
        Write("src/.gitignore", "generated/\n*.tmp\n[z-a]\n");
        Write("src/generated/Gen.cs", "class Gen {}\n");
        Write("src/notes.tmp", "x");
        Write("src/big.cs", new string('x', 4096));
        Write(".git/config", "[core]\n");
        Write("node_modules/lib/index.js", "module.exports = 1;\n");
        Write(".env", "TOKEN=1\n");
        Write("docs/guide.md", "# Guide\n");
    }

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private void Write(string relative, string content)
    {
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static FileSelectionRules AgentRules(SourceKind kind)
    {
        // The agent receives the server's selection as JSON (hello) and builds the same rules from it.
        var json = JsonSerializer.Serialize(FileSelectionSettings.From(new SystemSettings()), ClientAgentJsonContext.Default.FileSelectionSettings);
        var settings = JsonSerializer.Deserialize(json, ClientAgentJsonContext.Default.FileSelectionSettings)!;
        return FileSelectionRules.Create(settings, kind);
    }

    private SourceTreeWalkResult Walk(FileSelectionRules rules, bool respectGitIgnore = true, long maxBytes = 1024, Func<string, FileInfo, string?>? skip = null) =>
        SourceTreeWalker.Walk(root, new SourceTreeWalkOptions
        {
            IsIncluded = rules.IsIncluded, IsDirectoryExcluded = rules.IsDirectoryExcluded, RespectGitIgnore = respectGitIgnore, MaxFileSizeBytes = maxBytes, SkipReason = skip,
        }, TestContext.Current.CancellationToken);

    [Fact]
    public void Walk_applies_gitignore_exclusions_sensitive_files_and_size()
    {
        var result = Walk(AgentRules(SourceKind.Mixed));
        Assert.Equal(["README.md", "docs/guide.md", "src/App.cs"], result.Entries.Select(e => e.RelativePath).Order(StringComparer.Ordinal));
        var skipped = Assert.Single(result.Skipped);
        Assert.Equal(("src/big.cs", 4096L, "size"), (skipped.RelativePath, skipped.SizeBytes, skipped.Reason));
        Assert.Empty(result.Warnings);
        Assert.Single(result.Notices); // the invalid "[z-a]" line of src/.gitignore
        Assert.All(result.Entries, e => Assert.Null(e.ChangeToken));
    }

    [Fact]
    public void Gitignore_can_be_ignored()
    {
        var result = Walk(AgentRules(SourceKind.Mixed), respectGitIgnore: false, maxBytes: long.MaxValue);
        Assert.Contains(result.Entries, e => e.RelativePath == "src/generated/Gen.cs");
        Assert.Contains(result.Entries, e => e.RelativePath == "src/big.cs");
        Assert.DoesNotContain(result.Entries, e => e.RelativePath.StartsWith(".git/", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Entries, e => e.RelativePath.StartsWith("node_modules/", StringComparison.Ordinal));
        Assert.Empty(result.Notices);
    }

    [Fact]
    public void Skip_reason_reports_a_file_instead_of_listing_it()
    {
        var result = Walk(AgentRules(SourceKind.Mixed), skip: (rel, _) => rel == "docs/guide.md" ? "placeholder" : null);
        Assert.DoesNotContain(result.Entries, e => e.RelativePath == "docs/guide.md");
        Assert.Contains(result.Skipped, s => s is { RelativePath: "docs/guide.md", Reason: "placeholder" });
    }

    [Fact]
    public void Linked_directories_are_not_followed()
    {
        var outside = root + "-outside";
        Directory.CreateDirectory(outside);
        try
        {
            File.WriteAllText(Path.Combine(outside, "canary.md"), "OUTSIDE\n");
            try { Directory.CreateSymbolicLink(Path.Combine(root, "linked"), outside); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Assert.Skip("Creating a symbolic link needs a privilege on this machine."); }
            var result = Walk(AgentRules(SourceKind.Mixed));
            Assert.DoesNotContain(result.Entries, e => e.RelativePath.StartsWith("linked", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public void Cancellation_stops_the_walk() =>
        Assert.Throws<OperationCanceledException>(() => SourceTreeWalker.Walk(root, new SourceTreeWalkOptions { IsIncluded = _ => true }, new CancellationToken(canceled: true)));

    [Fact]
    public void Relative_paths_use_forward_slashes() =>
        Assert.Equal("src/generated/Gen.cs", SourceTreeWalker.Relative(root, Path.Combine(root, "src", "generated", "Gen.cs")));

    [Theory]
    [InlineData(SourceKind.Code, "src/App.cs", true)]
    [InlineData(SourceKind.Code, "README.md", true)]
    [InlineData(SourceKind.Code, "Dockerfile", true)]
    [InlineData(SourceKind.Code, "docs/manual.pdf", false)]
    [InlineData(SourceKind.Documentation, "src/App.cs", false)]
    [InlineData(SourceKind.Documentation, "schema.sql", true)]
    [InlineData(SourceKind.Documentation, "Dockerfile", false)]
    [InlineData(SourceKind.Mixed, "src/App.cs", true)]
    [InlineData(SourceKind.Mixed, ".env", false)]
    [InlineData(SourceKind.Mixed, "node_modules/x/index.js", false)]
    public void Rules_select_by_kind(SourceKind kind, string path, bool included) =>
        Assert.Equal(included, AgentRules(kind).IsIncluded(path));

    [Fact]
    public void Folder_patterns_and_extensions_are_applied_after_the_server_patterns()
    {
        var settings = FileSelectionSettings.From(new SystemSettings());
        var rules = FileSelectionRules.Create(settings, SourceKind.Mixed, includeExtensions: ["MD", ".cs"], excludePatterns: ["legacy/", "!keep.md", "*.md"], ignoreCase: false);
        Assert.Equal([".cs", ".md"], rules.Extensions.Order(StringComparer.Ordinal));
        Assert.True(rules.IsIncluded("src/App.cs"));
        Assert.False(rules.IsIncluded("docs/guide.md"));
        Assert.False(rules.IsIncluded("Dockerfile")); // an explicit extension list is literal
        Assert.True(rules.IsDirectoryExcluded("legacy"));
        Assert.Equal(ContextIndex.Core.Knowledge.Certainty.Verified, rules.FactCertaintyFor("src/App.cs"));
        Assert.Equal(ContextIndex.Core.Knowledge.Certainty.Documented, rules.FactCertaintyFor("docs/guide.md"));
        Assert.Empty(rules.PatternErrors);
    }
}
