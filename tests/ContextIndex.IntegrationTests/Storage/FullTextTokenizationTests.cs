// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text;
using ContextIndex.Infrastructure.PostgreSql;
using Dapper;
using Microsoft.Data.Sqlite;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>
/// The PostgreSQL store tokenizes chunks and queries itself (<see cref="PostgresFullText"/>) so that its keyword index holds the same
/// tokens as the SQLite store's FTS5 index (<c>unicode61 remove_diacritics 2</c>). Compared with FTS5 itself: code identifiers,
/// paths and multilingual text, and every character of the scripts and symbol blocks that occur in indexed text.
/// </summary>
public sealed class FullTextTokenizationTests
{
    private static async Task<SqliteConnection> Fts5Async()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await connection.ExecuteAsync("""
            CREATE VIRTUAL TABLE t USING fts5(x, tokenize='unicode61 remove_diacritics 2');
            CREATE VIRTUAL TABLE v USING fts5vocab(t, 'instance');
            """);
        return connection;
    }

    /// <summary>FTS5's tokens of every row (in token order).</summary>
    private static async Task<Dictionary<long, List<string>>> Fts5TokensAsync(SqliteConnection connection, IReadOnlyList<string> texts)
    {
        await connection.ExecuteAsync("DELETE FROM t");
        await using (var tx = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken))
        {
            for (var i = 0; i < texts.Count; i++)
                await connection.ExecuteAsync("INSERT INTO t(rowid, x) VALUES (@id, @text)", new { id = i + 1L, text = texts[i] }, tx);
            await tx.CommitAsync(TestContext.Current.CancellationToken);
        }
        var tokens = texts.Select((_, i) => (i + 1L, new List<(long Offset, string Term)>())).ToDictionary(p => p.Item1, p => p.Item2);
        foreach (var row in await connection.QueryAsync<(long Doc, string Term, long Offset)>("SELECT doc, term, offset FROM v"))
            tokens[row.Doc].Add((row.Offset, row.Term));
        return tokens.ToDictionary(p => p.Key, p => p.Value.OrderBy(t => t.Offset).Select(t => t.Term).ToList());
    }

    [Theory]
    [InlineData("System.Text.Json readme.md src/Foo/Bar.cs https://example.com/a/b?q=1 user@mail.com v1.2.3 3.14 List<string> customer_id x86_64")]
    [InlineData("CustomerId e-mail don't &amp; <div class=\"x\">a&b</div> C:\\Program Files\\App a.b.c.d foo::bar $var @attr #tag 50% (x) [y] {z}")]
    [InlineData("Müller ÄRGER Straße Café naïve Ærø Øresund Đorđe Łódź İstanbul ǅemal ſchrift µm Ωmega ΣΊΣΥΦΟΣ")]
    [InlineData("Tiếng Việt ạệờ Ș ț ơ ư ǖ ǡ ǣ ǽ ǿ nai\u0308ve cafe\u0301 a\u0301b \u0301x a\u0483b ½ ² x²y ª №5 ①")]
    [InlineData("Привет мир 東京都 ภาษาไทย 한국어 الع\u064Eر\u064Eب\u0650ي\u064E\u0651ة ע\u05B4ב\u05B0ר\u05B4ית हिन\u094Dदी don’t a→b «quote» „Zitat“ — – … • ・ 、。「」 ＡＢＣ ｱ")]
    [InlineData("😀smile 𠀀x \ue000pu a\u00adb a\u200bb ٣٤ 1e10 0x1F 3D 2nd \t\r\n tabs\tand\nlines")]
    public async Task Tokens_equal_the_fts5_tokens_of_code_paths_and_multilingual_text(string text)
    {
        await using var connection = await Fts5Async();
        var expected = (await Fts5TokensAsync(connection, [text]))[1];
        Assert.Equal(expected, PostgresFullText.Tokenize(text));
    }

    [Fact]
    public async Task Every_character_of_the_indexed_scripts_and_symbol_blocks_is_folded_or_separated_like_fts5()
    {
        // Latin (with Extended-A/B, IPA), Greek, Cyrillic, Armenian, Hebrew, Arabic, Devanagari, Thai, Hangul Jamo, Latin and Greek
        // Extended, General Punctuation, currency, letter-like, number forms, arrows, math, box drawing, shapes, dingbats, CJK
        // punctuation, kana, a CJK sample, Hangul syllables (sample) and the half/full-width forms. Characters assigned after
        // FTS5's Unicode tables were generated (Unicode 6.1) are left out: FTS5 treats them as token characters.
        (int From, int To)[] ranges =
        [
            (0x0000, 0x036F), (0x0370, 0x037E), (0x0384, 0x0527), (0x0531, 0x058A), (0x05B0, 0x05F4), (0x0600, 0x0603), (0x0606, 0x061B),
            (0x061E, 0x06FF), (0x0900, 0x0977), (0x0E01, 0x0E5B), (0x1100, 0x11FF), (0x1E00, 0x1EFF), (0x1F00, 0x1FFE), (0x2000, 0x2064),
            (0x20A0, 0x20B9), (0x2100, 0x2189), (0x2190, 0x23F3), (0x2500, 0x26FF), (0x2701, 0x27BF), (0x3000, 0x30FF), (0x4E00, 0x4FFF),
            (0xAC00, 0xAD00), (0xFF01, 0xFFEE),
        ];
        var characters = ranges.SelectMany(r => Enumerable.Range(r.From, r.To - r.From + 1))
            .Where(cp => cp is < 0xD800 or > 0xDFFF && CharUnicodeInfo.GetUnicodeCategory(cp) != UnicodeCategory.OtherNotAssigned && cp != 0)
            .ToList();
        // Each character between two letters shows whether it separates tokens, is dropped inside a token or how it is folded.
        var texts = characters.Select(cp => "a" + char.ConvertFromUtf32(cp) + "b").ToList();
        await using var connection = await Fts5Async();
        var expected = await Fts5TokensAsync(connection, texts);
        var differences = new List<string>();
        for (var i = 0; i < texts.Count; i++)
        {
            var actual = PostgresFullText.Tokenize(texts[i]);
            if (!actual.SequenceEqual(expected[i + 1]))
                differences.Add($"U+{characters[i]:X4}: FTS5 [{string.Join(", ", expected[i + 1])}], PostgreSQL store [{string.Join(", ", actual)}]");
        }
        Assert.True(characters.Count > 5_000, characters.Count.ToString(CultureInfo.InvariantCulture));
        Assert.True(differences.Count == 0, $"{differences.Count} characters differ:\n" + string.Join('\n', differences.Take(60)));
    }

    [Fact]
    public void Chunk_vectors_list_every_lexeme_with_its_positions_and_count_tokens_like_fts5()
    {
        var (vector, tokens) = PostgresFullText.BuildVector("Order orders ORDER\nCustomerId customer_id");
        Assert.Equal(6, tokens);
        Assert.Equal("'order':1,3 'orders':2 'customerid':4 'customer':5 'id':6", vector);
        Assert.Equal(("", 0), PostgresFullText.BuildVector(" -- ... ;; "));

        // PostgreSQL limits: 256 positions per lexeme, positions up to 16,383, lexemes up to 2,046 bytes.
        var (repeated, count) = PostgresFullText.BuildVector(string.Join(' ', Enumerable.Repeat("word", 20_000)));
        Assert.Equal(20_000, count);
        Assert.Equal(PostgresFullText.MaxPositionsPerLexeme, repeated.Split(',').Length);
        var (longToken, _) = PostgresFullText.BuildVector(new string('x', 3000) + " short");
        Assert.Equal("'short':2", longToken);
        var (late, _) = PostgresFullText.BuildVector(string.Join(' ', Enumerable.Range(0, 17_000).Select(i => "w" + i.ToString(CultureInfo.InvariantCulture))));
        Assert.Contains("'w16999':16383", late, StringComparison.Ordinal);
    }

    [Fact]
    public void Query_terms_are_fts5_phrases_as_safe_tsquery_operands()
    {
        // The SQLite store's terms (whole words plus split identifiers), tokenized like the chunks; prefix from four characters on.
        Assert.Equal(["'customerid':*", "'customer':*", "'id'"], PostgresFullText.BuildQueryTerms("CustomerId"));
        Assert.Equal(["'customer' <-> 'id':*", "'customer':*", "'id'"], PostgresFullText.BuildQueryTerms("customer_id"));
        Assert.Equal(["'muller':*", "'cafe':*", "'json':*"], PostgresFullText.BuildQueryTerms("Müller CAFÉ json"));
        // Terms that fold to the same tokens stay separate operands (FTS5 sums BM25 over all phrases).
        Assert.Equal(["'muller':*", "'muller':*"], PostgresFullText.BuildQueryTerms("Müller muller"));
        // Query syntax never reaches the tsquery: only letters and digits are quoted.
        Assert.Equal(["'orders':*", "'xy'"], PostgresFullText.BuildQueryTerms("orders' & !(xy:*) <-> '"));
        Assert.Empty(PostgresFullText.BuildQueryTerms("!! ' : * __"));
        Assert.All(PostgresFullText.BuildQueryTerms("a'b\\c\"d x\u0000y"), t => Assert.DoesNotContain('\\', t));
    }

    [Fact]
    public void Tokenizing_a_large_chunk_is_fast()
    {
        var text = new StringBuilder();
        for (var i = 0; i < 2_000; i++) text.Append("public sealed class CustomerOrderService_").Append(i).Append(" { Müller.Straße(\"x\"); } // Café\n");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 20; i++) PostgresFullText.BuildVector(text.ToString());
        Assert.True(watch.ElapsedMilliseconds < 5_000, $"{watch.ElapsedMilliseconds} ms for 20 × {text.Length} characters");
    }
}
