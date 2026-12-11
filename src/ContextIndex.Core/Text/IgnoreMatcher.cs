// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using System.Text.RegularExpressions;

namespace ContextIndex.Core.Text;

/// <summary>
/// Gitignore-compatible pattern matcher (negation, directory-only patterns, anchoring, <c>*</c>, <c>?</c>, <c>**</c>,
/// character classes). Used for administrator exclusion patterns and for <c>.gitignore</c> files outside Git.
/// Paths are relative, '/'-separated. Patterns are compiled to non-backtracking regular expressions with a match
/// timeout; invalid patterns are skipped and reported in <see cref="Errors"/> instead of failing the whole scan.
/// </summary>
public sealed class IgnoreMatcher
{
    private readonly List<Rule> rules = [];
    private readonly Dictionary<string, bool> directoryCache = new(StringComparer.Ordinal);
    private readonly bool ignoreCase;
    private readonly List<string> errors = [];
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Compiled patterns shared by all matchers of the process (a regular expression is immutable and safe to use from several threads):
    /// a matcher is built per folder for every indexing run, watcher and file check, mostly from the same global exclusions, and building a
    /// non-backtracking expression costs time and memory each time. Cleared when it grows past <see cref="MaxCachedPatterns"/> (patterns
    /// are administrator input and may change).
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Pattern, RegexOptions Options), Regex> Compiled = new();
    private const int MaxCachedPatterns = 4096;

    public IgnoreMatcher(bool ignoreCase = false) => this.ignoreCase = ignoreCase;

    public int Count => rules.Count;

    /// <summary>Patterns that could not be compiled (with the reason); they are ignored.</summary>
    public IReadOnlyList<string> Errors => errors;

    /// <summary>Returns null when <paramref name="pattern"/> is a valid exclusion pattern, otherwise the reason.</summary>
    public static string? ValidatePattern(string pattern)
    {
        var matcher = new IgnoreMatcher();
        matcher.Add([pattern]);
        return matcher.errors.Count == 0 ? null : matcher.errors[0];
    }

    /// <summary>Adds patterns. <paramref name="baseDirectory"/> is the directory of the .gitignore ("" for root).</summary>
    public IgnoreMatcher Add(IEnumerable<string> patterns, string baseDirectory = "")
    {
        baseDirectory = baseDirectory.Replace('\\', '/').Trim('/');
        foreach (var raw in patterns)
        {
            try
            {
                var rule = Parse(raw, baseDirectory);
                if (rule is not null) rules.Add(rule);
            }
            catch (ArgumentException ex)
            {
                var shown = raw.Length > 100 ? raw[..100] + "..." : raw;
                var where = baseDirectory.Length > 0 ? " in " + baseDirectory + "/.gitignore" : "";
                if (errors.Count < 100) errors.Add($"Invalid pattern '{shown}'{where}: {ex.Message}");
            }
        }
        directoryCache.Clear();
        return this;
    }

    /// <summary>True when the file (or directory) is excluded, including when any ancestor directory is excluded.</summary>
    public bool IsIgnored(string relativePath, bool isDirectory = false)
    {
        if (rules.Count == 0) return false;
        var path = relativePath.Replace('\\', '/').Trim('/');
        if (path.Length == 0) return false;
        var slash = path.IndexOf('/');
        while (slash > 0)
        {
            if (IsDirectoryIgnored(path[..slash])) return true;
            slash = path.IndexOf('/', slash + 1);
        }
        return isDirectory ? IsDirectoryIgnored(path) : Evaluate(path, false);
    }

    private bool IsDirectoryIgnored(string directory)
    {
        if (directoryCache.TryGetValue(directory, out var cached)) return cached;
        var result = Evaluate(directory, true);
        directoryCache[directory] = result;
        return result;
    }

    private bool Evaluate(string path, bool isDirectory)
    {
        var ignored = false;
        foreach (var rule in rules)
        {
            if (rule.DirectoryOnly && !isDirectory) continue;
            if (rule.BaseDirectory.Length > 0)
            {
                if (!path.StartsWith(rule.BaseDirectory + "/", StringComparison.Ordinal)) continue;
            }
            var local = rule.BaseDirectory.Length > 0 ? path[(rule.BaseDirectory.Length + 1)..] : path;
            bool match;
            try { match = rule.Regex.IsMatch(local); }
            catch (RegexMatchTimeoutException) { match = false; }
            if (match) ignored = !rule.Negated;
        }
        return ignored;
    }

    private Rule? Parse(string raw, string baseDirectory)
    {
        var line = raw.TrimEnd('\r', '\n');
        // Trailing spaces are ignored unless escaped.
        while (line.EndsWith(' ') && !line.EndsWith("\\ ", StringComparison.Ordinal)) line = line[..^1];
        if (line.Length == 0 || line.StartsWith('#')) return null;
        var negated = false;
        if (line.StartsWith('!')) { negated = true; line = line[1..]; }
        else if (line.StartsWith("\\!", StringComparison.Ordinal) || line.StartsWith("\\#", StringComparison.Ordinal)) line = line[1..];
        var directoryOnly = line.EndsWith('/');
        line = line.TrimEnd('/');
        if (line.Length == 0) return null;
        var anchored = line.Contains('/');
        line = line.TrimStart('/');
        if (line.Length == 0) return null;

        var regex = new StringBuilder("^");
        if (!anchored) regex.Append("(?:.*/)?");
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            switch (c)
            {
                case '*':
                    if (i + 1 < line.Length && line[i + 1] == '*')
                    {
                        var atStart = i == 0 || line[i - 1] == '/';
                        var atEnd = i + 2 >= line.Length;
                        var followedBySlash = i + 2 < line.Length && line[i + 2] == '/';
                        if (atStart && followedBySlash) { regex.Append("(?:.*/)?"); i += 2; continue; }
                        if (atStart && atEnd) { regex.Append(".*"); i += 1; continue; }
                        if (atEnd) { regex.Append(".*"); i += 1; continue; }
                        regex.Append("[^/]*"); i += 1; continue;
                    }
                    regex.Append("[^/]*");
                    break;
                case '?':
                    regex.Append("[^/]");
                    break;
                case '[':
                    var end = line.IndexOf(']', i + 1);
                    if (end < 0) { regex.Append("\\["); break; }
                    var set = line[(i + 1)..end];
                    if (set.StartsWith('!')) set = "^" + set[1..];
                    regex.Append('[').Append(set.Replace("\\", "\\\\", StringComparison.Ordinal)).Append(']');
                    i = end;
                    break;
                case '\\':
                    if (i + 1 < line.Length) { regex.Append(Regex.Escape(line[i + 1].ToString())); i++; }
                    break;
                default:
                    regex.Append(Regex.Escape(c.ToString()));
                    break;
            }
        }
        // A pattern matching a directory also matches everything below it (handled via ancestor checks),
        // but "foo/**" style patterns need an explicit suffix match.
        regex.Append("$");
        if (line.Length > 1000) throw new ArgumentException("The pattern is too long.");
        var options = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking | (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None);
        return new Rule(Compile(regex.ToString(), options), negated, directoryOnly, baseDirectory);
    }

    /// <summary>The shared compiled expression; an invalid one throws <see cref="ArgumentException"/> and is not cached.</summary>
    private static Regex Compile(string pattern, RegexOptions options)
    {
        if (Compiled.TryGetValue((pattern, options), out var cached)) return cached;
        if (Compiled.Count >= MaxCachedPatterns) Compiled.Clear();
        return Compiled.GetOrAdd((pattern, options), static key => new Regex(key.Pattern, key.Options, MatchTimeout));
    }

    private sealed record Rule(Regex Regex, bool Negated, bool DirectoryOnly, string BaseDirectory);
}
