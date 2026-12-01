// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Globalization;
using ContextIndex.Core.Projects;
using ContextIndex.IntegrationTests.Modules;
using ContextIndex.IntegrationTests.PostgreSql;
using ContextIndex.Modules.Indexing.Linking;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Performance;

/// <summary>
/// Measures cross-document linking (relation resolution and the mention/depicts inference) of a real source tree on SQLite and on
/// PostgreSQL project storage: a full re-link (every document re-scanned, as after a change of the entity names) and an incremental
/// one (ten changed documents). Measurement only: skipped unless <c>CONTEXTINDEX_MEASURE_LINKING</c> names the folder to index
/// (for example the repository's <c>src</c>); hash embeddings, so indexing takes seconds. The timings are sent as diagnostic
/// messages and appended to <c>linking.txt</c> in <c>CONTEXTINDEX_TEST_EVAL_REPORT_DIR</c>.
/// </summary>
[Collection(PerformanceCollection.Name)]
public sealed class LinkingMeasurementTests
{
    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Measure_relinking_a_source_tree(TestDatabase storage)
    {
        var source = Environment.GetEnvironmentVariable("CONTEXTINDEX_MEASURE_LINKING");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(source), "Set CONTEXTINDEX_MEASURE_LINKING to a folder to index.");
        Assert.SkipWhen(storage == TestDatabase.PostgreSql && !PostgresTestDatabase.IsConfigured, PostgresTestDatabase.SkipReason);
        await using var env = await TestEnvironment.CreateAsync();
        try
        {
            if (storage == TestDatabase.PostgreSql) await MultiProjectBenchmark.UsePostgresProjectStorageAsync(env, PostgresTestDatabase.ServerConnectionString!);
            await env.CreateProjectAsync("linking", ("tree", source!, SourceKind.Mixed));
            var indexing = Stopwatch.StartNew();
            var run = await env.IndexAsync("linking");
            var lines = new List<string>
            {
                string.Create(CultureInfo.InvariantCulture,
                    $"{storage}: indexed {run.FilesAdded:N0} files in {indexing.Elapsed.TotalSeconds:0.0} s (linking {run.LinkMs:N0} ms, {run.RelationsExtracted:N0} relations)"),
            };
            await MeasureAsync(env, "linking", storage.ToString(), lines);
            await ReportAsync(lines);
        }
        finally
        {
            if (storage == TestDatabase.PostgreSql) await MultiProjectBenchmark.DropPostgresProjectDatabasesAsync(env);
        }
    }

    /// <summary>
    /// The same measurement on a copy of an existing data directory (<c>CONTEXTINDEX_MEASURE_LINKING_DATA</c>, for example made with
    /// <c>contextindex backup</c> or SQLite's <c>.backup</c>; it is modified) for the project <c>CONTEXTINDEX_MEASURE_LINKING_PROJECT</c>.
    /// </summary>
    [Fact]
    public async Task Measure_relinking_a_project_of_a_data_directory()
    {
        var data = Environment.GetEnvironmentVariable("CONTEXTINDEX_MEASURE_LINKING_DATA");
        var project = Environment.GetEnvironmentVariable("CONTEXTINDEX_MEASURE_LINKING_PROJECT");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(data) || string.IsNullOrWhiteSpace(project),
            "Set CONTEXTINDEX_MEASURE_LINKING_DATA and CONTEXTINDEX_MEASURE_LINKING_PROJECT.");
        await using var env = await TestEnvironment.CreateAsync(fakeEmbeddings: false,
            settingsOverrides: new Dictionary<string, string?> { ["ContextIndex:DataDirectory"] = data });
        var lines = new List<string>();
        await MeasureAsync(env, project!, project!, lines);
        await ReportAsync(lines);
    }

    private static async Task MeasureAsync(TestEnvironment env, string projectId, string label, List<string> lines)
    {
        var changed = await env.WithScopeAsync(async sp =>
            (await sp.GetRequiredService<ContextIndex.Core.Storage.IKnowledgeIndexWriter>().ListDocumentKeysAsync(projectId, CancellationToken.None))
            .Select(d => d.DocumentId).Take(10).ToList());
        foreach (var (name, documents, full) in new[]
                 {
                     ("full re-link", (IReadOnlyCollection<long>)[], true), ("10 changed documents", changed, false), ("no changes", [], false),
                 })
        {
            var timings = new List<double>();
            LinkResult? result = null;
            for (var i = 0; i < 4; i++)
            {
                var stopwatch = Stopwatch.StartNew();
                result = await env.WithScopeAsync(sp => sp.GetRequiredService<KnowledgeLinker>().LinkProjectAsync(projectId, documents, full, CancellationToken.None));
                timings.Add(stopwatch.Elapsed.TotalMilliseconds);
            }
            var warm = timings.Skip(1).Order().ToList();
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{label} {name}: median {warm[warm.Count / 2]:0} ms (first {timings[0]:0} ms); {result!.RelationsResolved:N0} resolved, " +
                $"{result.Unresolved:N0} unresolved, {result.Ambiguous:N0} ambiguous, {result.MentionsCreated:N0} mentions, {result.DocumentsScanned:N0} documents scanned"));
        }
    }

    private static async Task ReportAsync(List<string> lines)
    {
        foreach (var line in lines) TestContext.Current.SendDiagnosticMessage(line);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EVAL_REPORT_DIR") is { Length: > 0 } reports)
        {
            Directory.CreateDirectory(reports);
            await File.AppendAllLinesAsync(Path.Combine(reports, "linking.txt"), lines, TestContext.Current.CancellationToken);
        }
    }
}
