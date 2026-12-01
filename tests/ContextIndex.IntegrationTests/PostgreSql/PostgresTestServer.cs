// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Npgsql;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>
/// Server-level statements of the PostgreSQL test fixtures: creating and dropping the temporary database of a test.
/// </summary>
/// <remarks>
/// Test classes run in parallel against one server. The statements therefore use their own unpooled session and only
/// clear the pool of the database they drop: <see cref="NpgsqlConnection.ClearAllPools"/> would close the pooled
/// connections of every other running test and make them all reconnect at once. Opening the session is retried when
/// Npgsql reports the failure as transient (a connection attempt that timed out on a busy CI runner), so a test whose
/// body passed does not fail in its cleanup because of one slow connection attempt; SQL errors are never retried.
/// </remarks>
internal static class PostgresTestServer
{
    private const int OpenAttempts = 3;

    public static Task CreateDatabaseAsync(string server, string database, CancellationToken cancellationToken = default) =>
        ExecuteAsync(server, $"CREATE DATABASE \"{database}\"", cancellationToken);

    /// <summary>Drops the database (terminating its sessions) after clearing the client pool of its connection string.</summary>
    public static async Task DropDatabaseAsync(string server, string database, string? connectionString = null)
    {
        ClearPool(connectionString ?? new NpgsqlConnectionStringBuilder(server) { Database = database }.ConnectionString);
        await ExecuteAsync(server, $"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)", CancellationToken.None);
    }

    /// <summary>Closes the idle pooled connections of one connection string (no-op when it has no pool).</summary>
    public static void ClearPool(string connectionString)
    {
        using var connection = new NpgsqlConnection(connectionString);
        NpgsqlConnection.ClearPool(connection);
    }

    private static async Task ExecuteAsync(string server, string sql, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAdminAsync(server, cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    internal static async Task<NpgsqlConnection> OpenAdminAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var settings = new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false };
            var connection = new NpgsqlConnection(settings.ConnectionString);
            try
            {
                await connection.OpenAsync(cancellationToken);
                return connection;
            }
            catch (Exception ex) when (attempt < OpenAttempts && ex is TimeoutException or NpgsqlException { IsTransient: true })
            {
                await connection.DisposeAsync();
                TestContext.Current.SendDiagnosticMessage($"PostgreSQL connection attempt {attempt} failed ({ex.Message}); retrying.");
                await Task.Delay(TimeSpan.FromSeconds(attempt), cancellationToken);
            }
            catch
            {
                await connection.DisposeAsync();
                throw;
            }
        }
    }
}
