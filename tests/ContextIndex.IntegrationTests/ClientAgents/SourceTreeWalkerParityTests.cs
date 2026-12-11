// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Text.Json;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Connectors;
using ContextIndex.Modules.Indexing.FileSelection;
using ContextIndex.Modules.Projects;

namespace ContextIndex.IntegrationTests.ClientAgents;

/// <summary>
/// Parity of the tree walk on a fixture tree (nested .gitignore files, an invalid pattern, .git, dependency folders, sensitive files, an
/// oversized file, a linked directory): the <see cref="FileSystemConnector"/>, the shared <see cref="SourceTreeWalker"/> fed with the rules
/// the client agent builds, and a frozen copy of the connector's scan as it was before the extraction list and skip the same files.
/// </summary>
public sealed class SourceTreeWalkerParityTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ci-walk-parity-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string outside;
    private readonly bool linked;

    public SourceTreeWalkerParityTests()
    {
        outside = root + "-outside";
        Write("README.md", "# Readme\n");
        Write("Dockerfile", "FROM scratch\n");
        Write(".gitignore", "*.log\n/dist/\n!keep.log\n[z-a]\n");
        Write("app.log", "log");
        Write("keep.log", "kept by negation, but .log is not a selected extension");
        Write("dist/bundle.js", "x");
        Write("src/App.cs", "class App {}\n");
        Write("src/App.Designer.cs", "partial class App {}\n");
        Write("src/.gitignore", "generated/\n*.tmp.cs\n");
        Write("src/generated/Gen.cs", "class Gen {}\n");
        Write("src/Scratch.tmp.cs", "class S {}\n");
        Write("src/deep/a/b/c/Deep.cs", "class Deep {}\n");
        Write("src/deep/a/.gitignore", "!*.tmp.cs\nc/\n");
        Write("src/deep/a/Keep.tmp.cs", "class K {}\n");
        Write("src/big.cs", new string('x', 5000));
        Write("scripts/deploy", "#!/bin/sh\necho\n");
        Write("docs/guide.md", "# Guide\n");
        Write("docs/Überblick.md", "# Überblick\n");
        Write("docs/manual.pdf", "%PDF-1.4\n");
        Write(".git/config", "[core]\n");
        Write(".git/HEAD.md", "ref\n");
        Write("node_modules/lib/index.js", "module.exports = 1;\n");
        Write("bin/Debug/App.cs", "class Built {}\n");
        Write(".env", "TOKEN=1\n");
        Write("config/id_rsa", "key\n");
        Write("empty/.gitkeep", "");
        Directory.CreateDirectory(Path.Combine(outside, "inner"));
        File.WriteAllText(Path.Combine(outside, "inner", "Canary.cs"), "class Canary {}\n");
        linked = TryLink(Path.Combine(root, "src", "linked"), outside);
    }

    public void Dispose()
    {
        foreach (var directory in new[] { root, outside })
        {
            try { Directory.Delete(directory, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private void Write(string relative, string content)
    {
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>A directory link: a junction on Windows (no privilege needed), a symbolic link elsewhere.</summary>
    private static bool TryLink(string link, string target)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                Directory.CreateSymbolicLink(link, target);
                return true;
            }
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{link}\" \"{target}\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            })!;
            process.WaitForExit(10_000);
            return process.ExitCode == 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    [Theory]
    [InlineData(SourceKind.Mixed, true)]
    [InlineData(SourceKind.Mixed, false)]
    [InlineData(SourceKind.Code, true)]
    [InlineData(SourceKind.Documentation, true)]
    public async Task Connector_walker_and_frozen_scan_list_the_same_files(SourceKind kind, bool respectGitIgnore)
    {
        var settings = new SystemSettings();
        var folder = new SourceFolder { Name = "fixture", Path = root, Kind = kind, GitMode = GitMode.None, RespectGitIgnore = respectGitIgnore, ExcludePatterns = ["docs/manual.pdf"] };
        var filter = FileFilter.Create(folder, settings);
        var options = new SourceScanOptions { IsIncluded = filter.IsIncluded, IsDirectoryExcluded = filter.IsDirectoryExcluded, MaxFileSizeBytes = 4096, WorkDirectory = root };

        var connector = await new FileSystemConnector().ScanAsync(folder, options, TestContext.Current.CancellationToken);
        var frozen = FrozenScan.Scan(folder, options, TestContext.Current.CancellationToken);

        // The agent: rules from the server's selection sent as JSON, then the shared walk.
        var json = JsonSerializer.Serialize(FileSelectionSettings.From(settings), ClientAgentJsonContext.Default.FileSelectionSettings);
        var rules = FileSelectionRules.Create(JsonSerializer.Deserialize(json, ClientAgentJsonContext.Default.FileSelectionSettings)!, kind, folder.IncludeExtensions, folder.ExcludePatterns);
        var agent = SourceTreeWalker.Walk(root, new SourceTreeWalkOptions
        {
            IsIncluded = rules.IsIncluded, IsDirectoryExcluded = rules.IsDirectoryExcluded, RespectGitIgnore = respectGitIgnore, MaxFileSizeBytes = 4096,
        }, TestContext.Current.CancellationToken);

        Assert.NotEmpty(frozen.Entries);
        Assert.Equal(frozen.Entries, connector.Entries);
        Assert.Equal(frozen.Entries, agent.Entries);
        Assert.Equal(frozen.Skipped, connector.Skipped);
        Assert.Equal(frozen.Skipped, agent.Skipped);
        Assert.Equal(frozen.Warnings, connector.Warnings);
        Assert.Equal(frozen.Warnings, agent.Warnings);
        Assert.Equal(frozen.Notices, connector.Notices);
        Assert.Equal(frozen.Notices, agent.Notices);
        Assert.Equal(ContextIndex.Infrastructure.Git.GitRepositoryProbe.NotRepository, connector.Revision);

        var listed = connector.Entries.Select(e => e.RelativePath).ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain(listed, p => p.StartsWith(".git/", StringComparison.Ordinal) || p.StartsWith("node_modules/", StringComparison.Ordinal) || p.StartsWith("src/linked", StringComparison.Ordinal));
        Assert.DoesNotContain(".env", listed);
        Assert.DoesNotContain("config/id_rsa", listed);
        Assert.DoesNotContain("docs/manual.pdf", listed);
        if (kind != SourceKind.Documentation)
        {
            Assert.Contains("src/App.cs", listed);
            Assert.Equal(respectGitIgnore, !listed.Contains("src/generated/Gen.cs"));
            Assert.Equal(respectGitIgnore, !listed.Contains("src/Scratch.tmp.cs"));
            Assert.Contains("src/deep/a/Keep.tmp.cs", listed); // re-included by the nested .gitignore
            Assert.Equal(respectGitIgnore, !listed.Contains("src/deep/a/b/c/Deep.cs"));
            Assert.Contains(connector.Skipped, s => s.RelativePath == "src/big.cs");
        }
        if (kind != SourceKind.Code) Assert.Contains("docs/Überblick.md", listed);
        Assert.Equal(respectGitIgnore ? 1 : 0, connector.Notices.Count); // the invalid "[z-a]" line
        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux()) Assert.True(linked, "the fixture's directory link could not be created");
    }

    [Fact]
    public void Kind_from_manifest_paths_matches_the_kind_from_the_folder()
    {
        // The folder detection follows directory links (the walk does not): compare without the fixture's link.
        var link = Path.Combine(root, "src", "linked");
        if (Directory.Exists(link)) Directory.Delete(link);
        var fromFolder = SourceKindDetector.Detect(root);
        var paths = SourceTreeWalker.Walk(root, new SourceTreeWalkOptions { IsIncluded = _ => true, RespectGitIgnore = false, MaxFileSizeBytes = long.MaxValue }, TestContext.Current.CancellationToken)
            .Entries.Select(e => e.RelativePath).Where(p => !p.StartsWith("src/linked", StringComparison.Ordinal));
        var fromPaths = SourceKindDetector.Detect(paths);
        Assert.Equal(fromFolder, fromPaths);
    }

    [Theory]
    [InlineData(new[] { "a.cs", "b.cs", "c.cs", "d.cs", "e.cs", "readme.md" }, SourceKind.Code)]
    [InlineData(new[] { "a.md", "b.md", "c.md", "d.md", "e.md", "x.cs" }, SourceKind.Documentation)]
    [InlineData(new[] { "a.md", "b.md", "x.cs", "y.cs" }, SourceKind.Mixed)]
    [InlineData(new[] { "logo.png", "data.bin" }, SourceKind.Mixed)]
    [InlineData(new[] { "README.md", "node_modules/p/a.js", "node_modules/p/b.js", ".venv/x.py", "bin/y.cs", ".hidden/z.cs" }, SourceKind.Documentation)]
    public void Kind_from_paths_skips_dependency_and_hidden_folders(string[] paths, SourceKind expected) =>
        Assert.Equal(expected, SourceKindDetector.Detect(paths).Kind);

    /// <summary>
    /// The scan loop of <c>FileSystemConnector.ScanAsync</c> as it was before it moved to <see cref="SourceTreeWalker"/> (commit 6f2b70e2),
    /// kept verbatim as the reference of the parity test. Do not change it to follow later changes of the walk.
    /// </summary>
    private static class FrozenScan
    {
        public static SourceSnapshot Scan(SourceFolder folder, SourceScanOptions options, CancellationToken cancellationToken)
        {
            var root = Path.GetFullPath(folder.Path);
            var entries = new List<SourceEntry>();
            var skipped = new List<SkippedSourceEntry>();
            var warnings = new List<string>();
            var ignore = new IgnoreMatcher(ignoreCase: OperatingSystem.IsWindows());
            var pending = new Stack<string>();
            pending.Push(root);
            var enumeration = new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint, RecurseSubdirectories = false };
            while (pending.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var directory = pending.Pop();
                var relativeDirectory = Relative(root, directory);
                if (folder.RespectGitIgnore)
                {
                    var gitignore = Path.Combine(directory, ".gitignore");
                    if (File.Exists(gitignore))
                    {
                        try { ignore.Add(File.ReadAllLines(gitignore), relativeDirectory); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { warnings.Add($"Cannot read {Relative(root, gitignore)}: {ex.Message}"); }
                    }
                }
                string[] subdirectories;
                string[] files;
                try
                {
                    subdirectories = Directory.GetDirectories(directory, "*", enumeration);
                    files = Directory.GetFiles(directory, "*", enumeration);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    warnings.Add($"Cannot read directory '{relativeDirectory}': {ex.Message}");
                    continue;
                }
                foreach (var sub in subdirectories.OrderBy(s => s, StringComparer.Ordinal))
                {
                    var rel = Relative(root, sub);
                    var name = Path.GetFileName(sub);
                    if (name is ".git" || options.IsDirectoryExcluded(rel) || ignore.IsIgnored(rel, isDirectory: true)) continue;
                    pending.Push(sub);
                }
                foreach (var file in files)
                {
                    var rel = Relative(root, file);
                    if (!options.IsIncluded(rel) || ignore.IsIgnored(rel)) continue;
                    FileInfo info;
                    try { info = new FileInfo(file); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { warnings.Add($"Cannot stat '{rel}': {ex.Message}"); continue; }
                    if (info.Length > options.MaxFileSizeBytes)
                    {
                        skipped.Add(new SkippedSourceEntry(rel, info.Length, SkippedSourceEntry.TooLarge));
                        continue;
                    }
                    entries.Add(new SourceEntry(rel, info.Length, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero), null, false));
                }
            }
            return new SourceSnapshot(ContextIndex.Infrastructure.Git.GitRepositoryProbe.NotRepository, entries, warnings) { Notices = ignore.Errors.ToList(), Skipped = skipped };
        }

        private static string Relative(string root, string path)
        {
            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            return relative == "." ? "" : relative;
        }
    }
}
