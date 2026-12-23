// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Modules.Indexing.Pipeline;
using ContextIndex.Modules.Indexing.Pipeline.LargeFiles;
using DecodeOutcome = ContextIndex.Engine.Text.DecodeOutcome;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>The streaming chunkers of large files (Markdown, text, YAML, CSV, XML, code), type detection, encodings and the per-file embedding limit.</summary>
public sealed class LargeFileChunkingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Chunks_beyond_the_per_file_embedding_limit_are_keyword_only()
    {
        Assert.False(DocumentBuilder.KeywordOnly(19_999, 20_000));
        Assert.True(DocumentBuilder.KeywordOnly(20_000, 20_000));
        Assert.False(DocumentBuilder.KeywordOnly(1_000_000, 0));
        var chunk = DocumentBuilder.CreateChunk(5, new ExtractedChunk(1, 1, "text", null), "t", "p.md", keywordOnly: true, overlap: "previous words");
        Assert.StartsWith(DocumentBuilder.KeywordOnlyHashPrefix, chunk.TextHash, StringComparison.Ordinal);
        Assert.Contains("previous words", chunk.SearchText, StringComparison.Ordinal);
        Assert.Equal("text", chunk.Text);
    }

    private static string Cases(int count, bool minified)
    {
        var builder = new StringBuilder(minified ? "{\"meta\":{\"v\":1},\"cases\":[" : "{\n  \"meta\": {\"v\": 1},\n  \"cases\": [\n");
        for (var i = 0; i < count; i++)
        {
            var item = minified
                ? $"{{\"id\":{i},\"name\":\"case {i}\",\"result\":{{\"status\":\"{(i % 2 == 0 ? "passed" : "failed")}\",\"ms\":{i * 7}}}}}"
                : $"    {{\n      \"id\": {i},\n      \"name\": \"case {i}\",\n      \"result\": {{\"status\": \"{(i % 2 == 0 ? "passed" : "failed")}\", \"ms\": {i * 7}}}\n    }}";
            builder.Append(item).Append(i < count - 1 ? (minified ? "," : ",\n") : (minified ? "" : "\n"));
        }
        builder.Append(minified ? "],\"tail\":true}" : "  ],\n  \"tail\": true\n}\n");
        return builder.ToString();
    }

    // ───────────────────────── streamed text ─────────────────────────

    private static (List<ExtractedChunk> Chunks, StreamingTextChunker Chunker) ChunkText(string text, ILineClassifier classifier, int target = 300, int max = 600)
    {
        var chunks = new List<ExtractedChunk>();
        var chunker = new StreamingTextChunker(target, max, classifier, chunks.Add);
        chunker.Run(new StringReader(text), Ct);
        return (chunks, chunker);
    }

    private static string Handbook(int chapters)
    {
        var builder = new StringBuilder();
        for (var c = 1; c <= chapters; c++)
        {
            builder.Append("# Chapter ").Append(c).Append("\n\n");
            builder.Append("```\n# not a heading inside a fence\n```\n\n");
            for (var s = 1; s <= 2; s++)
            {
                builder.Append("## ").Append(c).Append('.').Append(s).Append(" Section\n\n");
                builder.Append(string.Join(' ', Enumerable.Repeat("ledger balance", 30))).Append("\n\n");
            }
        }
        return builder.ToString();
    }

    [Fact]
    public void Markdown_chunks_are_exact_slices_cut_at_headings_with_the_heading_trail()
    {
        var text = Handbook(20);
        var classifier = new MarkdownLineClassifier("document:src/h.md");
        var (chunks, chunker) = ChunkText(text, classifier);
        Assert.Equal(text, string.Concat(chunks.Select(c => c.Text)));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))), chunker.ContentHash);
        Assert.Equal(text.Split('\n').Length, chunker.LineCount);
        var lines = text.Split('\n');
        // The line range of each chunk is exactly its text (a chunk that ends with a line break ends on that line).
        foreach (var chunk in chunks)
            Assert.Equal(string.Join('\n', lines[(chunk.StartLine - 1)..chunk.EndLine]) + (chunk.Text.EndsWith('\n') ? "\n" : ""), chunk.Text);
        Assert.Contains(chunks, c => c.HeadingPath == "Chapter 7 > 7.2 Section");
        Assert.All(chunks, c => Assert.True(c.Text.Length <= 600));
        Assert.Equal("Chapter 1", classifier.Title);
        // Headings in fences are not headings: 20 chapters with 2 sections each.
        Assert.Equal(60, classifier.Sections.Count);
        var chapter2 = classifier.Sections.Single(s => s.Title == "Chapter 2");
        Assert.Equal(classifier.Sections.Single(s => s.Title == "Chapter 3").StartLine - 1, chapter2.EndLine);
        Assert.Equal(60, classifier.Entities.Count);
        Assert.Equal(EntityKinds.Section, classifier.Entities[0].Kind);
        Assert.Contains(classifier.Sections, s => s is { Title: "2.1 Section", Numbering: "2.1", Level: 2 });
    }

    [Fact]
    public void A_single_line_longer_than_the_maximum_is_split_and_the_line_numbers_stay_right()
    {
        var text = "first\n" + new string('a', 5000) + "\nlast line\n";
        var (chunks, chunker) = ChunkText(text, new TextLineClassifier());
        Assert.Equal(text, string.Concat(chunks.Select(c => c.Text)));
        Assert.All(chunks, c => Assert.True(c.Text.Length <= 600));
        Assert.Equal(4, chunker.LineCount);
        Assert.Equal(3, chunks[^1].EndLine);
        Assert.Contains(chunks, c => c is { StartLine: 2, EndLine: 2 });
    }

    [Fact]
    public void Yaml_csv_xml_and_code_classifiers_find_their_boundaries()
    {
        var yaml = new YamlLineClassifier();
        Assert.True(yaml.Classify("services:", 1) is { Starts: true, Strong: true, HeadingPath: "services" });
        Assert.True(yaml.Classify("  web:", 2) is { Starts: true, Strong: false, HeadingPath: "services > web" });
        Assert.False(yaml.Classify("    image: nginx", 3).Starts);
        Assert.True(yaml.Classify("---", 4) is { Strong: true });

        var csv = new CsvLineClassifier();
        Assert.Equal("columns: id,name", csv.Classify("id,name", 1).HeadingPath);
        Assert.True(csv.Classify("1,a", 2).Starts);

        var xml = new XmlLineClassifier();
        Assert.False(xml.Classify("<?xml version=\"1.0\"?>", 1).Starts);
        Assert.False(xml.Classify("<catalog>", 2).Starts);
        Assert.True(xml.Classify("  <book id=\"b7\">", 3) is { Strong: true, HeadingPath: "book[b7]" });
        Assert.True(xml.Classify("    <title>X</title>", 4) is { Starts: true, Strong: false });
        Assert.False(xml.Classify("  </book>", 5).Starts);

        var code = new CodeLineClassifier();
        Assert.True(code.Classify("public sealed class OrderService", 1) is { Strong: true, HeadingPath: "public sealed class OrderService" });
        Assert.False(code.Classify("    return 1;", 2).Starts);
        Assert.False(code.Classify("}", 3).Starts);
    }

    // ───────────────────────── the streamed file ─────────────────────────

    private static LargeFileRequest Request(byte[] content, string path, string spool) =>
        new(_ => Task.FromResult<Stream>(new MemoryStream(content, writable: false)), path, "document:src/" + path, 300, 600, spool);

    [Fact]
    public async Task Binary_and_generated_files_are_recognized_by_their_content_and_other_encodings_are_read()
    {
        var spool = Path.Combine(Path.GetTempPath(), "ci-spool-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var binary = new byte[20_000];
            new Random(1).NextBytes(binary);
            binary[100] = 0;
            using (var parse = await LargeFileIndexer.ParseAsync(Request(binary, "dump.md", spool), Ct)) Assert.Equal(DecodeOutcome.Binary, parse.Outcome);
            using (var parse = await LargeFileIndexer.ParseAsync(Request(Encoding.UTF8.GetBytes("// <auto-generated>\nclass A {}\n"), "a.cs", spool), Ct))
                Assert.Equal(DecodeOutcome.Generated, parse.Outcome);

            // Not UTF-8: read again as Windows-1252 (reported), the text exactly.
            var latin = Encoding.Latin1.GetBytes("# Café\n\nCrème brûlée " + new string('x', 400) + "\n");
            using (var parse = await LargeFileIndexer.ParseAsync(Request(latin, "menu.md", spool), Ct))
            {
                Assert.Equal(DecodeOutcome.Text, parse.Outcome);
                Assert.Contains(parse.Notes, n => n.Reason == FileLimitReasons.Encoding);
                Assert.Equal("# Café\n\nCrème brûlée " + new string('x', 400) + "\n", string.Concat(parse.Spool!.Read(100).SelectMany(b => b).Select(c => c.Text)));
                Assert.Equal("Café", parse.Title);
            }

            // UTF-16 JSON with a byte order mark: transcoded for the JSON analyzer.
            var utf16 = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(Cases(30, minified: false))).ToArray();
            using (var parse = await LargeFileIndexer.ParseAsync(Request(utf16, "cases.json", spool), Ct))
            {
                Assert.Equal(DecodeOutcome.Text, parse.Outcome);
                Assert.Equal(Cases(30, minified: false), string.Concat(parse.Spool!.Read(100).SelectMany(b => b).Select(c => c.Text)));
                Assert.Contains(parse.Entities, e => e.Kind == EntityKinds.JsonValue && e.QualifiedName == "/cases/29");
                Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Cases(30, minified: false)))), parse.ContentHash);
            }
        }
        finally
        {
            if (Directory.Exists(spool)) Directory.Delete(spool, recursive: true);
        }
    }

    [Fact]
    public void Chunking_strategies_follow_the_file_type()
    {
        Assert.Equal(LargeFileIndexer.Json, LargeFileIndexer.StrategyFor("data/evidence.json"));
        Assert.Equal(LargeFileIndexer.Markdown, LargeFileIndexer.StrategyFor("docs/handbook.md"));
        Assert.Equal(LargeFileIndexer.Yaml, LargeFileIndexer.StrategyFor("deploy/values.yaml"));
        Assert.Equal(LargeFileIndexer.Xml, LargeFileIndexer.StrategyFor("export/catalog.xml"));
        Assert.Equal(LargeFileIndexer.Csv, LargeFileIndexer.StrategyFor("data/rows.csv"));
        Assert.Equal(LargeFileIndexer.Code, LargeFileIndexer.StrategyFor("src/Generated.cs"));
        Assert.Equal(LargeFileIndexer.Text, LargeFileIndexer.StrategyFor("logs/server.log"));
        Assert.StartsWith("large-file/", LargeFileIndexer.Fingerprint("a.json"), StringComparison.Ordinal);
    }
}
