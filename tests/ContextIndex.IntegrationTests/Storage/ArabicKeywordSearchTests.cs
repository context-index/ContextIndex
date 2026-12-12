// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.IntegrationTests.PostgreSql;
using ContextIndex.Modules.Indexing.Pipeline;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Data.Sqlite;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>
/// Keyword search finds Arabic words with and without their marks (tashkeel) and tatweel, in the indexed text and in the query, on
/// SQLite (FTS5) and PostgreSQL; letter forms (أ, ا) stay distinct and the text of every other script is unchanged.
/// </summary>
public sealed class ArabicKeywordSearchTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Path, title and text of the indexed documents.</summary>
    private static readonly (string Path, string Text)[] Documents =
    [
        ("docs/lesson.md", "كَتَبَ الطَّالِبُ الدَّرْسَ فِي المَدْرَسَةِ"),
        ("docs/reading.md", "قـــرأ المعلم الكتـــاب"),
        // Hamza above written as a combining mark after the alef (decomposed أ, as in some PDFs and macOS file names).
        ("docs/question.md", "سأل الولد عن هٰذا"),
        ("docs/name.md", "أحمد مُحَمَّدٌ"),
        ("docs/english.md", "The student wrote the lesson"),
    ];

    /// <summary>Query → the documents it finds (by path, sorted).</summary>
    public static TheoryData<string, string[]> Queries => new()
    {
        { "كتب", ["docs/lesson.md"] },
        { "كَتَبَ", ["docs/lesson.md"] },
        { "الطالب", ["docs/lesson.md"] },
        { "الدَّرْسَ المَدْرَسَةِ", ["docs/lesson.md"] },
        { "قَرَأَ", ["docs/reading.md"] },
        { "الكتاب", ["docs/reading.md"] },
        { "الكتـــاب", ["docs/reading.md"] },
        { "سأل", ["docs/question.md"] },
        { "سَأَلَ", ["docs/question.md"] },
        { "هذا", ["docs/question.md"] },
        { "محمد", ["docs/name.md"] },
        { "مُحَمَّد", ["docs/name.md"] },
        { "أحمد", ["docs/name.md"] },
        // Alef forms are letters, not marks: احمد (bare alef) is another spelling and does not find أحمد.
        { "احمد", [] },
        { "student wrote", ["docs/english.md"] },
    };

    [Theory]
    [MemberData(nameof(Queries))]
    public async Task Sqlite_keyword_search_matches_arabic_with_and_without_marks(string query, string[] expected)
    {
        var directory = TestPaths.NewTempDirectory("ci-arabic-kw-");
        try
        {
            await using (var store = new SqliteKnowledgeStore(new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "knowledge.db") }.ToString()))
            {
                await store.InitializeAsync(Ct);
                await SeedAsync(store);
                Assert.Equal(expected, await FindAsync(store, query));
            }
            SqliteConnection.ClearAllPools();
        }
        finally
        {
            TestPaths.TryDeleteDirectory(directory);
        }
    }

    [PostgresFact]
    public async Task Postgres_keyword_search_matches_arabic_like_sqlite()
    {
        await using var database = new PostgresTestDatabase();
        await database.InitializeAsync();
        await using var store = await database.CreateStoreAsync();
        await SeedAsync(store);
        foreach (var row in Queries)
        {
            var (query, expected) = row.Data;
            var found = await FindAsync(store, query);
            Assert.True(found.SequenceEqual(expected), query + ": " + string.Join(", ", found));
        }
    }

    private static async Task SeedAsync(IKnowledgeStore store)
    {
        var sourceId = Guid.NewGuid();
        foreach (var (path, text) in Documents) await store.UpsertDocumentAsync(Document(sourceId, path, text), Ct);
    }

    private static async Task<string[]> FindAsync(IKnowledgeStore store, string query)
    {
        var hits = await store.KeywordSearchAsync(new KeywordSearchRequest(query, Filter, 10), Ct);
        var documents = (await store.GetDocumentsAsync(hits.Select(h => h.DocumentId).Distinct().ToList(), Ct)).ToDictionary(d => d.Id, d => d.Path);
        return hits.Select(h => documents[h.DocumentId]).Distinct().Order(StringComparer.Ordinal).ToArray();
    }

    private static KnowledgeFilter Filter => new() { ProjectIds = ["arabic"] };

    private static DocumentWrite Document(Guid sourceId, string path, string text) => new()
    {
        ProjectId = "arabic", SourceId = sourceId, SourceName = "src", Path = path, DocumentKey = "doc:arabic/" + path, Title = Path.GetFileName(path),
        Kind = "markdown", Content = text, ContentHash = "h-" + path, LineCount = 1, AnalyzerFingerprint = "arabic",
        Chunks = [new ChunkWrite(0, 1, 1, text, DocumentBuilder.BuildSearchText(Path.GetFileName(path), null, text, path), "t-" + path, null, 8)],
    };

    [Fact]
    public void Marks_and_tatweel_are_removed_and_letters_kept()
    {
        Assert.Equal("كتب الطالب الدرس", KeywordText.Normalize("كَتَبَ الطَّالِبُ الدَّرْسَ"));
        Assert.Equal("محمد كتاب", KeywordText.Normalize("مُحَمَّدٌ كتـــاب"));
        // Superscript (dagger) alef, Quranic small high signs and the signs above the letters (U+0610–U+061A).
        Assert.Equal("هذا الرحمن", KeywordText.Normalize("هٰذَا الرَّحْمٰنِۖ"));
        Assert.Equal("صلى", KeywordText.Normalize("صلىؐ"));
        // Decomposed hamza and madda join their letter (the precomposed form); without such a letter they are removed.
        Assert.Equal("سأل إلى آمن مؤمن ذئب", KeywordText.Normalize("سأل إلى آمن مؤمن ذئب"));
        Assert.Equal("أكل", KeywordText.Normalize("أَكل"));
        Assert.Equal("سما", KeywordText.Normalize("سمٔا"));
        // Letter forms that distinguish words stay: alef forms, alef maqsura and yeh, teh marbuta and heh.
        const string letters = "أ إ آ ٱ ا ى ي ة ه ء ؤ ئ";
        Assert.Same(letters, KeywordText.Normalize(letters));
        // Persian and Urdu letters stay (they are letters of the Arabic blocks, not marks); a zero-width non-joiner too.
        const string persian = "پژوهش گچ می‌خواهم ہے ۓ";
        Assert.Same(persian, KeywordText.Normalize(persian));
    }

    [Theory]
    [InlineData("Müller CAFÉ naïve naïve café Tiếng Việt ǖ")] // Latin diacritics: FTS5 removes them itself
    [InlineData("עִבְרִית שָׁלוֹם")] // Hebrew points
    [InlineData("हिन्दी कम काम")] // Devanagari vowel signs and virama
    [InlineData("ภาษาไทย ที่นี่")] // Thai vowels and tone marks
    [InlineData("ܫܠܵܡܵܐ")] // Syriac vowels
    [InlineData("ދިވެހި")] // Thaana vowels (always written)
    [InlineData("ΣΊΣΥΦΟΣ Привет 東京都 한국어 a҃b")]
    [InlineData("System.Text.Json customer_id src/Foo/Bar.cs ٣٤ ٫ ؟ ، ؛")] // also Arabic digits and punctuation
    public void Text_without_arabic_marks_is_unchanged(string text)
    {
        Assert.Same(text, KeywordText.Normalize(text));
        Assert.StartsWith("t\n" + text, DocumentBuilder.BuildSearchText("t", null, text, null), StringComparison.Ordinal);
    }

    [Fact]
    public void Query_terms_drop_marks_and_keep_other_scripts()
    {
        Assert.Equal(["كتب", "الطالب"], KnowledgeRows.QueryTerms("كَتَبَ الطَّالِبُ"));
        Assert.Equal(["الكتاب"], KnowledgeRows.QueryTerms("الكتـــاب"));
        Assert.Equal(["müller", "كتب", "customerid", "customer", "id"], KnowledgeRows.QueryTerms("Müller كَتَبَ CustomerId"));
    }

    [Fact]
    public void Excerpts_start_at_the_arabic_line_whatever_marks_the_query_or_text_carry()
    {
        const string chunk = "line one\nline two\nline three\nline four\nكَتَبَ الطَّالِبُ الدَّرْسَ\nline six";
        foreach (var query in new[] { "الطالب", "الطَّالِبُ" })
        {
            var (text, start, _) = ExcerptBuilder.Build(chunk, 10, ExcerptBuilder.Terms(query));
            Assert.Equal(13, start);
            Assert.StartsWith("line four\nكَتَبَ", text, StringComparison.Ordinal);
        }
    }
}
