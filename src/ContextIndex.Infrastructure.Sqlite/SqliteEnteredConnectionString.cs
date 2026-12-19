// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Data.Common;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace ContextIndex.Infrastructure.Sqlite;

/// <summary>
/// Checks a SQLite connection string an administrator entered for the management database (Administration → Database, its HTTP API
/// and CLI) and rebuilds it from the checked values, so the entered text never reaches SQLite or the file system as it is.
/// </summary>
/// <remarks>
/// Accepted: a file directly in the data directory (a plain name such as <c>contextindex.db</c>, or its full path) whose name has
/// letters, digits, <c>.</c>, <c>_</c> or <c>-</c> and ends in <c>.db</c>, <c>.sqlite</c> or <c>.sqlite3</c>, and is no symbolic
/// link or other reparse point; plus <c>Mode</c> (<c>ReadWriteCreate</c> or <c>ReadWrite</c>), <c>Cache</c> (<c>Default</c> or
/// <c>Private</c>), <c>Foreign Keys</c> and <c>Pooling</c>. Refused: every other keyword (<c>Password</c>, <c>Vfs</c>, timeouts,
/// unknown ones), in-memory and temporary databases, <c>file:</c> URIs, subfolders, <c>..</c>, other folders, UNC and device paths
/// and reserved device names. A database elsewhere stays possible through the configuration
/// (<c>ContextIndex__Database__ConnectionString</c>), which only the operator of the machine can set.
/// </remarks>
public static class SqliteEnteredConnectionString
{
    /// <summary>The characters a file name may have. The rebuilt name takes each character from here, not from the input.</summary>
    private const string FileNameAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._-";

    private const int MaxFileNameLength = 128;

    private static readonly string[] Extensions = [".db", ".sqlite", ".sqlite3"];

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static readonly HashSet<string> DataSourceKeywords = new(StringComparer.OrdinalIgnoreCase) { "Data Source", "DataSource", "Filename" };

    private static readonly HashSet<string> AllowedKeywords = new(DataSourceKeywords, StringComparer.OrdinalIgnoreCase)
    {
        "Mode", "Cache", "Foreign Keys", "Pooling",
    };

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Checks <paramref name="connectionString"/> against <paramref name="dataDirectory"/> (see the remarks).</summary>
    public static EnteredConnectionString Check(string connectionString, string dataDirectory)
    {
        DbConnectionStringBuilder raw;
        SqliteConnectionStringBuilder parsed;
        try
        {
            raw = new DbConnectionStringBuilder { ConnectionString = connectionString };
            parsed = new SqliteConnectionStringBuilder(connectionString);
        }
        catch (ArgumentException ex)
        {
            // Malformed (for example an unknown keyword or a value of the wrong type).
            return EnteredConnectionString.Refused(ServiceMessages.Format(ServiceMessages.DbConnectionStringInvalid, ex.Message));
        }

        var keywords = raw.Keys.Cast<string>().Select(k => string.Join(' ', k.Split(' ', StringSplitOptions.RemoveEmptyEntries))).ToList();
        if (keywords.Any(k => !AllowedKeywords.Contains(k))) return EnteredConnectionString.Refused(ServiceMessages.DbSqliteSettingRefused);
        if (!keywords.Any(DataSourceKeywords.Contains)) return EnteredConnectionString.Refused(ServiceMessages.DbSqliteFileRefused);

        var file = FileName(parsed.DataSource, dataDirectory);
        if (file is null) return EnteredConnectionString.Refused(ServiceMessages.DbSqliteFileRefused);

        var rebuilt = new SqliteConnectionStringBuilder { DataSource = file };
        if (keywords.Contains("Mode", StringComparer.OrdinalIgnoreCase))
        {
            switch (parsed.Mode)
            {
                case SqliteOpenMode.ReadWriteCreate: rebuilt.Mode = SqliteOpenMode.ReadWriteCreate; break;
                case SqliteOpenMode.ReadWrite: rebuilt.Mode = SqliteOpenMode.ReadWrite; break;
                default: return EnteredConnectionString.Refused(ServiceMessages.DbSqliteSettingRefused);
            }
        }
        if (keywords.Contains("Cache", StringComparer.OrdinalIgnoreCase))
        {
            switch (parsed.Cache)
            {
                case SqliteCacheMode.Default: rebuilt.Cache = SqliteCacheMode.Default; break;
                case SqliteCacheMode.Private: rebuilt.Cache = SqliteCacheMode.Private; break;
                default: return EnteredConnectionString.Refused(ServiceMessages.DbSqliteSettingRefused);
            }
        }
        if (keywords.Contains("Foreign Keys", StringComparer.OrdinalIgnoreCase))
            rebuilt.ForeignKeys = parsed.ForeignKeys switch { true => true, false => false, null => null };
        // Pooling is on by default: only switching it off is written.
        if (keywords.Contains("Pooling", StringComparer.OrdinalIgnoreCase) && !parsed.Pooling) rebuilt.Pooling = false;
        return EnteredConnectionString.Accepted(rebuilt.ToString());
    }

    /// <summary>
    /// The full path of the database file when <paramref name="source"/> names a plain file directly in
    /// <paramref name="dataDirectory"/>; otherwise null. The returned name is rebuilt from <see cref="FileNameAlphabet"/>.
    /// </summary>
    private static string? FileName(string? source, string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(source) || source.Contains('\0', StringComparison.Ordinal)) return null;
        // In-memory and temporary databases, and URI file names with their own parameters (mode, vfs, cache, immutable, ...).
        if (source.StartsWith(':') || source.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) return null;

        var directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory));
        string full;
        try
        {
            // A plain name is a file in the data directory; a path must lead there (.. and other folders are resolved first).
            full = Path.GetFullPath(source, directory);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
        // UNC, device (\\?\, \\.\) and other folders: the folder of the file must be the data directory itself.
        if (!string.Equals(Path.GetDirectoryName(full), directory, PathComparison)) return null;

        var name = Path.GetFileName(full);
        if (name.Length is 0 or > MaxFileNameLength || !char.IsAsciiLetterOrDigit(name[0])) return null;
        if (!Extensions.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase))) return null;
        if (ReservedDeviceNames.Contains(name.Split('.')[0])) return null;

        var safe = new char[name.Length];
        for (var i = 0; i < name.Length; i++)
        {
            var index = FileNameAlphabet.IndexOf(name[i], StringComparison.Ordinal);
            if (index < 0) return null;
            safe[i] = FileNameAlphabet[index];
        }
        var path = Path.Join(directory, new string(safe));

        // A symbolic link, junction or other reparse point could lead out of the data directory.
        var info = new FileInfo(path);
        var exists = info.Exists || Directory.Exists(path);
        return exists && (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0) ? null : path;
    }
}
