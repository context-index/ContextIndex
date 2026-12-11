// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Code;

/// <summary>An import found in a file: the relation target key, the line and the specifier as written.</summary>
internal sealed record ImportTarget(string Key, int Line, string Specifier, string? Names);

/// <summary>
/// Module identities and import resolution. A file's module id is its path with dots (<c>src/models/order.ts</c> →
/// <c>src.models.order</c>, index files stand for their directory); its <c>library:</c> entity key is
/// <c>library:{module id}</c>. Relative imports resolve to the module id of the imported file, so they link exactly; absolute
/// module names (<c>app.models</c>, <c>github.com/org/repo/store</c>) are resolved by the linker by name suffix. Imports of
/// standard libraries and third-party packages point to <c>package:{ecosystem}/{name}</c> keys, which the linker treats as
/// external.
/// </summary>
internal static class CodeModules
{
    /// <summary>Key prefixes of external packages (see <c>EntityResolver</c>).</summary>
    public static readonly string[] ExternalPrefixes =
    [
        "package:npm/", "package:node/", "package:python/", "package:go/", "package:rust/", "package:swift/", "package:c/",
        "package:jvm/", "package:docker/", "package:nuget/", "package:maven/", "package:pub/",
    ];

    private static readonly HashSet<string> NodeBuiltins = new(StringComparer.Ordinal)
    {
        "assert", "async_hooks", "buffer", "child_process", "cluster", "console", "constants", "crypto", "dgram", "dns", "domain",
        "events", "fs", "http", "http2", "https", "inspector", "module", "net", "os", "path", "perf_hooks", "process", "punycode",
        "querystring", "readline", "repl", "stream", "string_decoder", "timers", "tls", "trace_events", "tty", "url", "util", "v8",
        "vm", "wasi", "worker_threads", "zlib", "test",
    };

    private static readonly HashSet<string> PythonStandardLibrary = new(StringComparer.Ordinal)
    {
        "__future__", "abc", "argparse", "array", "ast", "asyncio", "base64", "bisect", "builtins", "bz2", "calendar", "cmath", "codecs",
        "collections", "concurrent", "configparser", "contextlib", "contextvars", "copy", "copyreg", "cProfile", "csv", "ctypes", "dataclasses",
        "datetime", "decimal", "difflib", "dis", "doctest", "email", "encodings", "enum", "errno", "faulthandler", "fcntl", "filecmp",
        "fileinput", "fnmatch", "fractions", "ftplib", "functools", "gc", "getopt", "getpass", "gettext", "glob", "graphlib", "gzip",
        "hashlib", "heapq", "hmac", "html", "http", "imaplib", "importlib", "inspect", "io", "ipaddress", "itertools", "json", "keyword",
        "linecache", "locale", "logging", "lzma", "mailbox", "marshal", "math", "mimetypes", "mmap", "multiprocessing", "netrc", "numbers",
        "operator", "optparse", "os", "pathlib", "pdb", "pickle", "pkgutil", "platform", "plistlib", "poplib", "posixpath", "pprint",
        "profile", "pstats", "pty", "pwd", "py_compile", "queue", "quopri", "random", "re", "readline", "reprlib", "resource", "runpy",
        "sched", "secrets", "select", "selectors", "shelve", "shlex", "shutil", "signal", "site", "smtplib", "socket", "socketserver",
        "sqlite3", "ssl", "stat", "statistics", "string", "stringprep", "struct", "subprocess", "sys", "sysconfig", "syslog", "tarfile",
        "tempfile", "termios", "textwrap", "threading", "time", "timeit", "tkinter", "token", "tokenize", "tomllib", "trace", "traceback",
        "tracemalloc", "tty", "types", "typing", "unicodedata", "unittest", "urllib", "uuid", "venv", "warnings", "wave", "weakref",
        "webbrowser", "winreg", "wsgiref", "xml", "xmlrpc", "zipapp", "zipfile", "zipimport", "zlib", "zoneinfo",
    };

    private static readonly HashSet<string> JvmPlatformRoots = new(StringComparer.Ordinal)
    { "java", "javax", "jakarta", "kotlin", "kotlinx", "scala", "android", "androidx", "jdk", "sun", "groovy", "dalvik" };

    private static readonly string[] LocalAliasRoots = ["@/", "~/", "#", "src/", "app/", "lib/", "@src/", "@app/"];

    // ───────────────────────── module ids ─────────────────────────

    /// <summary>Module id of a file (lowercase, dot-separated, never empty).</summary>
    public static string ModuleId(string relativePath, LanguageProfile profile)
    {
        var parts = relativePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (parts.Count == 0) return "root";
        var file = parts[^1];
        parts.RemoveAt(parts.Count - 1);
        var dot = file.LastIndexOf('.');
        var stem = dot > 0 ? file[..dot] : file;
        var extension = dot > 0 ? file[(dot + 1)..] : "";
        if (profile.ModuleIsDirectory) return parts.Count == 0 ? "root" : Join(parts);

        var roots = profile.ModuleRoots;
        string? crate = null;
        if (roots.Length > 0)
        {
            var rootIndex = parts.FindLastIndex(p => roots.Contains(p, StringComparer.OrdinalIgnoreCase));
            if (rootIndex >= 0)
            {
                crate = rootIndex > 0 ? parts[rootIndex - 1] : null;
                parts = parts.Skip(rootIndex + 1).ToList();
                if (profile.Id == "rust" && parts.Count == 0 && stem is "lib" or "main") return Segment(crate ?? "crate");
            }
        }
        if (profile.ModuleKeepsExtension && extension.ToLowerInvariant() is "h" or "hh" or "hpp" or "hxx") stem += "_" + extension;
        if (profile.IndexFileStems.Contains(stem, StringComparer.OrdinalIgnoreCase) && parts.Count > 0) return Join(parts);
        parts.Add(stem);
        return Join(parts);
    }

    private static string Segment(string value) => value.Trim().ToLowerInvariant().Replace('.', '_').Replace(' ', '_');

    private static string Join(IEnumerable<string> segments)
    {
        var joined = string.Join('.', segments.Where(s => s.Length > 0).Select(Segment));
        return joined.Length == 0 ? "root" : joined;
    }

    public static string LibraryKey(string moduleId) => "library:" + moduleId;

    // ───────────────────────── imports ─────────────────────────

    public static List<ImportTarget> Imports(ScannedSource source, LanguageProfile profile, string relativePath, string moduleId, int firstLine, int lastLine)
    {
        var result = new List<ImportTarget>();
        if (profile.Imports.Length == 0) return result;
        var text = string.Join('\n', source.NoComments);
        var index = new Core.Text.LineIndex(text);
        var stages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in profile.Imports)
        {
            foreach (Match match in rule.Pattern.Matches(text))
            {
                var line = index.LineOf(match.Index + LeadingWhitespace(match.Value));
                if (line < firstLine || line > lastLine) continue;
                foreach (var target in Resolve(rule.Style, match, profile, relativePath, moduleId, line, index, stages))
                    result.Add(target);
            }
        }
        return result
            .Where(t => t.Key.Length > t.Key.IndexOf(':') + 1)
            .GroupBy(t => t.Key, StringComparer.Ordinal).Select(g => g.OrderBy(t => t.Line).First())
            .OrderBy(t => t.Line).ToList();
    }

    private static int LeadingWhitespace(string value)
    {
        var i = 0;
        while (i < value.Length && char.IsWhiteSpace(value[i])) i++;
        return i;
    }

    private static IEnumerable<ImportTarget> Resolve(ImportStyle style, Match match, LanguageProfile profile, string path, string moduleId,
        int line, Core.Text.LineIndex index, HashSet<string> stages)
    {
        var module = match.Groups["module"].Success ? match.Groups["module"].Value.Trim() : "";
        var names = match.Groups["names"].Success ? Compact(match.Groups["names"].Value) : null;
        switch (style)
        {
            case ImportStyle.JavaScript:
                if (JavaScript(module, path, profile) is { } js) yield return new ImportTarget(js, line, module, names);
                break;
            case ImportStyle.PythonFrom:
                foreach (var key in PythonFrom(module, names, moduleId, path, profile)) yield return new ImportTarget(key, line, module, names);
                break;
            case ImportStyle.PythonImport:
                foreach (var item in (names ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var name = item.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
                    yield return new ImportTarget(PythonAbsolute(name), line, name, null);
                }
                break;
            case ImportStyle.JvmType:
                foreach (var key in Jvm(module, match.Value.Contains("static ", StringComparison.Ordinal))) yield return new ImportTarget(key, line, module, null);
                break;
            case ImportStyle.Go:
                if (match.Groups["block"].Success)
                {
                    var block = match.Groups["block"];
                    foreach (Match spec in Regex.Matches(block.Value, @"(?:[\w.]+\s+)?""(?<path>[^""\n]+)""", RegexOptions.ExplicitCapture))
                    {
                        var specLine = index.LineOf(block.Index + spec.Index);
                        yield return new ImportTarget(GoKey(spec.Groups["path"].Value), specLine, spec.Groups["path"].Value, null);
                    }
                }
                else yield return new ImportTarget(GoKey(module), line, module, null);
                break;
            case ImportStyle.Rust:
                foreach (var key in Rust(module, moduleId, path, profile)) yield return new ImportTarget(key, line, module, null);
                break;
            case ImportStyle.RustModule:
                var parent = RustIsRoot(path) ? "" : moduleId;
                yield return new ImportTarget(LibraryKey(parent.Length == 0 ? Segment(module) : parent + "." + Segment(module)), line, module, null);
                break;
            case ImportStyle.PhpUse:
                foreach (var name in ExpandGroup(module.Replace('\\', '.')))
                    yield return new ImportTarget("type:" + EntityKey.Normalize(name.Trim('.')), line, module, null);
                break;
            case ImportStyle.PhpInclude or ImportStyle.RubyRequireRelative or ImportStyle.CSharpLoad or ImportStyle.RelativePath:
            {
                // require __DIR__ . '/helpers.php' is relative to the including file.
                var spec = style == ImportStyle.PhpInclude && match.Value.Contains("__DIR__", StringComparison.Ordinal) ? "." + module : module;
                if (style == ImportStyle.RubyRequireRelative && !spec.StartsWith('.')) spec = "./" + spec;
                if (RelativeKey(spec, path, profile, style == ImportStyle.RelativePath) is { } relative) yield return new ImportTarget(relative, line, module, null);
                break;
            }
            case ImportStyle.RubyRequire:
                if (module.StartsWith('.')) { if (RelativeKey(module, path, profile, false) is { } rubyRelative) yield return new ImportTarget(rubyRelative, line, module, null); }
                else yield return new ImportTarget(LibraryKey(Join(StripExtension(module, profile).Split('/'))), line, module, null);
                break;
            case ImportStyle.Swift:
                yield return new ImportTarget("package:swift/" + module.ToLowerInvariant(), line, module, null);
                break;
            case ImportStyle.CInclude:
                if (match.Groups["system"].Success)
                {
                    var header = match.Groups["system"].Value.Trim();
                    yield return new ImportTarget("package:c/" + header.ToLowerInvariant(), line, header, null);
                }
                else if (match.Groups["local"].Success)
                {
                    var header = match.Groups["local"].Value.Trim();
                    yield return new ImportTarget(CIncludeKey(header, path, profile), line, header, null);
                }
                break;
            case ImportStyle.NuGetReference:
                if (module.StartsWith("nuget:", StringComparison.OrdinalIgnoreCase))
                {
                    var package = module[6..].Split(',')[0].Trim();
                    if (package.Length > 0) yield return new ImportTarget("package:nuget/" + package.ToLowerInvariant(), line, module, null);
                }
                break;
            case ImportStyle.DottedModule:
                yield return new ImportTarget(LibraryKey(Join(module.Replace('/', '.').Split('.'))), line, module, null);
                break;
            case ImportStyle.PerlUse:
                if (char.IsUpper(module[0])) yield return new ImportTarget(LibraryKey(Join(module.Split("::"))), line, module, null);
                break;
            case ImportStyle.DockerFrom:
                var image = module;
                var isEarlierStage = stages.Contains(image);
                if (names is not null) stages.Add(names); // FROM base AS build
                if (image.Length == 0 || image.Equals("scratch", StringComparison.OrdinalIgnoreCase) || isEarlierStage || image.StartsWith('$')) break;
                var at = image.IndexOf('@');
                if (at > 0) image = image[..at];
                var slash = image.LastIndexOf('/');
                var colon = image.LastIndexOf(':');
                if (colon > slash) image = image[..colon];
                yield return new ImportTarget("package:docker/" + image.ToLowerInvariant(), line, module, null);
                break;
        }
    }

    private static string? Compact(string names)
    {
        var compact = Regex.Replace(names, @"\s+", " ").Trim().Trim('(', ')').Trim();
        return compact.Length == 0 ? null : compact.Length > 300 ? compact[..300] : compact;
    }

    private static string StripExtension(string specifier, LanguageProfile profile)
    {
        foreach (var extension in profile.ImportExtensions.OrderByDescending(e => e.Length))
        {
            if (specifier.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) return specifier[..^extension.Length];
        }
        return specifier;
    }

    /// <summary>Resolves a path relative to the importing file to a module id key; null for empty or variable-only paths.</summary>
    internal static string? RelativeKey(string specifier, string path, LanguageProfile profile, bool stripVariables)
    {
        var spec = specifier.Trim().Trim('"', '\'').Replace('\\', '/');
        if (stripVariables)
        {
            // $DIR/lib.sh, ${SCRIPT_DIR}/x.sh, $PSScriptRoot\x.ps1: the variable is (usually) the script's directory.
            spec = Regex.Replace(spec, @"^(?:\$\{?[A-Za-z_]\w*\}?|\$\([^)]*\))/", "./");
            if (spec.Contains('$', StringComparison.Ordinal)) return null;
            var known = StripExtension(spec, profile);
            if (!spec.StartsWith('.') && !spec.StartsWith('/') && !spec.Contains('/', StringComparison.Ordinal) && known == spec && profile.Id == "powershell")
                return LibraryKey(Segment(spec)); // Import-Module Az.Accounts
        }
        if (spec.Length == 0) return null;
        var directory = Directory(path);
        var combined = spec.StartsWith('/') ? spec.TrimStart('/') : directory.Length == 0 ? spec : directory + "/" + spec;
        var normalized = NormalizePath(combined);
        if (normalized.Count == 0) return null;
        var withoutExtension = StripExtension(string.Join('/', normalized), profile);
        var parts = withoutExtension.Split('/').ToList();
        if (parts.Count > 1 && profile.IndexFileStems.Contains(parts[^1], StringComparer.OrdinalIgnoreCase)) parts.RemoveAt(parts.Count - 1);
        return LibraryKey(ModuleIdOfParts(parts, profile));
    }

    /// <summary>Module id of an already resolved path without extension (applies the module roots like <see cref="ModuleId"/>).</summary>
    private static string ModuleIdOfParts(List<string> parts, LanguageProfile profile)
    {
        if (profile.ModuleRoots.Length > 0)
        {
            var rootIndex = parts.FindLastIndex(p => profile.ModuleRoots.Contains(p, StringComparer.OrdinalIgnoreCase));
            if (rootIndex >= 0 && rootIndex < parts.Count - 1) parts = parts.Skip(rootIndex + 1).ToList();
        }
        return Join(parts);
    }

    private static string Directory(string path)
    {
        var normalized = path.Replace('\\', '/');
        var slash = normalized.LastIndexOf('/');
        return slash < 0 ? "" : normalized[..slash];
    }

    private static List<string> NormalizePath(string path)
    {
        var result = new List<string>();
        foreach (var segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".") continue;
            if (segment == "..")
            {
                if (result.Count > 0) result.RemoveAt(result.Count - 1);
                continue;
            }
            result.Add(segment);
        }
        return result;
    }

    internal static string? JavaScript(string specifier, string path, LanguageProfile profile)
    {
        if (specifier.Length == 0) return null;
        if (specifier.StartsWith("./", StringComparison.Ordinal) || specifier.StartsWith("../", StringComparison.Ordinal) || specifier is "." or ".."
            || specifier.StartsWith('/'))
            return RelativeKey(specifier == "." ? "./index" : specifier == ".." ? "../index" : specifier, path, profile, false);
        if (specifier.StartsWith("node:", StringComparison.Ordinal)) return "package:node/" + specifier[5..].ToLowerInvariant();
        foreach (var root in LocalAliasRoots)
        {
            if (!specifier.StartsWith(root, StringComparison.Ordinal)) continue;
            var rest = root is "src/" or "app/" or "lib/" ? specifier : specifier[root.Length..];
            var parts = StripExtension(rest, profile).Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
            if (parts.Count > 1 && profile.IndexFileStems.Contains(parts[^1], StringComparer.OrdinalIgnoreCase)) parts.RemoveAt(parts.Count - 1);
            return parts.Count == 0 ? null : LibraryKey(Join(parts));
        }
        var segments = specifier.Split('/');
        var package = specifier.StartsWith('@') && segments.Length > 1 ? segments[0] + "/" + segments[1] : segments[0];
        if (NodeBuiltins.Contains(package)) return "package:node/" + package;
        return "package:npm/" + package.ToLowerInvariant();
    }

    internal static IEnumerable<string> PythonFrom(string module, string? names, string moduleId, string path, LanguageProfile profile)
    {
        if (!module.StartsWith('.'))
        {
            yield return PythonAbsolute(module);
            yield break;
        }
        var dots = module.TakeWhile(c => c == '.').Count();
        var rest = module[dots..];
        var isPackage = System.IO.Path.GetFileNameWithoutExtension(path) == "__init__";
        var package = moduleId.Split('.').ToList();
        if (!isPackage && package.Count > 0) package.RemoveAt(package.Count - 1);
        for (var i = 1; i < dots && package.Count > 0; i++) package.RemoveAt(package.Count - 1);
        if (rest.Length > 0)
        {
            yield return LibraryKey(Join(package.Concat(rest.Split('.'))));
            yield break;
        }
        // from . import a, b: the names are (usually) sibling modules.
        foreach (var item in (names ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var name = item.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (name is null || name == "*") continue;
            yield return LibraryKey(Join(package.Append(name)));
        }
    }

    internal static string PythonAbsolute(string module)
    {
        var first = module.Split('.')[0];
        return PythonStandardLibrary.Contains(first) ? "package:python/" + first.ToLowerInvariant() : LibraryKey(Join(module.Split('.')));
    }

    private static IEnumerable<string> Jvm(string module, bool isStatic)
    {
        foreach (var name in ExpandGroup(module))
        {
            if (name.EndsWith(".*", StringComparison.Ordinal) || name.EndsWith("._", StringComparison.Ordinal)) continue; // wildcard
            var segments = name.Split('.', StringSplitOptions.RemoveEmptyEntries).ToList();
            if (segments.Count == 0) continue;
            if (JvmPlatformRoots.Contains(segments[0]))
            {
                yield return "package:jvm/" + string.Join('.', segments.Take(Math.Min(2, segments.Count))).ToLowerInvariant();
                continue;
            }
            if (isStatic && segments.Count > 1) segments.RemoveAt(segments.Count - 1);
            var last = segments[^1];
            yield return (char.IsLower(last[0]) ? "function:" : "type:") + EntityKey.Normalize(string.Join('.', segments));
        }
    }

    /// <summary>"a.b.{C, D}" → "a.b.C", "a.b.D" (Scala, Kotlin, PHP group use).</summary>
    private static IEnumerable<string> ExpandGroup(string module)
    {
        var open = module.IndexOf('{');
        if (open < 0)
        {
            yield return module;
            yield break;
        }
        var close = module.IndexOf('}', open);
        var prefix = module[..open];
        var inner = close > open ? module[(open + 1)..close] : module[(open + 1)..];
        foreach (var item in inner.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var name = item.Split([' ', '='], StringSplitOptions.RemoveEmptyEntries)[0];
            if (name is "_" or "*") continue;
            yield return prefix + name;
        }
    }

    internal static string GoKey(string importPath)
    {
        var path = importPath.Trim();
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || !segments[0].Contains('.', StringComparison.Ordinal)) return "package:go/" + path.ToLowerInvariant();
        // Major version suffixes are not directories: github.com/go-chi/chi/v5/middleware → github_com.go-chi.chi.middleware.
        return LibraryKey(Join(segments.Where((s, i) => i == 0 || !IsMajorVersion(s))));

        static bool IsMajorVersion(string segment) => segment.Length > 1 && segment[0] == 'v' && segment[1..].All(char.IsAsciiDigit);
    }

    private static bool RustIsRoot(string path)
    {
        var stem = System.IO.Path.GetFileNameWithoutExtension(path);
        var directory = Directory(path);
        var parent = directory[(directory.LastIndexOf('/') + 1)..];
        return stem is "lib" or "main" && parent.Equals("src", StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> Rust(string tree, string moduleId, string path, LanguageProfile profile)
    {
        var withoutAliases = Regex.Replace(tree, @"\s+as\s+[A-Za-z_]\w*", "");
        foreach (var raw in FlattenUseTree(Regex.Replace(withoutAliases, @"\s+", "")))
        {
            var segments = raw.Split("::", StringSplitOptions.RemoveEmptyEntries).ToList();
            if (segments.Count == 0) continue;
            var first = segments[0];
            List<string> local;
            switch (first)
            {
                case "std" or "core" or "alloc":
                    yield return "package:rust/" + first;
                    continue;
                case "crate":
                    local = segments.Skip(1).ToList();
                    break;
                case "self":
                    local = (RustIsRoot(path) ? [] : moduleId.Split('.').ToList()).Concat(segments.Skip(1)).ToList();
                    break;
                case "super":
                {
                    var current = RustIsRoot(path) ? new List<string>() : moduleId.Split('.').ToList();
                    var index = 0;
                    while (index < segments.Count && segments[index] == "super")
                    {
                        if (current.Count > 0) current.RemoveAt(current.Count - 1);
                        index++;
                    }
                    local = current.Concat(segments.Skip(index)).ToList();
                    break;
                }
                default:
                    yield return "package:rust/" + first.ToLowerInvariant();
                    continue;
            }
            // Drop the imported items (types, globs, `self`); keep the module path.
            while (local.Count > 0 && (local[^1] is "*" or "self" || char.IsUpper(local[^1][0]))) local.RemoveAt(local.Count - 1);
            if (local.Count == 0) continue;
            yield return LibraryKey(Join(local));
        }
    }

    /// <summary>"a::{b, c::{D, E}}" → "a::b", "a::c::D", "a::c::E" (whitespace and aliases already removed).</summary>
    internal static IEnumerable<string> FlattenUseTree(string tree)
    {
        var open = tree.IndexOf('{');
        if (open < 0)
        {
            yield return tree;
            yield break;
        }
        var prefix = tree[..open];
        var depth = 0;
        var start = open + 1;
        for (var i = open; i < tree.Length; i++)
        {
            if (tree[i] == '{') depth++;
            else if (tree[i] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    foreach (var part in Split(tree[start..i])) foreach (var flat in FlattenUseTree(prefix + part)) yield return flat;
                    yield break;
                }
            }
        }

        static IEnumerable<string> Split(string inner)
        {
            var depth = 0;
            var start = 0;
            for (var i = 0; i < inner.Length; i++)
            {
                if (inner[i] == '{') depth++;
                else if (inner[i] == '}') depth--;
                else if (inner[i] == ',' && depth == 0)
                {
                    if (i > start) yield return inner[start..i];
                    start = i + 1;
                }
            }
            if (start < inner.Length) yield return inner[start..];
        }
    }

    private static string CIncludeKey(string header, string path, LanguageProfile profile)
    {
        var normalized = header.Replace('\\', '/');
        List<string> parts;
        if (!normalized.Contains('/', StringComparison.Ordinal))
        {
            parts = Directory(path).Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
            parts.Add(normalized);
        }
        else parts = NormalizePath(normalized);
        if (parts.Count == 0) return "";
        var file = parts[^1];
        var dot = file.LastIndexOf('.');
        parts[^1] = dot > 0 ? file[..dot] + "_" + file[(dot + 1)..] : file;
        return LibraryKey(Join(parts));
    }
}
