// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Text;

namespace ContextIndex.Media.Infrastructure;

/// <summary>
/// A read-only view of the repository's files at one point in time: the working tree, a Git revision or (in tests) a set of files in
/// memory. Paths are repository-relative with forward slashes. Every analysis reads through this, so the same code computes the
/// dependency fingerprints of the working tree, of <c>HEAD</c> and of any base revision.
/// </summary>
public interface IRepoFiles
{
    /// <summary>A short description (<c>working tree</c>, <c>git 6421c9c6</c>).</summary>
    string Label { get; }

    /// <summary>All files under one of the prefixes (a directory with a trailing slash, or a file).</summary>
    IReadOnlyList<string> List(params string[] prefixes);

    bool Exists(string path);

    byte[]? ReadBytes(string path);

    string? ReadText(string path) => ReadBytes(path) is { } bytes ? Decode(bytes) : null;

    static string Decode(byte[] bytes)
    {
        var text = Encoding.UTF8.GetString(bytes);
        // Line endings do not change what a component renders: CRLF and LF checkouts give the same fingerprints.
        return (text.Length > 0 && text[0] == '﻿' ? text[1..] : text).Replace("\r\n", "\n", StringComparison.Ordinal);
    }
}

public static class RepoPaths
{
    public static string Normalize(string path) => path.Replace('\\', '/').TrimStart('/');

    /// <summary>A folder (<c>dir/</c>), a name prefix (<c>Resources/ApiDocs*</c>) or one file.</summary>
    public static bool Under(string path, string prefix) =>
        prefix.EndsWith('/') ? path.StartsWith(prefix, StringComparison.Ordinal)
        : prefix.EndsWith('*') ? path.StartsWith(prefix[..^1], StringComparison.Ordinal)
        : string.Equals(path, prefix, StringComparison.Ordinal);

    /// <summary>The folder to list for a prefix of <see cref="Under"/>.</summary>
    public static string ListRoot(string prefix) =>
        prefix.EndsWith('*') ? (prefix.LastIndexOf('/') is var slash && slash >= 0 ? prefix[..(slash + 1)] : "") : prefix;
}

/// <summary>The files of a checkout as they are on disk (uncommitted changes included).</summary>
public sealed class WorkingTreeFiles(string root) : IRepoFiles
{
    public string Root { get; } = Path.GetFullPath(root);

    public string Label => "working tree";

    public IReadOnlyList<string> List(params string[] prefixes)
    {
        var result = new List<string>();
        foreach (var pattern in prefixes)
        {
            var prefix = RepoPaths.ListRoot(pattern);
            var full = Path.Combine(Root, prefix.TrimEnd('/'));
            if (prefix.TrimEnd('/') is { Length: > 0 } bare && bare[^1] is '.' or ' ') continue;
            if (File.Exists(full)) { if (!prefix.EndsWith('/')) result.Add(RepoPaths.Normalize(prefix)); }
            else if (Directory.Exists(full))
                foreach (var file in Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories))
                {
                    var relative = RepoPaths.Normalize(Path.GetRelativePath(Root, file));
                    if (relative.Contains("/bin/", StringComparison.Ordinal) || relative.Contains("/obj/", StringComparison.Ordinal)
                        || relative.Contains("/node_modules/", StringComparison.Ordinal)) continue;
                    if (!pattern.EndsWith('*') || RepoPaths.Under(relative, pattern)) result.Add(relative);
                }
        }
        result.Sort(StringComparer.Ordinal);
        return result.Distinct().ToList();
    }

    // Windows ignores a trailing dot or space of a name; Git does not: such a path does not exist here either.
    private static bool Valid(string path) => path.Length > 0 && path[^1] is not ('.' or ' ' or '/');

    public bool Exists(string path) => Valid(path) && File.Exists(Path.Combine(Root, path));

    public byte[]? ReadBytes(string path)
    {
        var full = Path.Combine(Root, path);
        return Valid(path) && File.Exists(full) ? File.ReadAllBytes(full) : null;
    }
}

/// <summary>The files of a Git revision (read with <c>git ls-tree</c> and one long-running <c>git cat-file --batch</c>).</summary>
public sealed class GitTreeFiles : IRepoFiles, IDisposable
{
    private readonly string repository;
    private readonly string revision;
    private readonly HashSet<string> files;
    private readonly Dictionary<string, byte[]?> cache = new(StringComparer.Ordinal);
    private Process? catFile;

    public GitTreeFiles(string repository, string revision)
    {
        this.repository = repository;
        this.revision = Git.Run(repository, "rev-parse", "--verify", revision + "^{commit}").Trim();
        files = Git.Run(repository, "ls-tree", "-r", "--name-only", "-z", this.revision)
            .Split('\0', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
    }

    public string Revision => revision;

    public string Label => "git " + revision[..8];

    public IReadOnlyList<string> List(params string[] prefixes) =>
        files.Where(f => prefixes.Any(p => RepoPaths.Under(f, p))).Order(StringComparer.Ordinal).ToList();

    public bool Exists(string path) => files.Contains(path);

    public byte[]? ReadBytes(string path)
    {
        if (!files.Contains(path)) return null;
        lock (cache)
        {
            if (cache.TryGetValue(path, out var cached)) return cached;
            var bytes = Read(path);
            cache[path] = bytes;
            return bytes;
        }
    }

    private byte[]? Read(string path)
    {
        catFile ??= Process.Start(new ProcessStartInfo("git", ["-C", repository, "cat-file", "--batch"])
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
        }) ?? throw new InvalidOperationException("git cat-file could not be started");
        catFile.StandardInput.Write($"{revision}:{path}\n");
        catFile.StandardInput.Flush();
        var output = catFile.StandardOutput.BaseStream;
        var header = ReadLine(output);
        var parts = header.Split(' ');
        if (parts.Length < 3 || parts[1] != "blob") return null;
        var size = long.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture);
        var buffer = new byte[size];
        var read = 0;
        while (read < size)
        {
            var n = output.Read(buffer, read, (int)Math.Min(size - read, 1 << 20));
            if (n <= 0) throw new EndOfStreamException("git cat-file ended early");
            read += n;
        }
        output.ReadByte(); // the newline after the content
        return buffer;
    }

    private static string ReadLine(Stream stream)
    {
        var bytes = new List<byte>();
        int b;
        while ((b = stream.ReadByte()) >= 0 && b != '\n') bytes.Add((byte)b);
        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    public void Dispose()
    {
        if (catFile is null) return;
        try
        {
            catFile.StandardInput.Close();
            if (!catFile.WaitForExit(5000)) catFile.Kill();
        }
        catch (InvalidOperationException) { }
        catFile.Dispose();
        catFile = null;
    }
}

/// <summary>Files in memory: the unit tests build small repositories with it.</summary>
public sealed class MemoryFiles(IDictionary<string, string>? files = null, string label = "memory") : IRepoFiles
{
    private readonly Dictionary<string, byte[]> files = (files ?? new Dictionary<string, string>())
        .ToDictionary(p => RepoPaths.Normalize(p.Key), p => Encoding.UTF8.GetBytes(p.Value), StringComparer.Ordinal);

    public string Label => label;

    public MemoryFiles With(string path, string? content)
    {
        var copy = new MemoryFiles(null, label);
        foreach (var (k, v) in files) copy.files[k] = v;
        if (content is null) copy.files.Remove(RepoPaths.Normalize(path));
        else copy.files[RepoPaths.Normalize(path)] = Encoding.UTF8.GetBytes(content);
        return copy;
    }

    public string? Get(string path) => files.TryGetValue(path, out var b) ? Encoding.UTF8.GetString(b) : null;

    public IReadOnlyList<string> List(params string[] prefixes) =>
        files.Keys.Where(f => prefixes.Any(p => RepoPaths.Under(f, p))).Order(StringComparer.Ordinal).ToList();

    public bool Exists(string path) => files.ContainsKey(path);

    public byte[]? ReadBytes(string path) => files.TryGetValue(path, out var bytes) ? bytes : null;
}

public static class Git
{
    /// <summary>Whether the folder is the top of a clone or a worktree (Git itself would answer for the repository around the folder).</summary>
    public static bool IsCheckout(string directory) => Path.Exists(Path.Combine(directory, ".git"));

    /// <summary>Runs git in the repository and returns its standard output; a non-zero exit code throws with its error output.</summary>
    public static string Run(string repository, params string[] arguments)
    {
        var info = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        info.ArgumentList.Add("-C");
        info.ArgumentList.Add(repository);
        foreach (var a in arguments) info.ArgumentList.Add(a);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("git could not be started");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed ({process.ExitCode}): {stderr.Result.Trim()}");
        return stdout.Result;
    }

    public static bool TryRun(string repository, out string output, params string[] arguments)
    {
        try
        {
            output = Run(repository, arguments);
            return true;
        }
        catch (InvalidOperationException)
        {
            output = "";
            return false;
        }
    }

    /// <summary>The changed paths between two revisions, or between a revision and the working tree (<paramref name="head"/> null), renames as delete + add.</summary>
    public static IReadOnlyList<string> ChangedFiles(string repository, string @base, string? head)
    {
        var args = new List<string> { "diff", "--name-only", "--no-renames", "-z", @base };
        if (head is not null) args.Add(head);
        var changed = Run(repository, [.. args]).Split('\0', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (head is null)
            // New files that are not staged yet.
            changed.AddRange(Run(repository, "ls-files", "--others", "--exclude-standard", "-z").Split('\0', StringSplitOptions.RemoveEmptyEntries));
        return changed.Select(RepoPaths.Normalize).Distinct().Order(StringComparer.Ordinal).ToList();
    }

    public static string? CurrentCommit(string repository) => TryRun(repository, out var o, "rev-parse", "HEAD") ? o.Trim() : null;
}

/// <summary>Another view with some files replaced, added (content) or deleted (null): a change applied without touching the disk.</summary>
public sealed class OverlayFiles(IRepoFiles inner, IReadOnlyDictionary<string, string?> overrides, string label = "overlay") : IRepoFiles
{
    public string Label => label;

    public IReadOnlyList<string> List(params string[] prefixes) =>
        inner.List(prefixes).Where(f => !overrides.TryGetValue(f, out var v) || v is not null)
            .Concat(overrides.Where(o => o.Value is not null && prefixes.Any(p => RepoPaths.Under(o.Key, p))).Select(o => o.Key))
            .Distinct().Order(StringComparer.Ordinal).ToList();

    public bool Exists(string path) => overrides.TryGetValue(path, out var v) ? v is not null : inner.Exists(path);

    public byte[]? ReadBytes(string path) =>
        overrides.TryGetValue(path, out var v) ? v is null ? null : System.Text.Encoding.UTF8.GetBytes(v) : inner.ReadBytes(path);
}
