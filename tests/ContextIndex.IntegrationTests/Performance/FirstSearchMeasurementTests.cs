// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Globalization;
using ContextIndex.Core.Security;
using ContextIndex.IntegrationTests.Modules;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Performance;

/// <summary>
/// Measures the first searches after the web host started on an existing data directory (<c>CONTEXTINDEX_MEASURE_FIRST_SEARCH</c>, for
/// example one indexed with the CLI and a real embedding model; run it in a fresh test process, the measurement includes the JIT).
/// Optional: <c>CONTEXTINDEX_MEASURE_FIRST_SEARCH_DELAY</c> seconds between startup and the first search (the user opening the page),
/// <c>CONTEXTINDEX_MEASURE_FIRST_SEARCH_WARMUP=Off</c> to switch the startup warm-up off for comparison. Measurement only; the
/// timings are sent as diagnostic messages and appended to <c>first-search.txt</c> in <c>CONTEXTINDEX_TEST_EVAL_REPORT_DIR</c>.
/// </summary>
[Collection(PerformanceCollection.Name)]
public sealed class FirstSearchMeasurementTests
{
    [Fact]
    public async Task Measure_the_first_searches_after_startup()
    {
        var data = Environment.GetEnvironmentVariable("CONTEXTINDEX_MEASURE_FIRST_SEARCH");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(data), "Set CONTEXTINDEX_MEASURE_FIRST_SEARCH to an indexed data directory.");
        var delay = double.TryParse(Environment.GetEnvironmentVariable("CONTEXTINDEX_MEASURE_FIRST_SEARCH_DELAY"), CultureInfo.InvariantCulture, out var seconds) ? seconds : 0;
        var warmup = Environment.GetEnvironmentVariable("CONTEXTINDEX_MEASURE_FIRST_SEARCH_WARMUP") ?? "Auto";
        var lines = new List<string>();
        var startup = Stopwatch.StartNew();
        await using var host = new Host(data!, warmup);
        using (host.CreateClient()) { }
        lines.Add(string.Create(CultureInfo.InvariantCulture, $"startup {startup.Elapsed.TotalMilliseconds:0} ms (warm-up {warmup}, delay {delay:0.#} s)"));
        if (delay > 0) await Task.Delay(TimeSpan.FromSeconds(delay), TestContext.Current.CancellationToken);
        string[] queries = ["how are relations resolved after indexing", "embedding provider", "how are relations resolved after indexing", "search quality report"];
        for (var i = 0; i < queries.Length; i++)
        {
            using var scope = host.Services.CreateScope();
            var stopwatch = Stopwatch.StartNew();
            var response = await scope.ServiceProvider.GetRequiredService<SearchService>().SearchAsync(AccessScope.LocalAdministrator("test"),
                new SearchRequest { Query = queries[i], Mode = "hybrid", PageSize = 10 }, TestContext.Current.CancellationToken);
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"search {i + 1} ({response.ModeUsed}, {response.Results.Count} results): {stopwatch.Elapsed.TotalMilliseconds:0} ms"));
        }
        if (host.Services.GetService<ContextIndex.Infrastructure.Search.SearchWarmupService>()?.LastResult is { } warmed)
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"warm-up: {warmed.Projects} project(s), {warmed.Models} model(s) ({warmed.VectorCaches} with vectors), {warmed.SkippedModels} skipped, {warmed.Elapsed.TotalMilliseconds:0} ms"));
        foreach (var line in lines) TestContext.Current.SendDiagnosticMessage(line);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EVAL_REPORT_DIR") is { Length: > 0 } reports)
        {
            Directory.CreateDirectory(reports);
            await File.AppendAllLinesAsync(Path.Combine(reports, "first-search.txt"), lines, TestContext.Current.CancellationToken);
        }
    }

    private sealed class Host(string dataDirectory, string warmup) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("ContextIndex:Commerce:Enabled", "false");
            builder.UseSetting("ContextIndex:DataDirectory", dataDirectory);
            builder.UseSetting("ContextIndex:Search:WarmUp", warmup);
            builder.UseSetting("ContextIndex:UsageStatistics:Endpoint", "");
            builder.UseSetting("urls", "http://127.0.0.1:0");
            builder.UseSetting("Logging:LogLevel:Default", "Warning");
            builder.UseEnvironment("Production");
            builder.WithoutEventLog();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) Hosting.FactoryRelease.Release(this);
        }
    }
}
