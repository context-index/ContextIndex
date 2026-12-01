// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Modules.Knowledge.Search;

/// <summary>
/// Recognizes test files by the path conventions of the common languages and test frameworks, and queries that are explicitly about
/// tests. Used by the search's test-file prior (<see cref="SearchService"/>): when a query names a symbol that a source file defines,
/// test files of that symbol rank slightly below the definition instead of above it.
/// </summary>
/// <remarks>
/// Folders: <c>test/</c>, <c>tests/</c>, <c>__tests__/</c>, <c>spec/</c>, <c>specs/</c>, <c>testing/</c>, <c>testdata/</c>, <c>e2e/</c>,
/// .NET test projects (<c>Shop.Tests/</c>, <c>Shop.UnitTests/</c>, <c>Shop_IntegrationTests/</c>), Gradle/Kotlin source sets
/// (<c>src/test/</c>, <c>androidTest/</c>, <c>jvmTest/</c>). File names: <c>OrderServiceTests.cs</c>, <c>OrderServiceTest.java</c>,
/// <c>OrderServiceSpec.scala</c>, <c>OrderServiceIT.java</c>, <c>order_service_test.go</c>, <c>test_order_service.py</c>,
/// <c>order_service_test.py</c>, <c>conftest.py</c>, <c>order-service.spec.ts</c>, <c>order.test.js</c>, <c>orders.e2e-spec.ts</c>,
/// <c>order_spec.rb</c>, <c>order_test.dart</c>, <c>order_test.exs</c>, <c>order_unittest.cc</c>.
/// </remarks>
public static class TestFiles
{
    private static readonly HashSet<string> TestFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "test", "tests", "__tests__", "__test__", "spec", "specs", "testing", "testdata", "test-data", "test_data", "e2e", "unittests", "unittest",
    };

    private static readonly string[] FolderSuffixes =
        [".tests", ".test", ".unittests", ".integrationtests", ".functionaltests", ".acceptancetests", ".specs", ".e2etests", "_tests", "-tests"];

    private static readonly string[] MiddleMarkers = [".spec.", ".test.", ".e2e-spec.", ".e2e.", ".cy.", ".tests."];

    private static readonly string[] StemSuffixes = ["_test", "_tests", "_spec", "_specs", "-test", "-tests", "-spec", "_unittest", "_integration_test"];

    private static readonly string[] StemPrefixes = ["test_", "tests_", "test-"];

    /// <summary>Words that make a query explicitly about tests (the prior is not applied then).</summary>
    private static readonly HashSet<string> TestWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "test", "tests", "tested", "testing", "unittest", "unittests", "spec", "specs", "fixture", "fixtures", "mock", "mocks", "mocked", "stub",
        "stubs", "e2e", "xunit", "nunit", "mstest", "junit", "pytest", "jest", "vitest", "mocha", "rspec", "conftest",
    };

    /// <summary>True when the (indexed, '/'-separated) path is a test file or lies in a test folder.</summary>
    public static bool IsTestPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var segments = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0) return false;
        for (var i = 0; i < segments.Length - 1; i++)
        {
            if (IsTestFolder(segments[i])) return true;
        }
        return IsTestFileName(segments[^1]);
    }

    private static bool IsTestFolder(string segment)
    {
        if (TestFolders.Contains(segment)) return true;
        foreach (var suffix in FolderSuffixes)
        {
            if (segment.Length > suffix.Length && segment.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return true;
        }
        // Gradle and Kotlin multiplatform source sets (androidTest, jvmTest, commonTest) and test projects named "ShopTests".
        return EndsWithCamelWord(segment, "Test") || EndsWithCamelWord(segment, "Tests");
    }

    private static bool IsTestFileName(string name)
    {
        var lower = name.ToLowerInvariant();
        if (lower is "conftest.py") return true;
        foreach (var marker in MiddleMarkers)
        {
            if (lower.Contains(marker, StringComparison.Ordinal)) return true;
        }
        var dot = name.LastIndexOf('.');
        var stem = dot > 0 ? name[..dot] : name;
        var lowerStem = stem.ToLowerInvariant();
        foreach (var suffix in StemSuffixes)
        {
            if (lowerStem.Length > suffix.Length && lowerStem.EndsWith(suffix, StringComparison.Ordinal)) return true;
        }
        foreach (var prefix in StemPrefixes)
        {
            if (lowerStem.Length > prefix.Length && lowerStem.StartsWith(prefix, StringComparison.Ordinal)) return true;
        }
        // OrderServiceTests, OrderServiceTest, OrderServiceSpec, OrderServiceIT (JUnit integration tests): a word of its own after a
        // lower-case letter or digit, so "Latest", "Contest" or "AUDIT" are not tests.
        return EndsWithCamelWord(stem, "Tests") || EndsWithCamelWord(stem, "Test") || EndsWithCamelWord(stem, "Spec")
               || EndsWithCamelWord(stem, "Specs") || EndsWithCamelWord(stem, "IT");
    }

    private static bool EndsWithCamelWord(string text, string word) =>
        text.Length > word.Length && text.EndsWith(word, StringComparison.Ordinal) && text[^(word.Length + 1)] is var before
        && (char.IsLower(before) || char.IsDigit(before));

    /// <summary>Document kinds of prose (documentation, text, diagrams): their file names do not define symbols ("orders.md").</summary>
    public static bool IsProseKind(string? kind) => kind is null || ProseKinds.Contains(kind);

    private static readonly HashSet<string> ProseKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        "markdown", "text", "html", "svg", "mermaid", "file", "rst", "adoc", "asciidoc", "org", "pdf", "docx", "rtf",
    };

    /// <summary>True when the query asks about tests ("OrderService tests", "OrderServiceTests", "test_order", "spec for orders").</summary>
    public static bool IsAboutTests(string query) => Words(query).Any(TestWords.Contains);

    /// <summary>
    /// Identifier-like terms of the query that can name a symbol (letters, digits and '_', starting with a letter or '_', at least three
    /// characters): identifiers with an inner capital, '_' or digit first ("OrderService", "order_service"), then the longest words.
    /// </summary>
    public static IReadOnlyList<string> SymbolTerms(string query, int max = 3)
    {
        var terms = query.Split([' ', '\t', '\r', '\n', ',', ';', ':', '.', '(', ')', '[', ']', '{', '}', '<', '>', '"', '\'', '`', '?', '!', '/', '\\', '#', '='],
                StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length >= 3 && (char.IsLetter(t[0]) || t[0] == '_') && t.All(c => char.IsLetterOrDigit(c) || c == '_'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return terms.OrderByDescending(LooksLikeIdentifier).ThenByDescending(t => t.Length).ThenBy(t => t, StringComparer.Ordinal).Take(max).ToList();

        static bool LooksLikeIdentifier(string term) => term.Contains('_') || term.Any(char.IsDigit) || term.Skip(1).Any(char.IsUpper);
    }

    /// <summary>The file name without extension, lower-case and without '_', '-' and '.' ("order_service.go" → "orderservice").</summary>
    public static string NormalizedStem(string path)
    {
        var slash = path.Replace('\\', '/').LastIndexOf('/');
        var name = slash >= 0 ? path[(slash + 1)..] : path;
        var dot = name.LastIndexOf('.');
        return Normalize(dot > 0 ? name[..dot] : name);
    }

    /// <summary>Lower-case without '_', '-' and '.' (an identifier and a file name of the same symbol compare equal).</summary>
    public static string Normalize(string text) =>
        string.Concat(text.Where(c => c is not ('_' or '-' or '.'))).ToLowerInvariant();

    /// <summary>Words of a text: split at non-alphanumeric characters and camel-case boundaries ("OrderServiceTests" → Order, Service, Tests).</summary>
    internal static IEnumerable<string> Words(string text)
    {
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var c = i < text.Length ? text[i] : ' ';
            if (!char.IsLetterOrDigit(c))
            {
                if (start >= 0) yield return text[start..i];
                start = -1;
                continue;
            }
            if (start >= 0 && char.IsUpper(c) && (char.IsLower(text[i - 1]) || char.IsDigit(text[i - 1])
                                                  || (i + 1 < text.Length && char.IsUpper(text[i - 1]) && char.IsLower(text[i + 1]))))
            {
                yield return text[start..i];
                start = i;
                continue;
            }
            if (start < 0) start = i;
        }
    }
}
