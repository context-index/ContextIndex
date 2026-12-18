// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Infrastructure.Storage;

/// <summary>
/// Decrypted connector settings. Lives only in server memory for the duration of an operation; never serialized into
/// responses, logs or telemetry (<see cref="ToString"/> is redacted).
/// </summary>
public sealed record ConnectorSettings
{
    public required string Host { get; init; }
    public int Port { get; init; } = 5432;
    public required string Username { get; init; }
    public required string Password { get; init; }
    public string? RuntimeUsername { get; init; }
    public string? RuntimePassword { get; init; }
    public string SslMode { get; init; } = ConnectorSslModes.Prefer;
    public string CertificateValidation { get; init; } = ConnectorCertificateValidation.Full;
    /// <summary>Absolute path of the trusted root certificate (resolved from the certificates directory), or null.</summary>
    public string? RootCertificatePath { get; init; }
    public int ConnectTimeoutSeconds { get; init; } = 15;
    public int CommandTimeoutSeconds { get; init; } = 120;
    public string MaintenanceDatabase { get; init; } = "postgres";

    public bool HasRuntimeRole => !string.IsNullOrWhiteSpace(RuntimeUsername);

    /// <summary>
    /// <c>user@host:port (ssl=…, validation=…)</c> for logs and audit entries, without the passwords. Every part is rebuilt from fixed
    /// characters and the known option values (any other character becomes <c>?</c>), so nothing of the settings reaches a log as it
    /// was entered.
    /// </summary>
    public override string ToString() =>
        $"{LogName(Username)}@{LogServer(Host, Port)} " +
        $"(ssl={Known(SslMode, ConnectorSslModes.All)}, validation={Known(CertificateValidation, ConnectorCertificateValidation.All)})";

    /// <summary>
    /// <c>host:port</c> for logs, rebuilt like <see cref="ToString"/> (any other character becomes <c>?</c>): only the characters a
    /// server name consists of reach a log, never other text that was entered with it.
    /// </summary>
    public static string LogServer(string? host, int port) =>
        $"{Printable(host, NameCharacters)}:{Printable(port.ToString(System.Globalization.CultureInfo.InvariantCulture), Digits)}";

    /// <summary>A role (user) name for logs, rebuilt like <see cref="ToString"/> (any other character becomes <c>?</c>).</summary>
    public static string LogName(string? name) => Printable(name, NameCharacters);

    private const string Digits = "0123456789";

    /// <summary>Characters of host names, IP addresses (also IPv6 in brackets) and role names.</summary>
    private const string NameCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz" + Digits + "._-@$:[]";

    private const int MaxPrintable = 253;

    /// <summary><paramref name="value"/> copied character by character from <paramref name="alphabet"/> (others become <c>?</c>), at most 253 characters.</summary>
    private static string Printable(string? value, string alphabet)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var text = new char[Math.Min(value.Length, MaxPrintable)];
        for (var i = 0; i < text.Length; i++)
        {
            var index = alphabet.IndexOf(value[i], StringComparison.Ordinal);
            text[i] = index < 0 ? '?' : alphabet[index];
        }
        return new string(text);
    }

    /// <summary>The known value equal to <paramref name="value"/> (taken from <paramref name="known"/>), or <c>?</c>.</summary>
    private static string Known(string? value, IReadOnlyList<string> known) =>
        known.FirstOrDefault(k => string.Equals(k, value, StringComparison.Ordinal)) ?? "?";
}

/// <summary>Outcome of one connection check.</summary>
public enum CheckStatus
{
    /// <summary>The capability was verified against the server.</summary>
    Verified,
    /// <summary>The server works, but the role lacks the permission.</summary>
    NotPermitted,
    /// <summary>Not tested (an earlier check failed, or the test requires an explicit authorization).</summary>
    Unknown,
    /// <summary>The check failed (unreachable, rejected, unsupported).</summary>
    Failed,
}

public static class ConnectorCheckIds
{
    public const string Connectivity = "connectivity";
    public const string Authentication = "authentication";
    public const string ServerVersion = "server-version";
    public const string Tls = "tls";
    public const string CreateDatabase = "create-database";
    public const string PgvectorAvailable = "pgvector-available";
    public const string PgvectorInstallable = "pgvector-installable";
    public const string SchemaPrivileges = "schema-privileges";
    public const string RuntimeRole = "runtime-role";
    public const string ProjectDatabases = "project-databases";
    public const string ProvisioningProbe = "provisioning-probe";

    public static readonly IReadOnlyList<string> All =
        [Connectivity, Authentication, ServerVersion, Tls, CreateDatabase, PgvectorAvailable, PgvectorInstallable, SchemaPrivileges, RuntimeRole,
         ProjectDatabases, ProvisioningProbe];
}

public sealed record ConnectorCheck(string Id, CheckStatus Status, string Message, string? Detail = null);

/// <summary>Result of a connection test. Contains no secrets and may be returned to administrators and stored.</summary>
public sealed record ConnectorTestReport
{
    public required IReadOnlyList<ConnectorCheck> Checks { get; init; }
    public string? ServerVersion { get; init; }
    public long ElapsedMs { get; init; }
    public DateTimeOffset TestedAt { get; init; } = DateTimeOffset.UtcNow;
    /// <summary>What ran the test (<see cref="ConnectorTestTriggers"/>); null for reports stored before it was recorded.</summary>
    public string? Trigger { get; init; }
    /// <summary>
    /// Read-only facts about the server for the pgvector setup guide (version, operating system, superuser, pgvector status);
    /// null when the server could not be signed in to, or for reports stored before they were recorded.
    /// </summary>
    public PostgresSetupFacts? SetupFacts { get; init; }

    /// <summary>
    /// The provisioning role was signed in and lacks CREATEDB (and superuser). Every project can get its own PostgreSQL database,
    /// so such a profile is never saved for first use, never the default for new projects and never used for provisioning.
    /// </summary>
    public bool LacksCreateDatabase => Status(ConnectorCheckIds.CreateDatabase) == CheckStatus.NotPermitted;

    /// <summary>Everything required to provision new project databases was verified.</summary>
    public bool CanProvision => Status(ConnectorCheckIds.Authentication) == CheckStatus.Verified
                                && Status(ConnectorCheckIds.CreateDatabase) == CheckStatus.Verified
                                && Status(ConnectorCheckIds.PgvectorAvailable) == CheckStatus.Verified
                                && Status(ConnectorCheckIds.PgvectorInstallable) is CheckStatus.Verified
                                && Status(ConnectorCheckIds.ServerVersion) == CheckStatus.Verified
                                && Status(ConnectorCheckIds.RuntimeRole) is not CheckStatus.Failed;

    public bool Reachable => Status(ConnectorCheckIds.Authentication) == CheckStatus.Verified;

    public CheckStatus Status(string id) => Checks.FirstOrDefault(c => c.Id == id)?.Status ?? CheckStatus.Unknown;

    /// <summary>Messages of the checks that block provisioning (for the SQLite fallback explanation).</summary>
    public IReadOnlyList<string> BlockingProblems() => Checks.Where(Blocks).Select(c => c.Message).ToList();

    /// <summary>
    /// The ids of the checks that block provisioning, for logs. They are taken from <see cref="ConnectorCheckIds.All"/> (in that order),
    /// so a log names the failed checks without their messages (those name roles and servers; administrators see them in the
    /// notification and on the connection page).
    /// </summary>
    public IReadOnlyList<string> BlockingCheckIds() =>
        ConnectorCheckIds.All.Where(id => Checks.Any(c => Blocks(c) && string.Equals(c.Id, id, StringComparison.Ordinal))).ToList();

    private static bool Blocks(ConnectorCheck check) =>
        check.Status is CheckStatus.Failed or CheckStatus.NotPermitted
        && check.Id is not ConnectorCheckIds.ProjectDatabases and not ConnectorCheckIds.ProvisioningProbe;
}

/// <summary>The operating systems of a PostgreSQL server, read from <c>version()</c> (<see cref="PostgresSetupFacts.OperatingSystem"/>).</summary>
public static class ServerOperatingSystems
{
    public const string Windows = "windows";
    public const string Linux = "linux";
    public const string MacOs = "macos";
    public const string FreeBsd = "freebsd";
    public const string Unknown = "unknown";
}

/// <summary>The pgvector state of a server (<see cref="PostgresSetupFacts.PgvectorStatus"/>).</summary>
public static class PgvectorStatuses
{
    /// <summary>The extension's files are not installed on the server (not in <c>pg_available_extensions</c>).</summary>
    public const string Missing = "missing";
    /// <summary>The extension can be created (<c>CREATE EXTENSION vector</c>) by a role that is allowed to.</summary>
    public const string Available = "available";
}

/// <summary>Why pgvector blocks new project databases (what the setup guide fixes).</summary>
public static class PgvectorIssues
{
    /// <summary>pgvector is not installed on the server: install the package, then enable it in template1.</summary>
    public const string Missing = "missing";
    /// <summary>pgvector is installed, but new databases cannot enable it (untrusted, not in template1, no superuser).</summary>
    public const string NotInstallable = "not-installable";
}

/// <summary>
/// What the pgvector setup guide needs to know about a PostgreSQL server: read with the tested role during a connection test,
/// without new privileges and without changing anything. Contains no secrets (host, port and role name are what the administrator
/// entered; never a password).
/// </summary>
public sealed partial record PostgresSetupFacts
{
    /// <summary>The server's major version (for example 18).</summary>
    public int MajorVersion { get; init; }
    /// <summary>The server version as reported by <c>server_version</c> (for example "18.1" or "16.4 (Debian 16.4-1.pgdg120+2)").</summary>
    public string Version { get; init; } = "";
    /// <summary>The full <c>version()</c> text (build platform and compiler).</summary>
    public string? VersionText { get; init; }
    /// <summary>The build platform from <c>version()</c> (for example "x86_64-windows" or "x86_64-pc-linux-gnu").</summary>
    public string? Platform { get; init; }
    /// <summary>The server's operating system (<see cref="ServerOperatingSystems"/>).</summary>
    public string OperatingSystem { get; init; } = ServerOperatingSystems.Unknown;
    /// <summary>The Linux or macOS package source recognised in <c>version()</c>: "debian", "rhel", "alpine", "homebrew" or null.</summary>
    public string? Distribution { get; init; }
    /// <summary>A managed service recognised by its server settings: "aws-rds", "azure" or "google-cloud-sql", or null.</summary>
    public string? ManagedService { get; init; }
    /// <summary>The tested role (<c>current_user</c>).</summary>
    public string? Role { get; init; }
    /// <summary>The tested role is a superuser (<c>pg_roles.rolsuper</c>).</summary>
    public bool Superuser { get; init; }
    /// <summary>The pgvector state (<see cref="PgvectorStatuses"/>).</summary>
    public string PgvectorStatus { get; init; } = PgvectorStatuses.Missing;
    /// <summary>The pgvector version the server offers (<c>pg_available_extensions.default_version</c>), or null when it is missing.</summary>
    public string? PgvectorVersion { get; init; }
    /// <summary>pgvector is a trusted extension on this server (database owners may create it); null when unknown.</summary>
    public bool? PgvectorTrusted { get; init; }
    /// <summary>pgvector is created in <c>template1</c>, so new databases inherit it; null when template1 could not be read.</summary>
    public bool? PgvectorInTemplate1 { get; init; }
    /// <summary>The server's host as entered (for the <c>psql</c> command of the guide).</summary>
    public string? Host { get; init; }
    /// <summary>The server's port.</summary>
    public int Port { get; init; }

    [System.Text.RegularExpressions.GeneratedRegex(@"\son\s(?<platform>[A-Za-z0-9_.\-]+)", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex PlatformPattern();

    /// <summary>
    /// The build platform, operating system and package source in a <c>version()</c> text, for example
    /// "PostgreSQL 18.1 on x86_64-windows, compiled by msvc-19.44.35217, 64-bit" (Windows, EDB installer) or
    /// "PostgreSQL 16.4 (Debian 16.4-1.pgdg120+2) on x86_64-pc-linux-gnu, compiled by gcc ..." (Debian/Ubuntu PGDG packages).
    /// </summary>
    public static (string? Platform, string OperatingSystem, string? Distribution) ParseVersionText(string? versionText)
    {
        if (string.IsNullOrWhiteSpace(versionText)) return (null, ServerOperatingSystems.Unknown, null);
        var platform = PlatformPattern().Match(versionText) is { Success: true } match ? match.Groups["platform"].Value : null;
        var target = (platform ?? versionText).ToLowerInvariant();
        var os = target switch
        {
            _ when target.Contains("windows", StringComparison.Ordinal) || target.Contains("mingw", StringComparison.Ordinal)
                                                                         || target.Contains("cygwin", StringComparison.Ordinal) => ServerOperatingSystems.Windows,
            _ when target.Contains("darwin", StringComparison.Ordinal) || target.Contains("apple", StringComparison.Ordinal) => ServerOperatingSystems.MacOs,
            _ when target.Contains("freebsd", StringComparison.Ordinal) => ServerOperatingSystems.FreeBsd,
            _ when target.Contains("linux", StringComparison.Ordinal) => ServerOperatingSystems.Linux,
            _ => ServerOperatingSystems.Unknown,
        };
        string? distribution = null;
        if (os == ServerOperatingSystems.Linux)
        {
            if (versionText.Contains("Debian", StringComparison.Ordinal) || versionText.Contains("Ubuntu", StringComparison.Ordinal)) distribution = "debian";
            else if (versionText.Contains("Red Hat", StringComparison.Ordinal) || versionText.Contains("Rocky", StringComparison.Ordinal)
                     || versionText.Contains("AlmaLinux", StringComparison.Ordinal) || versionText.Contains("CentOS", StringComparison.Ordinal)
                     || versionText.Contains("Fedora", StringComparison.Ordinal)) distribution = "rhel";
            else if (target.Contains("musl", StringComparison.Ordinal) || versionText.Contains("Alpine", StringComparison.Ordinal)) distribution = "alpine";
        }
        else if (os == ServerOperatingSystems.MacOs && versionText.Contains("Homebrew", StringComparison.Ordinal))
        {
            distribution = "homebrew";
        }
        return (platform, os, distribution);
    }
}

/// <summary>What ran a connection test (stored with the report as the profile's last check).</summary>
public static class ConnectorTestTriggers
{
    /// <summary>An administrator pressed Test or Re-test.</summary>
    public const string Manual = "manual";
    /// <summary>Saving the profile tested the values before storing them.</summary>
    public const string Save = "save";
    /// <summary>The recurring privilege check (<see cref="DatabaseConnectorHealthMonitor"/>).</summary>
    public const string Scheduled = "scheduled";
}

public sealed record ConnectorTestOptions
{
    /// <summary>
    /// Explicit administrator authorization to create and drop a temporary database (<c>ci_probe_*</c>) to prove that
    /// provisioning, pgvector installation and schema creation work end to end. Without it the server is never modified.
    /// </summary>
    public bool AllowProvisioningProbe { get; init; }
    /// <summary>Existing project databases on this connector to connect to (check 9).</summary>
    public IReadOnlyList<string> ProjectDatabases { get; init; } = [];
}

/// <summary>Driver of an external database server type (implemented by the PostgreSQL provider assembly).</summary>
public interface IDatabaseServerConnector
{
    string ConnectorType { get; }
    Task<ConnectorTestReport> TestAsync(ConnectorSettings settings, ConnectorTestOptions options, CancellationToken cancellationToken);
    /// <summary>Creates the database, enables pgvector, creates the knowledge schema and grants the runtime role data access.</summary>
    Task ProvisionDatabaseAsync(ConnectorSettings settings, string databaseName, CancellationToken cancellationToken);
    Task<bool> DatabaseExistsAsync(ConnectorSettings settings, string databaseName, CancellationToken cancellationToken);
    /// <summary>Drops a database (only used for databases ContextIndex created; never for the management database).</summary>
    Task DropDatabaseAsync(ConnectorSettings settings, string databaseName, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<string, long>> GetDatabaseSizesAsync(ConnectorSettings settings, IReadOnlyCollection<string> databaseNames, CancellationToken cancellationToken);
    /// <summary>
    /// Names of the databases on the server that start with <paramref name="prefix"/> (the storage cleanup looks for project databases without a
    /// row; it only removes names it can prove were generated by this installation).
    /// </summary>
    Task<IReadOnlyList<string>> ListDatabasesAsync(ConnectorSettings settings, string prefix, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>([]);
    /// <summary>Connection string of a project database for the runtime role (or the provisioning role when no runtime role is configured).</summary>
    string RuntimeConnectionString(ConnectorSettings settings, string databaseName);
    /// <summary>Connection string of the schema owner (provisioning role), for DDL.</summary>
    string OwnerConnectionString(ConnectorSettings settings, string databaseName);
}
