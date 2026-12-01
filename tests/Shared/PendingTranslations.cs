// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Xml.Linq;
using Xunit;

namespace ContextIndex.Testing;

/// <summary>
/// Pending translations (AGENTS.md, "Translations: English only per ticket"). A ticket writes new UI strings, API and CLI reference texts
/// and documentation pages in English only; a text or page that exists in English but not in another language is <b>pending</b>, not an
/// error: the product shows the English text there (resource fallback to the neutral resources, the API reference falls back per text,
/// the documentation site shows the English page). Tests therefore report pending translations (their number and the first ones, in the
/// test output and as a test warning) instead of failing, while every translation that exists still passes every quality check
/// (placeholders, plural forms, style, stale texts, leftovers). The translations are made once, in the pre-public translation pass, which
/// ends with a run with <c>CONTEXTINDEX_STRICT_TRANSLATIONS=1</c>: then a pending translation fails the tests again, exactly where it
/// failed before this mode existed.
/// <para>Shared by the test projects (linked source file, <c>tests/Shared</c>).</para>
/// </summary>
public static class PendingTranslations
{
    /// <summary>The environment variable of the strict mode (the pre-public gate): <c>1</c> (or <c>true</c>) makes pending translations fail.</summary>
    public const string StrictVariable = "CONTEXTINDEX_STRICT_TRANSLATIONS";

    /// <summary>How many pending items a report names (the count is always complete).</summary>
    public const int Shown = 15;

    private static readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>> ResxCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether pending translations fail (<see cref="StrictVariable"/> is set to <c>1</c> or <c>true</c>).</summary>
    public static bool Strict => IsStrict(Environment.GetEnvironmentVariable(StrictVariable));

    public static bool IsStrict(string? value) =>
        value?.Trim() is { } v && (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) || v.Equals("yes", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The pending translations a check found: in strict mode a failure that lists all of them (the check as it was), otherwise a report
    /// in the test output and a test warning (count and the first <see cref="Shown"/>); nothing when there are none.
    /// </summary>
    public static void Report(string what, IEnumerable<string> pending) => Report(what, pending, Strict);

    /// <inheritdoc cref="Report(string, IEnumerable{string})"/>
    public static void Report(string what, IEnumerable<string> pending, bool strict)
    {
        var list = pending.ToList();
        if (list.Count == 0) return;
        if (strict)
            Assert.Fail($"{what}: {list.Count} missing translation(s) ({StrictVariable}=1):\n" + string.Join("\n", list));
        Note(Describe(what, list));
    }

    /// <summary>
    /// Skips the rest of a test (typically the theory row of one language) when a text it checks is pending in that language, with the
    /// pending texts as the reason. Strict mode never skips: the test then fails as it did before.
    /// </summary>
    public static void SkipIfPending(string what, IEnumerable<string> pending)
    {
        if (SkipReason(what, pending, Strict) is { } reason) Assert.Skip(reason);
    }

    /// <summary>The reason to skip (see <see cref="SkipIfPending(string, IEnumerable{string})"/>), or null: nothing pending, or strict mode.</summary>
    public static string? SkipReason(string what, IEnumerable<string> pending, bool strict)
    {
        var list = pending.ToList();
        return list.Count == 0 || strict ? null : Describe(what, list);
    }

    /// <summary>"what: 3 pending translation(s) (English is shown until the pre-public translation pass): a, b, c".</summary>
    public static string Describe(string what, IReadOnlyCollection<string> pending) =>
        $"{what}: {pending.Count} pending translation(s) (English is shown until the pre-public translation pass): "
        + string.Join(", ", pending.Take(Shown)) + (pending.Count > Shown ? $", … ({pending.Count - Shown} more)" : "");

    /// <summary>Writes a note to the test output and adds it as a warning of the test (shown by the runner for passing tests too).</summary>
    public static void Note(string message)
    {
        var context = Xunit.TestContext.Current;
        context.TestOutputHelper?.WriteLine(message);
        context.AddWarning(message);
    }

    // ------------------------------------------------------------------ resource files

    /// <summary>The repository root (the folder that contains ContextIndex.sln) above the test binaries.</summary>
    public static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ContextIndex.sln"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    /// <summary>The resource file of a set of the web host in a language (<c>en</c>: the neutral file).</summary>
    public static string ResourceFile(string set, string language) =>
        Path.Combine(RepositoryRoot(), "src", "ContextIndex.Web", "Resources", language == "en" ? $"{set}.resx" : $"{set}.{language}.resx");

    /// <summary>The entries (name → value, line ends as in the file) of a resx file; empty when the file does not exist.</summary>
    public static IReadOnlyDictionary<string, string> ReadResx(string path) => ResxCache.GetOrAdd(Path.GetFullPath(path), static file =>
        File.Exists(file)
            ? XDocument.Load(file).Root!.Elements("data").ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("value") ?? "", StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal));

    /// <summary>The keys of the English resources that the translation does not have (in key order).</summary>
    public static List<string> MissingKeys(IReadOnlyDictionary<string, string> english, IReadOnlyDictionary<string, string> translated) =>
        english.Keys.Where(k => !translated.ContainsKey(k)).Order(StringComparer.Ordinal).ToList();

    /// <summary>
    /// The given keys that are pending in a language of a resource set of the web host (<c>SharedResource</c>, <c>ApiDocs</c>, <c>ScalarUi</c>):
    /// in the English file, not in the language's file. English has no pending keys; a key that English lacks too is not pending (a bug).
    /// </summary>
    public static List<string> PendingKeys(string set, string language, IEnumerable<string> keys)
    {
        if (language == "en") return [];
        var english = ReadResx(ResourceFile(set, "en"));
        var translated = ReadResx(ResourceFile(set, language));
        return keys.Where(k => english.ContainsKey(k) && !translated.ContainsKey(k)).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>Skips the rest of a test when one of the <c>SharedResource</c> keys is pending in the language (see <see cref="SkipIfPending(string, IEnumerable{string})"/>).</summary>
    public static void SkipIfUiTextPending(string language, params IEnumerable<string> keys) =>
        SkipIfPending($"{language}: SharedResource", PendingKeys("SharedResource", language, keys));
}
