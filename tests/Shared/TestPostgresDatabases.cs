// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Npgsql;

namespace ContextIndex.TestSupport;

/// <summary>
/// The temporary PostgreSQL databases of the tests (<c>CONTEXTINDEX_TEST_POSTGRES</c>): one naming pattern, dropped when the test is done, at
/// the latest when the test process exits, and swept at the start of the next test process when a process could not drop them (killed,
/// crashed, cancelled). A local test server collected thousands of leftovers and crashed.
/// </summary>
/// <remarks>
/// The name is <c>ci_t_&lt;kind&gt;_&lt;yyyyMMddHHmm, UTC&gt;_&lt;8 hex&gt;</c>: the creation time is part of the name (the sweep needs no server
/// privileges), and the product never creates such a name (its project databases are <c>ci_&lt;slug&gt;_&lt;10 hex&gt;</c>, its probes
/// <c>ci_probe_&lt;10 hex&gt;</c>), so the sweep drops nothing but test databases. <c>scripts/dev/clean-test-postgres.ps1</c> uses the same
/// pattern. The sweep drops only databases older than <c>CONTEXTINDEX_TEST_POSTGRES_SWEEP_HOURS</c> (default 6, 0 = off): test processes of
/// other checkouts may be using the newer ones right now.
/// </remarks>
public static partial class TestPostgresDatabases
{
    public const string Prefix = "ci_t_";
    public const string SweepHoursVariable = "CONTEXTINDEX_TEST_POSTGRES_SWEEP_HOURS";
    private const int DefaultSweepHours = 6;

    [GeneratedRegex(@"^ci_t_(?<kind>[a-z]{1,12})_(?<created>[0-9]{12})_[0-9a-f]{8}$", RegexOptions.CultureInvariant)]
    public static partial Regex Pattern();

    /// <summary>Created by this process and not dropped yet (server connection string, database).</summary>
    private static readonly ConcurrentDictionary<(string Server, string Database), byte> Open = new();
    private static readonly ConcurrentDictionary<string, Task> Sweeps = new(StringComparer.Ordinal);

    static TestPostgresDatabases() => AppDomain.CurrentDomain.ProcessExit += (_, _) => DropOpenAtExit();

    /// <summary>A new name of the test pattern, e.g. <c>ci_t_env_202612101530_3f2a9c1b</c>.</summary>
    public static string NewName(string kind, DateTimeOffset? now = null)
    {
        if (!KindPattern().IsMatch(kind)) throw new ArgumentException("The kind is 1 to 12 lowercase letters.", nameof(kind));
        var created = (now ?? DateTimeOffset.UtcNow).UtcDateTime.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
        return $"{Prefix}{kind}_{created}_{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4))}";
    }

    [GeneratedRegex("^[a-z]{1,12}$", RegexOptions.CultureInvariant)]
    private static partial Regex KindPattern();

    /// <summary>When a database of the test pattern was created (null: not a test database).</summary>
    public static DateTimeOffset? CreatedAt(string database) =>
        Pattern().Match(database) is { Success: true } match
        && DateTime.TryParseExact(match.Groups["created"].Value, "yyyyMMddHHmm", CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var created)
            ? new DateTimeOffset(created, TimeSpan.Zero)
            : null;

    /// <summary>The test databases among <paramref name="databases"/> created before <paramref name="cutoff"/>.</summary>
    public static IReadOnlyList<string> Leftovers(IEnumerable<string> databases, DateTimeOffset cutoff) =>
        databases.Where(d => CreatedAt(d) is { } created && created < cutoff).Order(StringComparer.Ordinal).ToList();

    /// <summary>Creates a database of the test pattern (after the sweep of this server) and records it for the drop at exit.</summary>
    public static async Task<string> CreateAsync(string server, string kind, CancellationToken cancellationToken = default)
    {
        await SweepOnceAsync(server);
        var database = NewName(kind);
        Track(server, database);
        await ExecuteAsync(server, $"CREATE DATABASE \"{database}\"", cancellationToken);
        return database;
    }

    /// <summary>Records a database that a test creates in another way (through the application, a script) for the drop at exit.</summary>
    public static void Track(string server, string database) => Open[(Key(server), database)] = 0;

    /// <summary>Drops the database (terminating its sessions); also when it was never created.</summary>
    public static async Task DropAsync(string server, string database)
    {
        Open.TryRemove((Key(server), database), out _);
        await ExecuteAsync(server, $"DROP DATABASE IF EXISTS \"{Quote(database)}\" WITH (FORCE)", CancellationToken.None);
    }

    /// <summary>
    /// Once per server and process: drops the test databases older than the sweep age (leftovers of processes that could not drop them). A
    /// failure is reported on the console and does not fail the test.
    /// </summary>
    public static Task SweepOnceAsync(string server) => Sweeps.GetOrAdd(Key(server), _ => SweepAsync(server));

    private static async Task SweepAsync(string server)
    {
        var hours = Environment.GetEnvironmentVariable(SweepHoursVariable) is { Length: > 0 } text
            && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : DefaultSweepHours;
        if (hours <= 0) return;
        try
        {
            var names = new List<string>();
            await using (var connection = await OpenAdminAsync(server, CancellationToken.None))
            await using (var command = new NpgsqlCommand("SELECT datname FROM pg_database WHERE datname LIKE 'ci\\_t\\_%'", connection))
            await using (var reader = await command.ExecuteReaderAsync())
                while (await reader.ReadAsync()) names.Add(reader.GetString(0));
            var leftovers = Leftovers(names, DateTimeOffset.UtcNow - TimeSpan.FromHours(hours));
            foreach (var database in leftovers)
                await ExecuteAsync(server, $"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)", CancellationToken.None);
            if (leftovers.Count > 0)
                Console.WriteLine($"Test PostgreSQL: dropped {leftovers.Count} leftover test database(s) older than {hours} h.");
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException or InvalidOperationException)
        {
            Console.WriteLine($"Test PostgreSQL: the sweep of leftover test databases failed ({ex.Message}).");
        }
    }

    /// <summary>The databases this process created and did not drop (a test that was cancelled or failed in its cleanup), at process exit.</summary>
    private static void DropOpenAtExit()
    {
        foreach (var ((server, database), _) in Open.ToArray())
        {
            try
            {
                using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(server) { Pooling = false, Timeout = 5 }.ConnectionString);
                connection.Open();
                using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{Quote(database)}\" WITH (FORCE)", connection) { CommandTimeout = 10 };
                command.ExecuteNonQuery();
            }
            catch (Exception ex) when (ex is NpgsqlException or TimeoutException or InvalidOperationException)
            {
                // The next test process sweeps it.
            }
        }
    }

    private static async Task ExecuteAsync(string server, string sql, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAdminAsync(server, cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>An unpooled session on the server (its configured database); opening is retried on transient errors (a busy CI runner).</summary>
    public static async Task<NpgsqlConnection> OpenAdminAsync(string server, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(server) { Pooling = false }.ConnectionString);
            try
            {
                await connection.OpenAsync(cancellationToken);
                return connection;
            }
            catch (Exception ex) when (attempt < 3 && ex is TimeoutException or NpgsqlException { IsTransient: true })
            {
                await connection.DisposeAsync();
                await Task.Delay(TimeSpan.FromSeconds(attempt), cancellationToken);
            }
            catch
            {
                await connection.DisposeAsync();
                throw;
            }
        }
    }

    /// <summary>One spelling per server connection string (pooling does not make another server).</summary>
    private static string Key(string server) =>
        new NpgsqlConnectionStringBuilder(server) { Pooling = false }.ConnectionString;

    private static string Quote(string identifier) => identifier.Replace("\"", "\"\"", StringComparison.Ordinal);
}
