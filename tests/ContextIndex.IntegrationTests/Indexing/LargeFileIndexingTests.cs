// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Documents;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Monitoring.Diagnostics;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// Large files end to end (both providers): files above 16 MB are streamed and chunked into exact, contiguous slices (the stored text is in
/// the chunks only), searchable at their top, middle and end, readable by line range and by JSON Pointer; binary files are excluded by content,
/// files above the limit are reported (never silently) with a one-click raise that is audited; the per-file embedding limit keeps the rest
/// keyword-only; an unchanged large file is not read again.
/// </summary>
public sealed class LargeFileIndexingTests
{
    private const string Top = "zqxtoplarge";
    private const string Middle = "zqxmidlarge";
    private const string End = "zqxendlarge";
    private const string JsonMarker = "zqxjsonmarker";

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Large_files_are_streamed_searchable_readable_and_never_skipped_silently(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var big = Directory.CreateDirectory(Path.Combine(env.Root, "sources", "big")).FullName;
        var small = Directory.CreateDirectory(Path.Combine(env.Root, "sources", "small")).FullName;
        var markdown = WriteMarkdown(Path.Combine(big, "handbook.md"), 17 * 1024 * 1024);
        var json = WriteJson(Path.Combine(big, "evidence.json"), 17 * 1024 * 1024, out var cases);
        WriteBinary(Path.Combine(big, "image-dump.md"), 17 * 1024 * 1024);
        await File.WriteAllTextAsync(Path.Combine(small, "notes.md"), "# Notes\n\n" + new string('x', 5000) + "\n", TestContext.Current.CancellationToken);

        await env.CreateProjectAsync("large", ("big", big, SourceKind.Mixed), ("small", small, SourceKind.Documentation));
        await env.WithScopeAsync(async sp =>
        {
            var settings = await sp.GetRequiredService<ISettingsStore>().GetAsync();
            settings.EmbeddingMaxChunksPerFile = 1000;
            await sp.GetRequiredService<ISettingsStore>().SaveAsync(settings, "test");
            var projects = sp.GetRequiredService<ProjectService>();
            var project = (await projects.GetAsync(TestEnvironment.Admin, "large"))!;
            // The small folder skips its 5 KB file (limit 1 KB): reported with the size and a raise suggestion.
            await projects.SetFileSizeLimitAsync(TestEnvironment.Admin, "large", project.Folders.Single(f => f.Name == "small").Id, 1);
            return true;
        });

        var run = await env.IndexAsync("large");
        Assert.True(run.Status == IndexRunStatus.Succeeded, run.Summary + " " + run.Error);
        Assert.Equal(2, run.FilesAdded);
        Assert.Equal(2, run.FilesSkipped);
        Assert.Contains("2 large file(s) streamed", run.Summary, StringComparison.Ordinal);
        Assert.Contains("keyword-only by the per-file embedding limit", run.Summary, StringComparison.Ordinal);

        await env.WithScopeAsync(async sp =>
        {
            var reader = sp.GetRequiredService<IKnowledgeIndexReader>();
            var document = (await reader.FindDocumentByPathAsync("large", "big/handbook.md", includeContent: true, CancellationToken.None))!;
            // The text lives in the chunks only: their concatenation is the file.
            Assert.Equal("", document.Content);
            Assert.Equal(File.ReadAllText(markdown), await ConcatenateAsync(reader, document.Id));
            Assert.Equal(File.ReadAllText(markdown).Split('\n').Length, document.LineCount);
            var chunks = await reader.GetDocumentChunksAsync(document.Id, CancellationToken.None);
            Assert.Equal(1000, chunks.Count(c => !c.TextHash.StartsWith("kw:", StringComparison.Ordinal)));
            Assert.Contains(chunks, c => c.HeadingPath?.Contains("Chapter", StringComparison.Ordinal) == true);

            // Search finds the top, middle and end of the file (keyword index covers every chunk).
            var lines = File.ReadAllLines(markdown);
            foreach (var marker in new[] { Top, Middle, End })
            {
                var result = await sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
                    new SearchRequest { Query = marker, Mode = SearchModes.Keyword, Projects = ["large"] }, CancellationToken.None);
                var hit = Assert.Single(result.Results);
                Assert.Equal("handbook.md", hit.Path);
                var line = Array.FindIndex(lines, l => l.Contains(marker, StringComparison.Ordinal)) + 1;
                Assert.InRange(line, hit.StartLine, hit.EndLine);
            }

            // get_document pages are rebuilt from the chunks of the requested lines.
            var middle = lines.Length / 2;
            var page = await sp.GetRequiredService<DocumentService>().GetAsync(TestEnvironment.Admin, document.Id, null, null, middle, middle + 4, null, false, CancellationToken.None);
            Assert.Equal(string.Join('\n', lines[(middle - 1)..(middle + 4)]), page.Content);
            Assert.Equal(middle + 4, page.EndLine);

            // A JSON value by pointer, read as a stream from the chunks.
            var evidence = (await reader.FindDocumentByPathAsync("large", "big/evidence.json", includeContent: false, CancellationToken.None))!;
            Assert.Equal(File.ReadAllText(json), await ConcatenateAsync(reader, evidence.Id));
            var target = cases / 2;
            var value = await sp.GetRequiredService<DocumentService>().GetJsonValueAsync(TestEnvironment.Admin, evidence.Id, null, null, $"/cases/{target}/result",
                null, null, CancellationToken.None);
            Assert.True(value.Value.Found, value.Value.Error);
            Assert.Equal("object", value.Value.Kind);
            Assert.Contains(JsonMarker, value.Value.Json, StringComparison.Ordinal);
            Assert.Contains($"/cases/{target}/result/status", value.Value.Children);
            var missing = await sp.GetRequiredService<DocumentService>().GetJsonValueAsync(TestEnvironment.Admin, evidence.Id, null, null, "/cases/999999999",
                null, null, CancellationToken.None);
            Assert.False(missing.Value.Found);
            // JSON values are entities addressable by pointer.
            var entities = await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = ["large"], Kinds = [EntityKinds.JsonValue], Limit = 50 }, CancellationToken.None);
            Assert.Contains(entities, e => e.QualifiedName == "/cases");

            // Every skipped or limited file is a diagnostic with its reason.
            var diagnostics = await sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.AsNoTracking().Where(d => d.RunId == run.Id && d.Reason != null)
                .ToListAsync();
            Assert.Contains(diagnostics, d => d.Reason == FileLimitReasons.Size && d.Path == "notes.md" && d.SizeBytes > 5000);
            Assert.Contains(diagnostics, d => d.Reason == FileLimitReasons.Binary && d.Path == "image-dump.md");
            Assert.Equal(2, diagnostics.Count(d => d.Reason == FileLimitReasons.Streamed));
            Assert.Contains(diagnostics, d => d.Reason == FileLimitReasons.Embedding && d.Path == "handbook.md");

            var report = await sp.GetRequiredService<FileLimitService>().GetForRunAsync(TestEnvironment.Admin, run.Id, CancellationToken.None);
            var smallFolder = Assert.Single(report.Folders, f => f.Folder == "small");
            Assert.Equal(1, smallFolder.SkippedFiles);
            Assert.Equal("folder", smallFolder.Source);
            Assert.Equal(1024, smallFolder.SuggestedLimitKb);
            Assert.Equal(FileSizeLimits.DefaultKb, Assert.Single(report.Folders, f => f.Folder == "big").LimitKb);
            Assert.Contains(report.Items, i => i is { Reason: FileLimitReasons.Size, CanRaise: true });

            // The one-click raise is audited (old → new).
            await sp.GetRequiredService<ProjectService>().SetFileSizeLimitAsync(TestEnvironment.Admin, "large", smallFolder.FolderId, smallFolder.SuggestedLimitKb);
            var audit = await sp.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Where(a => a.Action == "project.file-size-limit-changed")
                .OrderByDescending(a => a.Id).FirstAsync();
            Assert.Equal("Maximum file size of the folder small: 1 KB → 1 MB", audit.Details);
            return true;
        });

        // The raised limit indexes the skipped file; the large files are unchanged and not read again.
        var second = await env.IndexAsync("large");
        Assert.True(second.Status == IndexRunStatus.Succeeded, second.Summary + " " + second.Error);
        Assert.Equal(1, second.FilesAdded);
        Assert.Equal(2, second.FilesUnchanged);
        Assert.DoesNotContain("streamed", second.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_limit_needs_to_be_within_the_ceiling_and_is_audited_for_the_project()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var folder = Directory.CreateDirectory(Path.Combine(env.Root, "sources", "d")).FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, "a.md"), "# A\n", TestContext.Current.CancellationToken);
        await env.CreateProjectAsync("limits", ("d", folder, SourceKind.Documentation));
        await env.WithScopeAsync(async sp =>
        {
            var projects = sp.GetRequiredService<ProjectService>();
            await Assert.ThrowsAsync<ValidationException>(() => projects.SetFileSizeLimitAsync(TestEnvironment.Admin, "limits", null, FileSizeLimits.CeilingKb + 1));
            var saved = await projects.SetFileSizeLimitAsync(TestEnvironment.Admin, "limits", null, 512 * 1024);
            Assert.Equal(512 * 1024, saved.MaxFileSizeKb);
            await projects.SetFileSizeLimitAsync(TestEnvironment.Admin, "limits", null, null);
            var details = await sp.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Where(a => a.Action == "project.file-size-limit-changed")
                .OrderBy(a => a.Id).Select(a => a.Details).ToListAsync();
            Assert.Equal(["Maximum file size of the project: (server default) → 512 MB", "Maximum file size of the project: 512 MB → (server default)"], details);
            // The project's limit is part of the audited project configuration (project.updated, old → new).
            var project = (await projects.GetAsync(TestEnvironment.Admin, "limits"))!;
            project.MaxFileSizeKb = 1024 * 1024;
            await projects.UpdateAsync(TestEnvironment.Admin, project);
            var updated = await sp.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Where(a => a.Action == "project.updated").OrderByDescending(a => a.Id).FirstAsync();
            Assert.Contains("MaxFileSize: (server default) → 1 GB", updated.Details, StringComparison.Ordinal);
            return true;
        });
    }

    private static async Task<string> ConcatenateAsync(IKnowledgeIndexReader reader, long documentId)
    {
        var text = new StringBuilder();
        long after = 0;
        while (true)
        {
            var page = await reader.GetDocumentChunkPageAsync(documentId, 1, after, 777, CancellationToken.None);
            if (page.Count == 0) return text.ToString();
            foreach (var chunk in page) text.Append(chunk.Text);
            after = page[^1].Id;
        }
    }

    private static string WriteMarkdown(string path, int bytes)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(false)) { NewLine = "\n" };
        var written = 0L;
        var chapter = 0;
        var markers = new Queue<(double At, string Marker)>([(0.0, Top), (0.5, Middle), (0.98, End)]);
        while (written < bytes)
        {
            chapter++;
            var block = new StringBuilder();
            block.Append("# Chapter ").Append(chapter).Append(": orders and ledgers\n\n");
            for (var section = 1; section <= 3; section++)
            {
                block.Append("## ").Append(chapter).Append('.').Append(section).Append(" Section about invoices\n\n");
                for (var p = 0; p < 3; p++)
                    block.Append("The invoice ledger balance of region ").Append(chapter * 10 + p).Append(" follows the quota policy and the retention archive rules.\n\n");
            }
            while (markers.Count > 0 && written >= markers.Peek().At * bytes) block.Append("### Marker\n\nThe unique marker ").Append(markers.Dequeue().Marker).Append(" is here.\n\n");
            writer.Write(block);
            written += Encoding.UTF8.GetByteCount(block.ToString());
        }
        foreach (var (_, marker) in markers) writer.Write("### Marker\n\nThe unique marker " + marker + " is here.\n\n");
        return path;
    }

    private static string WriteJson(string path, int bytes, out int cases)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(false)) { NewLine = "\n" };
        writer.Write("{\n  \"meta\": {\"tool\": \"evidence\", \"version\": \"1.0\"},\n  \"cases\": [\n");
        const string template = "    {{\n      \"id\": \"case-{0}\",\n      \"title\": \"Order invoice check {0}\",\n      \"steps\": [{{\"n\": 1, \"action\": \"open the ledger\"}}, {{\"n\": 2, \"action\": \"compare the balance\"}}],\n      \"result\": {{\"status\": \"{1}\", \"details\": \"{2}\"}}\n    }}";
        var size = Encoding.UTF8.GetByteCount(string.Format(System.Globalization.CultureInfo.InvariantCulture, template, 1000000, "passed", "x"));
        cases = bytes / (size + 2);
        for (var i = 0; i < cases; i++)
        {
            var details = i == cases / 2 ? "unique marker " + JsonMarker : "checked";
            writer.Write(string.Format(System.Globalization.CultureInfo.InvariantCulture, template, i, i % 3 == 0 ? "failed" : "passed", details));
            writer.Write(i < cases - 1 ? ",\n" : "\n");
        }
        writer.Write("  ],\n  \"summary\": {\"total\": " + cases + "}\n}\n");
        return path;
    }

    private static void WriteBinary(string path, int bytes)
    {
        var buffer = new byte[1 << 20];
        new Random(7).NextBytes(buffer);
        using var file = File.Create(path);
        for (var written = 0; written < bytes; written += buffer.Length) file.Write(buffer);
    }
}
