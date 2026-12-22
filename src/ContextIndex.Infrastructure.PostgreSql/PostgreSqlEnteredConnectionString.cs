// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Data.Common;
using System.Net;
using System.Net.Sockets;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using Npgsql;

namespace ContextIndex.Infrastructure.PostgreSql;

/// <summary>
/// Checks a PostgreSQL connection string an administrator entered for the management database (Administration → Database, its HTTP
/// API and CLI) and rebuilds it from the checked values, so the entered text never reaches Npgsql as it is.
/// </summary>
/// <remarks>
/// Accepted keywords (and their Npgsql synonyms): <c>Host</c> (one host name or IP address: no list of hosts, no port in the host,
/// no Unix socket path), <c>Port</c>, <c>Database</c>, <c>Username</c>, <c>Password</c>, <c>SSL Mode</c>,
/// <c>Trust Server Certificate</c>, <c>Root Certificate</c> (a file in the certificates folder of the data directory, as on Database
/// connections), <c>Timeout</c>, <c>Command Timeout</c> and <c>Maximum Pool Size</c>. Host, role and database names and the ranges
/// follow the rules of Database connections. Every other keyword is refused: the ones that read local files (<c>Passfile</c>,
/// <c>SSL Certificate</c>, <c>SSL Key</c>, <c>SSL Password</c>, <c>Service</c>), change the session or the driver (<c>Options</c>,
/// <c>Search Path</c>, <c>Kerberos Service Name</c>, <c>Include Realm</c>, <c>Target Session Attributes</c>,
/// <c>Load Balance Hosts</c>, <c>Multiplexing</c>, <c>Include Error Detail</c>, <c>Application Name</c>, …) and unknown ones.
/// The values the server itself writes into the string of a saved Database connection (<c>Application Name=ContextIndex</c>,
/// <c>Pooling=true</c>, the full path of a root certificate in the certificates folder) are accepted too, so "use the saved
/// connection" passes the same check; other values of these keywords are refused.
/// Private-network and loopback hosts stay allowed, like on Database connections: the documented setups use the Docker service
/// <c>postgres</c> and <c>localhost</c>. Other settings stay possible through the configuration
/// (<c>ContextIndex__Database__ConnectionString</c>), which only the operator of the machine can set.
/// </remarks>
public static class PostgreSqlEnteredConnectionString
{
    /// <summary>Largest accepted <c>Maximum Pool Size</c>.</summary>
    internal const int MaxPoolSizeLimit = 1000;

    /// <summary>Longest accepted password (as on Database connections).</summary>
    private const int MaxPasswordLength = 1024;

    private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
    private const string Digits = "0123456789";

    /// <summary>Characters of host names; the rebuilt name takes each character from here, not from the input.</summary>
    private const string HostAlphabet = Letters + Digits + "._-";

    /// <summary>Characters of IPv6 addresses (also IPv4-mapped ones) as <see cref="IPAddress.ToString"/> writes them.</summary>
    private const string Ipv6Alphabet = Digits + "abcdefABCDEF:.";

    /// <summary>Characters of role names (<see cref="DatabaseConnectorService.RolePattern"/>).</summary>
    private const string RoleAlphabet = Letters + Digits + "_.-@$";

    /// <summary>Characters of database names (<see cref="DatabaseConnectorService.DatabasePattern"/>).</summary>
    private const string DatabaseAlphabet = Letters + Digits + "_-";

    /// <summary>Characters of certificate file names (<see cref="DatabaseConnectorService.CertificateFilePattern"/>).</summary>
    private const string CertificateAlphabet = Letters + Digits + "._-";

    /// <summary>The application name the server writes into the strings it builds (<c>PostgreSqlServerConnector.Build</c>).</summary>
    private const string ApplicationName = "ContextIndex";

    private enum Setting
    {
        Host, Port, Database, Username, Password, SslMode, TrustServerCertificate, RootCertificate, Timeout, CommandTimeout, MaxPoolSize,
        ApplicationName, Pooling,
    }

    /// <summary>The allowed keywords with their Npgsql synonyms, compared without spaces and case.</summary>
    private static readonly Dictionary<string, Setting> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Host"] = Setting.Host, ["Server"] = Setting.Host,
        ["Port"] = Setting.Port,
        ["Database"] = Setting.Database, ["DB"] = Setting.Database,
        ["Username"] = Setting.Username, ["UserName"] = Setting.Username, ["UserId"] = Setting.Username, ["UID"] = Setting.Username,
        ["Password"] = Setting.Password, ["PSW"] = Setting.Password, ["PWD"] = Setting.Password,
        ["SslMode"] = Setting.SslMode,
        ["TrustServerCertificate"] = Setting.TrustServerCertificate,
        ["RootCertificate"] = Setting.RootCertificate,
        ["Timeout"] = Setting.Timeout,
        ["CommandTimeout"] = Setting.CommandTimeout,
        ["MaximumPoolSize"] = Setting.MaxPoolSize, ["MaxPoolSize"] = Setting.MaxPoolSize,
        // Only with the values the server writes itself (see the remarks).
        ["ApplicationName"] = Setting.ApplicationName,
        ["Pooling"] = Setting.Pooling,
    };

    /// <summary>Checks <paramref name="connectionString"/> (see the remarks); a root certificate must be in <paramref name="certificatesDirectory"/>.</summary>
    public static EnteredConnectionString Check(string connectionString, string certificatesDirectory)
    {
        DbConnectionStringBuilder raw;
        NpgsqlConnectionStringBuilder parsed;
        try
        {
            raw = new DbConnectionStringBuilder { ConnectionString = connectionString };
            parsed = new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or InvalidCastException or OverflowException)
        {
            // Malformed (for example an unknown keyword or a value of the wrong type).
            return EnteredConnectionString.Refused(ServiceMessages.Format(ServiceMessages.DbConnectionStringInvalid, ex.Message));
        }

        var entered = new HashSet<Setting>();
        foreach (var key in raw.Keys.Cast<string>())
        {
            // A keyword that is not allowed, or one setting written twice (Host and Server): refused.
            if (!Keywords.TryGetValue(key.Replace(" ", "", StringComparison.Ordinal), out var setting) || !entered.Add(setting))
                return EnteredConnectionString.Refused(ServiceMessages.DbPgSettingRefused);
        }

        var rebuilt = new NpgsqlConnectionStringBuilder();
        if (Host(parsed.Host) is not { } host) return EnteredConnectionString.Refused(ServiceMessages.DbPgHostRefused);
        rebuilt.Host = host;

        if (entered.Contains(Setting.Port))
        {
            if (parsed.Port is < 1 or > 65535) return EnteredConnectionString.Refused(ServiceMessages.ConnectorPortRange);
            rebuilt.Port = parsed.Port;
        }
        if (entered.Contains(Setting.Database))
        {
            if (Name(parsed.Database, DatabaseConnectorService.DatabasePattern().IsMatch, DatabaseAlphabet) is not { } database)
                return EnteredConnectionString.Refused(ServiceMessages.ConnectorDatabaseNameInvalid);
            rebuilt.Database = database;
        }
        if (entered.Contains(Setting.Username))
        {
            if (Name(parsed.Username, DatabaseConnectorService.RolePattern().IsMatch, RoleAlphabet) is not { } username)
                return EnteredConnectionString.Refused(ServiceMessages.ConnectorRoleInvalid);
            rebuilt.Username = username;
        }
        if (entered.Contains(Setting.Password))
        {
            // Any text: the builder quotes it, so it cannot add a keyword.
            if (parsed.Password is { Length: > MaxPasswordLength }) return EnteredConnectionString.Refused(ServiceMessages.ConnectorPasswordTooLong);
            rebuilt.Password = parsed.Password;
        }
        if (entered.Contains(Setting.SslMode)) rebuilt.SslMode = SslModeOf(parsed.SslMode);
        if (entered.Contains(Setting.TrustServerCertificate) && TrustsServerCertificate(parsed)) rebuilt["Trust Server Certificate"] = true;
        if (entered.Contains(Setting.RootCertificate))
        {
            if (Certificate(parsed.RootCertificate, certificatesDirectory) is not { } certificate)
                return EnteredConnectionString.Refused(ServiceMessages.ConnectorCertificateMissing);
            rebuilt.RootCertificate = certificate;
        }
        if (entered.Contains(Setting.Timeout))
        {
            if (parsed.Timeout is < 1 or > 300) return EnteredConnectionString.Refused(ServiceMessages.ConnectorConnectTimeoutRange);
            rebuilt.Timeout = parsed.Timeout;
        }
        if (entered.Contains(Setting.CommandTimeout))
        {
            if (parsed.CommandTimeout is < 1 or > 3600) return EnteredConnectionString.Refused(ServiceMessages.ConnectorCommandTimeoutRange);
            rebuilt.CommandTimeout = parsed.CommandTimeout;
        }
        if (entered.Contains(Setting.MaxPoolSize))
        {
            if (parsed.MaxPoolSize is < 1 or > MaxPoolSizeLimit) return EnteredConnectionString.Refused(ServiceMessages.DbPgPoolSizeRange);
            rebuilt.MaxPoolSize = parsed.MaxPoolSize;
        }
        if (entered.Contains(Setting.ApplicationName))
        {
            if (!string.Equals(parsed.ApplicationName, ApplicationName, StringComparison.Ordinal)) return EnteredConnectionString.Refused(ServiceMessages.DbPgSettingRefused);
            rebuilt.ApplicationName = ApplicationName;
        }
        // Pooling stays on (the default); switching it off is not one of the settings offered here.
        if (entered.Contains(Setting.Pooling) && !parsed.Pooling) return EnteredConnectionString.Refused(ServiceMessages.DbPgSettingRefused);
        return EnteredConnectionString.Accepted(rebuilt.ConnectionString);
    }

    /// <summary>
    /// One host name (letters, digits, <c>.</c>, <c>_</c>, <c>-</c>, starting with a letter or digit) or one IPv4 or IPv6 address
    /// without a zone; null for a list of hosts, a port in the host, a Unix socket path or anything else.
    /// </summary>
    private static string? Host(string? host)
    {
        if (string.IsNullOrEmpty(host) || host.Length > 253) return null;
        if (char.IsAsciiLetterOrDigit(host[0]) && Copy(host, HostAlphabet) is { } name) return name;
        // IPv6, also in brackets; written back as the address itself.
        var literal = host.StartsWith('[') && host.EndsWith(']') ? host[1..^1] : host;
        // "[::1]:5433" (a port in the host) and zones ("fe80::1%eth0") are refused, not shortened to the address.
        if (Copy(literal, Ipv6Alphabet) is null || !literal.Contains(':', StringComparison.Ordinal)) return null;
        return IPAddress.TryParse(literal, out var address) && address is { AddressFamily: AddressFamily.InterNetworkV6, ScopeId: 0 }
            ? Copy(address.ToString(), Ipv6Alphabet)
            : null;
    }

    /// <summary>
    /// A role name as Database connections accept it (<see cref="DatabaseConnectorService.RolePattern"/>), rebuilt character by character
    /// from <see cref="RoleAlphabet"/>; null otherwise. Used where a stored role name becomes an SQL identifier.
    /// </summary>
    internal static string? RoleName(string? value) => Name(value, DatabaseConnectorService.RolePattern().IsMatch, RoleAlphabet);

    private static string? Name(string? value, Func<string, bool> valid, string alphabet) =>
        value is null || !valid(value) ? null : Copy(value, alphabet);

    /// <summary>
    /// The full path of a certificate file directly in <paramref name="directory"/> that exists and is no link; otherwise null. The file
    /// is given by its name, or by its full path in that folder (as the server writes it for a saved Database connection).
    /// </summary>
    private static string? Certificate(string? file, string directory)
    {
        if (string.IsNullOrEmpty(file)) return null;
        var folder = Path.GetFullPath(directory);
        if (Path.IsPathFullyQualified(file))
        {
            if (!string.Equals(Path.GetDirectoryName(file), Path.TrimEndingDirectorySeparator(folder), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                return null;
            file = Path.GetFileName(file);
        }
        if (!DatabaseConnectorService.CertificateFilePattern().IsMatch(file) || Copy(file, CertificateAlphabet) is not { } name) return null;
        var path = Path.Join(folder, name);
        var info = new FileInfo(path);
        return info.Exists && info.LinkTarget is null && (info.Attributes & FileAttributes.ReparsePoint) == 0 ? path : null;
    }

    private static SslMode SslModeOf(SslMode entered) => entered switch
    {
        SslMode.Disable => SslMode.Disable,
        SslMode.Allow => SslMode.Allow,
        SslMode.Require => SslMode.Require,
        SslMode.VerifyCA => SslMode.VerifyCA,
        SslMode.VerifyFull => SslMode.VerifyFull,
        _ => SslMode.Prefer,
    };

    private static bool TrustsServerCertificate(NpgsqlConnectionStringBuilder parsed) =>
        parsed.TryGetValue("Trust Server Certificate", out var value) && value is true or "True" or "true";

    /// <summary><paramref name="value"/> rebuilt character by character from <paramref name="alphabet"/>; null when it has another character.</summary>
    private static string? Copy(string value, string alphabet)
    {
        var safe = new char[value.Length];
        for (var i = 0; i < value.Length; i++)
        {
            var index = alphabet.IndexOf(value[i], StringComparison.Ordinal);
            if (index < 0) return null;
            safe[i] = alphabet[index];
        }
        return new string(safe);
    }
}
