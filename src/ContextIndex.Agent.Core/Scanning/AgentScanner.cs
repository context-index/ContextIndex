// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Agent.State;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Agent.Scanning;

/// <summary>A file that is uploaded: its manifest path, its path on the disk (relative to the folder) and its content hash.</summary>
public sealed record ScannedFile(string Path, string DiskPath, string Hash, long Size, DateTimeOffset Modified);

/// <summary>A selected file that is not uploaded, and why (<see cref="AgentSkipReasons"/>).</summary>
public sealed record SkippedFile(string Path, string Reason);

/// <summary>The result of <see cref="AgentScanner.Scan"/>.</summary>
/// <param name="Files">The files to upload, sorted by path (ordinal).</param>
/// <param name="Skipped">Selected files that are not uploaded.</param>
/// <param name="Warnings">Directories or files that could not be read (the scan is incomplete), without content.</param>
/// <param name="Hashed">How many files were read and hashed (the others were unchanged since the last scan).</param>
/// <param name="SecretWarnings">Files uploaded although they contain a secret-like value (secret scan mode <c>warn</c>).</param>
public sealed record AgentScanResult(IReadOnlyList<ScannedFile> Files, IReadOnlyList<SkippedFile> Skipped, IReadOnlyList<string> Warnings, int Hashed, int SecretWarnings);

/// <summary>
/// Finds the files of a local folder that the server would index and hashes them. The selection is the server's
/// (<see cref="FileSelectionRules"/> built from the <c>hello</c> rules, plus the policy's and the agent's extra exclusions), the walk is the
/// server's (<see cref="SourceTreeWalker"/>: nested .gitignore files, never <c>.git/</c> or links). On top the agent skips cloud
/// placeholders, files with secret-like values (<see cref="SecretPatterns"/>, when the policy says so), locked and changing files, and
/// names that are not valid manifest paths. Paths are reported in Unicode NFC; the on-disk spelling is kept for reading. A file whose size,
/// time and name did not change since the last scan is not read again. The results are recorded in the state database.
/// </summary>
public sealed class AgentScanner
{
    private const int ChunkBytes = 1024 * 1024;
    private const int SecretOverlapChars = 8192;
    private const int BinaryProbeBytes = 8000;
    private const int MaxAttempts = 3;

    /// <summary>
    /// The state meta key of the secret scan mode a folder's cached results were made with: per folder, so a folder scanned under another
    /// mode never reuses its results (a missing key is a mismatch: every file is read again).
    /// </summary>
    internal static string SecretModeMetaKey(Guid rootId) => "scan.secret-mode." + rootId.ToString("D");

    /// <summary>Test hook: called after a file was hashed (count the reads).</summary>
    internal Action<string>? OnHashed { get; set; }

    /// <param name="full">Re-evaluate server rejections (a full sync); unchanged files are still not read again.</param>
    public AgentScanResult Scan(AgentRoot root, ClientSyncRules rules, ClientSyncLimits limits, IReadOnlyList<string> extraExcludes, AgentStateDb state,
        bool full = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(state);
        if (!Directory.Exists(root.LocalPath)) throw new AgentException($"The folder {root.LocalPath} does not exist (anymore).");
        var selection = FileSelectionRules.Create(rules.Selection, root.Kind, excludePatterns: [.. rules.ExtraExcludePatterns, .. extraExcludes]);
        var walk = SourceTreeWalker.Walk(root.LocalPath, new SourceTreeWalkOptions
        {
            IsIncluded = selection.IsIncluded,
            IsDirectoryExcluded = selection.IsDirectoryExcluded,
            RespectGitIgnore = rules.RespectGitIgnore,
            MaxFileSizeBytes = limits.MaxFileBytes > 0 ? limits.MaxFileBytes : 256L * 1024 * 1024,
            SkipReason = (_, info) => CloudPlaceholders.IsPlaceholder(info.Attributes) ? AgentSkipReasons.Placeholder : null,
        }, cancellationToken);

        var secretMode = SecretScanModes.IsValid(rules.SecretScan) ? rules.SecretScan : SecretScanModes.Skip;
        var reuseContentResults = state.GetMeta(SecretModeMetaKey(root.RootId)) == secretMode;
        var previous = state.LoadFiles(root.RootId);
        var records = new List<AgentFileState>();
        var files = new List<ScannedFile>();
        var skipped = new List<SkippedFile>();
        var warnings = new List<string>(walk.Warnings);
        var hashed = 0;
        var secretWarnings = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var entry in walk.Skipped)
        {
            var path = ClientPath.Normalize(entry.RelativePath) ?? entry.RelativePath;
            var reason = entry.Reason == SkippedSourceEntry.TooLarge ? AgentSkipReasons.TooLarge : entry.Reason;
            skipped.Add(new SkippedFile(path, reason));
            if (ClientPath.IsValid(path) && seen.Add(path)) records.Add(new AgentFileState(path, entry.RelativePath, entry.SizeBytes, 0, null, reason, null, true));
        }

        foreach (var entry in walk.Entries.OrderBy(e => e.RelativePath, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var disk = entry.RelativePath;
            if (!ClientPath.TryNormalize(disk, out var normalized, out _))
            {
                skipped.Add(new SkippedFile(disk, AgentSkipReasons.InvalidPath));
                continue;
            }
            var path = normalized!;
            if (!seen.Add(path))
            {
                // Two names on the disk with the same NFC form (possible on Linux): the first is kept.
                skipped.Add(new SkippedFile(path, AgentSkipReasons.UnicodeConflict));
                continue;
            }
            var fullPath = Path.Combine(root.LocalPath, disk);
            var size = entry.SizeBytes;
            var ticks = entry.ModifiedAt?.UtcTicks ?? 0;
            string? hash;
            string? reason;
            if (previous.TryGetValue(path, out var known) && known.Size == size && known.ModifiedTicks == ticks && known.DiskPath == disk
                && known.Hash is not null && reuseContentResults && IsContentResult(known.SkipReason))
            {
                hash = known.Hash;
                // The limit is applied again below; a full sync lets the server judge rejected files again.
                reason = known.SkipReason == AgentSkipReasons.Limit || (full && IsRejection(known.SkipReason)) ? null : known.SkipReason;
            }
            else
            {
                (hash, reason, size, ticks, var warned) = Read(fullPath, size, ticks, secretMode, cancellationToken);
                hashed++;
                if (warned) secretWarnings++;
                OnHashed?.Invoke(path);
            }
            records.Add(new AgentFileState(path, disk, size, ticks, hash, reason, null, true));
            if (reason is null && hash is not null) files.Add(new ScannedFile(path, disk, hash, size, new DateTimeOffset(ticks, TimeSpan.Zero)));
            else skipped.Add(new SkippedFile(path, reason ?? AgentSkipReasons.Changing));
        }

        // The server's limit of files per folder: the first files by path are kept, the rest is reported.
        if (limits.MaxFilesPerSource > 0 && files.Count > limits.MaxFilesPerSource)
        {
            var over = files.Skip(limits.MaxFilesPerSource).ToList();
            files.RemoveRange(limits.MaxFilesPerSource, over.Count);
            var overPaths = over.Select(o => o.Path).ToHashSet(StringComparer.Ordinal);
            for (var i = 0; i < records.Count; i++)
                if (overPaths.Contains(records[i].Path)) records[i] = records[i] with { SkipReason = AgentSkipReasons.Limit };
            skipped.AddRange(over.Select(o => new SkippedFile(o.Path, AgentSkipReasons.Limit)));
        }

        if (state.RecordScan(root.RootId, records)) state.SetMeta(SecretModeMetaKey(root.RootId), secretMode);
        return new AgentScanResult(files, skipped, warnings, hashed, secretWarnings);
    }

    /// <summary>Whether a cached result depends only on the content (and the secret scan mode), so it holds while the file is unchanged.</summary>
    private static bool IsContentResult(string? reason) =>
        reason is null or AgentSkipReasons.Secret or AgentSkipReasons.SecretScanFailed or AgentSkipReasons.Limit || IsRejection(reason);

    private static bool IsRejection(string? reason) => reason?.StartsWith(AgentSkipReasons.RejectedPrefix, StringComparison.Ordinal) == true;

    /// <summary>
    /// Hashes a file and scans it for secrets in one read, then checks that it did not change meanwhile (else retries). Locked files and
    /// files without permission are reported, not thrown.
    /// </summary>
    private static (string? Hash, string? Reason, long Size, long Ticks, bool SecretWarned) Read(string fullPath, long size, long ticks, string secretMode,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                var (hash, secret) = HashAndScan(fullPath, secretMode != SecretScanModes.Off, cancellationToken);
                var after = new FileInfo(fullPath);
                var afterTicks = after.LastWriteTimeUtc.Ticks;
                if (after.Exists && after.Length == size && afterTicks == ticks)
                {
                    if (secret is not null && secretMode == SecretScanModes.Skip)
                        return (hash, secret == SecretScanFailed ? AgentSkipReasons.SecretScanFailed : AgentSkipReasons.Secret, size, ticks, false);
                    return (hash, null, size, ticks, secret is not null);
                }
                if (!after.Exists) return (null, AgentSkipReasons.Changing, size, ticks, false);
                size = after.Length;
                ticks = afterTicks;
            }
            catch (UnauthorizedAccessException)
            {
                return (null, AgentSkipReasons.PermissionDenied, size, ticks, false);
            }
            catch (IOException ex) when (IsLockViolation(ex))
            {
                if (attempt == MaxAttempts) return (null, AgentSkipReasons.Locked, size, ticks, false);
                Thread.Sleep(50 * attempt);
            }
            catch (FileNotFoundException)
            {
                return (null, AgentSkipReasons.Changing, size, ticks, false);
            }
            catch (DirectoryNotFoundException)
            {
                return (null, AgentSkipReasons.Changing, size, ticks, false);
            }
        }
        return (null, AgentSkipReasons.Changing, size, ticks, false);
    }

    private const string SecretScanFailed = "scan-failed";

    /// <summary>Windows sharing and lock violations (ERROR_SHARING_VIOLATION 32, ERROR_LOCK_VIOLATION 33).</summary>
    internal static bool IsLockViolation(IOException ex) => (ex.HResult & 0xFFFF) is 32 or 33 && ex is not FileNotFoundException and not DirectoryNotFoundException;

    /// <summary>The SHA-256 of a file and the kind of the first secret-like value in it (null: none; binary files are not scanned).</summary>
    internal static (string Hash, string? Secret) HashAndScan(string fullPath, bool scanSecrets, CancellationToken cancellationToken)
    {
        using var stream = new FileStream(fullPath, new FileStreamOptions
        {
            Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.ReadWrite | FileShare.Delete, BufferSize = 0, Options = FileOptions.SequentialScan,
        });
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[ChunkBytes];
        var decoder = new UTF8Encoding(false, false).GetDecoder();
        var chars = new char[Encoding.UTF8.GetMaxCharCount(ChunkBytes)];
        string? secret = null;
        var scanning = scanSecrets;
        var first = true;
        var carry = "";
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            sha.AppendData(buffer, 0, read);
            if (!scanning) continue;
            if (first)
            {
                first = false;
                // Binary content (attachments, images): no text secrets to find.
                if (buffer.AsSpan(0, Math.Min(read, BinaryProbeBytes)).Contains((byte)0))
                {
                    scanning = false;
                    continue;
                }
            }
            var count = decoder.GetChars(buffer, 0, read, chars, 0, flush: false);
            var text = carry + new string(chars, 0, count);
            try
            {
                if (SecretPatterns.FindFirst(text) is { } kind)
                {
                    secret = kind;
                    scanning = false;
                    continue;
                }
            }
            catch (RegexMatchTimeoutException)
            {
                // The scan could not finish: treat the file as one with a secret (nothing leaves the PC that was not checked).
                secret = SecretScanFailed;
                scanning = false;
                continue;
            }
            carry = text.Length > SecretOverlapChars ? text[^SecretOverlapChars..] : text;
        }
        return (Convert.ToHexStringLower(sha.GetHashAndReset()), secret);
    }
}

/// <summary>Cloud files whose content is not on the disk (OneDrive Files On-Demand, offline files): skipped so no download is triggered.</summary>
public static class CloudPlaceholders
{
    private const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;

    /// <summary>
    /// True for the attributes of a placeholder: <c>FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS</c>, <c>FILE_ATTRIBUTE_RECALL_ON_OPEN</c> or
    /// <c>FILE_ATTRIBUTE_OFFLINE</c> (Windows; the attributes are never set on Linux and macOS).
    /// </summary>
    public static bool IsPlaceholder(FileAttributes attributes) =>
        (attributes & (RecallOnOpen | RecallOnDataAccess | FileAttributes.Offline)) != 0;
}
