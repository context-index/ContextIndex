// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Indexing.FileSelection;
using ContextIndex.Modules.Indexing.Pipeline;
using ContextIndex.Modules.Projects;

namespace ContextIndex.IntegrationTests.Modules;

public sealed class FileFilterTests
{
    private static FileFilter Filter(SourceKind kind, Action<SourceFolder>? configure = null)
    {
        var folder = new SourceFolder { Name = "f", Path = "/x", Kind = kind };
        configure?.Invoke(folder);
        return FileFilter.Create(folder, new SystemSettings());
    }

    [Theory]
    [InlineData(SourceKind.Documentation, "docs/a.md", true)]
    [InlineData(SourceKind.Documentation, "schema/ddl.sql", true)]
    [InlineData(SourceKind.Documentation, "src/Program.cs", false)]
    [InlineData(SourceKind.Code, "src/Program.cs", true)]
    [InlineData(SourceKind.Code, "README.md", true)]
    [InlineData(SourceKind.Code, "page.html", false)]
    [InlineData(SourceKind.Mixed, "page.html", true)]
    [InlineData(SourceKind.Mixed, "lib/app.dart", true)]
    [InlineData(SourceKind.Mixed, "Makefile", true)]
    [InlineData(SourceKind.Code, "docker/Dockerfile.prod", true)]
    [InlineData(SourceKind.Code, "scripts/deploy", true)]
    [InlineData(SourceKind.Code, "src/deploy", false)]
    [InlineData(SourceKind.Documentation, "Makefile", false)]
    [InlineData(SourceKind.Code, "src/app.ts", true)]
    [InlineData(SourceKind.Code, "app/main.py", true)]
    [InlineData(SourceKind.Code, "compose.yaml", true)]
    [InlineData(SourceKind.Code, ".env.example", true)]
    [InlineData(SourceKind.Documentation, "src/app.ts", false)]
    [InlineData(SourceKind.Mixed, "image.ico", false)]
    // Attachments (PDF, Office, images) in documentation and mixed folders; code folders only when the administrator turns it on.
    [InlineData(SourceKind.Mixed, "image.png", true)]
    [InlineData(SourceKind.Documentation, "manual.pdf", true)]
    [InlineData(SourceKind.Documentation, "slides/deck.pptx", true)]
    [InlineData(SourceKind.Code, "assets/icon.png", false)]
    [InlineData(SourceKind.Code, "docs/manual.pdf", false)]
    public void Default_extensions_depend_on_the_folder_kind(SourceKind kind, string path, bool included) =>
        Assert.Equal(included, Filter(kind).IsIncluded(path));

    [Theory]
    [InlineData(".env")]
    [InlineData("config/.env.local")]
    [InlineData("certs/server.key")]
    [InlineData("certs/server.pem")]
    [InlineData("secrets.json")]
    [InlineData("credentials.json")]
    [InlineData("deploy/prod.tfvars")]
    [InlineData(".npmrc")]
    public void Secret_files_are_never_included(string path)
    {
        Assert.False(Filter(SourceKind.Mixed).IsIncluded(path));
        // not even when an administrator lists their extension explicitly
        Assert.False(Filter(SourceKind.Code, f => f.IncludeExtensions.AddRange([".env", ".key", ".pem", ".json", ".tfvars", ".npmrc"])).IsIncluded(path));
    }

    [Fact]
    public void Well_known_files_need_the_default_extensions()
    {
        Assert.False(Filter(SourceKind.Code, f => f.IncludeExtensions.Add(".cs")).IsIncluded("Dockerfile"));
        Assert.True(Filter(SourceKind.Code).IsIncluded("Dockerfile"));
        Assert.False(Filter(SourceKind.Code).IsIncluded("dist/Dockerfile"));
        Assert.False(Filter(SourceKind.Code).IsIncluded("node_modules/pkg/index.js"));
        Assert.False(Filter(SourceKind.Code).IsIncluded("app/__pycache__/x.py"));
    }

    [Fact]
    public void Global_and_folder_exclusions_apply()
    {
        var filter = Filter(SourceKind.Mixed, f => f.ExcludePatterns.Add("archive/"));
        Assert.False(filter.IsIncluded("bin/Debug/x.cs"));
        Assert.False(filter.IsIncluded("src/Model.g.cs"));
        Assert.False(filter.IsIncluded("node_modules/pkg/readme.md"));
        Assert.False(filter.IsIncluded("archive/old.md"));
        Assert.True(filter.IsDirectoryExcluded("archive"));
        Assert.True(filter.IsDirectoryExcluded("obj"));
        Assert.False(filter.IsDirectoryExcluded("src"));
        Assert.True(filter.IsIncluded("src/Model.cs"));
    }

    [Theory]
    // Legacy NuGet packages folder (packages.config restore): <Id>.<Version>/ folders, at any depth.
    [InlineData("packages/Newtonsoft.Json.13.0.1/lib/net45/readme.txt", false)]
    [InlineData("packages/jQuery.3.7.1/Content/Scripts/jquery-3.7.1.js", false)]
    [InlineData("packages/EntityFramework.6.4.4/build/EntityFramework.props", false)]
    [InlineData("packages/Microsoft.CodeDom.Providers.DotNetCompilerPlatform.2.0.1/tools/install.ps1", false)]
    [InlineData("src/packages/NUnit.3.13.3/README.md", false)]
    [InlineData("packages/Foo.1.0.0-beta1/content/App.config.transform.cs", false)]
    // Monorepo workspaces (npm, pnpm, Yarn, Lerna, Turborepo, Melos) in packages/*: indexed.
    [InlineData("packages/foo/src/index.ts", true)]
    [InlineData("packages/ui-kit/lib/button.js", true)]
    [InlineData("packages/core/package.json", true)]
    [InlineData("packages/shop/lib/src/models/order.dart", true)]
    [InlineData("packages/lodash.debounce/index.js", true)]
    [InlineData("apps/web/packages/shared/core/util.ts", true)]
    [InlineData("packages/README.md", true)]
    public void Only_legacy_nuget_package_folders_are_excluded_under_packages(string path, bool included)
    {
        var filter = Filter(SourceKind.Mixed);
        Assert.Equal(included, filter.IsIncluded(path));
        // The packages folder itself is never excluded (its scan is not skipped); a NuGet package folder is, as a whole.
        var start = path.IndexOf("packages/", StringComparison.Ordinal) + "packages/".Length;
        Assert.False(filter.IsDirectoryExcluded(path[..(start - 1)]));
        var child = path.IndexOf('/', start);
        if (child > 0) Assert.Equal(!included, filter.IsDirectoryExcluded(path[..child]));
        // The chat's file count on disk treats the same folders as dependency folders.
        if (child > 0)
            Assert.Equal(!included, ContextIndex.Modules.Chat.Tools.ProjectKnowledgeTools.IsNuGetPackageFolder(Path.Combine("/repo", path[..(start - 1)]), path[start..child]));
    }

    [Fact]
    public void A_stored_default_exclusion_list_is_narrowed_once_and_a_customized_one_is_kept()
    {
        var current = new SystemSettings().GlobalExcludePatterns;
        Assert.Contains(SystemSettings.NuGetPackageFoldersPattern, current);
        Assert.DoesNotContain(SystemSettings.LegacyPackagesPattern, current);
        var previousDefault = current.Select(p => p == SystemSettings.NuGetPackageFoldersPattern ? SystemSettings.LegacyPackagesPattern : p).ToList();

        // Revision 2 with the default list (another order, a repeated entry): narrowed at the same place.
        var shuffled = previousDefault.AsEnumerable().Reverse().Append("bin/").ToList();
        var upgraded = new SystemSettings { DefaultsRevision = 2, GlobalExcludePatterns = [.. shuffled] }.UpgradeDefaults();
        Assert.Equal(SystemSettings.CurrentDefaultsRevision, upgraded.DefaultsRevision);
        Assert.DoesNotContain(SystemSettings.LegacyPackagesPattern, upgraded.GlobalExcludePatterns);
        Assert.Equal(shuffled.IndexOf(SystemSettings.LegacyPackagesPattern), upgraded.GlobalExcludePatterns.IndexOf(SystemSettings.NuGetPackageFoldersPattern));
        Assert.Equal(shuffled.Count, upgraded.GlobalExcludePatterns.Count);

        // Revision 0 with the oldest defaults: revision 1 adds the language patterns, then revision 3 narrows the list.
        var oldest = previousDefault.Take(previousDefault.IndexOf("__pycache__/")).ToList();
        Assert.DoesNotContain(SystemSettings.LegacyPackagesPattern,
            new SystemSettings { DefaultsRevision = 0, GlobalExcludePatterns = oldest }.UpgradeDefaults().GlobalExcludePatterns);

        // Customized lists stay as they are: an added pattern, a removed default, a changed one.
        foreach (var custom in new[]
                 {
                     previousDefault.Append("generated/").ToList(),
                     previousDefault.Where(p => p != "vendor/").ToList(),
                     previousDefault.Select(p => p == "dist/" ? "dist/**" : p).ToList(),
                 })
        {
            var kept = new SystemSettings { DefaultsRevision = 2, GlobalExcludePatterns = [.. custom] }.UpgradeDefaults();
            Assert.Equal(custom, kept.GlobalExcludePatterns);
        }

        // Saved by this version (revision 3): never changed again, even when the administrator brought "packages/" back.
        var saved = new SystemSettings { DefaultsRevision = 3, GlobalExcludePatterns = [.. previousDefault] }.UpgradeDefaults();
        Assert.Equal(previousDefault, saved.GlobalExcludePatterns);
    }

    [Fact]
    public void Revision_five_adds_the_haskell_and_julia_extensions_once()
    {
        Assert.Contains(".hs", new SystemSettings().CodeExtensions);
        Assert.Contains(".jl", new SystemSettings().CodeExtensions);
        var previous = new SystemSettings().CodeExtensions.Where(e => e is not (".hs" or ".jl")).Append(".custom").ToList();
        var upgraded = new SystemSettings { DefaultsRevision = 4, CodeExtensions = [.. previous] }.UpgradeDefaults();
        Assert.Equal(SystemSettings.CurrentDefaultsRevision, upgraded.DefaultsRevision);
        Assert.Equal([.. previous, ".hs", ".jl"], upgraded.CodeExtensions);
        // Saved by this version without them (an administrator removed them): kept as it is.
        var saved = new SystemSettings { DefaultsRevision = 5, CodeExtensions = [.. previous] }.UpgradeDefaults();
        Assert.Equal(previous, saved.CodeExtensions);
    }

    [Fact]
    public void Folder_extensions_override_defaults_and_are_normalized()
    {
        var filter = Filter(SourceKind.Code, f => f.IncludeExtensions.AddRange(["MD", ".Txt"]));
        Assert.True(filter.IsIncluded("a.md"));
        Assert.True(filter.IsIncluded("b.TXT"));
        Assert.False(filter.IsIncluded("c.cs"));
        Assert.Equal(2, filter.Extensions.Count);
    }

    [Theory]
    [InlineData(SourceKind.Documentation, "ddl.sql", Certainty.Documented)]
    [InlineData(SourceKind.Code, "ddl.sql", Certainty.Verified)]
    [InlineData(SourceKind.Code, "README.md", Certainty.Documented)]
    [InlineData(SourceKind.Mixed, "Orders.cs", Certainty.Verified)]
    public void Fact_certainty_depends_on_folder_kind_and_format(SourceKind kind, string path, Certainty expected) =>
        Assert.Equal(expected, Filter(kind).FactCertaintyFor(path));

    [Theory]
    [InlineData("a.MD", "markdown")]
    [InlineData("a.htm", "html")]
    [InlineData("a.mmd", "mermaid")]
    [InlineData("a.proto", "proto")]
    [InlineData("Makefile", "makefile")]
    [InlineData("CMakeLists.txt", "cmake")]
    [InlineData("notes.txt", "text")]
    [InlineData("src/App.tsx", "typescript")]
    [InlineData("a.py", "python")]
    [InlineData("Dockerfile", "dockerfile")]
    [InlineData("a.yml", "yaml")]
    [InlineData("a.cs", "csharp")]
    [InlineData("a.xyz", "xyz")]
    [InlineData("LICENSE", "file")]
    public void Document_kinds(string path, string kind) => Assert.Equal(kind, FileFilter.DocumentKindFor(path));

    [Fact]
    public void Extensionless_scripts_get_their_kind_from_the_shebang()
    {
        Assert.Equal("python", FileFilter.DocumentKindFor("scripts/migrate", "#!/usr/bin/env python3\nprint(1)\n"));
        Assert.Equal("shell", FileFilter.DocumentKindFor("scripts/deploy", "﻿#!/bin/bash\r\necho\r\n"));
        Assert.Equal("file", FileFilter.DocumentKindFor("scripts/data", "1,2,3\n"));
        Assert.Equal("markdown", FileFilter.DocumentKindFor("a.md", "#!/bin/bash\n"));
    }
}

public sealed class RetryPolicyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Transient_failures_are_retried_until_success()
    {
        var calls = 0;
        var (value, error, attempts) = await RetryPolicy.ExecuteAsync(_ =>
        {
            calls++;
            return calls < 2 ? throw new IOException("locked") : Task.FromResult(42);
        }, 3, Ct);
        Assert.Equal(42, value);
        Assert.Null(error);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task Persistent_transient_failures_stop_after_max_attempts()
    {
        var calls = 0;
        var (value, error, attempts) = await RetryPolicy.ExecuteAsync<int>(_ => { calls++; throw new TimeoutException("slow"); }, 2, Ct);
        Assert.Equal(0, value);
        Assert.IsType<TimeoutException>(error);
        Assert.Equal(2, attempts);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task Permanent_failures_are_not_retried()
    {
        var calls = 0;
        var (_, error, attempts) = await RetryPolicy.ExecuteAsync<int>(_ => { calls++; throw new FileNotFoundException("gone"); }, 5, Ct);
        Assert.IsType<FileNotFoundException>(error);
        Assert.Equal(1, attempts);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Max_attempts_are_clamped_to_at_least_one()
    {
        var (_, error, attempts) = await RetryPolicy.ExecuteAsync<int>(_ => throw new IOException("x"), 0, Ct);
        Assert.IsType<IOException>(error);
        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task Cancellation_is_propagated()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            RetryPolicy.ExecuteAsync<int>(ct => { ct.ThrowIfCancellationRequested(); return Task.FromResult(1); }, 3, cts.Token));
    }

    [Theory]
    [InlineData(typeof(IOException), true)]
    [InlineData(typeof(UnauthorizedAccessException), true)]
    [InlineData(typeof(TimeoutException), true)]
    [InlineData(typeof(FileNotFoundException), false)]
    [InlineData(typeof(DirectoryNotFoundException), false)]
    [InlineData(typeof(InvalidOperationException), false)]
    public void Transient_classification(Type type, bool transient) =>
        Assert.Equal(transient, RetryPolicy.IsTransient((Exception)Activator.CreateInstance(type)!));
}

public sealed class WorktreeMixingTests
{
    private static SourceRevision Rev(string common, string root, string branch) => new(true, root, common, false, branch, "abc", null, false);

    [Fact]
    public void Different_worktrees_of_one_repository_are_flagged()
    {
        var warnings = WorktreeMixing.Detect([
            ("main", Rev("/r/.git", "/r", "main")),
            ("feat", Rev("/r/.git", "/r-feature", "feature")),
            ("other", Rev("/o/.git", "/o", "main")),
        ]);
        var warning = Assert.Single(warnings);
        Assert.Equal("/r/.git", warning.CommonGitDirectory);
        Assert.Equal(["feat", "main"], warning.Folders);
        Assert.Equal(["feature", "main"], warning.Branches);
        Assert.Contains("'main' (branch main", warning.Message);
    }

    [Fact]
    public void Same_worktree_and_branch_or_non_repositories_are_not_flagged()
    {
        Assert.Empty(WorktreeMixing.Detect([
            ("docs", Rev("/r/.git", "/r", "main")),
            ("src", Rev("/r/.git", "/r", "main")),
            ("plain", new SourceRevision(false, null, null, false, null, null, null, false)),
        ]));
        Assert.Empty(WorktreeMixing.Detect([]));
    }

    [Fact]
    public void Detached_heads_and_path_separators_are_handled()
    {
        var warnings = WorktreeMixing.Detect([
            ("a", Rev(@"C:\r\.git", @"C:\r", "main")),
            ("b", Rev("C:/r/.git/", "C:/r-old", "(detached)")),
        ]);
        Assert.Equal(["(detached)", "main"], Assert.Single(warnings).Branches.Order(StringComparer.Ordinal));
    }
}
