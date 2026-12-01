// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// Measures indexing time and peak memory of large attachments (a 50 MB PDF, a 200-slide PowerPoint file) through the whole pipeline. Opt-in:
/// set CONTEXTINDEX_ATTACHMENT_BENCH=1 and run this class alone (the peak working set is the test process's).
/// </summary>
public sealed class AttachmentBenchmarkTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Large_pdf_and_presentation_are_indexed_with_bounded_memory()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("CONTEXTINDEX_ATTACHMENT_BENCH") == "1", "Set CONTEXTINDEX_ATTACHMENT_BENCH=1 to measure.");
        await using var env = await TestEnvironment.CreateAsync();
        // The files are generated once into CONTEXTINDEX_ATTACHMENT_BENCH_DIR (a first run), so the measured run does not hold the generator's memory.
        var cache = Environment.GetEnvironmentVariable("CONTEXTINDEX_ATTACHMENT_BENCH_DIR") ?? Path.Combine(Path.GetTempPath(), "contextindex-attachment-bench");
        Directory.CreateDirectory(cache);
        var cachedPdf = Path.Combine(cache, "handbook.pdf");
        var cachedDeck = Path.Combine(cache, "deck.pptx");
        if (!File.Exists(cachedPdf) || !File.Exists(cachedDeck))
        {
            var line = "Operations handbook paragraph about orders, refunds, shipping, invoices and the warehouse procedures";
            // Lines with a unique tail compress like real prose: 20,000 pages of 47 lines make a PDF of about 50 MB.
            var pages = Enumerable.Range(0, 20_000).Select(i => (i == 499 ? "zqxbenchmarker " : "") + string.Join('\n', Enumerable.Range(0, 47).Select(n => $"{line} {Guid.NewGuid():N}"))).ToList();
            await File.WriteAllBytesAsync(cachedPdf, AttachmentFixtures.Pdf(pages, "Benchmark handbook"));
            var slides = Enumerable.Range(1, 200).Select(i => ($"Slide title {i}", string.Join('\n', Enumerable.Range(0, 8).Select(n => $"Bullet {n} of slide {i}: {line}")), (string?)$"Notes {i}"))
                .ToList();
            await File.WriteAllBytesAsync(cachedDeck, AttachmentFixtures.Pptx(slides));
            Assert.Skip($"Generated the benchmark files into {cache}; run the test again to measure.");
        }
        var docs = Directory.CreateDirectory(Path.Combine(env.Root, "sources", "bench")).FullName;
        var pdfPath = Path.Combine(docs, "handbook.pdf");
        File.Copy(cachedPdf, pdfPath);
        File.Copy(cachedDeck, Path.Combine(docs, "deck.pptx"));
        var pdfBytes = new FileInfo(pdfPath).Length;
        await env.CreateProjectAsync("bench", ("bench", docs, SourceKind.Documentation));
        await env.WithScopeAsync(async sp =>
        {
            var store = sp.GetRequiredService<Core.Settings.ISettingsStore>();
            var settings = await store.GetAsync();
            settings.AttachmentTimeoutSeconds = 1800;
            settings.EmbeddingMaxChunksPerFile = 1;
            await store.SaveAsync(settings, "bench");
            return true;
        });
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var before = process.WorkingSet64;
        var peak = before;
        using var sampler = new Timer(_ =>
        {
            using var p = Process.GetCurrentProcess();
            peak = Math.Max(peak, p.WorkingSet64);
        }, null, 0, 50);
        var watch = Stopwatch.StartNew();
        var run = await env.IndexAsync("bench");
        watch.Stop();
        Assert.True(run.Status == IndexRunStatus.Succeeded, run.Summary + run.Error);
        output.WriteLine($"PDF {pdfBytes / 1024.0 / 1024:0.0} MB, 20,000 pages + PPTX 200 slides: {watch.Elapsed.TotalSeconds:0.0} s; read {run.ReadMs} ms, parse {run.ParseMs} ms, " +
                         $"store {run.StoreMs} ms; working set before {before / 1048576} MB, peak {peak / 1048576} MB (+{(peak - before) / 1048576} MB); {run.ChunksWritten} chunks; {run.Summary}");
        await env.WithScopeAsync(async sp =>
        {
            var hit = Assert.Single((await sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
                new SearchRequest { Query = "zqxbenchmarker", Mode = SearchModes.Keyword, Projects = ["bench"] }, CancellationToken.None)).Results);
            Assert.Equal("Page 500", hit.HeadingPath);
            return true;
        });
    }
}
