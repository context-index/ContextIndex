// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text;

namespace ContextIndex.Infrastructure.Logging;

/// <summary>Result of verifying the security log's hash chain.</summary>
/// <param name="Entries">Entries checked.</param>
/// <param name="Breaks">Entries whose hash or link to the previous entry does not match (file and line).</param>
/// <param name="AnchorHash">The "prev" value of the oldest remaining entry (after a deletion: the hash of the last deleted entry).</param>
public sealed record SecurityChainReport(long Entries, IReadOnlyList<string> Breaks, string? AnchorHash)
{
    public bool Intact => Breaks.Count == 0;
}

/// <summary>
/// The tamper-evident chain of the security log: every line carries <c>prev</c> (the hash of the line before it) and <c>hash</c>
/// (SHA-256 over the line without its <c>hash</c> field). Changing, removing or reordering a line breaks the chain from there on.
/// Deleting the oldest files leaves a chain that starts at an anchor; each deletion is recorded in the audit log with that anchor.
/// </summary>
public static class SecurityChain
{
    private const string StateFile = "chain.state";
    private static readonly byte[] HashField = Encoding.UTF8.GetBytes(",\"hash\":\"");

    public static void SaveLastHash(string securityFolder, string hash)
    {
        try { File.WriteAllText(Path.Combine(securityFolder, StateFile), hash); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The hash of the newest entry (state file, else the newest file's last line); null for an empty log.</summary>
    public static string? LastHash(string securityFolder)
    {
        try
        {
            var state = Path.Combine(securityFolder, StateFile);
            string? last = null;
            var files = LogFiles.List(Path.GetDirectoryName(securityFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? securityFolder,
                LogStreams.Security, null);
            foreach (var file in files)
            {
                foreach (var line in LogStoreReader.ReadLines(file.Path, file.Compressed))
                    if (HashOf(line.Bytes.Span) is { } hash) last = hash;
                if (last is not null) break;
            }
            if (last is not null) return last;
            return File.Exists(state) ? File.ReadAllText(state).Trim() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The stored hash of a line (null without one).</summary>
    public static string? HashOf(ReadOnlySpan<byte> line)
    {
        var index = line.LastIndexOf(HashField);
        if (index < 0 || line.Length < index + HashField.Length + 66) return null;
        return Encoding.UTF8.GetString(line.Slice(index + HashField.Length, 64));
    }

    /// <summary>True when the line's hash matches its content.</summary>
    public static bool IsValid(ReadOnlySpan<byte> line, out string? hash)
    {
        hash = HashOf(line);
        if (hash is null) return false;
        var index = line.LastIndexOf(HashField);
        var content = new byte[index + 1];
        line[..index].CopyTo(content);
        content[^1] = (byte)'}';
        return string.Equals(Convert.ToHexStringLower(SHA256.HashData(content)), hash, StringComparison.Ordinal);
    }

    /// <summary>Checks every line of the security log, oldest first.</summary>
    public static SecurityChainReport Verify(string root)
    {
        var files = LogFiles.List(root, LogStreams.Security, null);
        files.Reverse();
        string? previous = null;
        string? anchor = null;
        long count = 0;
        var breaks = new List<string>();
        foreach (var file in files)
        {
            foreach (var line in LogStoreReader.ReadLines(file.Path, file.Compressed))
            {
                count++;
                var entry = LogEntry.Parse(line.Bytes.Span, file.Name, line.Number);
                var valid = IsValid(line.Bytes.Span, out var hash);
                if (previous is null) anchor = entry?.PreviousHash;
                else if (entry?.PreviousHash != previous) valid = false;
                if (!valid && breaks.Count < 100) breaks.Add(file.Name + ":" + line.Number);
                previous = hash;
            }
        }
        return new SecurityChainReport(count, breaks, anchor);
    }
}
