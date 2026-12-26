// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Settings;

namespace ContextIndex.Infrastructure.Configuration;

/// <summary>
/// Resolves and creates application-owned directories. Outside Windows the data directory and the key ring directory are owner-only
/// (mode 0700, as the installation backups): they hold the database, the Data Protection key ring (stored unencrypted on Linux and macOS
/// without a certificate) and the OAuth signing keys, which the process umask would otherwise leave readable for other local users.
/// </summary>
public sealed class DataPaths : IDataPaths
{
    public DataPaths(string? configuredDirectory)
    {
        DataDirectory = Resolve(configuredDirectory);
        ModelsDirectory = Path.Combine(DataDirectory, "models");
        GitMirrorsDirectory = Path.Combine(DataDirectory, "git-mirrors");
        PluginsDirectory = Path.Combine(DataDirectory, "plugins");
        KeysDirectory = Path.Combine(DataDirectory, "keys");
        ReportsDirectory = Path.Combine(DataDirectory, "reports");
        foreach (var dir in new[] { DataDirectory, ModelsDirectory, GitMirrorsDirectory, PluginsDirectory, KeysDirectory })
            Directory.CreateDirectory(dir);
        RestrictToOwner(DataDirectory);
        RestrictToOwner(KeysDirectory);
    }

    /// <summary>Owner-only access (rwx------) outside Windows; a directory the process cannot change (not its owner) is left as it is.</summary>
    internal static void RestrictToOwner(string directory)
    {
        if (OperatingSystem.IsWindows()) return;
        try
        {
            const UnixFileMode ownerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            if (File.GetUnixFileMode(directory) != ownerOnly) File.SetUnixFileMode(directory, ownerOnly);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not the owner (for example a mounted volume): the operator's permissions apply.
        }
    }

    public string DataDirectory { get; }
    public string ModelsDirectory { get; }
    public string GitMirrorsDirectory { get; }
    public string PluginsDirectory { get; }
    public string KeysDirectory { get; }
    public string ReportsDirectory { get; }
    public string SqliteDatabaseFile => Path.Combine(DataDirectory, "contextindex.db");
    public string DatabaseBootstrapFile => Path.Combine(DataDirectory, "database.json");
    /// <summary>Default directory of the managed SQLite project databases.</summary>
    public string ProjectDatabasesDirectory => Path.Combine(DataDirectory, "projects");
    /// <summary>Trusted root certificates that database connector profiles may reference (by file name only).</summary>
    public string CertificatesDirectory => Path.Combine(DataDirectory, "certificates");

    /// <summary>The full data directory for a configured value (none: the default), without creating it.</summary>
    public static string Resolve(string? configuredDirectory) => Path.GetFullPath(string.IsNullOrWhiteSpace(configuredDirectory)
        ? DefaultDataDirectory()
        : Environment.ExpandEnvironmentVariables(configuredDirectory));

    public static string DefaultDataDirectory()
    {
        var env = Environment.GetEnvironmentVariable("CONTEXTINDEX_DATA");
        if (!string.IsNullOrWhiteSpace(env)) return env;
        if (OperatingSystem.IsWindows())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ContextIndex");
        if (OperatingSystem.IsMacOS())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "ContextIndex");
        var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        return Path.Combine(string.IsNullOrWhiteSpace(xdg)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share") : xdg, "contextindex");
    }
}
