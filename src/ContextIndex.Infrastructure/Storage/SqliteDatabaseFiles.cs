// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>How the removal of a project database ended.</summary>
public enum DatabaseRemovalOutcome
{
    /// <summary>Every file of the database is gone.</summary>
    Removed,
    /// <summary>A file is still in use: the database is marked and deleted at the next start of the server.</summary>
    Scheduled,
}

/// <summary>Why a SQLite project database is deleted (written into its <see cref="SqliteDatabaseFiles.PendingSuffix"/> marker).</summary>
public sealed record SqliteDeletionRequest(string RequestedBy, string Reason);

/// <summary>The marker of a SQLite project database that is deleted at the next start.</summary>
public sealed record SqlitePendingDeletion(string Location, DateTimeOffset RequestedAt, string RequestedBy, string Reason);

/// <summary>
/// Deletes the files of a SQLite project database while the server runs. On Windows a file cannot be deleted while any handle is open, and
/// a project database is held open by this process in several places: the store pool (by database row, not by file), the SQLite connection
/// pool (idle connections stay open until the pool is cleared), work that outlives its request (vector refreshes, statistics) and connections
/// nobody disposed (closed by their finalizer). The removal releases them in that order and retries with a short backoff (sharing violations
/// of a moment: a connection being returned, a virus scanner, the search indexer). A file that is still in use after that (another process,
/// a long read) is marked with a <see cref="PendingSuffix"/> file and deleted at the next start; the marker is written before the first file
/// is deleted, so a removal that is interrupted at any point (a stop, a crash, the management database unreachable) leaves the record the
/// startup check and the storage cleanup find.
/// </summary>
public static class SqliteDatabaseFiles
{
    /// <summary>Marker next to a database file whose deletion is pending (JSON: <see cref="SqlitePendingDeletion"/>).</summary>
    public const string PendingSuffix = ".delete-pending";

    /// <summary>The files SQLite (and ContextIndex) keep next to a database file.</summary>
    public static readonly IReadOnlyList<string> Companions = ["-wal", "-shm", "-journal", ".schema.lock"];

    /// <summary>Every suffix of a database's group, the pending marker included.</summary>
    public static readonly IReadOnlyList<string> GroupSuffixes = [.. Companions, PendingSuffix];

    /// <summary>File names compare like the file system does (case-insensitive on Windows and macOS).</summary>
    public static StringComparison PathComparison => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Waits between the attempts after the first one (about 3 seconds in all); replaceable by tests.</summary>
    public static IReadOnlyList<TimeSpan> RetryDelays { get; set; } =
        [TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(400),
         TimeSpan.FromMilliseconds(800), TimeSpan.FromMilliseconds(1500)];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>The database file and its companions (without the marker).</summary>
    public static IEnumerable<string> Files(string file) => Companions.Select(s => file + s).Prepend(file);

    /// <summary>The files of the database that exist (without the marker).</summary>
    public static IReadOnlyList<string> Existing(string file) => Files(file).Where(File.Exists).ToList();

    public static bool IsPending(string file) => File.Exists(file + PendingSuffix);

    /// <summary>The marker of a pending deletion (null when there is none or it cannot be read).</summary>
    public static SqlitePendingDeletion? ReadPending(string file)
    {
        try
        {
            return File.Exists(file + PendingSuffix) ? JsonSerializer.Deserialize<SqlitePendingDeletion>(File.ReadAllText(file + PendingSuffix), Json) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new SqlitePendingDeletion(Path.GetFileName(file), DateTimeOffset.MinValue, "unknown", "unreadable marker");
        }
    }

    /// <summary>
    /// Deletes the database <paramref name="file"/> and its companions after releasing this process's handles. With <paramref name="schedule"/>
    /// the deletion is recorded first and a file still in use is left for the next start (<see cref="DatabaseRemovalOutcome.Scheduled"/>);
    /// without it a file still in use throws an <see cref="IOException"/> and nothing is recorded.
    /// </summary>
    public static async Task<DatabaseRemovalOutcome> RemoveAsync(string file, KnowledgeStorePool pool, ProjectDatabaseLocator locator, ILogger logger,
        SqliteDeletionRequest? schedule)
    {
        file = Path.GetFullPath(file);
        if (schedule is not null) WritePending(file, schedule);
        // 1. The open stores of the file (any row), their pooled connections and the in-memory vectors.
        await pool.CloseFileAsync(file);
        var remaining = TryDelete(file);
        for (var attempt = 0; remaining.Count > 0 && attempt < RetryDelays.Count; attempt++)
        {
            if (attempt == 0)
            {
                // 2. Every idle pooled SQLite connection of the process (a pool created after the store was closed, another connection string
                //    of the same file), then connections nobody disposed: their native handles are closed by the finalizer.
                locator.ReleasePooledConnections();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
            // 3. Sharing violations of a moment: a connection being returned, a virus scanner or the search indexer reading the file.
            await Task.Delay(RetryDelays[attempt], CancellationToken.None);
            remaining = TryDelete(file);
        }
        if (remaining.Count == 0)
        {
            DeletePending(file);
            return DatabaseRemovalOutcome.Removed;
        }
        var names = string.Join(", ", remaining.Select(Path.GetFileName));
        if (schedule is null)
        {
            DeletePending(file);
            throw new IOException($"The database file is in use ({names}).");
        }
        logger.LogWarning("The database files {Files} are still in use; they are deleted at the next start", names);
        return DatabaseRemovalOutcome.Scheduled;
    }

    /// <summary>Removes the marker of a pending deletion (the files are gone, or the marker was stale).</summary>
    public static void DeletePending(string file)
    {
        try
        {
            if (File.Exists(file + PendingSuffix)) File.Delete(file + PendingSuffix);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Read by a scanner for a moment: the next start removes it with the (already deleted) database.
        }
    }

    private static void WritePending(string file, SqliteDeletionRequest request)
    {
        if (File.Exists(file + PendingSuffix)) return;
        var marker = new SqlitePendingDeletion(Path.GetFileName(file), DateTimeOffset.UtcNow, request.RequestedBy, request.Reason);
        // Written to a temporary name and moved: a marker is complete or absent.
        var temporary = file + PendingSuffix + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(marker, Json));
        File.Move(temporary, file + PendingSuffix, overwrite: true);
    }

    /// <summary>One attempt: the database file first (while it is open its companions are, too), then the companions. Returns what is left.</summary>
    private static List<string> TryDelete(string file)
    {
        foreach (var path in Files(file))
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // In use (ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION) or being deleted: retried.
                if (path == file) break;
            }
        }
        return Existing(file).ToList();
    }
}
