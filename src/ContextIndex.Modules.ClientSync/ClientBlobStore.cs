// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Settings;

namespace ContextIndex.Modules.ClientSync;

/// <summary>A blob of a user's content store.</summary>
/// <param name="Compressed">Stored Brotli-compressed (<c>.br</c>).</param>
public sealed record ClientBlobFile(string Hash, string FilePath, long StoredBytes, bool Compressed, DateTimeOffset LastWriteAt);

/// <summary>The outcome of storing a blob: <see cref="Created"/> is false when the store already had it (nothing was written).</summary>
public sealed record ClientBlobWrite(bool Created, long RawBytes, long StoredBytes);

/// <summary>A resumable large-file upload (stored as <c>upload.json</c> next to its parts).</summary>
public sealed record ClientUploadState(Guid UploadId, Guid DeviceId, string Hash, long Size, long PartBytes, DateTimeOffset CreatedAt)
{
    /// <summary>The number of parts (the last one may be shorter).</summary>
    public int PartCount => Size == 0 ? 1 : (int)((Size + PartBytes - 1) / PartBytes);

    /// <summary>The length of part <paramref name="part"/> (0-based).</summary>
    public long PartLength(int part) => part < PartCount - 1 ? PartBytes : Size - (long)(PartCount - 1) * PartBytes;
}

/// <summary>
/// The content store of the client agent on the file system (plan section 1.4): per user a content-addressed blob store, the manifest
/// generations of the user's synced folders and the staging area of open sessions and resumable uploads.
/// <code>
/// &lt;root&gt;/v1/users/&lt;owner-key&gt;/blobs/&lt;aa&gt;/&lt;bb&gt;/&lt;sha256&gt;[.br]
///                              manifests/&lt;sourceId&gt;/&lt;generation&gt;.ndjson.br
///                              staging/&lt;sessionId&gt;/manifest.ndjson.br, missing.txt
///                              staging/uploads/&lt;uploadId&gt;/upload.json, 0, 1, …
/// &lt;root&gt;/v1/tmp/
/// </code>
/// The owner key is an HMAC of the user id with a secret of the store, so no user name or id appears on disk; blob and manifest names are
/// hashes and ids. Blobs are immutable, verified against their SHA-256 before they are stored, Brotli-compressed when that saves at least
/// 10 %, and written to a temporary file that is renamed into place (a reader never sees half a blob). Only owners' own stores are ever
/// consulted: there is no lookup across users (no "hash oracle"). Directories are owner-only (0700) outside Windows.
/// </summary>
public sealed class ClientBlobStore
{
    public const string LayoutVersion = "v1";
    private const int OwnerKeyLength = 16;
    private const int BrotliQuality = 5;
    private const int BrotliWindow = 22;
    private const string CompressedSuffix = ".br";

    private readonly Lazy<byte[]> secret;
    private readonly long minimumFreeBytes;

    public ClientBlobStore(ClientSyncStoreOptions options, IDataPaths paths)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(paths);
        Root = Path.GetFullPath(string.IsNullOrWhiteSpace(options.StorageDirectory)
            ? Path.Combine(paths.DataDirectory, "client-sync")
            : Environment.ExpandEnvironmentVariables(options.StorageDirectory));
        VersionRoot = Path.Combine(Root, LayoutVersion);
        minimumFreeBytes = Math.Max(0, options.MinimumFreeSpaceMb) * 1024L * 1024;
        secret = new Lazy<byte[]>(LoadSecret, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>The store's directory.</summary>
    public string Root { get; }

    private string VersionRoot { get; }

    private string TempDirectory => Path.Combine(VersionRoot, "tmp");

    private string UsersDirectory => Path.Combine(VersionRoot, "users");

    /// <summary>The name of a user's area: hex(HMAC-SHA256(store secret, user id))[..16].</summary>
    public string OwnerKey(string ownerUserId)
    {
        ArgumentException.ThrowIfNullOrEmpty(ownerUserId);
        return Convert.ToHexStringLower(HMACSHA256.HashData(secret.Value, Encoding.UTF8.GetBytes(ownerUserId)))[..(OwnerKeyLength)];
    }

    /// <summary>The directory of a user's area.</summary>
    public string UserDirectory(string ownerUserId) => Path.Combine(UsersDirectory, OwnerKey(ownerUserId));

    // ---- Blobs --------------------------------------------------------------------------------------------------------------------------

    private string BlobBase(string owner, string hash)
    {
        if (!ClientAgentProtocol.IsContentHash(hash)) throw new ArgumentException("Not a content hash.", nameof(hash));
        return Path.Combine(UserDirectory(owner), "blobs", hash[..2], hash[2..4], hash);
    }

    /// <summary>True when the user's store has the blob.</summary>
    public bool Exists(string owner, string hash)
    {
        var path = BlobBase(owner, hash);
        return File.Exists(path) || File.Exists(path + CompressedSuffix);
    }

    /// <summary>The stored blob, or null.</summary>
    public ClientBlobFile? Find(string owner, string hash)
    {
        var path = BlobBase(owner, hash);
        foreach (var (file, compressed) in new[] { (path + CompressedSuffix, true), (path, false) })
        {
            var info = new FileInfo(file);
            if (info.Exists) return new ClientBlobFile(hash, file, info.Length, compressed, info.LastWriteTimeUtc);
        }
        return null;
    }

    /// <summary>
    /// Stores <paramref name="content"/> under <paramref name="hash"/> after checking that it is the content's SHA-256. Returns null when
    /// the content does not match the hash (nothing is stored).
    /// </summary>
    public async Task<ClientBlobWrite?> WriteAsync(string owner, string hash, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (!ClientAgentProtocol.IsContentHash(hash) || Convert.ToHexStringLower(SHA256.HashData(content.Span)) != hash) return null;
        if (Exists(owner, hash)) return new ClientBlobWrite(false, content.Length, 0);
        EnsureFreeSpace(content.Length);
        var compressed = Compress(content.Span);
        var useCompressed = compressed is not null && compressed.Length <= content.Length * 0.9;
        var bytes = useCompressed ? compressed! : content;
        var target = BlobBase(owner, hash) + (useCompressed ? CompressedSuffix : "");
        var temp = NewTempFile();
        try
        {
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                await stream.WriteAsync(bytes, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }
            return MoveIntoPlace(temp, target, owner, hash) ? new ClientBlobWrite(true, content.Length, bytes.Length) : new ClientBlobWrite(false, content.Length, 0);
        }
        finally
        {
            TryDelete(temp);
        }
    }

    /// <summary>
    /// Stores the file <paramref name="source"/> (an assembled upload) under <paramref name="hash"/> after checking its SHA-256; the source is
    /// moved or deleted. Returns null when the content does not match the hash.
    /// </summary>
    public async Task<ClientBlobWrite?> WriteFileAsync(string owner, string hash, string source, CancellationToken cancellationToken)
    {
        if (!ClientAgentProtocol.IsContentHash(hash)) return null;
        long raw;
        await using (var input = OpenRead(source))
        {
            raw = input.Length;
            if (Convert.ToHexStringLower(await SHA256.HashDataAsync(input, cancellationToken)) != hash) return null;
        }
        if (Exists(owner, hash)) return new ClientBlobWrite(false, raw, 0);
        EnsureFreeSpace(raw);
        var temp = NewTempFile();
        try
        {
            await using (var input = OpenRead(source))
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            await using (var brotli = new BrotliStream(output, new BrotliCompressionOptions { Quality = BrotliQuality }))
                await input.CopyToAsync(brotli, cancellationToken);
            var compressedLength = new FileInfo(temp).Length;
            var base_ = BlobBase(owner, hash);
            if (compressedLength <= raw * 0.9)
                return MoveIntoPlace(temp, base_ + CompressedSuffix, owner, hash)
                    ? new ClientBlobWrite(true, raw, compressedLength)
                    : new ClientBlobWrite(false, raw, 0);
            return MoveIntoPlace(source, base_, owner, hash) ? new ClientBlobWrite(true, raw, raw) : new ClientBlobWrite(false, raw, 0);
        }
        finally
        {
            TryDelete(temp);
        }
    }

    /// <summary>Opens a blob for reading (decompressed), or returns null when the store does not have it.</summary>
    public Stream? OpenRead(string owner, string hash)
    {
        if (Find(owner, hash) is not { } blob) return null;
        var stream = OpenRead(blob.FilePath);
        return blob.Compressed ? new BrotliStream(stream, CompressionMode.Decompress) : stream;
    }

    /// <summary>The uncompressed length of a stored blob (reads a compressed blob once).</summary>
    public static long RawLength(ClientBlobFile blob)
    {
        ArgumentNullException.ThrowIfNull(blob);
        if (!blob.Compressed) return blob.StoredBytes;
        using var stream = new BrotliStream(OpenRead(blob.FilePath), CompressionMode.Decompress);
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = stream.Read(buffer)) > 0) total += read;
        return total;
    }

    /// <summary>Every blob of the user's store.</summary>
    public IEnumerable<ClientBlobFile> EnumerateBlobs(string owner)
    {
        var directory = Path.Combine(UserDirectory(owner), "blobs");
        if (!Directory.Exists(directory)) yield break;
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetFileName(file);
            var compressed = name.EndsWith(CompressedSuffix, StringComparison.Ordinal);
            var hash = compressed ? name[..^CompressedSuffix.Length] : name;
            if (!ClientAgentProtocol.IsContentHash(hash)) continue;
            FileInfo info;
            try
            {
                info = new FileInfo(file);
                if (!info.Exists) continue;
            }
            catch (IOException)
            {
                continue;
            }
            yield return new ClientBlobFile(hash, file, info.Length, compressed, info.LastWriteTimeUtc);
        }
    }

    /// <summary>Deletes a blob file (true when it was there).</summary>
    public static bool Delete(ClientBlobFile blob)
    {
        ArgumentNullException.ThrowIfNull(blob);
        try
        {
            if (!File.Exists(blob.FilePath)) return false;
            File.Delete(blob.FilePath);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // ---- Manifests ----------------------------------------------------------------------------------------------------------------------

    private string ManifestDirectory(string owner, Guid sourceId) => Path.Combine(UserDirectory(owner), "manifests", sourceId.ToString("N"));

    private string ManifestPath(string owner, Guid sourceId, long generation) =>
        Path.Combine(ManifestDirectory(owner, sourceId), generation.ToString(CultureInfo.InvariantCulture) + ".ndjson.br");

    /// <summary>
    /// Writes the manifest of <paramref name="generation"/> (entries sorted by path) once: false when that generation already exists (another
    /// commit came first). <paramref name="manifestHash"/> is the SHA-256 of the uncompressed NDJSON.
    /// </summary>
    public bool TryWriteManifest(string owner, Guid sourceId, long generation, IReadOnlyList<ClientManifestEntry> entries, out string manifestHash)
    {
        var ndjson = ClientManifestFormat.Serialize(entries);
        manifestHash = Convert.ToHexStringLower(SHA256.HashData(ndjson));
        var temp = NewTempFile();
        try
        {
            File.WriteAllBytes(temp, Compress(ndjson) ?? ndjson);
            var target = ManifestPath(owner, sourceId, generation);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            try
            {
                File.Move(temp, target, overwrite: false);
                return true;
            }
            catch (IOException) when (File.Exists(target))
            {
                return false;
            }
        }
        finally
        {
            TryDelete(temp);
        }
    }

    /// <summary>The entries of a committed generation (generation 0: none), or null when the manifest file is missing.</summary>
    public List<ClientManifestEntry>? ReadManifest(string owner, Guid sourceId, long generation)
    {
        if (generation <= 0) return [];
        var path = ManifestPath(owner, sourceId, generation);
        return File.Exists(path) ? ReadCompressedManifest(path) : null;
    }

    /// <summary>Deletes a committed manifest (after a lost commit race, or by the cleanup).</summary>
    public void DeleteManifest(string owner, Guid sourceId, long generation) => TryDelete(ManifestPath(owner, sourceId, generation));

    /// <summary>The generations stored for a folder, with their write times.</summary>
    public IReadOnlyList<(long Generation, DateTimeOffset WrittenAt)> ListManifests(string owner, Guid sourceId)
    {
        var directory = ManifestDirectory(owner, sourceId);
        if (!Directory.Exists(directory)) return [];
        var list = new List<(long, DateTimeOffset)>();
        foreach (var file in Directory.EnumerateFiles(directory, "*.ndjson.br"))
        {
            var name = Path.GetFileName(file);
            if (long.TryParse(name[..name.IndexOf('.', StringComparison.Ordinal)], NumberStyles.None, CultureInfo.InvariantCulture, out var generation))
                list.Add((generation, File.GetLastWriteTimeUtc(file)));
        }
        return list;
    }

    /// <summary>The folders that have manifests in the user's area.</summary>
    public IReadOnlyList<Guid> ListManifestSources(string owner)
    {
        var directory = Path.Combine(UserDirectory(owner), "manifests");
        if (!Directory.Exists(directory)) return [];
        return Directory.EnumerateDirectories(directory).Select(d => Guid.TryParseExact(Path.GetFileName(d), "N", out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty).ToList();
    }

    /// <summary>Deletes every manifest of a folder.</summary>
    public void DeleteManifests(string owner, Guid sourceId) => TryDeleteDirectory(ManifestDirectory(owner, sourceId));

    // ---- Staging of sessions ------------------------------------------------------------------------------------------------------------

    private string StagingDirectory(string owner) => Path.Combine(UserDirectory(owner), "staging");

    private string SessionDirectory(string owner, Guid sessionId) => Path.Combine(StagingDirectory(owner), sessionId.ToString("N"));

    /// <summary>
    /// Stores the merged manifest of an open session, the hashes the store lacked and how many contents were taken from a company
    /// repository (git-aware sync; reported by the commit's audit entry). Replaces an earlier one of the session.
    /// </summary>
    public void WriteStaged(string owner, Guid sessionId, IReadOnlyList<ClientManifestEntry> entries, IReadOnlyList<string> missing, int seeded = 0)
    {
        var directory = SessionDirectory(owner, sessionId);
        Directory.CreateDirectory(directory);
        var ndjson = ClientManifestFormat.Serialize(entries);
        WriteReplacing(Path.Combine(directory, "manifest.ndjson.br"), Compress(ndjson) ?? ndjson);
        WriteReplacing(Path.Combine(directory, "missing.txt"), Encoding.ASCII.GetBytes(string.Join('\n', missing)));
        WriteReplacing(Path.Combine(directory, "seeded.txt"), Encoding.ASCII.GetBytes(seeded.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>How many contents of the session's manifest were taken from a company repository (0 when unknown).</summary>
    public int ReadStagedSeeded(string owner, Guid sessionId)
    {
        var path = Path.Combine(SessionDirectory(owner, sessionId), "seeded.txt");
        return File.Exists(path) && int.TryParse(File.ReadAllText(path, Encoding.ASCII), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var count) ? count : 0;
    }

    /// <summary>The staged manifest of a session, or null before the session received one.</summary>
    public List<ClientManifestEntry>? ReadStaged(string owner, Guid sessionId)
    {
        var path = Path.Combine(SessionDirectory(owner, sessionId), "manifest.ndjson.br");
        return File.Exists(path) ? ReadCompressedManifest(path) : null;
    }

    /// <summary>The hashes that were missing when the session's manifest arrived.</summary>
    public IReadOnlyList<string> ReadStagedMissing(string owner, Guid sessionId)
    {
        var path = Path.Combine(SessionDirectory(owner, sessionId), "missing.txt");
        if (!File.Exists(path)) return [];
        return File.ReadAllText(path, Encoding.ASCII).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>Removes the staging of a session.</summary>
    public void DeleteStaged(string owner, Guid sessionId) => TryDeleteDirectory(SessionDirectory(owner, sessionId));

    /// <summary>The sessions with a staging directory in the user's area, with the time of their last change.</summary>
    public IReadOnlyList<(Guid SessionId, DateTimeOffset ChangedAt)> ListStaged(string owner)
    {
        var directory = StagingDirectory(owner);
        if (!Directory.Exists(directory)) return [];
        var list = new List<(Guid, DateTimeOffset)>();
        foreach (var path in Directory.EnumerateDirectories(directory))
            if (Guid.TryParseExact(Path.GetFileName(path), "N", out var id))
                list.Add((id, Directory.GetLastWriteTimeUtc(path)));
        return list;
    }

    // ---- Resumable uploads ----------------------------------------------------------------------------------------------------------------

    private string UploadsDirectory(string owner) => Path.Combine(StagingDirectory(owner), "uploads");

    private string UploadDirectory(string owner, Guid uploadId) => Path.Combine(UploadsDirectory(owner), uploadId.ToString("N"));

    /// <summary>Starts an upload in the user's area.</summary>
    public void CreateUpload(string owner, ClientUploadState upload)
    {
        ArgumentNullException.ThrowIfNull(upload);
        var directory = UploadDirectory(owner, upload.UploadId);
        Directory.CreateDirectory(directory);
        WriteReplacing(Path.Combine(directory, "upload.json"), JsonSerializer.SerializeToUtf8Bytes(upload, ClientSyncStoreJson.Default.ClientUploadState));
    }

    /// <summary>The upload with this id in the user's area, or null (another user's upload id is never found).</summary>
    public ClientUploadState? FindUpload(string owner, Guid uploadId)
    {
        var path = Path.Combine(UploadDirectory(owner, uploadId), "upload.json");
        if (!File.Exists(path)) return null;
        try
        {
            var upload = JsonSerializer.Deserialize(File.ReadAllBytes(path), ClientSyncStoreJson.Default.ClientUploadState);
            return upload?.UploadId == uploadId ? upload : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return null;
        }
    }

    /// <summary>The user's open uploads.</summary>
    public IReadOnlyList<ClientUploadState> ListUploads(string owner)
    {
        var directory = UploadsDirectory(owner);
        if (!Directory.Exists(directory)) return [];
        return Directory.EnumerateDirectories(directory)
            .Select(d => Guid.TryParseExact(Path.GetFileName(d), "N", out var id) ? FindUpload(owner, id) : null)
            .OfType<ClientUploadState>().ToList();
    }

    /// <summary>The parts of the upload received so far (0-based numbers).</summary>
    public IReadOnlyList<int> ReceivedParts(string owner, ClientUploadState upload)
    {
        ArgumentNullException.ThrowIfNull(upload);
        var directory = UploadDirectory(owner, upload.UploadId);
        if (!Directory.Exists(directory)) return [];
        var parts = new List<int>();
        for (var part = 0; part < upload.PartCount; part++)
        {
            var info = new FileInfo(Path.Combine(directory, part.ToString(CultureInfo.InvariantCulture)));
            if (info.Exists && info.Length == upload.PartLength(part)) parts.Add(part);
        }
        return parts;
    }

    /// <summary>
    /// Stores part <paramref name="part"/> from <paramref name="body"/>; false when the body's length is not the part's length (the part is
    /// discarded). Reads at most the part's length plus one byte.
    /// </summary>
    public async Task<bool> WritePartAsync(string owner, ClientUploadState upload, int part, Stream body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(upload);
        ArgumentNullException.ThrowIfNull(body);
        var expected = upload.PartLength(part);
        EnsureFreeSpace(expected);
        var directory = UploadDirectory(owner, upload.UploadId);
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, part.ToString(CultureInfo.InvariantCulture) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            long written = 0;
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await body.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    written += read;
                    if (written > expected) return false;
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
            }
            if (written != expected) return false;
            File.Move(temp, Path.Combine(directory, part.ToString(CultureInfo.InvariantCulture)), overwrite: true);
            return true;
        }
        finally
        {
            TryDelete(temp);
        }
    }

    /// <summary>Concatenates the parts of a complete upload into one file of the upload directory and returns its path.</summary>
    public async Task<string> AssembleAsync(string owner, ClientUploadState upload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(upload);
        var directory = UploadDirectory(owner, upload.UploadId);
        var target = Path.Combine(directory, "assembled");
        await using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
        {
            for (var part = 0; part < upload.PartCount; part++)
            {
                await using var input = OpenRead(Path.Combine(directory, part.ToString(CultureInfo.InvariantCulture)));
                await input.CopyToAsync(output, cancellationToken);
            }
        }
        return target;
    }

    /// <summary>Removes an upload and its parts.</summary>
    public void DeleteUpload(string owner, Guid uploadId) => TryDeleteDirectory(UploadDirectory(owner, uploadId));

    // ---- Areas, space and housekeeping --------------------------------------------------------------------------------------------------

    /// <summary>The bytes of all blobs of the user's store (compressed size on disk).</summary>
    public long StoredBytes(string owner) => EnumerateBlobs(owner).Sum(b => b.StoredBytes);

    /// <summary>Removes a user's whole area (blobs, manifests, staging).</summary>
    public void DeleteArea(string owner) => TryDeleteDirectory(UserDirectory(owner));

    /// <summary>Removes temporary files older than <paramref name="cutoff"/> (left by an interrupted write).</summary>
    public int DeleteTemporaryFiles(DateTimeOffset cutoff)
    {
        if (!Directory.Exists(TempDirectory)) return 0;
        var removed = 0;
        foreach (var file in Directory.EnumerateFiles(TempDirectory))
            if (File.GetLastWriteTimeUtc(file) < cutoff.UtcDateTime && TryDelete(file))
                removed++;
        return removed;
    }

    /// <summary>The free space of the store's volume, or null when it cannot be determined.</summary>
    public long? FreeBytes()
    {
        try
        {
            Directory.CreateDirectory(Root);
            return new DriveInfo(Path.GetPathRoot(Root)!).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>True when the volume is below the configured free space (new sessions get 503 <c>server-busy</c>).</summary>
    public bool IsLowOnSpace() => FreeBytes() is { } free && free < minimumFreeBytes;

    /// <summary>Throws 507 <c>insufficient-storage</c> when writing <paramref name="bytes"/> would leave less than the configured free space.</summary>
    public void EnsureFreeSpace(long bytes)
    {
        if (FreeBytes() is { } free && free - bytes < minimumFreeBytes)
            throw new ClientSyncException(507, ClientAgentErrorCodes.InsufficientStorage, ClientSyncMessages.InsufficientStorage);
    }

    // ---- Plumbing -------------------------------------------------------------------------------------------------------------------------

    private byte[] LoadSecret()
    {
        Directory.CreateDirectory(VersionRoot);
        RestrictToOwner(Root);
        RestrictToOwner(VersionRoot);
        var path = Path.Combine(VersionRoot, "owner-key");
        if (!File.Exists(path))
        {
            var key = RandomNumberGenerator.GetBytes(32);
            try
            {
                using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                stream.Write(key);
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                return key;
            }
            catch (IOException) when (File.Exists(path))
            {
                // Another process created it first.
            }
        }
        var stored = File.ReadAllBytes(path);
        if (stored.Length != 32) throw new InvalidOperationException($"The key file of the client agent store ({path}) is damaged.");
        return stored;
    }

    private string NewTempFile()
    {
        Directory.CreateDirectory(TempDirectory);
        return Path.Combine(TempDirectory, Guid.NewGuid().ToString("N") + ".tmp");
    }

    /// <summary>Renames a finished temporary file to its immutable place; false when the target exists already (another writer was first).</summary>
    private bool MoveIntoPlace(string temp, string target, string owner, string hash)
    {
        var directory = Path.GetDirectoryName(target)!;
        if (!Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
            RestrictToOwner(UserDirectory(owner));
        }
        if (Exists(owner, hash)) return false;
        try
        {
            File.Move(temp, target, overwrite: false);
            return true;
        }
        catch (IOException) when (File.Exists(target))
        {
            return false;
        }
    }

    private static void WriteReplacing(string path, ReadOnlySpan<byte> bytes)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            TryDelete(temp);
        }
    }

    private static List<ClientManifestEntry> ReadCompressedManifest(string path)
    {
        using var stream = new BrotliStream(OpenRead(path), CompressionMode.Decompress);
        return ClientManifestFormat.ReadManifest(stream, long.MaxValue);
    }

    private static FileStream OpenRead(string path) =>
        new(path, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read | FileShare.Delete, Options = FileOptions.SequentialScan });

    /// <summary>Brotli-compresses <paramref name="bytes"/>; null when the output would not be smaller.</summary>
    internal static byte[]? Compress(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0) return null;
        var buffer = new byte[BrotliEncoder.GetMaxCompressedLength(bytes.Length)];
        return BrotliEncoder.TryCompress(bytes, buffer, out var written, BrotliQuality, BrotliWindow) && written < bytes.Length ? buffer[..written] : null;
    }

    private static bool TryDelete(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left for the next cleanup (a file may be open).
        }
    }

    /// <summary>Owner-only access (rwx------) outside Windows, like the data directory; a directory the process does not own is left as it is.</summary>
    private static void RestrictToOwner(string directory)
    {
        if (OperatingSystem.IsWindows() || !Directory.Exists(directory)) return;
        try
        {
            const UnixFileMode ownerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            if (File.GetUnixFileMode(directory) != ownerOnly) File.SetUnixFileMode(directory, ownerOnly);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not the owner (a mounted volume): the operator's permissions apply.
        }
    }
}
