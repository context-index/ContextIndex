using System.Text;
using System.Text.RegularExpressions;

namespace ContextIndex.Modules.Indexing.FileSelection;

/// <summary>
/// Gitignore-compatible pattern matcher (negation, directory-only patterns, anchoring, <c>*</c>, <c>?</c>, <c>**</c>,
/// character classes). Used for administrator exclusion patterns and for <c>.gitignore</c> files outside Git.
/// Paths are relative, '/'-separated.
/// </summary>
public sealed class IgnoreMatcher
{
    private readonly List<Rule> rules = [];
    private readonly Dictionary<string, bool> directoryCache = new(StringComparer.Ordinal);
    private readonly bool ignoreCase;

    public IgnoreMatcher(bool ignoreCase = false) => this.ignoreCase = ignoreCase;

    public int Count => rules.Count;

    /// <summary>Adds patterns. <paramref name="baseDirectory"/> is the directory of the .gitignore ("" for root).</summary>
    public IgnoreMatcher Add(IEnumerable<string> patterns, string baseDirectory = "")
    {
        baseDirectory = baseDirectory.Replace('\\', '/').Trim('/');
        foreach (var raw in patterns)
        {
            var rule = Parse(raw, baseDirectory);
            if (rule is not null) rules.Add(rule);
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
            if (rule.Regex.IsMatch(local)) ignored = !rule.Negated;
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
        var options = RegexOptions.CultureInvariant | (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None);
        return new Rule(new Regex(regex.ToString(), options), negated, directoryOnly, baseDirectory);
    }

    private sealed record Rule(Regex Regex, bool Negated, bool DirectoryOnly, string BaseDirectory);
}
