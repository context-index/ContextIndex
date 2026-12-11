// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Storage;
using Dapper;
using Npgsql;

namespace ContextIndex.Infrastructure.PostgreSql;

/// <summary>
/// Reads the facts of the pgvector setup guide (<see cref="PostgresSetupFacts"/>) with the tested role: catalog and setting reads
/// only (<c>version()</c>, <c>pg_roles</c>, <c>pg_available_extension_versions</c>, <c>current_setting(..., true)</c>) and a
/// read of <c>pg_extension</c> in <c>template1</c>. Needs no privilege beyond signing in and never changes the server.
/// </summary>
internal static class PostgresSetupFactsReader
{
    private const string Sql = """
        SELECT version() AS VersionText,
               current_setting('server_version') AS Version,
               current_setting('server_version_num')::int AS VersionNumber,
               current_user::text AS Role,
               COALESCE((SELECT rolsuper FROM pg_roles WHERE rolname = current_user), false) AS Superuser,
               (SELECT default_version FROM pg_available_extensions WHERE name = 'vector') AS PgvectorVersion,
               (SELECT bool_or(v.trusted) FROM pg_available_extension_versions v JOIN pg_available_extensions a ON a.name = v.name
                 WHERE v.name = 'vector' AND v.version = a.default_version) AS PgvectorTrusted,
               current_setting('rds.extensions', true) IS NOT NULL AS Rds,
               current_setting('azure.extensions', true) IS NOT NULL AS Azure,
               current_setting('cloudsql.iam_authentication', true) IS NOT NULL AS CloudSql
        """;

    private sealed record Row(string VersionText, string Version, int VersionNumber, string Role, bool Superuser, string? PgvectorVersion, bool? PgvectorTrusted,
        bool Rds, bool Azure, bool CloudSql);

    /// <summary>
    /// The facts of an open connection. <paramref name="readTemplate1"/> returns the pgvector version created in template1 (null when
    /// it is not there) and throws when template1 cannot be read; it is only called when the server offers pgvector.
    /// </summary>
    public static async Task<PostgresSetupFacts> ReadAsync(NpgsqlConnection connection, string? host, int port,
        Func<CancellationToken, Task<string?>> readTemplate1, CancellationToken cancellationToken)
    {
        var row = await connection.QuerySingleAsync<Row>(new CommandDefinition(Sql, cancellationToken: cancellationToken));
        var (platform, os, distribution) = PostgresSetupFacts.ParseVersionText(row.VersionText);
        bool? inTemplate = false;
        if (row.PgvectorVersion is not null)
        {
            try
            {
                inTemplate = await readTemplate1(cancellationToken) is not null;
            }
            catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
            {
                inTemplate = null;
            }
        }
        return new PostgresSetupFacts
        {
            MajorVersion = row.VersionNumber / 10000,
            Version = row.Version,
            VersionText = row.VersionText,
            Platform = platform,
            OperatingSystem = os,
            Distribution = distribution,
            ManagedService = row.Rds ? "aws-rds" : row.Azure ? "azure" : row.CloudSql ? "google-cloud-sql" : null,
            Role = row.Role,
            Superuser = row.Superuser,
            PgvectorStatus = row.PgvectorVersion is null ? PgvectorStatuses.Missing : PgvectorStatuses.Available,
            PgvectorVersion = row.PgvectorVersion,
            PgvectorTrusted = row.PgvectorVersion is null ? null : row.PgvectorTrusted,
            PgvectorInTemplate1 = inTemplate,
            Host = host,
            Port = port,
        };
    }

    /// <summary>The pgvector version created in template1 of the server <paramref name="builder"/> points to, or null.</summary>
    public static async Task<string?> VectorInTemplate1Async(NpgsqlConnectionStringBuilder builder, CancellationToken cancellationToken)
    {
        var template = new NpgsqlConnectionStringBuilder(builder.ConnectionString) { Database = "template1", Pooling = false };
        await using var connection = new NpgsqlConnection(template.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT extversion FROM pg_extension WHERE extname = 'vector'", cancellationToken: cancellationToken));
    }
}
