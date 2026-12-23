// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Text;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Text;
using ContextIndex.Core.Text.Json;
using DecodeOutcome = ContextIndex.Engine.Text.DecodeOutcome;
using TextDecoder = ContextIndex.Engine.Text.TextDecoder;

namespace ContextIndex.Modules.Indexing.Pipeline.LargeFiles;

/// <summary>A streamed file to parse (<see cref="LargeFileIndexer"/>).</summary>
/// <param name="Open">Opens the file (again: a file that is not valid UTF-8 is read a second time as Windows-1252).</param>
internal sealed record LargeFileRequest(Func<CancellationToken, Task<Stream>> Open, string RelativePath, string DocumentKey, int ChunkTarget, int ChunkMax,
    string SpoolDirectory);

/// <summary>A limit that applied to a streamed file (recorded as a diagnostic with its reason).</summary>
internal sealed record FileLimitNote(string Reason, DiagnosticSeverity Severity, string Message, int? Line = null);

/// <summary>The result of parsing a streamed file: its chunks are in <see cref="Spool"/> (disposed with this object).</summary>
internal sealed class LargeFileParse : IDisposable
{
    public DecodeOutcome Outcome { get; init; }
    public string ContentHash { get; set; } = "";
    public int LineCount { get; set; }
    public string? Title { get; set; }
    public string Strategy { get; init; } = "";
    public string EncodingName { get; set; } = "utf-8";
    /// <summary>The first characters of the text (document kind detection by shebang).</summary>
    public string Head { get; set; } = "";
    public List<ExtractedSection> Sections { get; } = [];
    public List<ExtractedEntity> Entities { get; } = [];
    public List<FileLimitNote> Notes { get; } = [];
    public ChunkSpool? Spool { get; set; }

    public void Dispose() => Spool?.Dispose();
}

/// <summary>
/// Indexes files above <see cref="FileSizeLimits.StreamingThresholdBytes"/> as a stream: type detection on the first bytes (binary and generated
/// files are excluded by their content), the encoding (byte order mark, strict UTF-8, Windows-1252 otherwise), then one pass that chunks the
/// text at the structure of its format into a <see cref="ChunkSpool"/>: JSON values by JSON Pointer (<see cref="JsonStructureChunker"/>),
/// Markdown headings, YAML keys, XML elements, CSV rows, top-level code declarations, paragraphs and log records of text; size-based chunks
/// everywhere else. Memory stays bounded by the chunk size (and, for JSON, the largest single value) whatever the file's size.
/// </summary>
internal static class LargeFileIndexer
{
    /// <summary>
    /// Raised when the chunking, the extracted structure or the keyword text of streamed files changes (files are indexed again).
    /// 2: keyword text without Arabic marks and tatweel.
    /// </summary>
    public const string Version = "2";
    private const int HeadBytes = 8192;

    public const string Json = "json";
    public const string Markdown = "markdown";
    public const string Yaml = "yaml";
    public const string Xml = "xml";
    public const string Csv = "csv";
    public const string Code = "code";
    public const string Text = "text";

    /// <summary>The chunking strategy of a file by its name.</summary>
    public static string StrategyFor(string relativePath)
    {
        var extension = Path.GetExtension(relativePath).ToLowerInvariant();
        switch (extension)
        {
            case ".json" or ".jsonc" or ".geojson" or ".har": return Json;
            case ".md" or ".markdown" or ".mdx": return Markdown;
            case ".yml" or ".yaml": return Yaml;
            case ".xml" or ".xsd" or ".xsl" or ".xslt" or ".svg" or ".html" or ".htm" or ".xhtml" or ".config" or ".resx" or ".csproj" or ".props" or ".targets" or ".nuspec" or ".plist":
                return Xml;
            case ".csv" or ".tsv" or ".psv": return Csv;
            case ".txt" or ".text" or ".log" or ".out" or ".rst" or ".adoc" or ".org" or ".tex": return Text;
        }
        return SourceLanguages.ForPath(relativePath) is { } language && language.Depth != LanguageDepth.Text && language.Depth != LanguageDepth.Configuration ? Code
            : SourceLanguages.ForPath(relativePath) is { Id: "yaml" } ? Yaml
            : Text;
    }

    /// <summary>Analyzer fingerprint of a streamed file (instead of the analyzers' fingerprint, which does not apply to it).</summary>
    public static string Fingerprint(string relativePath) => $"large-file/{Version}:{StrategyFor(relativePath)}";

    public static async Task<LargeFileParse> ParseAsync(LargeFileRequest request, CancellationToken cancellationToken)
    {
        var strategy = StrategyFor(request.RelativePath);
        var stream = await request.Open(cancellationToken);
        byte[] head;
        try
        {
            head = await ReadHeadAsync(stream, cancellationToken);
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
        var outcome = TextDecoder.Sniff(head);
        if (outcome != DecodeOutcome.Text)
        {
            await stream.DisposeAsync();
            return new LargeFileParse { Outcome = outcome, Strategy = strategy };
        }
        var bom = TextDecoder.EncodingFromBom(head);
        var parse = new LargeFileParse { Outcome = DecodeOutcome.Text, Strategy = strategy, Spool = new ChunkSpool(request.SpoolDirectory) };
        try
        {
            try
            {
                using var input = new PrefixedStream(head, bom?.BomLength ?? 0, stream);
                using (ContextIndex.Core.Resources.BackgroundPriority.Enter()) Run(request, strategy, input, bom?.Encoding ?? TextDecoder.Utf8Strict, parse, cancellationToken);
                parse.EncodingName = bom is null ? "utf-8" : bom.Value.Encoding.WebName;
            }
            catch (DecoderFallbackException) when (bom is null)
            {
                // Not valid UTF-8: read the file again as Windows-1252 (as the in-memory decoder does).
                parse.Spool.Reset();
                parse.Sections.Clear();
                parse.Entities.Clear();
                parse.Notes.Clear();
                await using var again = await request.Open(cancellationToken);
                using (ContextIndex.Core.Resources.BackgroundPriority.Enter()) Run(request, strategy, again, TextDecoder.Fallback, parse, cancellationToken);
                parse.EncodingName = TextDecoder.Fallback.WebName;
                parse.Notes.Add(new FileLimitNote(FileLimitReasons.Encoding, DiagnosticSeverity.Info,
                    $"The file is not valid UTF-8 and was read as {TextDecoder.Fallback.WebName}."));
            }
            return parse;
        }
        catch
        {
            parse.Dispose();
            throw;
        }
    }

    private static void Run(LargeFileRequest request, string strategy, Stream input, Encoding encoding, LargeFileParse parse, CancellationToken cancellationToken)
    {
        var spool = parse.Spool!;
        var head = new StringBuilder();
        void OnChunk(ExtractedChunk chunk)
        {
            if (head.Length < 4096) head.Append(chunk.Text.AsSpan(0, Math.Min(chunk.Text.Length, 4096 - head.Length)));
            spool.Add(chunk);
        }
        if (strategy == Json)
        {
            // The JSON analyzer reads UTF-8: other encodings are transcoded on the fly.
            using var utf8 = encoding is UTF8Encoding ? input : Encoding.CreateTranscodingStream(input, encoding, Encoding.UTF8, leaveOpen: true);
            var result = JsonStructureChunker.Run(utf8, new JsonChunkerOptions { TargetCharacters = request.ChunkTarget, MaxCharacters = request.ChunkMax }, OnChunk,
                cancellationToken);
            parse.ContentHash = result.ContentHash;
            parse.LineCount = result.LineCount;
            parse.Title = Path.GetFileName(request.RelativePath);
            parse.Sections.AddRange(result.Sections);
            parse.Entities.AddRange(JsonStructureEntities.ToEntities(result.Nodes, request.DocumentKey));
            if (result.Error is { } error)
                parse.Notes.Add(new FileLimitNote(FileLimitReasons.Analyzer, DiagnosticSeverity.Warning,
                    error + " The structure before it is indexed; the rest is chunked by size.", result.ErrorLine));
            if (result.EntitiesCapped)
                parse.Notes.Add(new FileLimitNote(FileLimitReasons.Analyzer, DiagnosticSeverity.Info,
                    $"{result.Nodes.Count.ToString("N0", CultureInfo.InvariantCulture)} JSON values are recorded as entities (the limit per file, by depth); " +
                    "every value stays searchable and readable by JSON Pointer (get_json_value)."));
            if (result.SectionsCapped)
                parse.Notes.Add(new FileLimitNote(FileLimitReasons.Analyzer, DiagnosticSeverity.Info,
                    $"The outline lists the first {result.Sections.Count.ToString("N0", CultureInfo.InvariantCulture)} JSON containers."));
        }
        else
        {
            StructureClassifier classifier = strategy switch
            {
                Markdown => new MarkdownLineClassifier(request.DocumentKey),
                Yaml => new YamlLineClassifier(),
                Xml => new XmlLineClassifier(),
                Csv => new CsvLineClassifier(),
                Code => new CodeLineClassifier(),
                _ => new TextLineClassifier(),
            };
            using var reader = new StreamReader(input, encoding, detectEncodingFromByteOrderMarks: false, bufferSize: 1 << 16, leaveOpen: true);
            var chunker = new StreamingTextChunker(request.ChunkTarget, request.ChunkMax, classifier, OnChunk);
            chunker.Run(reader, cancellationToken);
            parse.ContentHash = chunker.ContentHash;
            parse.LineCount = chunker.LineCount;
            parse.Title = classifier.Title;
            parse.Sections.AddRange(classifier.Sections);
            parse.Entities.AddRange(classifier.Entities);
            if (classifier.Capped)
                parse.Notes.Add(new FileLimitNote(FileLimitReasons.Analyzer, DiagnosticSeverity.Info,
                    $"The outline of this file is limited ({classifier.Sections.Count.ToString("N0", CultureInfo.InvariantCulture)} sections, " +
                    $"{classifier.Entities.Count.ToString("N0", CultureInfo.InvariantCulture)} section entities); all of its text is indexed."));
            if (strategy == Code)
                parse.Notes.Add(new FileLimitNote(FileLimitReasons.Analyzer, DiagnosticSeverity.Info,
                    $"Source files larger than {FileSizeLimits.FormatBytes(FileSizeLimits.StreamingThresholdBytes)} are indexed as text chunked at top-level " +
                    "declarations; their symbols and relations are not extracted."));
        }
        parse.Head = head.ToString();
    }

    private static async Task<byte[]> ReadHeadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[HeadBytes];
        var filled = 0;
        while (filled < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(filled), cancellationToken);
            if (read == 0) break;
            filled += read;
        }
        return filled == buffer.Length ? buffer : buffer[..filled];
    }

    /// <summary>The first bytes (already read for type detection, without a byte order mark) followed by the rest of the stream.</summary>
    private sealed class PrefixedStream(byte[] head, int skip, Stream rest) : Stream
    {
        private int position = skip;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (position < head.Length)
            {
                var count = Math.Min(buffer.Length, head.Length - position);
                head.AsSpan(position, count).CopyTo(buffer);
                position += count;
                return count;
            }
            return rest.Read(buffer);
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) rest.Dispose();
            base.Dispose(disposing);
        }
    }
}
