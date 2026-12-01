// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>Faulty analyzer plugins never fail an indexing run: their errors become diagnostics and a breaker stops them.</summary>
public sealed class AnalyzerFaultIsolationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<List<IndexDiagnostic>> DiagnosticsAsync(TestEnvironment env, Guid runId) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.AsNoTracking().Where(d => d.RunId == runId).ToListAsync());

    [Fact]
    public async Task A_throwing_analyzer_does_not_fail_the_run_and_its_circuit_breaker_trips()
    {
        var throwing = new ThrowingAnalyzer();
        await using var env = await TestEnvironment.CreateAsync(configureServices: s =>
        {
            s.AddSingleton<IContentAnalyzer>(throwing);
            s.AddSingleton<IContentAnalyzer>(new BrokenApplicabilityAnalyzer());
        });
        var folder = Path.Combine(env.Root, "sources", "docs");
        Directory.CreateDirectory(folder);
        const int files = 40;
        for (var i = 1; i <= files; i++)
            await File.WriteAllTextAsync(Path.Combine(folder, $"boom-{i:00}.md"), $"# Boom {i}\n\nResilient indexing of quokka entry {i}.\n", Ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "bad-check-1.md"), "# Check\n\nQuokka applicability.\n", Ct);
        await env.CreateProjectAsync("faulty", ("docs", folder, SourceKind.Documentation));

        var run = await env.IndexAsync("faulty");
        Assert.Equal(IndexRunStatus.CompletedWithErrors, run.Status);
        Assert.Null(run.Error);
        Assert.Equal(files + 1, run.FilesAdded);
        Assert.Equal(0, run.FilesFailed);

        // Every file is still indexed by the built-in Markdown analyzer and searchable.
        var search = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = "quokka", Mode = SearchModes.Keyword, Projects = ["faulty"], PageSize = 50 }, Ct));
        Assert.Equal(files + 1, search.TotalResults);

        var diagnostics = await DiagnosticsAsync(env, run.Id);
        var failures = diagnostics.Where(d => d.Component == "test-throw").ToList();
        Assert.NotEmpty(failures);
        Assert.All(failures, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        Assert.All(failures, d => Assert.Contains("InvalidOperationException", d.Message));
        Assert.All(failures, d => Assert.False(string.IsNullOrEmpty(d.Path)));
        // The breaker stops calling the plugin before all files were attempted.
        Assert.True(throwing.Calls < files, $"calls: {throwing.Calls}");
        Assert.Equal(throwing.Calls, failures.Count);
        // A throwing applicability check only excludes the analyzer for that file.
        Assert.DoesNotContain(diagnostics, d => d.Path == "bad-check-1.md" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public async Task A_hanging_analyzer_times_out_without_failing_the_run()
    {
        // The hang is asynchronous and honours the token, so it ends when the per-file analyzer timeout (60 s) fires.
        var hanging = new HangingAnalyzer();
        await using var env = await TestEnvironment.CreateAsync(configureServices: s => s.AddSingleton<IContentAnalyzer>(hanging));
        var folder = Path.Combine(env.Root, "sources", "docs");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "hang-1.md"), "# Hang\n\nWombat content.\n", Ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "fine.md"), "# Fine\n\nWombat details.\n", Ct);
        await env.CreateProjectAsync("slow", ("docs", folder, SourceKind.Documentation));

        var run = await env.IndexAsync("slow");
        Assert.Equal(IndexRunStatus.CompletedWithErrors, run.Status);
        Assert.Equal(2, run.FilesAdded);
        var timeout = Assert.Single(await DiagnosticsAsync(env, run.Id), d => d.Component == "test-hang");
        Assert.Equal("hang-1.md", timeout.Path);
        Assert.Equal(DiagnosticSeverity.Error, timeout.Severity);
        // Today a cooperative analyzer that observes the timeout token is reported as "failed: TaskCanceledException"
        // (the analyzer task and the timeout complete together); either wording is accepted.
        Assert.True(timeout.Message.Contains("timed out", StringComparison.Ordinal) || timeout.Message.Contains("Canceled", StringComparison.Ordinal), timeout.Message);
        var search = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = "wombat", Mode = SearchModes.Keyword, Projects = ["slow"] }, Ct));
        Assert.Equal(2, search.TotalResults);
    }
}
