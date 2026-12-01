// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Persistence;

/// <summary>A file of a backup: path relative to the backup directory ('/'-separated), SHA-256 and size.</summary>
public sealed record BackupFile(string Path, string Sha256, long SizeBytes);

/// <summary>
/// <c>manifest.json</c> of a backup directory. It records what was copied and what was NOT (server databases), so nobody can
/// mistake a backup without the PostgreSQL data for a complete one.
/// </summary>
public sealed record BackupManifest
{
    public int FormatVersion { get; init; } = 1;
    public DateTimeOffset CreatedAt { get; init; }
    public string ProductVersion { get; init; } = "";
    public string Reason { get; init; } = "";
    public string Provider { get; init; } = "";
    /// <summary>True when the management database itself is part of the backup (SQLite).</summary>
    public bool IncludesManagementDatabase { get; init; }
    public IReadOnlyList<string> AppliedMigrations { get; init; } = [];
    public IReadOnlyList<BackupFile> Files { get; init; } = [];
    public IReadOnlyList<string> Notes { get; init; } = [];
}

public sealed record BackupResult(string Directory, BackupManifest Manifest);

/// <summary>
/// Consistent, verified backups of an installation: the SQLite management database (VACUUM INTO, then integrity check and
/// migration history compared with the source), optionally the SQLite project databases, the Data Protection key ring
/// (<c>keys/</c>, needed to decrypt <c>database.json</c>, connector passwords and OAuth keys) and <c>database.json</c>. A backup is
/// written to <c>&lt;name&gt;.partial</c> and renamed only after verification, so an interrupted backup is never mistaken for a
/// complete one. Backups contain secrets (the key ring): they stay inside the data directory by default (owner-only permissions on
/// Unix) and are never part of diagnostics packages. PostgreSQL databases are never copied - the manifest says so.
/// </summary>
public sealed class InstallationBackupService(DataPaths paths, EffectiveDatabase database, IReadOnlyList<IDatabaseProviderModule> providers,
    ContextIndexOptions options, ILogger<InstallationBackupService> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public const string ManifestFileName = "manifest.json";

    public string BackupRoot => string.IsNullOrWhiteSpace(options.Database.Migrations.BackupDirectory)
        ? Path.Combine(paths.DataDirectory, "backups")
        : Path.GetFullPath(Environment.ExpandEnvironmentVariables(options.Database.Migrations.BackupDirectory));

    private IDatabaseProviderModule Module => DatabaseBootstrap.Module(providers, database.Provider);

    /// <summary>True when the management database can be copied by ContextIndex (SQLite file).</summary>
    public bool CanBackUpManagementDatabase => Module.CanBackUpDatabase && Module.DatabaseFile(database.ConnectionString) is not null;

    /// <summary>Creates and verifies a backup. <paramref name="projectDatabaseFiles"/> are SQLite project databases to include.</summary>
    public async Task<BackupResult> CreateAsync(string reason, IReadOnlyList<string> appliedMigrations, IReadOnlyList<string> projectDatabaseFiles,
        CancellationToken cancellationToken)
    {
        var module = Module;
        var managementFile = module.DatabaseFile(database.ConnectionString);
        var includeManagement = module.CanBackUpDatabase && managementFile is not null && File.Exists(managementFile);
        Directory.CreateDirectory(BackupRoot);
        RestrictToOwner(BackupRoot);
        EnsureFreeSpace(includeManagement ? managementFile : null, projectDatabaseFiles);

        var name = $"{DateTimeOffset.UtcNow:yyyyMMdd'T'HHmmss'Z'}-{Sanitize(reason)}";
        var final = Path.Combine(BackupRoot, name);
        for (var i = 2; Directory.Exists(final) || Directory.Exists(final + ".partial"); i++) final = Path.Combine(BackupRoot, $"{name}-{i}");
        var partial = final + ".partial";
        Directory.CreateDirectory(partial);
        RestrictToOwner(partial);
        var backupStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        var notes = new List<string>();
        try
        {
            if (includeManagement)
            {
                var target = Path.Combine(partial, "management", Path.GetFileName(managementFile!));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await module.BackUpDatabaseAsync(database.ConnectionString, target, cancellationToken);
                var recorded = await module.VerifyBackupAsync(target, cancellationToken);
                if (!recorded.SequenceEqual(appliedMigrations, StringComparer.Ordinal))
                    throw new InvalidDataException("The backup copy does not contain the same migration history as the database.");
            }
            else
            {
                notes.Add(database.Provider == DatabaseProvider.PostgreSql
                    ? "The PostgreSQL management database and PostgreSQL project databases are NOT included. Back them up with pg_dump."
                    : "The management database is not a file and was not copied.");
            }
            foreach (var file in projectDatabaseFiles.Where(File.Exists))
            {
                var target = Path.Combine(partial, "projects", Path.GetFileName(file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var sqlite = DatabaseBootstrap.Module(providers, DatabaseProvider.Sqlite);
                await sqlite.BackUpDatabaseAsync(ProjectConnection(file), target, cancellationToken);
                await sqlite.VerifyBackupAsync(target, cancellationToken);
            }
            if (Directory.Exists(paths.KeysDirectory))
                CopyDirectory(paths.KeysDirectory, Path.Combine(partial, "keys"));
            else
                notes.Add("No key ring (keys/) existed.");
            if (File.Exists(paths.DatabaseBootstrapFile))
                File.Copy(paths.DatabaseBootstrapFile, Path.Combine(partial, Path.GetFileName(paths.DatabaseBootstrapFile)));

            var manifest = new BackupManifest
            {
                CreatedAt = DateTimeOffset.UtcNow, ProductVersion = ProductInfo.Current.Version, Reason = reason, Provider = database.Provider.ToString(),
                IncludesManagementDatabase = includeManagement, AppliedMigrations = appliedMigrations, Files = HashFiles(partial), Notes = notes,
            };
            await File.WriteAllTextAsync(Path.Combine(partial, ManifestFileName), JsonSerializer.Serialize(manifest, Json), cancellationToken);
            Directory.Move(partial, final);
            logger.LogInformation("Backup {Directory} created and verified ({Files} files)", final, manifest.Files.Count);
            ContextIndex.Core.Diagnostics.ProductMetrics.Backup(true, System.Diagnostics.Stopwatch.GetElapsedTime(backupStarted).TotalSeconds);
            return new BackupResult(final, manifest);
        }
        catch
        {
            TryDelete(partial);
            ContextIndex.Core.Diagnostics.ProductMetrics.Backup(false, System.Diagnostics.Stopwatch.GetElapsedTime(backupStarted).TotalSeconds);
            throw;
        }
    }

    /// <summary>Re-checks a backup: every file against the manifest hash, SQLite copies with an integrity check.</summary>
    public async Task<BackupManifest> VerifyAsync(string directory, CancellationToken cancellationToken)
    {
        var manifestFile = Path.Combine(directory, ManifestFileName);
        if (!File.Exists(manifestFile)) throw new InvalidDataException($"{directory} is not a ContextIndex backup (no {ManifestFileName}).");
        var manifest = JsonSerializer.Deserialize<BackupManifest>(await File.ReadAllTextAsync(manifestFile, cancellationToken), Json)
                       ?? throw new InvalidDataException("The backup manifest is empty.");
        var actual = HashFiles(directory).ToDictionary(f => f.Path, StringComparer.Ordinal);
        foreach (var file in manifest.Files)
        {
            if (!actual.TryGetValue(file.Path, out var found)) throw new InvalidDataException($"The backup is incomplete: {file.Path} is missing.");
            if (!string.Equals(found.Sha256, file.Sha256, StringComparison.Ordinal)) throw new InvalidDataException($"{file.Path} was modified after the backup was made.");
        }
        var sqlite = providers.FirstOrDefault(p => p.Provider == DatabaseProvider.Sqlite);
        foreach (var file in manifest.Files.Where(f => f.Path.EndsWith(".db", StringComparison.OrdinalIgnoreCase)))
        {
            if (sqlite is null) break;
            var migrations = await sqlite.VerifyBackupAsync(Path.Combine(directory, file.Path.Replace('/', Path.DirectorySeparatorChar)), cancellationToken);
            if (file.Path.StartsWith("management/", StringComparison.Ordinal) && !migrations.SequenceEqual(manifest.AppliedMigrations, StringComparer.Ordinal))
                throw new InvalidDataException("The management database copy does not match the migration history recorded in the manifest.");
        }
        return manifest;
    }

    private static string ProjectConnection(string file) => $"Data Source={file}";

    private void EnsureFreeSpace(string? managementFile, IReadOnlyList<string> projectFiles)
    {
        long needed = 0;
        foreach (var file in projectFiles.Append(managementFile).OfType<string>().Where(File.Exists)) needed += new FileInfo(file).Length;
        if (Directory.Exists(paths.KeysDirectory))
            needed += new DirectoryInfo(paths.KeysDirectory).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
        needed = needed + needed / 10 + 16 * 1024 * 1024;
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(BackupRoot)!);
            if (drive.IsReady && drive.AvailableFreeSpace < needed)
                throw new IOException($"Not enough free disk space for the backup in {BackupRoot}: {needed / (1024 * 1024)} MB needed, " +
                                      $"{drive.AvailableFreeSpace / (1024 * 1024)} MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.");
        }
        catch (ArgumentException)
        {
            // Unknown drive (e.g. some network paths): the copy itself reports a full disk.
        }
    }

    private static IReadOnlyList<BackupFile> HashFiles(string directory) =>
        Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Select(f => (Full: f, Relative: Path.GetRelativePath(directory, f).Replace('\\', '/')))
            .Where(f => !string.Equals(f.Relative, ManifestFileName, StringComparison.Ordinal))
            .Select(f =>
            {
                using var stream = File.OpenRead(f.Full);
                return new BackupFile(f.Relative, Convert.ToHexStringLower(SHA256.HashData(stream)), stream.Length);
            })
            .OrderBy(f => f.Path, StringComparer.Ordinal)
            .ToList();

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }

    private static void RestrictToOwner(string directory)
    {
        if (OperatingSystem.IsWindows()) return;
        try
        {
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort; the data directory itself should already be restricted to the service account.
        }
    }

    private static string Sanitize(string reason)
    {
        var text = new string(reason.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        return text.Length == 0 ? "backup" : text.Length > 40 ? text[..40] : text;
    }

    private void TryDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not remove the incomplete backup {Directory}", directory);
        }
    }
}
