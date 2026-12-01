// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ContextIndex.Infrastructure.Updates.Install;

/// <summary>The state of an in-app installation across the restart (stored as text so that older and newer versions read it).</summary>
public static class InstallStates
{
    /// <summary>The new version is extracted, verified and test-started next to the installation; nothing was replaced yet.</summary>
    public const string Prepared = "prepared";
    /// <summary>A restart was requested: the server stops and the files are replaced.</summary>
    public const string Applying = "applying";
    /// <summary>The files were replaced; the new version has not confirmed its start yet.</summary>
    public const string Swapped = "swapped";
    /// <summary>The new version started and serves requests.</summary>
    public const string Installed = "installed";
    /// <summary>The new version did not start; the previous version was put back (and its database backup restored when needed).</summary>
    public const string RolledBack = "rolled-back";
    /// <summary>The installation stopped with a reason; see <see cref="InstallJournal.Error"/>.</summary>
    public const string Failed = "failed";
    /// <summary>An administrator discarded the prepared version before the restart.</summary>
    public const string Cancelled = "cancelled";

    public static bool IsOpen(string state) => state is Prepared or Applying or Swapped;
}

/// <summary>
/// The journal of the last in-app installation, <c>&lt;updates&gt;/install.json</c> in the data directory: written by the version that
/// prepares the update and by the version that starts afterwards (either one), so it is versioned and read tolerantly. It records who
/// asked for what (audit facts), where the folders are, and the outcome.
/// </summary>
public sealed record InstallJournal
{
    public const int CurrentFormat = 1;
    public int FormatVersion { get; init; } = CurrentFormat;
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string State { get; init; } = InstallStates.Prepared;
    public string FromVersion { get; init; } = "";
    public string ToVersion { get; init; } = "";
    public string RuntimeIdentifier { get; init; } = "";
    public string Strategy { get; init; } = InstallStrategies.Swap;
    /// <summary>The installation folder that is started (its name stays; for <see cref="InstallStrategies.Link"/> the folder the link points at).</summary>
    public string InstallRoot { get; init; } = "";
    /// <summary>The new version's folder before it replaces the installation.</summary>
    public string StagedRoot { get; init; } = "";
    /// <summary>Where the previous version is kept for the rollback.</summary>
    public string PreviousRoot { get; init; } = "";
    /// <summary><see cref="InstallStrategies.Link"/>: the symbolic link that is switched.</summary>
    public string? LinkPath { get; init; }
    public string? Archive { get; init; }
    public string? ArchiveSha256 { get; init; }
    public string RequestedBy { get; init; } = "";
    public string? RequestedById { get; init; }
    public DateTimeOffset PreparedAt { get; init; }
    public string? RestartRequestedBy { get; init; }
    public string? RestartRequestedById { get; init; }
    public DateTimeOffset? RestartRequestedAt { get; init; }
    public DateTimeOffset? SwappedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; init; }
    /// <summary>English reason of a failure or rollback.</summary>
    public string? Error { get; init; }
    /// <summary>The administrator confirmed a current backup of the PostgreSQL databases (AutomaticUpgrade=Safe).</summary>
    public bool PostgresBackupConfirmed { get; init; }
    /// <summary>The new version upgraded the management database before it failed.</summary>
    public bool DatabaseUpgraded { get; init; }
    /// <summary>The verified pre-upgrade backup the new version made (SQLite), restored by a rollback.</summary>
    public string? DatabaseBackup { get; init; }
    /// <summary>The backup folder that was restored after the rollback.</summary>
    public string? RestoredBackup { get; init; }
    /// <summary>Local configuration files that were carried over into the new version (web/appsettings*.json).</summary>
    public IReadOnlyList<string> CarriedOver { get; init; } = [];
    /// <summary>The outcome was audited and announced (by the version that started after the restart).</summary>
    public bool Reported { get; init; }
}

/// <summary>Reads and writes the journal atomically (temporary file, then a rename over the old one).</summary>
public sealed class InstallJournalStore(string directory)
{
    public const string FileName = "install.json";
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public string Path => System.IO.Path.Combine(directory, FileName);

    public InstallJournal? Read()
    {
        try
        {
            if (!File.Exists(Path)) return null;
            var journal = JsonSerializer.Deserialize<InstallJournal>(File.ReadAllText(Path), Json);
            return journal is { FormatVersion: >= 1 } && !string.IsNullOrEmpty(journal.ToVersion) ? journal : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Write(InstallJournal journal)
    {
        Directory.CreateDirectory(directory);
        WriteText(Path, JsonSerializer.Serialize(journal, Json));
    }

    public void Delete()
    {
        if (File.Exists(Path)) File.Delete(Path);
    }

    /// <summary>
    /// Sets a few fields of a journal written by another version, keeping every other field (the rollback of a new version that may not
    /// know all fields of the old one). False when the file is missing or unreadable.
    /// </summary>
    public static bool Patch(string path, IReadOnlyDictionary<string, JsonNode?> fields)
    {
        try
        {
            if (!File.Exists(path) || JsonNode.Parse(File.ReadAllText(path)) is not JsonObject node) return false;
            foreach (var (name, value) in fields) node[name] = value?.DeepClone();
            WriteText(path, node.ToJsonString(Json));
            return true;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static void WriteText(string path, string text)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        File.WriteAllText(temporary, text);
        File.Move(temporary, path, overwrite: true);
    }
}
