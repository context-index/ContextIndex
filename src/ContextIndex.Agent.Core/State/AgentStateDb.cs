// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Core.Projects;
using Microsoft.Data.Sqlite;

namespace ContextIndex.Agent.State;

/// <summary>A local folder that the agent syncs.</summary>
public sealed record AgentRoot
{
    /// <summary>The agent's stable id of the folder (sent to the server instead of the path).</summary>
    public required Guid RootId { get; init; }
    /// <summary>The full local path (never sent to the server).</summary>
    public required string LocalPath { get; init; }
    public required Guid SourceId { get; init; }
    public required string ProjectId { get; init; }
    public required string DisplayName { get; init; }
    /// <summary>The kind whose file selection applies (the server's detected kind once known; default mixed).</summary>
    public SourceKind Kind { get; init; } = SourceKind.Mixed;
    /// <summary>The server generation of the last commit of this agent (0 before the first).</summary>
    public long Generation { get; init; }
    public bool Paused { get; init; }
    /// <summary>One of <see cref="AgentRootStates"/>.</summary>
    public string State { get; init; } = AgentRootStates.New;
    /// <summary>A session the agent opened and did not finish (aborted at the next sync).</summary>
    public Guid? OpenSession { get; init; }
    /// <summary>The next sync sends a full manifest (first sync, conflict, resync required).</summary>
    public bool NeedsFull { get; init; } = true;
    public DateTimeOffset AddedAt { get; init; }
    public DateTimeOffset? LastSyncAt { get; init; }
    /// <summary>The last error of a sync, without paths of other folders or secrets.</summary>
    public string? LastError { get; init; }
}

/// <summary>States of a local folder.</summary>
public static class AgentRootStates
{
    public const string New = "new";
    public const string Synced = "synced";
    public const string Pending = "pending";
    public const string Error = "error";
    /// <summary>
    /// The server could not be reached or was busy: the folder's changes are queued here (paths and hashes, no content) and sent when it
    /// answers again. Not an error.
    /// </summary>
    public const string Waiting = "waiting";
    /// <summary>Another device of the owner took the folder over; this agent stops syncing it.</summary>
    public const string TakenOver = "taken-over";
    /// <summary>The folder no longer exists on the disk.</summary>
    public const string Missing = "missing";
}

/// <summary>The local knowledge about one file: what the last scan saw and what the server has. No content.</summary>
/// <param name="Path">The manifest path (NFC, '/'-separated).</param>
/// <param name="DiskPath">The relative path as spelled on the disk (NFD on macOS can differ from <paramref name="Path"/>).</param>
/// <param name="Size">The size at the last scan.</param>
/// <param name="ModifiedTicks">The last write time (UTC ticks) at the last scan.</param>
/// <param name="Hash">The SHA-256 of the content at the last scan (also for a file skipped because of its content); null when it was not read.</param>
/// <param name="SkipReason">Why the file is not uploaded (<see cref="AgentSkipReasons"/>), or null.</param>
/// <param name="SyncedHash">The hash the server's manifest has for the path, or null when the server does not have it.</param>
/// <param name="Present">Whether the last scan found the file.</param>
/// <param name="SecretMode">The secret scan mode <paramref name="Hash"/> and <paramref name="SkipReason"/> were found with (null: unknown). Stored in
/// the file's own row, so a result is never reused under another mode (no separate marker that could drift from the rows).</param>
public sealed record AgentFileState(string Path, string DiskPath, long Size, long ModifiedTicks, string? Hash, string? SkipReason, string? SyncedHash, bool Present,
    string? SecretMode = null);

/// <summary>Why a file is not uploaded.</summary>
public static class AgentSkipReasons
{
    /// <summary>The file contains a secret-like value (owner decision Q16: skipped and reported, nothing leaves the PC).</summary>
    public const string Secret = "secret";
    /// <summary>The secret scan could not finish (pattern timeout); the file is treated like one with a secret.</summary>
    public const string SecretScanFailed = "secret-scan-failed";
    public const string TooLarge = "too-large";
    /// <summary>A cloud placeholder (OneDrive Files On-Demand, offline files) whose content is not on the disk; never downloaded.</summary>
    public const string Placeholder = "placeholder";
    /// <summary>Another program holds the file locked; retried at the next sync.</summary>
    public const string Locked = "locked";
    public const string PermissionDenied = "permission-denied";
    /// <summary>The file kept changing while it was hashed; retried at the next sync.</summary>
    public const string Changing = "changing";
    /// <summary>The name is not a valid manifest path (control characters, too long, …).</summary>
    public const string InvalidPath = "invalid-path";
    /// <summary>Two names on the disk have the same NFC form.</summary>
    public const string UnicodeConflict = "unicode-conflict";
    /// <summary>More files than the server's limit per folder.</summary>
    public const string Limit = "limit";
    /// <summary>The server rejected the entry (the reason follows after a colon).</summary>
    public const string RejectedPrefix = "rejected:";
}

/// <summary>
/// The agent's local state database (SQLite, <c>state.db</c>): enrollment facts, the synced folders, and per file the relative path, size,
/// time, hash and skip reason. It never holds file content (owner decision Q4: hash state only).
/// </summary>
public sealed class AgentStateDb : IDisposable
{
    private readonly SqliteConnection connection;
    private SqliteTransaction? transaction;

    private AgentStateDb(SqliteConnection connection) => this.connection = connection;

    public static AgentStateDb Open(string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        AgentPaths.CreatePrivateDirectory(directory);
        var builder = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false, DefaultTimeout = 30 };
        var connection = new SqliteConnection(builder.ToString());
        connection.Open();
        var db = new AgentStateDb(connection);
        try
        {
            db.CreateSchema();
        }
        catch
        {
            db.Dispose();
            throw;
        }
        if (!OperatingSystem.IsWindows() && File.Exists(path))
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        return db;
    }

    /// <summary>
    /// Creates the tables, or adds what an older agent's database lacks. Several commands may open a new database at the same moment
    /// (<c>run --background</c> polls for it while <c>enroll</c> creates it), so the check and the change run in one write transaction:
    /// the second command waits for the first and then finds the schema complete.
    /// </summary>
    private void CreateSchema()
    {
        Execute("PRAGMA journal_mode=WAL;");
        using var scope = Begin();
        Execute("""
            CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS roots(
                root_id TEXT PRIMARY KEY, local_path TEXT NOT NULL UNIQUE, source_id TEXT NOT NULL, project_id TEXT NOT NULL,
                display_name TEXT NOT NULL, kind INTEGER NOT NULL, generation INTEGER NOT NULL DEFAULT 0, paused INTEGER NOT NULL DEFAULT 0,
                state TEXT NOT NULL, open_session TEXT NULL, needs_full INTEGER NOT NULL DEFAULT 1, added_at TEXT NOT NULL,
                last_sync_at TEXT NULL, last_error TEXT NULL);
            CREATE TABLE IF NOT EXISTS files(
                root_id TEXT NOT NULL, path TEXT NOT NULL, disk_path TEXT NOT NULL, size INTEGER NOT NULL, mtime INTEGER NOT NULL,
                hash TEXT NULL, skip_reason TEXT NULL, synced_hash TEXT NULL, present INTEGER NOT NULL DEFAULT 1,
                PRIMARY KEY(root_id, path));
            CREATE TABLE IF NOT EXISTS uploads(hash TEXT PRIMARY KEY, upload_id TEXT NOT NULL, created_at TEXT NOT NULL);
            """);
        // State databases of older agents: their rows have no mode, so every file is read again once.
        using (var columns = Command("SELECT COUNT(*) FROM pragma_table_info('files') WHERE name = 'secret_mode'"))
            if (Convert.ToInt64(columns.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
                Execute("ALTER TABLE files ADD COLUMN secret_mode TEXT NULL");
        scope.Commit();
    }

    // ---- Meta ------------------------------------------------------------------------------------------------------------------------

    public string? GetMeta(string key)
    {
        using var command = Command("SELECT value FROM meta WHERE key = $k", ("$k", key));
        return command.ExecuteScalar() as string;
    }

    public void SetMeta(string key, string? value)
    {
        if (value is null)
        {
            Execute("DELETE FROM meta WHERE key = $k", ("$k", key));
            return;
        }
        Execute("INSERT INTO meta(key, value) VALUES($k, $v) ON CONFLICT(key) DO UPDATE SET value = excluded.value", ("$k", key), ("$v", value));
    }

    // ---- Roots -----------------------------------------------------------------------------------------------------------------------

    public IReadOnlyList<AgentRoot> ListRoots()
    {
        using var command = Command("SELECT * FROM roots ORDER BY local_path");
        using var reader = command.ExecuteReader();
        var roots = new List<AgentRoot>();
        while (reader.Read()) roots.Add(ReadRoot(reader));
        return roots;
    }

    public AgentRoot? FindRoot(Guid rootId) => ListRoots().FirstOrDefault(r => r.RootId == rootId);

    public void SaveRoot(AgentRoot root)
    {
        Execute("""
            INSERT INTO roots(root_id, local_path, source_id, project_id, display_name, kind, generation, paused, state, open_session, needs_full,
                              added_at, last_sync_at, last_error)
            VALUES($id, $path, $source, $project, $name, $kind, $gen, $paused, $state, $session, $full, $added, $synced, $error)
            ON CONFLICT(root_id) DO UPDATE SET local_path = excluded.local_path, source_id = excluded.source_id, project_id = excluded.project_id,
                display_name = excluded.display_name, kind = excluded.kind, generation = excluded.generation, paused = excluded.paused,
                state = excluded.state, open_session = excluded.open_session, needs_full = excluded.needs_full, last_sync_at = excluded.last_sync_at,
                last_error = excluded.last_error
            """,
            ("$id", root.RootId.ToString("D")), ("$path", root.LocalPath), ("$source", root.SourceId.ToString("D")), ("$project", root.ProjectId),
            ("$name", root.DisplayName), ("$kind", (int)root.Kind), ("$gen", root.Generation), ("$paused", root.Paused ? 1 : 0), ("$state", root.State),
            ("$session", root.OpenSession?.ToString("D")), ("$full", root.NeedsFull ? 1 : 0), ("$added", Time(root.AddedAt)),
            ("$synced", root.LastSyncAt is { } s ? Time(s) : null), ("$error", root.LastError));
    }

    /// <summary>Forgets a folder and everything known about its files.</summary>
    public void RemoveRoot(Guid rootId)
    {
        using var scope = Begin();
        Execute("DELETE FROM files WHERE root_id = $r", ("$r", rootId.ToString("D")));
        Execute("DELETE FROM roots WHERE root_id = $r", ("$r", rootId.ToString("D")));
        scope.Commit();
    }

    /// <summary>
    /// Marks a folder as waiting for the server, only when it still exists, is not paused and was not taken over or found missing (a targeted
    /// update: a pause or removal by another command meanwhile is never undone).
    /// </summary>
    public void MarkWaiting(Guid rootId)
    {
        Execute($"UPDATE roots SET state = $w WHERE root_id = $r AND paused = 0 AND state NOT IN ('{AgentRootStates.TakenOver}', '{AgentRootStates.Missing}')",
            ("$w", AgentRootStates.Waiting), ("$r", rootId.ToString("D")));
    }

    private static AgentRoot ReadRoot(SqliteDataReader reader) => new()
    {
        RootId = Guid.Parse(reader.GetString(reader.GetOrdinal("root_id"))),
        LocalPath = reader.GetString(reader.GetOrdinal("local_path")),
        SourceId = Guid.Parse(reader.GetString(reader.GetOrdinal("source_id"))),
        ProjectId = reader.GetString(reader.GetOrdinal("project_id")),
        DisplayName = reader.GetString(reader.GetOrdinal("display_name")),
        Kind = (SourceKind)reader.GetInt32(reader.GetOrdinal("kind")),
        Generation = reader.GetInt64(reader.GetOrdinal("generation")),
        Paused = reader.GetInt32(reader.GetOrdinal("paused")) != 0,
        State = reader.GetString(reader.GetOrdinal("state")),
        OpenSession = reader.IsDBNull(reader.GetOrdinal("open_session")) ? null : Guid.Parse(reader.GetString(reader.GetOrdinal("open_session"))),
        NeedsFull = reader.GetInt32(reader.GetOrdinal("needs_full")) != 0,
        AddedAt = ParseTime(reader.GetString(reader.GetOrdinal("added_at"))),
        LastSyncAt = reader.IsDBNull(reader.GetOrdinal("last_sync_at")) ? null : ParseTime(reader.GetString(reader.GetOrdinal("last_sync_at"))),
        LastError = reader.IsDBNull(reader.GetOrdinal("last_error")) ? null : reader.GetString(reader.GetOrdinal("last_error")),
    };

    // ---- Files -----------------------------------------------------------------------------------------------------------------------

    /// <summary>Everything known about the files of a folder, by manifest path (ordinal).</summary>
    public Dictionary<string, AgentFileState> LoadFiles(Guid rootId)
    {
        using var command = Command("SELECT path, disk_path, size, mtime, hash, skip_reason, synced_hash, present, secret_mode FROM files WHERE root_id = $r",
            ("$r", rootId.ToString("D")));
        using var reader = command.ExecuteReader();
        var files = new Dictionary<string, AgentFileState>(StringComparer.Ordinal);
        while (reader.Read())
        {
            var state = new AgentFileState(reader.GetString(0), reader.GetString(1), reader.GetInt64(2), reader.GetInt64(3),
                reader.IsDBNull(4) ? null : reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6), reader.GetInt32(7) != 0, reader.IsDBNull(8) ? null : reader.GetString(8));
            files[state.Path] = state;
        }
        return files;
    }

    /// <summary>
    /// Records a scan: the scanned files become present with their size, time, hash and skip reason (the server's hash is kept); files the
    /// scan did not find are marked absent, and forgotten when the server does not have them either. False (nothing recorded) when the folder
    /// was removed meanwhile.
    /// </summary>
    public bool RecordScan(Guid rootId, IEnumerable<AgentFileState> scanned)
    {
        var root = rootId.ToString("D");
        using var scope = Begin();
        using (var exists = Command("SELECT 1 FROM roots WHERE root_id = $r", ("$r", root)))
            if (exists.ExecuteScalar() is null) return false;
        Execute("UPDATE files SET present = 0 WHERE root_id = $r", ("$r", root));
        using (var upsert = Command("""
            INSERT INTO files(root_id, path, disk_path, size, mtime, hash, skip_reason, synced_hash, present, secret_mode)
            VALUES($r, $p, $d, $s, $m, $h, $k, NULL, 1, $x)
            ON CONFLICT(root_id, path) DO UPDATE SET disk_path = excluded.disk_path, size = excluded.size, mtime = excluded.mtime,
                hash = excluded.hash, skip_reason = excluded.skip_reason, present = 1, secret_mode = excluded.secret_mode
            """))
        {
            var p = upsert.Parameters;
            p.AddWithValue("$r", root);
            var path = p.Add("$p", SqliteType.Text);
            var disk = p.Add("$d", SqliteType.Text);
            var size = p.Add("$s", SqliteType.Integer);
            var mtime = p.Add("$m", SqliteType.Integer);
            var hash = p.Add("$h", SqliteType.Text);
            var reason = p.Add("$k", SqliteType.Text);
            var mode = p.Add("$x", SqliteType.Text);
            foreach (var file in scanned)
            {
                path.Value = file.Path;
                disk.Value = file.DiskPath;
                size.Value = file.Size;
                mtime.Value = file.ModifiedTicks;
                hash.Value = (object?)file.Hash ?? DBNull.Value;
                reason.Value = (object?)file.SkipReason ?? DBNull.Value;
                mode.Value = (object?)file.SecretMode ?? DBNull.Value;
                upsert.ExecuteNonQuery();
            }
        }
        Execute("DELETE FROM files WHERE root_id = $r AND present = 0 AND synced_hash IS NULL", ("$r", root));
        scope.Commit();
        return true;
    }

    /// <summary>Records the manifest the server committed (path → hash): exactly these paths are on the server now.</summary>
    public void RecordCommitted(Guid rootId, IReadOnlyDictionary<string, string> manifest)
    {
        var root = rootId.ToString("D");
        using var scope = Begin();
        Execute("UPDATE files SET synced_hash = NULL WHERE root_id = $r", ("$r", root));
        using (var update = Command("UPDATE files SET synced_hash = $h WHERE root_id = $r AND path = $p"))
        {
            update.Parameters.AddWithValue("$r", root);
            var path = update.Parameters.Add("$p", SqliteType.Text);
            var hash = update.Parameters.Add("$h", SqliteType.Text);
            foreach (var (p, h) in manifest)
            {
                path.Value = p;
                hash.Value = h;
                update.ExecuteNonQuery();
            }
        }
        Execute("DELETE FROM files WHERE root_id = $r AND present = 0 AND synced_hash IS NULL", ("$r", root));
        scope.Commit();
    }

    /// <summary>Marks a server rejection on a file (it stays skipped until it changes).</summary>
    public void MarkRejected(Guid rootId, string path, string reason) =>
        Execute("UPDATE files SET skip_reason = $k WHERE root_id = $r AND path = $p",
            ("$r", rootId.ToString("D")), ("$p", path), ("$k", AgentSkipReasons.RejectedPrefix + reason));

    /// <summary>The file counts of a folder: on the server, waiting to be synced, and skipped by reason.</summary>
    public AgentRootCounts Counts(Guid rootId)
    {
        var files = LoadFiles(rootId).Values;
        var synced = files.Count(f => f.SyncedHash is not null);
        var pending = files.Count(f => f.Present && f.SkipReason is null && f.Hash is not null && f.Hash != f.SyncedHash)
                      + files.Count(f => f.SyncedHash is not null && (!f.Present || f.SkipReason is not null));
        var skipped = files.Where(f => f.Present && f.SkipReason is not null)
            .GroupBy(f => f.SkipReason!.StartsWith(AgentSkipReasons.RejectedPrefix, StringComparison.Ordinal) ? "rejected" : f.SkipReason!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        return new AgentRootCounts(synced, pending, skipped);
    }

    // ---- Resumable uploads -----------------------------------------------------------------------------------------------------------

    public Guid? FindUpload(string hash)
    {
        using var command = Command("SELECT upload_id FROM uploads WHERE hash = $h", ("$h", hash));
        return command.ExecuteScalar() is string id && Guid.TryParse(id, out var guid) ? guid : null;
    }

    public void SaveUpload(string hash, Guid uploadId) =>
        Execute("INSERT INTO uploads(hash, upload_id, created_at) VALUES($h, $u, $t) ON CONFLICT(hash) DO UPDATE SET upload_id = excluded.upload_id",
            ("$h", hash), ("$u", uploadId.ToString("D")), ("$t", Time(DateTimeOffset.UtcNow)));

    public void RemoveUpload(string hash) => Execute("DELETE FROM uploads WHERE hash = $h", ("$h", hash));

    // ---- Helpers ---------------------------------------------------------------------------------------------------------------------

    private SqliteCommand Command(string sql, params (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    private void Execute(string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(sql, parameters);
        command.ExecuteNonQuery();
    }

    private TransactionScope Begin()
    {
        transaction = connection.BeginTransaction();
        return new TransactionScope(this);
    }

    private sealed class TransactionScope(AgentStateDb db) : IDisposable
    {
        public void Commit() => db.transaction?.Commit();

        public void Dispose()
        {
            db.transaction?.Dispose();
            db.transaction = null;
        }
    }

    private static string Time(DateTimeOffset time) => time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseTime(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    public void Dispose() => connection.Dispose();
}

/// <summary>File counts of a folder (<see cref="AgentStateDb.Counts"/>).</summary>
public sealed record AgentRootCounts(int Synced, int Pending, IReadOnlyDictionary<string, int> Skipped);
