// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text.Json;

namespace ContextIndex.UnitTests.Indexing;

/// <summary>The file size limits of large files and the streaming JSON structure analysis (chunks, JSON value entities, reads by JSON Pointer).</summary>
public sealed class LargeFileTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ───────────────────────── limits ─────────────────────────

    [Fact]
    public void The_most_specific_limit_wins_and_stays_within_the_ceiling()
    {
        Assert.Equal(FileSizeLimits.DefaultKb, FileSizeLimits.ResolveKb(0, null, FileSizeLimits.DefaultKb));
        Assert.Equal(1024, FileSizeLimits.ResolveKb(0, 1024, FileSizeLimits.DefaultKb));
        Assert.Equal(64, FileSizeLimits.ResolveKb(64, 1024, FileSizeLimits.DefaultKb));
        Assert.Equal(FileSizeLimits.CeilingKb, FileSizeLimits.ResolveKb(int.MaxValue, null, 1));
        Assert.Equal("folder", FileSizeLimits.SourceOf(64, 1024));
        Assert.Equal("project", FileSizeLimits.SourceOf(0, 1024));
        Assert.Equal("server", FileSizeLimits.SourceOf(0, null));
        Assert.Equal(1024, FileSizeLimits.SuggestKbFor(5_000));
        Assert.Equal(256 * 1024, FileSizeLimits.SuggestKbFor(209_722_007));
        Assert.Equal(64 * 1024, FileSizeLimits.SuggestKbFor(45_045_246));
        Assert.Equal(FileSizeLimits.CeilingKb, FileSizeLimits.SuggestKbFor(5L * 1024 * 1024 * 1024));
        Assert.True(FileSizeLimits.BeyondCeiling(5L * 1024 * 1024 * 1024));
        Assert.Equal("256 MB", FileSizeLimits.Format(FileSizeLimits.DefaultKb));
        Assert.Equal("4 GB", FileSizeLimits.Format(FileSizeLimits.CeilingKb));
        Assert.Equal("1.5 MB", FileSizeLimits.Format(1536));
        Assert.False(FileSizeLimits.IsValidKb(0));
        Assert.False(FileSizeLimits.IsValidKb(FileSizeLimits.CeilingKb + 1));
    }

    [Fact]
    public void Settings_of_an_earlier_version_get_the_new_default_unless_an_administrator_chose_a_limit()
    {
        var old = new SystemSettings { DefaultsRevision = 5, MaxFileSizeKb = FileSizeLimits.LegacyDefaultKb }.UpgradeDefaults();
        Assert.Equal(FileSizeLimits.DefaultKb, old.MaxFileSizeKb);
        var chosen = new SystemSettings { DefaultsRevision = 5, MaxFileSizeKb = 10_240 }.UpgradeDefaults();
        Assert.Equal(10_240, chosen.MaxFileSizeKb);
        Assert.Equal(SystemSettings.CurrentDefaultsRevision, chosen.DefaultsRevision);
        Assert.Equal(FileSizeLimits.DefaultKb, new SystemSettings().MaxFileSizeKb);
        Assert.Equal(20_000, new SystemSettings().EmbeddingMaxChunksPerFile);
    }

    // ───────────────────────── JSON ─────────────────────────

    private static (List<ExtractedChunk> Chunks, JsonStructureResult Result) Chunk(string json, int target = 200, int max = 400, JsonChunkerOptions? options = null)
    {
        var chunks = new List<ExtractedChunk>();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var result = JsonStructureChunker.Run(stream, options ?? new JsonChunkerOptions { TargetCharacters = target, MaxCharacters = max }, chunks.Add, Ct);
        return (chunks, result);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Json_chunks_are_exact_slices_cut_at_values_with_their_pointer(bool minified)
    {
        var json = Cases(300, minified);
        var (chunks, result) = Chunk(json);
        Assert.Equal(json, string.Concat(chunks.Select(c => c.Text)));
        Assert.Null(result.Error);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json))), result.ContentHash);
        Assert.Equal(json.Split('\n').Length, result.LineCount);
        Assert.True(chunks.Count > 10);
        Assert.All(chunks, c => Assert.True(c.Text.Length <= 800, $"{c.Text.Length} characters"));
        // Every chunk but the first starts at a case (an element of the large array) and names it by pointer.
        Assert.Contains(chunks, c => c.HeadingPath?.StartsWith("/cases/", StringComparison.Ordinal) == true);
        Assert.Contains(chunks, c => c.HeadingPath?.Contains(" … /cases/", StringComparison.Ordinal) == true);
        if (!minified)
        {
            Assert.All(chunks.Skip(1), c => Assert.StartsWith("  ", c.Text, StringComparison.Ordinal));
            var lines = json.Split('\n');
            foreach (var chunk in chunks)
                Assert.Equal(string.Join('\n', lines[(chunk.StartLine - 1)..chunk.EndLine]) + (chunk.Text.EndsWith('\n') ? "\n" : ""), chunk.Text);
        }
        // Values of the first levels are entities with pointer, type and hash; containers of the first two levels are sections.
        Assert.Contains(result.Nodes, n => n is { Pointer: "/cases", Kind: "array", Depth: 1, ChildCount: 300 });
        Assert.Contains(result.Nodes, n => n is { Pointer: "/cases/12/result", Kind: "object", Depth: 3 });
        Assert.Contains(result.Nodes, n => n is { Pointer: "/tail", Kind: "boolean", Preview: "true" });
        Assert.Contains(result.Sections, s => s is { Title: "/cases", Level: 1 });
        Assert.Contains(result.Sections, s => s is { Title: "/cases/299", Level: 2 });
        Assert.Contains(result.Sections, s => s is { Title: "/tail", Level: 1 });
    }

    [Fact]
    public void A_value_hash_ignores_the_formatting()
    {
        var pretty = Chunk(Cases(20, minified: false)).Result.Nodes;
        var minified = Chunk(Cases(20, minified: true)).Result.Nodes;
        Assert.Equal(pretty.Single(n => n.Pointer == "/cases/7").Hash, minified.Single(n => n.Pointer == "/cases/7").Hash);
        Assert.NotEqual(pretty.Single(n => n.Pointer == "/cases/7").Hash, pretty.Single(n => n.Pointer == "/cases/8").Hash);
    }

    [Fact]
    public void Entities_are_limited_per_depth_so_records_come_before_their_fields()
    {
        var (_, result) = Chunk(Cases(500, minified: true), options: new JsonChunkerOptions { MaxEntities = 100 });
        Assert.True(result.EntitiesCapped);
        Assert.True(result.Nodes.Count <= 100);
        Assert.Equal(50, result.Nodes.Count(n => n.Depth == 2));
        Assert.Contains(result.Nodes, n => n.Pointer == "/cases");
    }

    [Fact]
    public void Invalid_json_keeps_the_structure_before_the_error_and_chunks_the_rest()
    {
        var json = Cases(50, minified: false);
        var broken = json[..(json.Length / 2)] + "\n  oops, not json\n" + new string('y', 3000) + "\n";
        var (chunks, result) = Chunk(broken);
        Assert.Equal(broken, string.Concat(chunks.Select(c => c.Text)));
        Assert.NotNull(result.Error);
        Assert.NotNull(result.ErrorLine);
        Assert.Contains(result.Nodes, n => n.Pointer == "/cases/3");
    }

    [Fact]
    public void A_huge_string_is_split_at_word_boundaries_and_comments_and_trailing_commas_are_accepted()
    {
        var words = string.Join(' ', Enumerable.Range(0, 3000).Select(i => "word" + i));
        var json = "{\n  // a comment\n  \"text\": \"" + words + "\",\n  \"list\": [1, 2, 3,],\n}\n";
        var (chunks, result) = Chunk(json);
        Assert.Null(result.Error);
        Assert.Equal(json, string.Concat(chunks.Select(c => c.Text)));
        Assert.All(chunks, c => Assert.True(c.Text.Length <= 800));
        Assert.Contains(result.Nodes, n => n is { Pointer: "/list", ChildCount: 3 });
    }

    [Fact]
    public void Pointers_escape_slashes_and_tildes()
    {
        var (_, result) = Chunk("{\"a/b\": {\"c~d\": 1}}");
        Assert.Contains(result.Nodes, n => n.Pointer == "/a~1b/c~0d");
        Assert.Equal(["a/b", "c~d"], JsonPointer.Parse("/a~1b/c~0d"));
        Assert.Empty(JsonPointer.Parse(""));
        Assert.Throws<FormatException>(() => JsonPointer.Parse("cases/1"));
    }

    // ───────────────────────── JSON values by pointer ─────────────────────────

    private static JsonPointerValue Read(string json, string pointer, int maxCharacters = 10_000, int maxChildren = 5) =>
        JsonPointerReader.Read(new MemoryStream(Encoding.UTF8.GetBytes(json)), pointer, maxCharacters, maxChildren, Ct);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_value_is_read_by_pointer_without_the_rest_of_the_document(bool minified)
    {
        var json = Cases(200, minified);
        var value = Read(json, "/cases/150/result");
        Assert.True(value.Found, value.Error);
        Assert.Equal("object", value.Kind);
        Assert.Equal(2, value.ChildCount);
        Assert.Equal(["/cases/150/result/status", "/cases/150/result/ms"], value.Children);
        Assert.Contains("\"status\"", value.Json, StringComparison.Ordinal);
        Assert.Contains("passed", value.Json, StringComparison.Ordinal);
        var hash = Chunk(json).Result.Nodes.Single(n => n.Pointer == "/cases/150/result").Hash;
        Assert.Equal(hash, value.Hash);

        var array = Read(json, "/cases", maxCharacters: 100);
        Assert.Equal(200, array.ChildCount);
        Assert.True(array.Truncated);
        Assert.Equal(5, array.Children.Count);
        Assert.True(array.ChildrenTruncated);
        Assert.Equal(json.TrimEnd('\n'), Read(json, "", maxCharacters: 1_000_000).Json!.TrimEnd('\n'));
        Assert.Equal("199", Read(json, "/cases/199/id").Json);
        Assert.False(Read(json, "/cases/200").Found);
        Assert.False(Read(json, "/nope/1").Found);
        Assert.False(Read(json, "/cases/1/id/deeper").Found);
        if (!minified) Assert.Equal(json.Split('\n').ToList().FindIndex(l => l.Contains("\"id\": 150,", StringComparison.Ordinal)), value.StartLine - 3);
    }

    [Fact]
    public void Invalid_json_before_the_value_is_reported()
    {
        var value = Read("{\"a\": [1, 2,, 3], \"b\": 1}", "/b");
        Assert.False(value.Found);
        Assert.Contains("invalid", value.Error, StringComparison.OrdinalIgnoreCase);
    }
}
