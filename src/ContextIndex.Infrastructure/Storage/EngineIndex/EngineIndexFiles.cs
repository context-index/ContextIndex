// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;

namespace ContextIndex.Infrastructure.Storage.EngineIndex;

/// <summary>
/// The files of the engine search indexes of a SQLite project database: <c>alpha-3f2a9c1b.engine-0a1b2c3d.db</c> beside
/// <c>alpha-3f2a9c1b.db</c>. They are derived data: a backup leaves them out, and they go with their project database.
/// </summary>
public static partial class EngineIndexFiles
{
    private const string Extension = ".db";
    private const string Infix = ".engine-";

    [GeneratedRegex(@"^(?<base>.+)\.engine-(?<build>[0-9a-f]{8})\.db$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    /// <summary>Whether a file name is one of these files (not a project database).</summary>
    public static bool IsEngineFile(string path) => Pattern().IsMatch(Path.GetFileName(path));

    /// <summary>The file of a build.</summary>
    public static string FileOf(string databaseFile, string build)
    {
        var full = Path.GetFullPath(databaseFile);
        var directory = Path.GetDirectoryName(full) ?? throw new ArgumentException("The database file has no folder.", nameof(databaseFile));
        return Path.Combine(directory, BaseName(full) + Infix + EngineIndexBuild.Require(build) + Extension);
    }

    private static string BaseName(string databaseFile)
    {
        var name = Path.GetFileName(databaseFile);
        return name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? name[..^Extension.Length] : name;
    }

    /// <summary>The builds with a file beside the database.</summary>
    public static IReadOnlyList<string> Builds(string databaseFile)
    {
        var full = Path.GetFullPath(databaseFile);
        return Find(Path.GetDirectoryName(full)).Where(f => string.Equals(f.Base, BaseName(full), SqliteDatabaseFiles.PathComparison)).Select(f => f.Build).ToList();
    }

    /// <summary>Deletes a build with its companion files. False when a file is still in use.</summary>
    public static async Task<bool> DeleteAsync(string databaseFile, string build, CancellationToken cancellationToken)
    {
        var file = FileOf(databaseFile, build);
        for (var attempt = 0; ; attempt++)
        {
            if (TryDelete(file)) return true;
            if (attempt >= SqliteDatabaseFiles.RetryDelays.Count) return false;
            await Task.Delay(SqliteDatabaseFiles.RetryDelays[attempt], cancellationToken);
        }
    }

    /// <summary>Deletes every index of a database that was deleted itself. Files in use stay for <see cref="DeleteOrphans"/>.</summary>
    public static async Task DeleteAllAsync(string databaseFile)
    {
        foreach (var build in Builds(databaseFile)) await DeleteAsync(databaseFile, build, CancellationToken.None);
    }

    /// <summary>Deletes the indexes whose project database no longer exists (at the start of the server). Returns how many went.</summary>
    public static int DeleteOrphans(string directory)
    {
        var removed = 0;
        foreach (var (name, build) in Find(directory))
        {
            var database = Path.Combine(directory, name + Extension);
            if (File.Exists(database) || !DatabaseNames.SqlitePattern.IsMatch(name + Extension)) continue;
            if (TryDelete(FileOf(database, build))) removed++;
        }
        return removed;
    }

    private static List<(string Base, string Build)> Find(string? directory)
    {
        if (directory is null || !Directory.Exists(directory)) return [];
        return new DirectoryInfo(directory).EnumerateFiles("*" + Infix + "*" + Extension)
            .Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .Select(f => Pattern().Match(f.Name)).Where(m => m.Success)
            .Select(m => (m.Groups["base"].Value, EngineIndexBuild.Require(m.Groups["build"].Value))).ToList();
    }

    private static bool TryDelete(string file)
    {
        foreach (var path in SqliteDatabaseFiles.Files(file))
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
        return SqliteDatabaseFiles.Existing(file).Count == 0;
    }
}
