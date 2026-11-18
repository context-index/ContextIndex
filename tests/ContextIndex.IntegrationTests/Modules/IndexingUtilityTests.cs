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
    [InlineData(SourceKind.Mixed, "Makefile", false)]
    [InlineData(SourceKind.Mixed, "image.png", false)]
    public void Default_extensions_depend_on_the_folder_kind(SourceKind kind, string path, bool included) =>
        Assert.Equal(included, Filter(kind).IsIncluded(path));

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
    [InlineData("Makefile", "file")]
    public void Document_kinds(string path, string kind) => Assert.Equal(kind, FileFilter.DocumentKindFor(path));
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
