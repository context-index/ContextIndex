// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using ContextIndex.Analyzers.Attachments;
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

    /// <summary>
    /// Throughput of the two PDF readers on a folder of PDF files (docs/design/ENGINE-ADOPTION.md, slice 1, risk 5): the engine's reader with a
    /// helper process that reads up to 100 files (folder indexing) and with one helper process per file (as for chat uploads, measured inside
    /// <see cref="PdfReaderSelection.UntrustedInput"/>); the previous reader reads in this process. Each switch of the reader reads every file again,
    /// so the runs after the first compare the readers on the same work. Opt-in (CONTEXTINDEX_ATTACHMENT_BENCH=1); CONTEXTINDEX_PDF_BENCH_FILES sets the
    /// number of files (default 200). The numbers are also written to contextindex-pdf-throughput.txt in the temporary folder.
    /// </summary>
    [Fact]
    public async Task A_folder_of_pdf_files_is_read_by_both_readers()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("CONTEXTINDEX_ATTACHMENT_BENCH") == "1", "Set CONTEXTINDEX_ATTACHMENT_BENCH=1 to measure.");
        var count = int.TryParse(Environment.GetEnvironmentVariable("CONTEXTINDEX_PDF_BENCH_FILES"), out var n) && n > 0 ? n : 200;
        await using var env = await TestEnvironment.CreateAsync();
        var docs = Directory.CreateDirectory(Path.Combine(env.Root, "sources", "pdfs")).FullName;
        var line = "Operations handbook paragraph about orders, refunds, shipping, invoices and the warehouse procedures";
        for (var i = 0; i < count; i++)
        {
            var pages = Enumerable.Range(1, 5).Select(p => string.Join('\n', Enumerable.Range(0, 40).Select(l => $"{line} {i}-{p}-{l}"))).ToList();
            await File.WriteAllBytesAsync(Path.Combine(docs, $"manual-{i:D4}.pdf"), AttachmentFixtures.Pdf(pages, $"Manual {i}"));
        }
        await env.CreateProjectAsync("pdfs", ("pdfs", docs, SourceKind.Documentation));
        var lines = new List<string> { $"{count} PDF files of 5 pages, {Environment.ProcessorCount} logical processors" };

        async Task MeasureAsync(string reader, bool previous, bool helperPerFile = false)
        {
            await env.WithScopeAsync(async sp =>
            {
                var store = sp.GetRequiredService<Core.Settings.ISettingsStore>();
                var settings = await store.GetAsync();
                settings.AttachmentPdfEngineReader = !previous;
                await store.SaveAsync(settings, "bench");
                return true;
            });
            var watch = Stopwatch.StartNew();
            IndexRun run;
            using (helperPerFile ? PdfReaderSelection.UntrustedInput() : null) run = await env.IndexAsync("pdfs");
            watch.Stop();
            Assert.True(run.Status == IndexRunStatus.Succeeded, run.Summary + run.Error);
            Assert.Equal(count, run.FilesAdded + run.FilesChanged);
            lines.Add($"{reader}: run {watch.Elapsed.TotalSeconds:0.00} s ({watch.Elapsed.TotalMilliseconds / count:0.0} ms per file), parse {run.ParseMs} ms " +
                      $"(summed over the parse workers: {(double)run.ParseMs / count:0.0} ms per file)");
        }

        await MeasureAsync("engine (first run, includes writing)", previous: false);
        for (var round = 0; round < 2; round++)
        {
            await MeasureAsync("previous reader", previous: true);
            await MeasureAsync($"engine reader, {EnginePdfAnalyzer.IndexedDocumentsPerHelper} files per helper", previous: false);
            await MeasureAsync("previous reader", previous: true);
            await MeasureAsync($"engine reader, {EnginePdfAnalyzer.UntrustedDocumentsPerHelper} file per helper", previous: false, helperPerFile: true);
        }
        foreach (var text in lines) output.WriteLine(text);
        await File.WriteAllLinesAsync(Path.Combine(Path.GetTempPath(), "contextindex-pdf-throughput.txt"), lines);
    }
}
